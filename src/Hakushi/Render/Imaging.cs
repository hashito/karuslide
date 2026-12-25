using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>Bitmap encoding and pixel effects.</summary>
static class Imaging
{
    static byte[] Encode(BitmapEncoder e, BitmapSource b) { e.Frames.Add(BitmapFrame.Create(b)); using var ms = new MemoryStream(); e.Save(ms); return ms.ToArray(); }
    public static byte[] Png(BitmapSource b) => Encode(new PngBitmapEncoder(), b);
    public static byte[] Jpeg(BitmapSource b, int quality = 92) => Encode(new JpegBitmapEncoder { QualityLevel = quality }, b);
    public static byte[] Encode(BitmapSource b, string ext) => ext.TrimStart('.').ToLowerInvariant() switch { "jpg" or "jpeg" => Jpeg(OnWhite(b)), "bmp" => Encode(new BmpBitmapEncoder(), OnWhite(b)), "tif" or "tiff" => Encode(new TiffBitmapEncoder(), b), "gif" => Encode(new GifBitmapEncoder(), b), _ => Png(b) };

    public static BitmapSource OnWhite(BitmapSource b)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) { var r = new Rect(0, 0, b.PixelWidth, b.PixelHeight); dc.DrawRectangle(Brushes.White, null, r); dc.DrawImage(b, r); }
        var t = new RenderTargetBitmap(b.PixelWidth, b.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        t.Render(v); t.Freeze();
        return t;
    }

    public static byte[] AudioIcon()
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0x59, 0x59, 0x59)), null, new Point(64, 64), 62, 62);
            dc.DrawGeometry(Brushes.White, null, Geometry.Parse("M34,52 H50 L70,34 V94 L50,76 H34Z"));
            var p = new Pen(Brushes.White, 6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawGeometry(null, p, Geometry.Parse("M80,50 Q90,64 80,78 M90,40 Q108,64 90,88"));
        }
        var t = new RenderTargetBitmap(128, 128, 96, 96, PixelFormats.Pbgra32);
        t.Render(v);
        return Png(t);
    }

    /// <summary>Takes a picture out of a video; a dark placeholder when the file cannot be decoded.</summary>
    public static byte[] VideoFrame(string file, double seconds)
    {
        var mp = new MediaPlayer { Volume = 0, ScrubbingEnabled = true };
        bool open = false, failed = false;
        mp.MediaOpened += (_, _) => open = true;
        mp.MediaFailed += (_, _) => failed = true;
        mp.Open(new Uri(file));
        mp.Play(); mp.Pause();
        Pump(() => open || failed, 4000);
        int w = open && mp.NaturalVideoWidth > 0 ? mp.NaturalVideoWidth : 1280, h = open && mp.NaturalVideoHeight > 0 ? mp.NaturalVideoHeight : 720;
        if (open) { mp.Position = TimeSpan.FromSeconds(seconds > 0 ? seconds : mp.NaturalDuration.HasTimeSpan ? Math.Min(.5, mp.NaturalDuration.TimeSpan.TotalSeconds / 3) : 0); Pump(() => false, 350); }
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) { dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(30, 30, 30)), null, new Rect(0, 0, w, h)); if (open) dc.DrawVideo(mp, new Rect(0, 0, w, h)); }
        var t = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        t.Render(v);
        mp.Close();
        return Png(t);
    }

    /// <summary>Runs the dispatcher until a condition holds or time is up.</summary>
    public static void Pump(Func<bool> done, int ms)
    {
        var f = new System.Windows.Threading.DispatcherFrame();
        var until = Environment.TickCount + ms;
        var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
        t.Tick += (_, _) => { if (done() || Environment.TickCount - until >= 0) { t.Stop(); f.Continue = false; } };
        t.Start();
        System.Windows.Threading.Dispatcher.PushFrame(f);
    }

    static byte[] Pixels(BitmapSource s, out int w, out int h) { var c = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0); w = c.PixelWidth; h = c.PixelHeight; var p = new byte[w * h * 4]; c.CopyPixels(p, w * 4, 0); return p; }
    static BitmapSource Make(byte[] p, int w, int h, BitmapSource like) { var b = BitmapSource.Create(w, h, like.DpiX, like.DpiY, PixelFormats.Bgra32, null, p, w * 4); b.Freeze(); return b; }

    public static readonly (string Id, string Label)[] Artistic = { ("blur", "ぼかし"), ("sharpen", "鮮明"), ("pencil", "鉛筆スケッチ"), ("line", "線画"), ("paint", "ペイント"), ("mosaic", "モザイク"), ("grain", "フィルム粒子"), ("poster", "カットアウト"), ("glow", "光彩 (輪郭)"), ("sepia", "セピア"), ("invert", "ネガ"), ("sat0", "彩度 低"), ("sat2", "彩度 高"), ("warm", "温かみのある色合い"), ("cool", "冷たい色合い") };

    public static BitmapSource Apply(BitmapSource src, string kind)
    {
        // large photos are reduced first; the effect would not be visible at full size anyway
        double k = Math.Min(1, 2000.0 / Math.Max(src.PixelWidth, src.PixelHeight));
        if (k < 1) src = new TransformedBitmap(src, new ScaleTransform(k, k));
        var p = Pixels(src, out int w, out int h);
        int u = Math.Max(1, Math.Max(w, h) / 400);
        switch (kind)
        {
            case "blur": p = Blur(Blur(p, w, h, 2 * u), w, h, 2 * u); break;
            case "sharpen": { var b = Blur(p, w, h, u); Each(p, (i, c) => Clip(p[i + c] * 2 - b[i + c])); break; }
            case "pencil":
                {
                    Gray(p);
                    var inv = (byte[])p.Clone(); Each(inv, (i, c) => (byte)(255 - inv[i + c]));
                    inv = Blur(inv, w, h, 4 * u);
                    Each(p, (i, c) => Clip(p[i + c] * 255.0 / Math.Max(1, 255 - inv[i + c])));
                    break;
                }
            case "line":
            case "glow":
                {
                    var g = (byte[])p.Clone(); Gray(g); g = Blur(g, w, h, Math.Max(1, u / 2));
                    var o = (byte[])p.Clone();
                    for (int y = 1; y < h - 1; y++)
                        for (int x = 1; x < w - 1; x++)
                        {
                            int i = (y * w + x) * 4;
                            double gx = g[i + 4] - g[i - 4], gy = g[i + w * 4] - g[i - w * 4], m = Math.Min(255, Math.Sqrt(gx * gx + gy * gy) * 4);
                            for (int c = 0; c < 3; c++) o[i + c] = kind == "line" ? Clip(255 - m) : Clip(p[i + c] * m / 110);
                        }
                    p = o; break;
                }
            case "paint": { var o = new byte[p.Length]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) Kuwahara(p, o, w, h, x, y, 2 + u); p = o; break; }
            case "mosaic": { int s = 8 * u; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int a = (y / s * s * w + x / s * s) * 4, i = (y * w + x) * 4; if (a != i) for (int c = 0; c < 4; c++) p[i + c] = p[a + c]; } break; }
            case "grain": { var r = new Random(7); for (int i = 0; i < p.Length; i += 4) { int n = r.Next(-32, 33); for (int c = 0; c < 3; c++) p[i + c] = Clip(p[i + c] + n); } break; }
            case "poster": { p = Blur(p, w, h, u); Each(p, (i, c) => (byte)(p[i + c] / 52 * 63)); break; }
            case "sepia": Gray(p); for (int i = 0; i < p.Length; i += 4) { p[i] = Clip(p[i] * .75); p[i + 1] = Clip(p[i + 1] * .92); p[i + 2] = Clip(p[i + 2] * 1.08); } break;
            case "invert": Each(p, (i, c) => (byte)(255 - p[i + c])); break;
            case "sat0": case "sat2": { double s = kind == "sat0" ? .33 : 1.8; for (int i = 0; i < p.Length; i += 4) { double g = Lum(p, i); for (int c = 0; c < 3; c++) p[i + c] = Clip(g + (p[i + c] - g) * s); } break; }
            case "warm": case "cool": { double d = kind == "warm" ? 1.12 : .88; for (int i = 0; i < p.Length; i += 4) { p[i] = Clip(p[i] / d); p[i + 2] = Clip(p[i + 2] * d); } break; }
        }
        return Make(p, w, h, src);
    }

    static byte Clip(double v) => v < 0 ? (byte)0 : v > 255 ? (byte)255 : (byte)v;
    static void Each(byte[] p, Func<int, int, byte> f) { var o = new byte[p.Length]; for (int i = 0; i < p.Length; i += 4) for (int c = 0; c < 3; c++) o[i + c] = f(i, c); for (int i = 0; i < p.Length; i += 4) for (int c = 0; c < 3; c++) p[i + c] = o[i + c]; }
    static double Lum(byte[] p, int i) => p[i] * .114 + p[i + 1] * .587 + p[i + 2] * .299;
    static void Gray(byte[] p) { for (int i = 0; i < p.Length; i += 4) p[i] = p[i + 1] = p[i + 2] = Clip(Lum(p, i)); }

    static byte[] Blur(byte[] s, int w, int h, int r)
    {
        var t = new byte[s.Length]; var o = new byte[s.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            var a = pass == 0 ? s : t; var b = pass == 0 ? t : o;
            int n = pass == 0 ? h : w, m = pass == 0 ? w : h, step = pass == 0 ? 4 : w * 4, line = pass == 0 ? w * 4 : 4;
            for (int y = 0; y < n; y++)
                for (int c = 0; c < 4; c++)
                {
                    int at = y * line + c, sum = 0, k = 2 * r + 1;
                    for (int i = -r; i <= r; i++) sum += a[at + Math.Max(0, Math.Min(m - 1, i)) * step];
                    for (int x = 0; x < m; x++)
                    {
                        b[at + x * step] = (byte)(sum / k);
                        sum += a[at + Math.Min(m - 1, x + r + 1) * step] - a[at + Math.Max(0, x - r) * step];
                    }
                }
        }
        return o;
    }

    static void Kuwahara(byte[] s, byte[] o, int w, int h, int x, int y, int r)
    {
        double best = double.MaxValue;
        int at = (y * w + x) * 4;
        o[at + 3] = s[at + 3];
        for (int q = 0; q < 4; q++)
        {
            int x0 = q % 2 == 0 ? x - r : x, y0 = q < 2 ? y - r : y, n = 0;
            double b = 0, g = 0, rr = 0, l = 0, l2 = 0;
            for (int j = y0; j <= y0 + r; j += 2) for (int i = x0; i <= x0 + r; i += 2)
            {
                if (i < 0 || j < 0 || i >= w || j >= h) continue;
                int k = (j * w + i) * 4; double v = Lum(s, k);
                b += s[k]; g += s[k + 1]; rr += s[k + 2]; l += v; l2 += v * v; n++;
            }
            if (n == 0) continue;
            double var = l2 / n - l / n * l / n;
            if (var < best) { best = var; o[at] = (byte)(b / n); o[at + 1] = (byte)(g / n); o[at + 2] = (byte)(rr / n); }
        }
    }

    /// <summary>Makes everything transparent that is connected to the border and similar to it.</summary>
    public static BitmapSource RemoveBackground(BitmapSource src, double tolerance = 34)
    {
        double k = Math.Min(1, 2400.0 / Math.Max(src.PixelWidth, src.PixelHeight));
        if (k < 1) src = new TransformedBitmap(src, new ScaleTransform(k, k));
        var p = Pixels(src, out int w, out int h);
        var seen = new bool[w * h];
        var q = new Queue<int>();
        void Add(int i) { if (!seen[i]) { seen[i] = true; q.Enqueue(i); } }
        // the border colours are the model of the background
        var model = new List<(int B, int G, int R)>();
        for (int i = 0; i < 64; i++) foreach (var at in new[] { i * (w - 1) / 63, (h - 1) * w + i * (w - 1) / 63, i * (h - 1) / 63 * w, i * (h - 1) / 63 * w + w - 1 }) { var c = (p[at * 4], p[at * 4 + 1], p[at * 4 + 2]); if (!model.Any(m => D(m, c) < 18)) model.Add(c); }
        static double D((int B, int G, int R) a, (int B, int G, int R) b) => Math.Sqrt((a.B - b.B) * (a.B - b.B) * .8 + (a.G - b.G) * (a.G - b.G) * 1.3 + (a.R - b.R) * (a.R - b.R));
        double Dist(int i) { var c = (p[i * 4], p[i * 4 + 1], p[i * 4 + 2]); double m = double.MaxValue; foreach (var x in model) m = Math.Min(m, D(x, c)); return m; }
        for (int x = 0; x < w; x++) { Add(x); Add((h - 1) * w + x); }
        for (int y = 0; y < h; y++) { Add(y * w); Add(y * w + w - 1); }
        var bg = new bool[w * h];
        while (q.Count > 0)
        {
            int i = q.Dequeue();
            if (p[i * 4 + 3] > 8 && Dist(i) > tolerance) continue;
            bg[i] = true;
            int x = i % w, y = i / w;
            if (x > 0) Add(i - 1); if (x < w - 1) Add(i + 1); if (y > 0) Add(i - w); if (y < h - 1) Add(i + w);
        }
        for (int i = 0; i < bg.Length; i++)
        {
            if (bg[i]) { p[i * 4 + 3] = 0; continue; }
            int x = i % w, y = i / w, n = 0;
            if (x > 0 && bg[i - 1]) n++; if (x < w - 1 && bg[i + 1]) n++; if (y > 0 && bg[i - w]) n++; if (y < h - 1 && bg[i + w]) n++;
            if (n > 0) p[i * 4 + 3] = (byte)(p[i * 4 + 3] * (4 - n) / 4);
        }
        return Make(p, w, h, src);
    }

    /// <summary>Sets one colour transparent.</summary>
    public static BitmapSource KeyOut(BitmapSource src, Color c, int tolerance = 24)
    {
        var p = Pixels(src, out int w, out int h);
        for (int i = 0; i < p.Length; i += 4) if (Math.Abs(p[i] - c.B) < tolerance && Math.Abs(p[i + 1] - c.G) < tolerance && Math.Abs(p[i + 2] - c.R) < tolerance) p[i + 3] = 0;
        return Make(p, w, h, src);
    }
}
