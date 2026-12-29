using System;
using System.IO;
using SlotDesk;

namespace SlotDeskTest
{
    internal static class BrowserChoiceTests
    {
        const string Url = "https://auth.openai.com/oauth/authorize?client_id=test&scope=openid%20email&state=a%2Bb";
        static int checks;

        static void Check(bool condition)
        {
            if (!condition) throw new InvalidOperationException("Check " + (checks + 1));
            ++checks;
        }

        static void Reject(BrowserChoice choice, string url)
        {
            try { choice.StartInfo(url); }
            catch (Notice) { ++checks; return; }
            throw new InvalidOperationException("Unexpected acceptance");
        }

        // Build empty fixtures under a new test directory. Never invoke Process.Start.
        static void Install(string root, string vendor, string filename)
        {
            string folder = Directory.CreateDirectory(Path.Combine(root, vendor, "Application")).FullName;
            using (File.Create(Path.Combine(folder, filename))) { }
        }

        static int Main(string[] args)
        {
            if (args.Length != 1 || !Path.IsPathRooted(args[0])) return 2;
            try
            {
                string test = Path.Combine(args[0], Guid.NewGuid().ToString("N"));
                string local = Path.Combine(test, "本机 用户");
                string programs = Path.Combine(test, "应用程序 & 浏览器");
                string alt = Path.Combine(test, "程序 x86");
                string edge = @"Microsoft\Edge", chrome = @"Google\Chrome", brave = @"BraveSoftware\Brave-Browser";
                string data = Path.Combine(local, edge, "User Data");
                foreach (string name in new[]{"Profile 10", "Profile 2", "Default", "Profile 01",
                    "Profile none", "Profile 4 --test", "System Profile", "Guest Profile"})
                    Directory.CreateDirectory(Path.Combine(data, name));
                Directory.CreateDirectory(Path.Combine(local, chrome, "User Data", "Default"));
                Check(BrowserChoice.Scan(local, programs, alt, local).Count == 1);
                Install(alt, edge, "msedge.exe");
                Install(programs, chrome, "chrome.exe");
                Install(local, brave, "brave.exe");
                Check(BrowserChoice.Scan(local, programs, alt, local).Count == 5);
                Directory.CreateDirectory(Path.Combine(local, brave, "User Data", "Profile 1"));
                var choices = BrowserChoice.Scan(local, programs, alt, local, local);
                Check(choices.Count == 6 && choices[0].IsDefault && !choices[1].IsDefault);
                Check(choices[1].Browser == "Microsoft Edge" && choices[1].Profile == "Default");
                Check(choices[2].Profile == "Profile 2" && choices[3].Profile == "Profile 10");
                Check(choices[4].Browser == "Google Chrome" && choices[5].Browser == "Brave");
                foreach (var name in new[]{null,"","..","Default\\..","profile 1","Profile 1a","Profile 1\n",
                    "Profile 01","Profile 0","Profile +2","Profile -3","Profile ３","Profile 2\" --guest",
                    "Profile 4\\..","Profile 2147483648","Profile 1\0"})
                    Check(BrowserChoice.ProfileNumber(name) < 0);
                var system = choices[0].StartInfo(Url);
                Check(system.UseShellExecute && system.FileName == Url && system.Arguments == "");
                var direct = choices[2].StartInfo(Url);
                Check(!direct.UseShellExecute && direct.FileName == Path.Combine(alt,edge,"Application","msedge.exe"));
                Check(direct.Arguments == "--profile-directory=\"Profile 2\" \"" + Url + "\"");
                Check(choices[4].StartInfo("https://auth.chatgpt.com/authorize?x=y").FileName ==
                    Path.Combine(programs,chrome,"Application","chrome.exe"));
                Check(choices[5].StartInfo("https://chatgpt.com:443/oauth/authorize?x=y").FileName ==
                    Path.Combine(local,brave,"Application","brave.exe"));
                foreach (string unsafeUrl in new[]{null,"","file:///C:/Windows/notepad.exe","http://auth.openai.com/oauth/authorize?a",
                    "https://auth.openai.com.evil.test/oauth/authorize?a","https://user@auth.openai.com/oauth/authorize?a",
                    "https://@auth.openai.com/oauth/authorize?a","https://auth.openai.com:8443/oauth/authorize?a",
                    "https://auth.openai.com/not-login?a","https://auth.openai.com/oauth/authorize","https://chatgpt.com/?redirect=x",
                    Url+" --guest",Url+"\"",Url+"'",Url+"\t",Url+"\n",Url+"#anchor",Url+"\\",Url+"%22",Url+"%0D%0A",
                    Url+"%00",Url+"%27",Url+"%5C",Url+"%E2%80%A8",Url+"\u0001"})
                {
                    Reject(choices[0], unsafeUrl);
                    Reject(choices[1], unsafeUrl);
                }
                Directory.Move(Path.Combine(data,"Profile 2"), Path.Combine(data,"removed"));
                Reject(choices[2],Url);
                Directory.Move(Path.Combine(local,brave,"Application"),Path.Combine(local,brave,"removed"));
                Reject(choices[5],Url);
                var installed = BrowserChoice.Discover();
                Check(installed.Count > 0 && installed[0].IsDefault);
                Console.WriteLine("PASS: {0} browser checks. Installed profiles (excluding Windows default):", checks);
                foreach (string name in new[] {"Microsoft Edge","Google Chrome","Brave"})
                    Console.WriteLine("{0}: {1}",name,installed.FindAll(c => c.Browser == name).Count);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL after {0} checks ({1})",checks,ex.GetType().Name);
                return 1;
            }
        }
    }
}
