using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SlotDesk
{
    public sealed class QualitySample
    {
        public string Suite {get;set;}
        public string Model {get;set;}
        public string Effort {get;set;}
        public string Time {get;set;}
        public int Seconds {get;set;}
        public bool[] Correct {get;set;}
        public string Identity {get;set;}
        public string FromModel {get;set;}
        public string ToModel {get;set;}
        public const string RouteSuite="route-1";
        [ScriptIgnore] public int Score {get{return Correct==null?0:Correct.Count(x=>x);}}
        [ScriptIgnore] public bool Routed {get{return !string.IsNullOrEmpty(FromModel)&&!string.IsNullOrEmpty(ToModel);}}
        [ScriptIgnore] public string Route {get{return Routed?FromModel+"  →  "+ToModel:"最终型号未确认";}}
        [ScriptIgnore] public string Setting {get{return (Model??"型号未披露")+"   ·   推理强度 "+(Effort??"默认（未披露）");}}

        internal static string AccountKey(Profile p,Account a)
        {
            string id=string.IsNullOrWhiteSpace(a.UserId)?a.Email:a.UserId;
            if (string.IsNullOrWhiteSpace(id)||string.IsNullOrEmpty(p.Id)) return null;
            using(var sha=SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(p.Id+"|"+id)));
        }

        internal static string Comparison(IList<QualitySample> history)
        {
            if(history.Count==0) return "还没有测试记录";
            var current=history[0];
            if(current.Correct==null) return "本次没有可比的答题得分";
            if(string.IsNullOrWhiteSpace(current.Model) ||
                current.Model=="unknown" || string.IsNullOrWhiteSpace(current.Identity))
                return "模型设置未确认，仅显示本次得分";
            var prior=history.Skip(1).Where(x=>x.Correct!=null && x.Identity==current.Identity && x.Suite==current.Suite &&
                x.FromModel==current.FromModel && x.ToModel==current.ToModel &&
                x.Model==current.Model && x.Effort==current.Effort && x.Correct.Length==current.Correct.Length)
                .Take(5).Select(x=>x.Score).OrderBy(x=>x).ToArray();
            int n=prior.Length;
            if (n<3) return "正在建立基准，还需 "+(3-n)+" 次同条件历史记录";
            double median=(prior[(n-1)/2]+prior[n/2])/2.0;
            double drop=median-current.Score;
            string label=drop>=2?"低于近期表现，建议复测":drop<=-2?"高于近期表现":"接近近期表现";
            return label+"   ·   前 "+n+" 次中位数 "+median.ToString("0.#")+" 题";
        }
    }

    partial class Desk
    {
        internal static QualitySample Evaluate(ProbeReply reply,string id,bool onlyRoute,int seconds)
        {
            var sample=new QualitySample { Suite=onlyRoute?QualitySample.RouteSuite:QualityQuiz.Version,
                Identity=id,Time=DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                Model=reply.Model,Effort=reply.Effort,FromModel=reply.FromModel,ToModel=reply.ToModel,Seconds=seconds };
            if (!onlyRoute)
            {
                try {sample.Correct=QualityQuiz.Grade(reply.Text);}
                catch(FormatException) { /* Preserve event metadata without counting an invalid test. */ }
            }
            return sample;
        }
        static async Task<QualitySample> Measure(string exe,string home,Profile p,Account expected,bool onlyRoute,CancellationToken ct)
        {
            string id=QualitySample.AccountKey(p,expected);
            if (id==null) throw new Notice("无法核对账号，请刷新登录状态。");
            string cwd=Path.Combine(Path.GetTempPath(),"Trio-Quiz-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(cwd);
            try
            {
                using(var bridge=new Bridge(exe,home))
                {
                    await bridge.Connect(ct).ConfigureAwait(false);
                    var actual=await bridge.Inspect(false,ct).ConfigureAwait(false);
                    if (!actual.IsChat || QualitySample.AccountKey(p,actual)!=id)
                        throw new Notice("账号已变化，请返回首页刷新后重试。");
                    var timer=Stopwatch.StartNew();
                    string prompt=onlyRoute?"仅回复 OK。不要调用工具或读取文件。":QualityQuiz.Prompt;
                    var reply=await bridge.Probe(prompt,cwd,ct).ConfigureAwait(false);
                    timer.Stop();
                    ct.ThrowIfCancellationRequested();
                    return Evaluate(reply,id,onlyRoute,(int)Math.Ceiling(timer.Elapsed.TotalSeconds));
                }
            }
            finally
            {
                // Only remove our newly-created directory if still empty.
                try {Directory.Delete(cwd,false);} catch(IOException){} catch(UnauthorizedAccessException){}
            }
        }
    }
}
