using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>One slide as a visual tree whose animated parts can be put into any moment.</summary>
sealed class Scene
{
    public readonly Deck Deck;
    public readonly Part Slide;
    public readonly ContainerVisual Visual = new();
    public readonly Timeline Line;
    readonly Renderer r;
    readonly Dictionary<int, ShapeVisual> shapes = new();
    readonly Dictionary<int, ContainerVisual> holders = new();
    readonly Dictionary<int, string> tinted = new();
    public IEnumerable<ShapeVisual> Shapes => order;
    readonly List<ShapeVisual> order = new();
    public Dictionary<AnimKey, AnimState> State = new();

    public Scene(Deck deck, Part slide, bool animate = true)
    {
        Deck = deck; Slide = slide;
        r = new Renderer(deck, slide, new RenderOptions { SplitParagraphs = animate && slide.Root.Element(N.P + "timing") != null });
        Visual.Clip = new RectangleGeometry(new Rect(deck.Size));
        Visual.Children.Add(r.Background());
        foreach (var v in r.MasterShapes()) Visual.Children.Add(v);
        foreach (var v in r.Shapes())
        {
            var h = new ContainerVisual();
            h.Children.Add(v);
            bool silent = animate && Shp.Media(v.El) is XElement m && m.Name.LocalName != "videoFile" && Anims.GetMedia(slide.Root, v.El).HideWhenStopped;
            if (!silent) Visual.Children.Add(h);
            int id = Shp.Id(v.El);
            shapes[id] = v; holders[id] = h; order.Add(v);
        }
        Line = new Timeline(animate ? slide.Root : new XElement(N.P + "sld"), deck.Size, Bounds, e => r.Ctx.Clr(e));
        Show(0, 0);
    }

    public XElement Find(int id) => shapes.TryGetValue(id, out var v) ? v.El : null;
    public ShapeVisual VisualOf(int id) => shapes.TryGetValue(id, out var v) ? v : null;

    Rect Bounds(AnimKey k)
    {
        if (!shapes.TryGetValue(k.Shape, out var v)) return new Rect(0, 0, 1, 1);
        if (k.Para >= 0 && v.Text != null && k.Para < v.Text.ParaCount) { var b = v.Text.ParaBounds(k.Para); if (!b.IsEmpty && b.Width > 0) return Rect.Transform(b, v.Local); }
        return Shp.SlideBounds(v.El, r.Ctx);
    }

    public void Show(int step, double time, IEnumerable<(int Shape, int Index, double Time)> triggers = null)
    {
        State = Line.At(step, time, triggers);
        foreach (var kv in State) Apply(kv.Key, kv.Value);
    }

    void Apply(AnimKey k, AnimState s)
    {
        if (!shapes.TryGetValue(k.Shape, out var v)) return;
        var holder = holders[k.Shape];
        if (s.Fill != null || s.Line != null || s.Font != null || tinted.ContainsKey(k.Shape)) v = Tint(k, s, v, holder);
        if (k.Para < 0 && !k.Bg) { Put(holder, s, Bounds(k), Matrix.Identity); return; }
        if (k.Bg)
        {
            // everything except the text
            foreach (Visual c in v.Children) if (c is ContainerVisual cv && !Holds(cv, v)) cv.Opacity = s.Visible ? s.Opacity : 0;
            return;
        }
        if (v.Paras == null || k.Para >= v.Paras.Count) return;
        var d = v.Paras[k.Para];
        var m = v.Local;
        Put(d, s, Bounds(k), m);
    }

    static bool Holds(ContainerVisual c, ShapeVisual v) => v.Paras?.Count > 0 && c.Children.Count > 0 && VisualTreeHelper.GetParent(v.Paras[0]) == c;

    static void Put(ContainerVisual d, AnimState s, Rect b, Matrix toSlide)
    {
        d.Opacity = s.Visible ? s.Opacity : 0;
        if (!s.Visible) { d.Clip = null; return; }
        double cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
        var a = Matrix.Identity;
        if (s.SX != 1 || s.SY != 1) a.ScaleAt(Math.Abs(s.SX) < 1e-4 ? 1e-4 : s.SX, Math.Abs(s.SY) < 1e-4 ? 1e-4 : s.SY, cx, cy);
        if (s.Rot != 0) a.RotateAt(s.Rot, cx, cy);
        a.Translate(s.X, s.Y);
        var inv = toSlide;
        bool id = toSlide.IsIdentity;
        if (!id) { if (!toSlide.HasInverse) return; inv.Invert(); a = toSlide * a * inv; }
        d.Transform = a.IsIdentity ? null : new MatrixTransform(a);
        if (s.Clip == null) d.Clip = null;
        else if (id) d.Clip = s.Clip;
        else { var g = new GeometryGroup { Children = { s.Clip }, Transform = new MatrixTransform(inv) }; d.Clip = g; }
    }

