using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Input;
using System.Threading;
using System.Linq;

namespace SlotDesk
{
    sealed class Slot
    {
        public Account Account=new Account();
        public string Busy, Error;
        public CancellationTokenSource Cancel;
        public bool Running, FinishPending, Alerted, VerifiedEmpty;
        public bool LoggingIn { get { return Cancel != null; } }
        public bool Working { get { return Busy != null; } }
    }

    partial class Desk
    {
        public readonly Grid Screen = Art.Screen();
        readonly Store data;
        readonly Window owner;
        readonly UniformGrid cards;
        readonly List<Slot> slots = new List<Slot>();
        readonly Button refresh, privacy, usage, help, add, assign, watch;
        bool auto, compact, preferCompact;
        readonly Button view,choose,quality;
        string exe;
        bool showEmail, closing;
        readonly List<Action> tick = new List<Action>();
        public Desk(Store store, Window window, string path)
        {
            data=store;
            preferCompact=store.Slots.Count>3;
            foreach (var p in data.Slots) slots.Add(new Slot());
            owner=window;
            exe=path;
            cards=Get<UniformGrid>("Cards");
            refresh=Get<Button>("Refresh");
            add=Get<Button>("Add");
            assign=Get<Button>("Assign");
            watch=Get<Button>("Watch");
            quality=Get<Button>("Quality");
            Art.Content(quality,"pulse","模型检测","路由检测与降智检测");
            quality.Click+=delegate{OpenQuality(-1);};
            view=Get<Button>("ViewMode");
            choose=Get<Button>("ChooseAccount");
            Art.Content(choose,"terminal","按项目选账号","为项目选择账号，打开新的 Codex CLI 会话");
            choose.Click+=delegate{ChooseAccount();};
            view.Click+=delegate{preferCompact=!preferCompact;Reflow();};
            Art.Content(assign,"budget","额度分配");
            Art.Content(add,"browser","从浏览器添加","从已有浏览器登录添加账号，或新增空卡片");
            add.Click+=delegate { OpenBrowser(-1); };
            assign.Click+=delegate { Allocation(); };
            watch.Click+=delegate { ToggleAuto(); };
            privacy=Get<Button>("Privacy");
            usage=Get<Button>("Usage");
            help=Get<Button>("Help");
            SetupWidget();
            Art.Content(help,"help","使用说明");
            Art.Content(usage,"link","官方用量页","在浏览器中打开官方用量页，使用浏览器当前账号");
            privacy.Click+=delegate {showEmail=!showEmail; Render();};
            help.Click+=delegate { Help(); };
            usage.Click+=delegate { Visit("https://chatgpt.com/codex/settings/usage"); };
            refresh.Click+=delegate { RefreshAll(); };
            Screen.SizeChanged+=delegate { Reflow(); };
            Screen.PreviewKeyDown+=delegate(object sender, KeyEventArgs args)
            {
                if (args.Key==Key.F8)
                {
                    if(!args.IsRepeat) ToggleWidget();
                    args.Handled=true;
                }
                else if (args.Key==Key.F5 || (args.Key==Key.R && Keyboard.Modifiers==ModifierKeys.Control))
                {
                    RefreshAll();
                    args.Handled=true;
                }
            };
            Render();
        }

