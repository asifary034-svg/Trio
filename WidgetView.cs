using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SlotDesk
{
    partial class Desk
    {
        internal sealed partial class QuotaWidget
        {
            const string Mint="#8DECCA", Lilac="#B7AEFF", Amber="#FFB17F", Quiet="#A4B0BA";
            const int RowHeight=38;
            static Brush Surface()
            {
                return new LinearGradientBrush(Art.B("#1E2B2E").Color,Art.B("#14171D").Color,
                    new Point(0,0),new Point(.52,.84));
            }

            static Button Tool(string key,string label,Action action,string tint=Quiet)
            {
                Button b=Art.Btn(key,"",action,tint,label);
                b.Height=b.Width=30;
                b.Padding=new Thickness(0);
                return b;
            }

            static FrameworkElement Brand()
            {
                var logo=new Canvas {Width=24,Height=24,VerticalAlignment=VerticalAlignment.Center};
                string[] colors={"#548E85","#76C6B5","#9AF2D9"};
                for(int j=0;j<3;j++) {
                    var layer=new Path {Data=Geometry.Parse("M1,6 L12,0 L23,6 L12,12Z"),
                        Stroke=Art.B("#1C272A"),StrokeThickness=1.35,Fill=Art.B(colors[j])};
                    Canvas.SetTop(layer,10-j*4.5);
                    logo.Children.Add(layer);
                }
                return logo;
            }

            static TextBlock Label(string text,double size=13,string ink=Quiet,bool bold=false)
            {
                return Art.Text(text,size,ink,bold);
            }

            // 重置时刻一过，旧的百分比便不再代表新周期。等待 CLI 提供下一份快照。
            internal static string Countdown(Period value,DateTime now)
            {
                if(value==null) return "未提供";
                if(!value.Reset.HasValue) return "重置时间未知";
                var span=value.Reset.Value-now;
                if(span<=TimeSpan.Zero) return "请刷新";
                if(span.TotalMinutes<1) return "不足 1 分";
                span=TimeSpan.FromMinutes(Math.Ceiling(span.TotalMinutes));
                if(span.TotalHours<1) return (int)span.TotalMinutes+" 分";
                if(span.TotalHours<24 && span.Minutes==0) return span.Hours+" 小时";
                if(span.TotalDays<1) return span.Hours+" 时 "+span.Minutes+" 分";
                return (int)span.TotalDays+" 天"+(span.Hours==0?"":" "+span.Hours+" 时");
            }
            static bool Due(Period p)
            {
                return p!=null && p.Reset.HasValue && p.Reset.Value<=DateTime.Now;
            }
            static bool Low(Profile p,Period q)
            {
                return q!=null && !Due(q) && p.Alert>0 && q.Remaining<=p.Alert;
            }
            static int? Amount(Period q) {return q==null || Due(q) ? (int?)null : q.Remaining;}
            static string Value(Period q) {return Amount(q).HasValue ? q.Remaining+"%" : "—";}
            static string Ink(Profile p,Period q,bool second)
            {
                return !Amount(q).HasValue?Quiet:Low(p,q)?Amber:second?Lilac:Mint;
            }
            internal static string Issue(Slot s)
            {
                if(s.Error!=null) return "刷新失败";
                if(!s.Account.IsChat) return s.Working?"连接中":"请检查登录";
                if(s.Account.Issue!=null || (s.Account.First==null && s.Account.Second==null))
                    return s.Account.Blocked?"用量受限":"暂无额度数据";
                return null;
            }
            bool Warning(int i)
            {
                Slot s=desk.slots[i];
                Profile p=desk.data.Slots[i];
                return s.Account.Blocked || (Issue(s)==null && (Low(p,s.Account.First) || Low(p,s.Account.Second)));
            }
            static string Hint(Profile p,Period q)
            {
                if(q==null) return "";
                string t=q.Label+"剩余 "+Value(q)+"    "+q.ResetText(DateTime.Now);
                if(q.Reset.HasValue && !Due(q) && p.Percent(p.Project)>0)
                    t+="\n当前项目约余 "+p.Ledger.Left(p.Project,p.Percent(p.Project),q)+" 个百分点";
                return t;
            }
            static FrameworkElement Dial(int i,Profile p,Slot s,int size)
            {
                var a=s.Account;
                bool ready=Issue(s)==null;
                return new QuotaDial(ready?Amount(a.First):null,ready?Amount(a.Second):null,
                    Ink(p,a.First,false),Ink(p,a.Second,true),i,size);
            }

            FrameworkElement TitleBar()
            {
                var row=new DockPanel {Height=34,Margin=new Thickness(14,9,9,6)};
                var buttons=Art.Row();
                var pin=Tool("pin",prefs.Pinned?"取消置顶":"保持置顶",Pin,prefs.Pinned?Mint:Quiet);
                if(prefs.Pinned) pin.Background=Art.B("#25413E");
                buttons.Children.Add(pin);
                buttons.Children.Add(Tool("fold","收起为迷你条",Fold));
                buttons.Children.Add(Tool("close","关闭悬浮窗",Close));
                Art.DockTo(row,buttons,Dock.Right);
                var title=Art.Row();
                title.Background=Brushes.Transparent;
                title.HorizontalAlignment=HorizontalAlignment.Stretch;
                title.Children.Add(Brand());
                var name=Label("Trio",19,Art.Main,true);
                Art.Space(name,7,-2,0,0);
                title.Children.Add(name);
                int warnings=visible.Count(Warning);
                if(warnings>0)
                {
                    var flag=Art.Btn(null,warnings+" 个预警",NextAlert,Amber,"点击查看下一个预警账号");
                    flag.Background=Art.B("#432F27");
                    flag.FontWeight=FontWeights.SemiBold;
                    flag.FontSize=12;
                    flag.Height=25;
                    flag.Padding=new Thickness(8,0,8,0);
                    Art.Space(flag,11,0,0,0);
                    title.Children.Add(flag);
                }
                else
                {
                    var text=Label("额度监控",12);
                    Art.Space(text,10,2,0,0);
                    title.Children.Add(text);
                }
                DragArea(title);
                row.Children.Add(title);
                return row;
            }
            static Border DetailLine(Profile p,Period q,bool second)
            {
                string tint=Ink(p,q,second);
                var line=new DockPanel {Height=28};
                var dot=new Ellipse{Fill=Art.B(tint),Width=7,Height=7,VerticalAlignment=VerticalAlignment.Center};
                Art.Space(dot,0,1,7,0);
                Art.DockTo(line,dot,Dock.Left);
                var label=Label(q.Label,13,"#D7DFE4");
                label.Width=51;
                Art.DockTo(line,label,Dock.Left);
                var percent=Label(Value(q),18,tint,true);
                percent.Width=48;
                Art.DockTo(line,percent,Dock.Left);
                var time=Art.Row();
                time.HorizontalAlignment=HorizontalAlignment.Right;
                time.Children.Add(Art.Icon("clock",13,Art.B(Quiet)));
                var countdown=Label(Countdown(q,DateTime.Now),12,Due(q)?Amber:Quiet);
                Art.Space(countdown,4,0,0,0);
                time.Children.Add(countdown);
                line.Children.Add(time);
                return new Border {Child=line,ToolTip=Hint(p,q),Background=Brushes.Transparent};
            }

            FrameworkElement FocusCard(int i)
            {
                var p=desk.data.Slots[i];
                var s=desk.slots[i];
                var a=s.Account;
                var card=Art.Box("#1D262C",14);
                card.Margin=new Thickness(12,3,12,11);
                card.Padding=new Thickness(10,10,14,10);
                card.BorderBrush=Art.B("#344249");
                card.BorderThickness=new Thickness(1);
                card.Background=new LinearGradientBrush(Art.B("#223739").Color,Art.B("#20232C").Color,23);
                var body=new DockPanel();
                var dial=Dial(i,p,s,92);
                Art.Space(dial,0,0,12,0);
                Art.DockTo(body,dial,Dock.Left);
                var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var heading=new DockPanel{Margin=new Thickness(0,0,0,5)};
                string badge=s.Working?"更新中":a.Blocked?"受限":s.Running?"运行中":a.Plan;
                if(!string.IsNullOrWhiteSpace(badge))
                {
                    var pill=Art.Box(a.Blocked?"#432F27":"#303B43",5);
                    pill.Child=Label(badge,11,a.Blocked?Amber:"#D4DDE4",true);
                    pill.Padding=new Thickness(6,2,6,2);
                    pill.MaxWidth=76;
                    Art.Space(pill,6,0,0,0);
                    Art.DockTo(heading,pill,Dock.Right);
                }
                var name=Label(p.Name,17,Art.Main,true);
                name.ToolTip=p.Name;
                heading.Children.Add(name);
                info.Children.Add(heading);
                string issue=Issue(s);
                if(issue!=null)
                {
                    var txt=Label(issue,14,Amber,true);
                    txt.ToolTip=s.Error??a.Issue;
                    info.Children.Add(txt);
                }
                else
                {
                    if(a.First!=null) info.Children.Add(DetailLine(p,a.First,false));
                    if(a.Second!=null) info.Children.Add(DetailLine(p,a.Second,true));
                }
                body.Children.Add(info);
                card.Child=body;
                Wheel(card);
                return card;
            }

            // 周期一律使用官方名称。不同账号周期不同时，用相对列名避免误标。
            string Column(bool second)
            {
                var names=visible.Select(i=>desk.slots[i]).Where(s=>Issue(s)==null)
                    .Select(s=>second?s.Account.Second:s.Account.First)
                    .Where(q=>q!=null).Select(q=>q.Label).Distinct().ToList();
                if(names.Count==1) return names[0]+"剩余";
                return second?"次周期剩余":"主周期剩余";
            }
            static FrameworkElement Bar(Period period,string color)
            {
                var bg=Art.Box("#364048",2.5);
                bg.Height=5;
                bg.Width=42;
                bg.VerticalAlignment=VerticalAlignment.Center;
                int? pct=Amount(period);
                if(pct>0)
                {
                    var fill=Art.Box(color,2.5);
                    fill.Width=Math.Max(2,42*pct.Value/100.0);
                    fill.HorizontalAlignment=HorizontalAlignment.Left;
                    bg.Child=fill;
                }
                return bg;
            }
            static FrameworkElement Cell(Profile p,Period q,bool second)
            {
                string ink=Ink(p,q,second);
                var cell=new DockPanel {Width=96,Background=Brushes.Transparent};
                if(q!=null) cell.ToolTip=Hint(p,q);
                var meter=Bar(q,ink);
                Art.Space(meter,14,1,0,0);
                Art.DockTo(cell,meter,Dock.Left);
                var val=Label(Value(q),13,Low(p,q)?Amber:Due(q)?Quiet:Art.Main,true);
                val.TextAlignment=TextAlignment.Right;
                cell.Children.Add(val);
                return cell;
            }
            FrameworkElement AccountRow(int i)
            {
                var p=desk.data.Slots[i];
                var s=desk.slots[i];
                bool picked=s==Selected;
                var btn=new Button{Height=RowHeight-2,Margin=new Thickness(0,1,0,1),
                    HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(9,0,10,0)};
                if(picked) btn.Background=Art.B("#29383C");
                var row=new DockPanel();
                string issue=Issue(s);
                if(issue==null)
                {
                    Art.DockTo(row,Cell(p,s.Account.Second,true),Dock.Right);
                    Art.DockTo(row,Cell(p,s.Account.First,false),Dock.Right);
                }
                else
                {
                    var msg=Label(issue,12,s.Working ? Quiet : Amber);
                    Art.DockTo(row,msg,Dock.Right);
                }
                var icon=Art.Icon("shape"+i%3,16,Art.B(Art.Accent[i%3]));
                Art.Space(icon,0,0,7,0);
                Art.DockTo(row,icon,Dock.Left);
                var text=Label(p.Name,13,picked?Mint:"#DBE2E5",picked);
                text.ToolTip=p.Name+(s.Running?"    ·    CLI 运行中":"")+(s.Account.Blocked?"    ·    用量受限":"");
                Art.Space(text,0,0,4,0);
                row.Children.Add(text);
                btn.Content=row;
                AutomationProperties.SetName(btn,"查看 "+p.Name+" "+(issue??(Hint(p,s.Account.First)+" "+Hint(p,s.Account.Second))));
                btn.Click+=delegate {Select(i);};
                return btn;
            }
            FrameworkElement Footer(int current)
            {
                var foot=new DockPanel{Height=43,Margin=new Thickness(9,2,10,3)};
                var main=Art.Btn("link","主窗口",MainWindow,"#D7E3E6","返回 Trio 主窗口");
                main.FontSize=13;
                main.Padding=new Thickness(9,0,9,0);
                main.Height=32;
                Art.DockTo(foot,main,Dock.Right);
                bool busy=desk.slots.Any(s=>s.Working);
                var refresh=Tool("refresh","刷新全部账号  (F5)",Refresh,Mint);
                refresh.IsEnabled=!busy;
                Art.DockTo(foot,refresh,Dock.Left);
                var state=desk.auto?"自动刷新":"手动刷新";
                if(current>=0 && Issue(Selected)==null)
                {
                    var a=Selected.Account;
                    if(Due(a.First) || Due(a.Second)) state="已到重置时间，请刷新";
                    else if(a.Updated.HasValue) state=a.Updated.Value.ToString("HH:mm")+" 更新   ·   "+state;
                }
                var status=Label(busy?"正在同步账号":state,12);
                status.ToolTip=desk.auto?"主窗口已开启每 2 分钟刷新":"可在主窗口开启自动刷新";
                Art.Space(status,4,0,0,0);
                foot.Children.Add(status);
                return foot;
            }
            FrameworkElement Panel(int current)
            {
                var content=new StackPanel();
                content.Children.Add(TitleBar());
                if(current>=0)
                {
                    content.Children.Add(FocusCard(current));
                    var headings=new DockPanel {Margin=new Thickness(22,0,23,4),Height=22};
                    bool scroll=visible.Count>5;
                    if(scroll) headings.Margin=new Thickness(22,0,
                        23+SystemParameters.VerticalScrollBarWidth,4);
                    foreach(bool second in new[]{true,false})
                    {
                        var label=Label(Column(second),12);
                        label.Width=96;
                        label.TextAlignment=TextAlignment.Right;
                        Art.DockTo(headings,label,Dock.Right);
                    }
                    headings.Children.Add(Label("账号  "+visible.Count,12));
                    content.Children.Add(headings);
                    var rows=new StackPanel();
                    foreach(int index in visible) rows.Children.Add(AccountRow(index));
                    scroller=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=scroll?ScrollBarVisibility.Visible:ScrollBarVisibility.Disabled,
                        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(11,0,11,9),
                        Height=Math.Min(5,visible.Count)*RowHeight};
                    if(scroll)
                    {
                        scroller.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar),desk.Screen.Resources["SlimBar"]);
                        scroller.ScrollToVerticalOffset(offset);
                    }
                    content.Children.Add(scroller);
                }
                else
                {
                    var empty=new StackPanel {Margin=new Thickness(18,16,18,23)};
                    empty.Children.Add(Label("还没有已登录的账号",17,Art.Main,true));
                    var desc=Label("在主窗口中连接账号，即可在此查看额度。");
                    Art.Space(desc,0,8,0,0);
                    empty.Children.Add(desc);
                    content.Children.Add(empty);
                }
                var line=Art.Rule();
                Art.Space(line,14,0,14,0);
                content.Children.Add(line);
                content.Children.Add(Footer(current));
                return content;
            }

            FrameworkElement Mini(int i)
            {
                var body=new DockPanel {Height=56,Margin=new Thickness(11,0,9,0)};
                Art.DockTo(body,Tool("unfold","展开额度悬浮窗",Fold,Art.Main),Dock.Right);
                var grip=new DockPanel {Background=Brushes.Transparent};
                DragArea(grip);
                body.Children.Add(grip);
                var graphic=i<0 ? Brand() : Dial(i,desk.data.Slots[i],Selected,36);
                Art.Space(graphic,0,0,10,0);
                Art.DockTo(grip,graphic,Dock.Left);
                if(i<0) {grip.Children.Add(Label("Trio  ·  等待登录",14,Art.Main,true));return body;}
                var p=desk.data.Slots[i];
                var a=Selected.Account;
                var box=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var name=new DockPanel();
                if(Warning(i)) Art.DockTo(name,Label("预警",11,Amber,true),Dock.Right);
                name.Children.Add(Label(p.Name,14,Art.Main,true));
                box.Children.Add(name);
                var values=Art.Row();
                Art.Space(values,0,2,0,0);
                string issue=Issue(Selected);
                if(issue!=null) values.Children.Add(Label(issue,12,Amber));
                else
                {
                    foreach(var q in new[]{a.First,a.Second})
                    {
                        if(q==null) continue;
                        var label=Label(q.Label+" "+Value(q),12,Ink(p,q,q==a.Second),true);
                        label.MaxWidth=75;
                        if(values.Children.Count>0) Art.Space(label,10,0,0,0);
                        values.Children.Add(label);
                    }
                }
                box.Children.Add(values);
                grip.Children.Add(box);
                return body;
            }
        }
    }
}
