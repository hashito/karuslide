namespace Hakushi;

enum PathFill { Norm, None, Darken, DarkenLess, Lighten, LightenLess }

sealed class GPath { public Geometry Geo; public PathFill Fill; public bool Stroke = true; }

/// <summary>A yellow handle: a position computed from the adjustments it controls.</summary>
sealed class Handle { public Func<G, Point> Pos; public int[] Adj; public double Min, Max; }

sealed class ShapeDef
{
    public string Id, Label, Group;
    public double[] Defaults;
    public Action<G> Build;
    public Handle[] Handles;
}

/// <summary>Path builder in the local coordinates of a shape.</summary>
sealed class G
{
    public readonly double W, H, S;
    public readonly double[] A;
    public readonly List<GPath> Paths = new();
    public Rect Text;
    /// <summary>Connection sites; the angle is stored in the vector.</summary>
    public List<Point> Sites;
    PathGeometry geo;
    PathFigure fig;
    Point cur, start;
    PathFill fill;
    bool stroke = true;

    public G(double w, double h, double[] adj) { W = w; H = h; S = Math.Min(w, h); A = adj; Text = new Rect(0, 0, w, h); }

    /// <summary>Adjustment as a fraction of 100000, limited to a range.</summary>
    public double P(int i, double lo = 0, double hi = 1) => Math.Max(lo, Math.Min(hi, A[i] / 1e5));
    public double Deg(int i) => A[i] / 60000;

    public G New(PathFill f = PathFill.Norm, bool str = true) { End(); fill = f; stroke = str; return this; }

    public void End()
    {
        if (geo == null) return;
        geo.Freeze();
        Paths.Add(new GPath { Geo = geo, Fill = fill, Stroke = stroke });
        geo = null; fig = null;
    }

    public G M(double x, double y)
    {
        geo ??= new PathGeometry { FillRule = FillRule.Nonzero };
        fig = new PathFigure { StartPoint = new Point(x, y), IsClosed = false, IsFilled = fill != PathFill.None };
        geo.Figures.Add(fig);
        cur = start = new Point(x, y);
        return this;
    }

    void Need() { if (fig == null) M(cur.X, cur.Y); }
    public G L(double x, double y) { Need(); fig.Segments.Add(new LineSegment(cur = new Point(x, y), true)); return this; }
    public G C(double a, double b, double c, double d, double x, double y) { Need(); fig.Segments.Add(new BezierSegment(new Point(a, b), new Point(c, d), cur = new Point(x, y), true)); return this; }
    public G Q(double a, double b, double x, double y) { Need(); fig.Segments.Add(new QuadraticBezierSegment(new Point(a, b), cur = new Point(x, y), true)); return this; }
    public G Z() { if (fig != null) { fig.IsClosed = true; cur = start; fig = null; } return this; }

    static double Param(double deg, double rx, double ry)
    {
        double t = deg * Math.PI / 180;
        if (Math.Abs(rx - ry) < 1e-9) return t;
        double p = Math.Atan2(rx * Math.Sin(t), ry * Math.Cos(t));
        return p + Math.Round((t - p) / (2 * Math.PI)) * 2 * Math.PI;
    }

    /// <summary>Elliptical arc from the current point, angles in degrees, clockwise positive.</summary>
    public G Arc(double rx, double ry, double st, double sw)
    {
        if (rx <= 0 || ry <= 0) return this;
        Need();
        double a = Param(st, rx, ry), b = Param(st + sw, rx, ry);
        if (Math.Abs(sw) >= 359.99) b = a + Math.Sign(sw) * 2 * Math.PI;
        double cx = cur.X - rx * Math.Cos(a), cy = cur.Y - ry * Math.Sin(a);
        int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(b - a) / (Math.PI / 2) - 1e-6));
        double d = (b - a) / n, k = 4 / 3.0 * Math.Tan(d / 4);
        for (int i = 0; i < n; i++)
        {
            double t0 = a + d * i, t1 = t0 + d;
            C(cx + rx * (Math.Cos(t0) - k * Math.Sin(t0)), cy + ry * (Math.Sin(t0) + k * Math.Cos(t0)),
              cx + rx * (Math.Cos(t1) + k * Math.Sin(t1)), cy + ry * (Math.Sin(t1) - k * Math.Cos(t1)), cx + rx * Math.Cos(t1), cy + ry * Math.Sin(t1));
        }
        return this;
    }

    public G Poly(params double[] p) { M(p[0], p[1]); for (int i = 2; i < p.Length; i += 2) L(p[i], p[i + 1]); return Z(); }
    public G Rect(double x, double y, double w, double h) => Poly(x, y, x + w, y, x + w, y + h, x, y + h);
    public G Ell(double x, double y, double w, double h, bool ccw = false) => M(x, y + h / 2).Arc(w / 2, h / 2, 180, ccw ? -360 : 360).Z();
    public G RRect(double x, double y, double w, double h, double r) => M(x, y + r).Arc(r, r, 180, 90).L(x + w - r, y).Arc(r, r, 270, 90).L(x + w, y + h - r).Arc(r, r, 0, 90).L(x + r, y + h).Arc(r, r, 90, 90).Z();
    public void T(double l, double t, double r, double b) => Text = new Rect(new Point(Math.Min(l, r), Math.Min(t, b)), new Point(Math.Max(l, r), Math.Max(t, b)));
}

/// <summary>Preset shapes with their adjustments, handles and text areas.</summary>
static class Presets
{
    public static readonly List<ShapeDef> All = new();
    static readonly Dictionary<string, ShapeDef> byId = new();
    static string group;

    public static ShapeDef Get(string id) => id != null && byId.TryGetValue(id, out var d) ? d : null;

    static Handle Hd(int adj, Func<G, Point> pos, double min = 0, double max = 100000) => new() { Adj = new[] { adj }, Pos = pos, Min = min, Max = max };
    static Handle Hd2(int a, int b, Func<G, Point> pos, double min, double max) => new() { Adj = new[] { a, b }, Pos = pos, Min = min, Max = max };

    static void D(string id, string label, double[] adj, Action<G> build, params Handle[] handles)
    {
        var d = new ShapeDef { Id = id, Label = label, Group = label == null ? null : group, Defaults = adj ?? Array.Empty<double>(), Build = build, Handles = handles };
        All.Add(d); byId[id] = d;
    }

    static double[] V(params double[] v) => v;
    static Point Pt(double x, double y) => new(x, y);
    static double Cos(double d) => Math.Cos(d * Math.PI / 180);
    static double Sin(double d) => Math.Sin(d * Math.PI / 180);

    static void Star(string id, string label, int n, double adj, double hf = 1, double vf = 1, double top = -90)
    {
        Point At(G g, double k, double ang) => new(g.W / 2 + g.W / 2 * hf * k * Cos(ang), g.H / 2 * vf + g.H / 2 * vf * k * Sin(ang));
        D(id, label, V(adj), g =>
        {
            double r = g.A[0] / 50000;
            r = Math.Max(0, Math.Min(1, r));
            for (int i = 0; i < n * 2; i++) { var p = At(g, i % 2 == 0 ? 1 : r, top + 180.0 / n * i); if (i == 0) g.M(p.X, p.Y); else g.L(p.X, p.Y); }
            g.Z();
            double c = Math.Max(.3, r) * .72;
            g.T(g.W / 2 * (1 - c), g.H / 2 * (1 - c), g.W / 2 * (1 + c), g.H / 2 * (1 + c));
        }, Hd(0, g => At(g, Math.Max(0, Math.Min(1, g.A[0] / 50000)), top + 180.0 / n), 0, 50000));
    }

    static void Regular(string id, string label, int n, double hf, double vf) => D(id, label, null, g =>
    {
        for (int i = 0; i < n; i++)
        {
            double a = -90 + 360.0 / n * i, x = g.W / 2 + g.W / 2 * hf * Cos(a), y = g.H / 2 * vf + g.H / 2 * vf * Sin(a);
            if (i == 0) g.M(x, y); else g.L(x, y);
        }
        g.Z(); g.T(g.W * .18, g.H * .2, g.W * .82, g.H * .9);
    });

    /// <summary>Runs the drawing of a right pointing arrow turned to another direction.</summary>
    static void Turn(G g, int quarter, Action<G> right)
    {
        bool swap = quarter % 2 == 1;
        var t = new G(swap ? g.H : g.W, swap ? g.W : g.H, g.A);
        right(t); t.End();
        var m = Matrix.Identity;
        m.Rotate(90 * quarter);
        if (quarter == 1) m.Translate(g.W, 0); else if (quarter == 2) m.Translate(g.W, g.H); else if (quarter == 3) m.Translate(0, g.H);
        foreach (var p in t.Paths)
        {
            var c = p.Geo.Clone();
            c.Transform = new MatrixTransform(m);
            var flat = PathGeometry.CreateFromGeometry(c);
            flat.FillRule = FillRule.Nonzero;
            flat.Freeze();
            g.Paths.Add(new GPath { Geo = flat, Fill = p.Fill, Stroke = p.Stroke });
        }
        g.Text = Rect.Transform(t.Text, m);
    }

    static Handle[] TurnH(int quarter, Handle[] hs) => hs.Select(h => new Handle
    {
        Adj = h.Adj,
        Min = h.Min,
        Max = h.Max,
        Pos = g =>
        {
            bool swap = quarter % 2 == 1;
            var p = h.Pos(new G(swap ? g.H : g.W, swap ? g.W : g.H, g.A));
            return quarter switch { 1 => new Point(g.W - p.Y, p.X), 2 => new Point(g.W - p.X, g.H - p.Y), 3 => new Point(p.Y, g.H - p.X), _ => p };
        },
    }).ToArray();

    static void Four(string suffix, string[] labels, double[] adj, Action<G> right, params Handle[] hs)
    {
        string[] dir = { "right", "down", "left", "up" };
        for (int i = 0; i < 4; i++) { int q = i; D(dir[i] + suffix, labels[i], adj, g => Turn(g, q, right), TurnH(q, hs)); }
    }

    static void Callout(string id, string label, double[] adj, bool border, bool accent)
    {
        int n = adj.Length / 2;
        var hs = Enumerable.Range(0, n).Select(i => Hd2(i * 2 + 1, i * 2, g => Pt(g.W * g.A[i * 2 + 1] / 1e5, g.H * g.A[i * 2] / 1e5), -300000, 400000)).ToArray();
        D(id, label, adj, g =>
        {
            g.New(PathFill.Norm, border).Rect(0, 0, g.W, g.H);
            g.New(PathFill.None);
            if (accent) { double x = g.W * g.A[1] / 1e5; g.M(x, 0).L(x, g.H); }
            g.M(g.W * g.A[1] / 1e5, g.H * g.A[0] / 1e5);
            for (int i = 1; i < n; i++) g.L(g.W * g.A[i * 2 + 1] / 1e5, g.H * g.A[i * 2] / 1e5);
        }, hs);
    }

    static void Flow(string id, string label, Action<G> b) => D("flowChart" + id, label, null, b);

    static void Connector(string id, string label, double[] adj, Action<G> b, params Handle[] hs) => D(id, label, adj, g => { g.New(PathFill.None); b(g); }, hs);

    static void CloudPath(G g, double w, double h)
    {
        double X(double v) => v * w / 43200;
        double Y(double v) => v * h / 43200;
        g.M(X(3900), Y(14370));
        double[] a = { 6753, 9190, -190.487, 123.781, 5333, 7267, -144.102, 89.945, 4365, 5945, -145.808, 99.723, 4857, 6595, -130.986, 117.242, 5333, 7273, -78.709, 109.027, 6775, 9220, -46.267, 130.269, 5785, 7867, 0.625, 114.033, 6752, 9215, 22.452, 115.173, 7720, 10543, 66.243, 75.711, 4360, 5918, -274.942, 146.736, 4345, 5945, -246.828, 152.519 };
        for (int i = 0; i < a.Length; i += 4) g.Arc(a[i] * w / 43200, a[i + 1] * h / 43200, a[i + 2], a[i + 3]);
        g.Z();
    }

    static void ActionButton(string id, string label, Action<G, double, double, double> icon) => D("actionButton" + id, label, null, g =>
    {
        g.Rect(0, 0, g.W, g.H);
        double r = g.S * .375;
        icon(g, g.W / 2, g.H / 2, r);
        g.New(PathFill.None).Rect(0, 0, g.W, g.H);
    });

    static void Gear(string id, int teeth, double a1, double a2) => D(id, "歯車 " + teeth, V(a1, a2), g =>
    {
        double d = g.S * g.P(0, 0, .2), ro = 1, ri = 1 - 2 * d / Math.Max(1, g.S), step = 360.0 / teeth;
        Point At(double k, double a) => new(g.W / 2 + g.W / 2 * k * Cos(a), g.H / 2 + g.H / 2 * k * Sin(a));
        for (int i = 0; i < teeth; i++)
        {
            double a = -90 + step * i;
            foreach (var (k, o) in new[] { (ri, -step * .28), (ro, -step * .15), (ro, step * .15), (ri, step * .28) })
            {
                var p = At(k, a + o);
                if (i == 0 && o == -step * .28) g.M(p.X, p.Y); else g.L(p.X, p.Y);
            }
        }
        g.Z(); g.T(g.W * .25, g.H * .25, g.W * .75, g.H * .75);
    });

