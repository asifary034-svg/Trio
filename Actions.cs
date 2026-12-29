using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SlotDesk
{
    partial class Desk
    {
        enum ActionKind { Refresh, Login, Logout, Open }
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly SemaphoreSlim queue=new SemaphoreSlim(3);
        readonly System.Windows.Threading.DispatcherTimer poll=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMinutes(2)};
        System.Windows.Forms.NotifyIcon tray;
        void ToggleAuto()
        {
            if (auto) {poll.Stop();auto=false;if(tray!=null){tray.Dispose();tray=null;}}
            else
            {
                if (!Dialog("开启自动刷新","Trio 打开期间每 2 分钟通过官方 CLI 查询各账号额度。账号达到预警线时会在窗口内提示并尝试发送 Windows 通知。关闭 Trio 后停止查询。","开启",true,null)) return;
                auto=true;
                foreach (var slot in slots) slot.Alerted=false;
                poll.Tick-=OnTick;
                poll.Tick+=OnTick;
                poll.Start();
                RefreshAll();
            }
            Render();
        }
        void OnTick(object sender, EventArgs e)
        {
            if(!qualityOpen && !browserOpen && owner.IsEnabled && File.Exists(exe)) RefreshAll();
        }
        void Notify(Slot s, Profile p)
        {
            if(!p.Low(s.Account)) {s.Alerted=false;return;}
            if(s.Alerted || !auto) return;
            s.Alerted=true;
            try
            {
                if(tray==null)
                {
                    tray=new System.Windows.Forms.NotifyIcon { Icon=System.Drawing.Icon.ExtractAssociatedIcon(
                        System.Reflection.Assembly.GetExecutingAssembly().Location),Text="Trio · Codex 账号管理器",Visible=true };
                    tray.Click+=delegate {owner.WindowState=WindowState.Normal;owner.Activate();};
                }
                tray.ShowBalloonTip(6000,"Trio · 额度提醒",p.Name+" 的剩余额度已降到 "+p.Alert+"% 或以下。",
                    System.Windows.Forms.ToolTipIcon.Warning);
            }
            catch { }
        }

        public void Shutdown()
        {
            closing=true;
            stop.Cancel();
            poll.Stop();
            if(widget!=null) widget.Close();
            if (tray!=null) tray.Dispose();
        }

        void Visit(string url)
        {
            try { Browse(url); }
            catch { Dialog("无法打开链接","请检查 Windows 的默认浏览器设置。","知道了",false,null); }
        }
        static void Browse(string url)
        {
            try
            {
                using (var app=Process.Start(new ProcessStartInfo(url){UseShellExecute=true})) { }
            }
            catch { throw new Notice("无法启动浏览器，请检查默认浏览器设置。"); }
        }

        void ShowMenu(int i, Button from)
        {
            var pop = new Popup {PlacementTarget=from,Placement=PlacementMode.Bottom,StaysOpen=false,
                AllowsTransparency=true,HorizontalOffset=-126,VerticalOffset=3};
            var outer=Art.Box("#22262D",11);
            outer.Padding=new Thickness(6);
            outer.BorderThickness=new Thickness(1);
            outer.BorderBrush=Art.B("#424750");
            outer.Width=176;
            outer.Resources=Screen.Resources;
            var list=new StackPanel();
            KeyboardNavigation.SetTabNavigation(list,KeyboardNavigationMode.Cycle);
            outer.Child=list;
            pop.Child=outer;
            Action<string,string,Action,bool> item=(icon,label,action,risk)=>{
                Button b=Art.Btn(icon,label,delegate{
                    pop.IsOpen=false;
                    action();
                }, risk ? "#FFA99C" : Art.Main);
                b.HorizontalContentAlignment=HorizontalAlignment.Left;
                list.Children.Add(b);
            };
            item("edit","修改名称",delegate{ Rename(i); },false);
            if (!slots[i].Running) item("folder","选择项目",delegate{ Project(i); },false);
            item("budget","额度分配",delegate{ Allocation(i); },false);
            if (slots[i].Account.IsChat) item("pulse","模型检测",delegate{OpenQuality(i);},false);
            if (data.Slots[i].Id==null && !slots.Any(x=>x.Working))
                item("close","移除账号",delegate{RemoveAccount(i);},true);
            if (data.Slots[i].Id!=null && exe!=null)
            {
                item("refresh","刷新此账号",delegate{ Start(i,ActionKind.Refresh); },false);
                if (!slots[i].Running) {
                list.Children.Add(Art.Rule());
                item("exit","退出登录",delegate{
                    if(Dialog("退出「"+data.Slots[i].Name+"」",
                        "请先结束此账号已打开的 CLI 会话。退出后将清空这张卡片的名称和项目设置。旧目录保留在本机，新登录会使用新目录。\n\n浏览器和其他卡片的登录不受影响。","退出登录",true,null))
                        Start(i,ActionKind.Logout);
                },true); }
            }
            pop.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                if(args.Key==Key.Escape) {pop.IsOpen=false;from.Focus();args.Handled=true;}
            };
            owner.Deactivated+=CloseOnBlur(pop);
            pop.IsOpen=true;
            ((Button)list.Children[0]).Focus();
        }
        EventHandler CloseOnBlur(Popup pop)
        {
            EventHandler close=delegate {pop.IsOpen=false;};
            pop.Closed+=delegate {owner.Deactivated-=close;};
            return close;
        }

        bool Dialog(string title, string text, string ok, bool cancel, TextBox box)
        {
            var w=new Window {Owner=owner,Title="Trio", Width=Math.Min(478,SystemParameters.WorkArea.Width-16),
                SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
            Art.Theme(w);
            w.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            w.Resources=Screen.Resources;
            var main=new StackPanel {Margin=new Thickness(26)};
            var heading=Art.Text(title,20,Art.Main,true);
            heading.TextWrapping=TextWrapping.Wrap;
            main.Children.Add(heading);
            var detail=Art.Text(text,14,"#CBD2DA");
            detail.TextWrapping=TextWrapping.Wrap;
            detail.LineHeight=23;
            Art.Space(detail,0,15,0,0);
            main.Children.Add(detail);
            if(box!=null)
            {
                box.FontSize=15;
                box.Padding=new Thickness(9,8,9,8);
                box.Background=Art.B("#242932");
                box.Foreground=Art.B(Art.Main);
                box.CaretBrush=Art.B(Art.Main);
                box.BorderBrush=Art.B("#89D9C1");
                box.MaxLength=18;
                Art.Space(box,0,12,0,0);
                main.Children.Add(box);
                w.ContentRendered+=delegate{box.Focus();box.SelectAll();};
            }
            var line=Art.Row();
            line.HorizontalAlignment=HorizontalAlignment.Right;
            Art.Space(line,0,24,0,0);
            if(cancel)
            {
                var back=Art.Btn(null,"取消",delegate{w.DialogResult=false;},Art.Main);
                back.Width=82;
                back.IsCancel=true;
                Art.Space(back,0,0,10,0);
                line.Children.Add(back);
            }
            var accept=Art.Btn(null,ok,delegate{w.DialogResult=true;},"#11181C");
            accept.Background=Art.B(ok=="退出登录"?"#FFB1A5":Art.Accent[0]);
            accept.FontWeight=FontWeights.SemiBold;
            accept.MinWidth=90;
            accept.IsDefault=true;
            if(box!=null) box.TextChanged+=delegate {accept.IsEnabled=!string.IsNullOrWhiteSpace(box.Text);};
            line.Children.Add(accept);
            main.Children.Add(line);
            w.Content=main;
            w.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape) w.DialogResult=false;};
            return w.ShowDialog()==true;
        }

        void Help()
        {
            if (Dialog("使用 Trio 管理 Codex CLI",
                "1   点「从浏览器添加」选择已有配置，逐个核对账号并授权。也可点「添加空卡片」预留位置。设备可登录的付费账号数量由官方决定。\n\n"+
                "2   打开「额度分配」，添加文件夹并给各账号填写项目比例。点「按项目选账号」，选择项目，再用指定账号打开新会话。\n\n"+
                "3   按 Ctrl+R 或开启自动刷新。各账号单独计量。保持 Trio 打开，CLI 关闭时会再查一次并估算项目消耗。用量页使用浏览器当前账号。\n\n"+
                "4   在「模型检测」中查看本次请求的路由信息或运行答题小测。每轮会消耗额度。\n\n"+
                "5   按 F8 开关悬浮窗。拖动标题定位，双击标题折叠，滚轮切换查看的账号。最小化主窗口后可以继续查看。\n\n"+
                "通过卡片的「···」退出登录。资料存放在 %LOCALAPPDATA%\\TrioForCodex，请勿分享该目录。\n\nTrio 1.3 是独立的本地工具。",
                "查看官方说明", true,null)) Visit("https://help.openai.com/en/articles/20001559-understanding-card-and-device-limits-in-chatgpt");
        }

        void Rename(int i)
        {
            var p=data.Slots[i];
            var old=p.Name;
            var box=new TextBox { Text=old };
            if(!Dialog("修改名称","设置方便识别的本机备注，最多 18 个字符。","保存",true,box)) return;
            p.Name=box.Text.Trim();
            try {data.Save();}
            catch {p.Name=old; SaveError();}
            Render();
        }
        void SaveError()
        {
            Dialog("未能保存","请检查本机应用数据目录的写入权限和磁盘空间，然后重试。","知道了",false,null);
        }
        public void RefreshAll()
        {
            if(closing || slots.Any(s=>s.Working)) return;
            if (!File.Exists(exe)) exe=Launcher.Find();
            if (exe==null)
            {
                Render();
                if (Dialog("未检测到 Codex CLI","请安装或更新官方 Windows 版 Codex，或把官方 codex.exe 所在目录加入 PATH，随后重新打开 Trio。","查看安装说明",true,null))
                    Visit("https://developers.openai.com/codex/cli/");
                return;
            }
            for(int i=0;i<slots.Count;i++)
                if(data.Slots[i].Id!=null) Start(i,ActionKind.Refresh);
            Render();
        }
        void Activate(int i)
        {
            Slot s=slots[i];
            if(s.LoggingIn) { s.Cancel.Cancel();return; }
            if(s.Working || s.Running || closing) return;
            if(!File.Exists(exe)) { RefreshAll();return; }
            var p=data.Slots[i];
            if(s.Error!=null || (s.Account.SignedIn && !s.Account.IsChat)) {Start(i,ActionKind.Refresh);return;}
            if(s.Account.SignedIn)
            {
                if(p.Project==null) {Project(i);return;}
                if(!Directory.Exists(p.Project))
                {
                    Dialog("项目目录不可用","请检查文件夹是否已移动，或在「额度分配」中添加新的文件夹。","知道了",false,null);
                    return;
                }
                Start(i,ActionKind.Open);
            }
            else
            {
                OpenBrowser(i);
            }
        }

        async void Start(int i, ActionKind kind)
        {
            await RunAction(i,kind,null);
        }

        async Task RunAction(int i, ActionKind kind, Action<string> browser)
        {
            Slot s=slots[i];
            if (s.Working || closing) return;
            if (kind==ActionKind.Login) s.Cancel=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            CancellationToken ct=s.Cancel!=null?s.Cancel.Token:stop.Token;
            s.Busy=kind==ActionKind.Login?"等待浏览器登录":kind==ActionKind.Logout?"正在退出登录":
                kind==ActionKind.Open?"正在核对账号":"正在刷新账号";
            s.VerifiedEmpty=false;
            s.Error=null;
            Render();
            bool canceled=false, acquired=false;
            try
            {
                string home=kind==ActionKind.Login ? data.Prepare(i) : data.Home(i);
                if(home==null) {s.Account=new Account();return;}
                await queue.WaitAsync(ct);
                acquired=true;
                string path=exe;
                bool noDaemon=false;
                var before=s.Account;
                string project=data.Slots[i].Project;
                var result=await Task.Run(async delegate {
                    ct.ThrowIfCancellationRequested();
                    using (var bridge=new Bridge(path,home))
                    {
                        await bridge.Connect(ct);
                        if (kind==ActionKind.Logout)
                        {
                            await bridge.Logout(ct);
                            if((await bridge.Inspect(false,ct)).SignedIn) throw new Notice("退出未完成，请重新检查。");
                            return new Account();
                        }
                        if (kind==ActionKind.Login && !(await bridge.Inspect(false,ct)).SignedIn)
                            await bridge.Login(browser,ct);
                        var current=await bridge.Inspect(true,ct);
                        if (kind==ActionKind.Open)
                        {
                            if(!current.IsChat || current.UserId!=before.UserId ||
                                !string.Equals(current.Email,before.Email,StringComparison.OrdinalIgnoreCase))
                                throw new Notice("登录状态已变化，请刷新后核对账号。");
                            noDaemon=Launcher.SupportsNoDaemon(path,home);
                        }
                        if (kind==ActionKind.Login && !current.IsChat)
                            throw new Notice("尚未获得登录状态，请重新检查。");
                        return current;
                    }
                });
                if (closing) return;
                s.Account=result;
                s.VerifiedEmpty=!result.SignedIn;
                if (kind==ActionKind.Logout) {data.Detach(i);s.Alerted=false;return;}
                Profile p=data.Slots[i];
                bool final=s.FinishPending;
                if (kind==ActionKind.Refresh && s.FinishPending && !s.Running) s.FinishPending=false;
                p.Ledger.Update(result,final);
                if (p.Ledger.Tracking || final) data.Save();
                Notify(s,p);
                if (kind==ActionKind.Open)
                {
                    var periods=new[]{result.First,result.Second}.Where(q=>q!=null);
                    bool over=periods.Any(q=>p.Ledger.Left(project,p.Percent(project),q)==0);
                    if ((over || p.Low(result) || result.Blocked || result.Issue!=null) &&
                        !Dialog("请核对本次用量",result.Issue??(result.Blocked?"官方提示该账号当前用量受限。":over?
                        "本机估算项目预算已用完。预算不会限制官方计费。":"账号已达到你设置的剩余额度预警线。"),
                        "仍然打开",true,null)) return;
                    var process=Launcher.StartSession(path,home,project,noDaemon);
                    p.Ledger.Begin(project,result);
                    s.Running=true;
                    Follow(s,process);
                }
            }
            catch (OperationCanceledException) {canceled=true;}
            catch (Notice e) {s.Error=e.Message;}
            catch (TimeoutException) {s.Error="等待超时，请检查网络后重新检查。";}
            catch (UnauthorizedAccessException) {s.Error="无法访问本地资料，请检查目录权限。";}
            catch (IOException) {s.Error="无法读写本地资料或连接 CLI，请重新检查。";}
            catch (Exception) {s.Error="无法完成操作，请确认官方 CLI 可用后重试。";}
            finally
            {
                if (acquired) queue.Release();
                s.Busy=null;
                if (s.Cancel!=null) {s.Cancel.Dispose();s.Cancel=null;}
                if (!closing)
                {
                    Render();
                    if (!canceled && s.FinishPending)
                    {
                        s.FinishPending=false;
                        data.Slots[i].Ledger.Stop();
                        try { data.Save(); } catch { s.Error="项目账本未保存，请检查目录权限。"; }
                    }
                }
            }
            // A callback may have completed just as the user canceled. Reconcile
            // the isolated CLI login before returning control to the picker.
            if (!closing && canceled && data.Slots[i].Id!=null)
                await RunAction(i,ActionKind.Refresh,null);
        }
        async void Follow(Slot slot, Process process)
        {
            try { using(process) await Task.Run(delegate{process.WaitForExit();}); }
            catch { }
            if (closing) return;
            slot.Running=false;
            slot.FinishPending=true;
            int i=slots.IndexOf(slot);
            if (i>=0 && !slot.Working) Start(i,ActionKind.Refresh);
        }
    }
}