    /// <summary>Colour emphasis draws the shape again with the colours of the moment.</summary>
    ShapeVisual Tint(AnimKey k, AnimState s, ShapeVisual v, ContainerVisual holder)
    {
        string key = $"{k.Para}|{s.Fill}|{s.Line}|{s.Font}";
        if (tinted.TryGetValue(k.Shape, out var was) && was == key) return v;
        tinted[k.Shape] = key;
        var c = new XElement(v.El);
        // the copy needs the same part around it for inherited properties
        var sp = Shp.SpPr(c);
        XElement Solid(Color x) => new(N.A + "solidFill", new XElement(N.A + "srgbClr", new XAttribute("val", ColorMath.Hex(x)), x.A < 255 ? new XElement(N.A + "alpha", new XAttribute("val", x.A * 100000 / 255)) : null));
        if (sp != null && s.Fill is Color f && k.Para < 0) X.SetFill(sp, Solid(f), X.SpPrOrder);
        if (sp != null && s.Line is Color l && k.Para < 0) X.SetFill(sp.Child(N.A + "ln", X.SpPrOrder), Solid(l), X.LnOrder);
        if (s.Font is Color t && Shp.TxBody(c) is XElement body)
        {
            var ps = body.Elements(N.A + "p").ToList();
            for (int i = 0; i < ps.Count; i++)
                if (k.Para < 0 || k.Para == i)
                    foreach (var run in ps[i].Elements(N.A + "r")) { var rp = run.Element(N.A + "rPr"); if (rp == null) run.AddFirst(rp = new XElement(N.A + "rPr")); X.SetFill(rp, Solid(t), X.RPrOrder); }
        }
        var n = r.Shape(c);
        if (n == null) return v;
        n.El = v.El;
        holder.Children.Clear(); holder.Children.Add(n);
        order[order.IndexOf(v)] = n;
        shapes[k.Shape] = n;
        return n;
    }

    /// <summary>Draws a playing video over its preview picture.</summary>
    public DrawingVisual AttachVideo(int id, MediaPlayer p)
    {
        var v = shapes[id];
        var d = new DrawingVisual();
        using (var dc = d.RenderOpen()) dc.DrawVideo(p, new Rect(0, 0, v.Box.W, v.Box.H));
        v.Children.Add(d);
        return d;
    }

    /// <summary>The topmost visible shape at a point of the slide.</summary>
    public ShapeVisual At(Point p, Func<ShapeVisual, bool> want)
    {
        for (int i = order.Count - 1; i >= 0; i--)
        {
            var v = order[i];
            if (State.TryGetValue(new AnimKey { Shape = Shp.Id(v.El), Para = -1 }, out var s) && !s.Visible) continue;
            if (Inside(v, p) is ShapeVisual hit && (want(hit) ? hit : want(v) ? v : null) is ShapeVisual r1) return r1;
        }
        return null;
    }

    static ShapeVisual Inside(ShapeVisual v, Point p)
    {
        if (v.Kids != null)
        {
            var m = ((v.Children[0] as ContainerVisual)?.Transform ?? Transform.Identity).Value;
            if (!m.HasInverse) return null;
            m.Invert();
            var q = m.Transform(p);
            for (int i = v.Kids.Count - 1; i >= 0; i--) if (Inside(v.Kids[i], q) is ShapeVisual k) return k;
            return null;
        }
        var l = v.Local;
        if (!l.HasInverse) return null;
        l.Invert();
        return new Rect(-3, -3, v.Box.W + 6, v.Box.H + 6).Contains(l.Transform(p)) ? v : null;
    }

    public BitmapSource Snap(double scale) { var b = Renderer.ToBitmap(Visual, Deck.Size, scale); b.Freeze(); return b; }
}

