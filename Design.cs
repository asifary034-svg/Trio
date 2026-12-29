using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Collections.Generic;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Markup;
using System.Reflection;

namespace SlotDesk
{
    static class Art
    {
        public static readonly string[] Accent = { "#92EFCE", "#B7B0FF", "#FFBE8E" };
        public static readonly string[] Soft = { "#1B3633", "#2E2A46", "#402F27" };
        public const string Main = "#F3F5F7", Muted = "#A5AEBA", Line = "#32363D", Card = "#191C21";
        public static SolidColorBrush B(string hex)
        {
            var value = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            value.Freeze();
            return value;
        }
        public static Grid Screen()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("UI.xaml"))
                return (Grid)XamlReader.Load(stream);
        }
        public static TextBlock Text(string value, double size, string color, bool bold=false)
        {
            return new TextBlock {
                Text=value??"", FontSize=size, Foreground=B(color), VerticalAlignment=VerticalAlignment.Center,
                FontWeight=bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming=TextTrimming.CharacterEllipsis
            };
        }
        public static void Space(FrameworkElement e, double left, double top, double right, double bottom)
        {
            e.Margin = new Thickness(left,top,right,bottom);
        }
        public static StackPanel Row()
        {
            return new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        }
        public static void DockTo(DockPanel panel, UIElement item, Dock side)
        {
            DockPanel.SetDock(item,side);
            panel.Children.Add(item);
        }
        public static Border Rule()
        {
            return new Border {Height=1, Background=B(Line)};
        }
        public static Border Box(string bg, double r)
        {
            return new Border { Background=B(bg), CornerRadius=new CornerRadius(r) };
        }
        static readonly Dictionary<string,string> Paths = new Dictionary<string,string> {
            {"float","M19,8 V6 Q19,4 17,4 H5 Q3,4 3,6 V15 Q3,17 5,17 H8 M11,13 Q11,11 13,11 H20 Q22,11 22,13 V18 Q22,20 20,20 H13 Q11,20 11,18Z"},
            {"pin","M14,3 L21,10 M15,4 L10,9 L6,9 L5,10 L14,19 L15,18 L15,14 L20,9 M9.5,14.5 L3,21"},
            {"fold","M5,15 L12,8 L19,15"},
            {"unfold","M5,9 L12,16 L19,9"},
            {"dash","M4,12 H20"},
            {"browser","M3,6 Q3,3 6,3 H18 Q21,3 21,6 V18 Q21,21 18,21 H6 Q3,21 3,18 Z M3,9 H21 M6,6 H6.25 M9,6 H9.25 M9,15 H15 M12,12 V18"},
            {"pulse","M2,13 H6 L9,4 L14,20 L17,10 L19,13 H22"},
            {"table","M3,5 H5 M9,5 H21 M3,12 H5 M9,12 H21 M3,19 H5 M9,19 H21"},
            {"grid","M3,3 H10 V10 H3Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14Z"},
            {"plus","M12,4 V20 M4,12 H20"},
            {"budget","M3,6 H12 M16,6 H21 M3,12 H6 M10,12 H21 M3,18 H14 M18,18 H21 M16,6 A2,2 0 1 1 12,6 A2,2 0 1 1 16,6 M10,12 A2,2 0 1 1 6,12 A2,2 0 1 1 10,12 M18,18 A2,2 0 1 1 14,18 A2,2 0 1 1 18,18"},
            {"eye", "M2,12 Q12,-3 22,12 Q12,27 2,12Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12"},
            {"hide", "M3,3 L21,21 M10,5 Q17,4 22,12 L19,15 M15,18 Q8,21 2,12 L5,8 M9,10 A3,3 0 0 0 14,15"},
            {"help", "M22,12 A10,10 0 1 1 2,12 A10,10 0 1 1 22,12 M9,9 C9,5 16,5 15,10 Q14.8,11 13,12 Q12,12.5 12,14 M12,17 L12,17.5"},
            {"refresh","M20,10 A8.2,8.2 0 0 0 6,6 L3,9 M3,4 V9 H8 M4,14 A8.2,8.2 0 0 0 18,18 L21,15 M21,20 V15 H16"},
            {"folder","M2,7 Q2,5 4,5 H9 L12,8 H20 Q22,8 22,10 V18 Q22,20 20,20 H4 Q2,20 2,18 Z M2,11 H22"},
            {"chev", "M9,6 L15,12 L9,18"},
            {"link", "M5,19 L19,5 M7,5 H19 V17"},
            {"terminal","M4,5 L11,12 L4,19 M13,19 H21"},
            {"login","M14,3 H19 Q21,3 21,5 V19 Q21,21 19,21 H14 M9,7 L14,12 L9,17 M3,12 H14"},
            {"exit","M10,3 H5 Q3,3 3,5 V19 Q3,21 5,21 H10 M15,7 L20,12 L15,17 M9,12 H20"},
            {"edit","M4,16 L16,4 Q17,3 18,4 L20,6 Q21,7 20,8 L8,20 L3,21 Z M14,6 L18,10"},
            {"clock","M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,7 V12 L16,14"},
            {"close","M5,5 L19,19 M5,19 L19,5"},
            {"info","M22,12 A10,10 0 1 1 2,12 A10,10 0 1 1 22,12 M12,11 V17 M12,7 V7.5"},
            {"shape0","M21,12 A9,9 0 1 0 3,12 A9,9 0 1 0 21,12 M16,12 A4,4 0 1 0 8,12 A4,4 0 1 0 16,12"},
            {"shape1","M12,2 L22,12 L12,22 L2,12Z M12,7 L17,12 L12,17 L7,12Z"},
            {"shape2","M12,2 L22,20 H2 Z M12,10 L17,20 H7Z"},
            {"more", "M4,12 h0.2 M12,12 h0.2 M20,12 h0.2"}
        };
        public static FrameworkElement Icon(string key, double size, Brush brush)
        {
            var path = new Path {
                Data=Geometry.Parse(Paths[key]), Stroke=brush, StrokeThickness=key=="more" ? 3.5 : 1.75,
                StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,
                StrokeLineJoin=PenLineJoin.Round
            };
            var c = new Canvas { Width=24, Height=24 };
            c.Children.Add(path);
            return new Viewbox { Width=size, Height=size, Child=c, VerticalAlignment=VerticalAlignment.Center };
        }
        public static void Content(Button button, string icon, string label, string tip=null)
        {
            var h=Row();
            if (icon!=null)
            {
                var vector=Icon(icon, icon=="more" ? 20 : 18,button.Foreground);
                if (!string.IsNullOrEmpty(label)) Space(vector,0,0,8,0);
                h.Children.Add(vector);
            }
            if (!string.IsNullOrEmpty(label))
                h.Children.Add(new TextBlock {Text=label,VerticalAlignment=VerticalAlignment.Center});
            button.Content=h;
            AutomationProperties.SetName(button,tip??label);
            button.ToolTip=tip;
        }
        public static Button Btn(string icon, string label, Action onClick, string color, string tip=null)
        {
            var b = new Button {Foreground=B(color)};
            Content(b,icon,label,tip);
            b.Click += delegate {onClick();};
            return b;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        public static void Theme(Window w)
        {
            w.FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
            w.Background=B("#101215");
            w.Foreground=B(Main);
            w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
            w.SourceInitialized+= delegate {
                try {
                    int dark=1;
                    DwmSetWindowAttribute(new WindowInteropHelper(w).Handle,20,ref dark,4);
                } catch { }
            };
        }
    }

    // Three original geometric studies, drawn directly as vector contours.
    sealed class Orbit : FrameworkElement
    {
        readonly int index;
        public Orbit(int i) { index=i%3; Height=135; IsHitTestVisible=false; }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var tint=Art.B(Art.Accent[index]);
            double x=ActualWidth/2, y=ActualHeight/2;
            dc.PushTransform(new TranslateTransform(x, y));
            for (int j=-10;j<=10;j++) for (int k=-5;k<=5;k++)
            {
                double d=(j*j/105.0)+(k*k/34.0);
                if (d>=1) continue;
                dc.PushOpacity((1-d)*0.22);
                dc.DrawEllipse(tint, null, new Point(j*13,k*12),0.85,0.85);
                dc.Pop();
            }
            dc.PushTransform(new RotateTransform(index==1 ? -26 : -31));
            var stroke = new Pen(tint,1.05);
            stroke.Freeze();
            int n=18;
            for (int j=0;j<n;j++)
            {
                double a=j*1.0/(n-1);
                dc.PushOpacity(0.24+0.64*a);
                if (index==0)
                {
                    dc.DrawEllipse(null,stroke,new Point((a-.5)*58,0),22,41);
                }
                else if (index==1)
                {
                    dc.PushTransform(new RotateTransform(a*154));
                    dc.DrawRoundedRectangle(null,stroke,new Rect(-44,-28,88,56),13,13);
                    dc.Pop();
                }
                else
                {
                    double radius=43*Math.Sqrt(1-Math.Pow(1.86*(a-0.5),2));
                    dc.DrawEllipse(null,stroke,new Point(0,(a-0.5)*80),radius,radius*0.47);
                }
                dc.Pop();
            }
            dc.Pop();
            dc.Pop();
        }
    }

    sealed class Meter : FrameworkElement
    {
        readonly int percent;
        readonly Brush color;
        public Meter(int value, string tint)
        {
            percent=value; color=Art.B(tint); Height=8;
        }
        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRoundedRectangle(Art.B("#30353D"),null,new Rect(0,0,ActualWidth,8),4,4);
            if (percent>0) dc.DrawRoundedRectangle(color,null,new Rect(0,0,ActualWidth*percent/100.0,8),4,4);
        }
    }
}
