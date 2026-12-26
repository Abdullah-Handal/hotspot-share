// Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)
// PolyForm Noncommercial License 1.0.0, see LICENSE.md and NOTICE.md
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

// All movement in the window. Only opacity, color and transforms move, so the graphics card does the work.
// It plays even when Windows' own animations are off, on purpose.
public sealed class Motion
{
    const int Quick = 120, Normal = 220, Slow = 420;
    static readonly IEasingFunction Out = Freeze(new QuinticEase { EasingMode = EasingMode.EaseOut });
    static readonly IEasingFunction Spring = Freeze(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 });
    readonly Window window;
    bool waiting, flowing, working;

    public Motion(Window w) { window = w; }

    static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }
    T Get<T>(string name) where T : class { return (T)window.FindName(name); }

    // scale, rotate, move: every animated element gets the same three
    static TransformGroup Parts(UIElement e)
    {
        var g = e.RenderTransform as TransformGroup;
        if (g != null && g.Children.Count == 3 && !g.IsFrozen) return g;
        g = new TransformGroup();
        g.Children.Add(new ScaleTransform()); g.Children.Add(new RotateTransform()); g.Children.Add(new TranslateTransform());
        e.RenderTransform = g; e.RenderTransformOrigin = new Point(0.5, 0.5);
        return g;
    }
    static ScaleTransform Scale(UIElement e) { return (ScaleTransform)Parts(e).Children[0]; }
    static RotateTransform Turn(UIElement e) { return (RotateTransform)Parts(e).Children[1]; }
    static TranslateTransform Move(UIElement e) { return (TranslateTransform)Parts(e).Children[2]; }

    // Before the window is on screen, values are simply set.
    void To(IAnimatable o, DependencyProperty p, double value, int ms, IEasingFunction ease = null, double? from = null)
    {
        if (!window.IsLoaded) { o.BeginAnimation(p, null); ((DependencyObject)o).SetValue(p, value); return; }
        o.BeginAnimation(p, new DoubleAnimation { To = value, From = from, Duration = TimeSpan.FromMilliseconds(ms), EasingFunction = ease ?? Out });
    }

    static DoubleAnimationUsingKeyFrames Loop(double seconds, params double[] timeValue)
    {
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(seconds), RepeatBehavior = RepeatBehavior.Forever };
        for (int i = 0; i < timeValue.Length; i += 2) a.KeyFrames.Add(new EasingDoubleKeyFrame(timeValue[i + 1], KeyTime.FromPercent(timeValue[i]), new SineEase { EasingMode = EasingMode.EaseInOut }));
        Timeline.SetDesiredFrameRate(a, 60);
        return a;
    }

    public void Fade(UIElement e, double to) { To(e, UIElement.OpacityProperty, to, Normal); }
    public void Slide(UIElement e, double x) { To(Move(e), TranslateTransform.XProperty, x, 300); }
    public void Rise(UIElement e) { if (window.IsLoaded) To(Move(e), TranslateTransform.YProperty, 0, Normal, null, 6); }
    public void Enter(UIElement e) { To(e, UIElement.OpacityProperty, 1, Slow, null, 0); To(Move(e), TranslateTransform.YProperty, 0, Slow, null, 12); }
    public void Pop(UIElement e) { if (!window.IsLoaded) return; To(Scale(e), ScaleTransform.ScaleXProperty, 1, Slow, Spring, 0.8); To(Scale(e), ScaleTransform.ScaleYProperty, 1, Slow, Spring, 0.8); }

    void Size(UIElement e, double s, int ms, IEasingFunction ease) { To(Scale(e), ScaleTransform.ScaleXProperty, s, ms, ease); To(Scale(e), ScaleTransform.ScaleYProperty, s, ms, ease); }

    public void Pressable(ButtonBase b)
    {
        double down = b.Width < 60 ? 0.86 : 0.97;
        b.PreviewMouseLeftButtonDown += delegate { Size(b, down, Quick, Out); };
        b.PreviewMouseLeftButtonUp += delegate { Size(b, 1, Slow, Spring); };
        b.MouseLeave += delegate { Size(b, 1, Normal, Out); };
        b.PreviewKeyDown += (s, e) => { if (e.Key == Key.Space || e.Key == Key.Enter) Size(b, down, Quick, Out); };
        b.PreviewKeyUp += delegate { Size(b, 1, Slow, Spring); };
        b.LostKeyboardFocus += delegate { Size(b, 1, Normal, Out); };
    }

    // The old words leave, the new ones rise in.
    public void Swap(TextBlock t, string text)
    {
        if ((string)(t.Tag ?? t.Text) == text) return;
        t.Tag = text;
        if (!window.IsLoaded) { t.Text = text; return; }
        bool hidden = t.Name == "Hint" && Get<TextBlock>("Error").Text != "";   // an error is standing in its place
        if (hidden) { t.Text = text; return; }
        var leave = new DoubleAnimation(0, TimeSpan.FromMilliseconds(90));
        leave.Completed += delegate
        {
            t.Text = (string)t.Tag;
            if (t.Name == "Hint" && Get<TextBlock>("Error").Text != "") return;
            Fade(t, 1); Rise(t);
        };
        t.BeginAnimation(UIElement.OpacityProperty, leave);
    }

    Color Theme(string key) { return ((SolidColorBrush)window.Resources[key]).Color; }

    public void Color(SolidColorBrush b, string key)
    {
        Color to = Theme(key);
        if (!window.IsLoaded) { b.BeginAnimation(SolidColorBrush.ColorProperty, null); b.Color = to; }
        else b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromMilliseconds(Normal)) { EasingFunction = Out });
    }

    public void Tint(bool live, params string[] paths)
    {
        foreach (string n in paths)
        {
            var p = Get<Path>(n);
            var b = p.Stroke as SolidColorBrush;
            if (b == null || b.IsFrozen || b == window.Resources["Muted"]) p.Stroke = b = new SolidColorBrush(Theme("Muted"));
            Color(b, live ? "Accent" : "Muted");
        }
    }

    // The colored line grows out of the left icon.
    public void Line(string name, bool live)
    {
        var r = Get<Rectangle>(name);
        var s = Scale(r); r.RenderTransformOrigin = new Point(0, 0.5);
        To(s, ScaleTransform.ScaleXProperty, live ? 1 : 0, Slow);
    }

    // Eye: the slash draws itself across.
    public void Eye(bool open)
    {
        var slash = Get<Path>("Slash");
        To(slash, UIElement.OpacityProperty, open ? 1 : 0, open ? 1 : Normal);
        To(slash, Shape.StrokeDashOffsetProperty, open ? 0 : 14, Normal);
        Pop(Get<Ellipse>("Pupil"));
    }

    // On with nobody connected: the laptop sends out rings. Devices connected: dots of data run along the line.
    public void Live(bool nobodyYet, bool data)
    {
        if (!window.IsLoaded) return;
        if (nobodyYet != waiting)
        {
            waiting = nobodyYet;
            var r = Get<Ellipse>("Ripple");
            Parts(r);
            var size = nobodyYet ? Loop(2.2, 0, 1, 1, 1.55) : null;
            Scale(r).BeginAnimation(ScaleTransform.ScaleXProperty, size); Scale(r).BeginAnimation(ScaleTransform.ScaleYProperty, size);
            r.BeginAnimation(UIElement.OpacityProperty, nobodyYet ? Loop(2.2, 0, 0, 0.15, 0.7, 1, 0) : null);
        }
        if (data != flowing)
        {
            flowing = data;
            Flow("FlowIn", data, 0, 0.45); Flow("FlowOut", data, 0.45, 0.9);
        }
    }

    void Flow(string name, bool run, double from, double to)
    {
        var e = Get<Ellipse>(name);
        Move(e).BeginAnimation(TranslateTransform.XProperty, run ? Loop(1.8, 0, 0, from, 0, to, 46, 1, 46) : null);
        e.BeginAnimation(UIElement.OpacityProperty, run ? Loop(1.8, 0, 0, from, 0, from + 0.08, 1, to - 0.08, 1, to, 0, 1, 0) : null);
    }

    // Holds the current value for `wait`, then moves. Always starts from where things are, so it can be reversed halfway.
    void Later(IAnimatable o, DependencyProperty p, double to, int wait, int ms, IEasingFunction ease, Action done = null)
    {
        double now = (double)((DependencyObject)o).GetValue(p);
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(wait + ms) };
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(now, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        a.KeyFrames.Add(new DiscreteDoubleKeyFrame(now, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait))));
        a.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(wait + ms)), ease));
        if (done != null) a.Completed += delegate { done(); };
        o.BeginAnimation(p, a);
    }

    static readonly IEasingFunction Both = Freeze(new CubicEase { EasingMode = EasingMode.EaseInOut });
    int turn;   // which open or close came last

    // The header picture: light spreads from the mast over the whole scene, or shrinks back into it.
    public void Hero(bool on, int devices)
    {
        var reach = Get<EllipseGeometry>("Reach");
        if (on != lit || !window.IsLoaded)
        {
            lit = on;
            To(reach, EllipseGeometry.RadiusXProperty, on ? 300 : 0, on ? 1100 : 620, Both); To(reach, EllipseGeometry.RadiusYProperty, on ? 300 : 0, on ? 1100 : 620, Both);
        }
        for (int i = 0; i < 6; i++)
        {
            bool home = on && i < devices;   // shortcut: six houses, a seventh device lights nothing more
            if (home == homes[i]) continue;
            homes[i] = home;
            var w = Get<Path>("Home" + Place[i]);
            To(w, UIElement.OpacityProperty, home ? 1 : 0, Slow); if (home) Pop(w);
        }
    }
    static readonly int[] Place = { 1, 5, 3, 0, 4, 2 };   // spread over the town instead of left to right
    readonly bool[] homes = new bool[6];
    bool lit, beaming;

    // The mast sends out waves for as long as the hotspot is on.
    public void Beam(bool on)
    {
        if (on == beaming || !window.IsLoaded) return;
        beaming = on;
        for (int i = 0; i < 3; i++)
        {
            var w = Get<Ellipse>("Ring" + i); var s = Scale(w);
            if (!on) { To(w, UIElement.OpacityProperty, 0, Slow); To(s, ScaleTransform.ScaleXProperty, s.ScaleX, Quick); To(s, ScaleTransform.ScaleYProperty, s.ScaleY, Quick); continue; }   // the short ones replace the endless ones
            foreach (var a in new[] { new { O = (IAnimatable)s, P = ScaleTransform.ScaleXProperty, V = new[] { 0.05, 1 } }, new { O = (IAnimatable)s, P = ScaleTransform.ScaleYProperty, V = new[] { 0.05, 1 } }, new { O = (IAnimatable)w, P = UIElement.OpacityProperty, V = new[] { 0.7, 0 } } })
                a.O.BeginAnimation(a.P, new DoubleAnimation(a.V[0], a.V[1], TimeSpan.FromSeconds(3.6)) { BeginTime = TimeSpan.FromSeconds(i * 1.2), RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Soft });
        }
    }
    static readonly IEasingFunction Soft = Freeze(new SineEase { EasingMode = EasingMode.EaseOut });

    // The button turns into the card and back. `code` is the QR picture, null for the device list.
    public void Sheet(bool open, FrameworkElement panel, FrameworkElement card, FrameworkElement button, UIElement head, QrView code)
    {
        var overlay = Get<Grid>("Overlay"); var close = Get<Button>("OverlayClose"); var page = Get<FrameworkElement>("Page"); var root = Get<Grid>("Root");
        int mine = ++turn; bool fresh = false;
        if (open)
        {
            fresh = overlay.Visibility != Visibility.Visible || panel.Visibility != Visibility.Visible;   // otherwise it is still closing: carry on from there
            foreach (string n in new[] { "QrPanel", "DevicePanel", "AboutPanel" }) Get<FrameworkElement>(n).Visibility = Visibility.Collapsed;
            overlay.Visibility = panel.Visibility = Visibility.Visible;
            if (!window.IsLoaded) { Get<Rectangle>("Scrim").Opacity = 1; if (code != null) code.SetValue(QrView.ProgressProperty, 1.0); return; }
            root.UpdateLayout();
        }
        // where the card rests, without its own transform, against where the button is
        Rect slot = LayoutInformation.GetLayoutSlot(card);
        Point rest = ((UIElement)VisualTreeHelper.GetParent(card)).TranslatePoint(new Point(slot.X + slot.Width / 2, slot.Y + slot.Height / 2), root);
        Point from = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), root);
        double dx = from.X - rest.X, dy = from.Y - rest.Y, small = Math.Min(button.ActualWidth, button.ActualHeight) / card.ActualWidth;
        var s = Scale(card); var m = Move(card); var shape = Get<RectangleGeometry>("QrShape");   // the QR card is a circle at the button and a card at rest
        if (fresh)
        {
            foreach (var x in new[] { new { P = ScaleTransform.ScaleXProperty, V = small }, new { P = ScaleTransform.ScaleYProperty, V = small } }) { s.BeginAnimation(x.P, null); s.SetValue(x.P, x.V); }
            m.BeginAnimation(TranslateTransform.XProperty, null); m.X = dx; m.BeginAnimation(TranslateTransform.YProperty, null); m.Y = dy;
            foreach (UIElement e in new[] { card, head, close }) { e.BeginAnimation(UIElement.OpacityProperty, null); e.Opacity = 0; }
            Move(head).BeginAnimation(TranslateTransform.YProperty, null); Move(head).Y = 12;
            Scale(close).BeginAnimation(ScaleTransform.ScaleXProperty, null); Scale(close).ScaleX = 0.6; Scale(close).BeginAnimation(ScaleTransform.ScaleYProperty, null); Scale(close).ScaleY = 0.6;
            if (code != null) { code.BeginAnimation(QrView.ProgressProperty, null); code.SetValue(QrView.ProgressProperty, 0.0); shape.BeginAnimation(RectangleGeometry.RadiusXProperty, null); shape.RadiusX = 144; shape.BeginAnimation(RectangleGeometry.RadiusYProperty, null); shape.RadiusY = 144; }
        }
        int time = open ? 560 : 420;
        IEasingFunction ease = open ? Out : Both;
        // place and size share one curve, so the card never leaves the window on its way
        Later(m, TranslateTransform.XProperty, open ? 0 : dx, open ? 0 : 60, time, ease); Later(m, TranslateTransform.YProperty, open ? 0 : dy, open ? 0 : 60, time, ease);
        Later(s, ScaleTransform.ScaleXProperty, open ? 1 : small, open ? 0 : 60, time, ease); Later(s, ScaleTransform.ScaleYProperty, open ? 1 : small, open ? 0 : 60, time, ease);
        Later(card, UIElement.OpacityProperty, open ? 1 : 0, open ? 0 : 340, 140, Out);
        Later(button, UIElement.OpacityProperty, open ? 0 : 1, open ? 0 : 340, 140, Out);
        Later(Get<Rectangle>("Scrim"), UIElement.OpacityProperty, open ? 1 : 0, open ? 0 : 120, open ? 320 : 360, Out);
        Later(Scale(page), ScaleTransform.ScaleXProperty, open ? 0.94 : 1, 0, time, ease); Later(Scale(page), ScaleTransform.ScaleYProperty, open ? 0.94 : 1, 0, time, ease);
        Later(head, UIElement.OpacityProperty, open ? 1 : 0, open ? 220 : 0, open ? 300 : 120, Out); Later(Move(head), TranslateTransform.YProperty, open ? 0 : 12, open ? 220 : 0, open ? 420 : 160, Out);
        Later(close, UIElement.OpacityProperty, open ? 1 : 0, open ? 320 : 0, open ? 240 : 120, Out);
        Later(Scale(close), ScaleTransform.ScaleXProperty, open ? 1 : 0.6, open ? 320 : 0, open ? 420 : 160, open ? Spring : Out); Later(Scale(close), ScaleTransform.ScaleYProperty, open ? 1 : 0.6, open ? 320 : 0, open ? 420 : 160, open ? Spring : Out);
        if (code != null) { Later(shape, RectangleGeometry.RadiusXProperty, open ? 24 : 144, open ? 0 : 60, time, ease); Later(shape, RectangleGeometry.RadiusYProperty, open ? 24 : 144, open ? 0 : 60, time, ease); }
        if (code != null) Later(code, QrView.ProgressProperty, open ? 1 : 0, open ? 200 : 0, open ? 900 : 380, open ? (IEasingFunction)null : Out);
        if (!open) Later(overlay, UIElement.OpacityProperty, 1, 0, 520, null, delegate
        {
            if (mine != turn) return;   // opened again meanwhile
            overlay.Visibility = panel.Visibility = Visibility.Collapsed;
            Pop(button);
        });
    }

    public void Arrive(UIElement e, int place) { if (!window.IsLoaded) return; e.Opacity = 0; Move(e).Y = 14; Later(e, UIElement.OpacityProperty, 1, 260 + place * 60, 280, Out); Later(Move(e), TranslateTransform.YProperty, 0, 260 + place * 60, 420, Out); }
    public void Leave(UIElement e, Action done) { if (!window.IsLoaded) { done(); return; } Later(Move(e), TranslateTransform.XProperty, 24, 0, 220, Out); Later(e, UIElement.OpacityProperty, 0, 0, 220, Out, done); }

    // Turning on or off: the power icon spins and the Wi-Fi arcs light up one after the other.
    public void Working(bool on)
    {
        if (on == working || !window.IsLoaded) return;
        working = on;
        var tip = Get<Ellipse>("Tip");
        if (on) tip.BeginAnimation(UIElement.OpacityProperty, Loop(0.7, 0, 0, 0.5, 1, 1, 0)); else To(tip, UIElement.OpacityProperty, 0, Normal);
        var power = Get<Grid>("Power");
        To(Get<Path>("PowerBar"), UIElement.OpacityProperty, on ? 0 : 1, Normal);
        if (on) Turn(power).BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(800)) { RepeatBehavior = RepeatBehavior.Forever });
        else To(Turn(power), RotateTransform.AngleProperty, 360, Slow);
        for (int i = 1; i <= 4; i++)
        {
            double at = i * 0.12;
            var wave = Get<Path>("Wave" + i);
            if (on) wave.BeginAnimation(UIElement.OpacityProperty, Loop(1.1, 0, 0.25, at, 0.25, at + 0.15, 1, 0.85, 1, 1, 0.25));
            else To(wave, UIElement.OpacityProperty, 1, Normal);
        }
    }
}
