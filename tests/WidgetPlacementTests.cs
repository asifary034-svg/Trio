using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace SlotDesk
{
    internal static class WidgetPlacementTests
    {
        static int checks;

        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            ++checks;
        }

        // 使用合成的工作区和窗口矩形，无需打开窗口或更改屏幕设置。
        static WidgetPlacement.Anchor LayoutChecks()
        {
            var work = new Rectangle(0, 48, 1920, 1032);
            var large = new Rectangle(120, 300, 360, 240);
            var small = new Rectangle(0, 0, 140, 64);
            WidgetPlacement.Anchor a, b;
            var r = WidgetPlacement.Layout(work, large, null, 96, false, out a);
            Check(r.Right == 1900 && r.Top == 68, "first show");
            var folded = WidgetPlacement.Layout(work, small, a, 96, false, out b);
            Check(folded.Right == r.Right && folded.Top == r.Top, "top right anchor");
            Check(WidgetPlacement.Layout(work, large, b, 96, false, out a) == r, "size round trip");
            var left = new Rectangle(-1920, -180, 1880, 1080);
            foreach (bool right in new[] {true, false})
            foreach (bool bottom in new[] {true, false})
            {
                var drag = new Rectangle(right ? left.Right - 424 : left.Left + 64,
                    bottom ? left.Bottom - 288 : left.Top + 48, large.Width, large.Height);
                r = WidgetPlacement.Layout(left, drag, null, 96, true, out a);
                Check(r == drag && a.Right == right && a.Bottom == bottom, "free placement");
                folded = WidgetPlacement.Layout(left, small, a, 96, false, out b);
                Check((right ? folded.Right == drag.Right : folded.Left == drag.Left) &&
                    (bottom ? folded.Bottom == drag.Bottom : folded.Top == drag.Top), "corner preserved");
            }
            var near = new Rectangle(-1920 + 3, left.Bottom - 241, large.Width, large.Height);
            r = WidgetPlacement.Layout(left, near, null, 96, true, out a);
            Check(r.Left == left.Left + 8 && r.Bottom == left.Bottom - 8, "near edge snap");
            r = WidgetPlacement.Layout(work, small, a, 144, false, out b);
            Check(r.Left == work.Left + 12 && r.Bottom == work.Bottom - 12, "removed monitor and DPI");
            var tiny = new Rectangle(30, 70, 200, 120);
            r = WidgetPlacement.Layout(tiny, large, b, 192, false, out a);
            Check(r == tiny, "tiny work area");
            r = WidgetPlacement.Layout(left, large, a, 96, false, out b);
            Check(r.Left == left.Left + 8 && r.Bottom == left.Bottom - 8, "restore across sizes");
            Check(WidgetPlacement.Layout(work, large, null, 192, false, out a).Right == 1880, "scaled margin");
            var outside = new Rectangle(-5000, 4000, 220, 90);
            Check(work.Contains(WidgetPlacement.Layout(work, outside, null, 96, true, out a)), "off screen drag");
            return b;
        }

        static void Preferences(string folder, WidgetPlacement.Anchor anchor)
        {
            string root = Path.Combine(folder, "悬浮窗 " + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(root, "widget.json");
            var p = WidgetPlacement.Load(root);
            Check(!p.Visible && p.Pinned && !p.Compact && !p.PositionData.HasValue, "missing preferences");
            p.Visible = true;
            p.Pinned = false;
            p.Compact = true;
            p.Save(root);
            var fresh = WidgetPlacement.Load(root);
            Check(fresh.Visible && !fresh.Pinned && fresh.Compact && !fresh.PositionData.HasValue, "no placement yet");
            p.PositionData = anchor;
            p.Save(root);
            fresh = WidgetPlacement.Load(root);
            Check(fresh.Visible && !fresh.Pinned && fresh.Compact && anchor.Equals(fresh.PositionData), "round trip");
            Check(Directory.GetFiles(root).Length == 1 && File.Exists(file), "no transient files");
            var json = new JavaScriptSerializer();
            var fields = (Map)json.DeserializeObject(File.ReadAllText(file));
            Check(fields.Count == 4 && ((Map)fields["position"]).Count == 7, "settings only");
            ((Map)fields["position"])["Dpi"] = 0;
            File.WriteAllText(file, json.Serialize(fields), new UTF8Encoding(false));
            Check(!WidgetPlacement.Load(root).PositionData.HasValue, "invalid scale");
            foreach (string bad in new[]{"", "{", "null", "[]", "{\"visible\":\"true\"}",
                "{\"visible\":true,\"compact\":false,\"pinned\":null}", new string('x', 5000)})
            {
                File.WriteAllText(file, bad, new UTF8Encoding(false));
                fresh = WidgetPlacement.Load(root);
                Check(!fresh.Visible && fresh.Pinned && !fresh.Compact && !fresh.PositionData.HasValue, "corrupt settings");
            }
            p.Save(root);
            Check(WidgetPlacement.Load(root).Visible, "recover after corrupt file");
            p.Save(file);
            Check(WidgetPlacement.Load(root).Visible, "invalid root cannot overwrite file");
        }

        public static int Main(string[] args)
        {
            if (args.Length != 1 || !Path.IsPathRooted(args[0])) return 2;
            try
            {
                Preferences(args[0], LayoutChecks());
                Console.WriteLine("PASS: {0} widget layout and preferences checks.", checks);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL after {0} checks: {1}", checks, error.Message);
                return 1;
            }
        }
    }
}
