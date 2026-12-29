using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Threading;

namespace SlotDesk
{
    partial class Desk
    {
        public void Fixture()
        {
            string[] nick={"个人开发","设计工具","实验项目"};
            string[] mail={"mei","lee","anne"};
            int[] a={76,41,8}, b={49,86,31};
            string[] proj={@"D:\Projects\云端笔记",@"D:\Projects\数据看板",@"D:\Projects\交互原型"};
            for(int i=0;i<3;i++)
            {
                var p=data.Slots[i];
                p.Name=nick[i];p.Project=proj[i];
                p.Shares[proj[0]]=new[]{60,30,10}[i];
                p.Shares[proj[1]]=new[]{30,65,10}[i];
                p.Shares[proj[2]]=new[]{0,5,70}[i];
                slots[i].Account=new Account {SignedIn=true,IsChat=true,Plan="Plus",
                    Email=mail[i]+"@example.com",UserId="user"+i,
                    First=new Period {Remaining=a[i],Label="5 小时",Reset=DateTime.Now.AddHours(1+i)},
                    Second=new Period {Remaining=b[i],Label="每周",Reset=DateTime.Now.AddDays(2+i)},
                    Updated=DateTime.Now
                };
            }
            Render();
        }
        void CheckQuality(string root)
        {
            data.Prepare(0);
            var p=data.Slots[0];
            var a=slots[0].Account;
            string id=QualitySample.AccountKey(p,a);
            if (id==null || id==QualitySample.AccountKey(p,slots[1].Account)) throw new Exception("Account-bound history");
            var fake=Path.Combine(root,"ProbeStub.exe");
            using (var c=new System.Threading.CancellationTokenSource(15000))
            {
                var actualRoute=Measure(fake,data.Home(0),p,a,true,c.Token).GetAwaiter().GetResult();
                var actualGrade=Measure(fake,data.Home(0),p,a,false,c.Token).GetAwaiter().GetResult();
                if(actualRoute.ToModel!="demo-route" || actualRoute.Correct!=null || actualGrade.Routed || actualGrade.Score!=8)
                    throw new Exception("End-to-end simulation");
                bool rejected=false;
                try {Measure(fake,data.Home(0),p,slots[1].Account,true,c.Token).GetAwaiter().GetResult();}
                catch(Notice e) {rejected=e.Message.Contains("账号已变化");}
                if(!rejected) throw new Exception("Mismatched identity");
                Console.WriteLine("PASS end-to-end simulated route, quiz, changed login");
            }
            var answer=Enumerable.Range(1,8).ToDictionary(n=>"q"+n,n=>QualityQuiz.Expected[n-1]);
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();
            var response=new ProbeReply {Model="demo-model-A",Effort="medium", Text=json.Serialize(answer)};
            for(int i=1;i<=3;i++)
            {
                var prev=Evaluate(response,id,false,6+i);
                prev.Time=DateTime.Now.AddDays(-i).ToString("yyyy-MM-dd HH:mm");
                p.Checks.Add(prev);
            }
            answer["q2"]="wrong"; answer["q6"]="wrong";
            response.Text=json.Serialize(answer);
            var quiz=Evaluate(response,id,false,8);
            p.Checks.Insert(0,quiz);
            if(quiz.Score!=6 || !QualitySample.Comparison(p.Checks).StartsWith("低于")) throw new Exception("History median");
            response.Text="OK";
            response.FromModel="demo-model-A";
            response.ToModel="demo-model-B";
            var route=Evaluate(response,id,true,2);
            if(route.Correct!=null || !route.Routed || !route.Route.Contains("demo-model-B") ||
                Evaluate(response,id,false,1).Correct!=null) throw new Exception("Route without grade");
            quiz.FromModel=response.FromModel;
            quiz.ToModel=response.ToModel;
            if(QualitySample.Comparison(p.Checks).StartsWith("低于")) throw new Exception("Do not compare across route");
            quiz.FromModel=null;quiz.ToModel=null;
            if(quiz.Routed || !quiz.Route.Contains("未确认")) throw new Exception("No event");
            p.Checks.Insert(0,route);
            var panel=new QualityPanel(this,0);
            var wrap=new Border { Child=panel.Body, Resources=Screen.Resources, Background=Art.B("#101215") };
            System.Windows.Documents.TextElement.SetFontFamily(wrap,new FontFamily("Segoe UI, Microsoft YaHei UI"));
            ViewTests.Draw(wrap,932,784,root,"Quality");
            data.Save();
            if (new Store(data.Root).Slots[0].Checks.Count!=5) throw new Exception("Persist checks");
            if(File.ReadAllText(Path.Combine(data.Root,"profiles.json")).Contains(a.Email)) throw new Exception("Email persisted");
            Console.WriteLine("PASS UI: route vs settings, grading, comparable history, private local summaries");
        }
        public void CheckViews(string root)
        {
            ViewTests.Draw(Screen,1100,966,root,"Empty");
            if(slots.Count!=5 || cards.Children.Count!=5 || data.Slots[4].Name!="账号 05" || !compact)
                throw new Exception("Default five slots");
            view.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Fixture();
            ViewTests.Draw(Screen,1100,1220,root,"Overview");
            view.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ViewTests.Draw(Screen,1100,760,root,"List");
            if(!compact) throw new Exception("Compact toggle");
            view.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ViewTests.Draw(Screen,970,605,root,"Narrow");
            CheckQuality(root);
            data.Save();
            data.Save();var load=new Store(data.Root);
            if(load.Slots[1].Percent(load.Slots[1].Project)!=65) throw new Exception("Save and load");
            var paths=data.Slots[0].Shares.Keys.ToList();
            var parent=new Window();
            var form=new BudgetGrid(data,slots,paths,parent,0,w=>null);
            var wrap=new Border { Child=form.Body, Resources=Screen.Resources, Background=Art.B("#101215") };
            System.Windows.Documents.TextElement.SetFontFamily(wrap,new FontFamily("Segoe UI, Microsoft YaHei UI"));
            ViewTests.Draw(wrap,1150,596,root,"Budget");
            var flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var rows=(List<TextBox[]>)typeof(BudgetGrid).GetField("rows",flags).GetValue(form);
            var save=(Button)typeof(BudgetGrid).GetField("save",flags).GetValue(form);
            if(!save.IsEnabled) throw new Exception("Valid budget");
            rows[0][0].Text="71"; if(save.IsEnabled) throw new Exception("Invalid 101");
            rows[0][0].Text="-2"; if(save.IsEnabled) throw new Exception("Negative");
            rows[0][0].Text="70"; if(!save.IsEnabled) throw new Exception("Valid 100");
            typeof(BudgetGrid).GetMethod("Rebuild",flags).Invoke(form,null);
            if(rows[0][0].Text!="70" || !save.IsEnabled) throw new Exception("Rebuild");
            if(!form.Apply() || new Store(data.Root).Slots[0].Shares[paths[0]]!=70) throw new Exception("Save matrix");
            if(data.Slots[0].Checks.Count!=5) throw new Exception("Preserve history after budget edit");
            rows[0][0].Text="60"; if(!form.Apply()) throw new Exception("Restore sample allocation");
            int chosen=-1;
            string selectedPath=null;
            var picker=ProjectAccounts((index,path)=>{chosen=index;selectedPath=path;},()=>{});
            var pane=new Border {Child=picker,Resources=Screen.Resources,Background=Art.B("#101215")};
            System.Windows.Documents.TextElement.SetFontFamily(pane,new FontFamily("Segoe UI, Microsoft YaHei UI"));
            ViewTests.Draw(pane,905,570,root,"Picker");
            var entries=(StackPanel)((ScrollViewer)picker.Children[3]).Content;
            if(entries.Children.Count!=3 || chosen!=-1) throw new Exception("No automatic selection");
            var entry=(DockPanel)((Border)entries.Children[1]).Child;
            ((Button)entry.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(chosen!=1 || selectedPath!=paths[0] || !SelectForProject(chosen,selectedPath) ||
               new Store(data.Root).Slots[1].Project!=paths[0] || data.Slots[2].Project!=paths[2])
                throw new Exception("Project account selection");
            slots[1].Running=true;
            if(SelectForProject(1,paths[1]) || SelectForProject(0,paths[2]))
                throw new Exception("Busy or unassigned slot");
            slots[1].Running=false;
            SelectForProject(1,paths[1]);
            AddAccount();
            if (slots.Count!=6 || new Store(data.Root).Slots.Count!=6) throw new Exception("Variable accounts");
            slots.RemoveAt(5); data.Slots.RemoveAt(5); data.Save();
            Console.WriteLine("PASS UI: five defaults, explicit project account choice, sixth account, running session guard");
            slots[3].Account=new Account {SignedIn=true,IsChat=true,Plan="Plus", Email="hank@example.com",
                First=new Period {Remaining=62,Label="5 小时",Reset=DateTime.Now.AddHours(2)},
                Second=new Period {Remaining=72,Label="每周",Reset=DateTime.Now.AddDays(3)},Updated=DateTime.Now};
            slots[4].Account=new Account {SignedIn=true,IsChat=true,Plan="Plus", Email="joy@example.com",
                First=new Period {Remaining=93,Label="5 小时",Reset=DateTime.Now.AddHours(4)},
                Second=new Period {Remaining=66,Label="每周",Reset=DateTime.Now.AddDays(5)},Updated=DateTime.Now};
            view.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Get<ScrollViewer>("Scroll").ScrollToTop();
            ViewTests.Draw(Screen,1100,966,root,"Five");
            CheckWidget(root);
            view.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string first=data.Prepare(1),second=data.Prepare(2);
            if(first==second || !Directory.Exists(first)) throw new Exception("Home separation");
            exe=Path.Combine(root,"FakeCodex.exe");
            Environment.SetEnvironmentVariable("TRIO_CASE",null);
            for(int i=0;i<slots.Count;i++) data.Prepare(i);
            RefreshAll();
            Pump();
            if(slots.Any(s=>s.Error!=null || s.Account.First==null || s.Account.First.Remaining!=76)) throw new Exception("Five profile refresh");
            if(!Duplicate(1)) throw new Exception("Detect duplicate");
            Start(4,ActionKind.Logout);
            Pump();
            if (slots[4].Account.SignedIn || data.Slots[4].Id!=null || !slots[2].Account.SignedIn) throw new Exception("Isolated logout");
            Console.WriteLine("PASS UI: 5 simulated CLI refreshes, duplicate detection, individual logout");
            data.Slots.RemoveAt(0);
            if(data.Home(0)!=first) throw new Exception("Stable identity after removal");
            slots.RemoveAt(0);
            data.Save();
            if(new Store(data.Root).Slots.Count!=4) throw new Exception("Preserve existing profile count");
            Render();
            ViewTests.Draw(Screen,656,820,root,"Small");
            Console.WriteLine("PASS UI: initial, quota, small, editable matrix, storage, isolation, 5 profiles");
        }
        public void CheckBrowserFlow(string root)
        {
            var folder=Directory.CreateDirectory(Path.Combine(data.Root,"mock-browsers")).FullName;
            foreach(var app in new[]{@"Microsoft\Edge\Application\msedge.exe",@"Google\Chrome\Application\chrome.exe"})
            {
                string path=Path.Combine(folder,app);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(File.Create(path)) {}
                Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(path)),@"User Data\Default"));
            }
            Directory.CreateDirectory(Path.Combine(folder,@"Google\Chrome\User Data\Profile 1"));
            var choices=BrowserChoice.Scan(folder,folder);
            var opened=new List<BrowserChoice>();
            Action<BrowserChoice,string> open=(choice,url)=>{
                if(url!="https://auth.openai.com/fake") throw new Exception("Unexpected test URL");
                opened.Add(choice);
            };
            var panel=new BrowserPanel(this,-1,choices,()=>{},open);
            Action<BrowserPanel,int> click=(p,i)=>p.entries[i].Button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            click(panel,1);click(panel,3);
            if(panel.entries[0].Selected || !panel.entries[1].Selected || !panel.entries[3].Selected)
                throw new Exception("Default vs specific profiles");
            var wrap=new Border { Child=panel.Body, Resources=Screen.Resources, Background=Art.B("#101215") };
            System.Windows.Documents.TextElement.SetFontFamily(wrap,new FontFamily("Segoe UI, Microsoft YaHei UI"));
            ViewTests.Draw(wrap,632,556,root,"Browser");
            ViewTests.Draw(wrap,465,430,root,"BrowserSmall");
            string project=Path.Combine(root,"sample");
            data.Slots[0].Shares[project]=60;
            slots[1].Running=true;
            slots[2].Error="unknown";
            Environment.SetEnvironmentVariable("TRIO_CASE","browser");
            var batch=panel.Connect();
            if(!panel.Running || !panel.Connect().IsCompleted) throw new Exception("Serial login guard");
            WaitFor(batch);
            if(panel.Running || !opened.SequenceEqual(new[]{choices[1],choices[3]}) ||
                slots.Take(3).Any(s=>s.Account.SignedIn) || !slots.Skip(3).All(s=>s.Account.IsChat && s.Account.First.Remaining==76)
                || data.Home(3)==data.Home(4) || !panel.Message.Contains("已连接 2"))
                throw new Exception("Sequential browser authorization and quotas");
            if(File.ReadAllText(Path.Combine(data.Root,"profiles.json")).Contains("@example.invalid"))
                throw new Exception("Email in settings");
            string existing=data.Home(3);
            Environment.SetEnvironmentVariable("TRIO_CASE","empty");
            click(panel,0);
            WaitFor(panel.Connect());
            if(slots.Count!=6 || !slots[5].Account.IsChat || existing!=data.Home(3))
                throw new Exception("Add beyond five");
            click(panel,1);click(panel,2);
            WaitFor(panel.Connect());
            if(slots.Count!=7 || !Duplicate(6) || !slots[5].Account.IsChat ||
                !panel.Message.Contains("相同") || opened.Count!=4 || !panel.entries[2].Selected)
                throw new Exception("Duplicate warning, keep logins, pause queue");
            Console.WriteLine("PASS browser UI: selected profiles, isolation, automatic quota refresh, expansion, duplicate pause");

