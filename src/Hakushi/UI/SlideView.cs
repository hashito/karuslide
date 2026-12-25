using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Hakushi;

/// <summary>The editing canvas: shows one slide and turns mouse and keyboard input into commands.</summary>
sealed partial class SlideView : FrameworkElement
{
    readonly Editor E;
    readonly VisualCollection kids;
    readonly ContainerVisual page = new(), shapes = new();
    readonly DrawingVisual desk = new(), over = new(), caret = new();
    readonly TextBox box = new() { Opacity = 0, AcceptsReturn = true, AcceptsTab = false, IsUndoEnabled = false, BorderThickness = new Thickness(0), Padding = new Thickness(0), ContextMenu = null, AllowDrop = false, Focusable = true };
    readonly DispatcherTimer blink = new() { Interval = TimeSpan.FromMilliseconds(530) };

    public double Zoom { get; private set; } = 1;
    public bool Fit { get; private set; } = true;
    public Size Viewport;
    public bool ShowGrid = Settings.Get("grid", false), ShowGuides = Settings.Get("guides", false), SnapGrid = Settings.Get("snapgrid", false), Smart = Settings.Get("smart", true), Badges, Marks = true;
    public List<double> GuideX = new(), GuideY = new();
    /// <summary>Distance between grid points in pixels; the setting is stored in centimetres.</summary>
    public static double GridStep = (double.TryParse(Settings.Get("gridcm", "0.5"), System.Globalization.NumberStyles.Float, X.Inv, out var cm) && cm > 0 ? cm : .5) * 96 / 2.54;

    public event Action ZoomChanged;
    public event Action<Point> Menu;
    public event Action<string, XElement> PlaceholderClick;
    public event Action<Comment> CommentClick;
    public event Action ToolChanged;

    public Editor E0 => E;
    Point origin;

    public SlideView(Editor e)
    {
        E = e; e.View = this;
        kids = new VisualCollection(this) { desk, page, over, caret, box };
        Focusable = false; ClipToBounds = true;
        InputMethod.SetIsInputMethodEnabled(box, true);
        SpellCheck.SetIsEnabled(box, false);
        GuideX.Add(e.Deck == null ? 640 : e.Deck.Size.Width / 2); GuideY.Add(360);
        AllowDrop = true;
        InitText();
        blink.Tick += (_, _) => caret.Opacity = caret.Opacity > 0 ? 0 : 1;
        E.PartChanged += () => { tool = null; crop = null; nodes = null; Rebuild(); };
        E.Changed += OnChanged;
        E.SelectionChanged += () => { if (crop != null && E.One != crop) crop = null; if (nodes != null && E.One != nodeShape) nodes = null; Overlay(); };
    }

    protected override int VisualChildrenCount => kids.Count;
    protected override Visual GetVisualChild(int i) => kids[i];
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    // ---- layout ---------------------------------------------------------------------------

    double Pad => Fit ? 26 : Math.Max(60, Math.Min(Viewport.Width, Viewport.Height) * .3);

    protected override Size MeasureOverride(Size a)
    {
        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        if (E.Deck == null) return new Size(0, 0);
        var s = E.Deck.Size;
        return new Size(Math.Max(Fit ? 0 : Viewport.Width, s.Width * Zoom + (Fit ? 0 : 2 * Pad)), Math.Max(Fit ? 0 : Viewport.Height, s.Height * Zoom + (Fit ? 0 : 2 * Pad)));
    }

    protected override Size ArrangeOverride(Size s)
    {
        Place(s);
        PlaceBox();
        return s;
    }