    static Presets()
    {
        // ---- lines ----
        group = "線";
        Connector("line", "直線", null, g => g.M(0, 0).L(g.W, g.H));
        Connector("straightConnector1", null, null, g => g.M(0, 0).L(g.W, g.H));
        Connector("bentConnector3", "カギ線コネクタ", V(50000), g => { double x = g.W * g.A[0] / 1e5; g.M(0, 0).L(x, 0).L(x, g.H).L(g.W, g.H); }, Hd(0, g => Pt(g.W * g.A[0] / 1e5, g.H / 2), -200000, 300000));
        Connector("bentConnector2", null, null, g => g.M(0, 0).L(g.W, 0).L(g.W, g.H));
        Connector("bentConnector4", null, V(50000, 50000), g => { double x = g.W * g.A[0] / 1e5, y = g.H * g.A[1] / 1e5; g.M(0, 0).L(x, 0).L(x, y).L(g.W, y).L(g.W, g.H); }, Hd(0, g => Pt(g.W * g.A[0] / 1e5, g.H * g.A[1] / 2e5), -200000, 300000), Hd(1, g => Pt(g.W * (g.A[0] / 1e5 + 1) / 2, g.H * g.A[1] / 1e5), -200000, 300000));
        Connector("bentConnector5", null, V(50000, 50000, 50000), g => { double x = g.W * g.A[0] / 1e5, y = g.H * g.A[1] / 1e5, z = g.W * g.A[2] / 1e5; g.M(0, 0).L(x, 0).L(x, y).L(z, y).L(z, g.H).L(g.W, g.H); }, Hd(0, g => Pt(g.W * g.A[0] / 1e5, g.H * g.A[1] / 2e5), -200000, 300000), Hd(1, g => Pt(g.W * (g.A[0] + g.A[2]) / 2e5, g.H * g.A[1] / 1e5), -200000, 300000), Hd(2, g => Pt(g.W * g.A[2] / 1e5, g.H * (g.A[1] / 1e5 + 1) / 2), -200000, 300000));
        Connector("curvedConnector3", "曲線コネクタ", V(50000), g => { double x = g.W * g.A[0] / 1e5; g.M(0, 0).C(x / 2, 0, x, g.H / 4, x, g.H / 2).C(x, g.H * .75, (x + g.W) / 2, g.H, g.W, g.H); }, Hd(0, g => Pt(g.W * g.A[0] / 1e5, g.H / 2), -200000, 300000));
        Connector("curvedConnector2", null, null, g => g.M(0, 0).C(g.W / 2, 0, g.W, g.H / 2, g.W, g.H));
        Connector("curvedConnector4", null, V(50000, 50000), g =>
        {
            double x2 = g.W * g.A[0] / 1e5, y4 = g.H * g.A[1] / 1e5, x3 = (g.W + x2) / 2;
            g.M(0, 0).C(x2 / 2, 0, x2, y4 / 4, x2, y4 / 2).C(x2, y4 * .75, (x2 + x3) / 2, y4, x3, y4).C((x3 + g.W) / 2, y4, g.W, (y4 + g.H) / 2, g.W, g.H);
        }, Hd(0, g => Pt(g.W * g.A[0] / 1e5, g.H * g.A[1] / 2e5), -200000, 300000), Hd(1, g => Pt(g.W * (g.A[0] / 1e5 + 1) / 2, g.H * g.A[1] / 1e5), -200000, 300000));
        Connector("curvedConnector5", null, V(50000, 50000, 50000), g =>
        {
            double x3 = g.W * g.A[0] / 1e5, y4 = g.H * g.A[1] / 1e5, x6 = g.W * g.A[2] / 1e5, xm = (x3 + x6) / 2, y7 = (y4 + g.H) / 2;
            g.M(0, 0).C(x3 / 2, 0, x3, y4 / 4, x3, y4 / 2).C(x3, y4 * .75, (x3 + xm) / 2, y4, xm, y4).C((xm + x6) / 2, y4, x6, (y4 + y7) / 2, x6, y7).C(x6, (y7 + g.H) / 2, (x6 + g.W) / 2, g.H, g.W, g.H);
        }, Hd(0, g => Pt(g.W * g.A[0] / 1e5, g.H * g.A[1] / 2e5), -200000, 300000), Hd(1, g => Pt(g.W * (g.A[0] + g.A[2]) / 2e5, g.H * g.A[1] / 1e5), -200000, 300000), Hd(2, g => Pt(g.W * g.A[2] / 1e5, g.H * (g.A[1] / 1e5 + 1) / 2), -200000, 300000));
        Connector("lineInv", null, null, g => g.M(0, g.H).L(g.W, 0));

        // ---- rectangles ----
        group = "四角形";
        D("rect", "正方形/長方形", null, g => g.Rect(0, 0, g.W, g.H));
        D("roundRect", "四角形: 角を丸くする", V(16667), g => { double r = g.S * g.P(0, 0, .5), i = r * .29289; g.RRect(0, 0, g.W, g.H, r); g.T(i, i, g.W - i, g.H - i); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000));
        D("snip1Rect", "四角形: 1 つの角を切り取る", V(16667), g => { double d = g.S * g.P(0, 0, .5); g.Poly(0, 0, g.W - d, 0, g.W, d, g.W, g.H, 0, g.H); g.T(0, d / 2, g.W - d / 2, g.H); }, Hd(0, g => Pt(g.W - g.S * g.P(0, 0, .5), 0), 0, 50000));
        D("snip2SameRect", "四角形: 上の 2 つの角を切り取る", V(16667, 0), g => { double a = g.S * g.P(0, 0, .5), b = g.S * g.P(1, 0, .5), i = Math.Max(a, b) / 2; g.Poly(a, 0, g.W - a, 0, g.W, a, g.W, g.H - b, g.W - b, g.H, b, g.H, 0, g.H - b, 0, a); g.T(i, a / 2, g.W - i, g.H - b / 2); }, Hd(0, g => Pt(g.W - g.S * g.P(0, 0, .5), 0), 0, 50000), Hd(1, g => Pt(g.W - g.S * g.P(1, 0, .5), g.H), 0, 50000));
        D("snip2DiagRect", "四角形: 対角を切り取る", V(0, 16667), g => { double a = g.S * g.P(0, 0, .5), b = g.S * g.P(1, 0, .5), i = Math.Max(a, b) / 2; g.Poly(a, 0, g.W - b, 0, g.W, b, g.W, g.H - a, g.W - a, g.H, b, g.H, 0, g.H - b, 0, a); g.T(i, i, g.W - i, g.H - i); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000), Hd(1, g => Pt(g.W - g.S * g.P(1, 0, .5), 0), 0, 50000));
        D("snipRoundRect", "四角形: 1 つを丸め 1 つを切り取る", V(16667, 16667), g => { double a = g.S * g.P(0, 0, .5), b = g.S * g.P(1, 0, .5); g.M(a, 0).L(g.W - b, 0).L(g.W, b).L(g.W, g.H).L(0, g.H).L(0, a).Arc(a, a, 180, 90).Z(); g.T(a * .29, a * .29, g.W - b / 2, g.H); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000), Hd(1, g => Pt(g.W - g.S * g.P(1, 0, .5), 0), 0, 50000));
        D("round1Rect", "四角形: 1 つの角を丸める", V(16667), g => { double r = g.S * g.P(0, 0, .5); g.M(0, 0).L(g.W - r, 0).Arc(r, r, 270, 90).L(g.W, g.H).L(0, g.H).Z(); g.T(0, 0, g.W - r * .29, g.H); }, Hd(0, g => Pt(g.W - g.S * g.P(0, 0, .5), 0), 0, 50000));
        D("round2SameRect", "四角形: 上の 2 つの角を丸める", V(16667, 0), g => { double a = g.S * g.P(0, 0, .5), b = g.S * g.P(1, 0, .5), i = Math.Max(a, b) * .29; g.M(a, 0).L(g.W - a, 0).Arc(a, a, 270, 90).L(g.W, g.H - b).Arc(b, b, 0, 90).L(b, g.H).Arc(b, b, 90, 90).L(0, a).Arc(a, a, 180, 90).Z(); g.T(i, a * .29, g.W - i, g.H - b * .29); }, Hd(0, g => Pt(g.W - g.S * g.P(0, 0, .5), 0), 0, 50000), Hd(1, g => Pt(g.W - g.S * g.P(1, 0, .5), g.H), 0, 50000));
        D("round2DiagRect", "四角形: 対角を丸める", V(16667, 0), g => { double a = g.S * g.P(0, 0, .5), b = g.S * g.P(1, 0, .5), i = Math.Max(a, b) * .29; g.M(a, 0).L(g.W - b, 0).Arc(b, b, 270, 90).L(g.W, g.H - a).Arc(a, a, 0, 90).L(b, g.H).Arc(b, b, 90, 90).L(0, a).Arc(a, a, 180, 90).Z(); g.T(i, i, g.W - i, g.H - i); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000), Hd(1, g => Pt(g.W - g.S * g.P(1, 0, .5), 0), 0, 50000));

        // ---- basic ----
        group = "基本図形";
        D("ellipse", "楕円", null, g => { g.Ell(0, 0, g.W, g.H); double i = .146447; g.T(g.W * i, g.H * i, g.W * (1 - i), g.H * (1 - i)); });
        D("triangle", "二等辺三角形", V(50000), g => { double x = g.W * g.P(0); g.Poly(0, g.H, x, 0, g.W, g.H); g.T(x / 2, g.H / 2, x / 2 + g.W / 2, g.H); }, Hd(0, g => Pt(g.W * g.P(0), 0)));
        D("rtTriangle", "直角三角形", null, g => { g.Poly(0, g.H, 0, 0, g.W, g.H); g.T(g.W / 12, g.H * 7 / 12, g.W * 7 / 12, g.H * 11 / 12); });
        D("parallelogram", "平行四辺形", V(25000), g => { double d = Math.Min(g.W, g.S * g.A[0] / 1e5); g.Poly(0, g.H, d, 0, g.W, 0, g.W - d, g.H); double i = .5 * d / Math.Max(1, g.W) * 5 / 6 + 1 / 12.0; g.T(g.W * i, g.H * i, g.W * (1 - i), g.H * (1 - i)); }, Hd(0, g => Pt(Math.Min(g.W, g.S * g.A[0] / 1e5), 0), 0, 800000));
        D("trapezoid", "台形", V(25000), g => { double d = Math.Min(g.W / 2, g.S * g.A[0] / 1e5); g.Poly(0, g.H, d, 0, g.W - d, 0, g.W, g.H); g.T(d * 2 / 3, g.H * d * 2 / 3 / Math.Max(1, g.W), g.W - d * 2 / 3, g.H); }, Hd(0, g => Pt(Math.Min(g.W / 2, g.S * g.A[0] / 1e5), 0), 0, 400000));
        D("nonIsoscelesTrapezoid", null, V(25000, 25000), g => { double a = g.S * g.A[0] / 1e5, b = g.S * g.A[1] / 1e5; g.Poly(0, g.H, a, 0, g.W - b, 0, g.W, g.H); }, Hd(0, g => Pt(g.S * g.A[0] / 1e5, 0), 0, 400000), Hd(1, g => Pt(g.W - g.S * g.A[1] / 1e5, 0), 0, 400000));
        D("diamond", "ひし形", null, g => { g.Poly(0, g.H / 2, g.W / 2, 0, g.W, g.H / 2, g.W / 2, g.H); g.T(g.W / 4, g.H / 4, g.W * .75, g.H * .75); });
        Regular("pentagon", "五角形", 5, 1.05146, 1.10557);
        D("hexagon", "六角形", V(25000, 115470), g => { double d = Math.Min(g.W / 2, g.S * g.A[0] / 1e5), dy = g.H / 2 * g.A[1] / 1e5 * Sin(60); g.Poly(0, g.H / 2, d, g.H / 2 - dy, g.W - d, g.H / 2 - dy, g.W, g.H / 2, g.W - d, g.H / 2 + dy, d, g.H / 2 + dy); g.T(d * .75, g.H * .14, g.W - d * .75, g.H * .86); }, Hd(0, g => Pt(Math.Min(g.W / 2, g.S * g.A[0] / 1e5), 0), 0, 400000));
        Regular("heptagon", "七角形", 7, 1.02572, 1.05210);
        D("octagon", "八角形", V(29289), g => { double d = g.S * g.P(0, 0, .5); g.Poly(0, d, d, 0, g.W - d, 0, g.W, d, g.W, g.H - d, g.W - d, g.H, d, g.H, 0, g.H - d); g.T(d / 2, d / 2, g.W - d / 2, g.H - d / 2); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000));
        D("decagon", "十角形", null, g => { for (int i = 0; i < 10; i++) { double a = 180 + 36 * i, x = g.W / 2 * (1 + Cos(a)), y = g.H / 2 * (1 + 1.05146 * Sin(a)); if (i == 0) g.M(x, y); else g.L(x, y); } g.Z(); g.T(g.W * .1, g.H * .2, g.W * .9, g.H * .8); });
        D("dodecagon", "十二角形", null, g => { double w = g.W / 21600, h = g.H / 21600; g.Poly(0, 7906 * h, 2894 * w, 2894 * h, 7906 * w, 0, 13694 * w, 0, 18706 * w, 2894 * h, g.W, 7906 * h, g.W, 13694 * h, 18706 * w, 18706 * h, 13694 * w, g.H, 7906 * w, g.H, 2894 * w, 18706 * h, 0, 13694 * h); g.T(2894 * w, 2894 * h, 18706 * w, 18706 * h); });
        D("pie", "部分円", V(0, 16200000), g =>
        {
            double a = g.Deg(0), b = g.Deg(1), sw = b - a; if (sw <= 0) sw += 360;
            double p = Math.Atan2(g.W / 2 * Sin(a), g.H / 2 * Cos(a));
            g.M(g.W / 2 + g.W / 2 * Math.Cos(p), g.H / 2 + g.H / 2 * Math.Sin(p)).Arc(g.W / 2, g.H / 2, a, sw).L(g.W / 2, g.H / 2).Z();
            g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854);
        }, Ang(0), Ang(1));
        D("chord", "弦", V(2700000, 16200000), g =>
        {
            double a = g.Deg(0), sw = g.Deg(1) - a; if (sw <= 0) sw += 360;
            var s = OnEllipse(g, a); g.M(s.X, s.Y).Arc(g.W / 2, g.H / 2, a, sw).Z();
            g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854);
        }, Ang(0), Ang(1));
        D("teardrop", "涙形", V(100000), g =>
        {
            double k = g.A[0] / 1e5, x = g.W / 2 + g.W / 2 * k, y = g.H / 2 - g.H / 2 * k;
            g.M(0, g.H / 2).Arc(g.W / 2, g.H / 2, 180, 90).Q((g.W / 2 + x) / 2, 0, x, y).Q(g.W, (g.H / 2 + y) / 2, g.W, g.H / 2).Arc(g.W / 2, g.H / 2, 0, 90).Arc(g.W / 2, g.H / 2, 90, 90).Z();
            g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854);
        }, Hd(0, g => Pt(g.W / 2 + g.W / 2 * g.A[0] / 1e5, g.H / 2 - g.H / 2 * g.A[0] / 1e5), 0, 200000));
        D("frame", "フレーム", V(12500), g => { double d = g.S * g.P(0, 0, .5); g.Rect(0, 0, g.W, g.H).Poly(d, d, d, g.H - d, g.W - d, g.H - d, g.W - d, d); g.T(d, d, g.W - d, g.H - d); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000));
        D("halfFrame", "フレーム (半分)", V(33333, 33333), g => { double a = g.S * g.P(0, 0, 9), b = g.S * g.P(1, 0, 9), x2 = g.W - a * g.W / Math.Max(1, g.H), y2 = g.H - b * g.H / Math.Max(1, g.W); g.Poly(0, 0, g.W, 0, x2, a, b, a, b, y2, 0, g.H); g.T(0, 0, x2, a); }, Hd(0, g => Pt(g.W * .8, g.S * g.P(0, 0, 9))), Hd(1, g => Pt(g.S * g.P(1, 0, 9), g.H * .8)));
        D("corner", "L 字", V(50000, 50000), g => { double a = g.S * g.P(0, 0, 9), b = g.S * g.P(1, 0, 9); g.Poly(0, 0, b, 0, b, g.H - a, g.W, g.H - a, g.W, g.H, 0, g.H); g.T(0, g.H - a, g.W, g.H); }, Hd(0, g => Pt(0, g.H - g.S * g.P(0, 0, 9))), Hd(1, g => Pt(g.S * g.P(1, 0, 9), 0)));
        D("diagStripe", "斜め縞", V(50000), g => { double k = g.P(0); g.Poly(0, g.H * k, g.W * k, 0, g.W, 0, 0, g.H); g.T(0, 0, g.W * (k + 1) / 2, g.H * (k + 1) / 2); }, Hd(0, g => Pt(0, g.H * g.P(0))));
        D("plus", "十字形", V(25000), g => { double d = g.S * g.P(0, 0, .5); g.Poly(0, d, d, d, d, 0, g.W - d, 0, g.W - d, d, g.W, d, g.W, g.H - d, g.W - d, g.H - d, g.W - d, g.H, d, g.H, d, g.H - d, 0, g.H - d); if (g.W > g.H) g.T(0, d, g.W, g.H - d); else g.T(d, 0, g.W - d, g.H); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000));
        D("plaque", "ブローチ", V(16667), g => { double r = g.S * g.P(0, 0, .5), i = r * .70711; g.M(0, r).Arc(r, r, 90, -90).L(g.W - r, 0).Arc(r, r, 180, -90).L(g.W, g.H - r).Arc(r, r, 270, -90).L(r, g.H).Arc(r, r, 0, -90).Z(); g.T(i, i, g.W - i, g.H - i); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000));
        D("can", "円柱", V(25000), g =>
        {
            double r = g.S * g.P(0, 0, .5) / 2 * Math.Min(2, g.H / Math.Max(1, g.S));
            r = Math.Min(r, g.H / 4 * 2);
            g.New(PathFill.Norm, false).M(0, r).Arc(g.W / 2, r, 180, -180).L(g.W, g.H - r).Arc(g.W / 2, r, 0, 180).Z();
            g.New(PathFill.Lighten, false).M(0, r).Arc(g.W / 2, r, 180, 180).Arc(g.W / 2, r, 0, 180).Z();
            g.New(PathFill.None).M(g.W, r).Arc(g.W / 2, r, 0, 180).Arc(g.W / 2, r, 180, 180).L(g.W, g.H - r).Arc(g.W / 2, r, 0, 180).L(0, r);
            g.T(0, r * 2, g.W, g.H - r);
        }, Hd(0, g => Pt(g.W / 2, g.S * g.P(0, 0, .5)), 0, 50000));
        D("cube", "直方体", V(25000), g =>
        {
            double d = g.S * g.P(0), x = g.W - d;
            g.New(PathFill.Norm, false).Rect(0, d, x, g.H - d);
            g.New(PathFill.DarkenLess, false).Poly(x, d, g.W, 0, g.W, g.H - d, x, g.H);
            g.New(PathFill.LightenLess, false).Poly(0, d, d, 0, g.W, 0, x, d);
            g.New(PathFill.None).M(0, d).L(d, 0).L(g.W, 0).L(g.W, g.H - d).L(x, g.H).L(0, g.H).Z().M(0, d).L(x, d).L(g.W, 0).M(x, d).L(x, g.H);
            g.T(0, d, x, g.H);
        }, Hd(0, g => Pt(0, g.S * g.P(0))));
        D("bevel", "額縁", V(12500), g =>
        {
            double d = g.S * g.P(0, 0, .5), x = g.W - d, y = g.H - d;
            g.New(PathFill.Norm, false).Rect(d, d, g.W - 2 * d, g.H - 2 * d);
            g.New(PathFill.LightenLess, false).Poly(0, 0, g.W, 0, x, d, d, d);
            g.New(PathFill.DarkenLess, false).Poly(0, g.H, d, y, x, y, g.W, g.H);
            g.New(PathFill.Lighten, false).Poly(0, 0, d, d, d, y, 0, g.H);
            g.New(PathFill.Darken, false).Poly(g.W, 0, g.W, g.H, x, y, x, d);
            g.New(PathFill.None).Rect(0, 0, g.W, g.H).Rect(d, d, g.W - 2 * d, g.H - 2 * d).M(0, 0).L(d, d).M(0, g.H).L(d, y).M(g.W, 0).L(x, d).M(g.W, g.H).L(x, y);
            g.T(d, d, x, y);
        }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), 0), 0, 50000));
        D("donut", "円: 塗りつぶしなし", V(25000), g => { double d = g.S * g.P(0, 0, .5); g.Ell(0, 0, g.W, g.H).Ell(d, d, g.W - 2 * d, g.H - 2 * d, true); g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854); }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), g.H / 2), 0, 50000));
        D("noSmoking", "禁止マーク", V(18750), g =>
        {
            double d = g.S * g.P(0, 0, .5), rx = g.W / 2 - d, ry = g.H / 2 - d;
            double ang = Math.Atan2(g.H, g.W) * 180 / Math.PI, half = Math.Asin(Math.Min(1, d / 2 / Math.Max(1, Math.Min(rx, ry)))) * 180 / Math.PI;
            g.Ell(0, 0, g.W, g.H);
            foreach (var o in new[] { 0.0, 180.0 })
            {
                double s = ang + o + half, sw = 180 - 2 * half, t = Math.Atan2(rx * Sin(s), ry * Cos(s));
                g.M(g.W / 2 + rx * Math.Cos(t + 0), g.H / 2 + ry * Math.Sin(t));
                double e = s + sw, te = Math.Atan2(rx * Sin(e), ry * Cos(e));
                // drawn counter clockwise so that the area becomes a hole
                g.M(g.W / 2 + rx * Math.Cos(te), g.H / 2 + ry * Math.Sin(te)).Arc(rx, ry, e, -sw).Z();
            }
            g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854);
        }, Hd(0, g => Pt(g.S * g.P(0, 0, .5), g.H / 2), 0, 50000));
        D("blockArc", "アーチ", V(10800000, 0, 25000), g =>
        {
            double a = g.Deg(0), sw = g.Deg(1) - a; if (sw <= 0) sw += 360;
            double d = g.S * g.P(2, 0, .5), rx = g.W / 2, ry = g.H / 2, ix = rx - d, iy = ry - d;
            var s = OnEllipse(g, a); double e = a + sw, te = Math.Atan2(ix * Sin(e), iy * Cos(e));
            g.M(s.X, s.Y).Arc(rx, ry, a, sw).L(rx + ix * Math.Cos(te), ry + iy * Math.Sin(te)).Arc(ix, iy, e, -sw).Z();
        }, Ang(0), Ang(1), Hd(2, g => { var p = OnEllipse(g, g.Deg(1)); double k = 1 - 2 * g.P(2, 0, .5); return Pt(g.W / 2 + (p.X - g.W / 2) * k, g.H / 2 + (p.Y - g.H / 2) * k); }, 0, 50000));
        D("foldedCorner", "四角形: メモ", V(16667), g =>
        {
            double d = g.S * g.P(0, 0, .5), x = g.W - d, y = g.H - d, k = d / 5;
            g.New(PathFill.Norm, false).Poly(0, 0, g.W, 0, g.W, y, x, g.H, 0, g.H);
            g.New(PathFill.DarkenLess, false).Poly(x, g.H, x + k, y + k, g.W, y);
            g.New(PathFill.None).M(x, g.H).L(x + k, y + k).L(g.W, y).L(x, g.H).L(0, g.H).L(0, 0).L(g.W, 0).L(g.W, y);
            g.T(0, 0, g.W, y);
        }, Hd(0, g => Pt(g.W - g.S * g.P(0, 0, .5), g.H), 0, 50000));
        D("smileyFace", "スマイル", V(4653), g =>
        {
            double w = g.W / 21600, h = g.H / 21600, m = g.H * g.A[0] / 1e5, y = 16515 * h;
            g.New(PathFill.Norm, false).Ell(0, 0, g.W, g.H);
            g.New(PathFill.DarkenLess).Ell(6200 * w, 6450 * h, 2250 * w, 2250 * h).Ell(13150 * w, 6450 * h, 2250 * w, 2250 * h);
            g.New(PathFill.None).M(4969 * w, y - m).Q(g.W / 2, y + 3 * m, 16640 * w, y - m);
            g.New(PathFill.None).Ell(0, 0, g.W, g.H);
            g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854);
        }, Hd(0, g => Pt(g.W / 2, g.H * 16515 / 21600 + g.H * g.A[0] / 1e5), -4653, 4653));
        D("heart", "ハート", null, g => { double w = g.W, h = g.H; g.M(w / 2, h / 4).C(w * 35 / 48, -h / 3, w * 59 / 48 + w / 4, h / 4, w / 2, h).C(w / 2 - w * 35 / 48 - w / 4, h / 4, w * 13 / 48, -h / 3, w / 2, h / 4).Z(); g.T(w / 6, h / 4, w * 5 / 6, h * 2 / 3); });
        D("lightningBolt", "稲妻", null, g => { double w = g.W / 21600, h = g.H / 21600; g.Poly(8472 * w, 0, 12860 * w, 6080 * h, 11050 * w, 6797 * h, 16577 * w, 12007 * h, 14767 * w, 12877 * h, 21600 * w, 21600 * h, 10012 * w, 14915 * h, 12222 * w, 13987 * h, 5022 * w, 9705 * h, 7602 * w, 8382 * h, 0, 3890 * h); g.T(8757 * w, 7437 * h, 13917 * w, 14277 * h); });
        D("sun", "太陽", V(25000), g =>
        {
            double r = .5 - g.P(0, .125, .46875);
            Point At(double k, double a) => new(g.W / 2 + g.W * k * Cos(a), g.H / 2 + g.H * k * Sin(a));
            for (int i = 0; i < 8; i++) { Point a = At(.5, 45 * i), b = At(r * 1.18, 45 * i - 13), c = At(r * 1.18, 45 * i + 13); g.Poly(a.X, a.Y, b.X, b.Y, c.X, c.Y); }
            g.Ell(g.W * (.5 - r), g.H * (.5 - r), g.W * 2 * r, g.H * 2 * r); double q = r * .7071; g.T(g.W * (.5 - q), g.H * (.5 - q), g.W * (.5 + q), g.H * (.5 + q));
        }, Hd(0, g => Pt(g.W * g.P(0, .125, .46875), g.H / 2), 12500, 46875));
        D("moon", "月", V(50000), g => { double k = g.P(0, 0, .875), x = g.W * k; double r = g.W - x; double iw = (r * r + g.H * g.H / 4) / (2 * Math.Max(1e-3, r)); double a = Math.Asin(Math.Min(1, g.H / 2 / iw)) * 180 / Math.PI; g.M(g.W, g.H).Arc(g.W, g.H / 2, 90, 180).Arc(iw, iw, 180 + a, -2 * a).Z(); g.T(g.W * .2, g.H * .2, x, g.H * .8); }, Hd(0, g => Pt(g.W * g.P(0, 0, .875), g.H / 2), 0, 87500));
        D("cloud", "雲", null, g =>
        {
            CloudPath(g, g.W, g.H);
            g.New(PathFill.None);
            double X(double v) => v * g.W / 43200;
            double Y(double v) => v * g.H / 43200;
            void S(double x, double y, double rx, double ry, double st, double sw) => g.M(X(x), Y(y)).Arc(X(rx), Y(ry), st, sw);
            S(4693, 26177, 4345, 5945, 87.0, 35.0); S(6928, 34899, 4360, 5918, 72.6, 27.0); S(16478, 39090, 6752, 9215, 130.0, 12.5); S(28827, 34751, 6752, 9215, 22.5, 13.5); S(34129, 22954, 5785, 7867, -50.0, 60.0); S(41798, 15354, 5333, 7273, 17.5, 37.0); S(38324, 5426, 4857, 6595, 0, 14.0); S(29078, 3952, 4857, 6595, -144.0, 14.0); S(22141, 4720, 4365, 5945, -163.0, 14.0); S(14000, 5192, 6753, 9190, -56.0, 13.5); S(4127, 15789, 6753, 9190, 169.5, 8.0);
            g.T(X(2977 * 2), Y(3262 * 2), X(17087 * 2), Y(17337 * 2));
        });
        D("arc", "円弧", V(16200000, 0), g => { double a = g.Deg(0), sw = g.Deg(1) - a; if (sw <= 0) sw += 360; var s = OnEllipse(g, a); g.New(PathFill.Norm, false).M(s.X, s.Y).Arc(g.W / 2, g.H / 2, a, sw).L(g.W / 2, g.H / 2).Z(); g.New(PathFill.None).M(s.X, s.Y).Arc(g.W / 2, g.H / 2, a, sw); }, Ang(0), Ang(1));
        D("bracketPair", "大かっこ", V(16667), g => { double r = g.S * g.P(0, 0, .5); g.New(PathFill.Norm, false).RRect(0, 0, g.W, g.H, r); g.New(PathFill.None).M(r, g.H).Arc(r, r, 90, 90).L(0, r).Arc(r, r, 180, 90).M(g.W - r, 0).Arc(r, r, 270, 90).L(g.W, g.H - r).Arc(r, r, 0, 90); g.T(r * .29, r * .29, g.W - r * .29, g.H - r * .29); }, Hd(0, g => Pt(0, g.S * g.P(0, 0, .5)), 0, 50000));
        D("bracePair", "中かっこ", V(8333), g =>
        {
            double r = g.S * g.P(0, 0, .25), y = g.H / 2;
            void Side(bool close) { g.M(2 * r, g.H).Arc(r, r, 90, 90).L(r, y + r).Arc(r, r, 0, -90).Arc(r, r, 90, -90).L(r, r).Arc(r, r, 180, 90); if (!close) g.M(g.W - 2 * r, 0); else g.L(g.W - 2 * r, 0); g.Arc(r, r, 270, 90).L(g.W - r, y - r).Arc(r, r, 180, -90).Arc(r, r, 270, -90).L(g.W - r, g.H - r).Arc(r, r, 0, 90); if (close) g.Z(); }
            g.New(PathFill.Norm, false); Side(true); g.New(PathFill.None); Side(false); g.T(r * 1.3, r * .29, g.W - r * 1.3, g.H - r * .29);
        }, Hd(0, g => Pt(g.S * g.P(0, 0, .25), g.S * g.P(0, 0, .25)), 0, 25000));
        D("leftBracket", "左大かっこ", V(8333), g => { double r = Math.Min(g.H / 2, g.S * g.A[0] / 1e5); g.New(PathFill.Norm, false).M(g.W, g.H).Arc(g.W, r, 90, 90).L(0, r).Arc(g.W, r, 180, 90).Z(); g.New(PathFill.None).M(g.W, g.H).Arc(g.W, r, 90, 90).L(0, r).Arc(g.W, r, 180, 90); g.T(g.W * .29, r * .29, g.W, g.H - r * .29); }, Hd(0, g => Pt(0, Math.Min(g.H / 2, g.S * g.A[0] / 1e5)), 0, 400000));
        D("rightBracket", "右大かっこ", V(8333), g => { double r = Math.Min(g.H / 2, g.S * g.A[0] / 1e5); g.New(PathFill.Norm, false).M(0, 0).Arc(g.W, r, 270, 90).L(g.W, g.H - r).Arc(g.W, r, 0, 90).Z(); g.New(PathFill.None).M(0, 0).Arc(g.W, r, 270, 90).L(g.W, g.H - r).Arc(g.W, r, 0, 90); g.T(0, r * .29, g.W * .71, g.H - r * .29); }, Hd(0, g => Pt(g.W, Math.Min(g.H / 2, g.S * g.A[0] / 1e5)), 0, 400000));
        D("leftBrace", "左中かっこ", V(8333, 50000), g => Brace(g, false), Hd(0, g => Pt(g.W / 2, BraceR(g)), 0, 200000), Hd(1, g => Pt(0, g.H * g.P(1))));
        D("rightBrace", "右中かっこ", V(8333, 50000), g => Brace(g, true), Hd(0, g => Pt(g.W / 2, BraceR(g)), 0, 200000), Hd(1, g => Pt(g.W, g.H * g.P(1))));

        // ---- arrows ----
        group = "ブロック矢印";
        Four("Arrow", new[] { "矢印: 右", "矢印: 下", "矢印: 左", "矢印: 上" }, V(50000, 50000), g =>
        {
            double dy = g.H * g.P(0) / 2, dx = Math.Min(g.W, g.S * g.A[1] / 1e5), x = g.W - dx, c = g.H / 2;
            g.Poly(0, c - dy, x, c - dy, x, 0, g.W, c, x, g.H, x, c + dy, 0, c + dy); g.T(0, c - dy, x + dy * dx / Math.Max(1, g.H / 2), c + dy);
        }, Hd(0, g => Pt(0, g.H / 2 - g.H * g.P(0) / 2)), Hd(1, g => Pt(g.W - Math.Min(g.W, g.S * g.A[1] / 1e5), 0), 0, 800000));
        D("leftRightArrow", "矢印: 左右", V(50000, 50000), LeftRight, Hd(0, g => Pt(g.W / 2, g.H / 2 - g.H * g.P(0) / 2)), Hd(1, g => Pt(Math.Min(g.W / 2, g.S * g.A[1] / 1e5), 0), 0, 400000));
        D("upDownArrow", "矢印: 上下", V(50000, 50000), g => Turn(g, 1, LeftRight), TurnH(1, new[] { Hd(0, g => Pt(g.W / 2, g.H / 2 - g.H * g.P(0) / 2)), Hd(1, g => Pt(Math.Min(g.W / 2, g.S * g.A[1] / 1e5), 0), 0, 400000) }));
        D("quadArrow", "矢印: 四方向", V(22500, 22500, 22500), g =>
        {
            double b = g.P(1, 0, .5), a = Math.Min(g.P(0), b * 2), c = Math.Min(g.P(2), (1 - 2 * b) / 2), d1 = g.S * a / 2, d2 = g.S * b, h = g.S * c, x = g.W / 2, y = g.H / 2;
            g.Poly(0, y, h, y - d2, h, y - d1, x - d1, y - d1, x - d1, h, x - d2, h, x, 0, x + d2, h, x + d1, h, x + d1, y - d1, g.W - h, y - d1, g.W - h, y - d2, g.W, y, g.W - h, y + d2, g.W - h, y + d1, x + d1, y + d1, x + d1, g.H - h, x + d2, g.H - h, x, g.H, x - d2, g.H - h, x - d1, g.H - h, x - d1, y + d1, h, y + d1, h, y + d2);
            g.T(h * d1 / Math.Max(1, d2), y - d1, g.W - h * d1 / Math.Max(1, d2), y + d1);
        }, Hd(0, g => Pt(g.W / 2 - g.S * g.A[0] / 2e5, g.S * g.A[2] / 1e5)), Hd(1, g => Pt(g.W / 2 - g.S * g.A[1] / 1e5, 0), 0, 50000), Hd(2, g => Pt(g.W, g.S * g.A[2] / 1e5), 0, 50000));
        D("leftRightUpArrow", "矢印: 三方向", V(25000, 25000, 25000), g =>
        {
            double b = g.P(1, 0, .5), a = Math.Min(g.P(0), b * 2), c = g.P(2, 0, 1 - 2 * b > 0 ? .5 : .25), d1 = g.S * a / 2, d2 = g.S * b, h = g.S * c, x = g.W / 2, y = g.H - d2;
            g.Poly(0, y, h, y - d2, h, y - d1, x - d1, y - d1, x - d1, h, x - d2, h, x, 0, x + d2, h, x + d1, h, x + d1, y - d1, g.W - h, y - d1, g.W - h, y - d2, g.W, y, g.W - h, g.H, g.W - h, y + d1, h, y + d1, h, g.H);
            g.T(h * d1 / Math.Max(1, d2), y - d1, g.W - h * d1 / Math.Max(1, d2), y + d1);
        }, Hd(0, g => Pt(g.W / 2 - g.S * g.A[0] / 2e5, g.S * g.A[2] / 1e5)), Hd(1, g => Pt(g.W / 2 - g.S * g.A[1] / 1e5, 0), 0, 50000), Hd(2, g => Pt(g.W, g.S * g.A[2] / 1e5), 0, 50000));
        D("bentArrow", "矢印: 折線", V(25000, 25000, 25000, 43750), g =>
        {
            double th = g.S * g.P(0), aw = g.S * g.P(1, 0, .5), ah = g.S * g.P(2, 0, .5), bd = Math.Min(g.S * g.A[3] / 1e5, Math.Min(g.W - ah, g.H - aw + th / 2)), bd2 = Math.Max(0, bd - th), x = g.W - ah, y1 = aw - th / 2;
            g.M(0, g.H).L(0, y1 + bd).Arc(bd, bd, 180, 90).L(x, y1).L(x, 0).L(g.W, aw).L(x, 2 * aw).L(x, y1 + th).L(th + bd2, y1 + th).Arc(bd2, bd2, 270, -90).L(th, g.H).Z();
        }, Hd(0, g => Pt(g.S * g.P(0), g.H)), Hd(1, g => Pt(g.W - g.S * g.A[2] / 1e5, 2 * g.S * g.A[1] / 1e5), 0, 50000), Hd(2, g => Pt(g.W - g.S * g.A[2] / 1e5, 0), 0, 50000), Hd(3, g => Pt(g.S * g.A[3] / 1e5, 0)));
        D("uturnArrow", "矢印: U ターン", V(25000, 25000, 25000, 43750, 75000), g =>
        {
            double th = g.S * g.P(0), aw = g.S * g.P(1, 0, .5), ah = g.S * g.P(2), y5 = g.H * g.P(4), x9 = g.W - aw + th / 2, bd = Math.Min(g.S * g.A[3] / 1e5, Math.Min(x9 / 2, y5)), bd2 = Math.Max(0, bd - th), y4 = y5 - ah, x8 = g.W - 2 * aw;
            g.M(0, g.H).L(0, bd).Arc(bd, bd, 180, 90).L(x9 - bd, 0).Arc(bd, bd, 270, 90).L(x9, y4).L(g.W, y4).L(g.W - aw, y5).L(x8, y4).L(x9 - th, y4).L(x9 - th, th + bd2).Arc(bd2, bd2, 0, -90).L(th + bd2, th).Arc(bd2, bd2, 270, -90).L(th, g.H).Z();
        }, Hd(0, g => Pt(g.S * g.P(0), g.H)), Hd(1, g => Pt(g.W - 2 * g.S * g.A[1] / 1e5, g.H * g.P(4) - g.S * g.A[2] / 1e5), 0, 50000), Hd(3, g => Pt(g.S * g.A[3] / 1e5, 0)), Hd(4, g => Pt(g.W - g.S * g.A[1] / 1e5, g.H * g.P(4))));
        D("leftUpArrow", "矢印: 二方向", V(25000, 25000, 25000), g =>
        {
            double b = g.P(1, 0, .5), th = g.S * Math.Min(g.P(0), 2 * b), aw = g.S * b, h = g.S * g.P(2, 0, 1 - 2 * b), x = g.W - aw, y = g.H - aw, t = th / 2;
            g.Poly(0, y, h, g.H - 2 * aw, h, y - t, x - t, y - t, x - t, h, g.W - 2 * aw, h, x, 0, g.W, h, x + t, h, x + t, y + t, h, y + t, h, g.H);
        }, Hd(0, g => Pt(g.W - g.S * g.A[1] / 1e5 - g.S * g.A[0] / 2e5, g.H * .5)), Hd(1, g => Pt(g.W - 2 * g.S * g.A[1] / 1e5, 0), 0, 50000), Hd(2, g => Pt(g.W, g.S * g.A[2] / 1e5)));
        D("bentUpArrow", "矢印: 上向き折線", V(25000, 25000, 25000), g =>
        {
            double th = g.S * g.P(0, 0, .5), aw = g.S * g.P(1, 0, .5), h = g.S * g.P(2, 0, .5), x = g.W - aw;
            g.Poly(0, g.H - th, x - th / 2, g.H - th, x - th / 2, h, g.W - 2 * aw, h, x, 0, g.W, h, x + th / 2, h, x + th / 2, g.H, 0, g.H); g.T(0, g.H - th, x + th / 2, g.H);
        }, Hd(0, g => Pt(0, g.H - g.S * g.P(0, 0, .5)), 0, 50000), Hd(1, g => Pt(g.W - 2 * g.S * g.A[1] / 1e5, 0), 0, 50000), Hd(2, g => Pt(g.W, g.S * g.A[2] / 1e5), 0, 50000));
        D("curvedRightArrow", "矢印: 右カーブ", V(25000, 50000, 25000), g => Curved(g, 0));
        D("curvedLeftArrow", "矢印: 左カーブ", V(25000, 50000, 25000), g => Curved(g, 1));
        D("curvedUpArrow", "矢印: 上カーブ", V(25000, 50000, 25000), g => Curved(g, 2));
        D("curvedDownArrow", "矢印: 下カーブ", V(25000, 50000, 25000), g => Curved(g, 3));
        D("stripedRightArrow", "矢印: ストライプ", V(50000, 50000), g => { double dy = g.H * g.P(0) / 2, x = g.W - Math.Min(g.W * .84, g.S * g.A[1] / 1e5), c = g.H / 2, u = g.S / 32; g.Rect(0, c - dy, u, 2 * dy).Rect(2 * u, c - dy, 2 * u, 2 * dy).Poly(5 * u, c - dy, x, c - dy, x, 0, g.W, c, x, g.H, x, c + dy, 5 * u, c + dy); g.T(5 * u, c - dy, x, c + dy); }, Hd(0, g => Pt(g.S / 6.4, g.H / 2 - g.H * g.P(0) / 2)), Hd(1, g => Pt(g.W - g.S * g.A[1] / 1e5, 0), 0, 400000));
        D("notchedRightArrow", "矢印: V 字型", V(50000, 50000), g => { double dy = g.H * g.P(0) / 2, dx = Math.Min(g.W, g.S * g.A[1] / 1e5), x = g.W - dx, c = g.H / 2, n = dy * dx / Math.Max(1, c); g.Poly(0, c - dy, x, c - dy, x, 0, g.W, c, x, g.H, x, c + dy, 0, c + dy, n, c); g.T(n, c - dy, g.W - n, c + dy); }, Hd(0, g => Pt(0, g.H / 2 - g.H * g.P(0) / 2)), Hd(1, g => Pt(g.W - g.S * g.A[1] / 1e5, 0), 0, 400000));
        D("homePlate", "矢印: 五方向", V(50000), g => { double x = g.W - Math.Min(g.W, g.S * g.A[0] / 1e5); g.Poly(0, 0, x, 0, g.W, g.H / 2, x, g.H, 0, g.H); g.T(0, 0, (x + g.W) / 2, g.H); }, Hd(0, g => Pt(g.W - Math.Min(g.W, g.S * g.A[0] / 1e5), 0), 0, 400000));
        D("chevron", "矢印: 山形", V(50000), g => { double d = Math.Min(g.W, g.S * g.A[0] / 1e5), x = g.W - d; g.Poly(0, 0, x, 0, g.W, g.H / 2, x, g.H, 0, g.H, d, g.H / 2); g.T(Math.Min(d, x), 0, Math.Max(d, x), g.H); }, Hd(0, g => Pt(g.W - Math.Min(g.W, g.S * g.A[0] / 1e5), 0), 0, 400000));
        Four("ArrowCallout", new[] { "吹き出し: 右矢印", "吹き出し: 下矢印", "吹き出し: 左矢印", "吹き出し: 上矢印" }, V(25000, 25000, 25000, 64977), g =>
        {
            double t = g.S * g.P(0) / 2, a = g.S * g.P(1, 0, .5), h = g.S * g.A[2] / 1e5, x2 = g.W * g.P(3), x = g.W - h, c = g.H / 2;
            g.Poly(0, 0, x2, 0, x2, c - t, x, c - t, x, c - a, g.W, c, x, c + a, x, c + t, x2, c + t, x2, g.H, 0, g.H); g.T(0, 0, x2, g.H);
        }, Hd(0, g => Pt(g.W - g.S * g.A[2] / 1e5, g.H / 2 - g.S * g.P(0) / 2)), Hd(1, g => Pt(g.W, g.H / 2 - g.S * g.P(1, 0, .5)), 0, 50000), Hd(2, g => Pt(g.W - g.S * g.A[2] / 1e5, 0)), Hd(3, g => Pt(g.W * g.P(3), g.H)));
        D("leftRightArrowCallout", "吹き出し: 左右矢印", V(25000, 25000, 25000, 48123), LrCallout, Hd(3, g => Pt(g.W / 2 + g.W * g.P(3) / 2, g.H)));
        D("upDownArrowCallout", "吹き出し: 上下矢印", V(25000, 25000, 25000, 48123), g => Turn(g, 1, LrCallout), TurnH(1, new[] { Hd(3, g => Pt(g.W / 2 + g.W * g.P(3) / 2, g.H)) }));
        D("quadArrowCallout", "吹き出し: 四方向矢印", V(18515, 18515, 18515, 48123), g =>
        {
            double t = g.S * g.P(0) / 2, a = g.S * g.P(1, 0, .5), h = g.S * g.P(2, 0, .5), bw = g.W * g.P(3) / 2, bh = g.H * g.P(3) / 2, x = g.W / 2, y = g.H / 2;
            g.Poly(0, y, h, y - a, h, y - t, x - bw, y - t, x - bw, y - bh, x - t, y - bh, x - t, h, x - a, h, x, 0, x + a, h, x + t, h, x + t, y - bh, x + bw, y - bh, x + bw, y - t, g.W - h, y - t, g.W - h, y - a, g.W, y, g.W - h, y + a, g.W - h, y + t, x + bw, y + t, x + bw, y + bh, x + t, y + bh, x + t, g.H - h, x + a, g.H - h, x, g.H, x - a, g.H - h, x - t, g.H - h, x - t, y + bh, x - bw, y + bh, x - bw, y + t, h, y + t, h, y + a);
            g.T(x - bw, y - bh, x + bw, y + bh);
        }, Hd(3, g => Pt(g.W / 2 - g.W * g.P(3) / 2, g.H / 2 - g.H * g.P(3) / 2)));
        D("circularArrow", "矢印: 環状", V(12500, 1142319, 20457681, 10800000, 12500), g => Circular(g, false));
        D("leftCircularArrow", null, V(12500, -1142319, 1142319, 10800000, 12500), g => Circular(g, true));
        D("leftRightCircularArrow", null, V(12500, 1142319, 20457681, 11942319, 12500), g => Circular(g, false));
        D("swooshArrow", null, V(25000, 16667), g => { double h = g.H, w = g.W; g.M(0, h).Q(w * .17, h * .33, w * .75, h * .17).L(w * .72, 0).L(w, h * .2).L(w * .82, h * .5).L(w * .79, h * .33).Q(w * .25, h * .45, 0, h).Z(); });

        // ---- equation ----
        group = "数式図形";
        D("mathPlus", "加算記号", V(23520), g => { double t = g.S * g.P(0, 0, .7349) / 2, x = g.W / 2, y = g.H / 2, dx = g.W * .36745, dy = g.H * .36745; g.Poly(x - dx, y - t, x - t, y - t, x - t, y - dy, x + t, y - dy, x + t, y - t, x + dx, y - t, x + dx, y + t, x + t, y + t, x + t, y + dy, x - t, y + dy, x - t, y + t, x - dx, y + t); }, Hd(0, g => Pt(g.W * .87, g.H / 2 - g.S * g.P(0, 0, .7349) / 2), 0, 73490));
        D("mathMinus", "減算記号", V(23520), g => { double t = g.H * g.P(0) / 2; g.Rect(g.W * .13255, g.H / 2 - t, g.W * .7349, 2 * t); }, Hd(0, g => Pt(g.W * .87, g.H / 2 - g.H * g.P(0) / 2)));
        D("mathMultiply", "乗算記号", V(23520), g =>
        {
            double t = g.S * g.P(0, 0, .51965) / 2, x = g.W / 2, y = g.H / 2, l = Math.Sqrt(g.W * g.W + g.H * g.H), ux = g.W / Math.Max(1, l), uy = g.H / Math.Max(1, l), r = l * .51965 / 2;
            foreach (int s in new[] { 1, -1 }) { double vx = ux * s, vy = uy; g.Poly(x - vx * r - vy * t, y - vy * r + vx * t, x - vx * r + vy * t, y - vy * r - vx * t, x + vx * r + vy * t, y + vy * r - vx * t, x + vx * r - vy * t, y + vy * r + vx * t); }
            Union(g);
        }, Hd(0, g => Pt(g.W / 2, g.H / 2 - g.S * g.P(0, 0, .51965) * .7), 0, 51965));
        D("mathDivide", "除算記号", V(23520, 5880, 11760), g => { double t = g.H * g.P(0, .01, .3675) / 2, r = g.H * g.P(2, .01, .3675), gap = g.H * g.P(1, 0, .3), y = g.H / 2, x = g.W / 2; g.Rect(g.W * .13255, y - t, g.W * .7349, 2 * t).Ell(x - r, y - t - gap - 2 * r, 2 * r, 2 * r).Ell(x - r, y + t + gap, 2 * r, 2 * r); }, Hd(0, g => Pt(g.W * .87, g.H / 2 - g.H * g.P(0, .01, .3675) / 2), 1000, 36745));
        D("mathEqual", "等号", V(23520, 11760), g => { double t = g.H * g.P(0, 0, .36745), d = g.H * g.P(1, 0, .5) / 2; g.Rect(g.W * .13255, g.H / 2 - d - t, g.W * .7349, t).Rect(g.W * .13255, g.H / 2 + d, g.W * .7349, t); }, Hd(0, g => Pt(g.W * .87, g.H / 2 - g.H * g.P(1, 0, .5) / 2 - g.H * g.P(0, 0, .36745)), 0, 36745));
        D("mathNotEqual", "不等号", V(23520, 6600000, 11760), g => { double t = g.H * g.P(0, 0, .5), d = g.H * g.P(2, 0, .5) / 2, a = g.Deg(1), h = g.H * .42, sx = -Cos(a) / Math.Max(.1, Sin(a)) * h, u = t / 2 / Math.Max(.1, Sin(a)), x = g.W / 2; g.Rect(g.W * .13255, g.H / 2 - d - t, g.W * .7349, t).Rect(g.W * .13255, g.H / 2 + d, g.W * .7349, t).Poly(x + sx - u, g.H / 2 - h, x + sx + u, g.H / 2 - h, x - sx + u, g.H / 2 + h, x - sx - u, g.H / 2 + h); Union(g); });

        // ---- flowchart ----
        group = "フローチャート";
        Flow("Process", "処理", g => g.Rect(0, 0, g.W, g.H));
        Flow("AlternateProcess", "代替処理", g => g.RRect(0, 0, g.W, g.H, g.S / 6));
        Flow("Decision", "判断", g => { g.Poly(0, g.H / 2, g.W / 2, 0, g.W, g.H / 2, g.W / 2, g.H); g.T(g.W / 4, g.H / 4, g.W * .75, g.H * .75); });
        Flow("InputOutput", "データ", g => { g.Poly(0, g.H, g.W / 5, 0, g.W, 0, g.W * .8, g.H); g.T(g.W / 5, 0, g.W * .8, g.H); });
        Flow("PredefinedProcess", "定義済み処理", g => { double x = g.W / 8; g.New(PathFill.Norm, false).Rect(0, 0, g.W, g.H); g.New(PathFill.None).M(x, 0).L(x, g.H).M(g.W - x, 0).L(g.W - x, g.H).Rect(0, 0, g.W, g.H); g.T(x, 0, g.W - x, g.H); });
        Flow("InternalStorage", "内部記憶", g => { double x = g.W / 8, y = g.H / 8; g.New(PathFill.Norm, false).Rect(0, 0, g.W, g.H); g.New(PathFill.None).M(x, 0).L(x, g.H).M(0, y).L(g.W, y).Rect(0, 0, g.W, g.H); g.T(x, y, g.W, g.H); });
        Flow("Document", "書類", g => { double w = g.W / 21600, h = g.H / 21600; g.M(0, 0).L(g.W, 0).L(g.W, 17322 * h).C(10800 * w, 17322 * h, 10800 * w, 23922 * h, 0, 20172 * h).Z(); g.T(0, 0, g.W, 17322 * h); });
        Flow("Multidocument", "複数書類", g =>
        {
            double w = g.W / 21600, h = g.H / 21600;
            void P1() => g.M(0, 20782 * h).C(9298 * w, 23542 * h, 9298 * w, 18022 * h, 18595 * w, 18022 * h).L(18595 * w, 3675 * h).L(0, 3675 * h).Z();
            g.New().M(2972 * w, 1815 * h).L(2972 * w, 0).L(g.W, 0).L(g.W, 14392 * h).C(20800 * w, 14392 * h, 20000 * w, 14467 * h, 20000 * w, 14467 * h).L(1532 * w, 14467 * h).L(1532 * w, 1815 * h).Z();
            g.New().M(1532 * w, 3675 * h).L(1532 * w, 1815 * h).L(20000 * w, 1815 * h).L(20000 * w, 16252 * h).C(19298 * w, 16252 * h, 18595 * w, 16352 * h, 18595 * w, 16352 * h).L(1532 * w, 16352 * h).Z();
            g.New(); P1(); g.T(0, 3675 * h, 18595 * w, 18022 * h);
        });
        Flow("Terminator", "端子", g => { double w = g.W / 21600; g.M(3475 * w, 0).L(18125 * w, 0).Arc(3475 * w, g.H / 2, 270, 180).L(3475 * w, g.H).Arc(3475 * w, g.H / 2, 90, 180).Z(); g.T(1018 * w, g.H * .146, 20582 * w, g.H * .854); });
        Flow("Preparation", "準備", g => { g.Poly(0, g.H / 2, g.W / 5, 0, g.W * .8, 0, g.W, g.H / 2, g.W * .8, g.H, g.W / 5, g.H); g.T(g.W / 5, 0, g.W * .8, g.H); });
        Flow("ManualInput", "手操作入力", g => { g.Poly(0, g.H / 5, g.W, 0, g.W, g.H, 0, g.H); g.T(0, g.H / 5, g.W, g.H); });
        Flow("ManualOperation", "手作業", g => { g.Poly(0, 0, g.W, 0, g.W * .8, g.H, g.W / 5, g.H); g.T(g.W / 5, 0, g.W * .8, g.H); });
        Flow("Connector", "結合子", g => { g.Ell(0, 0, g.W, g.H); g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854); });
        Flow("OffpageConnector", "他ページ結合子", g => { g.Poly(0, 0, g.W, 0, g.W, g.H * .8, g.W / 2, g.H, 0, g.H * .8); g.T(0, 0, g.W, g.H * .8); });
        Flow("PunchedCard", "カード", g => { g.Poly(0, g.H / 5, g.W / 5, 0, g.W, 0, g.W, g.H, 0, g.H); g.T(0, g.H / 5, g.W, g.H); });
        Flow("PunchedTape", "せん孔テープ", g => { double w = g.W / 20, h = g.H / 20; g.M(0, 2 * h).Arc(5 * w, 2 * h, 180, -180).Arc(5 * w, 2 * h, 180, 180).L(g.W, 18 * h).Arc(5 * w, 2 * h, 0, -180).Arc(5 * w, 2 * h, 0, 180).Z(); g.T(0, 4 * h, g.W, 16 * h); });
        Flow("SummingJunction", "和接合", g => { g.New(PathFill.Norm, false).Ell(0, 0, g.W, g.H); double a = g.W * .146447, b = g.H * .146447; g.New(PathFill.None).M(a, b).L(g.W - a, g.H - b).M(g.W - a, b).L(a, g.H - b).Ell(0, 0, g.W, g.H); });
        Flow("Or", "論理和", g => { g.New(PathFill.Norm, false).Ell(0, 0, g.W, g.H); g.New(PathFill.None).M(g.W / 2, 0).L(g.W / 2, g.H).M(0, g.H / 2).L(g.W, g.H / 2).Ell(0, 0, g.W, g.H); });
        Flow("Collate", "照合", g => { g.Poly(0, 0, g.W, 0, g.W / 2, g.H / 2, g.W, g.H, 0, g.H, g.W / 2, g.H / 2); g.T(g.W / 4, g.H / 4, g.W * .75, g.H * .75); });
        Flow("Sort", "分類", g => { g.New(PathFill.Norm, false).Poly(0, g.H / 2, g.W / 2, 0, g.W, g.H / 2, g.W / 2, g.H); g.New(PathFill.None).M(0, g.H / 2).L(g.W, g.H / 2).Poly(0, g.H / 2, g.W / 2, 0, g.W, g.H / 2, g.W / 2, g.H); g.T(g.W / 4, g.H / 4, g.W * .75, g.H * .75); });
        Flow("Extract", "抜出し", g => { g.Poly(0, g.H, g.W / 2, 0, g.W, g.H); g.T(g.W / 4, g.H / 2, g.W * .75, g.H); });
        Flow("Merge", "組合せ", g => { g.Poly(0, 0, g.W, 0, g.W / 2, g.H); g.T(g.W / 4, 0, g.W * .75, g.H / 2); });
        Flow("OnlineStorage", "記憶データ", g => { double r = g.W / 6; g.M(r, 0).L(g.W, 0).Arc(r, g.H / 2, 270, -180).L(r, g.H).Arc(r, g.H / 2, 90, 180).Z(); g.T(r, 0, g.W - r, g.H); });
        Flow("Delay", "論理積ゲート", g => { g.M(0, 0).L(g.W / 2, 0).Arc(g.W / 2, g.H / 2, 270, 180).L(0, g.H).Z(); g.T(0, g.H * .146, g.W * .854, g.H * .854); });
        Flow("MagneticTape", "順次アクセス記憶", g => { double a = Math.Atan2(g.H, g.W) * 180 / Math.PI, y = g.H / 2 * (1 + Math.Sin(Math.PI / 4)); g.M(g.W / 2, g.H).Arc(g.W / 2, g.H / 2, 90, 90).Arc(g.W / 2, g.H / 2, 180, 90).Arc(g.W / 2, g.H / 2, 270, 90).Arc(g.W / 2, g.H / 2, 0, a).L(g.W, y).L(g.W, g.H).Z(); g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854); });
        Flow("MagneticDisk", "磁気ディスク", g => { double r = g.H / 6; g.New(PathFill.Norm, false).M(0, r).Arc(g.W / 2, r, 180, 180).L(g.W, g.H - r).Arc(g.W / 2, r, 0, 180).Z(); g.New(PathFill.None).M(g.W, r).Arc(g.W / 2, r, 0, 180).M(0, r).Arc(g.W / 2, r, 180, 180).L(g.W, g.H - r).Arc(g.W / 2, r, 0, 180).Z(); g.T(0, g.H / 3, g.W, g.H * 5 / 6); });
        Flow("MagneticDrum", "直接アクセス記憶", g => { double r = g.W / 6; g.New(PathFill.Norm, false).M(r, 0).L(g.W - r, 0).Arc(r, g.H / 2, 270, 180).L(r, g.H).Arc(r, g.H / 2, 90, 180).Z(); g.New(PathFill.None).M(g.W - r, g.H).Arc(r, g.H / 2, 90, 180).M(r, 0).L(g.W - r, 0).Arc(r, g.H / 2, 270, 180).L(r, g.H).Arc(r, g.H / 2, 90, 180).Z(); g.T(r, 0, g.W * 2 / 3, g.H); });
        Flow("Display", "表示", g => { g.M(0, g.H / 2).L(g.W / 6, 0).L(g.W * 5 / 6, 0).Arc(g.W / 6, g.H / 2, 270, 180).L(g.W / 6, g.H).Z(); g.T(g.W / 6, 0, g.W * 5 / 6, g.H); });
        D("flowChartOfflineStorage", null, null, g => g.Poly(0, 0, g.W, 0, g.W / 2, g.H));

        // ---- stars and banners ----
        group = "星とリボン";
        D("irregularSeal1", "爆発: 8 pt", null, g => Seal(g, 10800, 5800, 14522, 0, 14155, 5325, 18380, 4457, 16702, 7315, 21097, 8137, 17607, 10475, 21600, 13290, 16837, 12942, 18145, 18095, 14020, 14457, 13247, 19737, 10532, 14935, 8485, 21600, 7715, 15627, 4762, 17617, 5667, 13937, 135, 14587, 3722, 11775, 0, 8615, 4627, 7617, 370, 2295, 7312, 6320, 8352, 2295));
        D("irregularSeal2", "爆発: 14 pt", null, g => Seal(g, 11462, 4342, 14790, 0, 14525, 5777, 18007, 3172, 16380, 6532, 21600, 6645, 16985, 9402, 18270, 11290, 16380, 12310, 18877, 15632, 14640, 14350, 14942, 17370, 12180, 15935, 11612, 18842, 9872, 17370, 8700, 19712, 7527, 18125, 4917, 21600, 4805, 18240, 1285, 17825, 3330, 15370, 0, 12877, 3935, 11592, 1172, 8270, 5372, 7817, 4502, 3625, 8550, 6382, 9722, 1887));
        Star("star4", "星: 4 pt", 4, 12500); Star("star5", "星: 5 pt", 5, 19098, 1.05146, 1.10557); Star("star6", "星: 6 pt", 6, 28868, 1.15470); Star("star7", "星: 7 pt", 7, 34601, 1.02572, 1.05210); Star("star8", "星: 8 pt", 8, 37500);
        Star("star10", "星: 10 pt", 10, 42533, 1.05146); Star("star12", "星: 12 pt", 12, 37500); Star("star16", "星: 16 pt", 16, 37500); Star("star24", "星: 24 pt", 24, 37500); Star("star32", "星: 32 pt", 32, 37500);
        D("ribbon2", "リボン: 上に曲がる", V(16667, 50000), g => Ribbon(g, true), Hd(0, g => Pt(g.W / 2, g.H * (1 - g.P(0, 0, .33333))), 0, 33333), Hd(1, g => Pt(g.W / 2 - g.W * g.P(1, .25, .75) / 2, 0), 25000, 75000));
        D("ribbon", "リボン: 下に曲がる", V(16667, 50000), g => Ribbon(g, false), Hd(0, g => Pt(g.W / 2, g.H * g.P(0, 0, .33333)), 0, 33333), Hd(1, g => Pt(g.W / 2 - g.W * g.P(1, .25, .75) / 2, g.H), 25000, 75000));
        D("ellipseRibbon2", "リボン: カーブして上", V(25000, 50000, 12500), g => ERibbon(g, true));
        D("ellipseRibbon", "リボン: カーブして下", V(25000, 50000, 12500), g => ERibbon(g, false));
        D("verticalScroll", "スクロール: 縦", V(12500), g =>
        {
            double c = g.S * g.P(0, 0, .25), r = c / 2, q = c / 4;
            g.New(PathFill.Norm, false).M(g.W - r - r, c).L(g.W - c, g.H - r).Arc(r, r, 0, 90).L(r, g.H).Arc(r, r, 90, 180).L(c, g.H - c).L(c, r).Arc(r, r, 180, 90).L(g.W - r, 0).Arc(r, r, 270, 180).Z();
            g.New(PathFill.DarkenLess, false).M(c + r, r).Arc(r, r, 0, 90).Arc(q, q, 90, 180).Z().M(c, g.H - r).Arc(r, r, 0, 270).Arc(q, q, 270, 180).Z();
            g.New(PathFill.None).M(c, g.H - c).L(c, r).Arc(r, r, 180, 90).L(g.W - r, 0).Arc(r, r, 270, 180).L(g.W - c, c).L(g.W - c, g.H - r).Arc(r, r, 0, 90).L(r, g.H).Arc(r, r, 90, 180).Z().M(c + r, 0).Arc(r, r, 270, 180).Arc(q, q, 90, 180).L(c + c, r).M(g.W - c, c).L(c + r, c).M(r, g.H - c).Arc(q, q, 270, 180).L(c, g.H - r).M(r, g.H).Arc(r, r, 90, -90).L(c, g.H - c);
            g.T(c, c, g.W - c, g.H - r);
        }, Hd(0, g => Pt(0, g.S * g.P(0, 0, .25)), 0, 25000));
        D("horizontalScroll", "スクロール: 横", V(12500), g =>
        {
            double c = g.S * g.P(0, 0, .25), r = c / 2, q = c / 4;
            g.New(PathFill.Norm, false).M(0, c + r).Arc(r, r, 180, 90).L(g.W - c, c).L(g.W - c, r).Arc(r, r, 180, 180).L(g.W, g.H - c - r).Arc(r, r, 0, 90).L(c, g.H - c).L(c, g.H - r).Arc(r, r, 0, 180).Z();
            g.New(PathFill.DarkenLess, false).M(r, c + c).Arc(r, r, 90, -90).Arc(q, q, 0, -180).Z().M(g.W - r, c).Arc(r, r, 90, -270).Arc(q, q, 180, -180).Z();
            g.New(PathFill.None).M(0, c + r).Arc(r, r, 180, 90).L(g.W - c, c).L(g.W - c, r).Arc(r, r, 180, 180).L(g.W, g.H - c - r).Arc(r, r, 0, 90).L(c, g.H - c).L(c, g.H - r).Arc(r, r, 0, 180).Z().M(g.W - c, c).L(g.W - r, c).Arc(r, r, 90, -90).M(g.W - r, c).L(g.W - r, r).Arc(q, q, 0, 180).M(r, c + c).L(r, c + r).Arc(q, q, 180, 180).Arc(r, r, 0, 180).M(c, c + r).L(c, g.H - c);
            g.T(c, c, g.W - r, g.H - c);
        }, Hd(0, g => Pt(g.S * g.P(0, 0, .25), 0), 0, 25000));
        D("wave", "波線", V(12500, 0), g => { double d = g.H * g.P(0, 0, .2), k = g.W * g.A[1] / 1e5, l = Math.Max(0, -k), r = Math.Min(0, -k) + g.W, l2 = Math.Max(0, k), r2 = g.W + Math.Min(0, k), b = d * 10 / 3, w = (r - l) / 3, w2 = (r2 - l2) / 3; g.M(l, d).C(l + w, d - b, l + 2 * w, d + b, r, d).L(r2, g.H - d).C(r2 - w2, g.H - d + b, l2 + w2, g.H - d - b, l2, g.H - d).Z(); g.T(Math.Max(l, l2), 2 * d, Math.Min(r, r2), g.H - 2 * d); }, Hd(0, g => Pt(0, g.H * g.P(0, 0, .2)), 0, 20000), Hd(1, g => Pt(g.W / 2 + g.W * g.A[1] / 1e5, g.H), -10000, 10000));
        D("doubleWave", "小波", V(6250, 0), g => { double d = g.H * g.P(0, 0, .125), b = d * 10 / 3, w = g.W / 6; g.M(0, d).C(w, d - b, 2 * w, d + b, 3 * w, d).C(4 * w, d - b, 5 * w, d + b, g.W, d).L(g.W, g.H - d).C(5 * w, g.H - d + b, 4 * w, g.H - d - b, 3 * w, g.H - d).C(2 * w, g.H - d + b, w, g.H - d - b, 0, g.H - d).Z(); g.T(0, 2 * d, g.W, g.H - 2 * d); }, Hd(0, g => Pt(0, g.H * g.P(0, 0, .125)), 0, 12500));
        D("leftRightRibbon", null, V(50000, 50000, 16667), g => { LeftRight(g); });

        // ---- callouts ----
        group = "吹き出し";
        D("wedgeRectCallout", "吹き出し: 四角形", V(-20833, 62500), g => Wedge(g, 0), Tail());
        D("wedgeRoundRectCallout", "吹き出し: 角を丸めた四角形", V(-20833, 62500, 16667), g => Wedge(g, g.S * g.P(2, 0, .5)), Tail());
        D("wedgeEllipseCallout", "吹き出し: 円形", V(-20833, 62500), g =>
        {
            double tx = g.W / 2 + g.W * g.A[0] / 1e5, ty = g.H / 2 + g.H * g.A[1] / 1e5, a = Math.Atan2((ty - g.H / 2) * g.W, (tx - g.W / 2) * g.H) * 180 / Math.PI;
            double s = (a + 11) * Math.PI / 180;
            Point p = Pt(g.W / 2 * (1 + Math.Cos(s)), g.H / 2 * (1 + Math.Sin(s)));
            g.M(tx, ty).L(p.X, p.Y);
            for (int i = 1; i <= 48; i++) { double t = (a + 11 + 338.0 * i / 48) * Math.PI / 180; g.L(g.W / 2 * (1 + Math.Cos(t)), g.H / 2 * (1 + Math.Sin(t))); }
            g.Z(); g.T(g.W * .146, g.H * .146, g.W * .854, g.H * .854);
        }, Tail());
        D("cloudCallout", "思考の吹き出し: 雲形", V(-20833, 62500), g =>
        {
            CloudPath(g, g.W, g.H);
            double dx = g.W * g.A[0] / 1e5, dy = g.H * g.A[1] / 1e5, u = g.S / 21600;
            double ang = Math.Atan2(dy * g.W, dx * g.H), ex = g.W / 2 * Math.Cos(ang), ey = g.H / 2 * Math.Sin(ang);
            foreach (var (t, r) in new[] { (1.0, 600.0), (.55, 1200.0), (.15, 1800.0) }) { double x = g.W / 2 + ex + (dx - ex) * t, y = g.H / 2 + ey + (dy - ey) * t; g.Ell(x - r * u, y - r * u, 2 * r * u, 2 * r * u); }
            g.T(g.W * .138, g.H * .151, g.W * .79, g.H * .8);
        }, Tail());
        Callout("borderCallout1", "吹き出し: 線", V(18750, -8333, 112500, -38333), true, false);
        Callout("borderCallout2", "吹き出し: 折線", V(18750, -8333, 18750, -16667, 112500, -46667), true, false);
        Callout("borderCallout3", "吹き出し: 2 つの折線", V(18750, -8333, 18750, -16667, 100000, -16667, 112963, -8333), true, false);
        Callout("accentCallout1", "吹き出し: 線 (強調)", V(18750, -8333, 112500, -38333), false, true);
        Callout("accentCallout2", "吹き出し: 折線 (強調)", V(18750, -8333, 18750, -16667, 112500, -46667), false, true);
        Callout("accentCallout3", null, V(18750, -8333, 18750, -16667, 100000, -16667, 112963, -8333), false, true);
        Callout("callout1", "吹き出し: 線 (枠なし)", V(18750, -8333, 112500, -38333), false, false);
        Callout("callout2", "吹き出し: 折線 (枠なし)", V(18750, -8333, 18750, -16667, 112500, -46667), false, false);
        Callout("callout3", null, V(18750, -8333, 18750, -16667, 100000, -16667, 112963, -8333), false, false);
        Callout("accentBorderCallout1", "吹き出し: 線 (枠と強調)", V(18750, -8333, 112500, -38333), true, true);
        Callout("accentBorderCallout2", null, V(18750, -8333, 18750, -16667, 112500, -46667), true, true);
        Callout("accentBorderCallout3", null, V(18750, -8333, 18750, -16667, 100000, -16667, 112963, -8333), true, true);

        // ---- action buttons ----
        group = "動作設定ボタン";
        ActionButton("BackPrevious", "戻る", (g, x, y, r) => g.New(PathFill.Darken).Poly(x - r, y, x + r, y - r, x + r, y + r));
        ActionButton("ForwardNext", "進む", (g, x, y, r) => g.New(PathFill.Darken).Poly(x + r, y, x - r, y - r, x - r, y + r));
        ActionButton("Beginning", "最初", (g, x, y, r) => g.New(PathFill.Darken).Poly(x - r * .5, y, x + r, y - r, x + r, y + r).Rect(x - r, y - r, r * .25, 2 * r));
        ActionButton("End", "最後", (g, x, y, r) => g.New(PathFill.Darken).Poly(x + r * .5, y, x - r, y - r, x - r, y + r).Rect(x + r * .75, y - r, r * .25, 2 * r));
        ActionButton("Home", "ホーム", (g, x, y, r) => g.New(PathFill.Darken).Poly(x, y - r, x + r, y, x + r * .75, y, x + r * .75, y + r, x + r * .2, y + r, x + r * .2, y + r * .35, x - r * .2, y + r * .35, x - r * .2, y + r, x - r * .75, y + r, x - r * .75, y, x - r, y));
        ActionButton("Information", "情報", (g, x, y, r) => { g.New(PathFill.Darken).Ell(x - r, y - r, 2 * r, 2 * r); g.New(PathFill.Lighten).Ell(x - r * .16, y - r * .7, r * .32, r * .32).Poly(x - r * .32, y - r * .2, x + r * .16, y - r * .2, x + r * .16, y + r * .5, x + r * .32, y + r * .5, x + r * .32, y + r * .66, x - r * .32, y + r * .66, x - r * .32, y + r * .5, x - r * .16, y + r * .5, x - r * .16, y - r * .04, x - r * .32, y - r * .04); });
        ActionButton("Return", "戻り", (g, x, y, r) => g.New(PathFill.Darken).Poly(x + r, y - r * .5, x + r * .5, y - r, x, y - r * .5, x + r * .25, y - r * .5, x + r * .25, y + r * .3, x - r * .5, y + r * .3, x - r * .5, y - r * .5, x - r, y - r * .5, x - r, y + r * .75, x + r * .75, y + r * .75, x + r * .75, y - r * .5));
        ActionButton("Movie", "ビデオ", (g, x, y, r) => g.New(PathFill.Darken).Rect(x - r, y - r * .5, r * 1.4, r).Poly(x + r * .5, y - r * .1, x + r, y - r * .45, x + r, y + r * .45, x + r * .5, y + r * .1));
        ActionButton("Document", "ドキュメント", (g, x, y, r) => g.New(PathFill.Darken).Poly(x - r * .75, y - r, x + r * .35, y - r, x + r * .75, y - r * .6, x + r * .75, y + r, x - r * .75, y + r));
        ActionButton("Sound", "サウンド", (g, x, y, r) => { g.New(PathFill.Darken).Poly(x - r, y - r * .33, x - r * .45, y - r * .33, x + r * .1, y - r, x + r * .1, y + r, x - r * .45, y + r * .33, x - r, y + r * .33); g.New(PathFill.None).M(x + r * .35, y - r * .3).L(x + r, y - r * .7).M(x + r * .35, y).L(x + r, y).M(x + r * .35, y + r * .3).L(x + r, y + r * .7); });
        ActionButton("Help", "ヘルプ", (g, x, y, r) => g.New(PathFill.Darken).M(x - r * .5, y - r * .4).Arc(r * .5, r * .5, 180, 270).L(x + r * .13, y + r * .4).L(x - r * .13, y + r * .4).L(x - r * .13, y - r * .13).Arc(r * .25, r * .25, 90, -270).Z().Ell(x - r * .18, y + r * .6, r * .36, r * .36));
        ActionButton("Blank", "空白", (g, x, y, r) => { });

        // ---- shapes that occur in files and diagrams ----
        group = "その他";
        Gear("gear6", 6, 15000, 3526); Gear("gear9", 9, 10000, 1763);
        D("funnel", "じょうご", null, g => { double w = g.W, h = g.H; g.M(0, h * .22).Arc(w / 2, h * .22, 180, 180).L(w * .62, h * .86).Arc(w * .12, h * .06, 0, 180).Z().M(w * .05, h * .2).Arc(w * .45, h * .15, 180, -360).Z(); });
        D("pieWedge", "扇形", null, g => { g.M(0, g.H).Arc(g.W, g.H, 180, 90).L(g.W, g.H).Z(); g.T(g.W * .29, g.H * .29, g.W, g.H); });
        D("cornerTabs", null, null, g => { double d = Math.Sqrt(g.W * g.W + g.H * g.H) / 20; g.Poly(0, 0, d, 0, 0, d).Poly(0, g.H - d, d, g.H, 0, g.H).Poly(g.W - d, 0, g.W, 0, g.W, d).Poly(g.W, g.H - d, g.W, g.H, g.W - d, g.H); });
        D("squareTabs", null, null, g => { double d = Math.Sqrt(g.W * g.W + g.H * g.H) / 20; g.Rect(0, 0, d, d).Rect(0, g.H - d, d, d).Rect(g.W - d, 0, d, d).Rect(g.W - d, g.H - d, d, d); });
        D("plaqueTabs", null, null, g => { double d = Math.Sqrt(g.W * g.W + g.H * g.H) / 20; g.M(0, 0).L(d, 0).Arc(d, d, 0, 90).Z().M(0, g.H - d).Arc(d, d, 270, 90).L(0, g.H).Z().M(g.W, 0).L(g.W, d).Arc(d, d, 90, 90).Z().M(g.W - d, g.H).Arc(d, d, 180, 90).L(g.W, g.H).Z(); });
        D("chartX", null, null, g => { g.New(PathFill.None).M(0, 0).L(g.W, g.H).M(0, g.H).L(g.W, 0); });
        D("chartPlus", null, null, g => { g.New(PathFill.None).M(g.W / 2, 0).L(g.W / 2, g.H).M(0, g.H / 2).L(g.W, g.H / 2); });
        D("chartStar", null, null, g => { g.New(PathFill.None).M(0, 0).L(g.W, g.H).M(0, g.H).L(g.W, 0).M(g.W / 2, 0).L(g.W / 2, g.H); });
    }

    static Point OnEllipse(G g, double deg) { double t = Math.Atan2(g.W / 2 * Sin(deg), g.H / 2 * Cos(deg)); return new Point(g.W / 2 * (1 + Math.Cos(t)), g.H / 2 * (1 + Math.Sin(t))); }
    static Handle Ang(int i) => new() { Adj = new[] { i }, Pos = g => OnEllipse(g, g.Deg(i)), Min = 0, Max = 21599999 };
    static Handle Tail() => Hd2(0, 1, g => Pt(g.W / 2 + g.W * g.A[0] / 1e5, g.H / 2 + g.H * g.A[1] / 1e5), -500000, 500000);

    static void Union(G g)
    {
        g.End();
        var p = g.Paths[g.Paths.Count - 1];
        Geometry u = null;
        foreach (var f in ((PathGeometry)p.Geo).Figures) { var one = new PathGeometry(new[] { f.Clone() }); u = u == null ? one : Geometry.Combine(u, one, GeometryCombineMode.Union, null); }
        u.Freeze();
        p.Geo = u;
    }

    static void LeftRight(G g)
    {
        double dy = g.H * g.P(0) / 2, dx = Math.Min(g.W / 2, g.S * g.A[1] / 1e5), c = g.H / 2, i = dx - dy * dx / Math.Max(1, c);
        g.Poly(0, c, dx, 0, dx, c - dy, g.W - dx, c - dy, g.W - dx, 0, g.W, c, g.W - dx, g.H, g.W - dx, c + dy, dx, c + dy, dx, g.H);
        g.T(i, c - dy, g.W - i, c + dy);
    }

    static void LrCallout(G g)
    {
        double t = g.S * g.P(0) / 2, a = g.S * g.P(1, 0, .5), h = Math.Min(g.W / 2, g.S * g.A[2] / 1e5), b = g.W * g.P(3) / 2, c = g.H / 2, x = g.W / 2;
        g.Poly(0, c, h, c - a, h, c - t, x - b, c - t, x - b, 0, x + b, 0, x + b, c - t, g.W - h, c - t, g.W - h, c - a, g.W, c, g.W - h, c + a, g.W - h, c + t, x + b, c + t, x + b, g.H, x - b, g.H, x - b, c + t, h, c + t, h, c + a);
        g.T(x - b, 0, x + b, g.H);
    }

    static double BraceR(G g) => Math.Min(g.S * g.A[0] / 1e5, Math.Min(g.P(1), 1 - g.P(1)) * g.H / 2);

    static void Brace(G g, bool right)
    {
        double r = BraceR(g), y = g.H * g.P(1), x = g.W / 2;
        void Path()
        {
            if (right) g.M(0, 0).Arc(x, r, 270, 90).L(x, y - r).Arc(x, r, 180, -90).Arc(x, r, 270, -90).L(x, g.H - r).Arc(x, r, 0, 90);
            else g.M(g.W, g.H).Arc(x, r, 90, 90).L(x, y + r).Arc(x, r, 0, -90).Arc(x, r, 90, -90).L(x, r).Arc(x, r, 180, 90);
        }
        g.New(PathFill.Norm, false); Path(); g.Z();
        g.New(PathFill.None); Path();
        if (right) g.T(0, r * .29, g.W * .36, g.H - r * .29); else g.T(g.W * .64, r * .29, g.W, g.H - r * .29);
    }

    static void Seal(G g, params double[] p)
    {
        for (int i = 0; i < p.Length; i += 2) { p[i] *= g.W / 21600; p[i + 1] *= g.H / 21600; }
        g.Poly(p); g.T(g.W * .22, g.H * .3, g.W * .77, g.H * .62);
    }

    static void Wedge(G g, double r)
    {
        double dx = g.W * g.A[0] / 1e5, dy = g.H * g.A[1] / 1e5, tx = g.W / 2 + dx, ty = g.H / 2 + dy;
        bool side = Math.Abs(g.A[0]) > Math.Abs(g.A[1]);
        double a = (dx > 0 ? 7 : 2) / 12.0, b = (dx > 0 ? 10 : 5) / 12.0, c = (dy > 0 ? 7 : 2) / 12.0, d = (dy > 0 ? 10 : 5) / 12.0;
        g.M(0, r).Arc(r, r, 180, 90);
        if (!side && dy < 0) g.L(g.W * a, 0).L(tx, ty).L(g.W * b, 0);
        g.L(g.W - r, 0).Arc(r, r, 270, 90);
        if (side && dx > 0) g.L(g.W, g.H * c).L(tx, ty).L(g.W, g.H * d);
        g.L(g.W, g.H - r).Arc(r, r, 0, 90);
        if (!side && dy >= 0) g.L(g.W * b, g.H).L(tx, ty).L(g.W * a, g.H);
        g.L(r, g.H).Arc(r, r, 90, 90);
        if (side && dx <= 0) g.L(0, g.H * d).L(tx, ty).L(0, g.H * c);
        g.Z(); g.T(r * .29, r * .29, g.W - r * .29, g.H - r * .29);
    }

    static void Ribbon(G g, bool up)
    {
        double d = g.H * g.P(0, 0, .33333), w = g.W * g.P(1, .25, .75) / 2, x = g.W / 2, l = x - w, r = x + w, e = g.W / 8, f = g.W / 32, hh = g.H, q = d / 2, mid = (hh - d) / 2;
        double Y(double y) => up ? hh - y : y;
        // tails
        g.New(PathFill.Norm).Poly(0, Y(d), l + f * 4, Y(d), l + f * 4, Y(hh), 0, Y(hh), e, Y(d + mid));
        g.New(PathFill.Norm).Poly(g.W, Y(d), r - f * 4, Y(d), r - f * 4, Y(hh), g.W, Y(hh), g.W - e, Y(d + mid));
        g.New(PathFill.DarkenLess).Poly(l, Y(hh - d), l + f * 4, Y(hh - d), l + f * 4, Y(hh)).Poly(r, Y(hh - d), r - f * 4, Y(hh - d), r - f * 4, Y(hh));
        g.New(PathFill.Norm).Rect(l, up ? d : 0, r - l, hh - d);
        g.T(l, up ? d : 0, r, up ? hh : hh - d);
        _ = q;
    }

    static void ERibbon(G g, bool up)
    {
        double d = g.H * g.P(0, 0, .5), w = g.W * g.P(1, .25, .75) / 2, x = g.W / 2, l = x - w, r = x + w, hh = g.H, s = g.H * g.P(2, 0, .5), e = g.W / 8;
        double Y(double y) => up ? hh - y : y;
        double C(double px) { double t = px / g.W; return 4 * s * t * (1 - t); }
        double b = hh - d - s;
        void Band(double x0, double x1, double off, double h2, PathFill f)
        {
            g.New(f);
            for (int i = 0; i <= 16; i++) { double p = x0 + (x1 - x0) * i / 16; if (i == 0) g.M(p, Y(off + C(p))); else g.L(p, Y(off + C(p))); }
            for (int i = 16; i >= 0; i--) { double p = x0 + (x1 - x0) * i / 16; g.L(p, Y(off + h2 + C(p))); }
            g.Z();
        }
        g.New().M(0, Y(d)).L(l + e, Y(d + C(l + e))).L(l + e, Y(d + b + C(l + e))).L(0, Y(d + b)).L(e, Y(d + b / 2 + C(e))).Z();
        g.New().M(g.W, Y(d)).L(r - e, Y(d + C(r - e))).L(r - e, Y(d + b + C(r - e))).L(g.W, Y(d + b)).L(g.W - e, Y(d + b / 2 + C(g.W - e))).Z();
        g.New(PathFill.DarkenLess).Poly(l, Y(b + C(l)), l + e, Y(b + C(l + e)), l + e, Y(d + b + C(l + e))).Poly(r, Y(b + C(r)), r - e, Y(b + C(r - e)), r - e, Y(d + b + C(r - e)));
        Band(l, r, 0, b, PathFill.Norm);
        g.T(l, up ? hh - b : s, r, up ? hh - s : b);
    }

    static void Curved(G g, int dir)
    {
        // drawn as a right pointing hook and mapped to the other directions
        bool vert = dir >= 2;
        double w = vert ? g.H : g.W, h = vert ? g.W : g.H, s = Math.Min(w, h);
        double th = s * g.P(0), aw = s * g.P(1), ah = Math.Min(w, s * g.A[2] / 1e5), hr = (h - (th + aw) / 2) / 2;
        Point P(double x, double y) => dir switch { 1 => new(g.W - x, y), 2 => new(y, x), 3 => new(y, g.H - x), _ => new(x, y) };
        IEnumerable<Point> Arc(double cx, double cy, double rx, double ry, double a, double b) => Enumerable.Range(0, 25).Select(i => { double t = (a + (b - a) * i / 24) * Math.PI / 180; return P(cx + rx * Math.Cos(t), cy + ry * Math.Sin(t)); });
        void Poly(IEnumerable<Point> pts, PathFill f) { g.New(f); bool first = true; foreach (var p in pts) { if (first) g.M(p.X, p.Y); else g.L(p.X, p.Y); first = false; } g.Z(); }
        double tipY = h - aw / 2, endX = w - ah, a1 = 90 + Math.Asin(Math.Min(1, ah / w)) * 180 / Math.PI;
        if (dir == 2) { }
        double e = hr + th / 2;
        Point[] head = { P(endX, tipY - aw / 2), P(w, tipY), P(endX, h) };
        var outer = Arc(w, hr + th, w, hr, 180, 360 - a1 + 0).ToList();
        var lower = Arc(w, hr + th, w, hr, a1, 180).ToList();
        var upper = Arc(w, hr, w, hr, 180, a1).ToList();
        Poly(upper.Concat(new[] { head[0], head[1], head[2] }).Concat(lower), PathFill.Norm);
        Poly(Arc(w, hr, w, hr, 180, 270).Concat(Arc(w, hr + th, w, hr, 270, 180)), PathFill.DarkenLess);
        _ = outer; _ = e;
    }

    static void Circular(G g, bool left)
    {
        double th = g.S * g.P(0, 0, .25), aw = g.S * g.P(4, 0, .25), rx = g.W / 2 - aw, ry = g.H / 2 - aw, st = g.Deg(3), en = g.Deg(2), head = Math.Abs(g.Deg(1));
        double sw = left ? -(((st - en) % 360 + 360) % 360) : ((en - st) % 360 + 360) % 360;
        Point At(double a, double o) => new(g.W / 2 + (rx + o) * Cos(a), g.H / 2 + (ry + o) * Sin(a));
        const int n = 40;
        for (int i = 0; i <= n; i++) { var p = At(st + sw * i / n, th / 2); if (i == 0) g.M(p.X, p.Y); else g.L(p.X, p.Y); }
        double sg = left ? -1 : 1, e = st + sw;
        foreach (var p in new[] { At(e, aw), At(e + sg * head, 0), At(e, -aw) }) g.L(p.X, p.Y);
        for (int i = n; i >= 0; i--) { var p = At(st + sw * i / n, -th / 2); g.L(p.X, p.Y); }
        g.Z(); g.T(g.W * .2, g.H * .2, g.W * .8, g.H * .8);
    }
}

