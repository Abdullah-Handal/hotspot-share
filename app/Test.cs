// Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)
// PolyForm Noncommercial License 1.0.0, see LICENSE.md and NOTICE.md
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
// Checks the packet edit and the form rules, and draws each window state to a PNG. Never touches the hotspot.
static class Test {
    static void Ok(bool c, string what) { if (!c) { Console.WriteLine("FAIL " + what); Environment.Exit(1); } }
    static bool trayDone;
    static void Shot(string file, bool dark, ShareState state, string error, string sheet = null, bool no5 = false) {
        var v = new MainView(dark); v.Fill(new WifiSettings { Name = "My Hotspot", Password = "example-pass", No5Ghz = no5 }); v.Show(state);
        if (sheet == "qr") v.OpenQr(new WifiSettings { Name = "My Hotspot", Password = "p;a:ss\\w,ord\"1" }); if (sheet == "devices") v.OpenDevices();
        if (error != null) v.Fail(new HotspotException(error));
        var root = (FrameworkElement)v.Window.Content; v.Window.Content = null;
        var host = new Border { Width = 384, Child = root, Resources = v.Window.Resources, Background = (Brush)v.Window.Resources["Bg"] };
        TextBlock.SetFontFamily(host, v.Window.FontFamily); TextBlock.SetFontSize(host, 14); TextBlock.SetForeground(host, (Brush)v.Window.Resources["Text"]);
        host.Measure(new Size(384, 2000)); host.Arrange(new Rect(host.DesiredSize)); host.UpdateLayout();
        var b = new RenderTargetBitmap((int)(384 * 1.5), (int)(host.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32); b.Render(host);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(file)) e.Save(f);
    }
    static async void Tray(MainView v) {
        var toggle = (Button)v.Window.FindName("Toggle"); var status = (TextBlock)v.Window.FindName("Status");
        await System.Threading.Tasks.Task.Delay(1500); toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await System.Threading.Tasks.Task.Delay(5000); Ok(status.Text == "On", "live: on, got " + status.Text);
        v.Window.Close(); await System.Threading.Tasks.Task.Delay(2500); Ok(!v.Window.IsVisible && v.Tray.Visible, "live: X hides to the tray"); Console.WriteLine("tray says: " + v.Tray.Text);
        v.Tray.ContextMenuStrip.Items[0].PerformClick(); await System.Threading.Tasks.Task.Delay(800); Ok(v.Window.IsVisible && !v.Tray.Visible, "live: Open brings it back");
        v.Window.Close(); await System.Threading.Tasks.Task.Delay(500); trayDone = true; v.Tray.ContextMenuStrip.Items[1].PerformClick();
        await System.Threading.Tasks.Task.Delay(12000); Ok(false, "live: Turn off and exit did not exit");
    }
    // Presses the real buttons in a window with pretend devices (the hotspot is never touched) and saves what is on screen along the way.
    static async void Movie(MainView v, string dir) {
        Action<string> press = n => ((Button)v.Window.FindName(n)).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        var overlay = (Grid)v.Window.FindName("Overlay"); var card = (Border)v.Window.FindName("QrCard"); var root = (FrameworkElement)v.Window.Content;
        Func<string, Action, int[], System.Threading.Tasks.Task> film = async (name, act, at) => {
            var t = System.Diagnostics.Stopwatch.StartNew(); act(); int w = (int)root.ActualWidth, h = (int)root.ActualHeight, i = 0;
            var strip = new DrawingVisual(); using (var dc = strip.RenderOpen()) foreach (int ms in at) {
                int left = ms - (int)t.ElapsedMilliseconds; if (left > 0) await System.Threading.Tasks.Task.Delay(left);
                var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(root); dc.DrawRectangle((Brush)v.Window.Resources["Bg"], null, new Rect(i * (w + 8), 0, w, h)); dc.DrawImage(b, new Rect(i++ * (w + 8), 0, w, h)); }
            var all = new RenderTargetBitmap(i * (w + 8), h, 96, 96, PixelFormats.Pbgra32); all.Render(strip); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(all)); using (var f = File.Create(Path.Combine(dir, name + ".png"))) e.Save(f); };
        Func<string, Action, int, System.Threading.Tasks.Task> pace = async (name, act, ms) => {
            var t = System.Diagnostics.Stopwatch.StartNew(); var gaps = new System.Collections.Generic.List<double>(); double last = 0; TimeSpan seen = TimeSpan.MinValue;
            EventHandler tick = (o, e) => { var now = ((RenderingEventArgs)e).RenderingTime; if (now == seen) return; seen = now; double x = t.Elapsed.TotalMilliseconds; gaps.Add(x - last); last = x; };
            CompositionTarget.Rendering += tick; act(); await System.Threading.Tasks.Task.Delay(ms); CompositionTarget.Rendering -= tick;
            Console.WriteLine("{0}: {1} frames in {2} ms, longest gap {3:0} ms, over 34 ms: {4}", name, gaps.Count, ms, gaps.Max(), gaps.Count(g => g > 34)); };
        var qr = new WifiSettings { Name = "My Hotspot", Password = "example-pass" };
        var off = new ShareState { Upstream = "Home Wi-Fi", Internet = true };
        var on = new ShareState { Upstream = "Home Wi-Fi", Internet = true, IsOn = true, Wanted = true, Clients = 2 };
        on.Devices.Add(new Device { Name = "iPhone", Mac = "02:00:00:00:00:01", Ip = "192.168.137.109" }); on.Devices.Add(new Device { Name = "Galaxy", Mac = "02:00:00:00:00:02", Ip = "192.168.137.52" });
        await System.Threading.Tasks.Task.Delay(900);
        await film("m-header", () => v.Show(on), new[] { 60, 300, 500, 700, 1300, 2600 });
        await film("m-qr-open", () => v.OpenQr(qr), new[] { 20, 60, 110, 200, 500, 1300 });
        await film("m-qr-close", () => press("OverlayClose"), new[] { 100, 260, 320, 380, 430, 700 });
        Ok(overlay.Visibility == Visibility.Collapsed, "card gone after closing");
        await film("m-devices", () => press("DevicesButton"), new[] { 40, 160, 320, 500, 1000 });
        press("OverlayClose"); await System.Threading.Tasks.Task.Delay(700);
        await film("m-about", () => press("AboutButton"), new[] { 60, 130, 250, 500, 1000 });
        press("OverlayClose"); await System.Threading.Tasks.Task.Delay(700); Ok(overlay.Visibility == Visibility.Collapsed, "about card gone after closing");
        await pace("header on to off", () => v.Show(off), 900); await pace("header off to on", () => v.Show(on), 1300);
        await pace("QR open", () => v.OpenQr(qr), 1200); await pace("QR close", () => press("OverlayClose"), 700);
        v.OpenQr(qr); await System.Threading.Tasks.Task.Delay(900); press("OverlayClose"); await System.Threading.Tasks.Task.Delay(200);
        double before = ((TransformGroup)card.RenderTransform).Value.M11; v.OpenQr(qr); double after = ((TransformGroup)card.RenderTransform).Value.M11;
        Ok(Math.Abs(before - after) < 0.05, "reopened while closing jumps from " + before + " to " + after);
        await System.Threading.Tasks.Task.Delay(1300); Ok(overlay.Visibility == Visibility.Visible && card.Opacity > 0.99, "open after reopening");
        v.Show(off); await System.Threading.Tasks.Task.Delay(800); Ok(overlay.Visibility == Visibility.Collapsed, "QR closes when the hotspot turns off");
        Ok(((FrameworkElement)v.Window.FindName("Page")).IsEnabled, "page usable again");
        Console.WriteLine("movie checks passed"); Environment.Exit(0);
    }
    [STAThread] static void Main(string[] a) {
        if (a[0] == "live") { var v = new MainView(true); v.Window.Loaded += delegate { Tray(v); }; new Application().Run(v.Window); Ok(trayDone, "live: closed before all checks were done"); Console.WriteLine("tray checks passed"); return; }
        if (a[0] == "movie") { var v = new MainView(true); typeof(MainView).GetField("busy", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(v, true);   // busy: it never asks Windows
            v.Fill(new WifiSettings { Name = "My Hotspot", Password = "example-pass" }); v.Show(new ShareState { Upstream = "Home Wi-Fi", Internet = true });
            v.Window.WindowStartupLocation = WindowStartupLocation.Manual; v.Window.Left = -3000; v.Window.ShowActivated = v.Window.ShowInTaskbar = false; v.Window.Loaded += delegate { Movie(v, a[1]); }; new Application().Run(v.Window); return; }
        byte[] h = {0x45,0,0,0x14,0,0,0x40,0,1,0x11,0,0,0xc0,0xa8,0,1,0xc0,0xa8,0,0xc7}, pair = new byte[40]; h.CopyTo(pair, 0); h.CopyTo(pair, 20);
        Ok(TtlFix.Raise(pair, 40) == 2, "two packets");
        for (int o = 0; o < 40; o += 20) { uint s = 0; for (int i = 0; i < 20; i += 2) s += (uint)(pair[o+i] << 8 | pair[o+i+1]); while (s >> 16 != 0) s = (s & 0xffff) + (s >> 16); Ok(s == 0xffff && pair[o+8] == 64, "checksum"); }
        Ok(TtlFix.Raise(pair, 19) == 0, "short packet");
        Ok(Hotspot.Check("Home", "12345678") == null, "good"); Ok(Hotspot.Check(" ", "12345678") != null, "blank name");
        Ok(Hotspot.Check("Home", "1234567") != null, "short password"); Ok(Hotspot.Check("Home", "كلمةالسر1") != null, "arabic password");
        Ok(Hotspot.Check(new string('ش', 16), "12345678") == null && Hotspot.Check(new string('ش', 17), "12345678") != null, "arabic name limit");
        // Windows remembers 5 GHz, but the Wi-Fi card in this laptop cannot do it
        var old = new MainView(true); old.Fill(new WifiSettings { Name = "Home", Password = "12345678", FiveGhz = true, No5Ghz = true });
        var band5 = (RadioButton)old.Window.FindName("Band5"); var hint = (TextBlock)old.Window.FindName("BandHint");
        Ok(band5.IsChecked == false && ((RadioButton)old.Window.FindName("Band24")).IsChecked == true, "no 5 GHz: 2.4 GHz is picked");
        Ok(!band5.IsEnabled, "no 5 GHz: it cannot be picked"); Ok(hint.Text.Contains("5 GHz"), "no 5 GHz: the hint says so, got " + hint.Text);
        old.Fill(new WifiSettings { Name = "Home", Password = "12345678", FiveGhz = true }); Ok(band5.IsEnabled && band5.IsChecked == true, "5 GHz back with another card");
        Shot(Path.Combine(a[0], "dark-no5.png"), true, new ShareState { Upstream = "Home Wi-Fi", Internet = true }, null, null, true);
        Shot(Path.Combine(a[0], "dark-on.png"), true, new ShareState { Upstream = "Home Wi-Fi", Internet = true, IsOn = true, Wanted = true, Clients = 2 }, null);
        var two = new ShareState { Upstream = "Home Wi-Fi", Internet = true, IsOn = true, Wanted = true, Clients = 2 };
        two.Devices.Add(new Device { Name = "iPhone", Mac = "02:00:00:00:00:01", Ip = "192.168.137.109" }); two.Devices.Add(new Device { Mac = "02:00:00:00:00:02", Ip = "192.168.137.52" });
        Shot(Path.Combine(a[0], "dark-qr.png"), true, two, null, "qr"); Shot(Path.Combine(a[0], "light-qr.png"), false, two, null, "qr"); Shot(Path.Combine(a[0], "dark-devices.png"), true, two, null, "devices");
        Shot(Path.Combine(a[0], "dark-lost.png"), true, new ShareState { Note = "The laptop lost its Wi-Fi. The hotspot turns on again when it reconnects" }, null);
        Shot(Path.Combine(a[0], "light-error.png"), false, new ShareState(), Hotspot.NoInternet);
        // QR: the codes as rows of 0 and 1 with their text, for reading back with any decoder
        var r = new Random(7); var lines = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 60; i++) {
            string name = i == 0 ? new string(';', 32) : i % 3 == 0 ? "\u0634\u0628\u0643\u0629 " + i : "Net;" + i + new string('x', r.Next(20));
            string pass = i == 0 ? new string('"', 63) : new string(System.Linq.Enumerable.Range(0, 8 + r.Next(56)).Select(_ => (char)r.Next(33, 127)).ToArray());
            var m = Qr.Encode(Qr.Wifi(name, pass)); int n = m.GetLength(0); var b = new System.Text.StringBuilder();
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) b.Append(m[y, x] ? '1' : '0');
            lines.Add(n + "\t" + b + "\t" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Qr.Wifi(name, pass))));
        }
        File.WriteAllLines(Path.Combine(a[0], "qr.tsv"), lines);
        Console.WriteLine("all checks passed");
    }
}
