using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>Visual of one shape. Keeps what hit testing, editing and animation need.</summary>
sealed class ShapeVisual : ContainerVisual
{
    public XElement El;
    public Box Box;
    /// <summary>Local shape space to parent space, including group scaling.</summary>
    public Matrix Local = Matrix.Identity;
    public Geometry Outline;
    public bool Filled;
    public Rect TextFrame;
    public TextLayout Text;
    public TextEnv Env;
    public BodyProps Body;
    public DrawingVisual TextVisual;
    /// <summary>One visual per paragraph when built for a slide show.</summary>
    public List<DrawingVisual> Paras;
    public TableView Table;
    public List<ShapeVisual> Kids;
}

sealed class RenderOptions
{
    /// <summary>Show prompts of empty placeholders.</summary>
    public bool Edit;
    public bool SplitParagraphs;
    public int SlideNumber;
    /// <summary>Shape whose text is drawn by the editor.</summary>
    public XElement SkipText;
    public bool NoPlaceholders;
}

/// <summary>Turns slide XML into WPF visuals. The same code serves editor, thumbnails, show, print and export.</summary>
sealed partial class Renderer
{
    public readonly Deck Deck;
    public readonly Ctx Ctx;
    readonly Part part;
    readonly RenderOptions opt;

    public Renderer(Deck deck, Part part, RenderOptions opt = null)
    {
        Deck = deck; this.part = part; Ctx = new Ctx(deck, part); this.opt = opt ?? new RenderOptions();
        if (this.opt.SlideNumber == 0 && part.Root.Name.LocalName == "sld") this.opt.SlideNumber = deck.Slides.IndexOf(part) + deck.Pres.Root.Int("firstSlideNum", 1);
    }

    // ---- slides ------------------------------------------------------------------

    public ContainerVisual Slide(bool background = true)
    {
        var root = new ContainerVisual();
        if (background) root.Children.Add(Background());
        foreach (var v in MasterShapes()) root.Children.Add(v);
        foreach (var v in Shapes()) root.Children.Add(v);
        return root;
    }

    public DrawingVisual Background()
    {
        var v = new DrawingVisual();
        using var dc = v.RenderOpen();
        var r = new Rect(Deck.Size);
        dc.DrawRectangle(Brushes.White, null, r);
        dc.DrawRectangle(BackgroundBrush(), null, r);
        return v;
    }

    public Brush BackgroundBrush()
    {
        foreach (var p in new[] { part, Ctx.Layout, Ctx.Master })
        {
            var bg = p?.Root.At(N.P + "cSld", N.P + "bg");
            if (bg == null) continue;
            var size = Deck.Size;
            if (bg.Element(N.P + "bgPr") is XElement pr) return Brush(X.FillOf(pr), size.Width, size.Height, null, p) ?? Brushes.White;
            if (bg.Element(N.P + "bgRef") is XElement rf)
            {
                int i = rf.Int("idx");
                var list = Ctx.ThemeElements.At(N.A + "fmtScheme", N.A + (i > 1000 ? "bgFillStyleLst" : "fillStyleLst"));
                var f = list?.Elements().ElementAtOrDefault(i > 1000 ? i - 1001 : i - 1);
                return Brush(f, size.Width, size.Height, Ctx.ClrIn(rf), Ctx.Theme) ?? Brushes.White;
            }
        }
        return Brushes.White;
    }

    public IEnumerable<ShapeVisual> MasterShapes()
    {
        if (!part.Root.Bool("showMasterSp", true)) yield break;
        if (Ctx.Master != null && part.Root.Name.LocalName != "notes" && (Ctx.Layout == null || Ctx.Layout.Root.Bool("showMasterSp", true)))
            foreach (var e in Shp.Children(Shp.Tree(Ctx.Master)).Where(e => Ctx.Ph(Shp.Inner(e)) == null))
                if (Other(Ctx.Master, e) is ShapeVisual v) yield return v;
        if (Ctx.Layout != null)
            foreach (var e in Shp.Children(Shp.Tree(Ctx.Layout)).Where(e => Ctx.Ph(Shp.Inner(e)) == null))
                if (Other(Ctx.Layout, e) is ShapeVisual v) yield return v;
    }

    ShapeVisual Other(Part p, XElement e) => new Renderer(Deck, p, new RenderOptions { SlideNumber = opt.SlideNumber }).Shape(e);

    public IEnumerable<ShapeVisual> Shapes() => Shp.Children(Shp.Tree(part)).Select(Shape).Where(v => v != null);

    // ---- shapes --------------------------------------------------------------------

