using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SlotDesk
{
    internal static class ConcurrentTests
    {
        static int Main(string[] args)
        {
            if (args.Length != 1 || string.IsNullOrEmpty(args[0]) ||
                !string.Equals(Path.GetFullPath(args[0]), args[0], StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("Usage: ConcurrentTests.exe <absolute-test-directory>");
                return 2;
            }
            var bridges = new Bridge[5];
            try
            {
                string exe = Launcher.Find();
                if (exe == null) throw new FileNotFoundException("Codex CLI");
                string run = Path.Combine(args[0], Guid.NewGuid().ToString("N"));
                string[] homes = Enumerable.Range(1, bridges.Length)
                    .Select(i => Directory.CreateDirectory(Path.Combine(run, "home-" + i)).FullName).ToArray();
                foreach (string home in homes)
                    File.WriteAllText(Path.Combine(home, "config.toml"),
                        "cli_auth_credentials_store = \"auto\"\n", new UTF8Encoding(false));

                using (var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(55)))
                {
                    // Keep all five servers alive until both barriers have completed.
                    Task.WhenAll(Enumerable.Range(0, bridges.Length).Select(i => Task.Run(async () =>
                    {
                        bridges[i] = new Bridge(exe, homes[i]);
                        await bridges[i].Connect(cancel.Token);
                    }))).GetAwaiter().GetResult();
                    Console.WriteLine("Connected {0} independent app servers.", bridges.Length);
                    var accounts = Task.WhenAll(bridges.Select(b => b.Inspect(false, cancel.Token)))
                        .GetAwaiter().GetResult();
                    if (accounts.Any(a => a == null || a.SignedIn || a.Email != null || a.UserId != null ||
                        a.Plan != null || a.First != null || a.Second != null || a.Issue != null))
                        throw new InvalidOperationException("Unexpected account metadata.");
                    Console.WriteLine("PASS: all {0} fresh profiles signed out.", accounts.Length);
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL: " + ex.GetType().Name);
                if (ex is Notice) Console.Error.WriteLine(ex.Message);
                return 1;
            }
            finally
            {
                var active = bridges.Where(b => b != null).ToArray();
                Parallel.ForEach(active, b => b.Dispose());
                Console.WriteLine("Disposed {0} bridges.", active.Length);
            }
        }
    }
}
