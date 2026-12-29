using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;

namespace SlotDesk
{
    partial class Desk
    {
        bool qualityOpen;
        void OpenQuality(int i)
        {
            if(slots.Count==0 || slots.Any(s=>s.Working)) return;
            if(i<0) i=Math.Max(0,slots.FindIndex(s=>s.Account.IsChat));
            var w=Child("模型检测",958,774);
            w.MinWidth=Math.Min(794,SystemParameters.WorkArea.Width-24);
            var panel=new QualityPanel(this,i);
            w.Content=panel.Body;
            w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                if(panel.Running) {e.Cancel=true;panel.Cancel();}
            };
            qualityOpen=true;
            try { w.ShowDialog(); }
            finally { qualityOpen=false; }
            foreach(int checkedIndex in panel.Queried) Start(checkedIndex,ActionKind.Refresh);
        }

        internal sealed class QualityPanel
        {
            readonly Desk desk;
            readonly StackPanel accounts=new StackPanel();
            readonly StackPanel details=new StackPanel();
            readonly ScrollViewer scroll=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            readonly Button route,quiz,cancel;
            readonly TextBlock status=Art.Text("",13,Art.Muted);
            internal readonly DockPanel Body=new DockPanel {Margin=new Thickness(24)};
            internal readonly HashSet<int> Queried=new HashSet<int>();
            int index;
            CancellationTokenSource running;
            internal bool Running {get{return running!=null;}}
            internal void Cancel(){if(running!=null) running.Cancel();}
            internal QualityPanel(Desk source,int selected)
            {
                desk=source;
                index=selected;
                var h=new DockPanel();
                h.Children.Add(Art.Text("模型检测",23,Art.Main,true));
                Art.DockTo(Body,h,Dock.Top);
                var note=Art.Text("每次仅检测所选账号的新请求，不会读取其他对话。检测结果不能证明所有请求的实际后端型号。",14,Art.Muted);
                note.TextWrapping=TextWrapping.Wrap;
                Art.Space(note,0,7,0,20);
                Art.DockTo(Body,note,Dock.Top);
                var bottom=new DockPanel();
                var buttons=Art.Row();
                route=Art.Btn("pulse","仅查路由",delegate{Run(true);},Art.Main);
                route.Background=Art.B("#2A3038");
                quiz=Art.Btn("terminal","降智检测 · 8 题",delegate{Run(false);},"#101918");
                quiz.Background=Art.B(Art.Accent[0]);
                quiz.FontWeight=FontWeights.SemiBold;
                cancel=Art.Btn("close","取消检测",Cancel,"#FFBAAC");
                cancel.Background=Art.B("#3B2927");
                Art.Space(route,0,0,10,0);
                buttons.Children.Add(route);buttons.Children.Add(quiz);buttons.Children.Add(cancel);
                Art.DockTo(bottom,buttons,Dock.Right);
                status.TextWrapping=TextWrapping.Wrap;
                status.LineHeight=21;
                Art.Space(status,0,0,14,0);
                bottom.Children.Add(status);
                Art.Space(bottom,0,19,0,0);
                Art.DockTo(Body,bottom,Dock.Bottom);
                var left=new ScrollViewer {Content=accounts,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Width=200};
                Art.Space(left,0,0,20,0);
                Art.DockTo(Body,left,Dock.Left);
                scroll.Content=details;
                Body.Children.Add(scroll);
                Draw(null);
            }

