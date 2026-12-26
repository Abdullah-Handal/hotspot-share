// Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)
// PolyForm Noncommercial License 1.0.0, see LICENSE.md and NOTICE.md
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

// This program's own calls look for Windows libraries in System32 only. Program.SystemLibrariesOnly does the same for .NET and WPF.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
[assembly: AssemblyTitle("Hotspot Share")]
[assembly: AssemblyProduct("Hotspot Share")]
[assembly: AssemblyDescription("Shares this laptop's internet with every device on its hotspot")]
[assembly: AssemblyCompany("Abdullah Handal, github.com/Abdullah-Handal")]
[assembly: AssemblyCopyright("\u00a9 2026 Abdullah Handal")]
[assembly: AssemblyVersion("1.2.1.0")]

public sealed class MainView
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    public readonly Window Window;
    readonly Hotspot hotspot = new Hotspot();
    readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
    readonly Button toggle, reveal;
    readonly Motion motion;
    readonly SolidColorBrush face = new SolidColorBrush(), ink = new SolidColorBrush();
    ShareState state = new ShareState();
    public readonly Forms.NotifyIcon Tray = new Forms.NotifyIcon();
    bool told;
    string trayNote;
    readonly QrView code = new QrView { Width = 224, Height = 224 };
    string sheet;   // "Qr", "Device", "About" or null
    int devices;
    bool busy, acting, filled, closing, canClose, no5;
    bool looked, early;     // the first look is back; the button was pressed before that
    bool missed;            // the last look failed
    int presses;

    T Get<T>(string name) where T : class { return (T)Window.FindName(name); }
    void Text(string name, string value) { motion.Swap(Get<TextBlock>(name), value.Replace("Wi-Fi", "Wi\u2011Fi")); }
    string Password { get { return Get<TextBox>("PassShown").Visibility == Visibility.Visible ? Get<TextBox>("PassShown").Text : Get<PasswordBox>("PassHidden").Password; } }

    public MainView(bool dark)
    {
        Window = (Window)XamlReader.Load(Assembly.GetExecutingAssembly().GetManifestResourceStream("MainWindow.xaml"));
        Paint(dark);

        toggle = Get<Button>("Toggle");
        reveal = Get<Button>("Reveal");
        motion = new Motion(Window);
        toggle.Background = face;
        Get<TextBlock>("ToggleText").Foreground = Get<Path>("PowerRing").Stroke = Get<Path>("PowerBar").Stroke = ink;
        motion.Pressable(toggle); motion.Pressable(reveal);
        Get<Border>("QrCard").Child = code;
        Get<Button>("QrButton").Click += async delegate { await OpenQrAsync(); };
        Get<Button>("DevicesButton").Click += delegate { OpenDevices(); };
        Get<Button>("AboutButton").Click += delegate { if (sheet == null) Sheet("About"); };
        // through Explorer, so the browser does not inherit this program's admin rights
        Get<Button>("GitHub").Click += delegate { try { Process.Start(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "https://github.com/Abdullah-Handal"); } catch (Exception e) { Fail(e); } };
        var self = Assembly.GetExecutingAssembly();
        Get<TextBlock>("Version").Text = "Version " + self.GetName().Version.ToString(3) + "   " + self.GetCustomAttribute<AssemblyCopyrightAttribute>().Copyright;
        Get<Button>("OverlayClose").Click += delegate { CloseSheet(); };
        Get<Rectangle>("Scrim").MouseLeftButtonDown += delegate { CloseSheet(); };
        Window.PreviewKeyDown += (o, e) => { if (e.Key == System.Windows.Input.Key.Escape && sheet != null) { CloseSheet(); e.Handled = true; } };
        foreach (string n in new[] { "QrButton", "AboutButton", "GitHub", "OverlayClose", "DevicesButton" }) motion.Pressable(Get<Button>(n));
        reveal.Click += delegate { Reveal(); };
        toggle.Click += async delegate { await ToggleAsync(); };
        Get<RadioButton>("Band24").Checked += delegate { ShowBandHint(); };
        Get<RadioButton>("Band5").Checked += delegate { ShowBandHint(); };
        ShowBandHint();

        Window.SourceInitialized += delegate { int on = dark ? 1 : 0; DwmSetWindowAttribute(new WindowInteropHelper(Window).Handle, 20, ref on, 4); };
        Window.Loaded += async delegate { motion.Enter(Get<FrameworkElement>("Page")); await RefreshAsync(); looked = true; timer.Start(); if (early) await ToggleAsync(); };
        Get<TextBox>("NameBox").TextChanged += delegate { Fail(null); };
        Get<PasswordBox>("PassHidden").PasswordChanged += delegate { Fail(null); };
        Get<TextBox>("PassShown").TextChanged += delegate { Fail(null); };
        Window.Closing += OnClosing;
        Window.StateChanged += delegate { if (!acting) Show(state); };

        Assembly me = Assembly.GetExecutingAssembly();
        try { Tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(me.Location); } catch (ArgumentException) { }   // it refuses a program in a network folder
        Tray.Icon = Tray.Icon ?? System.Drawing.SystemIcons.Application;
        Tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        Tray.ContextMenuStrip.Items.Add("Open", null, delegate { Restore(); });
        Tray.ContextMenuStrip.Items.Add("Turn off and exit", null, delegate { ExitAsync("Turn off and exit, tray menu"); });
        Tray.MouseClick += (o, e) => { if (e.Button == Forms.MouseButtons.Left) Restore(); };
        timer.Tick += async delegate { await RefreshAsync(); };
    }

    void Paint(bool dark)
    {
        string[] keys = { "Bg", "Surface", "Selected", "Line", "LineStrong", "Text", "Secondary", "Muted", "Accent", "Bad", "Button", "ButtonText" };
        string[] colors = dark
            ? new[] { "#191A1B", "#222425", "#383B3D", "#17FFFFFF", "#3DFFFFFF", "#ECEDEE", "#A9AEB1", "#868C90", "#4CC38A", "#F08A80", "#ECEDEE", "#191A1B" }
            : new[] { "#F5F5F4", "#FFFFFF", "#E4E5E4", "#1F000000", "#47000000", "#1D1F20", "#555A5D", "#686D70", "#1F7A52", "#B3352B", "#1D1F20", "#FFFFFF" };
        for (int i = 0; i < keys.Length; i++) Window.Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
    }

    public void Fill(WifiSettings w)
    {
        Get<TextBox>("NameBox").Text = w.Name;
        Get<PasswordBox>("PassHidden").Password = w.Password;
        Get<TextBox>("PassShown").Text = w.Password;
        Get<RadioButton>(w.FiveGhz ? "Band5" : "Band24").IsChecked = true;
        Limit(w.No5Ghz);
    }

    void Limit(bool no5Ghz)
    {
        no5 = no5Ghz;
        var five = Get<RadioButton>("Band5"); five.IsEnabled = !no5; five.Opacity = no5 ? 0.4 : 1;
        if (no5) Get<RadioButton>("Band24").IsChecked = true;
        ShowBandHint();
    }

    // Runs on load and every 2 seconds. Hotspot does the work on a background thread.
    async Task RefreshAsync()
    {
        if (busy) return;
        busy = true;
        int before = presses;
        try
        {
            ShareState s = await hotspot.RefreshAsync();
            // First network after opening, or switched on in Windows while this window was open: show what Windows has.
            if (s.Upstream != null && (!filled || s.IsOn && !state.IsOn))
            {
                WifiSettings w = await hotspot.ReadSettingsAsync();
                bool typed = !filled && (Get<TextBox>("NameBox").Text + Password).Length > 0;
                if (w != null) { if (typed) Limit(w.No5Ghz); else Fill(w); filled = true; }
            }
            if (acting || presses != before) return;   // the button was pressed meanwhile: this is the picture from before it
            if (missed || s.Upstream != state.Upstream || s.Internet != state.Internet || s.IsOn != state.IsOn) Fail(null);   // the old message is about a situation that has passed
            missed = false;
            Show(s);
        }
        catch (Exception e) { missed = true; Fail(e); }
        finally { busy = false; }
    }

    async Task ToggleAsync()
    {
        if (acting) return;
        if (!looked) { early = true; return; }
        bool on = state.Wanted;
        var w = new WifiSettings { Name = Get<TextBox>("NameBox").Text.Trim(), Password = Password, FiveGhz = Get<RadioButton>("Band5").IsChecked == true };
        string problem = on ? null : state.Upstream == null ? Hotspot.NoInternet : Hotspot.Check(w.Name, w.Password);
        if (problem != null) { Fail(new HotspotException(problem)); return; }

        string by = System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.KeyboardDevice ? "keyboard" : "mouse";
        Log.Write(on ? "Turn off pressed, " + by : "Turn on pressed, " + by + (w.FiveGhz ? ", 5 GHz" : ", 2.4 GHz"));
        acting = true; presses++; canClose = false; Fail(null);
        toggle.IsEnabled = false; Editable(false);
        Label(on ? "Turning off" : "Turning on"); Text("Status", on ? "Turning off" : "Turning on"); motion.Working(true);
        Exception failed = null;
        ShareState s = state;
        try { s = await (on ? hotspot.StopAsync() : hotspot.StartAsync(w)); }
        catch (Exception e) { failed = e; }
        acting = false; toggle.IsEnabled = true; motion.Working(false);
        Show(s);
        if (failed != null) { if (!Window.IsVisible) Restore(); Fail(failed); }
        else if (!Window.IsVisible && !s.Wanted) ExitAsync("Window closed while turning off");   // closed while it was turning off
        else Fail(null);
    }

    // X while sharing: keep sharing from the system tray. X while off: leave.
    void OnClosing(object sender, CancelEventArgs e)
    {
        if (canClose) return;
        e.Cancel = true;
        if (!state.Wanted && !acting) { ExitAsync("X pressed while off"); return; }
        Window.Hide();
        Tray.Visible = true;
        if (!told) Tray.ShowBalloonTip(4000, "Still sharing", "Hotspot Share keeps running here. Right-click the icon to turn it off", Forms.ToolTipIcon.None);
        told = true;
    }

    public void Restore()
    {
        if (canClose) return;
        Tray.Visible = false;
        Window.Show(); Window.WindowState = WindowState.Normal; Window.Activate();
        motion.Enter(Get<FrameworkElement>("Page"));
        Show(state);
    }

    async void ExitAsync(string how)
    {
        if (closing) return;
        Log.Write(how);
        closing = acting = true; timer.Stop();
        toggle.IsEnabled = false; Label("Closing"); motion.Working(true); Editable(false);
        try { await hotspot.StopAsync(); }
        catch (Exception x)
        {
            // Say so once; the next click on X closes regardless.
            closing = acting = false; toggle.IsEnabled = true; motion.Working(false); timer.Start();
            Restore(); canClose = true;
            Log.Write("Could not turn off: " + x.Message);
            Fail(new HotspotException("The hotspot may still be on. Press Turn off to try again, or close again to leave"));
            return;
        }
        canClose = true;
        Log.Write("Closed");
        Tray.Dispose();
#pragma warning disable 4014
        Window.Dispatcher.BeginInvoke(new Action(Window.Close));
#pragma warning restore 4014
    }

    // Windows is signing out or shutting down: never hold it up.
    public void EndSession()
    {
        Log.Write("Windows is signing out or shutting down");
        canClose = true; timer.Stop(); Tray.Dispose();
        try { hotspot.StopAsync().Wait(4000); } catch (AggregateException) { }
    }

    public void Show(ShareState s)
    {
        state = s;
        Text("Status", s.IsOn ? "On" : s.Wanted ? "Paused" : "Off");
        motion.Hero(s.IsOn, s.Clients);
        Text("Hint", s.Note ?? (s.Upstream == null ? "Connect this laptop to Wi-Fi first"
            : !s.Internet ? "Connected, but Windows sees no internet on this network yet"
            : s.IsOn ? "Join it from any phone, no app needed" : "Turn it on to share this laptop's internet"));
        Text("From", s.Upstream ?? "No Wi-Fi");
        Text("Devices", s.Clients == 0 ? "No devices" : s.Clients == 1 ? "1 device" : s.Clients + " devices");
        bool reached = s.IsOn && s.Clients > 0;
        motion.Tint(s.Internet, "Wave1", "Wave2", "Wave3", "Wave4", "Laptop1", "Laptop2");
        motion.Tint(reached, "Phone1", "Phone2");
        motion.Line("LineIn", s.Internet); motion.Line("LineOut", reached);
        bool seen = Window.IsVisible && Window.WindowState != WindowState.Minimized;   // nothing moves while nobody can see it
        motion.Beam(seen && s.IsOn);
        motion.Live(seen && s.IsOn && !reached, seen && reached && s.Internet);
        Tray.Text = "Hotspot Share: " + (s.IsOn ? s.Clients == 1 ? "on, 1 device" : "on, " + s.Clients + " devices" : s.Wanted ? "waiting for Wi-Fi" : "off");
        if (Tray.Visible && s.Note != null && s.Note != trayNote) Tray.ShowBalloonTip(4000, "Hotspot Share", s.Note, Forms.ToolTipIcon.None);
        trayNote = s.Note;
        if (s.Clients > devices) motion.Pop(Get<FrameworkElement>("PhoneNode"));
        devices = s.Clients;
        Get<Button>("DevicesButton").IsEnabled = s.Devices.Count > 0;
        if (sheet == "Qr" && !s.Wanted || sheet == "Device" && s.Devices.Count == 0) CloseSheet();
        else if (sheet == "Device") ListDevices();
        Editable(!s.Wanted);
        Label(s.Wanted ? "Turn off" : "Turn on");
        toggle.IsDefault = !s.Wanted; System.Windows.Input.KeyboardNavigation.SetAcceptsReturn(toggle, !s.Wanted);   // Enter turns it on, never off
        motion.Color(face, s.Wanted ? "Selected" : "Button"); motion.Color(ink, s.Wanted ? "Text" : "ButtonText");
    }

    void Label(string text) { Text("ToggleText", text); AutomationProperties.SetName(toggle, text); }

    async Task OpenQrAsync()
    {
        if (sheet != null) return;
        if (!state.Wanted) { Fail(new HotspotException("Turn the hotspot on first, then show the QR code")); return; }
        try
        {
            WifiSettings w = await hotspot.ReadSettingsAsync();   // what Windows really broadcasts
            if (w != null && sheet == null) OpenQr(w);
        }
        catch (Exception e) { Fail(e); }
    }

    public void OpenQr(WifiSettings w)
    {
        code.Set(Qr.Encode(Qr.Wifi(w.Name, w.Password)));
        Get<TextBlock>("QrName").Text = w.Name;
        Sheet("Qr");
    }

    public void OpenDevices() { if (sheet == null && state.Devices.Count > 0) { Get<StackPanel>("DeviceRows").Children.Clear(); ListDevices(); Sheet("Device"); } }

    void CloseSheet() { if (sheet != null) Sheet(null); }

    void Sheet(string next)
    {
        bool open = next != null;
        string which = next ?? sheet;
        sheet = next;
        Get<FrameworkElement>("Page").IsEnabled = !open;   // nothing behind the card can be clicked or reached with Tab or Enter
        motion.Sheet(open, Get<FrameworkElement>(which + "Panel"), Get<FrameworkElement>(which + "Card"), Get<FrameworkElement>(which == "Device" ? "PhoneNode" : which + "Button"), Get<UIElement>(which + "Head"), which == "Qr" ? code : null);
        Get<Button>(open ? "OverlayClose" : which == "Device" ? "DevicesButton" : which + "Button").Focus();
    }

    // Keeps the open list up to date: new devices slide in, gone ones slide out.
    void ListDevices()
    {
        var rows = Get<StackPanel>("DeviceRows");
        foreach (FrameworkElement gone in rows.Children.Cast<FrameworkElement>().Where(r => r.IsEnabled && !state.Devices.Any(d => d.Mac == (string)r.Tag)).ToList())
        {
            gone.IsEnabled = false;
            FrameworkElement row = gone;
            motion.Leave(row, delegate { rows.Children.Remove(row); });
        }
        int place = 0;
        foreach (Device d in state.Devices)
        {
            string name = d.Name ?? "Name not shared", detail = d.Mac + (d.Ip == null ? "" : "   " + d.Ip);
            var old = rows.Children.Cast<Grid>().FirstOrDefault(r => r.IsEnabled && (string)r.Tag == d.Mac);
            if (old != null)
            {
                var texts = ((StackPanel)old.Children[1]).Children;
                motion.Swap((TextBlock)texts[0], name); motion.Swap((TextBlock)texts[1], detail);
                continue;
            }
            var grid = new Grid { Tag = d.Mac, Margin = new Thickness(0, 12, 0, 12) };
            var icon = new Path { Data = Get<Path>("Phone1").Data, Style = (Style)Window.FindResource("Icon"), Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Left };
            icon.SetResourceReference(Shape.StrokeProperty, "Accent");
            var words = new StackPanel { Margin = new Thickness(40, 0, 0, 0) };
            words.Children.Add(new TextBlock { Text = name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var line = new TextBlock { Text = detail, FontSize = 13, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 4, 0, 0) };
            line.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
            words.Children.Add(line);
            grid.Children.Add(icon); grid.Children.Add(words);
            rows.Children.Add(grid);
            motion.Arrive(grid, place++);
        }
    }

    // The Show button stays usable while the hotspot is on, so the password can be read out.
    void Editable(bool yes) { foreach (string n in new[] { "NameBox", "PassHidden", "PassShown", "Bands" }) Get<FrameworkElement>(n).IsEnabled = yes; }

    void ShowBandHint()
    {
        motion.Slide(Get<FrameworkElement>("Pill"), Get<RadioButton>("Band5").IsChecked == true ? 164 : 0);
        Text("BandHint", no5 ? "This laptop cannot make a 5 GHz hotspot" : Get<RadioButton>("Band5").IsChecked == true ? "Faster up close. Older phones like the J2 may not see it" : "Works with every phone and reaches further");
    }

    void Reveal()
    {
        var hidden = Get<PasswordBox>("PassHidden"); var shown = Get<TextBox>("PassShown");
        bool show = shown.Visibility != Visibility.Visible;
        if (show) shown.Text = hidden.Password; else hidden.Password = shown.Text;
        shown.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        hidden.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(reveal, show ? "Hide password" : "Show password");
        motion.Eye(show); motion.Rise(show ? (UIElement)shown : hidden);
    }

    public void Fail(Exception e)
    {
        var box = Get<TextBlock>("Error");
        if (e == null && box.Text == "") return;
        box.Text = (e == null ? "" : e is HotspotException ? e.Message : "Something went wrong: " + e.Message).Replace("Wi-Fi", "Wi\u2011Fi");
        motion.Fade(box, e == null ? 0 : 1); motion.Fade(Get<TextBlock>("Hint"), e == null ? 1 : 0);
        if (e != null) { motion.Rise(box); Log.Write("Error: " + (e is HotspotException ? "" : e.GetType().Name + ": ") + e.Message); }
    }
}

