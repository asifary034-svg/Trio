// Trio 悬浮窗的双环额度表，外圈显示第一周期，内圈显示第二周期。
using System;
using System.Windows;
using System.Windows.Media;

namespace SlotDesk
{
    internal sealed class QuotaDial : FrameworkElement
    {
        static readonly Point Center = new Point(0, 0);
        readonly int? outer, inner;
        readonly SolidColorBrush outerInk, innerInk, emblem;
        readonly Geometry mark;

        public QuotaDial(int? outer, int? inner, string outerColor, string innerColor, int accountIndex, double size)
        {
            Width = Height = size;
            IsHitTestVisible = false;
            this.outer = outer;
            this.inner = inner;
            outerInk = Art.B(outerColor ?? Art.Accent[0]);
            innerInk = Art.B(innerColor ?? Art.Accent[1]);
            int shape = (accountIndex % 3 + 3) % 3;
            emblem = Art.B(Art.Accent[shape]);
            // 与账号卡片的三种标志一致，以圆心为原点，缩小后仍能辨认。
            mark = Geometry.Parse(shape == 0
                ? "M9,0 A9,9 0 1 0 -9,0 A9,9 0 1 0 9,0 Z M4,0 A4,4 0 1 0 -4,0 A4,4 0 1 0 4,0 Z"
                : shape == 1 ? "M0,-10 L10,0 0,10 -10,0 Z M0,-5 L5,0 0,5 -5,0 Z"
                : "M0,-10 L10,8 -10,8 Z M0,-2 L5,8 -5,8 Z");
            mark.Freeze();
        }

        static Pen Stroke(Brush tint, double width)
        {
            var pen = new Pen(tint, width) {
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
            };
            pen.Freeze();
            return pen;
        }

        // WPF 的纵轴向下，按此坐标可从十二点方向顺时针定位。
        static Point At(double radius, double fraction)
        {
            double angle = 2 * Math.PI * fraction;
            return new Point(radius * Math.Sin(angle), -radius * Math.Cos(angle));
        }

        static void Ticks(DrawingContext dc)
        {
            var major = Stroke(Art.B("#85929E"), 1.25);
            var minor = Stroke(Art.B("#4D5662"), 0.95);
            for (int i = 0; i < 50; ++i)
            {
                bool tenth = i % 5 == 0;
                dc.DrawLine(tenth ? major : minor, At(tenth ? 41.7 : 43.4, i / 50.0), At(45, i / 50.0));
            }
        }

        static void Ring(DrawingContext dc, int? remaining, SolidColorBrush ink,
                         double radius, double width, bool compact)
        {
            // 未知额度只留一条细暗轨，明确为零时保留完整轨道。
            if (!remaining.HasValue)
            {
                dc.DrawEllipse(null, Stroke(Art.B("#2B3038"), width * 0.48), Center, radius, radius);
                return;
            }
            dc.DrawEllipse(null, Stroke(Art.B("#262B32"), width), Center, radius, radius);
            dc.PushOpacity(0.095);
            dc.DrawEllipse(null, Stroke(ink, width), Center, radius, radius);
            dc.Pop();
            int percent = Math.Max(0, Math.Min(100, remaining.Value));
            if (percent == 0) return;
            var stroke = Stroke(ink, width);
            // 起点和终点相同的圆弧会被 WPF 省略，满额时直接画整圆。
            if (percent == 100)
            {
                dc.DrawEllipse(null, stroke, Center, radius, radius);
                return;
            }
            var end = At(radius, percent / 100.0);
            var arc = new StreamGeometry();
            using (var path = arc.Open())
            {
                path.BeginFigure(At(radius, 0), false, false);
                path.ArcTo(end, new Size(radius, radius), 0, percent > 50, SweepDirection.Clockwise, true, false);
            }
            arc.Freeze();
            dc.DrawGeometry(null, stroke, arc);
            if (!compact)
            {
                dc.PushOpacity(0.76);
                dc.DrawEllipse(Brushes.White, null, end, width * 0.21, width * 0.21);
                dc.Pop();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double side = Math.Min(ActualWidth, ActualHeight);
            if (side <= 0) return;
            // 小窗省去刻度和端点高光，给双环和账号标志多留几个像素。
            bool compact = side < 64;
            double scale = side / (compact ? 36.0 : 92.0);
            dc.PushTransform(new TranslateTransform(ActualWidth / 2, ActualHeight / 2));
            dc.PushTransform(new ScaleTransform(scale, scale));
            if (!compact) Ticks(dc);
            Ring(dc, outer, outerInk, compact ? 15.5 : 35.75, compact ? 3.8 : 7.5, compact);
            Ring(dc, inner, innerInk, compact ? 10.5 : 25.5, compact ? 3.2 : 6.5, compact);
            if (!compact)
            {
                dc.PushOpacity(0.08);
                dc.DrawEllipse(emblem, null, Center, 18.5, 18.5);
                dc.Pop();
            }
            double iconScale = compact ? 0.56 : 1;
            dc.PushTransform(new ScaleTransform(iconScale, iconScale));
            dc.DrawGeometry(null, Stroke(emblem, compact ? 2.2 : 1.85), mark);
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}