            static TextBlock Wrap(string text,int size,string color)
            {
                var t=Art.Text(text,size,color);
                t.TextWrapping=TextWrapping.Wrap;
                t.LineHeight=size+8;
                return t;
            }
            static void Line(Panel area,string label,string text,string color)
            {
                var line=new DockPanel();
                var l=Art.Text(label,13,Art.Muted);
                l.Width=99;
                Art.DockTo(line,l,Dock.Left);
                var val=Art.Text(text,14,color,true);
                val.ToolTip=text;
                line.Children.Add(val);
                Art.Space(line,0,4,0,4);
                area.Children.Add(line);
            }
            static string Summary(QualitySample c)
            {
                return c.Suite==QualitySample.RouteSuite?"仅查路由":
                    c.Correct==null?"答题未评分":"答对 "+c.Score+" / "+c.Correct.Length;
            }
            void Results(List<QualitySample> history)
            {
                var latest=history.FirstOrDefault();
                var box=Art.Box(Art.Card,13);
                box.Padding=new Thickness(18,14,18,14);
                var area=new StackPanel();
                box.Child=area;
                details.Children.Add(box);
                var title=new DockPanel();
                if(latest!=null)
                    Art.DockTo(title,Art.Text(latest.Time+"   ·   "+latest.Seconds+" 秒",12,Art.Muted),Dock.Right);
                title.Children.Add(Art.Text(latest==null?"请求路由":"最近一次请求",17,Art.Main,true));
                Art.Space(title,0,0,0,8);
                area.Children.Add(title);
                if(latest==null)
                {
                    area.Children.Add(Wrap("「仅查路由」发送一条简短请求。「降智检测」在一轮请求中发送 8 道固定小题，同时查看路由。",14,"#D0D7E0"));
                }
                else
                {
                    Line(area,"会话设置",latest.Setting,Art.Main);
                    Line(area,"服务端改道",latest.Route,latest.Routed?Art.Accent[0]:"#FFCA9D");
                    string evidence=latest.Routed ? "本轮收到 model/rerouted 事件，箭头右侧为服务端报告的目标模型。":
                        "本轮未收到明确的改道事件。会话配置无法证明后台实际使用了哪个模型。";
                    area.Children.Add(Wrap(evidence,13,Art.Muted));
                }
                var sample=history.FirstOrDefault(x=>x.Correct!=null);
                var head=Art.Text(sample==null?"降智检测   ·   暂无可评分记录":"最近一次有效小测   ·   "+Summary(sample),17,Art.Main,true);
                Art.Space(head,0,21,0,8);
                details.Children.Add(head);
                if(sample==null)
                {
                    details.Children.Add(Wrap("按题核对代码、逻辑和指令遵循能力。至少有 3 次同条件历史记录后，才与近期成绩比较。",14,Art.Muted));
                }
                else
                {
                    var compare=QualitySample.Comparison(history.SkipWhile(x=>x!=sample).ToList());
                    details.Children.Add(Wrap(compare,14,compare.StartsWith("低于")?"#FFC28E":Art.Accent[0]));
                    var matrix=new UniformGrid {Columns=4,Margin=new Thickness(0,12,0,6)};
                    for(int i=0;i<sample.Correct.Length;i++)
                    {
                        bool good=sample.Correct[i];
                        var badge=Art.Box(good?"#1B322F":"#382B25",7);
                        badge.Margin=new Thickness(0,0,6,6);
                        badge.Padding=new Thickness(8,9,8,9);
                        var t=Art.Text(QualityQuiz.Labels[i]+(good?"  对":"  错"),13,good?Art.Accent[0]:"#FFC199",true);
                        t.TextAlignment=TextAlignment.Center;
                        badge.ToolTip="第 "+(i+1)+" 题参考答案  "+QualityQuiz.Expected[i];
                        badge.Child=t;
                        matrix.Children.Add(badge);
                    }
                    details.Children.Add(matrix);
                    details.Children.Add(Wrap(sample.Time+"   ·   "+sample.Setting+"   ·   只比较同题库、同设置、相同改道记录的成绩。答题波动不等于模型降级。",12,Art.Muted));
                }
                var summary=Art.Text("本机记录   ·   "+history.Count+" / 20",15,Art.Main,true);
                Art.Space(summary,0,19,0,9);
                details.Children.Add(summary);
                if(history.Count==0) details.Children.Add(Wrap("仅在手动检测后保存摘要，不保存模型回复正文。",13,Art.Muted));
                foreach(var entry in history)
                {
                    var row=new DockPanel{Margin=new Thickness(0,7,0,7)};
                    var time=Art.Text(entry.Time,12,Art.Muted);
                    time.Width=129;
                    Art.DockTo(row,time,Dock.Left);
                    Art.DockTo(row,Art.Text(Summary(entry),13,Art.Main),Dock.Right);
                    string text=entry.Routed?entry.Route:(entry.Model??"未提供")+"  ·  路由未确认";
                    var val=Art.Text(text,13,entry.Routed?Art.Accent[0]:"#CDD4DE");
                    val.ToolTip=entry.Setting+"   ·   "+entry.Route+"   ·   "+entry.Seconds+" 秒";
                    Art.Space(val,0,0,9,0);
                    row.Children.Add(val);
                    details.Children.Add(Art.Rule());
                    details.Children.Add(row);
                }
            }