        T Get<T>(string name) where T:FrameworkElement { return (T)Screen.FindName(name); }
        void Reflow()
        {
            double w=Screen.ActualWidth;
            bool next=w>=920 && preferCompact;
            view.Visibility=w>=920?Visibility.Visible:Visibility.Collapsed;
            cards.Columns=next ? 1 : w>=942 ? 3 : w>=666 ? 2 : 1;
            if (next!=compact) {compact=next;Render();}
            var vis=w>845 ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("Product").Visibility=Get<Border>("Sep").Visibility=vis;
            Art.Content(help,"help",w<740?"":"使用说明","使用说明");
            Get<TextBlock>("Count").Visibility=w>=838 ? Visibility.Visible : Visibility.Collapsed;
            var spacing=new Thickness(w<760?4:14,0,w<760?4:14,0);
            add.Padding=assign.Padding=refresh.Padding=choose.Padding=spacing;
        }
        bool Duplicate(int i)
        {
            var a=slots[i].Account;
            for (int j=0; j<slots.Count; ++j)
            {
                if (j==i || !slots[j].Account.SignedIn) continue;
                var b=slots[j].Account;
                if ((!string.IsNullOrEmpty(a.UserId) && a.UserId==b.UserId) ||
                    (!string.IsNullOrEmpty(a.Email) && string.Equals(a.Email,b.Email,StringComparison.OrdinalIgnoreCase)))
                    return true;
            }
            return false;
        }
        public void UpdateTime()
        {
            foreach (var item in tick) item();
            if(widget!=null) widget.Sync(false);
        }
        internal void Render()
        {
            tick.Clear();
            cards.Children.Clear();
            for(int i=0;i<slots.Count;i++) cards.Children.Add(Card(i));
            Get<TextBlock>("NoCards").Visibility=slots.Count==0?Visibility.Visible:Visibility.Collapsed;
            int count=slots.Count(s=>s.Account.SignedIn);
            Get<TextBlock>("Count").Text=string.Format("已登录  {0} / {1}",count,slots.Count);
            bool working=slots.Any(s=>s.Working);
            Art.Content(privacy,showEmail?"hide":"eye",showEmail?"隐藏邮箱":"显示邮箱");
            Art.Content(view,compact?"grid":"table","",compact?"卡片视图":"紧凑列表");
            Art.Content(refresh,"refresh",exe==null?"检测 CLI":working?"正在处理":"刷新额度","刷新全部账号  (Ctrl+R)");
            refresh.IsEnabled=!working;
            add.IsEnabled=!working;
            assign.IsEnabled=!working && slots.Count>0;
            choose.IsEnabled=!working && slots.Count>0;
            quality.IsEnabled=!working && slots.Count>0;
            Art.Content(watch,"clock",auto?"自动刷新中":"自动刷新",auto?"停止每 2 分钟刷新":"每 2 分钟刷新一次，关闭程序即停止");
            var alertNames=data.Slots.Where((p,i)=>p.Low(slots[i].Account)).Select(p=>p.Name).ToArray();
            Get<Border>("Banner").Visibility=alertNames.Length==0 ? Visibility.Collapsed:Visibility.Visible;
            Get<TextBlock>("Warning").Text="已达到额度预警线     "+string.Join("、",alertNames)+"    ·    当前会话不受影响";
            var footer=Get<TextBlock>("Footer");
            var indicator=Get<System.Windows.Shapes.Ellipse>("Indicator");
            if (exe==null)
            {
                footer.Text="未找到 codex.exe，请安装或更新官方 Codex，然后点「检测 CLI」。";
                indicator.Fill=Art.B("#FFB47D");
                footer.ToolTip=null;
            }
            else
            {
                footer.Text="Codex CLI 已就绪    ·    各账号额度独立，重置时间按本机时区显示";
                indicator.Fill=Art.B(Art.Accent[0]);
                footer.ToolTip=exe;
            }
            UpdateTime();
        }

