// The edge of the window: no bar of Windows on top, the picture and its colours reach up to the edge and the three buttons lie on it.
// It stays an ordinary window for Windows: dragging, double-click, snapping to an edge, the choice of layouts over the middle button, the shadow.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Shell;

namespace EqGon
{
    public partial class App
    {
        const double Strip = 32, Lower = 22; // the height of the three buttons; how far everything else moves down for them
        readonly WindowChrome chrome = new WindowChrome { CaptionHeight = Strip - 2, ResizeBorderThickness = new Thickness(5), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false };
        bool maxDown;

        void MakeEdge()
        {
            WindowChrome.SetWindowChrome(w, chrome); w.SourceInitialized += delegate { HwndSource.FromHwnd(new WindowInteropHelper(w).Handle).AddHook(EdgeHook); };
            F<Button>("WinMin").Click += delegate { w.WindowState = WindowState.Minimized; }; F<Button>("WinMax").Click += delegate { TurnMax(); }; F<Button>("WinClose").Click += delegate { w.Close(); };
            w.StateChanged += delegate { FitEdge(); }; w.Activated += delegate { F<StackPanel>("WinKeys").Opacity = 1; }; w.Deactivated += delegate { F<StackPanel>("WinKeys").Opacity = 0.55; }; banner.IsVisibleChanged += delegate { FitEdge(); }; FitEdge();
        }
        void TurnMax() { w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }

        // On the full screen there are no buttons, and everything is where it was without them.
        void FitEdge()
        {
            bool asks = banner.Visibility == Visibility.Visible, max = w.WindowState == WindowState.Maximized; double t = full || asks ? 0 : Lower;
            chrome.CaptionHeight = full ? 0 : Strip - 2 + (max ? 8 : 0); chrome.ResizeBorderThickness = new Thickness(full ? 0 : 5);
            banner.Padding = new Thickness(16, full ? 10 : Strip + 4, 16, 10); F<Border>("ListPanel").Padding = new Thickness(12, 14 + t, 8, 12); F<Border>("BandPanel").Padding = new Thickness(12, 14 + t, 8, 12); F<DockPanel>("Centre").Margin = new Thickness(18, 14 + t, 18, 10);
            F<Border>("MusicNav").Padding = new Thickness(12, 60 + t, 8, 10); F<DockPanel>("MusicPage").Margin = new Thickness(22, 16 + t, 14, 0); F<Border>("ModeSwitch").Margin = new Thickness(12, 14 + t, 0, 0); PlaceSky(); F<Grid>("Gaze").Margin = new Thickness(0, full ? 0 : Strip, 0, 0);
            var keys = F<StackPanel>("WinKeys"); keys.Visibility = full ? Visibility.Collapsed : Visibility.Visible; if (gaze) { keys.Resources["Ink"] = Skin.Night("Ink"); keys.Resources["Hover"] = Skin.Night("Hover"); } else keys.Resources.Clear();
            F<UIElement>("MaxMark").Visibility = max ? Visibility.Collapsed : Visibility.Visible; F<UIElement>("BackMark").Visibility = max ? Visibility.Visible : Visibility.Collapsed; System.Windows.Automation.AutomationProperties.SetName(F<Button>("WinMax"), max ? Lang.S("Khôi phục") : Lang.S("Phóng to"));
        }

        [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct Screen { public int Size; public Box All, Work; public int Flags; }
        [StructLayout(LayoutKind.Sequential)] struct Track1 { public int Size, Flags; public IntPtr Window; public int Time; }
        [StructLayout(LayoutKind.Sequential)] struct BarAt { public int Size; public IntPtr Window; public int Message, Side; public Box At; public IntPtr Extra; }
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int how);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref Screen s);
        [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref Track1 t);
        [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(int m, ref BarAt b);

        void Hot(bool on) { var b = F<Button>("WinMax"); object o = on ? "hot" : null; if (!Equals(b.Tag, o)) b.Tag = o; if (!on) maxDown = false; }
        bool OverMax(IntPtr at)
        {
            var b = F<Button>("WinMax"); if (full || !b.IsVisible || b.ActualWidth < 1) return false; long v = at.ToInt64(); int x = (short)(v & 0xFFFF), y = (short)(v >> 16 & 0xFFFF); Point a = b.PointToScreen(new Point(0, 0)), z = b.PointToScreen(new Point(b.ActualWidth, b.ActualHeight)); return x >= a.X && x < z.X && y >= a.Y && y < z.Y;
        }
        IntPtr EdgeHook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x83 && wp != IntPtr.Zero && !full && IsZoomed(h)) // the inside of a maximized window: what the taskbar leaves, not a frame's width beyond the screen
            {
                var s = new Screen { Size = Marshal.SizeOf(typeof(Screen)) }; if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref s)) return IntPtr.Zero; var bar = new BarAt { Size = Marshal.SizeOf(typeof(BarAt)) };
                if (s.Work.B == s.All.B && (SHAppBarMessage(4, ref bar).ToInt64() & 1) != 0) s.Work.B -= 2; // a taskbar that hides needs a line to come back at
                Marshal.StructureToPtr(s.Work, lp, false); handled = true; return IntPtr.Zero;
            }
            if (msg == 0x84 && OverMax(lp)) { handled = true; return new IntPtr(9); } // Windows then offers its layouts there, and sends the mouse as messages of the frame
            if (msg == 0xA0) { bool on = wp.ToInt64() == 9; Hot(on); if (on) { var t = new Track1 { Size = Marshal.SizeOf(typeof(Track1)), Flags = 0x12, Window = h }; TrackMouseEvent(ref t); } }
            else if (msg == 0x2A2 || msg == 0x200) Hot(false);
            else if (msg == 0xA1 && wp.ToInt64() == 9) { maxDown = true; handled = true; }
            else if (msg == 0xA2 && wp.ToInt64() == 9) { handled = true; if (maxDown) { Hot(false); TurnMax(); } }
            return IntPtr.Zero;
        }
    }
}