using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>Plays slides with transitions, animations, media and links. Used by the show and by previews.</summary>
sealed class SlidePlayer : FrameworkElement, IDisposable
{
    sealed class Media { public MediaPlayer Player; public DrawingVisual Video; public bool Playing, Loop, Keep, Rewind, HideStopped; public double From, To; public Part Slide; public int Id; }

    readonly Deck deck;
    readonly ContainerVisual root = new();
    readonly ContainerVisual stage = new();
    readonly DrawingVisual over = new();
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    readonly List<(int Shape, int Index, double Start)> triggers = new();
    readonly List<Media> media = new();
    readonly MediaPlayer sound = new(), effectSound = new();
    readonly Stack<Part> viewed = new();
    Scene scene;
    TransitionInfo tr;
    ImageSource oldImg, newImg;
    Morph morph;
    double trStart = -1, stepStart, stepSeen, slideStart, waitFrom;
    bool hooked;

    public List<Part> Slides;
    public bool Animate = true, UseTimings = true, Loop, PlayMedia = true;
    public int Index { get; private set; } = -1;
    public int Step { get; private set; }
    public Part Current => scene?.Slide;
    public Scene Scene => scene;
    public bool Ended { get; private set; }
    public double SlideTime => clock.Elapsed.TotalSeconds - slideStart;
    public int Steps => scene?.Line.Steps ?? 1;
    public double Zoom = 1; public Point ZoomAt;

    public event Action Moved;
    public event Action Finished;
    public event Action<string> OpenUrl;
    public event Action<string> CustomShow;

    public SlidePlayer(Deck d, List<Part> slides)
    {
        deck = d; Slides = slides; ClipToBounds = true; SnapsToDevicePixels = true;
        root.Children.Add(stage); root.Children.Add(over);
        AddVisualChild(root);
        Unloaded += (_, _) => Dispose();
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int i) => root;
    protected override void OnRender(DrawingContext dc) => dc.DrawRectangle(Brushes.Black, null, new Rect(RenderSize));
    protected override Size ArrangeOverride(Size s) { Place(s); return s; }

    Matrix map = Matrix.Identity;
    void Place(Size s)
    {
        double k = Math.Min(s.Width / deck.Size.Width, s.Height / deck.Size.Height) * Zoom;
        if (k <= 0 || double.IsNaN(k) || double.IsInfinity(k)) return;
        var m = new Matrix(k, 0, 0, k, (s.Width - deck.Size.Width * k) / 2, (s.Height - deck.Size.Height * k) / 2);
        if (Zoom > 1) { m.OffsetX = Clamp(s.Width / 2 - ZoomAt.X * k, s.Width - deck.Size.Width * k); m.OffsetY = Clamp(s.Height / 2 - ZoomAt.Y * k, s.Height - deck.Size.Height * k); }
        map = m;
        root.Transform = new MatrixTransform(m);
    }
    static double Clamp(double v, double min) => min > 0 ? min / 2 : Math.Max(min, Math.Min(0, v));
    public void Replace() => Place(RenderSize);
    public Point ToSlide(Point p) { var m = map; m.Invert(); return m.Transform(p); }
    public Matrix Map => map;

    double Now => clock.Elapsed.TotalSeconds;
    double PixelScale => Math.Max(.25, map.M11 / Zoom * (PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1));

    void Hook(bool on)
    {
        if (on == hooked) return;
        hooked = on;
        if (on) CompositionTarget.Rendering += Tick; else CompositionTarget.Rendering -= Tick;
    }

    // ---- moving ------------------------------------------------------------------------

    /// <summary>Shows a slide. atEnd shows it with all animations finished, as when going backwards.</summary>
    public void Go(int i, bool transition = true, bool atEnd = false)
    {
        if (i < 0 || i >= Slides.Count) return;
        Go(Slides[i], transition, atEnd, i);
    }

