using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>The whole show as a sequence of pictures with a fixed frame rate.</summary>
sealed class Film
{
    sealed class Clip { public double Start, Fade; public Part Slide; public double Length; public TransitionInfo Tr; public List<double> Steps = new(); }
    sealed class Playing { public MediaReader Reader; public int Shape; public double Start, From; public DrawingVisual V; }

    readonly Deck deck;
    readonly Size px;
    readonly List<Clip> clips = new();
    readonly List<(string File, double At, double Volume, double From, double Until)> sounds = new();
    Clip cur; Scene scene; BitmapSource oldImg, newImg; Morph morph;
    readonly List<Playing> videos = new();
    readonly List<(Part Slide, int Shape, double At, string File, double From)> plays = new();
    public double Length { get; }
    public bool HasSound => sounds.Count > 0;

    public Film(Deck deck, IEnumerable<Part> slides, Size pixels, double seconds, bool timings, bool transitions = true)
    {
        this.deck = deck; px = pixels;
        double t = 0; int i = 0;
        foreach (var s in slides)
        {
            var sc = new Scene(deck, s);
            var tr = Transitions.Resolve(Transitions.Read(s.Root), ++i);
            var c = new Clip { Slide = s, Start = t, Tr = tr, Fade = transitions && tr.Id != "none" ? tr.Dur : 0 };
            double work = Enumerable.Range(1, sc.Line.Steps - 1).Sum(sc.Line.Length), stay = timings && tr.After is double a ? a : seconds;
            int waits = sc.Line.Steps - 1 - (sc.Line.StartsByItself ? 1 : 0);
            double gap = Math.Max(.4, (stay - work) / (waits + 1)), at = c.Fade;
            for (int k = 1; k < sc.Line.Steps; k++)
            {
                if (k > 1 || !sc.Line.StartsByItself) at += gap;
                c.Steps.Add(at);
                foreach (var (shape, cmd) in sc.Line.Commands(k, 0, 1e6))
                    if (cmd?.StartsWith("play", StringComparison.Ordinal) == true && sc.Find(shape) is XElement e && SlidePlayer.Extract(deck, s, e, out var from, out var cut) is string f)
                    {
                        var o = Anims.GetMedia(s.Root, e);
                        double whole = Duration(f), len = whole > 0 ? whole - from - cut : 1e9;
                        sounds.Add((f, t + at, o.Mute ? 0 : o.Volume, from, o.AcrossSlides ? 1e9 : len));
                        plays.Add((s, shape, at, f, from));
                        if (len < 1e8) work = Math.Max(work, len);
                        if (len < 1e8) stay = Math.Max(stay, at - c.Fade + len);
                    }
                at += sc.Line.Length(k);
            }
            c.Length = Math.Max(at + (sc.Line.Steps > 1 ? gap : 0), c.Fade + stay);
            t += c.Length;
            clips.Add(c);
        }
        Length = t;
    }

    /// <summary>Length in seconds, or 0 when it cannot be told. WAV is measured from its own samples, since the media player sometimes times out on a busy machine.</summary>
    static double Duration(string f)
    {
        try { if (Wav.Read(f) is short[] w) return w.Length / 2 / 44100.0; } catch (IOException) { }
        var m = new MediaPlayer { Volume = 0 };
        bool ok = false, bad = false;
        m.MediaOpened += (_, _) => ok = true; m.MediaFailed += (_, _) => bad = true;
        m.Open(new Uri(f));
        Imaging.Pump(() => ok || bad, 4000);
        double d = ok && m.NaturalDuration.HasTimeSpan ? m.NaturalDuration.TimeSpan.TotalSeconds : 0;
        m.Close();
        return d;
    }

    /// <summary>Renders one picture. Times must not go backwards.</summary>
    public RenderTargetBitmap Frame(double t)
    {
        var c = clips.LastOrDefault(x => x.Start <= t + 1e-9) ?? clips[0];
        double scale = px.Width / deck.Size.Width;
        if (c != cur)
        {
            if (c.Fade > 0) oldImg = scene?.Snap(scale) ?? Plain();
            var before = cur; cur = c;
            foreach (var v in videos) v.Reader.Dispose();
            videos.Clear();
            scene = new Scene(deck, c.Slide); morph = null; newImg = null;
            if (c.Fade > 0) { if (c.Tr.Id == "morph" && before != null) morph = new Morph(deck, before.Slide, c.Slide); else newImg = scene.Snap(scale); }
        }
        double q = t - c.Start;
        Visual show;
        if (q < c.Fade)
        {
            if (morph != null) { morph.At(q / c.Fade); show = morph.Visual; }
            else { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) Transitions.Draw(dc, c.Tr, oldImg, newImg, deck.Size, q / c.Fade); show = v; }
        }
        else
        {
            int step = c.Steps.Count(s => s <= q);
            scene.Show(step, step > 0 ? q - c.Steps[step - 1] : 0);
            foreach (var p in plays.Where(p => p.Slide == c.Slide && p.At <= q && videos.All(v => v.Shape != p.Shape)).ToList()) Open(p.Shape, p.At, p.File, p.From);
            foreach (var v in videos) if (v.Reader.Picture(q - v.Start + v.From) is BitmapSource b && scene.VisualOf(v.Shape) is ShapeVisual sv) using (var dc = v.V.RenderOpen()) dc.DrawImage(b, new Rect(0, 0, sv.Box.W, sv.Box.H));
            show = scene.Visual;
        }
        var r = new RenderTargetBitmap((int)px.Width, (int)px.Height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        r.Render(show);
        return r;
    }