/// <summary>Evaluates prstGeom and custGeom into drawable paths.</summary>
static class ShapeGeo
{
    public static double[] Adjust(XElement prst, ShapeDef def)
    {
        var a = (double[])def.Defaults.Clone();
        var av = prst.El(N.A + "avLst");
        if (av == null || a.Length == 0) return a;
        int i = 0;
        foreach (var gd in av.Elements(N.A + "gd"))
        {
            var n = gd.Str("name") ?? "";
            int k = n == "adj" ? 0 : n.StartsWith("adj", StringComparison.Ordinal) && int.TryParse(n.Substring(3), out var v) ? v - 1 : i;
            var f = (gd.Str("fmla") ?? "").Split(' ');
            if (k < a.Length && f.Length == 2 && double.TryParse(f[1], NumberStyles.Float, X.Inv, out var val)) a[k] = val;
            i++;
        }
        return a;
    }

    public static void SetAdjust(XElement prst, double[] a)
    {
        var av = prst.Element(N.A + "avLst");
        if (av == null) { av = new XElement(N.A + "avLst"); prst.AddFirst(av); }
        av.ReplaceNodes(a.Select((v, i) => new XElement(N.A + "gd", new XAttribute("name", a.Length == 1 ? "adj" : "adj" + (i + 1).ToString(X.Inv)), new XAttribute("fmla", "val " + X.S((long)Math.Round(v))))));
    }

