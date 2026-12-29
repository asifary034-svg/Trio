using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace SlotDesk
{
    partial class Desk
    {
        Button floatButton;
        WidgetPlacement placement;
        QuotaWidget widget;

        void SetupWidget()
        {
            placement=WidgetPlacement.Load(data.Root);
            floatButton=Get<Button>("Float");
            floatButton.Click+=delegate {ToggleWidget();};
            WidgetButton();
        }
        void WidgetButton()
        {
            floatButton.Foreground=Art.B(widget!=null ? Art.Accent[0] : "#D5D9DD");
            floatButton.Background=widget!=null ? Art.B(Art.Soft[0]) : Brushes.Transparent;
            Art.Content(floatButton,"float","悬浮窗",widget==null?"打开额度悬浮窗  (F8)":"关闭额度悬浮窗  (F8)");
        }
        public void RestoreWidget()
        {
            if(placement.Visible && widget==null && !closing) ToggleWidget();
        }
        void ToggleWidget()
        {
            if(closing) return;
            if(widget!=null) {widget.Close();return;}
            widget=new QuotaWidget(this);
            widget.Show();
            placement.Visible=true;
            placement.Save(data.Root);
            WidgetButton();
        }

        // 悬浮窗只订阅主界面的额度快照。切换焦点账号不改变登录、项目或终端。
        internal sealed partial class QuotaWidget
        {
            readonly Desk desk;
            readonly WidgetPlacement prefs;
            internal readonly Border Body;
            internal readonly Window Frame;
            internal Slot Selected {get;private set;}
            readonly List<int> visible=new List<int>();
            bool disposed,dragging,moveQueued;
            double offset;
            ScrollViewer scroller;
            internal QuotaWidget(Desk source)
            {
                desk=source;
                prefs=desk.placement;
                // 独立顶层窗口在主窗最小化时仍然可见。退出由 Desk.Shutdown 统一处理。
                Frame=new Window
                {
                    Title="Trio · 额度悬浮窗",WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                    ShowInTaskbar=false,ShowActivated=false,Topmost=prefs.Pinned,AllowsTransparency=true,
                    Background=Brushes.Transparent,WindowStartupLocation=WindowStartupLocation.Manual,
                    FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),UseLayoutRounding=true,
                    SizeToContent=SizeToContent.WidthAndHeight
                };
                Body=new Border {Resources=desk.Screen.Resources,BorderThickness=new Thickness(1),
                    BorderBrush=Art.B("#384449"),SnapsToDevicePixels=true};
                TextOptions.SetTextFormattingMode(Body,TextFormattingMode.Display);
                System.Windows.Documents.TextElement.SetFontFamily(Body,Frame.FontFamily);
                Frame.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
                    if(e.IsRepeat) return;
                    if(e.Key==Key.Escape || e.Key==Key.F8)
                    {
                        if(e.Key==Key.F8 || prefs.Compact) Close(); else Fold();
                    }
                    else if(e.Key==Key.F5) Refresh();
                    else if(e.Key==Key.Left || e.Key==Key.Right) Step(e.Key==Key.Left ? -1 : 1);
                    else return;
                    e.Handled=true;
                };
                Frame.Closed+=delegate {
                    disposed=true;
                    Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=ScreensChanged;
                    if(desk.widget==this)
                    {
                        desk.widget=null;
                        if(!desk.closing)
                        {
                            prefs.Visible=false;
                            prefs.Save(desk.data.Root);
                            desk.WidgetButton();
                        }
                    }
                };
                Frame.SizeChanged+=delegate {QueuePosition();};
            }
            internal void Show()
            {
                Sync(false);
                var shadow=new Border {Background=Brushes.Black,
                    Effect=new DropShadowEffect{Color=Colors.Black,BlurRadius=14,ShadowDepth=3,Opacity=0.52}};
                var outer=new Grid{Margin=new Thickness(9)};
                System.Windows.Data.BindingOperations.SetBinding(shadow,Border.CornerRadiusProperty,
                    new System.Windows.Data.Binding("CornerRadius"){Source=Body});
                outer.Children.Add(shadow);
                outer.Children.Add(Body);
                Frame.Content=outer;
                double opacity=Frame.Opacity;
                Frame.Opacity=0;
                Frame.Show();
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=ScreensChanged;
                prefs.Position(Frame,false);
                Frame.Opacity=opacity;
                Fade(Body);
            }
            internal void Close() { if(!disposed) Frame.Close(); }
            void ScreensChanged(object sender,EventArgs args)
            {
                if(!Frame.Dispatcher.HasShutdownStarted)
                    Frame.Dispatcher.BeginInvoke(new Action(QueuePosition));
            }
            void QueuePosition()
            {
                if(disposed || dragging || moveQueued || !Frame.IsVisible) return;
                moveQueued=true;
                Frame.Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate {
                    moveQueued=false;
                    if(!disposed && !dragging) prefs.Position(Frame,false);
                }));
            }
            static void Fade(UIElement element)
            {
                if(!SystemParameters.ClientAreaAnimation) return;
                element.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0.55,1,TimeSpan.FromMilliseconds(145)){FillBehavior=FillBehavior.Stop});
            }
            void DragArea(FrameworkElement item)
            {
                item.Cursor=Cursors.SizeAll;
                item.ToolTip="拖动定位  ·  双击折叠或展开  ·  滚轮切换账号";
                Point start=new Point();
                item.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e) {
                    e.Handled=true;
                    if(e.ClickCount==2) {Fold();return;}
                    start=e.GetPosition(Frame);
                    item.CaptureMouse();
                };
                item.MouseLeftButtonUp+=delegate {item.ReleaseMouseCapture();};
                item.MouseMove+=delegate(object sender,MouseEventArgs e) {
                    if(!item.IsMouseCaptured || !Frame.IsVisible || e.LeftButton!=MouseButtonState.Pressed) return;
                    var delta=e.GetPosition(Frame)-start;
                    if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance &&
                       Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance) return;
                    item.ReleaseMouseCapture();
                    dragging=true;
                    try {Frame.DragMove();}
                    catch(InvalidOperationException) { }
                    finally {dragging=false;}
                    if(!disposed)
                    {
                        prefs.Position(Frame,true);
                        prefs.Save(desk.data.Root);
                        Sync(false);
                    }
                };
                Wheel(item);
            }
            void Wheel(FrameworkElement item)
            {
                item.MouseWheel+=delegate(object sender,MouseWheelEventArgs e) {
                    Step(e.Delta>0?-1:1);
                    e.Handled=true;
                };
            }
            internal void Pin()
            {
                prefs.Pinned=!prefs.Pinned;
                Frame.Topmost=prefs.Pinned;
                prefs.Save(desk.data.Root);
                Sync(false);
            }
            internal void Fold()
            {
                prefs.Compact=!prefs.Compact;
                prefs.Save(desk.data.Root);
                Sync(true);
                QueuePosition();
            }
            internal void Step(int direction)
            {
                if(visible.Count<=1) return;
                int pos=visible.IndexOf(desk.slots.IndexOf(Selected));
                Select(visible[(pos+direction+visible.Count)%visible.Count]);
            }
            internal void Select(int index)
            {
                if(!visible.Contains(index)) return;
                Selected=desk.slots[index];
                Sync(true);
            }
            internal void NextAlert()
            {
                var alerts=visible.Where(Warning).ToList();
                if(alerts.Count==0) return;
                int pos=alerts.IndexOf(desk.slots.IndexOf(Selected));
                Select(alerts[(pos+1)%alerts.Count]);
            }
            void MainWindow()
            {
                if(desk.closing || !desk.owner.IsEnabled) return;
                if(desk.owner.WindowState==WindowState.Minimized) desk.owner.WindowState=WindowState.Normal;
                desk.owner.Activate();
            }
            internal void Refresh()
            {
                if(desk.closing || desk.qualityOpen || desk.browserOpen || !desk.owner.IsEnabled ||
                    desk.slots.Any(s=>s.Working)) return;
                if(!System.IO.File.Exists(desk.exe)) MainWindow();
                desk.RefreshAll();
            }
            internal void Sync(bool animate)
            {
                if(disposed || dragging || desk.closing) return;
                if(scroller!=null && scroller.ViewportHeight>0) offset=scroller.VerticalOffset;
                scroller=null;
                visible.Clear();
                for(int i=0;i<desk.slots.Count;i++)
                {
                    var s=desk.slots[i];
                    if(s.Account.SignedIn || s.Error!=null || s.Working) visible.Add(i);
                }
                if(!visible.Contains(desk.slots.IndexOf(Selected)))
                {
                    var active=visible.Select(i=>desk.slots[i]);
                    Selected=active.FirstOrDefault(s=>s.Running) ?? active.FirstOrDefault(s=>s.Account.IsChat) ?? active.FirstOrDefault();
                }
                int current=desk.slots.IndexOf(Selected);
                if(animate && !prefs.Compact && current>=0)
                {
                    double top=visible.IndexOf(current)*RowHeight;
                    if(top<offset || top+RowHeight>offset+5*RowHeight)
                        offset=Math.Max(0,top-2*RowHeight);
                }
                offset=Math.Max(0,Math.Min(offset,(visible.Count-5)*RowHeight));
                Body.Width=prefs.Compact ? 252 : 364;
                Body.CornerRadius=new CornerRadius(prefs.Compact ? 29 : 20);
                Body.Background=Surface();
                Body.Child=prefs.Compact ? Mini(current) : Panel(current);
                if(animate) Fade(Body.Child);
            }
        }
    }
}