static class Program
{
    [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint flags);

    // Without this .NET and WPF load d3d9.dll, CRYPTBASE.dll and seven more from the program's own folder when they lie there,
    // for example in Downloads, and this program runs as administrator.
    public static void SystemLibrariesOnly() { SetDefaultDllDirectories(0x800); }

    [STAThread]
    static void Main()
    {
        SystemLibrariesOnly();
        if (TooOld(Environment.OSVersion.Version)) Forms.MessageBox.Show("Hotspot Share needs Windows 10 version 2004 or newer.", "Hotspot Share"); else Run();
    }

    // The hotspot calls for the band and the 5 minute timer came with Windows 10 version 2004.
    public static bool TooOld(Version windows) { return windows < new Version(10, 0, 19041); }

    static void Run()
    {
        bool first;
        using (new Mutex(true, "HotspotShare", out first))
        {
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "HotspotShareShow");
            if (!first) { show.Set(); return; }   // the running copy brings its window back, also from the tray
            Log.File = Log.Home;
            Log.Write("Started, version " + Assembly.GetExecutingAssembly().GetName().Version.ToString(3) + ", Windows " + Environment.OSVersion.Version);
            object light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            var view = new MainView(light is int && (int)light == 0);
            var app = new Application();
            app.SessionEnding += delegate { view.EndSession(); };
            app.DispatcherUnhandledException += (s, e) => { view.Fail(e.Exception); e.Handled = true; };
            ThreadPool.RegisterWaitForSingleObject(show, delegate { app.Dispatcher.BeginInvoke(new Action(view.Restore)); }, null, -1, false);
            app.Run(view.Window);
        }
    }
}
