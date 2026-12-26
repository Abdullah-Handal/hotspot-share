// Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)
// PolyForm Noncommercial License 1.0.0, see LICENSE.md and NOTICE.md
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;

// QR code maker: bytes, error correction M, versions 1 to 10 (213 bytes, enough for the longest Wi-Fi name and password).
public static class Qr
{
    static readonly int[] EccLen = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 }, Blocks = { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 };

    // The text phones understand as "join this network".
    public static string Wifi(string name, string password) { return "WIFI:T:WPA;S:" + Escape(name) + ";P:" + Escape(password) + ";;"; }
    static string Escape(string s) { return string.Concat(s.Select(c => "\\;,\":".IndexOf(c) >= 0 ? "\\" + c : c.ToString())); }

    static int RawCodewords(int v)
    {
        int bits = (16 * v + 128) * v + 64;
        if (v >= 2) { int a = v / 7 + 2; bits -= (25 * a - 10) * a - 55; if (v >= 7) bits -= 36; }
        return bits / 8;
    }

    public static bool[,] Encode(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);
        int v = 1;
        while (v <= 10 && data.Length > RawCodewords(v) - EccLen[v] * Blocks[v] - (v < 10 ? 2 : 3)) v++;
        if (v > 10) throw new HotspotException("The name and password are too long for a QR code");

        // data bits: mode, length, bytes, end mark, padding
        var bits = new List<bool>();
        Action<int, int> put = (value, n) => { for (int i = n - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); };
        put(4, 4); put(data.Length, v < 10 ? 8 : 16);
        foreach (byte b in data) put(b, 8);
        int room = (RawCodewords(v) - EccLen[v] * Blocks[v]) * 8;
        put(0, Math.Min(4, room - bits.Count));
        put(0, (8 - bits.Count % 8) % 8);
        for (int pad = 0xEC; bits.Count < room; pad ^= 0xEC ^ 0x11) put(pad, 8);
        var words = new byte[room / 8];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) words[i / 8] |= (byte)(128 >> i % 8);

        byte[] all = AddEcc(words, v);
        int size = 17 + 4 * v;
        bool[,] m = new bool[size, size], used = new bool[size, size];
        Action<int, int, bool> set = (x, y, on) => { m[y, x] = on; used[y, x] = true; };
        for (int i = 0; i < size; i++) { set(6, i, i % 2 == 0); set(i, 6, i % 2 == 0); }
        foreach (var f in new[] { new[] { 3, 3 }, new[] { size - 4, 3 }, new[] { 3, size - 4 } })
            for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
            {
                int x = f[0] + dx, y = f[1] + dy, d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                if (x >= 0 && x < size && y >= 0 && y < size) set(x, y, d != 2 && d != 4);
            }
        int[] at = Alignment(v, size);
        for (int i = 0; i < at.Length; i++) for (int j = 0; j < at.Length; j++)
        {
            if (i == 0 && j == 0 || i == 0 && j == at.Length - 1 || i == at.Length - 1 && j == 0) continue;
            for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) set(at[i] + dx, at[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }
        Format(set, size, 0);
        if (v >= 7)
        {
            int rem = v; for (int i = 0; i < 12; i++) rem = rem << 1 ^ (rem >> 11) * 0x1F25;
            int info = v << 12 | rem;
            for (int i = 0; i < 18; i++) { bool on = (info >> i & 1) != 0; int a = size - 11 + i % 3, b = i / 3; set(a, b, on); set(b, a, on); }
        }

        // zigzag from the bottom right, two columns at a time
        int next = 0;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int k = 0; k < size; k++) for (int j = 0; j < 2; j++)
            {
                int x = right - j, y = (right + 1 & 2) == 0 ? size - 1 - k : k;
                if (!used[y, x] && next < all.Length * 8) { m[y, x] = (all[next >> 3] >> 7 - (next & 7) & 1) != 0; next++; }
            }
        }

        bool[,] best = null; int bestScore = int.MaxValue;
        for (int mask = 0; mask < 8; mask++)
        {
            var c = (bool[,])m.Clone();
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) if (!used[y, x] && Masked(mask, x, y)) c[y, x] = !c[y, x];
            Format((x, y, on) => c[y, x] = on, size, mask);
            int score = Penalty(c, size);
            if (score < bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    static int[] Alignment(int v, int size)
    {
        if (v == 1) return new int[0];
        int n = v / 7 + 2, step = (v * 8 + n * 3 + 5) / (n * 4 - 4) * 2;
        var r = new int[n]; r[0] = 6;
        for (int i = n - 1, p = size - 7; i >= 1; i--, p -= step) r[i] = p;
        return r;
    }

    static void Format(Action<int, int, bool> set, int size, int mask)
    {
        int rem = mask; for (int i = 0; i < 10; i++) rem = rem << 1 ^ (rem >> 9) * 0x537;   // level M is 00
        int bits = (mask << 10 | rem) ^ 0x5412;
        Func<int, bool> b = i => (bits >> i & 1) != 0;
        for (int i = 0; i <= 5; i++) set(8, i, b(i));
        set(8, 7, b(6)); set(8, 8, b(7)); set(7, 8, b(8));
        for (int i = 9; i < 15; i++) set(14 - i, 8, b(i));
        for (int i = 0; i < 8; i++) set(size - 1 - i, 8, b(i));
        for (int i = 8; i < 15; i++) set(8, size - 15 + i, b(i));
        set(8, size - 8, true);
    }

    static bool Masked(int mask, int x, int y)
    {
        switch (mask)
        {
            case 0: return (x + y) % 2 == 0; case 1: return y % 2 == 0; case 2: return x % 3 == 0; case 3: return (x + y) % 3 == 0;
            case 4: return (x / 3 + y / 2) % 2 == 0; case 5: return x * y % 2 + x * y % 3 == 0;
            case 6: return (x * y % 2 + x * y % 3) % 2 == 0; default: return ((x + y) % 2 + x * y % 3) % 2 == 0;
        }
    }

    static int Penalty(bool[,] m, int size)
    {
        int score = 0, dark = 0;
        for (int side = 0; side < 2; side++) for (int a = 0; a < size; a++)
        {
            int run = 0, last = 0;
            for (int b = 0; b < size; b++)
            {
                bool on = side == 0 ? m[a, b] : m[b, a];
                if (b > 0 && on == ((last & 1) != 0)) { run++; if (run == 5) score += 3; else if (run > 5) score++; } else run = 1;
                last = (last << 1 | (on ? 1 : 0)) & 0x7FF;
                if (b >= 10 && (last == 0x5D0 || last == 0x05D)) score += 40;
                if (side == 0 && on) dark++;
            }
        }
        for (int y = 1; y < size; y++) for (int x = 1; x < size; x++) if (m[y, x] == m[y - 1, x] && m[y, x] == m[y, x - 1] && m[y, x] == m[y - 1, x - 1]) score += 3;
        return score + Math.Abs(dark * 20 - size * size * 10) / (size * size) * 10;
    }

    static byte Mul(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (y >> i & 1) * x; } return (byte)z; }

    static byte[] AddEcc(byte[] data, int v)
    {
        int ecc = EccLen[v], blocks = Blocks[v], raw = RawCodewords(v), shortBlocks = blocks - raw % blocks, shortLen = raw / blocks - ecc;
        var div = new byte[ecc]; div[ecc - 1] = 1;
        for (int i = 0, root = 1; i < ecc; i++, root = Mul(root, 2))
            for (int j = 0; j < ecc; j++) { div[j] = Mul(div[j], root); if (j + 1 < ecc) div[j] ^= div[j + 1]; }
        var parts = new List<byte[]>(); var checks = new List<byte[]>();
        for (int i = 0, k = 0; i < blocks; i++)
        {
            byte[] d = data.Skip(k).Take(shortLen + (i < shortBlocks ? 0 : 1)).ToArray(); k += d.Length;
            var r = new byte[ecc];
            foreach (byte b in d) { int f = b ^ r[0]; Array.Copy(r, 1, r, 0, ecc - 1); r[ecc - 1] = 0; for (int j = 0; j < ecc; j++) r[j] ^= Mul(div[j], f); }
            parts.Add(d); checks.Add(r);
        }
        var all = new List<byte>();
        for (int i = 0; i <= shortLen; i++) foreach (var d in parts) if (i < d.Length) all.Add(d[i]);
        for (int i = 0; i < ecc; i++) foreach (var c in checks) all.Add(c[i]);
        return all.ToArray();
    }
}