    void Place(Size s)
    {
        if (E.Deck == null) return;
        origin = new Point(Math.Round((s.Width - E.Deck.Size.Width * Zoom) / 2), Math.Round((s.Height - E.Deck.Size.Height * Zoom) / 2));
        page.Transform = new MatrixTransform(Zoom, 0, 0, Zoom, origin.X, origin.Y);
        using (var dc = desk.RenderOpen())
        {
            dc.DrawRectangle(Ui.Desk, null, new Rect(s));
            var r = new Rect(origin.X, origin.Y, E.Deck.Size.Width * Zoom, E.Deck.Size.Height * Zoom);
            dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0xDC, 0xDC, 0xDE)), 1), new Rect(r.X - .5, r.Y - .5, r.Width + 1, r.Height + 1));
        }
        Overlay();
    }

    public void SetViewport(Size s) { Viewport = s; if (Fit) ZoomFit(); else InvalidateMeasure(); }

    public void ZoomFit()
    {
        Fit = true;
        if (E.Deck != null && Viewport.Width > 60) { var s = E.Deck.Size; Zoom = Math.Max(.05, Math.Min((Viewport.Width - 52) / s.Width, (Viewport.Height - 52) / s.Height)); }
        Rezoom();
    }

    public void SetZoom(double z) { Fit = false; Zoom = Math.Max(.1, Math.Min(5, z)); Rezoom(); }
    void Rezoom() { InvalidateMeasure(); InvalidateArrange(); ZoomChanged?.Invoke(); }

    public Point ToSlide(Point p) => new((p.X - origin.X) / Zoom, (p.Y - origin.Y) / Zoom);
    public Point ToView(Point p) => new(p.X * Zoom + origin.X, p.Y * Zoom + origin.Y);
    public Rect ToView(Rect r) => new(ToView(r.TopLeft), ToView(r.BottomRight));

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            var sv = Parent as ScrollViewer;
            var m = e.GetPosition(this); var s = ToSlide(m); var v = sv == null ? m : e.GetPosition(sv);
            SetZoom(Zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15));
            if (sv != null) { sv.UpdateLayout(); var t = ToView(s); sv.ScrollToHorizontalOffset(t.X - v.X); sv.ScrollToVerticalOffset(t.Y - v.Y); }
            e.Handled = true;
        }
        else if (Fit) { E.Go(E.Index + (e.Delta < 0 ? 1 : -1)); e.Handled = true; }
        base.OnMouseWheel(e);
    }

    // ---- slide visuals -------------------------------------------------------------------------

    bool onlyText;

    void OnChanged(List<Part> parts)
    {
        if (onlyText && parts.All(p => p == E.Part) && E.TextShape != null) { RefreshShape(E.TextShape); Overlay(); return; }
        Rebuild();
    }

    public void Rebuild()
    {
        page.Children.Clear(); shapes.Children.Clear();
        if (E.Deck == null || E.Part == null) return;
        var r = R();
        page.Children.Add(r.Background());
        var m = new ContainerVisual();
        foreach (var v in r.MasterShapes()) m.Children.Add(v);
        page.Children.Add(m);
        foreach (var v in r.Shapes()) shapes.Children.Add(v);
        page.Children.Add(shapes);
        InvalidateMeasure();
        Place(RenderSize);
        PlaceBox();
    }

    Renderer R() => new(E.Deck, E.Part, new RenderOptions { Edit = true });

    public ShapeVisual Find(XElement e)
    {
        static ShapeVisual In(IEnumerable<ShapeVisual> l, XElement e) { foreach (var v in l) { if (v.El == e) return v; if (v.Kids != null && In(v.Kids, e) is ShapeVisual k) return k; } return null; }
        return e == null ? null : In(shapes.Children.OfType<ShapeVisual>(), e);
    }

    static XElement Top(XElement e) { while (e.Parent?.Name == N.P + "grpSp") e = e.Parent; return e; }

    public void RefreshShape(XElement e)
    {
        var t = Top(e);
        int i = shapes.Children.OfType<ShapeVisual>().ToList().FindIndex(v => v.El == t);
        if (i < 0) { Rebuild(); return; }
        var n = new Renderer(E.Deck, E.Part, new RenderOptions { Edit = true, SkipText = null }).Shape(t);
        if (n == null) { Rebuild(); return; }
        shapes.Children.RemoveAt(i); shapes.Children.Insert(i, n);
    }

    public void ScrollTo(XElement s) { var r = ToView(Shp.SlideBounds(s, E.Ctx)); (Parent as ScrollViewer)?.ScrollToVerticalOffset(Math.Max(0, r.Y - 80)); }

    Matrix ShapeMatrix(XElement e) { var b = Shp.GetBox(e, E.Ctx); var m = b.Matrix; m.Append(Shp.ParentMatrix(e, E.Ctx)); return m; }
    Matrix ShapeToView(XElement e) { var m = ShapeMatrix(e); m.Scale(Zoom, Zoom); m.Translate(origin.X, origin.Y); return m; }

    // ---- hit testing ---------------------------------------------------------------------------------

    /// <summary>Shapes under a slide point from front to back.</summary>
    public IEnumerable<XElement> HitAll(Point p, bool deep)
    {
        IEnumerable<XElement> In(IEnumerable<ShapeVisual> l, Point q)
        {
            foreach (var v in l.Reverse())
            {
                if (v.Kids != null)
                {
                    var m = Shp.GroupMatrix(v.El, E.Ctx);
                    if (!m.HasInverse) continue;
                    m.Invert();
                    var k = In(v.Kids, m.Transform(q)).ToList();
                    if (k.Count == 0) continue;
                    if (deep) foreach (var x in k) yield return x; else yield return v.El;
                }
                else
                {
                    var m = v.Local;
                    if (!m.HasInverse) continue;
                    m.Invert();
                    if (Hits(v, m.Transform(q))) yield return v.El;
                }
            }
        }
        return In(shapes.Children.OfType<ShapeVisual>(), p);
    }

    bool Hits(ShapeVisual v, Point q)
    {
        double tol = 5 / Zoom;
        var b = new Rect(0, 0, Math.Max(0, v.Box.W), Math.Max(0, v.Box.H));
        if (Shp.Kind(v.El) is "graphicFrame" or "pic") return b.Contains(q);
        if (v.Outline == null) return false;
        if (v.Filled && v.Outline.FillContains(q)) return true;
        if (v.Outline.StrokeContains(new Pen(Brushes.Black, tol * 2), q)) return true;
        if (v.Text != null && Shp.TxBody(v.El) != null && (Deck.IsEmptyPlaceholder(v.El) && b.Contains(q) || E.TextShape == v.El && b.Contains(q))) return true;
        if (v.Text != null && Txt.Plain(Shp.TxBody(v.El)).Length > 0) { var t = v.Text.TextBounds(); if (!t.IsEmpty) { t.Inflate(tol, tol); return t.Contains(q); } }
        return false;
    }

    // ---- tools ----------------------------------------------------------------------------------------

    string tool;
    public bool Sticky;
    /// <summary>null, shape:ID, line:ID, textbox, textboxv, curve, poly, scribble, pen, marker, inkshape, eraser, comment, path, painter, pick.</summary>
    public string Tool
    {
        get => tool;
        set { tool = value; draft.Clear(); if (value != null) { E.EndText(); crop = null; nodes = null; } Cursor = value == null ? null : value is "painter" ? Cursors.Hand : value is "eraser" ? Cursors.No : Cursors.Cross; ToolChanged?.Invoke(); Overlay(); }
    }

    public Color InkColor = Color.FromRgb(0xE0, 0x2B, 0x2B);
    public double InkWidth = 2.25;
    /// <summary>Receives the points of a hand drawn motion path.</summary>
    public Action<List<Point>> PathDone;
    public Action<Color> Picked;

    readonly List<Point> draft = new();

    void EndTool() { if (!Sticky) Tool = null; else { draft.Clear(); Overlay(); } }

    // ---- overlay ----------------------------------------------------------------------------------------

    static readonly Brush accent = Frozen(Color.FromRgb(0x4F, 0x5B, 0xD5)), soft = Frozen(Color.FromArgb(70, 0x4F, 0x5B, 0xD5)), snapBrush = Frozen(Color.FromRgb(0xD6, 0x3C, 0x8C)), faint = Frozen(Color.FromArgb(70, 120, 120, 130)), yellow = Frozen(Color.FromRgb(0xFF, 0xC8, 0x2C));
    static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static Pen P(Brush b, double w = 1, double[] dash = null) { var p = new Pen(b, w); if (dash != null) p.DashStyle = new DashStyle(dash, 0); p.Freeze(); return p; }
    static readonly Pen line = P(accent, 1.2), thin = P(faint), guide = P(Frozen(Color.FromRgb(0xC0, 0x7A, 0x3A)), 1, new double[] { 4, 3 }), snap = P(snapBrush, 1, new double[] { 3, 2 }), edge = P(accent, 1, new double[] { 3, 2 });

    readonly List<(Point A, Point B)> snaps = new();
    Rect band = Rect.Empty;
    string hint;

    public void Overlay()
    {
        using var dc = over.RenderOpen();
        if (E.Deck == null || E.Part == null) return;
        var page = ToView(new Rect(E.Deck.Size));
        if (ShowGrid) { for (double x = GridStep * 2; x < E.Deck.Size.Width; x += GridStep * 2) { var a = ToView(new Point(x, 0)); dc.DrawLine(thin, a, new Point(a.X, page.Bottom)); } for (double y = GridStep * 2; y < E.Deck.Size.Height; y += GridStep * 2) { var a = ToView(new Point(0, y)); dc.DrawLine(thin, a, new Point(page.Right, a.Y)); } }
        if (ShowGuides) { foreach (var x in GuideX) { var a = ToView(new Point(x, 0)); dc.DrawLine(guide, new Point(a.X, 0), new Point(a.X, RenderSize.Height)); } foreach (var y in GuideY) { var a = ToView(new Point(0, y)); dc.DrawLine(guide, new Point(0, a.Y), new Point(RenderSize.Width, a.Y)); } }
        Placeholders(dc);
        if (crop != null && crop.Parent != null) DrawCrop(dc);
        else if (nodes != null) DrawNodes(dc);
        else foreach (var s in E.Sel.ToList()) if (s.Parent != null && s.Document != null) Frame(dc, s);
        if (hoverSites != null) foreach (var p in hoverSites) { var q = ToView(p); dc.DrawEllipse(Brushes.White, line, q, 4, 4); }
        if (E.Cells != null && Find(E.One)?.Table is TableView t)
        {
            var c = E.Cells;
            if (c[2] < t.Y.Length - 1 && c[3] < t.X.Length - 1) { dc.PushTransform(new MatrixTransform(ShapeToView(E.One))); dc.DrawRectangle(soft, null, new Rect(new Point(t.X[c[1]], t.Y[c[0]]), new Point(t.X[c[3] + 1], t.Y[c[2] + 1]))); dc.Pop(); }
        }
        DrawTextSelection(dc);
        foreach (var (a, b) in snaps) dc.DrawLine(snap, ToView(a), ToView(b));
        if (!band.IsEmpty) dc.DrawRectangle(soft, line, ToView(band));
        if (draft.Count > 1) DrawDraft(dc);
        if (Badges) AnimBadges(dc);
        if (Marks && !E.IsMasterView) foreach (var c in Comments.Read(E.Deck, E.Part)) Bubble(dc, ToView(c.Pos));
        if (hint != null) { var f = Label(hint, 11, Brushes.White); var m = Mouse.GetPosition(this); var r = new Rect(m.X + 16, m.Y + 16, f.Width + 12, f.Height + 6); dc.DrawRoundedRectangle(Frozen(Color.FromArgb(210, 40, 40, 40)), null, r, 3, 3); dc.DrawText(f, new Point(r.X + 6, r.Y + 3)); }
    }

    static FormattedText Label(string s, double size, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, b, 1);

    static void Bubble(DrawingContext dc, Point p) => dc.DrawGeometry(yellow, P(Brushes.White), new StreamGeometry().With(g => { using var c = g.Open(); c.BeginFigure(p, true, true); c.PolyLineTo(new[] { new Point(p.X + 20, p.Y), new Point(p.X + 20, p.Y + 14), new Point(p.X + 9, p.Y + 14), new Point(p.X + 4, p.Y + 19), new Point(p.X + 4, p.Y + 14), new Point(p.X, p.Y + 14) }, true, false); }));

    void Knob(DrawingContext dc, Point p, Brush fill = null, bool round = true) { if (round) dc.DrawEllipse(fill ?? Brushes.White, line, p, 4.5, 4.5); else dc.DrawRectangle(fill ?? Brushes.White, line, new Rect(p.X - 4, p.Y - 4, 8, 8)); }

    void Frame(DrawingContext dc, XElement s)
    {
        if (Shp.IsLine(s) && E.Sel.Count == 1)
        {
            var (a, b) = E.Ends(s);
            var pr = Shp.Inner(s).Descendants(N.P + "cNvCxnSpPr").FirstOrDefault();
            Knob(dc, ToView(a), pr.El(N.A + "stCxn") != null ? Brushes.LimeGreen : null); Knob(dc, ToView(b), pr.El(N.A + "endCxn") != null ? Brushes.LimeGreen : null);
            foreach (var (p, _) in AdjustHandles(s)) Knob(dc, p, yellow);
            return;
        }
        var m = ShapeToView(s);
        var bx = Shp.GetBox(s, E.Ctx);
        Point C(double x, double y) => m.Transform(new Point(bx.W * x, bx.H * y));
        dc.DrawGeometry(null, E.TextShape == s ? edge : line, Reveal.Poly(C(0, 0), C(1, 0), C(1, 1), C(0, 1)));
        if (E.Sel.Count > 30) return;
        if (Editor.Locked(s)) { var l = new FormattedText("", X.Inv, FlowDirection.LeftToRight, new Typeface("Segoe MDL2 Assets"), 13, accent, 1); dc.DrawText(l, C(0, 0) + new Vector(-6, -20)); return; }
        foreach (var (p, _, _) in Handles(s)) Knob(dc, p);
        if (CanRotate(s)) { var r = RotateHandle(s); dc.DrawLine(line, C(.5, 0), r); dc.DrawEllipse(Brushes.White, line, r, 5.5, 5.5); dc.DrawEllipse(accent, null, r, 2, 2); }
        foreach (var (p, _) in AdjustHandles(s)) Knob(dc, p, yellow);
    }

    static bool CanRotate(XElement s) => Shp.Kind(s) != "graphicFrame";

    IEnumerable<(Point P, int X, int Y)> Handles(XElement s)
    {
        var m = ShapeToView(s);
        var b = Shp.GetBox(s, E.Ctx);
        bool slimW = b.W * Zoom < 26, slimH = b.H * Zoom < 26;
        for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) if ((x != 0 || y != 0) && !(x == 0 && slimW) && !(y == 0 && slimH)) yield return (m.Transform(new Point(b.W * (x + 1) / 2, b.H * (y + 1) / 2)), x, y);
    }

    Point RotateHandle(XElement s)
    {
        var m = ShapeToView(s);
        var b = Shp.GetBox(s, E.Ctx);
        Point t = m.Transform(new Point(b.W / 2, 0)), c = m.Transform(new Point(b.W / 2, b.H / 2));
        var v = t - c;
        if (v.Length < 1) v = m.Transform(new Vector(0, -1));
        v.Normalize();
        return t + v * 24;
    }

    IEnumerable<(Point P, Handle H)> AdjustHandles(XElement s)
    {
        if (E.Sel.Count != 1) yield break;
        var pg = Shp.SpPr(s).El(N.A + "prstGeom");
        var def = Presets.Get(pg.Str("prst"));
        if (def?.Handles == null) yield break;
        var b = Shp.GetBox(s, E.Ctx);
        var g = ShapeGeo.Build(def, ShapeGeo.Adjust(pg, def), b.W, b.H);
        var m = Matrix.Identity;
        if (b.FlipH || b.FlipV) m.ScaleAt(b.FlipH ? -1 : 1, b.FlipV ? -1 : 1, b.W / 2, b.H / 2);
        m.Append(ShapeToView(s));
        foreach (var h in def.Handles) yield return (m.Transform(h.Pos(g)), h);
    }

    static readonly (string Icon, string Tip, string[] For)[] Inserts = { ("table", "表", new[] { "obj", "tbl" }), ("chart", "グラフ", new[] { "obj", "chart" }), ("diagram", "図表", new[] { "obj", "dgm" }), ("picture", "図", new[] { "obj", "pic" }), ("video", "ビデオ", new[] { "obj", "media" }) };

    IEnumerable<(Rect R, string Icon, XElement S)> InsertIcons()
    {
        if (E.IsMasterView) yield break;
        foreach (var v in shapes.Children.OfType<ShapeVisual>())
        {
            if (E.TextShape == v.El || !Deck.IsEmptyPlaceholder(v.El)) continue;
            var t = Ctx.PhType(v.El);
            var l = Inserts.Where(i => i.For.Contains(t)).ToList();
            if (l.Count == 0) continue;
            var r = ToView(v.Box.Rect);
            double w = l.Count * 44, x = r.X + (r.Width - w) / 2, y = r.Y + r.Height / 2 - 18;
            if (r.Height < 90 || r.Width < w) continue;
            foreach (var i in l) { yield return (new Rect(x + 4, y, 36, 36), i.Icon, v.El); x += 44; }
        }
    }

    void Placeholders(DrawingContext dc)
    {
        if (tool != null) return;
        foreach (var v in shapes.Children.OfType<ShapeVisual>()) if (Deck.IsEmptyPlaceholder(v.El) && !E.Sel.Contains(v.El)) { var m = ShapeToView(v.El); Point C(double x, double y) => m.Transform(new Point(v.Box.W * x, v.Box.H * y)); dc.DrawGeometry(null, P(faint, 1, new double[] { 3, 3 }), Reveal.Poly(C(0, 0), C(1, 0), C(1, 1), C(0, 1))); }
        var mp = Mouse.GetPosition(this);
        foreach (var (r, icon, _) in InsertIcons())
        {
            dc.DrawRoundedRectangle(r.Contains(mp) ? Frozen(Color.FromRgb(0xE4, 0xEC, 0xFC)) : Brushes.White, P(Frozen(Color.FromRgb(0xD0, 0xD0, 0xD4))), r, 5, 5);
            var b = new VisualBrush(IconVisual(icon)) { Stretch = Stretch.Uniform };
            dc.DrawRectangle(b, null, new Rect(r.X + 9, r.Y + 9, 18, 18));
        }
    }

    static readonly Dictionary<string, Visual> icons = new();
    static Visual IconVisual(string n)
    {
        if (icons.TryGetValue(n, out var v)) return v;
        var e = (FrameworkElement)Ui.Icon(n, 18);
        e.Measure(new Size(18, 18)); e.Arrange(new Rect(0, 0, 18, 18));
        return icons[n] = e;
    }

    void AnimBadges(DrawingContext dc)
    {
        int n = 0;
        var at = new Dictionary<int, int>();
        foreach (var f in Anims.Read(E.Part.Root))
        {
            if (f.TriggerShape == 0 && f.Trigger == Trigger.Click) n++;
            var s = Editor.All(E.Tree).FirstOrDefault(x => Shp.Id(x) == f.Shape);
            if (s == null) continue;
            var r = ToView(Shp.SlideBounds(s, E.Ctx));
            at.TryGetValue(f.Shape, out int k); at[f.Shape] = k + 1;
            var t = Label(f.TriggerShape != 0 ? "⚡" : n.ToString(X.Inv), 10.5, Brushes.White);
            var q = new Rect(r.X - 20 - k / 8 * 20, r.Y + k % 8 * 18, 17, 16);
            dc.DrawRoundedRectangle(snapBrush, null, q, 2, 2); dc.DrawText(t, new Point(q.X + (17 - t.Width) / 2, q.Y + (16 - t.Height) / 2));
            if (f.Class != "path" || Anims.PathOf(f) is not string p) continue;
            var b = Shp.SlideBounds(s, E.Ctx);
            var c = new Point(b.X + b.Width / 2, b.Y + b.Height / 2);
            var pts = MotionPath.Points(p).Select(v => ToView(new Point(c.X + v.X * E.Deck.Size.Width, c.Y + v.Y * E.Deck.Size.Height))).ToList();
            if (pts.Count < 2) continue;
            for (int i = 1; i < pts.Count; i++) dc.DrawLine(snap, pts[i - 1], pts[i]);
            dc.DrawEllipse(Brushes.LimeGreen, null, pts[0], 4, 4); dc.DrawEllipse(Brushes.OrangeRed, null, pts[pts.Count - 1], 4, 4);
        }
    }

    void DrawDraft(DrawingContext dc)
    {
        var pen = tool is "pen" or "inkshape" ? new Pen(new SolidColorBrush(InkColor), InkWidth * 96 / 72 * Zoom) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round } : tool == "marker" ? new Pen(new SolidColorBrush(Color.FromArgb(110, InkColor.R, InkColor.G, InkColor.B)), InkWidth * 5 * Zoom) { LineJoin = PenLineJoin.Round } : line;
        var v = draft.Select(ToView).ToList();
        Geometry g = tool == "curve" ? Curve(v, false) : new PathGeometry(new[] { new PathFigure(v[0], new[] { new PolyLineSegment(v.Skip(1), true) }, false) });
        dc.DrawGeometry(null, pen, g);
    }

    /// <summary>Smooth curve through points (Catmull-Rom as Bézier segments).</summary>
    public static PathGeometry Curve(IList<Point> p, bool closed)
    {
        var f = new PathFigure { StartPoint = p[0], IsClosed = closed, IsFilled = closed };
        int n = p.Count;
        Point At(int i) => closed ? p[(i + n) % n] : p[Math.Max(0, Math.Min(n - 1, i))];
        for (int i = 0; i < (closed ? n : n - 1); i++)
        {
            Point a = At(i - 1), b = At(i), c = At(i + 1), d = At(i + 2);
            f.Segments.Add(new BezierSegment(b + (c - a) / 6, c - (d - b) / 6, c, true));
        }
        return new PathGeometry(new[] { f });
    }
}
