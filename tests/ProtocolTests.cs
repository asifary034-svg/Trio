using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SlotDesk;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace SlotDeskTest
{
    // Compile with Account.cs and Launcher.cs. No browser or interactive CLI is launched.
    internal static class ProtocolTests
    {
        private static int checks;
        private static string phase, fake, root;
        private static readonly CancellationToken None = CancellationToken.None;

        private static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Assertion " + name);
            ++checks;
        }

        private static string Folder(string name)
        {
            return Directory.CreateDirectory(Path.Combine(root, name)).FullName;
        }

        private static Bridge Fixture(string name)
        {
            phase = name;
            Environment.SetEnvironmentVariable("TRIO_CASE", name);
            return new Bridge(fake, Folder(name));
        }

        private static async Task<Account> Inspect(string name, bool limits)
        {
            using (var bridge = Fixture(name))
            {
                await bridge.Connect(None);
                return await bridge.Inspect(limits, None);
            }
        }

        private static void Isolation()
        {
            phase = "isolation";
            string a = Folder("A + 测试"), b = Folder("B"), c = Folder("C");
            string[] keys = { "CODEX_API_KEY", "OPENAI_API_KEY", "CHATGPT_TOKEN", "CODEX_ACCESS_TOKEN", "CODEX_THREAD_ID" };
            foreach (string key in keys) Environment.SetEnvironmentVariable(key, "test-only");
            Environment.SetEnvironmentVariable("CODEX_HOME", c);
            var one = Launcher.Info(fake, a, "--help");
            var two = Launcher.Info(fake, b, "--help");
            foreach (string key in keys)
                Check(!one.EnvironmentVariables.ContainsKey(key) && !two.EnvironmentVariables.ContainsKey(key), "stripped " + key);
            Check(one.EnvironmentVariables["CODEX_HOME"] == a && one.WorkingDirectory == a, "first home");
            Check(two.EnvironmentVariables["CODEX_HOME"] == b && two.WorkingDirectory == b, "second home");
            Check(Environment.GetEnvironmentVariable("CODEX_HOME") == c, "process home unchanged");
            Check(one.CreateNoWindow && !one.UseShellExecute, "headless direct invocation");
            Check(Launcher.SupportsNoDaemon(fake, a), "feature probe");
        }

        private static void UrlsAndPeriods()
        {
            phase = "URL and period";
            foreach (string host in new[] { "auth.openai.com", "auth.chatgpt.com", "chatgpt.com" })
                Check(Bridge.SafeUrl("https://" + host + "/fake"), "official HTTPS");
            foreach (string invalid in new[] { null, "", "/fake", "file:///C:/fake", "javascript:fake",
                "https://example.invalid", "https://auth.openai.com.example.invalid/", "https://auth.openai.com@x.invalid/",
                "https://user@auth.openai.com/", "http://auth.openai.com/", "https://auth.openai.com:444/" })
                Check(!Bridge.SafeUrl(invalid), "invalid URL");
            Check(Period.Read(null, "none") == null, "null window");
            Check(Period.Read(new Map { { "usedPercent", -1 } }, "none") == null, "bad percentage");
            var period = Period.Read(new Map { { "usedPercent", 120 }, { "windowDurationMins", 15 } }, "unknown");
            Check(period.Remaining == 0 && period.Label == "15 分钟" && period.Reset == null, "short window");
            var account = new Account();
            account.ReadLimits(new Map());
            Check(account.Issue != null && account.First == null && account.Second == null, "missing limits");
        }

        private static async Task Status()
        {
            var a = await Inspect("normal", true);
            Check(a.SignedIn && a.IsChat && a.Plan == "Plus" && a.Email == "demo@example.invalid", "account");
            Check(a.UserId == "user-demo-001" && a.Issue == null && !a.Blocked, "identity");
            Check(a.DisplayEmail(true) == a.Email && a.DisplayEmail(false) == "d•••@example.invalid", "mask");
            Check(a.Updated.HasValue && a.First.Remaining == 76 && a.Second.Remaining == 49, "codex bucket");
            Check(a.First.Label == "5 小时" && a.Second.Label == "每周", "durations");
            Check(a.First.Reset > DateTime.Now.AddMinutes(115) && a.First.Reset < DateTime.Now.AddMinutes(125), "reset seconds");
            Check(a.Second.Reset > DateTime.Now.AddHours(46) && a.Second.Reset < DateTime.Now.AddHours(50), "weekly reset");
            a = await Inspect("empty", true);
            Check(!a.SignedIn && !a.IsChat && a.UserId == null && a.First == null && a.Issue == null, "signed out");
            a = await Inspect("api", true);
            Check(a.SignedIn && !a.IsChat && a.Issue != null && a.First == null, "API skipped");
            a = await Inspect("legacy", true);
            Check(a.First.Remaining == 10 && a.Second == null && a.Issue == null, "legacy");
            a = await Inspect("denied", true);
            Check(a.Blocked && a.First.Remaining == 76, "server denies ordinary usage");
            a = await Inspect("failure", true);
            Check(a.SignedIn && a.First == null && a.Issue != null && !a.Issue.Contains("SECRET_SHOULD_NOT_LEAK"), "redacted failure");
            a = await Inspect("failure", false);
            Check(a.IsChat && a.Issue == null && a.Updated == null, "metadata only");
            bool refused = false;
            try { await Inspect("mismatch", true); }
            catch (Notice) { refused = true; }
            Check(refused, "mismatched home");
        }

        private static async Task Logins()
        {
            using (var bridge = Fixture("empty"))
            {
                await bridge.Connect(None);
                int calls = 0;
                await bridge.Login(url => { ++calls; Check(url == "https://auth.openai.com/fake", "stub URL"); }, None);
                Check(calls == 1 && (await bridge.Inspect(false, None)).IsChat, "successful login");
                await bridge.Logout(None);
                Check(!(await bridge.Inspect(false, None)).SignedIn, "logout");
            }
            foreach (string scenario in new[] { "malicious", "device" })
            {
                using (var bridge = Fixture(scenario))
                {
                    await bridge.Connect(None);
                    bool invoked = false, rejected = false;
                    try { await bridge.Login(url => invoked = true, None); }
                    catch (Notice ex)
                    {
                        rejected = true;
                        Check(!ex.Message.Contains("SECRET_SHOULD_NOT_LEAK"), "sanitized login notice");
                        if (scenario == "device") Check(ex.Message.Contains("设备"), "device warning");
                    }
                    Check(rejected && invoked == (scenario == "device"), "callback policy");
                }
            }
            using (var bridge = Fixture("pending"))
            {
                await bridge.Connect(None);
                await CancelLogin(bridge, 80);
            }
        }

        private static async Task CancelLogin(Bridge bridge, int delay)
        {
            bool invoked = false, canceled = false;
            using (var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                try
                {
                    await bridge.Login(url =>
                    {
                        invoked = true;
                        if (delay == 0)
                        {
                            stop.Cancel();
                            // Validate the installed CLI's actual URL without opening a browser.
                            var link = BrowserChoice.Scan(null)[0].StartInfo(url);
                            Check(link.UseShellExecute && link.FileName == url, "compatible browser launch");
                        }
                        else stop.CancelAfter(delay);
                    }, stop.Token);
                }
                catch (OperationCanceledException) { canceled = true; }
            }
            Check(invoked && canceled, "cancel pending authorization");
        }

        private static async Task Real()
        {
            phase = "real CLI discovery";
            Environment.SetEnvironmentVariable("TRIO_CASE", null);
            string cli = Launcher.Find();
            Check(cli != null && File.Exists(cli), "installed CLI");
            string home = Folder("real-" + Guid.NewGuid().ToString("N"));
            Check(Directory.GetFileSystemEntries(home).Length == 0, "fresh home");
            using (var bridge = new Bridge(cli, home))
            {
                phase = "real initialize";
                await bridge.Connect(None);
                phase = "real account/read";
                Check(!(await bridge.Inspect(false, None)).SignedIn, "isolated real CLI");
                phase = "real login start and cancel";
                await CancelLogin(bridge, 0);
            }
            Console.WriteLine("PASS real CLI: initialize, empty account, immediate login cancellation");
        }

        public static int Main(string[] args)
        {
            if (args.Length < 2 || args.Length > 3 || (args.Length == 3 && args[2] != "--real")
                || !Path.IsPathRooted(args[0]) || !Path.IsPathRooted(args[1])) return 2;
            try
            {
                phase = "setup";
                fake = Path.GetFullPath(args[0]);
                root = Path.Combine(Path.GetFullPath(args[1]), "run-" + Guid.NewGuid().ToString("N"));
                foreach (string key in new[] { "HOME", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "TMP", "TEMP", "XDG_CONFIG_HOME" })
                    Environment.SetEnvironmentVariable(key, Folder(key));
                Isolation();
                UrlsAndPeriods();
                Status().GetAwaiter().GetResult();
                Logins().GetAwaiter().GetResult();
                Console.WriteLine("PASS simulated checks: " + checks);
                if (args.Length == 3) Real().GetAwaiter().GetResult();
                Console.WriteLine("PASS total checks: " + checks);
                return 0;
            }
            catch (Exception ex)
            {
                // Only test assertions use descriptive output. Never expose raw protocol data.
                Console.Error.WriteLine("FAIL " + phase + ": " + ex.GetType().Name);
                if (ex is InvalidOperationException && ex.Message.StartsWith("Assertion ", StringComparison.Ordinal))
                    Console.Error.WriteLine(ex.Message);
                return 1;
            }
        }
    }
}