        FrameworkElement Card(int i)
        {
            Slot s=slots[i];
            Account a=s.Account;
            Profile p=data.Slots[i];
            var color=Art.Accent[i%3];
            var card=Art.Box(Art.Card,17);
            card.BorderBrush=Art.B(p.Low(a)?"#BE8059":"#30343A");
            card.BorderThickness=new Thickness(1);
            card.Padding=new Thickness(22);
            card.Margin=new Thickness(9,6,9,6);
            var main=new StackPanel();
            card.Child=main;

            var top=new DockPanel {Height=51};
            var avatar=Art.Box(Art.Soft[i%3],13);
            avatar.Width=avatar.Height=46;
            avatar.Child=Art.Icon("shape"+(i%3),26,Art.B(color));
            Art.Space(avatar,0,0,13,0);
            Art.DockTo(top,avatar,Dock.Left);
            var more=Art.Btn("more","",delegate{},Art.Muted,p.Name+" 的账号菜单");
            more.Padding=new Thickness(0);
            more.Width=40;
            more.IsEnabled=!s.Working;
            Art.Space(more,3,0,-8,0);
            more.Click+=delegate{ ShowMenu(i,more); };
            Art.DockTo(top,more,Dock.Right);
            var details=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var nameBar=new DockPanel();
            if (a.SignedIn)
            {
                var plan=Art.Box(Art.Soft[i%3],5);
                plan.MaxWidth=78;
                plan.Padding=new Thickness(7,2,7,2);
                plan.Margin=new Thickness(5,0,0,0);
                plan.Child=Art.Text(a.Plan,12,color,true);
                plan.ToolTip=a.Plan;
                Art.DockTo(nameBar,plan,Dock.Right);
            }
            var name=Art.Text(p.Name,17,Art.Main,true);
            name.ToolTip=p.Name;
            nameBar.Children.Add(name);
            details.Children.Add(nameBar);
            var secondary=Art.Text(a.SignedIn ? a.DisplayEmail(showEmail) : s.LoggingIn ? "等待授权" : s.Error!=null ? "状态待确认" : "未登录",13,Art.Muted);
            if (showEmail && a.SignedIn) secondary.ToolTip=a.Email;
            Art.Space(secondary,0,4,0,0);
            details.Children.Add(secondary);
            top.Children.Add(details);
            main.Children.Add(top);
            var rule=Art.Rule();
            Art.Space(rule,0,19,0,0);
            main.Children.Add(rule);
            var center=new Grid {Height=231};
            main.Children.Add(center);
            if (s.Working && (!a.SignedIn || s.LoggingIn || s.Error!=null || a.Updated==null)) BodyNotice(center,i,s.Busy,s.LoggingIn?"请在浏览器中确认所选账号":"请稍候",false);
            else if (s.Error!=null) BodyNotice(center,i,"操作未完成",s.Error,true);
            else if (!a.SignedIn)
            {
                var empty=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                if(!compact) empty.Children.Add(new Orbit(i));
                var hint=Art.Text("登录后查看剩余额度和重置时间",14,Art.Muted);
                hint.HorizontalAlignment=HorizontalAlignment.Center;
                Art.Space(hint,0,8,0,8);
                empty.Children.Add(hint);
                center.Children.Add(empty);
            }
            else if (a.Issue!=null)
                BodyNotice(center,i,a.Blocked?"当前用量受限":"暂无用量数据",a.Issue,true);
            else
            {
                var content=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                var group=new UniformGrid {Columns=compact && a.First!=null && a.Second!=null ? 2 : 1};
                if (a.First!=null) group.Children.Add(Budget(a.First,color,p));
                if (a.Second!=null) group.Children.Add(Budget(a.Second,color,p));
                content.Children.Add(group);
                string note;
                bool warning=true;
                if (Duplicate(i)) note="其他卡片也有此账号或邮箱";
                else if (p.Low(a)) note="剩余 ≤ "+p.Alert+"%    ·    "+a.Updated.Value.ToString("HH:mm")+" 更新";
                else if (a.Blocked) note="当前用量受限，请查看官方用量页";
                else if ((a.First!=null && a.First.Remaining==0) || (a.Second!=null && a.Second.Remaining==0)) note="有周期的套餐额度已用完";
                else
                {
                    note=(a.Updated.HasValue ? a.Updated.Value.ToString("HH:mm")+" 更新" : "暂无更新时间")
                        + (a.Credits==null ? "" : "    ·    积分 "+a.Credits);
                    warning=false;
                }
                var status=Art.Text(note,12,warning?"#FFBF91":Art.Muted);
                status.ToolTip=note;
                Art.Space(status,compact?11:0,compact?0:4,0,0);
                content.Children.Add(status);
                center.Children.Add(content);
            }

            var folder=new Button { Height=42, HorizontalContentAlignment=HorizontalAlignment.Stretch,
                IsEnabled=!s.Working && !s.Running, Padding=new Thickness(8,0,6,0), Foreground=Art.B("#C3CBD4") };
            string project=p.Project;
            var folderLine=new DockPanel {LastChildFill=true};
            Art.DockTo(folderLine,Art.Icon("folder",18,folder.Foreground),Dock.Left);
            Art.DockTo(folderLine,Art.Icon("chev",15,folder.Foreground),Dock.Right);
            string caption=string.IsNullOrWhiteSpace(project)?"分配项目额度":System.IO.Path.GetFileName(project);
            if (string.IsNullOrEmpty(caption)) caption=project;
            if (p.Percent(project)>0)
            {
                var pct=Art.Text(p.Percent(project)+"%",14,color,true);
                Art.Space(pct,6,0,6,0);
                Art.DockTo(folderLine,pct,Dock.Right);
            }
            var projectText=Art.Text(caption,14,"#C3CBD4");
            Art.Space(projectText,9,0,5,0);
            folderLine.Children.Add(projectText);
            folder.Content=folderLine;
            folder.ToolTip=project??"为此账号分配项目额度";
            AutomationProperties.SetName(folder,p.Name+" 选择项目文件夹 "+caption);
            folder.Click+=delegate{ Project(i); };
            main.Children.Add(Art.Rule());
            Art.Space(folder,-7,8,-5,0);
            main.Children.Add(folder);

            bool retry=s.Error!=null || (a.SignedIn && !a.IsChat);
            string title=s.LoggingIn ? "取消登录" : s.Working ? "处理中…" : s.Running ? "CLI 运行中" : exe==null ? "检测 CLI" :
                retry ? "重新检查" : a.SignedIn ? (p.Project==null?"选择项目":"打开 Codex CLI") : "登录 ChatGPT";
            string icon=s.LoggingIn?"close":retry||exe==null?"refresh":a.SignedIn?"terminal":"login";
            var btn=Art.Btn(icon,title,delegate { Activate(i); },s.LoggingIn ? Art.Main : "#12171A");
            btn.Background=Art.B(s.LoggingIn ? "#343942" : color);
            btn.FontWeight=FontWeights.SemiBold;
            btn.FontSize=15;
            btn.Height=46;
            btn.IsEnabled=s.LoggingIn || (!s.Working && !s.Running && (a.SignedIn || !slots.Any(other=>other.LoggingIn)));
            AutomationProperties.SetName(btn,p.Name+" "+title);
            Art.Space(btn,0,10,0,0);
            main.Children.Add(btn);
            if (compact)
            {
                main.Children.Clear();
                var horizontal=new DockPanel {Height=105};
                card.Child=horizontal;
                card.Padding=new Thickness(19,9,19,9);
                top.Width=245;
                top.VerticalAlignment=VerticalAlignment.Center;
                Art.Space(top,0,0,18,0);
                Art.DockTo(horizontal,top,Dock.Left);
                var actions=new StackPanel {Width=184,VerticalAlignment=VerticalAlignment.Center};
                Art.Space(actions,19,0,0,0);
                Art.Space(folder,0,0,0,0);Art.Space(btn,0,3,0,0);
                btn.Height=41;
                actions.Children.Add(folder);actions.Children.Add(btn);
                Art.DockTo(horizontal,actions,Dock.Right);
                center.Height=103;
                horizontal.Children.Add(center);
            }
            return card;
        }

