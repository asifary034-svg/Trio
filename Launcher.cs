using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SlotDesk
{
    internal static class Launcher
    {
        const string PackageFamily = "OpenAI.Codex_2p2nqsd0c76g0";
        const int InsufficientBuffer = 122;

        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int GetPackagesByPackageFamily(string family, ref uint count,
            [Out] IntPtr[] packageNames, ref uint chars, IntPtr buffer);

        [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        static extern int GetPackagePathByFullName(string name, ref uint chars, StringBuilder path);

        // Ask Windows for the currently registered package. Its versioned directory
        // changes on Store updates, and Explorer may have no Codex entry in PATH.
        static string FindPackagedCli()
        {
            uint count = 0, chars = 0;
            if (GetPackagesByPackageFamily(PackageFamily, ref count, null, ref chars,
                IntPtr.Zero) != InsufficientBuffer || count == 0 || chars == 0) return null;
            var names = new IntPtr[count];
            IntPtr buffer = Marshal.AllocHGlobal(checked((int)chars * 2));
            try
            {
                if (GetPackagesByPackageFamily(PackageFamily, ref count, names,
                    ref chars, buffer) != 0) return null;
                for (int i = 0; i < count; ++i)
                {
                    string name = Marshal.PtrToStringUni(names[i]);
                    uint length = 0;
                    if (GetPackagePathByFullName(name, ref length, null) != InsufficientBuffer) continue;
                    var path = new StringBuilder(checked((int)length));
                    if (GetPackagePathByFullName(name, ref length, path) != 0) continue;
                    string candidate = Path.Combine(path.ToString(), "app", "resources", "codex.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                return null;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        public static string Find()
        {
            try
            {
                string packaged = FindPackagedCli();
                if (packaged != null) return packaged;
            }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }

            // Never look in the project or invoke a .cmd/.ps1 shim through a shell.
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string entry in path.Split(Path.PathSeparator))
            {
                string dir = Environment.ExpandEnvironmentVariables(entry.Trim().Trim('"'));
                if (dir.Length < 3 || dir[1] != ':' || (dir[2] != '\\' && dir[2] != '/')) continue;
                if (dir.IndexOfAny(Path.GetInvalidPathChars()) >= 0) continue;
                string candidate = Path.Combine(dir, "codex.exe");
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        static void Isolate(StringDictionary env)
        {
            string[] names = new string[env.Count];
            env.Keys.CopyTo(names, 0);
            foreach (string name in names)
            {
                string key = name.ToUpperInvariant();
                if (key.StartsWith("CODEX_SANDBOX", StringComparison.Ordinal)
                    || key == "CODEX_PERMISSION_PROFILE" || key == "CODEX_WINDOWS_SANDBOX_PACKAGE_FAMILY")
                    continue;
                if (key.StartsWith("OPENAI_", StringComparison.Ordinal)
                    || key.StartsWith("CHATGPT_", StringComparison.Ordinal)
                    || key.StartsWith("CODEX_", StringComparison.Ordinal))
                    env.Remove(name);
            }
        }

        public static ProcessStartInfo Info(string exe, string home, string args)
        {
            if (!File.Exists(exe)) throw new FileNotFoundException("Codex CLI", exe);
            if (!Directory.Exists(home)) throw new DirectoryNotFoundException(home);
            var info = new ProcessStartInfo(Path.GetFullPath(exe), args)
            {
                WorkingDirectory = Path.GetFullPath(home),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Isolate(info.EnvironmentVariables);
            info.EnvironmentVariables["CODEX_HOME"] = info.WorkingDirectory;
            return info;
        }

        public static bool SupportsNoDaemon(string exe)
        {
            // Even --help may create CODEX_HOME\tmp. Keep it away from both
            // the default Codex profile and the directory containing our program.
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (String.IsNullOrWhiteSpace(local)) return false;
            string probe = Path.Combine(local, "SlotDesk", "cli-probe");
            try { Directory.CreateDirectory(probe); }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            return SupportsNoDaemon(exe, probe);
        }

        public static bool SupportsNoDaemon(string exe, string home)
        {
            try
            {
                var info = Info(exe, home, "--help");
                info.RedirectStandardOutput = info.RedirectStandardError = true;
                using (var proc = Process.Start(info))
                {
                    var output = proc.StandardOutput.ReadToEndAsync();
                    var error = proc.StandardError.ReadToEndAsync();
                    if (!proc.WaitForExit(6000))
                    {
                        proc.Kill();
                        return false;
                    }
                    return proc.ExitCode == 0 && output.Wait(1000) && error.Wait(1000)
                        && output.Result.Contains("--no-daemon");
                }
            }
            catch (Exception) { return false; }
        }

        // The caller owns this handle and can track the terminal until it exits.
        public static Process StartSession(string exe, string home, string project, bool noDaemon)
        {
            if (!Directory.Exists(project)) throw new DirectoryNotFoundException(project);
            var info = Info(exe, home, noDaemon ? "--no-daemon" : "");
            info.WorkingDirectory = Path.GetFullPath(project);
            info.CreateNoWindow = false;
            return Process.Start(info);
        }

        public static void Open(string exe, string home, string project, bool noDaemon)
        {
            using (StartSession(exe, home, project, noDaemon)) { }
        }
    }
}
