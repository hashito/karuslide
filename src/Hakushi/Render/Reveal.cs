namespace Hakushi;

/// <summary>Regions that become visible while a filter such as wipe or blinds runs. Used by animations and transitions.</summary>
static class Reveal
{
    static readonly Dictionary<int, double[]> randoms = new();

    /// <summary>Stable pseudo random numbers so that every frame agrees with the last.</summary>
    public static double[] Noise(int n)
    {
        if (!randoms.TryGetValue(n, out var r)) { var g = new Random(7); randoms[n] = r = Enumerable.Range(0, n).Select(_ => g.NextDouble()).ToArray(); }
        return r;
    }

    static Geometry Rects(IEnumerable<Rect> l)
    {
        var g = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var c = g.Open())
            foreach (var r in l)
            {
                if (r.Width <= 0 || r.Height <= 0) continue;
                c.BeginFigure(r.TopLeft, true, true); c.LineTo(r.TopRight, false, false); c.LineTo(r.BottomRight, false, false); c.LineTo(r.BottomLeft, false, false);
            }
        g.Freeze();
        return g;
    }

    static Rect R(double x, double y, double w, double h) => new(x, y, Math.Max(0, w), Math.Max(0, h));

    public static Geometry Poly(params Point[] p)
    {
        var g = new StreamGeometry();
        using (var c = g.Open()) { c.BeginFigure(p[0], true, true); c.PolyLineTo(p.Skip(1).ToList(), true, false); }
        return g;
    }

    static Geometry Outside(Rect b, Geometry hole) => Geometry.Combine(new RectangleGeometry(b), hole, GeometryCombineMode.Exclude, null);

    static Geometry Sector(Rect b, double from, double sweep)
    {
        if (sweep >= 359.9) return new RectangleGeometry(b);
        if (sweep <= .01) return Geometry.Empty;
        var c = new Point(b.X + b.Width / 2, b.Y + b.Height / 2);
        double r = Math.Sqrt(b.Width * b.Width + b.Height * b.Height);
        var l = new List<Point> { c };
        int n = Math.Max(2, (int)(sweep / 10) + 1);
        for (int i = 0; i <= n; i++) { double a = (from + sweep * i / n - 90) * Math.PI / 180; l.Add(new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a))); }
        return Poly(l.ToArray());
    }

    /// <summary>Region visible at progress p (0 hidden, 1 complete). Returns null for "everything".</summary>
    public static Geometry For(string filter, Rect b, double p)
    {
        if (p >= 1) return null;
        if (p <= 0) return Geometry.Empty;
        string name = filter, arg = "";
        int k = filter.IndexOf('(');
        if (k > 0) { name = filter.Substring(0, k); arg = filter.Substring(k + 1).TrimEnd(')'); }
        double x = b.X, y = b.Y, w = b.Width, h = b.Height, q = 1 - p;
        var ct = new Point(x + w / 2, y + h / 2);
        bool vert = arg.IndexOf("ert", StringComparison.Ordinal) >= 0 || arg == "down";
        switch (name)
        {
            case "wipe":
                return new RectangleGeometry(arg switch { "left" => R(x, y, w * p, h), "right" => R(x + w * q, y, w * p, h), "up" => R(x, y, w, h * p), _ => R(x, y + h * q, w, h * p) });
            case "slide": return null;
            case "blinds":
                return Rects(Enumerable.Range(0, 6).Select(i => vert ? R(x + w * i / 6, y, w / 6 * p, h) : R(x, y + h * i / 6, w, h / 6 * p)));
            case "checkerboard":
                {
                    double cw = w / 8, ch = h / 6;
                    return Rects(Enumerable.Range(-1, 8 * 8).SelectMany(i =>
                    {
                        if (i < 0) return Array.Empty<Rect>();
                        int c = i % 8, r = i / 8;
                        if (vert) { double o = c % 2 == 0 ? 0 : -ch; double t = y + r * 2 * ch + o; var a = R(x + c * cw, t, cw, 2 * ch * p); a.Intersect(b); return a.IsEmpty ? Array.Empty<Rect>() : new[] { a }; }
                        else { double o = r % 2 == 0 ? 0 : -cw; double l = x + c * 2 * cw + o; var a = R(l, y + r * ch, 2 * cw * p, ch); a.Intersect(b); return a.IsEmpty ? Array.Empty<Rect>() : new[] { a }; }
                    }));
                }
            case "barn":
                switch (arg)
                {
                    case "inVertical": return new RectangleGeometry(R(ct.X - w * p / 2, y, w * p, h));
                    case "outVertical": return Rects(new[] { R(x, y, w * p / 2, h), R(x + w - w * p / 2, y, w * p / 2, h) });
                    case "inHorizontal": return Rects(new[] { R(x, y, w, h * p / 2), R(x, y + h - h * p / 2, w, h * p / 2) });
                    default: return new RectangleGeometry(R(x, ct.Y - h * p / 2, w, h * p));
                }
            case "box":
                return arg == "out" ? new RectangleGeometry(R(ct.X - w * p / 2, ct.Y - h * p / 2, w * p, h * p)) : Outside(b, new RectangleGeometry(R(ct.X - w * q / 2, ct.Y - h * q / 2, w * q, h * q)));
            case "circle":
                return arg == "out" ? new EllipseGeometry(ct, w * .7072 * p, h * .7072 * p) : Outside(b, new EllipseGeometry(ct, w * .7072 * q, h * .7072 * q));
            case "diamond":
                {
                    Geometry D(double t) => Poly(new Point(ct.X, ct.Y - h * t), new Point(ct.X + w * t, ct.Y), new Point(ct.X, ct.Y + h * t), new Point(ct.X - w * t, ct.Y));
                    return arg == "out" ? D(p) : Outside(b, D(q));
                }
            case "plus":
                {
                    Geometry P(double t) => Rects(new[] { R(x, ct.Y - h * t / 2, w, h * t), R(ct.X - w * t / 2, y, w * t, h) });
                    if (arg == "out") return P(p);
                    double cw = w * p / 2, ch = h * p / 2;
                    return Rects(new[] { R(x, y, cw, ch), R(x + w - cw, y, cw, ch), R(x, y + h - ch, cw, ch), R(x + w - cw, y + h - ch, cw, ch) });
                }
            case "dissolve":
                {
                    int nx = 32, ny = 24;
                    var r = Noise(nx * ny);
                    return Rects(Enumerable.Range(0, nx * ny).Where(i => r[i] < p).Select(i => R(x + w * (i % nx) / nx, y + h * (i / nx) / ny, w / nx + .6, h / ny + .6)));
                }
            case "randombar":
                {
                    var r = Noise(70);
                    return Rects(Enumerable.Range(0, 70).Where(i => r[i] < p).Select(i => vert ? R(x + w * i / 70, y, w / 70 + .5, h) : R(x, y + h * i / 70, w, h / 70 + .5)));
                }
            case "strips":
                {
                    const int S = 16;
                    bool right = arg.EndsWith("Right", StringComparison.Ordinal), down = arg.StartsWith("down", StringComparison.Ordinal);
                    return Rects(Enumerable.Range(0, S).Select(i =>
                    {
                        double lead = p * 2 - (double)(down ? i : S - 1 - i) / S, f = ColorMath.Clamp(lead);
                        return right ? R(x, y + h * i / S, w * f, h / S + .5) : R(x + w * (1 - f), y + h * i / S, w * f, h / S + .5);
                    }));
                }
            case "wedge": return Sector(b, -180 * p, 360 * p);
            case "wheel":
                {
                    int n = int.TryParse(arg, NumberStyles.Integer, X.Inv, out var v) ? Math.Max(1, v) : 1;
                    if (n == 1) return Sector(b, 0, 360 * p);
                    var g = new GeometryGroup { FillRule = FillRule.Nonzero };
                    for (int i = 0; i < n; i++) g.Children.Add(Sector(b, 360.0 * i / n, 360.0 / n * p));
                    return g;
                }
            default: return null;
        }
    }
}
