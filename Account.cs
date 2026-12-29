using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Globalization;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace SlotDesk
{
    internal class Notice : Exception
    {
        public Notice(string text) : base(text) { }
    }

    static class Json
    {
        public static object V(this Map source, string name)
        {
            object value;
            return source != null && source.TryGetValue(name, out value) ? value : null;
        }
        public static Map M(this Map source, string name) { return source.V(name) as Map; }
        public static string S(this Map source, string name) { return source.V(name) as string; }
        public static long? Number(this Map source, string key)
        {
            object value = source.V(key);
            if (value is int || value is long) return Convert.ToInt64(value);
            return null;
        }
    }

    sealed class Period
    {
        public int Remaining;
        public string Label;
        public DateTime? Reset;

        public static Period Read(Map part, string fallback)
        {
            long? used = part.Number("usedPercent");
            if (used == null || used < 0) return null;
            long minutes = part.Number("windowDurationMins") ?? 0;
            var p = new Period { Remaining = (int)Math.Max(0L, 100L - used.Value), Label = fallback };
            if (minutes == 10080) p.Label = "每周";
            else if (minutes > 0 && minutes % 1440 == 0) p.Label = (minutes/1440) + " 天";
            else if (minutes > 0 && minutes % 60 == 0) p.Label = (minutes/60) + " 小时";
            else if (minutes > 0) p.Label = minutes + " 分钟";
            long? ts = part.Number("resetsAt");
            if (ts > 0 && ts < 253402214400L)
                p.Reset = DateTimeOffset.FromUnixTimeSeconds(ts.Value).LocalDateTime;
            return p;
        }

        public string ResetText(DateTime now)
        {
            if (!Reset.HasValue) return "未提供重置时间";
            var when = Reset.Value;
            if (when <= now) return "已到重置时间，请刷新";
            var date = when.Date == now.Date ? "今天" :
                       when.Date == now.Date.AddDays(1) ? "明天" : when.ToString("M 月 d 日");
            return date + " " + when.ToString("HH:mm") + " 重置";
        }
    }

    sealed class Account
    {
        public bool SignedIn, IsChat, Blocked;
        public string Email, Plan, UserId, Issue, Credits;
        public Period First, Second;
        public DateTime? Updated;

        public string DisplayEmail(bool show)
        {
            if (string.IsNullOrWhiteSpace(Email)) return IsChat ? "ChatGPT 账号" : "其他登录方式";
            if (show) return Email;
            int at = Email.LastIndexOf('@');
            return at < 1 ? "••••••" : StringInfo.GetNextTextElement(Email) + "•••" + Email.Substring(at);
        }
        public static Account Read(Map result)
        {
            var obj = result.M("account");
            if (obj == null) return new Account();
            var chat = obj.S("type") == "chatgpt";
            return new Account {
                SignedIn = true, IsChat = chat, Email = obj.S("email"),
                UserId = result.S("userId"), Plan = chat ? PlanName(obj.S("planType")) : "其他",
                Issue = chat ? null : "仅支持 ChatGPT 登录，请在账号菜单中退出后重试。"
            };
        }
        static string PlanName(string plan)
        {
            if (string.IsNullOrWhiteSpace(plan) || plan == "unknown") return "ChatGPT";
            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(plan.Replace('_', ' '));
        }
        public void ReadLimits(Map result)
        {
            var bucket = result.M("rateLimitsByLimitId").M("codex") ?? result.M("rateLimits");
            First = Period.Read(bucket.M("primary"), "主周期");
            Second = Period.Read(bucket.M("secondary"), "次周期");
            if (bucket.S("planType") != null && bucket.S("planType") != "unknown")
                Plan = PlanName(bucket.S("planType"));
            Blocked = object.Equals(result.V("ordinaryUsageAllowed"), false)
                || !string.IsNullOrEmpty(bucket.S("rateLimitReachedType"))
                || object.Equals(bucket.V("spendControlReached"), true);
            Map credits = bucket.M("credits");
            decimal amount;
            if (object.Equals(credits.V("unlimited"), true)) Credits = "不限量";
            else if (decimal.TryParse(credits.S("balance"), NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
                Credits = amount.ToString("0.##", CultureInfo.InvariantCulture);
            if (First == null && Second == null) Issue = "官方暂未提供此账号的额度周期。";
            Updated = DateTime.Now;
        }
    }

    // Short-lived stdio sessions. Only account metadata is retained while the window is open.
    sealed partial class Bridge : IDisposable
    {
        readonly Process proc;
        readonly StreamWriter input;
        readonly JavaScriptSerializer serializer = new JavaScriptSerializer();
        int id;
        readonly string home;
        public Bridge(string path, string dir)
        {
            home = dir;
            var info = Launcher.Info(path, home, "app-server --listen stdio://");
            info.RedirectStandardInput = info.RedirectStandardOutput = info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            proc = Process.Start(info);
            try
            {
                // Never echo diagnostics, login URLs or raw server payloads to logs or the UI.
                proc.BeginErrorReadLine();
                input = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false));
                input.AutoFlush = true;
                input.NewLine = "\n";
            }
            catch { Dispose(); throw; }
        }

        void Send(object message) { input.WriteLine(serializer.Serialize(message)); }
        async Task<Map> Receive(DateTime deadline, CancellationToken cancel)
        {
            int ms = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
            if (ms <= 0) throw new TimeoutException();
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                var next = proc.StandardOutput.ReadLineAsync();
                var done = await Task.WhenAny(next, Task.Delay(ms, stop.Token)).ConfigureAwait(false);
                stop.Cancel();
                cancel.ThrowIfCancellationRequested();
                if (done != next) throw new TimeoutException();
                var raw = await next.ConfigureAwait(false);
                if (raw == null) throw new Notice("Codex CLI 提前退出，请检查版本后重试。");
                return serializer.Deserialize<Map>(raw) ?? new Map();
            }
        }

        async Task<Map> Call(string method, object args, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            int number = ++id;
            var msg = new Map { {"id", number}, {"method", method} };
            if (args != null) msg["params"] = args;
            Send(msg);
            DateTime deadline = DateTime.UtcNow.AddSeconds(25);
            while (true)
            {
                var item = await Receive(deadline, cancel).ConfigureAwait(false);
                if (item.Number("id") != number || item.ContainsKey("method")) continue;
                if (item.M("error") != null || item.M("result") == null)
                {
                    var error = item.M("error").S("message") ?? "";
                    if (error.IndexOf("device limit", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new Notice("已达到设备登录限制，请查看官方说明。");
                    if (error.Contains("401") || error.IndexOf("unauthorized", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new Notice("登录已过期，请在账号菜单中退出后重新登录。");
                    throw new Notice(method == "account/rateLimits/read" ? "额度读取失败，请检查网络后刷新。" : "官方 CLI 未完成操作，请刷新或更新 CLI。");
                }
                return item.M("result");
            }
        }

        public async Task Connect(CancellationToken cancel)
        {
            var init = await Call("initialize", new { clientInfo =
                new {name = "trio_local", title = "Trio", version = "1.3.0"} }, cancel).ConfigureAwait(false);
            string reported = init.S("codexHome");
            if (!string.IsNullOrWhiteSpace(reported))
            {
                if (reported.StartsWith(@"\\?\")) reported = reported.Substring(4);
                if (!string.Equals(Path.GetFullPath(home).TrimEnd('\\'), Path.GetFullPath(reported).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    throw new Notice("CLI 返回了其他账号目录，已停止操作。");
            }
            Send(new {method = "initialized"});
        }

        public async Task<Account> Inspect(bool limits, CancellationToken cancel)
        {
            var a = Account.Read(await Call("account/read", new {refreshToken = false}, cancel).ConfigureAwait(false));
            if (!limits || !a.IsChat) return a;
            try { a.ReadLimits(await Call("account/rateLimits/read", null, cancel).ConfigureAwait(false)); }
            catch (Notice e) { a.Issue = e.Message; }
            catch (TimeoutException) { a.Issue = "额度查询超时，请检查网络后刷新。"; }
            return a;
        }

        internal static bool SafeUrl(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps
                && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo)
                && (uri.Host == "auth.openai.com" || uri.Host == "auth.chatgpt.com" || uri.Host == "chatgpt.com");
        }

        public async Task Login(Action<string> browser, CancellationToken cancel)
        {
            var start = await Call("account/login/start", new {type="chatgpt"}, cancel).ConfigureAwait(false);
            var key = start.S("loginId");
            bool ended = false;
            try
            {
                if (string.IsNullOrEmpty(key) || !SafeUrl(start.S("authUrl")))
                    throw new Notice("登录地址无法验证，已停止。请更新官方 CLI。");
                cancel.ThrowIfCancellationRequested();
                browser(start.S("authUrl"));
                var deadline = DateTime.UtcNow.AddMinutes(5);
                while (true)
                {
                    var item = await Receive(deadline, cancel).ConfigureAwait(false);
                    if (item.S("method") != "account/login/completed") continue;
                    var detail = item.M("params");
                    if (detail.S("loginId") != key) continue;
                    ended = true;
                    if (object.Equals(detail.V("success"), true)) return;
                    if ((detail.S("error") ?? "").IndexOf("device limit", StringComparison.OrdinalIgnoreCase) >= 0)
                        throw new Notice("已达到设备登录限制，请查看官方说明。");
                    throw new Notice("授权未完成，请检查浏览器提示后重试。");
                }
            }
            finally
            {
                if (!ended && !string.IsNullOrEmpty(key))
                {
                    try { Send(new { id=++id, method="account/login/cancel", @params=new {loginId=key} }); }
                    catch (IOException) { }
                }
            }
        }
        public async Task Logout(CancellationToken cancel)
        {
            await Call("account/logout", null, cancel).ConfigureAwait(false);
        }
        public void Dispose()
        {
            try
            {
                if (input != null) input.Close();
            }
            catch { }
            try { if (!proc.WaitForExit(1100)) proc.Kill(); } catch { }
            proc.Dispose();
        }
    }
}