    public void Go(Part slide, bool transition = true, bool atEnd = false, int index = -2)
    {
        var old = scene;
        if (transition && Animate) oldImg = old == null || Ended ? Black() : old.Snap(PixelScale);
        if (old != null && old.Slide != slide) viewed.Push(old.Slide);
        StopMedia(false);
        Ended = false;
        over.Children.Clear(); using (over.RenderOpen()) { }
        Index = index == -2 ? Slides.IndexOf(slide) : index;
        scene = new Scene(deck, slide, Animate);
        Step = 0; triggers.Clear(); morph = null; trStart = -1; newImg = null;
        if (atEnd) { Step = scene.Line.Steps - 1; scene.Show(Step, double.MaxValue); }
        tr = Transitions.Resolve(Transitions.Read(slide.Root), Index + 1);
        slideStart = Now;
        LoadMedia();
        if (transition && Animate && tr.Id != "none" && tr.Dur > 0)
        {
            if (tr.Id == "morph" && old != null) { morph = new Morph(deck, old.Slide, slide); stage.Children.Clear(); stage.Children.Add(morph.Visual); }
            else { newImg = scene.Snap(PixelScale); stage.Children.Clear(); using var dc = over.RenderOpen(); Transitions.Draw(dc, tr, oldImg, newImg, deck.Size, 0); }
            trStart = Now;
            PlaySound();
        }
        else { PlaySound(); Settle(atEnd); }
        Hook(true);
        Moved?.Invoke();
    }