            Environment.SetEnvironmentVariable("TRIO_CASE","cancel-browser");
            var early=new BrowserPanel(this,-1,choices,()=>{},open);
            var pending=early.Connect();
            early.Stop();
            WaitFor(pending);
            if(opened.Count!=4 || slots.Count!=8 || !slots[7].VerifiedEmpty)
                throw new Exception("Cancellation before browser dispatch");
            var ui=Dispatcher.CurrentDispatcher;
            BrowserPanel cancel=null;
            cancel=new BrowserPanel(this,-1,choices,()=>{},(choice,url)=>{
                open(choice,url);
                ui.BeginInvoke(new Action(()=>cancel.Stop()));
            });
            click(cancel,1);click(cancel,2);
            WaitFor(cancel.Connect());
            if(slots.Count!=8 || slots[7].Account.SignedIn || !slots[7].VerifiedEmpty ||
                opened.Count!=5 || cancel.Running || !cancel.Message.Contains("停止"))
                throw new Exception("Cancellation reconciles empty login and stops queue");
            Environment.SetEnvironmentVariable("TRIO_CASE","limit-browser");
            var limit=new BrowserPanel(this,-1,choices,()=>{},open);
            click(limit,1);click(limit,2);
            WaitFor(limit.Connect());
            if(slots.Count!=8 || slots[7].Account.SignedIn || opened.Count!=6 ||
                !limit.Message.Contains("设备") || limit.Message.Contains("SECRET"))
                throw new Exception("Stop on official device limit without disclosing server detail");
            Environment.SetEnvironmentVariable("TRIO_CASE","browser");
            var single=new BrowserPanel(this,0,choices,()=>{},open);
            click(single,1);click(single,2);
            WaitFor(single.Connect());
            if(opened.Count!=7 || opened.Last()!=choices[2] || !slots[0].Account.IsChat ||
                data.Slots[0].Percent(project)!=60 || !slots[7].VerifiedEmpty)
                throw new Exception("Targeted login preserves allocation");
            Environment.SetEnvironmentVariable("TRIO_CASE",null);
            Console.WriteLine("PASS browser UI: cancellation, reuse of verified empty slot, device limit, targeted login");
        }
        void WaitFor(System.Threading.Tasks.Task task)
        {
            var timeout=DateTime.Now.AddSeconds(60);
            while(!task.IsCompleted)
            {
                if(DateTime.Now>timeout) throw new TimeoutException();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                System.Threading.Thread.Sleep(15);
            }
            task.GetAwaiter().GetResult();
        }
        void Pump()
        {
            var timeout=DateTime.Now.AddSeconds(30);
            while(slots.Any(s=>s.Working))
            {
                if(DateTime.Now>timeout) throw new TimeoutException();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                System.Threading.Thread.Sleep(20);
            }
        }
    }

    class ViewTests
    {
        public static void Draw(FrameworkElement view,int width,int height,string root,string file)
        {
            view.Width=width;view.Height=height;
            for(int k=0;k<2;k++) {
                view.Measure(new Size(width,height));
                view.Arrange(new Rect(0,0,width,height));
                view.UpdateLayout();
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
            }
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            image.Render(view);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using(var fileOut=File.Create(Path.Combine(root,file+".png"))) encoder.Save(fileOut);
        }
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
                System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
                var dir=Path.Combine(args[0],"View-"+Guid.NewGuid().ToString("N"));
                var desk=new Desk(new Store(dir),new Window(),"codex.exe");
                var browser=new Desk(new Store(dir+"-browser"),new Window(),Path.Combine(args[0],"FakeCodex.exe"));
                browser.CheckBrowserFlow(args[0]);
                desk.CheckViews(args[0]);
                return 0;
            }
            catch(Exception e){Console.Error.WriteLine(e); return 1;}
        }
    }
}
