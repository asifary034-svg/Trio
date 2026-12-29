using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Reflection;
[assembly: AssemblyTitle("Trio")]
[assembly: AssemblyDescription("Codex 账号与项目额度管理器")]
[assembly: AssemblyProduct("Trio")]
[assembly: AssemblyVersion("1.3.0.0")]

namespace SlotDesk
{
    static class Program
    {
        [STAThread]
        public static int Main()
        {
            bool single;
            using (var guard=new Mutex(true,@"Local\TrioForCodex.SingleWindow.1",out single))
            {
                if (!single) { MessageBox.Show("Trio 已在运行，请使用已打开的窗口。","Trio");return 0; }
                try
                {
                    var app=new Application();
                    var store=new Store(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TrioForCodex"));
                    var area=SystemParameters.WorkArea;
                    var w=new Window {Title="Trio   ·   Codex 账号管理器",Width=Math.Min(1120,area.Width),
                        Height=Math.Min(store.Slots.Count>3 ? 1008 : 804,area.Height),MinWidth=690,MinHeight=420};
                    Art.Theme(w);
                    var desk=new Desk(store,w,Launcher.Find());
                    w.Content=desk.Screen;
                    var timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(20)};
                    timer.Tick+=delegate{desk.UpdateTime();};
                    w.ContentRendered+=delegate {
                        if(timer.IsEnabled) return;
                        timer.Start();
                        if(store.Slots.Exists(p=>p.Id!=null)) desk.RefreshAll();
                        desk.RestoreWidget();
                    };
                    w.Closed+=delegate{timer.Stop();desk.Shutdown();};
                    return app.Run(w);
                }
                catch(Exception error)
                {
                    MessageBox.Show("启动或运行出错，未删除本地资料。请检查 %LOCALAPPDATA%\\TrioForCodex 的设置和访问权限。\n\n"+error.GetType().Name,
                        "Trio", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return 1;
                }
            }
        }
    }
}
