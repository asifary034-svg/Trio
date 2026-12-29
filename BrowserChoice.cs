using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace SlotDesk
{
    internal sealed class BrowserChoice
    {
        readonly string executable, profilePath;
        public string Browser { get; private set; }
        public string Profile { get; private set; }
        public bool IsDefault { get { return executable == null; } }

        BrowserChoice(string browser, string profile, string exe, string directory)
        {
            Browser = browser;
            Profile = profile;
            executable = exe;
            profilePath = directory;
        }

        public override string ToString()
        {
            return IsDefault ? Browser : Browser + "  ·  " + Profile;
        }

        public static List<BrowserChoice> Discover()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Scan(local, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), local);
        }

        // Only fixed Chromium installation paths and directory names. Never open
        // Local State, Preferences or any other file inside a browser profile.
        internal static List<BrowserChoice> Scan(string local, params string[] roots)
        {
            var choices = new List<BrowserChoice> {
                new BrowserChoice("Windows 默认浏览器", "", null, null)
            };
            if (string.IsNullOrWhiteSpace(local) || !Path.IsPathRooted(local)) return choices;
            Add(choices, local, roots, "Microsoft Edge", @"Microsoft\Edge", "msedge.exe");
            Add(choices, local, roots, "Google Chrome", @"Google\Chrome", "chrome.exe");
            Add(choices, local, roots, "Brave", @"BraveSoftware\Brave-Browser", "brave.exe");
            return choices;
        }

        internal static int ProfileNumber(string name)
        {
            if (name == "Default") return 0;
            const string prefix = "Profile ";
            if (name == null || !name.StartsWith(prefix, StringComparison.Ordinal)) return -1;
            int number;
            if (!int.TryParse(name.Substring(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out number)
                || number < 1 || name != prefix + number.ToString(CultureInfo.InvariantCulture)) return -1;
            return number;
        }

        static void Add(List<BrowserChoice> choices, string local, string[] roots, string browser,
            string vendor, string filename)
        {
            string exe = null;
            foreach (string root in roots)
            {
                if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) continue;
                string path = Path.Combine(root, vendor, "Application", filename);
                if (File.Exists(path)) { exe = path; break; }
            }
            if (exe == null) return;
            string data = Path.Combine(local, vendor, "User Data");
            if (!Directory.Exists(data)) return;
            var profiles = new SortedDictionary<int, string>();
            string first = Path.Combine(data, "Default");
            if (Directory.Exists(first)) profiles[0] = first;
            try
            {
                foreach (string directory in Directory.EnumerateDirectories(data, "Profile *", SearchOption.TopDirectoryOnly))
                {
                    int number = ProfileNumber(Path.GetFileName(directory));
                    if (number > 0) profiles[number] = directory;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            foreach (string path in profiles.Values)
                choices.Add(new BrowserChoice(browser, Path.GetFileName(path), exe, path));
        }

        static bool SafeLoginUrl(string url)
        {
            if (!Bridge.SafeUrl(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || url.Length > 16000 || url.IndexOf('#') >= 0) return false;
            int path = url.IndexOf('/', 8), query = url.IndexOf('?');
            if (path < 0 || query <= path || query == url.Length - 1) return false;
            var uri = new Uri(url, UriKind.Absolute);
            string authority = url.Substring(8, path - 8);
            if (!string.Equals(authority, uri.Host, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(authority, uri.Host + ":443", StringComparison.OrdinalIgnoreCase)) return false;
            string endpoint = url.Substring(path, query - path);
            if (endpoint != "/oauth/authorize" && endpoint != "/authorize") return false;
            foreach (char c in url) if (char.IsWhiteSpace(c) || char.IsControl(c)) return false;
            foreach (char c in Uri.UnescapeDataString(url))
                if (char.IsControl(c) || c == '"' || c == '\'' || c == '\\' || c == '\u2028' || c == '\u2029')
                    return false;
            return true;
        }

        internal ProcessStartInfo StartInfo(string url)
        {
            if (!SafeLoginUrl(url)) throw new Notice("登录地址无法验证，已停止。");
            if (IsDefault) return new ProcessStartInfo(url) { UseShellExecute = true };
            if (!File.Exists(executable) || ProfileNumber(Profile) < 0 || !Directory.Exists(profilePath))
                throw new Notice("所选浏览器或配置目录已不存在，请重新选择。");
            return new ProcessStartInfo(executable, "--profile-directory=\"" + Profile + "\" \"" + url + "\"")
            {
                WorkingDirectory = Path.GetDirectoryName(executable),
                UseShellExecute = false
            };
        }

        public void Open(string url)
        {
            var info = StartInfo(url);
            // Revalidate against the real installed choices even for a stale selection.
            if (!IsDefault && !Discover().Exists(c => c.executable == executable && c.profilePath == profilePath))
                throw new Notice("未找到所选浏览器配置，请重新选择。");
            try { using (Process.Start(info)) { } }
            catch (Exception) { throw new Notice("无法打开登录页面，请检查浏览器设置。"); }
        }
    }
}
