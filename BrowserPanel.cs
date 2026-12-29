using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace SlotDesk
{
    partial class Desk
    {
        bool browserOpen;

        void OpenBrowser(int target)
        {
            if (closing || browserOpen || slots.Any(x=>x.LoggingIn)) return;
            if (!File.Exists(exe)) exe=Launcher.Find();
            var w=Child("从浏览器添加",650,595);
            w.MinHeight=Math.Min(460,w.Height);
            browserOpen=true;
            try
            {
                var panel=new BrowserPanel(this,target,BrowserChoice.Discover(),
                    delegate {w.Close();}, (choice,url)=>choice.Open(url));
                w.Content=panel.Body;
                w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) {
                    if(panel.Running) {e.Cancel=true;panel.Stop();}
                };
                w.ShowDialog();
            }
            finally {browserOpen=false;Render();}
        }

        // Auto-fill only empty, unassigned cards. Preserve named project bindings
        // and all cards whose login state hasn't been verified by the CLI.
        int NextBrowserSlot()
        {
            for(int i=0;i<slots.Count;i++)
            {
                var s=slots[i];
                var p=data.Slots[i];
                if(!s.Running && !s.Working && !s.Account.SignedIn && s.Error==null &&
                    p.Shares.Count==0 && p.Checks.Count==0 && (p.Id==null || s.VerifiedEmpty)) return i;
            }
            return AddAccount() ? slots.Count-1 : -1;
        }

        sealed class BrowserPanel
        {
            internal sealed class Entry
            {
                public BrowserChoice Choice;
                public Button Button;
                public TextBlock Mark, Status;
                public bool Selected;
            }

            readonly Desk desk;
            readonly int target;
            readonly Action close;
            readonly Action<BrowserChoice,string> open;
            readonly Button connect,back,blank;
            readonly TextBlock note;
            internal readonly List<Entry> entries=new List<Entry>();
            internal string Message {get{return note.Text;}}
            readonly ScrollViewer scroll;
            bool stopping;
            Slot current;
            public bool Running {get;private set;}
            public readonly DockPanel Body=new DockPanel {Margin=new Thickness(24,21,24,22)};

            public BrowserPanel(Desk desk, int target, IList<BrowserChoice> choices,
                Action close, Action<BrowserChoice,string> open)
            {
                this.desk=desk;
                this.target=target;
                this.close=close;
                this.open=open;
                var title=new DockPanel();
                var count=Art.Text(target<0?"可多选":"单选",13,Art.Accent[0],true);
                Art.DockTo(title,count,Dock.Right);
                title.Children.Add(Art.Text(target<0?"从浏览器添加账号":"登录 · "+desk.data.Slots[target].Name,21,Art.Main,true));
                Art.DockTo(Body,title,Dock.Top);
                var intro=Paragraph("选择已登录 ChatGPT 的浏览器配置，在官方页面核对并授权。"+
                    (target<0?"多选时会依次打开，每次确认一个账号。":"本次仅连接到这张卡片。")+
                    "登录过期时可能需要重新登录。");
                Art.Space(intro,0,9,0,15);
                Art.DockTo(Body,intro,Dock.Top);

                var actions=new DockPanel {LastChildFill=false};
                Art.Space(actions,0,15,0,0);
                connect=Art.Btn("login","连接所选",async delegate{await Connect();},"#101918");
                connect.Background=Art.B(Art.Accent[0]);
                connect.FontWeight=FontWeights.SemiBold;
                connect.MinWidth=137;
                Art.DockTo(actions,connect,Dock.Right);
                back=Art.Btn(null,"关闭",delegate{if(Running) Stop();else close();},Art.Main);
                Art.Space(back,0,0,9,0);
                Art.DockTo(actions,back,Dock.Right);
                blank=Art.Btn("plus","添加空卡片",delegate{
                    if(desk.AddAccount()) close(); else Status("无法添加空卡片，请检查本地目录写入权限。",true);
                },Art.Main);
                blank.Visibility=target<0?Visibility.Visible:Visibility.Collapsed;
                Art.DockTo(actions,blank,Dock.Left);
                Art.DockTo(Body,actions,Dock.Bottom);

                note=Paragraph("");
                note.MinHeight=24;
                Art.Space(note,0,11,0,0);
                Art.DockTo(Body,note,Dock.Bottom);
                var privacy=Paragraph("这里只列出配置目录，无法预览已登录的账号。Trio 不读取浏览器密码或 Cookie。授权后，官方 CLI 在本机保存凭据并返回账号标识、邮箱、套餐和额度。");
                privacy.FontSize=13;
                Art.Space(privacy,0,11,0,0);
                Art.DockTo(Body,privacy,Dock.Bottom);
                Art.DockTo(Body,Art.Rule(),Dock.Bottom);

                var list=new StackPanel();
                scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=list};
                Body.Children.Add(scroll);
                foreach(var choice in choices)
                {
                    var entry=new Entry {Choice=choice, Selected=choice.IsDefault};
                    var btn=new Button {Height=56,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                        Padding=new Thickness(14,0,14,0),Margin=new Thickness(3,3,3,6)};
                    entry.Button=btn;
                    btn.Click+=delegate {Toggle(entry);};
                    var row=new DockPanel();
                    entry.Mark=Art.Text("",19,Art.Accent[0],true);
                    entry.Mark.Width=33;
                    Art.DockTo(row,entry.Mark,Dock.Left);
                    entry.Status=Art.Text(choice.IsDefault?"按系统设置打开":choice.Profile,13,Art.Muted);
                    entry.Status.MaxWidth=257;
                    Art.Space(entry.Status,9,0,0,0);
                    Art.DockTo(row,entry.Status,Dock.Right);
                    row.Children.Add(Art.Text(choice.Browser,15,Art.Main,true));
                    btn.Content=row;
                    list.Children.Add(btn);
                    entries.Add(entry);
                }
                Sync();
                if(!File.Exists(desk.exe)) Status("未检测到 Codex CLI，请安装后重新打开。",true);
                else if(target<0) Status("优先使用未分配项目的空卡片，填满后自动新增。",false);
                else Status("请只授权你本人在此设备上可用的账号。",false);
            }

            static TextBlock Paragraph(string text)
            {
                var t=Art.Text(text,14,Art.Muted);
                t.TextWrapping=TextWrapping.Wrap;
                t.LineHeight=21;
                return t;
            }
            void Status(string text,bool warning)
            {
                note.Text=text;
                note.Foreground=Art.B(warning?"#FFBF91":Art.Accent[0]);
            }
            internal void Toggle(Entry entry)
            {
                if(Running) return;
                bool select=!entry.Selected;
                if(select)
                    foreach(var other in entries)
                        if(target>=0 || entry.Choice.IsDefault || other.Choice.IsDefault)
                            other.Selected=false;
                entry.Selected=select;
                entry.Status.Text=entry.Choice.IsDefault?"按系统设置打开":entry.Choice.Profile;
                entry.Status.Foreground=Art.B(Art.Muted);
                Sync();
            }
            void Sync()
            {
                int count=entries.Count(x=>x.Selected);
                foreach(var entry in entries)
                {
                    entry.Button.IsEnabled=!Running;
                    entry.Button.Background=Art.B(entry.Selected?Art.Soft[0]:Art.Card);
                    entry.Button.BorderBrush=Art.B(entry.Selected?"#5BB498":Art.Line);
                    entry.Mark.Text=entry.Selected?"✓":"○";
                    entry.Mark.Foreground=Art.B(entry.Selected?Art.Accent[0]:Art.Muted);
                    string label=entry.Choice+(entry.Selected?"，已选":"，未选");
                    AutomationProperties.SetName(entry.Button,label);
                    entry.Button.ToolTip=label;
                }
                blank.IsEnabled=!Running;
                connect.IsEnabled=!Running && count>0 && File.Exists(desk.exe) &&
                    (target<0 || !desk.slots[target].Account.SignedIn);
                Art.Content(connect,"login",Running?"等待授权":count>1?"依次连接 "+count+" 个":"连接所选");
                Art.Content(back,null,Running?"停止添加":"完成");
                back.IsEnabled=!Running || !stopping;
            }
            public void Stop()
            {
                if(!Running || stopping) return;
                stopping=true;
                if(current!=null && current.Cancel!=null) current.Cancel.Cancel();
                back.IsEnabled=false;
                Status("正在停止并核对登录状态，已完成的授权会保留。",false);
            }

            public async Task Connect()
            {
                if(Running || !connect.IsEnabled || desk.closing) return;
                var pending=entries.Where(x=>x.Selected).ToList();
                int done=0;
                Running=true;
                stopping=false;
                Sync();
                try
                {
                    foreach(var entry in pending)
                    {
                        if(stopping || desk.closing) break;
                        int i=target>=0 ? target : desk.NextBrowserSlot();
                        if(i<0) {Status("无法新增账号卡片，请检查本机目录写入权限。",true);return;}
                        current=desk.slots[i];
                        string name=desk.data.Slots[i].Name;
                        entry.Button.BringIntoView();
                        Status((done+1)+" / "+pending.Count+"    "+entry.Choice+"    ·    请在浏览器确认「"+name+"」",false);
                        bool launched=false;
                        // Serialize the final decision to open a page with Stop/Close.
                        // A canceled request waiting on the dispatcher must not open a tab.
                        await desk.RunAction(i,ActionKind.Login,url=>desk.owner.Dispatcher.Invoke(new Action(()=>{
                            if(stopping || desk.closing) throw new OperationCanceledException();
                            open(entry.Choice,url);
                            launched=true;
                        })));
                        if(desk.closing) return;
                        var failure=current.Error;
                        if(failure!=null && desk.data.Slots[i].Id!=null && !current.Account.SignedIn)
                            await desk.RunAction(i,ActionKind.Refresh,null);
                        var account=current.Account;
                        if(!account.IsChat || current.Error!=null)
                        {
                            Status(stopping?"已停止添加，请核对卡片状态。":failure??current.Error??"未完成授权，请重试。",true);
                            return;
                        }
                        done++;
                        entry.Selected=false;
                        bool duplicate=desk.Duplicate(i);
                        entry.Status.Text=(entry.Choice.IsDefault?"":entry.Choice.Profile+"   ·   ")+account.DisplayEmail(false);
                        entry.Status.Foreground=Art.B(duplicate?"#FFBF91":Art.Accent[0]);
                        if(duplicate || !launched)
                        {
                            Status(name+(duplicate?" 与其他卡片的账号或邮箱相同，请核对。":" 已有登录，本次保留原账号。")+
                                (done<pending.Count?"其余配置尚未连接。":""),true);
                            return;
                        }
                    }
                    Status((stopping?"已停止。":"")+"已连接 "+done+" 个账号。"+
                        (target<0?"同一配置有多个账号时，可再选一次并在网页切换。":"返回总览可查看额度。"),false);
                }
                catch(Exception) { Status("连接未完成，请核对卡片上的登录状态后重试。",true); }
                finally
                {
                    current=null;
                    Running=false;
                    Sync();
                }
            }
        }
    }
}