    void Open(int shape, double at, string f, double from)
    {
        if (scene.VisualOf(shape) is not ShapeVisual sv || Shp.Media(sv.El)?.Name.LocalName != "videoFile") return;
        try
        {
            var r = new MediaReader(f);
            if (!r.OpenVideo()) { r.Dispose(); return; }
            var v = new DrawingVisual(); sv.Children.Add(v);
            videos.Add(new Playing { Reader = r, Shape = shape, Start = at, From = from, V = v });
        }
        catch (InvalidOperationException ex) { Log.Write(ex); }
    }

    BitmapSource Plain() { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) dc.DrawRectangle(Brushes.Black, null, new Rect(deck.Size)); return Renderer.ToBitmap(v, deck.Size, .1); }

    public short[] Mix()
    {
        var sum = new float[(long)(Length * 44100) * 2];
        foreach (var (file, at, vol, from, until) in sounds)
        {
            short[] s;
            try { s = Wav.Read(file); if (s == null) { using var r = new MediaReader(file); s = r.Sound(); } } catch (Exception ex) when (ex is InvalidOperationException or IOException) { Log.Write(ex); continue; }
            if (s == null) continue;
            int skip = (int)(from * 44100) * 2, to = (int)(at * 44100) * 2;
            long max = (long)Math.Min(s.Length, until >= 1e8 ? s.Length : skip + until * 44100 * 2);
            for (long i = skip; i < max && to + i - skip < sum.Length; i++) sum[to + i - skip] += (float)(s[i] * vol);
        }
        return sum.Select(v => (short)Math.Max(-32768, Math.Min(32767, v))).ToArray();
    }

    // ---- files --------------------------------------------------------------------------------

    /// <summary>Loudest sample of the last film written, for checks.</summary>
    internal static int LastPeak;

    public void SaveMp4(string path, double fps, Func<double, bool> progress)
    {
        int w = (int)px.Width, h = (int)px.Height, n = Math.Max(1, (int)(Length * fps));
        var tmp = path + ".tmp.mp4";
        bool ok = false;
        try
        {
            // the sound is decoded before the writer exists: decoding while the encoder is open gave silence now and then
            var sound = HasSound ? Mix() : null; LastPeak = sound == null ? -1 : sound.Max(v => Math.Abs((int)v));
            using (var m = new Mp4Writer(tmp, w, h, fps, HasSound))
            {
                if (sound != null) m.Sound(sound);
                var buf = new byte[w * h * 4];
                for (int i = 0; i < n; i++)
                {
                    Frame(i / fps).CopyPixels(buf, w * 4, 0);
                    m.Frame(buf);
                    if (!progress((i + 1.0) / n)) return;
                }
                m.Finish();
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            ok = true;
        }
        finally { if (!ok && File.Exists(tmp)) File.Delete(tmp); }
    }

    public void SaveGif(string path, double fps, Func<double, bool> progress)
    {
        int n = Math.Max(1, (int)(Length * fps)), delay = (int)Math.Round(100 / fps);
        using var ms = new MemoryStream();
        var g = new GifWriter(ms, (int)px.Width, (int)px.Height);
        byte[] last = null; BitmapSource pend = null; int wait = 0;
        for (int i = 0; i < n; i++)
        {
            var f = Frame(i / fps);
            var raw = new byte[f.PixelWidth * f.PixelHeight * 4]; f.CopyPixels(raw, f.PixelWidth * 4, 0);
            if (last != null && Same(raw, last)) wait += delay;
            else { if (pend != null) g.Add(pend, wait); pend = f; last = raw; wait = delay; }
            if (!progress((i + 1.0) / n)) return;
        }
        g.Add(pend, wait); g.End();
        File.WriteAllBytes(path, ms.ToArray());
    }

    static bool Same(byte[] a, byte[] b) { for (int i = 0; i + 8 <= a.Length; i += 8) if (BitConverter.ToInt64(a, i) != BitConverter.ToInt64(b, i)) return false; return true; }
}

