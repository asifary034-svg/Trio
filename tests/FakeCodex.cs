using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace SlotDeskTest
{
    // Local JSONL fixture. No credentials, files, browser launches, or network access.
    internal static class FakeCodex
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static readonly string Scenario = Environment.GetEnvironmentVariable("TRIO_CASE") ?? "";
        private const string LoginId = "11111111-2222-4333-8444-555555555555";
        private static bool signedOut = Scenario == "empty" || Scenario == "browser" ||
            Scenario == "cancel-browser" || Scenario == "limit-browser";
        private static readonly string Identity = Scenario == "browser" ?
            Path.GetFileName(Environment.GetEnvironmentVariable("CODEX_HOME")).Substring(8,8) : "demo";
        private static bool apiKey = Scenario == "api";
        private static bool pending;

        private static void Send(object message)
        {
            Console.WriteLine(Json.Serialize(message));
            Console.Out.Flush();
        }

        private static void Reply(object id, object result)
        {
            Send(new { id, result });
        }

        private static void Notify(string method, object data)
        {
            Send(new { method, @params = data });
        }

        private static object Account()
        {
            if (signedOut) return null;
            if (apiKey) return new { type = "apiKey" };
            return new
            {
                type = "chatgpt", email = Identity+"@example.invalid",
                planType = "plus"
            };
        }

        private static object Window(int usedPercent, int minutes, long resetsAt)
        {
            return new { usedPercent, windowDurationMins = minutes, resetsAt };
        }

        private static void RateLimits(object id)
        {
            if (Scenario == "failure")
            {
                Send(new { id, error = new { code = -32603, message = "SECRET_SHOULD_NOT_LEAK" } });
                return;
            }
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var legacy = new
            {
                limitId = "codex", planType = "plus",
                primary = Window(90, 300, now + 3600), secondary = (object)null
            };
            if (Scenario == "legacy")
            {
                Reply(id, new { rateLimits = legacy });
                return;
            }
            var codex = new
            {
                limitId = "codex", planType = "plus",
                primary = Window(24, 300, now + 7200),
                secondary = Window(51, 10080, now + 172800)
            };
            Reply(id, new { rateLimits = legacy, rateLimitsByLimitId = new { codex },
                ordinaryUsageAllowed = Scenario != "denied" });
        }

        private static void StartLogin(object id)
        {
            pending = true;
            string authUrl = Scenario == "malicious"
                ? "https://auth.openai.com.example.invalid/fake"
                : "https://auth.openai.com/fake";
            Reply(id, new { type = "chatgpt", loginId = LoginId, authUrl });
            if (Scenario == "pending" || Scenario == "cancel-browser") return;
            pending = false;
            Notify("account/login/completed", new { loginId = "another-login", success = false, error = "Ignore" });
            if (Scenario == "device" || Scenario == "limit-browser")
            {
                Notify("account/login/completed", new { loginId = LoginId, success = false, error = "Device limit SECRET_SHOULD_NOT_LEAK" });
                return;
            }
            signedOut = apiKey = false;
            Notify("account/login/completed", new { loginId = LoginId, success = true, error = (string)null });
        }

        private static void Handle(Dictionary<string, object> input)
        {
            object method, id;
            if (!input.TryGetValue("method", out method) || !input.TryGetValue("id", out id)) return;
            if ((string)method == "initialized") return;
            Notify("fixture/unrelated", new { test = true });
            switch ((string)method)
            {
                case "initialize":
                    Reply(id, new
                    {
                        userAgent = "fake-codex/1.0",
                        codexHome = Scenario == "mismatch" ? Path.Combine(Environment.CurrentDirectory, "other")
                                                           : Environment.GetEnvironmentVariable("CODEX_HOME"),
                        platformFamily = "windows", platformOs = "windows"
                    });
                    break;
                case "account/read":
                    Reply(id, new { account = Account(), requiresOpenaiAuth = true,
                        userId = signedOut || apiKey ? null : "user-"+Identity+"-001" });
                    break;
                case "account/rateLimits/read":
                    RateLimits(id);
                    break;
                case "account/login/start":
                    StartLogin(id);
                    break;
                case "account/login/cancel":
                    Reply(id, new { status = pending ? "canceled" : "notFound" });
                    if (pending)
                    {
                        pending = false;
                        Notify("account/login/completed", new { loginId = LoginId, success = false, error = "Canceled" });
                    }
                    break;
                case "account/logout":
                    signedOut = true;
                    Reply(id, new { });
                    break;
                default:
                    Send(new { id, error = new { code = -32601, message = "Method not found" } });
                    break;
            }
        }

        public static void Main(string[] args)
        {
            // The GUI launcher redirects both streams without allocating a console.
            Console.SetIn(new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)));
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
            if (Array.IndexOf(args, "--help") >= 0)
            {
                Console.WriteLine("Fake Codex CLI (test fixture)\n  --no-daemon\n  app-server --listen stdio://");
                return;
            }
            string line;
            while ((line = Console.ReadLine()) != null)
            {
                if (!String.IsNullOrWhiteSpace(line))
                    Handle(Json.Deserialize<Dictionary<string, object>>(line));
            }
        }
    }
}
