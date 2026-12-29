using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SlotDesk;

namespace SlotDeskTest
{
    internal static class ProbeTests
    {
        static string phase;
        static async Task Check(string stub, string root, string test, bool valid)
        {
            phase = test;
            string home = Directory.CreateDirectory(Path.Combine(root,test)).FullName;
            string cwd = Directory.CreateDirectory(Path.Combine(home,"空 临时目录")).FullName;
            using (var bridge = new Bridge(stub,home))
            using (var timeout = new CancellationTokenSource(5000))
            {
                await bridge.Connect(timeout.Token);
                if (test=="cancel") timeout.CancelAfter(200);
                ProbeReply reply;
                try { reply = await bridge.Probe("测试\n仅回答 OK",cwd,timeout.Token); }
                catch (OperationCanceledException) { if (test=="cancel") return; throw; }
                catch (Notice e)
                {
                    if (valid || test=="cancel" || e.Message.Contains("SENSITIVE") || e.Message.Contains("提前退出"))
                        throw new InvalidOperationException();
                    return;
                }
                if (!valid || reply.Text!="OK" || reply.Model!=(test=="unknown" ? null : "requested")
                    || reply.Effort!=(test=="unknown" ? null : "high")
                    || reply.FromModel!=(test=="last" ? "middle" : test=="early" ? "requested" : null)
                    || reply.ToModel!=(test=="last" ? "last" : test=="early" ? "early" : null))
                    throw new InvalidOperationException();
            }
        }
        static int Main(string[] args)
        {
            if (args.Length!=2 || !File.Exists(args[0]) || Path.GetFileName(args[0])!="ProbeStub.exe") return 2;
            try
            {
                var pass = new[]{"normal","unknown","early","last","snapshot"};
                var stop = new[]{"persistent","network","directory","sources","error","rpc-error","bad-json",
                    "tool","early-tool","request","snapshot-tool","interrupted","failed","empty","refusal","moderated","cancel"};
                foreach (var test in pass) Check(args[0],args[1],test,true).GetAwaiter().GetResult();
                foreach (var test in stop) Check(args[0],args[1],test,false).GetAwaiter().GetResult();
                Console.WriteLine("PASS: {0} simulated single-turn checks.",pass.Length+stop.Length);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("FAIL: {0} / {1}",phase,e.GetType().Name);
                return 1;
            }
        }
    }
}