/// <summary>Joins single GIF pictures into an animation; the built-in encoder cannot store delays.</summary>
sealed class GifWriter
{
    readonly Stream s;
    public GifWriter(Stream s, int w, int h)
    {
        this.s = s;
        Put(Encoding.ASCII.GetBytes("GIF89a")); U(w); U(h); Put(0x70, 0, 0);
        Put(0x21, 0xFF, 11); Put(Encoding.ASCII.GetBytes("NETSCAPE2.0")); Put(3, 1, 0, 0, 0);
    }
    void Put(params byte[] b) => s.Write(b, 0, b.Length);
    void U(int v) => Put((byte)v, (byte)(v >> 8));

    public void Add(BitmapSource b, int delay)
    {
        var rgb = new FormatConvertedBitmap(b, PixelFormats.Bgr24, null, 0);
        var ix = new FormatConvertedBitmap(rgb, PixelFormats.Indexed8, new BitmapPalette(rgb, 256), 0);
        var e = new GifBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(ix));
        using var ms = new MemoryStream(); e.Save(ms);
        var d = ms.ToArray();
        int p = 13, gp = 13, gs = 0;
        if ((d[10] & 0x80) != 0) { gs = d[10] & 7; p += 3 << (gs + 1); }
        while (d[p] == 0x21) { p += 2; while (d[p] != 0) p += d[p] + 1; p++; }
        if (d[p] != 0x2C) throw new InvalidOperationException("GIF を作成できませんでした。");
        int flags = d[p + 9], pal = gp, size = gs, data = p + 10;
        if ((flags & 0x80) != 0) { size = flags & 7; pal = p + 10; data = pal + (3 << (size + 1)); }
        int end = data + 1; while (d[end] != 0) end += d[end] + 1;
        Put(0x21, 0xF9, 4, 0x04); U(delay); Put(0, 0);
        s.Write(d, p, 9); Put((byte)(0x80 | (flags & 0x40) | size));
        s.Write(d, pal, 3 << (size + 1)); s.Write(d, data, end - data + 1);
    }

    public void End() => Put(0x3B);
}

/// <summary>Records a part of the screen with the microphone.</summary>
sealed class ScreenRecorder
{
    readonly System.Drawing.Rectangle area;
    readonly string path;
    System.Threading.Thread thread;
    volatile bool stop;
    Exception error;
    Recorder mic;

    public ScreenRecorder(System.Drawing.Rectangle r, string path) { area = new System.Drawing.Rectangle(r.X, r.Y, r.Width / 2 * 2, r.Height / 2 * 2); this.path = path; }

    public void Start(bool sound)
    {
        if (sound) try { mic = new Recorder(); mic.Start(); } catch (InvalidOperationException ex) { mic = null; Log.Write(ex); }
        thread = new System.Threading.Thread(Run) { IsBackground = true };
        thread.Start();
    }

    Mp4Writer w;
    void Run()
    {
        try
        {
            const double fps = 15;
            w = new Mp4Writer(path, area.Width, area.Height, fps, mic != null);
            using var bmp = new System.Drawing.Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using var g = System.Drawing.Graphics.FromImage(bmp);
            var buf = new byte[area.Width * area.Height * 4];
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long n = 0;
            while (!stop)
            {
                g.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
                if (Cursor(out var c)) { c.X -= area.X; c.Y -= area.Y; g.FillPolygon(System.Drawing.Brushes.White, Arrow(c)); g.DrawPolygon(System.Drawing.Pens.Black, Arrow(c)); }
                var d = bmp.LockBits(new System.Drawing.Rectangle(0, 0, area.Width, area.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                System.Runtime.InteropServices.Marshal.Copy(d.Scan0, buf, 0, buf.Length);
                bmp.UnlockBits(d);
                // slow pictures are repeated so that the film keeps real time
                do { w.Frame(buf); n++; } while (n / fps < clock.Elapsed.TotalSeconds && !stop);
                int rest = (int)(n * 1000 / fps - clock.ElapsedMilliseconds);
                if (rest > 0) System.Threading.Thread.Sleep(rest);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException) { error = ex; }
    }

    static System.Drawing.Point[] Arrow(System.Drawing.Point c) => new[] { c, new System.Drawing.Point(c.X, c.Y + 17), new System.Drawing.Point(c.X + 4, c.Y + 13), new System.Drawing.Point(c.X + 12, c.Y + 12) };
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetCursorPos")] static extern bool Cursor(out System.Drawing.Point p);

    public string Stop()
    {
        stop = true; thread.Join();
        var wav = mic?.Stop();
        try
        {
            if (error != null) throw new InvalidOperationException("画面を録画できませんでした。" + error.Message, error);
            if (wav != null) { var s = Wav.Read(wav); if (s == null) { using var r = new MediaReader(wav); s = r.Sound(); } if (s != null) w.Sound(s); }
            w.Finish();
        }
        finally { w?.Dispose(); if (wav != null) Recorder.Discard(wav); }
        return path;
    }
}