    public static G Build(XElement spPr, double w, double h)
    {
        var cust = spPr.El(N.A + "custGeom");
        if (cust != null) return new CustomGeo(cust, w, h).Run();
        var prst = spPr.El(N.A + "prstGeom");
        var def = Presets.Get(prst.Str("prst")) ?? Presets.Get("rect");
        return Build(def, prst == null ? def.Defaults : Adjust(prst, def), w, h);
    }

    public static G Build(ShapeDef def, double[] adj, double w, double h)
    {
        var g = new G(w, h, adj);
        def.Build(g);
        g.End();
        return g;
    }

    public static Point[] Sites(G g) => g.Sites?.ToArray() ?? new[] { new Point(g.W / 2, 0), new Point(0, g.H / 2), new Point(g.W / 2, g.H), new Point(g.W, g.H / 2) };
}

/// <summary>Guide formula interpreter for a:custGeom.</summary>
sealed class CustomGeo
{
    readonly XElement e;
    readonly G g;
    readonly Dictionary<string, double> v = new();

    public CustomGeo(XElement cust, double w, double h)
    {
        e = cust; g = new G(w, h, Array.Empty<double>());
        double W = w * X.Emu, H = h * X.Emu, s = Math.Min(W, H);
        v["w"] = v["r"] = W; v["h"] = v["b"] = H; v["l"] = v["t"] = 0; v["hc"] = W / 2; v["vc"] = H / 2; v["ss"] = s; v["ls"] = Math.Max(W, H);
        foreach (var d in new[] { 2, 3, 4, 5, 6, 8, 10, 12, 16, 32 }) { v["wd" + d] = W / d; v["hd" + d] = H / d; v["ssd" + d] = s / d; }
        v["cd2"] = 10800000; v["cd4"] = 5400000; v["cd8"] = 2700000; v["3cd4"] = 16200000; v["3cd8"] = 8100000; v["5cd8"] = 13500000; v["7cd8"] = 18900000;
    }