    public ShapeVisual Shape(XElement wrapper)
    {
        try { return ShapeCore(wrapper, null); }
        catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException or NullReferenceException or NotSupportedException or IOException)
        {
            // a damaged shape must not take the whole slide down
            System.Diagnostics.Debug.WriteLine(ex);
            return new ShapeVisual { El = wrapper, Box = Shp.GetBox(wrapper, Ctx), Outline = Geometry.Empty };
        }
    }

    ShapeVisual ShapeCore(XElement wrapper, XElement groupFill)
    {
        if (Shp.Hidden(wrapper)) return null;
        var e = Shp.Inner(wrapper);
        var box = Shp.GetBox(wrapper, Ctx);
        var v = new ShapeVisual { El = wrapper, Box = box, Local = box.Matrix };
        if (Deck.IsEmptyPlaceholder(e) && (!opt.Edit || opt.NoPlaceholders)) return null;
        switch (e.Name.LocalName)
        {
            case "grpSp":
                v.Kids = new List<ShapeVisual>();
                var inner = new ContainerVisual { Transform = new MatrixTransform(Shp.GroupMatrix(e, Ctx)) };
                var gf = X.FillOf(e.Element(N.P + "grpSpPr"));
                foreach (var c in Shp.Children(e)) if (ShapeCore(c, gf?.Name.LocalName == "grpFill" ? groupFill : gf ?? groupFill) is ShapeVisual k) { inner.Children.Add(k); v.Kids.Add(k); }
                v.Children.Add(inner);
                v.Outline = new RectangleGeometry(new Rect(0, 0, box.W, box.H));
                return v;
            case "graphicFrame": Frame(v, e); break;
            case "pic": case "sp": case "cxnSp": Solid(v, e, groupFill); break;
            default: return null;
        }
        v.Transform = new MatrixTransform(v.Local);
        return v;
    }

    void Solid(ShapeVisual v, XElement e, XElement groupFill)
    {
        var chain = Ctx.Chain(e);
        var b = v.Box;
        var spPr = chain.Select(Shp.SpPr).FirstOrDefault(s => s.El(N.A + "prstGeom") != null || s.El(N.A + "custGeom") != null) ?? Shp.SpPr(e);
        var g = ShapeGeo.Build(spPr, Math.Max(0, b.W), Math.Max(0, b.H));
        var style = e.Elements().FirstOrDefault(x => x.Name.LocalName == "style") ?? chain.Skip(1).Select(c => c.Element(N.P + "style")).FirstOrDefault(s => s != null);

        // fill
        Brush fill = null;
        bool pic = e.Name.LocalName == "pic";
        if (pic) fill = Brush(e.Element(N.P + "blipFill") ?? e.Elements().FirstOrDefault(x => x.Name.LocalName == "blipFill"), b.W, b.H, null, part);
        else
        {
            var src = chain.FirstOrDefault(c => X.FillOf(Shp.SpPr(c)) != null);
            if (src != null) { var f = X.FillOf(Shp.SpPr(src)); fill = Brush(f.Name.LocalName == "grpFill" ? groupFill : f, b.W, b.H, null, src == e ? part : src.Document == Ctx.Layout?.Root.Document ? Ctx.Layout : Ctx.Master); }
            else if (style.El(N.A + "fillRef") is XElement fr && fr.Int("idx") > 0)
                fill = Brush(Ctx.ThemeElements.At(N.A + "fmtScheme", N.A + "fillStyleLst")?.Elements().ElementAtOrDefault(fr.Int("idx") - 1), b.W, b.H, Ctx.ClrIn(fr), Ctx.Theme);
        }
        var pen = Pen(Merge(chain.Select(c => Shp.SpPr(c).El(N.A + "ln")).Where(x => x != null).ToList(), style), b.W, b.H, out var ln);

        var shape = new DrawingVisual();
        if (b.FlipH || b.FlipV) shape.Transform = new ScaleTransform(b.FlipH ? -1 : 1, b.FlipV ? -1 : 1, b.W / 2, b.H / 2);
        bool flipImage = pic && (b.FlipH || b.FlipV);
        _ = flipImage;
        using (var dc = shape.RenderOpen())
        {
            foreach (var p in g.Paths)
            {
                var f = p.Fill == PathFill.None ? null : Shade(fill, p.Fill);
                DrawPath(dc, p.Geo, f, p.Stroke ? pen : null, ln);
            }
            Sketch3D(dc, Shp.SpPr(e), g, b);
        }
        var all = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var p in g.Paths) all.Children.Add(p.Geo);
        Geometry o = all;
        if (b.FlipH || b.FlipV) o = new GeometryGroup { Children = { all }, Transform = new ScaleTransform(b.FlipH ? -1 : 1, b.FlipV ? -1 : 1, b.W / 2, b.H / 2) };
        v.Outline = o;
        v.Filled = fill != null && e.Name.LocalName != "cxnSp";

        // text
        var tf = g.Text;
        if (b.FlipH) tf = new Rect(Math.Max(0, b.W - tf.Right), tf.Y, tf.Width, tf.Height);
        if (b.FlipV) tf = new Rect(tf.X, Math.Max(0, b.H - tf.Bottom), tf.Width, tf.Height);
        v.TextFrame = tf;
        ContainerVisual textRoot = null;
        if (Shp.TxBody(e) is XElement tx)
        {
            textRoot = new ContainerVisual();
            BuildText(v, e, tx, chain, style, textRoot);
            if (b.FlipV) textRoot.Transform = new RotateTransform(180, tf.X + tf.Width / 2, tf.Y + tf.Height / 2);
        }

        var eff = chain.Select(c => Shp.SpPr(c).El(N.A + "effectLst")).FirstOrDefault(x => x != null);
        Color? ph = null;
        if (eff == null && style.El(N.A + "effectRef") is XElement er && er.Int("idx") > 0)
        {
            eff = Ctx.ThemeElements.At(N.A + "fmtScheme", N.A + "effectStyleLst")?.Elements().ElementAtOrDefault(er.Int("idx") - 1).El(N.A + "effectLst");
            ph = Ctx.ClrIn(er);
        }
        Visual main = shape;
        if (eff?.HasElements == true) main = Effects(v, shape, eff, ph, o, v.Filled ? null : textRoot, b);
        v.Children.Add(main);
        if (textRoot != null && VisualTreeHelper.GetParent(textRoot) == null) v.Children.Add(textRoot);
        if (pic && Shp.Media(e) is XElement media && opt.Edit) MediaBadge(v, media, b);
    }

    static void MediaBadge(ShapeVisual v, XElement media, Box b)
    {
        if (media.Name.LocalName is "audioFile" or "wavAudioFile") return;
        var d = new DrawingVisual();
        using (var dc = d.RenderOpen())
        {
            double r = Math.Min(28, Math.Min(b.W, b.H) / 4), x = b.W / 2, y = b.H / 2;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(170, 20, 20, 20)), null, new Point(x, y), r, r);
            var t = new StreamGeometry();
            using (var c = t.Open()) { c.BeginFigure(new Point(x - r * .3, y - r * .45), true, true); c.LineTo(new Point(x + r * .5, y), true, false); c.LineTo(new Point(x - r * .3, y + r * .45), true, false); }
            dc.DrawGeometry(Brushes.White, null, t);
        }
        v.Children.Add(d);
    }

    void BuildText(ShapeVisual v, XElement e, XElement tx, List<XElement> chain, XElement style, ContainerVisual root)
    {
        v.Env = new TextEnv(Ctx, Ctx.TextStyles(e, chain), style.El(N.A + "fontRef"));
        v.Body = BodyProps.From(chain.Select(c => Shp.TxBody(c).El(N.A + "bodyPr")).Reverse());
        bool empty = Deck.IsEmptyPlaceholder(e);
        var content = tx;
        if (empty && opt.Edit && opt.SkipText != v.El) content = Prompt(e, chain);
        if (v.Body.Vert is "horz" && Ctx.Ph(e).Str("orient") == "vert") v.Body.Vert = "eaVert";
        v.Text = new TextLayout(v.Env, content, v.Body, v.TextFrame, opt.SlideNumber, f => Brush(f, Math.Max(1, v.Box.W), Math.Max(1, v.Box.H), null, part), PictureOf);
        if (opt.SkipText == v.El) return;
        bool warp = v.Body.Warp != null && !(empty && opt.Edit);
        if (opt.SplitParagraphs && !warp)
        {
            v.Paras = new List<DrawingVisual>();
            for (int i = 0; i < v.Text.ParaCount; i++)
            {
                var d = new DrawingVisual();
                using (var dc = d.RenderOpen()) v.Text.Draw(dc, i);
                v.Paras.Add(d); root.Children.Add(d);
            }
        }
        else
        {
            var d = new DrawingVisual();
            using (var dc = d.RenderOpen())
            {
                if (empty && opt.Edit)
                {
                    dc.PushOpacity(.5); v.Text.Draw(dc); dc.Pop();
                }
                else if (warp) v.Text.DrawWarped(dc, v.TextFrame);
                else v.Text.Draw(dc);
            }
            v.TextVisual = d; root.Children.Add(d);
        }
        // text effects apply to the whole body
        var te = tx.Descendants(N.A + "effectLst").FirstOrDefault(x => x.Parent.Name == N.A + "rPr" && x.HasElements);
        if (te?.Element(N.A + "outerShdw") is XElement sh) root.Effect = Shadow(sh, null, 0);
        else if (te?.Element(N.A + "glow") is XElement gl) root.Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = Math.Max(1, gl.Px("rad") * 1.5), Color = Opaque(Ctx.ClrIn(gl) ?? Colors.Gold), Opacity = 1 };
    }

    static Color Opaque(Color c) { c.A = 255; return c; }

    static readonly Dictionary<string, string> Prompts = new() { ["title"] = "タイトルを入力", ["ctrTitle"] = "タイトルを入力", ["subTitle"] = "サブタイトルを入力", ["pic"] = "クリックして図を追加", ["chart"] = "クリックしてグラフを追加", ["tbl"] = "クリックして表を追加", ["media"] = "クリックしてメディアを追加", ["dgm"] = "クリックして図表を追加", ["obj"] = "テキストを入力、または下のアイコンから挿入" };

    static XElement Prompt(XElement e, List<XElement> chain)
    {
        var lay = chain.Skip(1).FirstOrDefault();
        var t = Ctx.PhType(e);
        string s = lay != null && Ctx.Ph(lay).Bool("hasCustomPrompt") ? Txt.Plain(Shp.TxBody(lay)) : L.T(Prompts.TryGetValue(t ?? "", out var p) ? p : "テキストを入力");
        return new XElement(N.P + "txBody", new XElement(N.A + "bodyPr"), s.Split('\n').Select(Txt.Para));
    }

    // ---- lines -----------------------------------------------------------------------

    /// <summary>Combines local line settings with those of the style reference.</summary>
    XElement Merge(List<XElement> local, XElement style)
    {
        var r = new XElement(N.A + "ln");
        var srcs = new List<XElement>();
        XElement phHost = null;
        if (style.El(N.A + "lnRef") is XElement lr && lr.Int("idx") > 0)
        {
            var t = Ctx.ThemeElements.At(N.A + "fmtScheme", N.A + "lnStyleLst")?.Elements().ElementAtOrDefault(lr.Int("idx") - 1);
            if (t != null) { srcs.Add(t); phHost = lr; }
        }
        local.Reverse();
        srcs.AddRange(local);
        foreach (var s in srcs)
        {
            foreach (var a in s.Attributes()) r.SetAttributeValue(a.Name, a.Value);
            foreach (var c in s.Elements())
            {
                if (Array.IndexOf(X.Fills, c.Name.LocalName) >= 0) X.FillOf(r)?.Remove();
                else if (c.Name.LocalName is "prstDash" or "custDash") r.Elements().Where(x => x.Name.LocalName is "prstDash" or "custDash").Remove();
                else if (c.Name.LocalName is "round" or "bevel" or "miter") r.Elements().Where(x => x.Name.LocalName is "round" or "bevel" or "miter").Remove();
                else r.Element(c.Name)?.Remove();
                r.Add(new XElement(c));
            }
        }
        if (phHost != null && Ctx.ClrIn(phHost) is Color ph)
            foreach (var c in r.Descendants(N.A + "schemeClr").Where(x => x.Str("val") == "phClr").ToList())
                c.ReplaceWith(new XElement(N.A + "srgbClr", new XAttribute("val", ColorMath.Hex(ph)), ph.A < 255 ? new XElement(N.A + "alpha", new XAttribute("val", (int)(ph.A / 255.0 * 1e5))) : null, c.Elements()));
        return X.FillOf(r) == null && srcs.Count == 0 ? null : r;
    }

    public static readonly Dictionary<string, double[]> Dashes = new()
    {
        ["dot"] = new double[] { 1, 3 },
        ["sysDot"] = new double[] { 1, 1 },
        ["dash"] = new double[] { 4, 3 },
        ["sysDash"] = new double[] { 3, 1 },
        ["lgDash"] = new double[] { 8, 3 },
        ["dashDot"] = new double[] { 4, 3, 1, 3 },
        ["sysDashDot"] = new double[] { 3, 1, 1, 1 },
        ["lgDashDot"] = new double[] { 8, 3, 1, 3 },
        ["lgDashDotDot"] = new double[] { 8, 3, 1, 3, 1, 3 },
        ["sysDashDotDot"] = new double[] { 3, 1, 1, 1, 1, 1 },
    };

    public Pen Pen(XElement ln, double w, double h, out XElement used)
    {
        used = ln;
        var f = X.FillOf(ln);
        if (f == null || f.Name.LocalName == "noFill") return null;
        var b = Brush(f, w, h, null, part);
        if (b == null) return null;
        var p = new Pen(b, Math.Max(.35, ln.Px("w", 1)));
        var cap = ln.Str("cap") switch { "rnd" => PenLineCap.Round, "sq" => PenLineCap.Square, _ => PenLineCap.Flat };
        p.StartLineCap = p.EndLineCap = p.DashCap = cap;
        p.LineJoin = ln.Element(N.A + "miter") != null ? PenLineJoin.Miter : ln.Element(N.A + "bevel") != null ? PenLineJoin.Bevel : PenLineJoin.Round;
        p.MiterLimit = 8;
        if (Dashes.TryGetValue(ln.Element(N.A + "prstDash").Str("val") ?? "", out var d)) p.DashStyle = new DashStyle(cap == PenLineCap.Flat ? d : d.Select((v, i) => i % 2 == 0 ? Math.Max(0, v - 1) : v + 1), 0);
        return p;
    }

    void DrawPath(DrawingContext dc, Geometry geo, Brush fill, Pen pen, XElement ln)
    {
        string head = pen == null ? null : ln.El(N.A + "headEnd").Str("type"), tail = pen == null ? null : ln.El(N.A + "tailEnd").Str("type");
        if (head == "none") head = null;
        if (tail == "none") tail = null;
        bool ends = (head != null || tail != null) && geo is PathGeometry pg0 && pg0.Figures.Count > 0 && !pg0.Figures[0].IsClosed;
        var cmpd = pen == null ? null : ln.Str("cmpd");
        if (!ends)
        {
            if (cmpd is "dbl" or "thickThin" or "thinThick" or "tri" && pen.Thickness >= 2)
            {
                // compound lines: the gap is cut out by widening the path
                dc.DrawGeometry(fill, null, geo);
                var outer = geo.GetWidenedPathGeometry(pen);
                var gap = pen.Clone(); gap.Thickness = pen.Thickness / 3;
                dc.DrawGeometry(pen.Brush, null, Geometry.Combine(outer, geo.GetWidenedPathGeometry(gap), GeometryCombineMode.Exclude, null));
                return;
            }
            dc.DrawGeometry(fill, pen, geo);
            return;
        }
        dc.DrawGeometry(fill, null, geo);
        // WPF drops figures without a fill when it flattens, so a filled copy is used
        var copy = ((PathGeometry)geo).Figures[0].Clone(); copy.IsFilled = true;
        var flat = copy.GetFlattenedPathFigure(.1, ToleranceType.Absolute);
        var pts = new List<Point> { flat.StartPoint };
        foreach (var s in flat.Segments) { if (s is PolyLineSegment ps) pts.AddRange(ps.Points); else if (s is LineSegment ls) pts.Add(ls.Point); }
        double t = Math.Max(pen.Thickness, 2);
        Geometry h1 = head == null ? null : End(pts, head, ln.Element(N.A + "headEnd"), t), h2 = null;
        pts.Reverse();
        if (tail != null) h2 = End(pts, tail, ln.Element(N.A + "tailEnd"), t);
        var line = new StreamGeometry();
        using (var c = line.Open()) { c.BeginFigure(pts[0], false, false); c.PolyLineTo(pts.Skip(1).ToList(), true, true); }
        dc.DrawGeometry(null, pen, line);
        var solid = new Pen(pen.Brush, pen.Thickness) { LineJoin = PenLineJoin.Miter };
        if (h1 != null) dc.DrawGeometry(head == "arrow" ? null : pen.Brush, head == "arrow" ? solid : null, h1);
        if (h2 != null) dc.DrawGeometry(tail == "arrow" ? null : pen.Brush, tail == "arrow" ? solid : null, h2);
    }

    /// <summary>Builds an arrow head at the first point and shortens the line below it.</summary>
    static Geometry End(List<Point> pts, string type, XElement e, double t)
    {
        static double K(string s) => s switch { "sm" => 2, "lg" => 5, _ => 3 };
        double len = K(e.Str("len")) * t, wid = K(e.Str("w")) * t;
        var tip = pts[0];
        // direction is taken at the base of the head so that curves look right
        Point q = pts.Count > 1 ? pts[1] : tip;
        double acc = 0;
        int cut = 1;
        for (int i = 1; i < pts.Count; i++) { acc += (pts[i] - pts[i - 1]).Length; q = pts[i]; cut = i; if (acc >= len) break; }
        var d = tip - q;
        if (d.Length < 1e-6) return null;
        d.Normalize();
        var n = new Vector(-d.Y, d.X);
        var bas = tip - d * len;
        double keep = type switch { "triangle" => len * .9, "stealth" => len * .6, _ => 0 };
        if (type == "arrow") keep = t * .6;
        if (keep > 0 && acc > keep) { while (pts.Count > 2 && (pts[1] - tip).Length < keep) pts.RemoveAt(1); pts[0] = tip - d * keep; }
        _ = cut;
        var g = new StreamGeometry();
        using (var c = g.Open())
            switch (type)
            {
                case "triangle": c.BeginFigure(tip, true, true); c.PolyLineTo(new[] { bas + n * wid / 2, bas - n * wid / 2 }, true, false); break;
                case "stealth": c.BeginFigure(tip, true, true); c.PolyLineTo(new[] { bas + n * wid / 2, bas + d * len * .4, bas - n * wid / 2 }, true, false); break;
                case "arrow": c.BeginFigure(bas + n * wid / 2, false, false); c.PolyLineTo(new[] { tip - d * t * .5, bas - n * wid / 2 }, true, false); break;
                case "diamond": c.BeginFigure(tip + d * len / 2, true, true); c.PolyLineTo(new[] { tip + n * wid / 2, tip - d * len / 2, tip - n * wid / 2 }, true, false); break;
                default: return new EllipseGeometry(tip, len / 2, wid / 2, new RotateTransform(Math.Atan2(d.Y, d.X) * 180 / Math.PI, tip.X, tip.Y));
            }
        return g;
    }

    // ---- fills ---------------------------------------------------------------------------

    static Brush Shade(Brush b, PathFill f)
    {
        if (b == null || f == PathFill.Norm) return b;
        double k = f switch { PathFill.Darken => .4, PathFill.DarkenLess => .2, PathFill.Lighten => .4, _ => .2 };
        var to = f is PathFill.Darken or PathFill.DarkenLess ? Colors.Black : Colors.White;
        Color Mix(Color c) => ColorMath.Mix(c, Color.FromArgb(c.A, to.R, to.G, to.B), k);
        if (b is SolidColorBrush s) return new SolidColorBrush(Mix(s.Color));
        if (b is GradientBrush g) { var c = g.Clone(); foreach (var st in c.GradientStops) st.Color = Mix(st.Color); return c; }
        return b;
    }

    public Brush Brush(XElement f, double w, double h, Color? ph, Part owner)
    {
        if (f == null) return null;
        switch (f.Name.LocalName)
        {
            case "solidFill": return Ctx.ClrIn(f, ph) is Color c ? new SolidColorBrush(c) : null;
            case "gradFill": return Gradient(f, w, h, ph);
            case "blipFill": return Blip(f, w, h, owner);
            case "pattFill": return Pattern(f, ph);
            default: return null;
        }
    }

    Brush Gradient(XElement f, double w, double h, Color? ph)
    {
        var stops = new GradientStopCollection();
        foreach (var s in f.Element(N.A + "gsLst")?.Elements(N.A + "gs").OrderBy(x => x.Num("pos")) ?? Enumerable.Empty<XElement>())
            stops.Add(new GradientStop(Ctx.ClrIn(s, ph) ?? Colors.Transparent, s.Num("pos") / 1e5));
        if (stops.Count == 0) return null;
        if (stops.Count == 1) return new SolidColorBrush(stops[0].Color);
        if (f.Element(N.A + "path") is XElement path)
        {
            var r = path.Element(N.A + "fillToRect");
            double l = r.Num("l") / 1e5, t = r.Num("t") / 1e5, rr = r.Num("r") / 1e5, b = r.Num("b") / 1e5;
            var ct = new Point((l + 1 - rr) / 2, (t + 1 - b) / 2);
            double far = Math.Max(ct.X, 1 - ct.X), farY = Math.Max(ct.Y, 1 - ct.Y), k = path.Str("path") == "circle" ? 1.414 : 1.1;
            return new RadialGradientBrush(stops) { Center = ct, GradientOrigin = ct, RadiusX = far * k, RadiusY = farY * k };
        }
        double a = f.Element(N.A + "lin").Num("ang") / 60000 * Math.PI / 180;
        w = Math.Max(1, w); h = Math.Max(1, h);
        if (f.Element(N.A + "lin").Bool("scaled")) a = Math.Atan2(Math.Sin(a) * h, Math.Cos(a) * w);
        double len = (Math.Abs(w * Math.Cos(a)) + Math.Abs(h * Math.Sin(a))) / 2;
        return new LinearGradientBrush(stops) { StartPoint = new Point(.5 - Math.Cos(a) * len / w, .5 - Math.Sin(a) * len / h), EndPoint = new Point(.5 + Math.Cos(a) * len / w, .5 + Math.Sin(a) * len / h) };
    }

    public static readonly string[] Patterns = { "pct5", "pct10", "pct20", "pct25", "pct30", "pct40", "pct50", "pct60", "pct75", "pct90", "ltHorz", "ltVert", "ltUpDiag", "ltDnDiag", "dkHorz", "dkVert", "dkUpDiag", "dkDnDiag", "wdUpDiag", "wdDnDiag", "horz", "vert", "upDiag", "dnDiag", "dashHorz", "dashVert", "dashUpDiag", "dashDnDiag", "smGrid", "lgGrid", "dotGrid", "cross", "diagCross", "smCheck", "lgCheck", "horzBrick", "diagBrick", "weave", "plaid", "trellis", "zigZag", "wave", "sphere", "shingle", "divot", "smConfetti", "lgConfetti", "solidDmnd", "openDmnd", "dotDmnd", "narHorz", "narVert" };

    Brush Pattern(XElement f, Color? ph)
    {
        Color fg = Ctx.ClrIn(f.Element(N.A + "fgClr"), ph) ?? Colors.Black, bg = Ctx.ClrIn(f.Element(N.A + "bgClr"), ph) ?? Colors.White;
        return PatternBrush(f.Str("prst") ?? "pct50", fg, bg);
    }

    public static Brush PatternBrush(string k, Color fg, Color bg)
    {
        const double S = 8;
        var dg = new DrawingGroup();
        using (var dc = dg.Open())
        {
            var b = new SolidColorBrush(fg);
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, S, S)));
            dc.DrawRectangle(new SolidColorBrush(bg), null, new Rect(0, 0, S, S));
            double th = k.StartsWith("dk", StringComparison.Ordinal) ? 2 : k.StartsWith("wd", StringComparison.Ordinal) ? 3 : 1, step = k.StartsWith("lt", StringComparison.Ordinal) || k.StartsWith("dk", StringComparison.Ordinal) ? 4 : k.StartsWith("nar", StringComparison.Ordinal) ? 2 : 8;
            var pen = new Pen(b, th);
            if (k.StartsWith("dash", StringComparison.Ordinal)) pen.DashStyle = new DashStyle(new double[] { 4, 4 }, 0);
            void Hor(double s) { for (double y = .5; y < S; y += s) dc.DrawLine(pen, new Point(0, y), new Point(S, y)); }
            void Ver(double s) { for (double x = .5; x < S; x += s) dc.DrawLine(pen, new Point(x, 0), new Point(x, S)); }
            void Up(double s) { for (double x = -S; x <= 2 * S; x += s) dc.DrawLine(pen, new Point(x, S + .01), new Point(x + S, 0)); }
            void Dn(double s) { for (double x = -S; x <= 2 * S; x += s) dc.DrawLine(pen, new Point(x, 0), new Point(x + S, S)); }
            if (k.StartsWith("pct", StringComparison.Ordinal) && int.TryParse(k.Substring(3), out var pct))
            {
                int[] order = { 0, 32, 8, 40, 2, 34, 10, 42, 48, 16, 56, 24, 50, 18, 58, 26, 12, 44, 4, 36, 14, 46, 6, 38, 60, 28, 52, 20, 62, 30, 54, 22, 3, 35, 11, 43, 1, 33, 9, 41, 51, 19, 59, 27, 49, 17, 57, 25, 15, 47, 7, 39, 13, 45, 5, 37, 63, 31, 55, 23, 61, 29, 53, 21 };
                for (int i = 0; i < 64; i++) if (order[i] < pct * 64 / 100) dc.DrawRectangle(b, null, new Rect(i % 8, i / 8, 1, 1));
            }
            else if (k.EndsWith("UpDiag", StringComparison.Ordinal) || k == "upDiag") Up(step);
            else if (k.EndsWith("DnDiag", StringComparison.Ordinal) || k == "dnDiag") Dn(step);
            else if (k.EndsWith("orz", StringComparison.Ordinal)) Hor(step);
            else if (k.EndsWith("ert", StringComparison.Ordinal)) Ver(step);
            else if (k is "cross" or "lgGrid" or "plaid") { Hor(8); Ver(8); }
            else if (k is "smGrid") { Hor(4); Ver(4); }
            else if (k is "dotGrid") for (int i = 0; i < 8; i += 2) { dc.DrawRectangle(b, null, new Rect(i, 0, 1, 1)); dc.DrawRectangle(b, null, new Rect(0, i, 1, 1)); }
            else if (k is "diagCross" or "openDmnd" or "trellis" or "weave" or "dotDmnd") { Up(k is "trellis" or "weave" ? 4 : 8); Dn(k is "trellis" or "weave" ? 4 : 8); }
            else if (k is "smCheck") for (int i = 0; i < 16; i++) { if ((i % 4 + i / 4) % 2 == 0) dc.DrawRectangle(b, null, new Rect(i % 4 * 2, i / 4 * 2, 2, 2)); }
            else if (k is "lgCheck") { dc.DrawRectangle(b, null, new Rect(0, 0, 4, 4)); dc.DrawRectangle(b, null, new Rect(4, 4, 4, 4)); }
            else if (k is "horzBrick" or "shingle") { Hor(4); dc.DrawLine(pen, new Point(.5, 0), new Point(.5, 4)); dc.DrawLine(pen, new Point(4.5, 4), new Point(4.5, 8)); }
            else if (k is "diagBrick") { Up(8); dc.DrawLine(pen, new Point(4, 4), new Point(8, 8)); }
            else if (k is "zigZag" or "wave") for (int y = 2; y < 10; y += 4) { dc.DrawLine(pen, new Point(0, y), new Point(4, y - 2)); dc.DrawLine(pen, new Point(4, y - 2), new Point(8, y)); }
            else if (k is "solidDmnd") dc.DrawGeometry(b, null, Geometry.Parse("M4,0 L8,4 4,8 0,4Z"));
            else if (k is "sphere") { dc.DrawEllipse(b, null, new Point(2, 2), 1.8, 1.8); dc.DrawEllipse(b, null, new Point(6, 6), 1.8, 1.8); }
            else foreach (var (x, y) in new[] { (0, 1), (3, 0), (6, 2), (1, 4), (4, 5), (7, 6), (2, 7) }) dc.DrawRectangle(b, null, new Rect(x, y, k.StartsWith("lg", StringComparison.Ordinal) ? 2 : 1, k.StartsWith("lg", StringComparison.Ordinal) ? 2 : 1));
        }
        return new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, S, S), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, S, S), ViewboxUnits = BrushMappingMode.Absolute };
    }

    Brush Blip(XElement f, double w, double h, Part owner)
    {
        var blip = f.Element(N.A + "blip");
        var img = ImageStore.Get(Deck.Pkg.Target(owner ?? part, blip.Str(N.R + "embed")), blip, Ctx);
        if (img == null) return new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE));
        var b = new ImageBrush(img) { Stretch = Stretch.Fill };
        var src = f.Element(N.A + "srcRect");
        if (src != null)
        {
            double l = src.Num("l") / 1e5, t = src.Num("t") / 1e5, r = src.Num("r") / 1e5, bt = src.Num("b") / 1e5;
            b.Viewbox = new Rect(l, t, Math.Max(.0001, 1 - l - r), Math.Max(.0001, 1 - t - bt));
        }
        if (f.Element(N.A + "tile") is XElement tile)
        {
            double tw = img.Width * tile.Num("sx", 1e5) / 1e5, th = img.Height * tile.Num("sy", 1e5) / 1e5;
            b.TileMode = tile.Str("flip") switch { "x" => TileMode.FlipX, "y" => TileMode.FlipY, "xy" => TileMode.FlipXY, _ => TileMode.Tile };
            b.ViewportUnits = BrushMappingMode.Absolute;
            b.Viewport = new Rect(tile.Px("tx"), tile.Px("ty"), Math.Max(1, tw), Math.Max(1, th));
        }
        else if (f.At(N.A + "stretch", N.A + "fillRect") is XElement fr && fr.HasAttributes)
        {
            double l = fr.Num("l") / 1e5, t = fr.Num("t") / 1e5;
            b.Viewport = new Rect(l, t, Math.Max(.0001, 1 - l - fr.Num("r") / 1e5), Math.Max(.0001, 1 - t - fr.Num("b") / 1e5));
        }
        if (blip.Element(N.A + "alphaModFix") is XElement am) b.Opacity = am.Num("amt", 1e5) / 1e5;
        RenderOptionsHigh(b);
        return b;
    }

    static void RenderOptionsHigh(DependencyObject o) => System.Windows.Media.RenderOptions.SetBitmapScalingMode(o, BitmapScalingMode.HighQuality);

    ImageSource PictureOf(XElement blip) => ImageStore.Get(Deck.Pkg.Target(part, blip.Str(N.R + "embed")), blip, Ctx);

    // ---- effects ------------------------------------------------------------------------------

    DropShadowEffect Shadow(XElement s, Color? ph, double rot)
    {
        var c = Ctx.ClrIn(s, ph) ?? Color.FromArgb(128, 0, 0, 0);
        double dir = s.Num("dir") / 60000 - (s.Bool("rotWithShape", true) ? 0 : rot);
        return new DropShadowEffect { BlurRadius = s.Px("blurRad"), ShadowDepth = s.Px("dist"), Direction = (360 - dir % 360 + 360) % 360, Color = Opaque(c), Opacity = c.A / 255.0 };
    }

    ContainerVisual Effects(ShapeVisual v, DrawingVisual shape, XElement eff, Color? ph, Geometry outline, ContainerVisual text, Box b)
    {
        var body = new ContainerVisual();
        if (eff.Element(N.A + "glow") is XElement gl && gl.Px("rad") > 0)
        {
            var d = new DrawingVisual { Effect = new BlurEffect { Radius = gl.Px("rad") } };
            var c = Ctx.ClrIn(gl, ph) ?? Colors.Gold;
            using (var dc = d.RenderOpen()) dc.DrawGeometry(v.Filled ? new SolidColorBrush(c) : null, new Pen(new SolidColorBrush(c), gl.Px("rad") * 1.4) { LineJoin = PenLineJoin.Round }, outline);
            body.Children.Add(d);
        }
        var core = new ContainerVisual();
        core.Children.Add(shape);
        if (text != null) core.Children.Add(text);
        if (eff.Element(N.A + "innerShdw") is XElement ins)
        {
            var c = Ctx.ClrIn(ins, ph) ?? Colors.Black;
            double blur = Math.Max(1, ins.Px("blurRad")), dist = ins.Px("dist"), dir = ins.Num("dir") / 60000 * Math.PI / 180;
            var clip = new ContainerVisual { Clip = outline };
            var d = new DrawingVisual { Effect = new BlurEffect { Radius = blur } };
            var big = new RectangleGeometry(new Rect(-200, -200, b.W + 400, b.H + 400));
            var hole = outline.Clone();
            hole.Transform = new MatrixTransform(new Matrix(1, 0, 0, 1, Math.Cos(dir) * dist, Math.Sin(dir) * dist));
            using (var dc = d.RenderOpen()) dc.DrawGeometry(new SolidColorBrush(c), null, Geometry.Combine(big, hole, GeometryCombineMode.Exclude, null));
            clip.Children.Add(d); core.Children.Add(clip);
        }
        if (eff.Element(N.A + "softEdge") is XElement se && se.Px("rad") > 0)
        {
            double r = Math.Min(se.Px("rad"), Math.Min(b.W, b.H) / 2);
            var m = new DrawingVisual { Effect = new BlurEffect { Radius = r } };
            using (var dc = m.RenderOpen())
            {
                var inner = Geometry.Combine(outline, outline.GetWidenedPathGeometry(new Pen(Brushes.Black, r * 1.6)), GeometryCombineMode.Exclude, null);
                dc.DrawGeometry(Brushes.Black, null, inner);
            }
            var host = new ContainerVisual(); host.Children.Add(m);
            var full = new DrawingVisual();
            using (var dc = full.RenderOpen()) dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, b.W, b.H));
            host.Children.Insert(0, full);
            core.OpacityMask = new VisualBrush(host) { Viewbox = new Rect(0, 0, b.W, b.H), ViewboxUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, b.W, b.H), ViewportUnits = BrushMappingMode.Absolute };
        }
        if (eff.Element(N.A + "blur") is XElement bl) core.Effect = new BlurEffect { Radius = bl.Px("rad") };
        Visual top = core;
        if (eff.Element(N.A + "outerShdw") is XElement sh)
        {
            var host = new ContainerVisual { Effect = Shadow(sh, ph, b.Rot) };
            host.Children.Add(core); top = host;
        }
        if (eff.Element(N.A + "reflection") is XElement rf)
        {
            double len = rf.Num("endPos", 1e5) / 1e5, st = rf.Num("stA", 1e5) / 1e5, dist = rf.Px("dist");
            var copy = new DrawingVisual();
            var vb = new VisualBrush(core) { Viewbox = new Rect(0, 0, Math.Max(1, b.W), Math.Max(1, b.H)), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill, RelativeTransform = new ScaleTransform(1, -1, .5, .5) };
            using (var dc = copy.RenderOpen())
            {
                dc.PushOpacityMask(new LinearGradientBrush(Color.FromArgb(ColorMath.B(st), 0, 0, 0), Color.FromArgb(ColorMath.B(rf.Num("endA") / 1e5), 0, 0, 0), 90) { EndPoint = new Point(0, Math.Max(.01, len)) });
                dc.DrawRectangle(vb, null, new Rect(0, b.H + dist, Math.Max(1, b.W), Math.Max(1, b.H)));
                dc.Pop();
            }
            if (rf.Px("blurRad") > 0) copy.Effect = new BlurEffect { Radius = rf.Px("blurRad") };
            body.Children.Add(copy);
        }
        body.Children.Add(top);
        return body;
    }

    /// <summary>Light and shade along the edge for shapes with a bevel.</summary>
    static void Sketch3D(DrawingContext dc, XElement spPr, G g, Box b)
    {
        var bev = spPr.El(N.A + "sp3d").El(N.A + "bevelT");
        if (bev == null) return;
        double w = Math.Min(bev.Px("w", 8), Math.Min(b.W, b.H) / 3);
        var brush = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Color.FromArgb(150, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0, 128, 128, 128), .5), new GradientStop(Color.FromArgb(110, 0, 0, 0), 1) }, new Point(0, 0), new Point(1, 1));
        foreach (var p in g.Paths.Where(p => p.Fill != PathFill.None))
        {
            dc.PushClip(p.Geo);
            for (int i = 3; i >= 1; i--) { dc.PushOpacity(.45); dc.DrawGeometry(null, new Pen(brush, w * 2 * i / 3), p.Geo); dc.Pop(); }
            dc.Pop();
        }
    }

    // ---- graphic frames --------------------------------------------------------------------------

    void Frame(ShapeVisual v, XElement e)
    {
        var b = v.Box;
        v.Outline = new RectangleGeometry(new Rect(0, 0, b.W, b.H));
        v.Filled = true;
        if (Shp.Table(e) is XElement tbl)
        {
            v.Table = new TableView(this, part, tbl, opt);
            v.Box.W = v.Table.Width; v.Box.H = v.Table.Height;
            v.Outline = new RectangleGeometry(new Rect(0, 0, v.Table.Width, v.Table.Height));
            v.Children.Add(v.Table.Visual);
            return;
        }
        var d = new DrawingVisual();
        if (Deck.Pkg.Target(part, Shp.ChartRel(e)) is Part cp)
        {
            using (var dc = d.RenderOpen()) new ChartRenderer(this, cp).Draw(dc, new Size(Math.Max(1, b.W), Math.Max(1, b.H)));
            v.Children.Add(d);
            return;
        }
        if (DiagramDrawing(e) is Part dp)
        {
            // SmartArt carries a ready made drawing; its shapes use another namespace only
            var tree = dp.Root.Element(N.DSP + "spTree");
            var host = new ContainerVisual();
            foreach (var s in Diagram.ToShapes(tree)) if (ShapeCore(s, null) is ShapeVisual k) host.Children.Add(k);
            v.Children.Add(host);
            return;
        }
        var pic = e.Descendants(N.P + "pic").FirstOrDefault();
        if (pic != null && pic.Element(N.P + "blipFill") is XElement bf && Brush(bf, b.W, b.H, null, part) is Brush pb)
        {
            using (var dc = d.RenderOpen()) dc.DrawRectangle(pb, null, new Rect(0, 0, b.W, b.H));
            v.Children.Add(d);
            return;
        }
        using (var dc = d.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF4)), new Pen(Brushes.Silver, 1), new Rect(0, 0, b.W, b.H));
            var t = new FormattedText("このオブジェクトは表示できません（ファイルには保持されます）", X.Inv, FlowDirection.LeftToRight, Fonts2.Face("Yu Gothic UI", false, false), 14, Brushes.Gray, 1) { MaxTextWidth = Math.Max(10, b.W - 16), TextAlignment = TextAlignment.Center };
            dc.DrawText(t, new Point(8, Math.Max(0, (b.H - t.Height) / 2)));
        }
        v.Children.Add(d);
    }

    public Part DiagramDrawing(XElement e)
    {
        var rel = Shp.Inner(e).At(N.A + "graphic", N.A + "graphicData", N.DGM + "relIds");
        var data = Deck.Pkg.Target(part, rel.Str(N.R + "dm"));
        if (data == null) return null;
        var ext = data.Root.Descendants().FirstOrDefault(x => x.Name.LocalName == "dataModelExt").Str("relId");
        return Deck.Pkg.Target(part, ext) ?? Deck.Pkg.TargetOfType(part, "diagramDrawing");
    }

    // ---- bitmaps -------------------------------------------------------------------------------------

    public static RenderTargetBitmap ToBitmap(Visual v, Size size, double scale)
    {
        var bmp = new RenderTargetBitmap(Math.Max(1, (int)Math.Round(size.Width * scale)), Math.Max(1, (int)Math.Round(size.Height * scale)), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(v);
        bmp.Freeze();
        return bmp;
    }

    public static RenderTargetBitmap SlideBitmap(Deck deck, Part slide, double width) => ToBitmap(new Renderer(deck, slide).Slide(), deck.Size, width / deck.Size.Width);
}

