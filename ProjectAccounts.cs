using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace SlotDesk
{
    partial class Desk
    {
        string lastProject;

        string[] AssignedProjects()
        {
            return data.Slots.SelectMany(p=>p.Shares.Where(x=>x.Value>0).Select(x=>x.Key))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        void ChooseAccount()
        {
            if (slots.Any(s=>s.Working) || slots.Count==0) return;
            if (AssignedProjects().Length==0) Allocation();
            while (AssignedProjects().Length>0 && !slots.Any(s=>s.Working))
            {
                int selected=-1;
                bool edit=false;
                var w=Child("按项目选账号",925,640);
                w.MinWidth=Math.Min(760,SystemParameters.WorkArea.Width-24);
                w.Content=ProjectAccounts((index,path)=>{
                    selected=index;
                    lastProject=path;
                    w.DialogResult=true;
                },delegate {edit=true;w.DialogResult=false;});
                if (w.ShowDialog()==true)
                {
                    if (SelectForProject(selected,lastProject)) Activate(selected);
                    return;
                }
                if (!edit) return;
                Allocation();
            }
        }

        bool SelectForProject(int i,string path)
        {
            if (i<0 || i>=slots.Count || slots[i].Running || slots[i].Working ||
                !slots[i].Account.IsChat || slots[i].Error!=null || data.Slots[i].Percent(path)<=0) return false;
            var target=data.Slots[i];
            string old=target.Project;
            target.Project=path;
            try {data.Save();}
            catch {target.Project=old;SaveError();return false;}
            Render();
            return true;
        }

        DockPanel ProjectAccounts(Action<int,string> select,Action edit)
        {
            var projects=AssignedProjects();
            var body=new DockPanel { Margin=new Thickness(24) };
            var top=new DockPanel();
            var change=Art.Btn("budget","编辑分配",edit,Art.Main);
            change.Background=Art.B("#272C34");
            Art.DockTo(top,change,Dock.Right);
            top.Children.Add(Art.Text("按项目选账号",23,Art.Main,true));
            Art.DockTo(body,top,Dock.Top);
            var hint=Art.Text("使用所选账号打开新的 CLI 会话。项目文件保留，已有会话和对话历史不会切换。",14,Art.Muted);
            hint.TextWrapping=TextWrapping.Wrap;
            Art.Space(hint,0,10,0,22);
            Art.DockTo(body,hint,Dock.Top);
            var projectList=new StackPanel();
            var accountList=new StackPanel();
            var right=new ScrollViewer { Content=accountList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            var left=new ScrollViewer { Content=projectList,Width=205,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            Art.Space(left,0,0,20,0);
            Art.DockTo(body,left,Dock.Left);
            body.Children.Add(right);
            Action<string> show=path=>{
                foreach (Button b in projectList.Children)
                    b.Background=Art.B((string)b.Tag==path?"#203B36":"#191C21");
                accountList.Children.Clear();
                right.ScrollToTop();
                for(int j=0;j<slots.Count;j++)
                {
                    int i=j;
                    Profile p=data.Slots[i];
                    int share=p.Percent(path);
                    if(share<=0) continue;
                    Slot s=slots[i];
                    Account a=s.Account;
                    var box=Art.Box(Art.Card,11);
                    box.Padding=new Thickness(15,12,15,12);
                    Art.Space(box,0,0,5,9);
                    var line=new DockPanel();
                    box.Child=line;
                    string reason=s.Running?"运行中":s.Working?"处理中":s.Error!=null?"请先刷新":
                        !a.IsChat?"请先登录":null;
                    var start=Art.Btn(null,reason??"打开新会话",delegate{select(i,path);},"#12171A");
                    start.IsEnabled=reason==null;
                    start.Background=Art.B(Art.Accent[i%3]);
                    start.Width=111;
                    start.VerticalAlignment=VerticalAlignment.Center;
                    AutomationProperties.SetName(start,p.Name+" "+(reason??"打开新会话"));
                    Art.Space(start,10,0,0,0);
                    Art.DockTo(line,start,Dock.Right);
                    var info=new StackPanel();
                    var name=new DockPanel();
                    Art.DockTo(name,Art.Text("项目分配 "+share+"%",13,Art.Accent[i%3]),Dock.Right);
                    name.Children.Add(Art.Text(p.Name,16,Art.Main,true));
                    info.Children.Add(name);
                    string quota=string.Join("     ",new[]{a.First,a.Second}.Where(q=>q!=null)
                        .Select(q=>q.Label+"剩余 "+q.Remaining+"%"));
                    if (quota=="") quota=a.Issue??"暂无额度数据";
                    var status=Art.Text(quota,14,p.Low(a)?"#FFBB85":Art.Main);
                    status.ToolTip=quota;
                    Art.Space(status,0,5,0,4);
                    info.Children.Add(status);
                    string identity=a.IsChat?a.DisplayEmail(showEmail):"在总览中登录后可用";
                    if(a.Updated.HasValue) identity+="    ·    "+a.Updated.Value.ToString("HH:mm")+" 更新";
                    info.Children.Add(Art.Text(identity,12,Art.Muted));
                    line.Children.Add(info);
                    accountList.Children.Add(box);
                }
            };
            foreach(string path in projects)
            {
                string title=Path.GetFileName(path);
                var b=Art.Btn(null,path,delegate{show(path);},Art.Main);
                b.Tag=path;
                b.ToolTip=path;
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                b.Height=66;
                var content=new StackPanel();
                content.Children.Add(Art.Text(string.IsNullOrEmpty(title)?path:title,15,Art.Main,true));
                var sub=Art.Text(path,12,Art.Muted);
                Art.Space(sub,0,4,0,0);
                content.Children.Add(sub);
                b.Content=content;
                Art.Space(b,0,0,0,8);
                projectList.Children.Add(b);
            }
            if(projects.Length>0) show(projects.Contains(lastProject)?lastProject:projects[0]);
            return body;
        }
    }
}
