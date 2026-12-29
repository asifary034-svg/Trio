using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using System.IO;
using System.Diagnostics;

namespace SlotDesk
{
    partial class Desk
    {
        bool AddAccount()
        {
            if (slots.Any(x=>x.LoggingIn)) return false;
            int n=slots.Count+1;
            while (data.Slots.Any(x=>x.Name=="账号 "+n.ToString("00"))) n++;
            data.Slots.Add(new Profile{Name="账号 "+n.ToString("00")});
            try { data.Save(); }
            catch {data.Slots.RemoveAt(data.Slots.Count-1);return false;}
            slots.Add(new Slot());
            Render();
            Get<ScrollViewer>("Scroll").ScrollToEnd();
            return true;
        }
        void RemoveAccount(int i)
        {
            if (slots.Any(x=>x.Working)||slots[i].Running) return;
            if(!Dialog("移除「"+data.Slots[i].Name+"」","这会移除此账号卡片及其本地预算设置，不会删除项目文件。","确认移除",true,null)) return;
            if (slots.Any(x=>x.Working)||slots[i].Running) return;
            var old=data.Slots[i];
            data.Slots.RemoveAt(i);
            try {data.Save();}
            catch {data.Slots.Insert(i,old);SaveError();return;}
            slots.RemoveAt(i);
            Render();
        }
        string ChooseFolder(Window parent)
        {
            try
            {
                string chosen=FolderPicker.Choose(new WindowInteropHelper(parent).Handle,null);
                if (chosen==null) return null;
                chosen=Path.GetFullPath(chosen);
                if((chosen.TrimEnd('\\')+"\\").StartsWith(data.Root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))
                    throw new IOException();
                return chosen;
            }
            catch
            {
                MessageBox.Show(parent,"请选择可访问的项目目录，不能使用 Trio 的账号资料目录。","无法选择项目");
                return null;
            }
        }