/// <summary>Decoded pictures with their corrections applied. Entries are dropped when memory is needed.</summary>
static class ImageStore
{
    const int MaxPixels = 2400;
    static readonly Dictionary<string, WeakReference<BitmapSource>> cache = new();

    public static BitmapSource Get(Part p, XElement blip, Ctx ctx)
    {
        if (p == null) return null;
        var fx = blip?.Elements().Where(e => e.Name.LocalName is "lum" or "grayscl" or "duotone" or "biLevel" or "clrChange" or "extLst").ToList() ?? new List<XElement>();
        var key = System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(p).ToString(X.Inv) + p.Version + string.Concat(fx.Select(f => f.ToString(SaveOptions.DisableFormatting)));
        if (fx.Any(f => f.Name.LocalName == "duotone")) key += ctx.Theme?.Version + ctx.Part.Name;
        if (cache.TryGetValue(key, out var w) && w.TryGetTarget(out var hit)) return hit;
        BitmapSource img;
        try { img = Decode(p); }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or IOException or ArgumentException or System.Runtime.InteropServices.COMException or OverflowException) { return null; }
        if (img != null && fx.Count > 0) img = Correct(img, fx, ctx);
        cache[key] = new WeakReference<BitmapSource>(img);
        return img;
    }

    static BitmapSource Decode(Part p)
    {
        if (p.ContentType.Contains("svg")) return null;
        if (p.ContentType.Contains("emf") || p.ContentType.Contains("wmf") || p.Name.EndsWith(".emf", StringComparison.OrdinalIgnoreCase) || p.Name.EndsWith(".wmf", StringComparison.OrdinalIgnoreCase)) return Metafile(p.Bytes);
        return FromBytes(p.Bytes);
    }

    public static BitmapSource FromBytes(byte[] data)
    {
        int w, h, orient = 1;
        using (var ms = new MemoryStream(data, false))
        {
            var f = BitmapDecoder.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            w = f.PixelWidth; h = f.PixelHeight;
            try { if (f.Metadata is BitmapMetadata m && m.ContainsQuery("System.Photo.Orientation") && m.GetQuery("System.Photo.Orientation") is ushort o) orient = o; } catch (NotSupportedException) { }
        }
        var b = new BitmapImage();
        using (var ms = new MemoryStream(data, false))
        {
            b.BeginInit();
            b.CacheOption = BitmapCacheOption.OnLoad;
            b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            if (Math.Max(w, h) > MaxPixels) { if (w >= h) b.DecodePixelWidth = MaxPixels; else b.DecodePixelHeight = MaxPixels; }
            b.StreamSource = ms;
            b.EndInit();
        }
        b.Freeze();
        if (orient is 3 or 6 or 8) { var t = new TransformedBitmap(b, new RotateTransform(orient == 3 ? 180 : orient == 6 ? 90 : 270)); t.Freeze(); return t; }
        return b;
    }

    static BitmapSource Metafile(byte[] data)
    {
        using var ms = new MemoryStream(data, false);
        using var mf = new System.Drawing.Imaging.Metafile(ms);
        double k = Math.Min(4, 1600.0 / Math.Max(1, Math.Max(mf.Width, mf.Height)));
        using var bmp = new System.Drawing.Bitmap(Math.Max(1, (int)(mf.Width * k)), Math.Max(1, (int)(mf.Height * k)), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = System.Drawing.Graphics.FromImage(bmp)) { g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality; g.DrawImage(mf, 0, 0, bmp.Width, bmp.Height); }
        var d = bmp.LockBits(new System.Drawing.Rectangle(0, 0, bmp.Width, bmp.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, bmp.PixelFormat);
        try { var s = BitmapSource.Create(bmp.Width, bmp.Height, 96 * k, 96 * k, PixelFormats.Pbgra32, null, d.Scan0, d.Stride * d.Height, d.Stride); s.Freeze(); return s; }
        finally { bmp.UnlockBits(d); }
    }

    static BitmapSource Correct(BitmapSource img, List<XElement> fx, Ctx ctx)
    {
        var src = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight, st = w * 4;
        var px = new byte[st * h];
        src.CopyPixels(px, st, 0);
        foreach (var f in fx)
        {
            switch (f.Name.LocalName)
            {
                case "lum": Tone(px, f.Num("bright") / 1e5, f.Num("contrast") / 1e5); break;
                case "grayscl": Each(px, (ref double r, ref double g, ref double b) => r = g = b = .299 * r + .587 * g + .114 * b); break;
                case "biLevel": { double t = f.Num("thresh", 50000) / 1e5; Each(px, (ref double r, ref double g, ref double b) => r = g = b = .299 * r + .587 * g + .114 * b >= t ? 1 : 0); break; }
                case "duotone":
                    {
                        var c = f.Elements().Select(e => ctx.Clr(e)).ToArray();
                        if (c.Length < 2) break;
                        Each(px, (ref double r, ref double g, ref double b) => { double l = .299 * r + .587 * g + .114 * b; r = (c[0].R + (c[1].R - c[0].R) * l) / 255; g = (c[0].G + (c[1].G - c[0].G) * l) / 255; b = (c[0].B + (c[1].B - c[0].B) * l) / 255; });
                        break;
                    }
                case "clrChange":
                    {
                        var c = ctx.ClrIn(f.Element(N.A + "clrFrom")) ?? Colors.White;
                        for (int i = 0; i < px.Length; i += 4) if (Math.Abs(px[i] - c.B) + Math.Abs(px[i + 1] - c.G) + Math.Abs(px[i + 2] - c.R) < 24) px[i + 3] = 0;
                        break;
                    }
                case "extLst":
                    foreach (var e in f.Descendants().Where(x => x.Name.Namespace == N.A14))
                        switch (e.Name.LocalName)
                        {
                            case "brightnessContrast": Tone(px, e.Num("bright") / 1e5, e.Num("contrast") / 1e5); break;
                            case "saturation": { double s = e.Num("sat", 1e5) / 1e5; Each(px, (ref double r, ref double g, ref double b) => { double l = .299 * r + .587 * g + .114 * b; r = l + (r - l) * s; g = l + (g - l) * s; b = l + (b - l) * s; }); break; }
                            case "colorTemperature": { double t = (e.Num("colorTemp", 6500) - 6500) / 6500; Each(px, (ref double r, ref double g, ref double b) => { r *= 1 + t * .25; b *= 1 - t * .25; }); break; }
                            case "sharpenSoften": Sharpen(px, w, h, e.Num("amount") / 1e5); break;
                            case "artisticBlur": Sharpen(px, w, h, -1); Sharpen(px, w, h, -1); Sharpen(px, w, h, -1); break;
                            case "artisticMosiaicBubbles": case "artisticPixelate": Mosaic(px, w, h, Math.Max(4, w / 60)); break;
                        }
                    break;
            }
        }
        var res = BitmapSource.Create(w, h, img.DpiX, img.DpiY, PixelFormats.Bgra32, null, px, st);
        res.Freeze();
        return res;
    }

    delegate void PixelFn(ref double r, ref double g, ref double b);

    static void Each(byte[] px, PixelFn fn)
    {
        for (int i = 0; i < px.Length; i += 4)
        {
            double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
            fn(ref r, ref g, ref b);
            px[i] = ColorMath.B(b); px[i + 1] = ColorMath.B(g); px[i + 2] = ColorMath.B(r);
        }
    }

    static void Tone(byte[] px, double bright, double contrast)
    {
        var t = new byte[256];
        double k = contrast >= 0 ? 1 / Math.Max(.01, 1 - contrast) : 1 + contrast;
        for (int i = 0; i < 256; i++) { double v = i / 255.0; v = bright >= 0 ? v * (1 - bright) + bright : v * (1 + bright); t[i] = ColorMath.B((v - .5) * k + .5); }
        for (int i = 0; i < px.Length; i++) if (i % 4 != 3) px[i] = t[px[i]];
    }

    static void Sharpen(byte[] px, int w, int h, double amount)
    {
        var s = (byte[])px.Clone();
        int st = w * 4;
        for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
                for (int c = 0; c < 3; c++)
                {
                    int i = y * st + x * 4 + c;
                    double avg = (s[i - 4] + s[i + 4] + s[i - st] + s[i + st] + s[i - st - 4] + s[i - st + 4] + s[i + st - 4] + s[i + st + 4]) / 8.0;
                    double v = s[i] + (s[i] - avg) * (amount > 0 ? amount * 3 : amount);
                    px[i] = (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
                }
    }

    static void Mosaic(byte[] px, int w, int h, int n)
    {
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int s = (y / n * n * w + x / n * n) * 4, d = (y * w + x) * 4; px[d] = px[s]; px[d + 1] = px[s + 1]; px[d + 2] = px[s + 2]; }
    }
}