    double Val(string s) => s == null ? 0 : v.TryGetValue(s, out var d) ? d : double.TryParse(s, NumberStyles.Float, X.Inv, out d) ? d : 0;

    void Guides(XElement list)
    {
        if (list == null) return;
        foreach (var gd in list.Elements(N.A + "gd"))
        {
            var f = (gd.Str("fmla") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length == 0) continue;
            double x = f.Length > 1 ? Val(f[1]) : 0, y = f.Length > 2 ? Val(f[2]) : 0, z = f.Length > 3 ? Val(f[3]) : 0;
            double Rad(double a) => a / 60000 * Math.PI / 180;
            v[gd.Str("name") ?? ""] = f[0] switch
            {
                "*/" => z == 0 ? 0 : x * y / z,
                "+-" => x + y - z,
                "+/" => z == 0 ? 0 : (x + y) / z,
                "?:" => x > 0 ? y : z,
                "abs" => Math.Abs(x),
                "at2" => Math.Atan2(y, x) * 180 / Math.PI * 60000,
                "cat2" => x * Math.Cos(Math.Atan2(z, y)),
                "sat2" => x * Math.Sin(Math.Atan2(z, y)),
                "cos" => x * Math.Cos(Rad(y)),
                "sin" => x * Math.Sin(Rad(y)),
                "tan" => x * Math.Tan(Rad(y)),
                "max" => Math.Max(x, y),
                "min" => Math.Min(x, y),
                "mod" => Math.Sqrt(x * x + y * y + z * z),
                "pin" => y < x ? x : y > z ? z : y,
                "sqrt" => Math.Sqrt(Math.Max(0, x)),
                _ => x,
            };
        }
    }