        void BodyNotice(Grid center,int i,string title,string detail,bool issue)
        {
            var panel=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
            var color=Art.B(issue ? "#FFC08F":Art.Accent[i%3]);
            var icon=Art.Icon(issue?"info":"clock",28,color);
            if(!compact) panel.Children.Add(icon);
            var h=Art.Text(title,16,Art.Main,true);
            h.HorizontalAlignment=HorizontalAlignment.Center;
            Art.Space(h,0,15,0,8);
            panel.Children.Add(h);
            var note=Art.Text(detail,14,Art.Muted);
            note.TextWrapping=TextWrapping.Wrap;
            note.TextAlignment=TextAlignment.Center;
            note.LineHeight=22;
            panel.Children.Add(note);
            center.Children.Add(panel);
        }

        FrameworkElement Budget(Period q, string tint, Profile p)
        {
            var panel=new StackPanel {Height=compact?80:91};
            if(compact) Art.Space(panel,11,0,11,0);
            bool low=p.Alert>0 && q.Remaining<=p.Alert;
            if(low) tint="#FFB686";
            var header=new DockPanel();
            var value=Art.Text(q.Remaining+"%",21,low?tint:Art.Main,true);
            Art.DockTo(header,value,Dock.Right);
            header.Children.Add(Art.Text(q.Label+"剩余",14,"#E1E5EA",true));
            panel.Children.Add(header);
            var meter=new Meter(q.Remaining,tint);
            Art.Space(meter,0,7,0,7);
            panel.Children.Add(meter);
            var line=new DockPanel();
            Art.DockTo(line,Art.Icon("clock",14,Art.B(Art.Muted)),Dock.Left);
            var reset=Art.Text("",13,Art.Muted);
            Art.Space(reset,6,0,0,0);
            if(!compact && p.Project!=null && q.Reset.HasValue && q.Reset.Value>DateTime.Now)
            {
                var left=Art.Text("项目约余 "+p.Ledger.Left(p.Project,p.Percent(p.Project),q)+"%",12,tint);
                left.ToolTip="本机估算，按该周期总额度的百分点计算。预留 "+(100-p.Shares.Values.Sum())+"%。";
                Art.Space(left,3,0,0,0);
                Art.DockTo(line,left,Dock.Right);
                tick.Add(delegate {left.Visibility=q.Reset.Value>DateTime.Now?Visibility.Visible:Visibility.Collapsed;});
            }
            line.Children.Add(reset);
            tick.Add(delegate {reset.Text=q.ResetText(DateTime.Now); reset.ToolTip=reset.Text;});
            panel.Children.Add(line);
            return panel;
        }
    }
}
