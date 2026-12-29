using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace SlotDesk
{
    partial class Desk
    {
        static void DrawWidget(QuotaWidget w,string root,string file)
        {
            var view=w.Body;
            view.Height=double.NaN;
            view.Measure(new Size(view.Width,double.PositiveInfinity));
            int h=(int)Math.Ceiling(view.DesiredSize.Height);
            ViewTests.Draw(view,(int)view.Width,h,root,file);
            view.Height=double.NaN;
        }
        static string Labels(DependencyObject node)
        {
            var t=node as TextBlock;
            if(t!=null) return t.Text+"|";
            string value="";
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                value+=Labels(VisualTreeHelper.GetChild(node,i));
            return value;
        }
        static void Settle()
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
        }

        void CheckWidget(string root)
        {
            var panel=new QuotaWidget(this);
            panel.Sync(false);
            DrawWidget(panel,root,"Widget");
            var labels=Labels(panel.Body);
            if(panel.Selected!=slots[0] || !labels.Contains("76%") || !labels.Contains("49%") ||
               !labels.Contains("1 个预警") || labels.Contains("@") || !labels.Contains("账号 05"))
                throw new Exception("Widget percentages, privacy and per-account warning");
            panel.Step(-1);
            if(panel.Selected!=slots[4]) throw new Exception("Previous account wraps");
            panel.Step(1);
            var p=data.Slots[2];
            string old=p.Project;
            panel.NextAlert();
            if(panel.Selected!=slots[2]) throw new Exception("Jump to warning");
            panel.Fold();
            panel.Sync(false);
            DrawWidget(panel,root,"WidgetMini");
            labels=Labels(panel.Body);
            if(!placement.Compact || !labels.Contains("8%") || !labels.Contains("31%") || labels.Contains("76%") ||
                !labels.Contains("预警") || old!=p.Project || slots.Any(s=>s.Running || s.Working))
                throw new Exception("Mini bar must not switch active sessions");
            panel.Fold();
            var now=DateTime.Now;
            if(QuotaWidget.Countdown(new Period { Reset=now },now)!="请刷新" ||
                QuotaWidget.Countdown(new Period {Reset=now.AddMinutes(10)},now)!="10 分" ||
                QuotaWidget.Countdown(new Period {Reset=now.AddDays(2)},now)!="2 天")
                throw new Exception("Widget countdown");
            var extra=new Slot {Account=new Account {
                IsChat=true,SignedIn=true,Plan="Plus",
                First=new Period {Remaining=100,Label="1 小时",Reset=now.AddHours(1)},
                Second=new Period {Remaining=3,Label="每周",Reset=now.AddMinutes(-1)}}};
            slots.Add(extra);
            data.Slots.Add(new Profile {Name="非常长的账号名称也要完整处理好"});
            panel.Select(0);
            panel.Sync(false);
            panel.Select(5);
            panel.Sync(false);
            DrawWidget(panel,root,"WidgetLong");
            labels=Labels(panel.Body);
            if(labels.Contains("|3%|") || !labels.Contains("100%") || !labels.Contains("请刷新")
                || !labels.Contains("主周期剩余")) throw new Exception("Expired, heterogeneous periods");
            extra.Error="模拟离线";
            panel.Sync(false);
            DrawWidget(panel,root,"WidgetOffline");
            if(Labels(panel.Body).Contains("100%") || !Labels(panel.Body).Contains("刷新失败"))
                throw new Exception("Hide stale data");
            extra.Error=null;
            extra.Account.Second=null;
            extra.Account.First.Remaining=0;
            panel.Sync(false);
            DrawWidget(panel,root,"WidgetSingle");
            if(!Labels(panel.Body).Contains("|0%|") || !Labels(panel.Body).Contains("2 个预警"))
                throw new Exception("Single period and genuine zero");
            panel.NextAlert();
            if(panel.Selected!=slots[2]) throw new Exception("First low account");
            panel.NextAlert();
            if(panel.Selected!=extra) throw new Exception("Next low account beyond the first five");
            slots.Remove(extra);
            data.Slots.RemoveAt(5);
            panel.Sync(false);
            if(panel.Selected!=slots[0]) throw new Exception("Fall back after selected slot disappears");
            Console.WriteLine("PASS widget: five accounts, two cycles, mini bar, per-account alerts, mixed periods, stale and missing values");

            var host=new Window {ShowActivated=false,ShowInTaskbar=false,Opacity=0,Width=120,Height=120};
            var fixture=new Desk(new Store(Path.Combine(root,"floating-"+Guid.NewGuid().ToString("N"))),host,
                Path.Combine(root,"FakeCodex.exe"));
            host.Content=fixture.Screen;
            var live=fixture.widget=new QuotaWidget(fixture);
            live.Sync(false);
            DrawWidget(live,root,"WidgetEmpty");
            if(!Labels(live.Body).Contains("还没有已登录的账号")) throw new Exception("Widget empty");
            host.Show();
            live.Frame.Opacity=0;
            live.Show();
            fixture.placement.Visible=true;
            Settle();
            if(!live.Frame.IsVisible || !live.Frame.Topmost || live.Frame.Owner!=null || live.Frame.ShowInTaskbar ||
                live.Frame.ShowActivated || live.Frame.WindowStyle!=WindowStyle.None)
                throw new Exception("Independent window");
            fixture.data.Prepare(0);
            live.Refresh();
            fixture.Pump();
            Settle();
            if(live.Selected!=fixture.slots[0] || !Labels(live.Body).Contains("76%"))
                throw new Exception("Refresh through the main data source");
            host.WindowState=WindowState.Minimized;
            Settle();
            if(!live.Frame.IsVisible || live.Frame.WindowState!=WindowState.Normal)
                throw new Exception("Keep overlay while minimized");
            double right=live.Frame.Left+live.Frame.ActualWidth,top=live.Frame.Top;
            live.Pin();
            live.Fold();
            Settle();
            if(Math.Abs(live.Frame.Left+live.Frame.ActualWidth-right)>2 || Math.Abs(live.Frame.Top-top)>2)
                throw new Exception("Keep corner while folding");
            var loaded=WidgetPlacement.Load(fixture.data.Root);
            if(!loaded.Compact || loaded.Pinned || !loaded.Visible || !loaded.PositionData.HasValue ||
                live.Frame.Topmost || live.Frame.ActualWidth>=320 || live.Frame.ActualHeight>=100)
                throw new Exception("Remember mini, pin and position");
            live.Close();
            if(WidgetPlacement.Load(fixture.data.Root).Visible || fixture.widget!=null)
                throw new Exception("Hide standalone widget");
            var again=fixture.widget=new QuotaWidget(fixture);
            again.Frame.Opacity=0;
            again.Show();
            fixture.placement.Visible=true;
            fixture.placement.Save(fixture.data.Root);
            fixture.Shutdown();
            host.Close();
            if(again.Frame.IsVisible || !WidgetPlacement.Load(fixture.data.Root).Visible)
                throw new Exception("Main close also closes widget and retains preference");
            Console.WriteLine("PASS floating WPF window: empty state, refresh, minimize, pin, fold, visibility and shutdown");
        }
    }
}