// Draws the code. Progress 0 to 1 grows the squares in a wave from the middle; the three corner eyes land last.
public sealed class QrView : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty = DependencyProperty.Register("Progress", typeof(double), typeof(QrView), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Brush Ink = Make("#1D1F20"), Eye = Make("#1F7A52");
    bool[,] code;

    static Brush Make(string c) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
    public void Set(bool[,] matrix) { code = matrix; InvalidateVisual(); }

    static double Grow(double t) { t = Math.Max(0, Math.Min(1, t)); double u = t - 1; return 1 + 2.4 * u * u * u + 1.4 * u * u; }   // passes 1 a little, then settles

    protected override void OnRender(DrawingContext dc)
    {
        if (code == null) return;
        double p = (double)GetValue(ProgressProperty);
        if (p <= 0) return;
        int n = code.GetLength(0);
        var source = PresentationSource.FromVisual(this);
        double dpi = source == null ? 1 : source.CompositionTarget.TransformToDevice.M11;
        double m = Math.Floor(ActualWidth * dpi / n) / dpi, off = Math.Round((ActualWidth - m * n) / 2 * dpi) / dpi;   // whole screen pixels, so edges stay sharp

        var g = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var c = g.Open())
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                if (!code[y, x] || x < 7 && y < 7 || x >= n - 7 && y < 7 || x < 7 && y >= n - 7) continue;
                int run = 1;
                if (p >= 1) { while (x + run < n && code[y, x + run] && !(y < 7 && x + run >= n - 7)) run++; }
                double far = Math.Sqrt(Math.Pow(x + 0.5 - n / 2.0, 2) + Math.Pow(y + 0.5 - n / 2.0, 2)) / (n * 0.71);
                double s = p >= 1 ? 1 : Grow((p - far * 0.6) / 0.4);
                if (s <= 0) continue;
                double w = m * s, l = off + x * m + (m - w) / 2, t = off + y * m + (m - w) / 2, r = p >= 1 ? l + run * m : l + w;
                c.BeginFigure(new Point(l, t), true, true);
                c.LineTo(new Point(r, t), false, false); c.LineTo(new Point(r, t + w), false, false); c.LineTo(new Point(l, t + w), false, false);
                x += run - 1;
            }
        g.Freeze();
        dc.DrawGeometry(Ink, null, g);

        int[][] eyes = { new[] { 0, 0 }, new[] { n - 7, 0 }, new[] { 0, n - 7 } };
        for (int i = 0; i < 3; i++)
        {
            double s = p >= 1 ? 1 : Grow((p - 0.45 - i * 0.08) / 0.39);
            if (s <= 0) continue;
            double cx = off + (eyes[i][0] + 3.5) * m, cy = off + (eyes[i][1] + 3.5) * m;
            Func<double, Rect> box = k => new Rect(cx - k * m * s / 2, cy - k * m * s / 2, k * m * s, k * m * s);
            var ring = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(box(7), 1.6 * m * s, 1.6 * m * s), new RectangleGeometry(box(5), 0.9 * m * s, 0.9 * m * s));
            dc.DrawGeometry(Eye, null, ring);
            dc.DrawRoundedRectangle(Eye, null, box(3), 0.8 * m * s, 0.8 * m * s);
        }
    }
}
