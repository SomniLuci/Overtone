// One beat for everything that moves. A fast screen asks for 165 or 240 pictures a second, and the graphics part of a laptop then paints the whole
// window that often. In power saving all moving parts share every second, third or fourth picture, about 60 a second, and standing parts are kept ready.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace EqGon
{
    public static class Pace
    {
        public static bool Light; static TimeSpan seen = TimeSpan.Zero, last = TimeSpan.Zero; static bool due; static double frame = 1 / 60.0;
        public static bool Due(EventArgs e) { return At(((RenderingEventArgs)e).RenderingTime); }
        // The same answer for everybody within one picture. frame: how long the screen shows one, learnt from the shortest ones.
        public static bool At(TimeSpan now)
        {
            if (now == seen) return due; double step = (now - seen).TotalSeconds; seen = now; if (step > 0.001 && step < 0.05) frame += (step - frame) * (step < frame ? 0.5 : 0.02);
            double since = (now - last).TotalSeconds; due = !Light || since < 0 || since >= 1 / 60.0 - frame / 2; if (due) last = now; return due;
        }
        public static bool HasBattery { get { try { return (Forms.SystemInformation.PowerStatus.BatteryChargeStatus & Forms.BatteryChargeStatus.NoSystemBattery) == 0; } catch (Exception) { return false; } } }
    }

    public partial class App
    {
        bool? eco; // null: not chosen by the user, then on where there is a battery
        void SetEco(bool on) { eco = on; ShowEco(); SaveState(); UpdateStatus(); }
        // The moving colours are soft: worked out at half the size nobody sees it, and it is a quarter of the work. What stands still is painted once.
        void ShowEco()
        {
            Pace.Light = eco ?? (!test && Pace.HasBattery); bool on = Pace.Light; var src = PresentationSource.FromVisual(w); double dpi = src == null ? 1 : src.CompositionTarget.TransformToDevice.M11; Func<double, CacheMode> keep = k => on ? new BitmapCache(dpi * k) { SnapsToDevicePixels = true } : null;
            F<Border>("Ambient").CacheMode = keep(1); F<Border>("Ambient2").CacheMode = keep(0.5); F<Border>("GazeShade").CacheMode = keep(1); F<Border>("MusicNav").CacheMode = keep(1);
        }
    }
}