            void Draw(string error)
            {
                accounts.Children.Clear();
                for(int j=0;j<desk.slots.Count;j++)
                {
                    int i=j;
                    var p=desk.data.Slots[i];
                    var a=desk.slots[i].Account;
                    var b=Art.Btn(null,p.Name,delegate {index=i;Draw(null);},Art.Main);
                    b.IsEnabled=!Running;
                    b.Height=66;
                    b.Background=Art.B(i==index?"#203C37":Art.Card);
                    b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    var labels=new StackPanel();
                    labels.Children.Add(Art.Text(p.Name,15,i==index?Art.Accent[0]:Art.Main,true));
                    var email=Art.Text(a.IsChat?a.DisplayEmail(desk.showEmail):"未登录",12,Art.Muted);
                    Art.Space(email,0,4,0,0);
                    labels.Children.Add(email);
                    b.Content=labels;
                    Art.Space(b,0,0,5,7);
                    accounts.Children.Add(b);
                }
                var slot=desk.slots[index];
                var target=desk.data.Slots[index];
                bool ready=slot.Account.IsChat && target.Id!=null && slot.Error==null && !slot.Running &&
                    !slot.Working && desk.exe!=null && !slot.Account.Blocked;
                route.IsEnabled=quiz.IsEnabled=ready && !Running;
                route.Visibility=quiz.Visibility=Running?Visibility.Collapsed:Visibility.Visible;
                cancel.Visibility=Running?Visibility.Visible:Visibility.Collapsed;
                status.Foreground=Art.B(error!=null?"#FFC697":Art.Muted);
                status.Text=error??(Running?"等待官方 CLI 返回结果，最多 120 秒。取消后仍可能产生用量。":
                    !slot.Account.IsChat?"请先在总览登录此账号。":slot.Running?"请先结束该账号的 CLI 会话，以免将测试计入项目预算。":
                    !ready?"请先在首页刷新账号并检查额度状态。":
                    "点击任一检测按钮会向 Codex 发送 1 轮请求，消耗所选账号额度，也可能使用付费积分。");
                string id=QualitySample.AccountKey(target,slot.Account);
                details.Children.Clear();
                Results(target.Checks.Where(x=>id!=null && x.Identity==id).ToList());
                scroll.ScrollToTop();
            }

            async void Run(bool onlyRoute)
            {
                if(Running || !route.IsEnabled || desk.closing) return;
                var p=desk.data.Slots[index];
                var slot=desk.slots[index];
                var expected=slot.Account;
                int i=index;
                string error=null;
                running=CancellationTokenSource.CreateLinkedTokenSource(desk.stop.Token);
                running.CancelAfter(TimeSpan.FromSeconds(120));
                CancellationToken ct=running.Token;
                slot.Busy="正在检测模型";
                Draw(null);
                try
                {
                    var home=desk.data.Home(i);
                    Queried.Add(i);
                    var result=await Task.Run(()=>Measure(desk.exe,home,p,expected,onlyRoute,ct),ct);
                    ct.ThrowIfCancellationRequested();
                    var previous=p.Checks;
                    p.Checks=new[]{result}.Concat(previous).Take(20).ToList();
                    try {desk.data.Save();}
                    catch {p.Checks=previous;throw new Notice("检测完成，但无法保存结果，请检查本机目录权限。");}
                    if(!onlyRoute && result.Correct==null) error="未收到可评分的答案。仅保存路由记录，本次不计入成绩。";
                }
                catch(OperationCanceledException){error="检测已取消或超时，本次不计分。";}
                catch(TimeoutException){error="检测超时，本次不计分。";}
                catch(Notice e){error=e.Message;}
                catch(Exception){error="检测失败，请检查网络及官方 CLI 版本。本次不计分。";}
                finally
                {
                    running.Dispose();
                    running=null;
                    slot.Busy=null;
                    if(!desk.closing)
                    {
                        Draw(error);
                        desk.Render();
                    }
                }
            }
        }
    }
}
