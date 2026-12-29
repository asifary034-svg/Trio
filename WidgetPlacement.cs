using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Interop;
using Screen = System.Windows.Forms.Screen;
using Box = System.Drawing.Rectangle;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace SlotDesk
{
    // 悬浮窗单独保存偏好和几何位置，不记录显示器名称、项目路径或账号信息。
    internal sealed class WidgetPlacement
    {
        public bool Visible, Pinned = true, Compact;
        internal Anchor? PositionData;
        bool moving;

        // 用窗口中心定位屏幕，用离窗口最近的两条边定位角落。
        // 保留拖动时的原始边距和 DPI，反复收起、展开时不会积累舍入误差。
        internal struct Anchor
        {
            public int X, Y, GapX, GapY, Dpi;
            public bool Right, Bottom;
        }

        public static WidgetPlacement Load(string root)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) return new WidgetPlacement();
                string path = Path.Combine(root, "widget.json");
                if (!File.Exists(path)) return new WidgetPlacement();
                var json = new JavaScriptSerializer { MaxJsonLength = 4096, RecursionLimit = 4 };
                Map data;
                using (var stream = File.OpenRead(path))
                {
                    if (stream.Length > 4096) return new WidgetPlacement();
                    using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                        data = json.DeserializeObject(reader.ReadToEnd()) as Map;
                }
                if (data == null) return new WidgetPlacement();
                var prefs = new WidgetPlacement {
                    Visible = (bool)data["visible"], Pinned = (bool)data["pinned"], Compact = (bool)data["compact"]
                };
                object raw;
                if (!data.TryGetValue("position", out raw) || raw == null) return prefs;
                var p = (Map)raw;
                var a = new Anchor {
                    X = (int)p["X"], Y = (int)p["Y"], GapX = (int)p["GapX"], GapY = (int)p["GapY"],
                    Dpi = (int)p["Dpi"], Right = (bool)p["Right"], Bottom = (bool)p["Bottom"]
                };
                if (a.X >= -1000000 && a.X <= 1000000 && a.Y >= -1000000 && a.Y <= 1000000 &&
                    a.GapX >= 0 && a.GapX <= 100000 && a.GapY >= 0 && a.GapY <= 100000 &&
                    a.Dpi >= 48 && a.Dpi <= 960) prefs.PositionData = a;
                return prefs;
            }
            catch (Exception) { return new WidgetPlacement(); }
        }

        public void Save(string root)
        {
            string temp = null;
            try
            {
                if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root)) return;
                Directory.CreateDirectory(root);
                string path = Path.Combine(root, "widget.json");
                string value = new JavaScriptSerializer().Serialize(new {
                    visible = Visible, pinned = Pinned, compact = Compact, position = PositionData
                });
                // 同目录内先写完再替换，避免退出时留下半份设置。
                temp = Path.Combine(root, "widget-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(temp, value, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                temp = null;
            }
            catch (Exception) { /* 偏好写入失败时保留本次会话的窗口状态。 */ }
            finally
            {
                if (temp != null) try { File.Delete(temp); } catch (Exception) { }
            }
        }

        static int Scale(int distance, int from, int to)
        {
            return (int)Math.Round(distance * (double)to / from);
        }

        static int DragGap(int offset, int room, int dpi, out bool far)
        {
            int clamped = Math.Max(0, Math.Min(room, offset));
            far = clamped > room / 2;
            int gap = far ? room - clamped : clamped;
            // 只在松手靠近边缘时吸附，屏幕中间的落点保持不变。
            return gap <= Scale(16, 96, dpi) ? Math.Min(Scale(8, 96, dpi), room / 2) : gap;
        }

        // 桌面坐标允许为负。工作区已经扣除任务栏，不再假定主屏原点或固定缩放比。
        internal static Box Layout(Box work, Box window, Anchor? saved, int dpi, bool afterDrag, out Anchor next)
        {
            int width = Math.Min(work.Width, window.Width), height = Math.Min(work.Height, window.Height);
            int roomX = work.Width - width, roomY = work.Height - height;
            next = saved ?? new Anchor { Right = true, GapX = 20, GapY = 20, Dpi = 96 };
            if (afterDrag)
            {
                next.Dpi = dpi;
                next.GapX = DragGap(window.Left - work.Left, roomX, dpi, out next.Right);
                next.GapY = DragGap(window.Top - work.Top, roomY, dpi, out next.Bottom);
            }
            int dx = Math.Min(roomX, Scale(next.GapX, next.Dpi, dpi));
            int dy = Math.Min(roomY, Scale(next.GapY, next.Dpi, dpi));
            int x = work.Left + (next.Right ? roomX - dx : dx);
            int y = work.Top + (next.Bottom ? roomY - dy : dy);
            next.X = x + width / 2;
            next.Y = y + height / 2;
            return new Box(x, y, width, height);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RectPx { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hwnd, out RectPx bounds);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hwnd, IntPtr order, int x, int y, int width, int height, uint flags);

        public void Position(Window w, bool afterDrag)
        {
            if (moving || w == null || !w.IsVisible || w.WindowState != WindowState.Normal) return;
            IntPtr hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            moving = true;
            try
            {
                // 跨屏移动可能触发 WPF 按新 DPI 重新测量，最多再校正一次。
                for (int pass = 0; pass < 2; pass++)
                {
                    w.UpdateLayout();
                    RectPx rect;
                    if (!GetWindowRect(hwnd, out rect)) return;
                    Box window = Box.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                    if (window.Width <= 0 || window.Height <= 0) return;
                    Screen screen = afterDrag || !PositionData.HasValue
                        ? Screen.FromRectangle(window)
                        : Screen.FromPoint(new System.Drawing.Point(PositionData.Value.X, PositionData.Value.Y));
                    Box work = screen.WorkingArea;
                    if (work.Width <= 0 || work.Height <= 0) return;
                    var source = PresentationSource.FromVisual(w);
                    if (source == null || source.CompositionTarget == null) return;
                    int dpi = (int)Math.Round(96 * source.CompositionTarget.TransformToDevice.M11);
                    if (dpi < 48 || dpi > 960) dpi = 96;
                    Anchor next;
                    Box target = Layout(work, window, PositionData, dpi, afterDrag, out next);
                    // 禁止抢焦点或更改置顶顺序。只有工作区容不下窗口时才缩小尺寸。
                    const uint NoSize = 1, NoZOrder = 4, NoActivate = 16;
                    uint flags = NoZOrder | NoActivate | (target.Size == window.Size ? NoSize : 0u);
                    if (target != window && !SetWindowPos(hwnd, IntPtr.Zero, target.Left, target.Top,
                        target.Width, target.Height, flags)) return;
                    PositionData = next;
                    if (target == window) break;
                    afterDrag = false;
                }
            }
            finally { moving = false; }
        }
    }
}
