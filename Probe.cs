using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace SlotDesk
{
    internal sealed class ProbeReply
    {
        public string Text, Model, Effort, FromModel, ToModel;
    }

    sealed partial class Bridge
    {
        const string ProbeFailed = "本次请求未正常完成，请检查账号状态后重试。";
        const string ProbeTools = "检测到工具或外部操作请求，已停止本次测试。";
        const string ProbePolicy = "无法确认临时会话的只读设置，已停止本次测试。";
        const string ProbeRefused = "请求被拒绝或回复不可用。";

        static string ProbePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new Notice(ProbePolicy);
            if (path.StartsWith(@"\\?\")) path = path.Substring(4);
            return Path.GetFullPath(path).TrimEnd('\\');
        }

        static bool ProbeReadOnly(Map sandbox)
        {
            return sandbox.S("type") == "readOnly" &&
                (sandbox.V("networkAccess") == null || object.Equals(sandbox.V("networkAccess"), false));
        }

        // Only names supplied by the server settings count as request metadata.
        static string ProbeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128) return null;
            foreach (char c in name) if (char.IsControl(c)) return null;
            return name;
        }

        static void ProbeItem(Map item, ProbeReply reply, bool completed)
        {
            switch (item.S("type"))
            {
                case "userMessage": case "reasoning": return;
                case "agentMessage":
                    var moderation = item.M("moderation");
                    var display = moderation.M("display").S("mode");
                    if (object.Equals(moderation.V("moderated"), true) || display == "hide" || display == "block"
                        || item.V("refusal") != null || item.S("status") == "refused")
                        throw new Notice(ProbeRefused);
                    string phase = item.S("phase");
                    if (completed && (phase == null || phase == "final_answer"))
                        reply.Text = item.S("text");
                    return;
                case "refusal": throw new Notice(ProbeRefused);
                default: throw new Notice(ProbeTools);
            }
        }

        static void ProbeTurn(Map turn, ProbeReply reply, bool completed)
        {
            string status = turn.S("status");
            if (status == "interrupted") throw new Notice("本次请求已中断。");
            if (turn.V("error") != null || (status != "completed" && (completed || status != "inProgress")))
                throw new Notice(ProbeFailed);
            var items = turn.V("items") as IList;
            if (items != null)
                foreach (object item in items) ProbeItem(item as Map, reply, true);
        }

        public async Task<ProbeReply> Probe(string prompt, string cwd, CancellationToken cancel)
        {
            string threadId = null, turnId = null;
            bool finished = false;
            try
            {
                cancel.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(prompt) || !Directory.Exists(cwd)
                    || Directory.GetFileSystemEntries(cwd).Length != 0)
                    throw new Notice("测试需要非空提示词和空的临时文件夹。");
                var start = await Call("thread/start", new {
                    cwd, ephemeral = true, approvalPolicy = "never", sandbox = "read-only",
                    developerInstructions = "Respond directly in plain text. Do not use any tools, inspect files, run commands, access the network, or delegate.",
                    config = new {
                        web_search = "disabled", project_doc_max_bytes = 0, instructions = "",
                        features = new {
                            shell_tool = false, unified_exec = false, multi_agent = false, apps = false,
                            hooks = false, memories = false, image_generation = false, code_mode = false
                        }
                    }
                }, cancel).ConfigureAwait(false);
                var thread = start.M("thread");
                threadId = thread.S("id");
                var sources = start.V("instructionSources") as IList;
                if (string.IsNullOrWhiteSpace(threadId) || !object.Equals(thread.V("ephemeral"), true)
                    || start.S("approvalPolicy") != "never" || !ProbeReadOnly(start.M("sandbox"))
                    || !string.Equals(ProbePath(cwd), ProbePath(start.S("cwd")), StringComparison.OrdinalIgnoreCase)
                    || (sources != null && sources.Count != 0))
                    throw new Notice(ProbePolicy);
                var reply = new ProbeReply {
                    Model = ProbeName(start.S("model")), Effort = ProbeName(start.S("reasoningEffort"))
                };
                cancel.ThrowIfCancellationRequested();
                int number = ++id;
                Send(new { id = number, method = "turn/start", @params = new {
                    threadId, approvalPolicy = "never",
                    sandboxPolicy = new { type = "readOnly", networkAccess = false },
                    input = new[] { new { type = "text", text = prompt } }
                }});

                // Notifications can precede the RPC response. Process them on the same
                // receive loop so an early tool request or completed item cannot be lost.
                var early = new Queue<Map>();
                DateTime deadline = DateTime.UtcNow.AddSeconds(25);
                while (!finished)
                {
                    Map frame = turnId != null && early.Count > 0 ? early.Dequeue()
                        : await Receive(deadline, cancel).ConfigureAwait(false);
                    string method = frame.S("method");
                    if (method == null)
                    {
                        if (turnId != null || frame.Number("id") != number) continue;
                        Map turn = frame.M("result").M("turn");
                        if (frame.V("error") != null || string.IsNullOrEmpty(turn.S("id"))) throw new Notice(ProbeFailed);
                        turnId = turn.S("id");
                        ProbeTurn(turn, reply, false);
                        deadline = DateTime.UtcNow.AddHours(1); // The caller sets the normal, shorter timeout.
                        continue;
                    }
                    Map p = frame.M("params");
                    if (p.S("threadId") != null && p.S("threadId") != threadId) continue;
                    string incoming = p.S("turnId") ?? p.M("turn").S("id");
                    if (turnId != null && incoming != null && incoming != turnId) continue;
                    if (frame.V("id") != null)
                    {
                        Send(new { id = frame.V("id"), error = new { code = -32601, message = "Unsupported request" } });
                        throw new Notice(ProbeTools);
                    }
                    if (turnId == null)
                    {
                        // Until the RPC acknowledges the turn ID, no event can attest to its route.
                        if (method.EndsWith("/delta", StringComparison.Ordinal)) continue;
                        if (early.Count >= 256) throw new Notice(ProbeFailed);
                        early.Enqueue(frame);
                        continue;
                    }
                    if (method == "error" || method == "thread/closed" || p.M("status").S("type") == "systemError")
                        throw new Notice(ProbeFailed);
                    if (method.StartsWith("hook/", StringComparison.Ordinal)
                        || method.StartsWith("item/commandExecution/", StringComparison.Ordinal)
                        || method.StartsWith("item/fileChange/", StringComparison.Ordinal)
                        || method.StartsWith("item/mcpToolCall/", StringComparison.Ordinal)
                        || method.StartsWith("item/autoApprovalReview/", StringComparison.Ordinal))
                        throw new Notice(ProbeTools);
                    if (p.S("threadId") != threadId) continue;
                    if (method == "thread/settings/updated")
                    {
                        var settings = p.M("threadSettings");
                        if (settings.S("approvalPolicy") != "never" || !ProbeReadOnly(settings.M("sandboxPolicy")))
                            throw new Notice(ProbePolicy);
                        continue;
                    }
                    if (method == "model/rerouted" && p.S("turnId") == turnId)
                    {
                        string from = ProbeName(p.S("fromModel")), to = ProbeName(p.S("toModel"));
                        if (from != null && to != null)
                        {
                            reply.FromModel = from;
                            reply.ToModel = to;
                        }
                    }
                    else if ((method == "item/started" || method == "item/completed") && p.S("turnId") == turnId)
                        ProbeItem(p.M("item"), reply, method == "item/completed");
                    else if ((method == "turn/started" || method == "turn/completed") && p.M("turn").S("id") == turnId)
                    {
                        finished = method == "turn/completed";
                        ProbeTurn(p.M("turn"), reply, finished);
                    }
                }
                cancel.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(reply.Text)) throw new Notice(ProbeRefused);
                return reply;
            }
            catch (OperationCanceledException) { throw; }
            catch (TimeoutException) { throw; }
            catch (Notice) { throw; }
            catch (Exception) { throw new Notice(ProbeFailed); }
            finally
            {
                if (!finished && threadId != null && turnId != null)
                {
                    try { Send(new { id = ++id, method = "turn/interrupt", @params = new { threadId, turnId } }); }
                    catch (Exception) { } // Caller always disposes the one-shot bridge.
                }
            }
        }
    }
}