        Window Child(string title,double width,double height)
        {
            var w=new Window {Owner=owner,Title=title+"   ·   Trio",ShowInTaskbar=false,
                Width=Math.Min(width,SystemParameters.WorkArea.Width-24),Height=Math.Min(height,SystemParameters.WorkArea.Height-24),
                MinWidth=480,MinHeight=340};
            Art.Theme(w);
            w.WindowStartupLocation=WindowStartupLocation.CenterOwner;
            w.Resources=Screen.Resources;
            w.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape) w.DialogResult=false;};
            return w;
        }
        bool Project(int i)
        {
            var p=data.Slots[i];
            if (slots[i].Running) return false;
            if (!p.Shares.Any(x=>x.Value>0)) {Allocation(i);return false;}
            var w=Child("选择项目",536,466);
            var body=new DockPanel { Margin=new Thickness(24) };
            w.Content=body;
            var title=Art.Text(p.Name+"  ·  选择项目",20,Art.Main,true);
            Art.Space(title,0,0,0,14);
            Art.DockTo(body,title,Dock.Top);
            bool edit=false;
            var editBtn=Art.Btn("budget","管理项目与额度",delegate{edit=true;w.DialogResult=false;},Art.Accent[0]);
            Art.Space(editBtn,0,12,0,0);
            Art.DockTo(body,editBtn,Dock.Bottom);
            var list=new StackPanel();
            body.Children.Add(new ScrollViewer { Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            string selection=null;
            foreach (var pair in p.Shares.Where(x=>x.Value>0))
            {
                string path=pair.Key;
                var b=Art.Btn("folder",path,delegate{selection=path;w.DialogResult=true;},Art.Main);
                b.Height=76;
                b.Background=Art.B(Art.Card);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                Art.Space(b,0,3,6,3);
                var line=new StackPanel();
                var top=new DockPanel();
                var label=Art.Text((path==p.Project ? "已选   ":"")+pair.Value+"%",14,Art.Accent[i%3],true);
                Art.DockTo(top,label,Dock.Right);
                var name=Path.GetFileName(path);
                top.Children.Add(Art.Text(string.IsNullOrEmpty(name)?path:name,16,Art.Main,true));
                line.Children.Add(top);
                var note=Art.Text(path,13,Art.Muted);
                Art.Space(note,0,4,0,0);
                line.Children.Add(note);
                b.Content=line;
                b.ToolTip=path;
                list.Children.Add(b);
            }
            if (w.ShowDialog()!=true)
            {
                if(edit) Allocation(i);
                return false;
            }
            string old=p.Project;
            p.Project=selection;
            try { data.Save(); } catch { p.Project=old;SaveError();return false; }
            Render();
            return true;
        }
        void Allocation(int focus=-1)
        {
            if (slots.Count==0 || slots.Any(s=>s.Working)) return;
            var paths=data.Slots.SelectMany(p=>p.Shares.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var w=Child("额度分配",Math.Max(820,360+slots.Count*166.0),605);
            var editor=new BudgetGrid(data,slots,paths,w,focus,ChooseFolder);
            w.Content=editor.Body;
            if(w.ShowDialog()==true) Render();
        }
    }

    sealed class BudgetGrid
    {
        public readonly DockPanel Body = new DockPanel { Margin=new Thickness(25,24,25,20) };
        readonly Store data;
        readonly List<Slot> slots;
        readonly List<string> paths;
        readonly Window window;
        readonly Grid matrix=new Grid();
        readonly ScrollViewer viewer=new ScrollViewer {HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        readonly Button save;
        readonly TextBlock notice=Art.Text("",13,"#FFC798");
        readonly List<TextBox[]> rows=new List<TextBox[]>();
        readonly List<TextBox> levels=new List<TextBox>();
        readonly List<TextBlock> reserves=new List<TextBlock>();
        readonly int n;
        bool changing;
        public BudgetGrid(Store store,List<Slot> active,List<string> folders,Window parent,int focus,Func<Window,string> pick)
        {
            data=store;slots=active;paths=folders;window=parent;n=slots.Count;
            var bar=new DockPanel();
            var add=Art.Btn("plus","添加项目",delegate{
                string path=pick(window);
                if (path==null) return;
                if (paths.Contains(path,StringComparer.OrdinalIgnoreCase))
                {
                    MessageBox.Show(window,"这个项目已在表中。","Trio");return;
                }
                paths.Add(path);
                rows.Add(NewRow(path));
                Rebuild();
                viewer.ScrollToBottom();
                TextBox cell=rows.Last()[Math.Max(focus,0)];
                cell.Focus();cell.SelectAll();
            },Art.Main);
            add.Background=Art.B("#282E36");
            Art.DockTo(bar,add,Dock.Right);
            bar.Children.Add(Art.Text("按账号分配额度",23,Art.Main,true));
            Art.DockTo(Body,bar,Dock.Top);
            var info=Art.Text("每列代表一个账号，每个周期按 100% 计算。项目填 0 表示不关联，未分配的部分自动预留。",14,"#C5CDD7");
            info.TextWrapping=TextWrapping.Wrap;
            Art.Space(info,0,10,0,17);
            Art.DockTo(Body,info,Dock.Top);

            var bottom=new DockPanel();
            var actions=Art.Row();
            var back=Art.Btn(null,"取消",delegate{window.DialogResult=false;},Art.Main);
            back.Width=80;
            back.IsCancel=true;
            save=Art.Btn(null,"保存分配",Commit,"#111B19");
            save.Background=Art.B(Art.Accent[0]);
            save.Width=110;
            save.FontWeight=FontWeights.SemiBold;
            save.IsDefault=true;
            actions.Children.Add(back);actions.Children.Add(save);
            Art.DockTo(bottom,actions,Dock.Right);
            notice.TextWrapping=TextWrapping.Wrap;
            Art.Space(notice,0,0,8,0);
            bottom.Children.Add(notice);
            Art.Space(bottom,0,14,0,0);
            Art.DockTo(Body,bottom,Dock.Bottom);
            var explain=Art.Text("预警线按账号实际剩余量触发，填 0 关闭。项目用量由本机根据终端运行期间的账号变化估算，其他客户端的消耗也可能计入。预算仅用于提醒。",13,Art.Muted);
            explain.TextWrapping=TextWrapping.Wrap;
            explain.LineHeight=21;
            Art.Space(explain,0,14,0,0);
            Art.DockTo(Body,explain,Dock.Bottom);
            viewer.Content=matrix;
            Body.Children.Add(viewer);

            for(int i=0;i<n;i++)
            {
                levels.Add(Cell(data.Slots[i].Alert,data.Slots[i].Name+" 预警线"));
                reserves.Add(Art.Text("",15,Art.Main,true));
            }
            foreach(string path in paths) rows.Add(NewRow(path));
            Rebuild();
            if (focus>=0) viewer.ScrollToHorizontalOffset(Math.Max(0,(focus-1)*155));
        }
        TextBox Cell(int value,string label)
        {
            var b=new TextBox { Text=value.ToString(),Width=72,Height=33,MaxLength=3,FontSize=15,
                Background=Art.B("#111418"),Foreground=Art.B(Art.Main),BorderBrush=Art.B("#454D59"),
                CaretBrush=Art.B(Art.Main),HorizontalContentAlignment=HorizontalAlignment.Center,
                VerticalContentAlignment=VerticalAlignment.Center };
            AutomationProperties.SetName(b,label);
            b.GotKeyboardFocus+=delegate{ b.SelectAll(); };
            b.TextChanged+=delegate{ if (!changing) Validate(); };
            return b;
        }
        TextBox[] NewRow(string path)
        {
            return data.Slots.Select(p=>Cell(p.Percent(path),p.Name+"  "+path)).ToArray();
        }
        void Put(int row,int col,FrameworkElement child)
        {
            var b=Art.Box(row==0 ? "#252A31" : row%2==1 ? Art.Card:"#1D2127",0);
            b.Padding=new Thickness(12,9,12,9);
            b.Margin=new Thickness(0,0,1,1);
            b.Child=child;
            Grid.SetRow(b,row);Grid.SetColumn(b,col);
            matrix.Children.Add(b);
        }
        void Field(int row,int col,TextBox text)
        {
            var line=Art.Row();line.HorizontalAlignment=HorizontalAlignment.Center;
            if(text.Parent!=null) ((Panel)text.Parent).Children.Remove(text);
            line.Children.Add(text);
            line.Children.Add(Art.Text("  %",14,Art.Muted));
            Put(row,col,line);
        }
        void Rebuild()
        {
            changing=true;
            foreach(var old in matrix.Children.OfType<Border>()) old.Child=null;
            matrix.Children.Clear();
            matrix.RowDefinitions.Clear();
            matrix.ColumnDefinitions.Clear();
            matrix.VerticalAlignment=VerticalAlignment.Top;
            for(int j=0;j<=n;j++) matrix.ColumnDefinitions.Add(new ColumnDefinition {
                MinWidth=j==0?264:153,Width=new GridLength(j==0?1.7:1,GridUnitType.Star)});
            for(int r=0;r<paths.Count+3;r++) matrix.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            Put(0,0,Art.Text("项目文件夹",14,"#CAD1DA",true));
            Put(1,0,Art.Text("剩余额度预警线",14,Art.Main));
            Put(2,0,Art.Text("自动预留",14,Art.Main));
            for(int i=0;i<n;i++)
            {
                var name=Art.Text(data.Slots[i].Name,15,Art.Accent[i%3],true);
                name.TextAlignment=TextAlignment.Center;
                name.ToolTip=data.Slots[i].Name;
                Put(0,i+1,name);
                Field(1,i+1,levels[i]);
                reserves[i].TextAlignment=TextAlignment.Center;
                Put(2,i+1,reserves[i]);
            }
            for(int r=0;r<paths.Count;r++)
            {
                int line=r;
                var p=paths[r];
                var l=new DockPanel();
                var remove=Art.Btn("close","",delegate{
                    if (MessageBox.Show(window,"从分配表中移除此项目？这不会删除项目文件。","Trio",
                        MessageBoxButton.OKCancel, MessageBoxImage.Question)!=MessageBoxResult.OK) return;
                    rows.RemoveAt(line);paths.RemoveAt(line);Rebuild();
                },Art.Muted,"移除项目  "+p);
                remove.Width=32;remove.Padding=new Thickness(0);
                Art.DockTo(l,remove,Dock.Right);
                var labels=new StackPanel();
                var shortName=Path.GetFileName(p);
                labels.Children.Add(Art.Text(string.IsNullOrEmpty(shortName)?p:shortName,15,Art.Main,true));
                labels.Children.Add(Art.Text(p,12,Art.Muted));
                labels.ToolTip=p;
                l.Children.Add(labels);
                Put(r+3,0,l);
                for(int i=0;i<n;i++) Field(r+3,i+1,rows[r][i]);
            }
            changing=false;
            Validate();
        }
        static int Parse(TextBox b)
        {
            int value;
            return int.TryParse(b.Text,NumberStyles.None,CultureInfo.InvariantCulture,out value) && value<=100 ? value:-1;
        }
        void Validate()
        {
            string error="";
            for(int i=0;i<n;i++)
            {
                var p=data.Slots[i];
                int sum=rows.Sum(r=>Parse(r[i]));
                bool valid=Parse(levels[i])>=0 && rows.All(r=>Parse(r[i])>=0);
                if(!valid) error="请输入 0 到 100 的整数。";
                else if(sum>100) error=p.Name+" 分配超出 100%。";
                else if(slots[i].Running && (paths.IndexOf(p.Project)<0 || Parse(rows[paths.IndexOf(p.Project)][i])<1))
                    error="该项目仍在运行，请保留它的分配。";
                reserves[i].Text=!valid?"—":sum>100 ? "超出 "+(sum-100)+"%":(100-sum)+"%";
                reserves[i].Foreground=Art.B(!valid || sum>100 ? "#FFA783":Art.Accent[i%3]);
            }
            save.IsEnabled=error=="";
            notice.Text=error!="" ? error : paths.Count==0 ? "点击「添加项目」选择文件夹。" : "同一个项目可以分配给多个账号。";
        }
        void Commit()
        {
            if(Apply()) window.DialogResult=true;
        }
        internal bool Apply()
        {
            Validate();
            if(!save.IsEnabled) return false;
            var old=data.Slots;
            data.Slots=new List<Profile>();
            for(int i=0;i<n;i++)
            {
                var p=old[i];
                var next=new Profile {Id=p.Id,Name=p.Name,Ledger=p.Ledger,Checks=p.Checks,Alert=Parse(levels[i])};
                for(int j=0;j<paths.Count;j++) next.Shares.Add(paths[j],Parse(rows[j][i]));
                next.Project=next.Percent(p.Project)>0?p.Project:paths.FirstOrDefault(path=>next.Percent(path)>0);
                data.Slots.Add(next);
            }
            try {data.Save();}
            catch {data.Slots=old;notice.Text="无法保存分配，请检查本地目录权限。";return false;}
            return true;
        }
    }
}