    public G Run()
    {
        Guides(e.Element(N.A + "avLst")); Guides(e.Element(N.A + "gdLst"));
        foreach (var p in e.Element(N.A + "pathLst")?.Elements(N.A + "path") ?? Enumerable.Empty<XElement>())
        {
            double pw = p.Num("w"), ph = p.Num("h"), sx = pw > 0 ? g.W / pw : 1 / X.Emu, sy = ph > 0 ? g.H / ph : 1 / X.Emu;
            g.New(p.Str("fill") switch { "none" => PathFill.None, "darken" => PathFill.Darken, "darkenLess" => PathFill.DarkenLess, "lighten" => PathFill.Lighten, "lightenLess" => PathFill.LightenLess, _ => PathFill.Norm }, p.Bool("stroke", true));
            foreach (var c in p.Elements())
            {
                var pt = c.Elements(N.A + "pt").Select(q => new Point(Val(q.Str("x")) * sx, Val(q.Str("y")) * sy)).ToArray();
                switch (c.Name.LocalName)
                {
                    case "moveTo": g.M(pt[0].X, pt[0].Y); break;
                    case "lnTo": g.L(pt[0].X, pt[0].Y); break;
                    case "cubicBezTo": if (pt.Length == 3) g.C(pt[0].X, pt[0].Y, pt[1].X, pt[1].Y, pt[2].X, pt[2].Y); break;
                    case "quadBezTo": if (pt.Length == 2) g.Q(pt[0].X, pt[0].Y, pt[1].X, pt[1].Y); break;
                    case "arcTo": g.Arc(Val(c.Str("wR")) * sx, Val(c.Str("hR")) * sy, Val(c.Str("stAng")) / 60000, Val(c.Str("swAng")) / 60000); break;
                    case "close": g.Z(); break;
                }
            }
        }
        g.End();
        var r = e.Element(N.A + "rect");
        if (r != null && r.Attribute("l") != null) g.T(Val(r.Str("l")) / X.Emu, Val(r.Str("t")) / X.Emu, Val(r.Str("r")) / X.Emu, Val(r.Str("b")) / X.Emu);
        var sites = e.Element(N.A + "cxnLst")?.Elements(N.A + "cxn").Select(c => c.Element(N.A + "pos")).Where(c => c != null).Select(c => new Point(Val(c.Str("x")) / X.Emu, Val(c.Str("y")) / X.Emu)).ToList();
        if (sites?.Count > 0) g.Sites = sites;
        return g;
    }