/// <summary>Moves, scales and blends matching shapes from one slide to the next.</summary>
sealed class Morph
{
    public readonly ContainerVisual Visual = new();
    readonly List<(ContainerVisual Old, ContainerVisual New, Box A, Box B)> pairs = new();
    readonly List<(ContainerVisual V, bool In)> rest = new();
    readonly DrawingVisual newBg;
    readonly List<ShapeVisual> newMaster;

    public Morph(Deck deck, Part from, Part to)
    {
        Renderer a = new(deck, from), b = new(deck, to);
        Visual.Clip = new RectangleGeometry(new Rect(deck.Size));
        Visual.Children.Add(a.Background());
        foreach (var v in a.MasterShapes()) Visual.Children.Add(v);
        newBg = b.Background(); Visual.Children.Add(newBg);
        newMaster = b.MasterShapes().ToList(); foreach (var v in newMaster) Visual.Children.Add(v);
        var old = a.Shapes().ToList(); var now = b.Shapes().ToList();
        static string Text(ShapeVisual v) => Shp.TxBody(v.El) is XElement t ? Txt.Plain(t) : "";
        static bool Forced(ShapeVisual v) => Shp.Name(v.El)?.StartsWith("!!", StringComparison.Ordinal) == true;
        var tests = new Func<ShapeVisual, ShapeVisual, bool>[]
        {
            (x, y) => Forced(x) && Forced(y) && Shp.Name(x.El) == Shp.Name(y.El),
            (x, y) => !Forced(x) && !Forced(y) && Shp.Kind(x.El) == Shp.Kind(y.El) && Shp.Name(x.El) == Shp.Name(y.El) && Text(x) == Text(y),
            (x, y) => !Forced(x) && !Forced(y) && Shp.Kind(x.El) == Shp.Kind(y.El) && Text(x).Length > 0 && Text(x) == Text(y),
            (x, y) => !Forced(x) && !Forced(y) && Shp.Kind(x.El) == Shp.Kind(y.El) && Shp.Id(x.El) == Shp.Id(y.El) && Shp.Name(x.El) == Shp.Name(y.El),
        };
        var match = new Dictionary<ShapeVisual, ShapeVisual>();
        foreach (var t in tests) foreach (var n in now.Where(n => !match.ContainsKey(n)).ToList()) if (old.FirstOrDefault(o => !match.ContainsValue(o) && t(o, n)) is ShapeVisual o) match[n] = o;
        ContainerVisual Wrap(ShapeVisual v) { var c = new ContainerVisual(); c.Children.Add(v); Visual.Children.Add(c); return c; }
        foreach (var o in old.Where(o => !match.ContainsValue(o))) rest.Add((Wrap(o), false));
        foreach (var n in now)
            if (match.TryGetValue(n, out var o)) { var oc = Wrap(o); pairs.Add((oc, Wrap(n), o.Box, n.Box)); }
            else rest.Add((Wrap(n), true));
        At(0);
    }

    static Matrix Map(Box f, Box t)
    {
        var m = Matrix.Identity;
        m.Translate(-f.X - f.W / 2, -f.Y - f.H / 2);
        m.Rotate(-f.Rot);
        m.Scale(f.W > .01 ? Math.Max(t.W, .01) / f.W : 1, f.H > .01 ? Math.Max(t.H, .01) / f.H : 1);
        m.Rotate(t.Rot);
        m.Translate(t.X + t.W / 2, t.Y + t.H / 2);
        return m;
    }

    public void At(double p)
    {
        double e = p < .5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;
        newBg.Opacity = e; foreach (var v in newMaster) v.Opacity = e;
        foreach (var (o, n, a, b) in pairs)
        {
            double d = b.Rot - a.Rot; d -= 360 * Math.Round(d / 360);
            var c = new Box(a.X + (b.X - a.X) * e, a.Y + (b.Y - a.Y) * e, a.W + (b.W - a.W) * e, a.H + (b.H - a.H) * e) { Rot = a.Rot + d * e };
            o.Transform = new MatrixTransform(Map(a, c)); n.Transform = new MatrixTransform(Map(b, c));
            o.Opacity = Math.Min(1, 2 - 2 * p); n.Opacity = Math.Min(1, 2 * p);
        }
        foreach (var (v, into) in rest) v.Opacity = into ? Math.Max(0, 2 * p - 1) : Math.Max(0, 1 - 2 * p);
    }
}