    ImageSource Black() { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) dc.DrawRectangle(Brushes.Black, null, new Rect(deck.Size)); return Renderer.ToBitmap(v, deck.Size, .1); }

    void Settle(bool atEnd = false)
    {
        trStart = -1; oldImg = newImg = null; morph = null;
        using (over.RenderOpen()) { }
        stage.Children.Clear(); stage.Children.Add(scene.Visual);
        waitFrom = Now;
        if (!atEnd && scene.Line.StartsByItself) Start(1);
    }

    void Start(int step) { Step = step; stepStart = Now; stepSeen = 0; waitFrom = Now + scene.Line.Length(step); Hook(true); Update(); }

    bool Running => Step > 0 && Now - stepStart < scene.Line.Length(Step);

    public void Next()
    {
        if (Ended) { if (Loop) Go(0); else Finished?.Invoke(); return; }
        if (scene == null) return;
        if (trStart >= 0) { Settle(); Moved?.Invoke(); return; }
        if (Running) { RunCommands(double.MaxValue); stepStart = -1e6; Update(); }
        if (Step + 1 < scene.Line.Steps) { Start(Step + 1); Moved?.Invoke(); return; }
        NextSlide();
    }

    public void NextSlide()
    {
        int i = Index + 1;
        while (i < Slides.Count && Deck.IsHidden(Slides[i])) i++;
        if (i < Slides.Count) Go(i);
        else if (Loop) Go(0);
        else End();
    }

    public void End()
    {
        StopMedia(true);
        Ended = true; Hook(false); trStart = -1;
        stage.Children.Clear();
        using (var dc = over.RenderOpen())
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(deck.Size));
            var t = new FormattedText("スライド ショーの最後です。クリックすると終了します。", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 16, Brushes.White, 1);
            dc.DrawText(t, new Point((deck.Size.Width - t.Width) / 2, 20));
        }
        Moved?.Invoke();
    }

    public void Prev()
    {
        if (Ended) { Go(Slides.Count - 1, false, true); return; }
        if (scene == null) return;
        if (Step > (scene.Line.StartsByItself ? 1 : 0)) { Step--; stepStart = -1e6; Update(); Moved?.Invoke(); return; }
        int i = Index - 1;
        while (i >= 0 && Deck.IsHidden(Slides[i])) i--;
        if (i >= 0) Go(i, false, true);
    }

    public void LastViewed() { if (viewed.Count > 0) { var p = viewed.Pop(); Go(p, false, true); if (viewed.Count > 0) viewed.Pop(); } }

    /// <summary>Plays only the animations of the slide, one after another. Used for previews.</summary>
    public void PreviewAnimations(Part slide) { Go(slide, false); auto = true; }
    bool auto;
    public void PreviewTransition(Part from, Part slide) { scene = new Scene(deck, from ?? slide, false); Go(slide); previewOnly = true; }
    bool previewOnly;

    // ---- time -------------------------------------------------------------------------------

    void Tick(object s, EventArgs e)
    {
        if (scene == null) { Hook(false); return; }
        if (trStart >= 0)
        {
            double p = (Now - trStart) / tr.Dur;
            if (p >= 1) { Settle(); if (previewOnly) { Hook(false); Finished?.Invoke(); } return; }
            if (morph != null) morph.At(p);
            else using (var dc = over.RenderOpen()) Transitions.Draw(dc, tr, oldImg, newImg, deck.Size, p);
            return;
        }
        if (Step > 0 || triggers.Count > 0) Update();
        TickMedia();
        if (auto && !Running && Now > waitFrom + .35) { if (Step + 1 < scene.Line.Steps) Start(Step + 1); else { auto = false; Hook(false); Finished?.Invoke(); } return; }
        if (UseTimings && !auto && tr.After is double a && !Running && Now >= waitFrom && SlideTime >= a && !media.Any(m => m.Playing && !m.Loop && m.Slide == scene.Slide))
        {
            if (Step + 1 < scene.Line.Steps) { Start(Step + 1); Moved?.Invoke(); } else NextSlide();
        }
    }

    double lastDrawn = -1; int lastStep = -1, lastTrig = -1;
    void Update()
    {
        double t = Now - stepStart, len = scene.Line.Length(Step);
        RunCommands(t);
        bool busy = t < len || triggers.Any(x => Now - x.Start < scene.Line.TriggerLength(x.Shape, x.Index));
        if (!busy && lastDrawn == 1 && lastStep == Step && lastTrig == triggers.Count) return;
        scene.Show(Step, Math.Max(0, t), triggers.Select(x => (x.Shape, x.Index, Now - x.Start)));
        lastDrawn = busy ? 0 : 1; lastStep = Step; lastTrig = triggers.Count;
    }

    void RunCommands(double t)
    {
        if (t <= stepSeen && stepSeen > 0) return;
        if (t < 1e5) { foreach (var (id, cmd) in scene.Line.Commands(Step, stepSeen, t).ToList()) Command(id, cmd); foreach (var r in scene.Line.Sounds(Step, stepSeen, t).ToList()) PlaySound(r, effectSound); stepSeen = t; }
    }

    // ---- input --------------------------------------------------------------------------------------

    /// <summary>Handles a click. Returns false when nothing under the pointer reacts.</summary>
    public bool Click(Point p)
    {
        if (scene == null || Ended || trStart >= 0) return false;
        var q = ToSlide(p);
        if (Link(q, false) is XElement h) { Follow(h); return true; }
        var v = scene.At(q, x => scene.Line.TriggerSteps(Shp.Id(x.El)) > 0);
        if (v != null && Media0(Shp.Id(v.El)) == null)
        {
            int id = Shp.Id(v.El), n = triggers.Count(t => t.Shape == id);
            if (n >= scene.Line.TriggerSteps(id)) { triggers.RemoveAll(t => t.Shape == id); n = 0; }
            triggers.Add((id, n, Now));
            foreach (var (s, c) in scene.Line.TriggerCommands(id, n, 0, 1e5).ToList()) Command(s, c);
            foreach (var r in scene.Line.TriggerSounds(id, n).Take(1).ToList()) PlaySound(r, effectSound);
            Hook(true); Update();
            return true;
        }
        if (scene.At(q, x => Media0(Shp.Id(x.El)) != null) is ShapeVisual m) { Command(Shp.Id(m.El), "togglePause"); return true; }
        return false;
    }

    public bool Interactive(Point p)
    {
        if (scene == null || Ended || trStart >= 0) return false;
        var q = ToSlide(p);
        return Link(q, false) != null || scene.At(q, x => scene.Line.TriggerSteps(Shp.Id(x.El)) > 0 || Media0(Shp.Id(x.El)) != null) != null;
    }

    XElement hovered;
    public void Hover(Point p)
    {
        if (scene == null || Ended || trStart >= 0) return;
        var h = Link(ToSlide(p), true);
        if (h == hovered) return;
        hovered = h;
        if (h != null) Follow(h);
    }

    XElement Link(Point q, bool hover)
    {
        XElement res = null;
        scene.At(q, v =>
        {
            if (!hover && v.Text != null) { var m = v.Local; if (VisualTreeHelper.GetParent(v) is ContainerVisual) { m.Invert(); res = v.Text.LinkAt(m.Transform(q)); } }
            return (res ??= Shp.NvPr(v.El).El(N.A + (hover ? "hlinkHover" : "hlinkClick"))) != null;
        });
        return res;
    }

    void Follow(XElement h)
    {
        var l = Editor.ReadLink(deck, scene.Slide, h);
        if (l == null) return;
        if (l.Slide != null) { Go(l.Slide, true, false, Slides.IndexOf(l.Slide) is var i && i >= 0 ? i : Index); return; }
        if (l.Url != null) { OpenUrl?.Invoke(l.Url); return; }
        var a = l.Action ?? "";
        if (a.Contains("jump=nextslide")) NextSlide();
        else if (a.Contains("jump=previousslide")) { if (Index > 0) Go(Index - 1); }
        else if (a.Contains("jump=firstslide")) Go(0);
        else if (a.Contains("jump=lastslideviewed")) LastViewed();
        else if (a.Contains("jump=lastslide")) Go(Slides.Count - 1);
        else if (a.Contains("jump=endshow")) Finished?.Invoke();
        else if (a.Contains("customshow?id=")) CustomShow?.Invoke(new string(a.Substring(a.IndexOf("id=", StringComparison.Ordinal) + 3).TakeWhile(char.IsDigit).ToArray()));
        else if (a.StartsWith("ppaction://media", StringComparison.Ordinal) && Shp.NvPr(h.Parent?.Parent?.Parent) is XElement) Command(h.Parent.Int("id"), "togglePause");
    }

    // ---- media ----------------------------------------------------------------------------------------

    Media Media0(int id) => media.FirstOrDefault(m => m.Id == id && m.Slide == scene.Slide);

    public static string Extract(Deck deck, Part slide, XElement shape, out double from, out double to)
    {
        from = to = 0;
        var m = Shp.Media(shape);
        var ext = Shp.AppPr(shape)?.Descendants(N.P14 + "media").FirstOrDefault();
        if (ext?.Element(N.P14 + "trim") is XElement t) { from = t.Num("st") / 1000; to = t.Num("end") / 1000; }
        var part = deck.Pkg.Target(slide, ext.Str(N.R + "embed")) ?? deck.Pkg.Target(slide, m.Str(N.R + "link") ?? m.Str(N.R + "embed"));
        if (part?.Bytes == null)
        {
            var rel = deck.Pkg.Rel(slide, m.Str(N.R + "link"));
            var target = rel.Str("TargetMode") == "External" ? rel.Str("Target") : null;
            // a linked file on another machine is not read: touching it would send the Windows sign-in to that machine
            return target != null && Uri.TryCreate(target, UriKind.Absolute, out var u) && LinkSafety.LocalFile(u) && File.Exists(u.LocalPath) ? u.LocalPath : null;
        }
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), App.Folder, "media");
        Directory.CreateDirectory(dir);
        using var sha = System.Security.Cryptography.SHA256.Create();
        var f = System.IO.Path.Combine(dir, BitConverter.ToString(sha.ComputeHash(part.Bytes), 0, 12).Replace("-", "") + LinkSafety.MediaExt(part.Name));
        if (!File.Exists(f)) File.WriteAllBytes(f, part.Bytes);
        return f;
    }

    void LoadMedia()
    {
        if (!PlayMedia) return;
        foreach (var v in scene.Shapes.ToList())
        {
            if (Shp.Media(v.El) is not XElement e) continue;
            var file = Extract(deck, scene.Slide, v.El, out var from, out var to);
            if (file == null) continue;
            var o = Anims.GetMedia(scene.Slide.Root, v.El);
            var m = new Media { Player = new MediaPlayer { Volume = o.Mute ? 0 : o.Volume, ScrubbingEnabled = true }, Id = Shp.Id(v.El), Slide = scene.Slide, Loop = o.Loop, Keep = o.AcrossSlides, Rewind = o.Rewind, HideStopped = o.HideWhenStopped, From = from, To = to };
            m.Player.Open(new Uri(file));
            m.Player.MediaEnded += (_, _) => Ended1(m);
            media.Add(m);
            if (m.HideStopped) v.Opacity = 0;
            if (o.Start == "auto" && !Animate) Command(m.Id, "play");
        }
    }

    void Ended1(Media m)
    {
        if (m.Loop) { m.Player.Position = TimeSpan.FromSeconds(m.From); m.Player.Play(); return; }
        m.Playing = false; m.Player.Pause();
        if (m.Rewind) m.Player.Position = TimeSpan.FromSeconds(m.From);
        if (m.HideStopped && scene?.Slide == m.Slide && scene.VisualOf(m.Id) is ShapeVisual v) v.Opacity = 0;
        waitFrom = Math.Max(waitFrom, Now);
    }

    void TickMedia() { foreach (var m in media.Where(m => m.Playing && m.To > 0).ToList()) if (m.Player.NaturalDuration.HasTimeSpan && m.Player.Position.TotalSeconds >= m.Player.NaturalDuration.TimeSpan.TotalSeconds - m.To) Ended1(m); }

    void Command(int id, string cmd)
    {
        var m = Media0(id);
        if (m == null || cmd == null) return;
        bool play = cmd.StartsWith("play", StringComparison.Ordinal) || cmd == "resume" || cmd == "togglePause" && !m.Playing;
        if (play)
        {
            if (scene.VisualOf(id) is ShapeVisual v)
            {
                v.Opacity = 1;
                if (m.Video == null && Shp.Media(v.El).Name.LocalName == "videoFile") m.Video = scene.AttachVideo(id, m.Player);
            }
            bool over = m.Player.NaturalDuration.HasTimeSpan && m.Player.Position >= m.Player.NaturalDuration.TimeSpan - TimeSpan.FromSeconds(m.To + .05);
            if (cmd.StartsWith("playFrom", StringComparison.Ordinal) || over || m.Player.Position.TotalSeconds < m.From) m.Player.Position = TimeSpan.FromSeconds(m.From);
            m.Player.Play(); m.Playing = true; Hook(true);
        }
        else if (cmd is "togglePause" or "pause") { m.Player.Pause(); m.Playing = false; }
        else if (cmd is "stop") { m.Player.Stop(); m.Playing = false; if (m.HideStopped && scene.VisualOf(id) is ShapeVisual v) v.Opacity = 0; }
    }

    public void MediaKey(string what)
    {
        var m = media.LastOrDefault(x => x.Slide == scene?.Slide);
        if (m == null) return;
        switch (what)
        {
            case "play": Command(m.Id, "togglePause"); break;
            case "stop": Command(m.Id, "stop"); break;
            case "mute": m.Player.IsMuted = !m.Player.IsMuted; break;
            case "up": m.Player.Volume = Math.Min(1, m.Player.Volume + .1); break;
            case "down": m.Player.Volume = Math.Max(0, m.Player.Volume - .1); break;
            case "fwd": m.Player.Position += TimeSpan.FromSeconds(5); break;
            case "rew": m.Player.Position -= TimeSpan.FromSeconds(5); break;
        }
    }

    void StopMedia(bool all) { foreach (var m in media.Where(m => all || !(m.Keep && m.Playing)).ToList()) { m.Player.Close(); media.Remove(m); } }

    void PlaySound() => PlaySound(tr.Sound, sound);

    /// <summary>Plays a sound the slide refers to (a transition or an effect sound).</summary>
    void PlaySound(string rel, MediaPlayer player)
    {
        if (rel == null || !PlayMedia || deck.Pkg.Target(scene.Slide, rel) is not Part p || p.Bytes == null) return;
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), App.Folder, "media");
        Directory.CreateDirectory(dir);
        var f = System.IO.Path.Combine(dir, "s" + p.Bytes.Length + "-" + System.IO.Path.GetFileNameWithoutExtension(p.Name) + LinkSafety.MediaExt(p.Name));
        if (!File.Exists(f)) File.WriteAllBytes(f, p.Bytes);
        player.Open(new Uri(f)); player.Play();
    }

    public void Dispose() { Hook(false); StopMedia(true); sound.Close(); effectSound.Close(); }
}