    /// <summary>Writes a WPF geometry as the content of a:pathLst.</summary>
    public static string ToPath(Geometry geo, double w, double h)
    {
        var pg = PathGeometry.CreateFromGeometry(geo);
        long ew = Math.Max(1, X.ToEmu(w)), eh = Math.Max(1, X.ToEmu(h));
        var sb = new StringBuilder($"<a:path w=\"{ew}\" h=\"{eh}\">");
        string P(Point p) => $"<a:pt x=\"{X.ToEmu(p.X)}\" y=\"{X.ToEmu(p.Y)}\"/>";
        foreach (var f in pg.Figures)
        {
            sb.Append("<a:moveTo>").Append(P(f.StartPoint)).Append("</a:moveTo>");
            var cur = f.StartPoint;
            foreach (var s in f.Segments)
            {
                switch (s)
                {
                    case LineSegment l: sb.Append("<a:lnTo>").Append(P(cur = l.Point)).Append("</a:lnTo>"); break;
                    case PolyLineSegment pl: foreach (var p in pl.Points) sb.Append("<a:lnTo>").Append(P(cur = p)).Append("</a:lnTo>"); break;
                    case BezierSegment b: sb.Append("<a:cubicBezTo>").Append(P(b.Point1)).Append(P(b.Point2)).Append(P(cur = b.Point3)).Append("</a:cubicBezTo>"); break;
                    case PolyBezierSegment pb: for (int i = 0; i + 2 < pb.Points.Count; i += 3) sb.Append("<a:cubicBezTo>").Append(P(pb.Points[i])).Append(P(pb.Points[i + 1])).Append(P(cur = pb.Points[i + 2])).Append("</a:cubicBezTo>"); break;
                    case QuadraticBezierSegment q: sb.Append("<a:quadBezTo>").Append(P(q.Point1)).Append(P(cur = q.Point2)).Append("</a:quadBezTo>"); break;
                    case PolyQuadraticBezierSegment pq: for (int i = 0; i + 1 < pq.Points.Count; i += 2) sb.Append("<a:quadBezTo>").Append(P(pq.Points[i])).Append(P(cur = pq.Points[i + 1])).Append("</a:quadBezTo>"); break;
                    case ArcSegment a:
                        var flat = new PathGeometry(new[] { new PathFigure(cur, new PathSegment[] { a.Clone() }, false) }).GetFlattenedPathGeometry(.2, ToleranceType.Absolute);
                        foreach (var ff in flat.Figures) foreach (var fs in ff.Segments) { if (fs is PolyLineSegment fp) foreach (var p in fp.Points) sb.Append("<a:lnTo>").Append(P(p)).Append("</a:lnTo>"); else if (fs is LineSegment fl) sb.Append("<a:lnTo>").Append(P(fl.Point)).Append("</a:lnTo>"); }
                        cur = a.Point; break;
                }
            }
            if (f.IsClosed) sb.Append("<a:close/>");
        }
        return sb.Append("</a:path>").ToString();
    }
}
