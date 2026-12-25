namespace Hakushi;

/// <summary>Draws a c:chartSpace.</summary>
sealed class ChartRenderer
{
    static readonly XNamespace C = N.C;
    readonly Renderer r;
    readonly XElement root, chart, plot;
    readonly Part part;
    readonly double baseSize;
    readonly Brush text;
    DrawingContext dc;

    sealed class Ser
    {
        public XElement El, Group; public int Idx; public string Name, Type; public List<string> Cats; public List<double?> Vals, Xs, Sizes; public Brush Fill; public Pen Line; public Brush MarkFill; public string Mark; public double MarkSize; public bool Smooth, Sec; public string Fmt;
    }

    sealed class Scale { public double Min, Max = 1, Step = 1; public XElement Axis; public bool Rev, Deleted = true; public string Fmt = "General"; }

    public ChartRenderer(Renderer r, Part part)
    {
        this.r = r; this.part = part; root = part.Root; chart = root.Element(C + "chart"); plot = chart.Element(C + "plotArea");
        baseSize = SizeOf(root.Element(C + "txPr"), 10) * 96 / 72;
        text = new SolidColorBrush(TextColor(root.Element(C + "txPr")) ?? ColorMath.Mix(r.Ctx.Scheme("tx1"), r.Ctx.Scheme("bg1"), .35));
    }

    static double SizeOf(XElement tx, double def) => tx?.Descendants().FirstOrDefault(d => d.Name.LocalName is "defRPr" or "rPr" && d.Attribute("sz") != null).Num("sz", def * 100) / 100 ?? def;
    Color? TextColor(XElement tx) => tx?.Descendants().FirstOrDefault(d => d.Name.LocalName is "defRPr" or "rPr" && d.Element(N.A + "solidFill") != null) is XElement e ? r.Ctx.ClrIn(e.Element(N.A + "solidFill")) : null;

    FormattedText T(string s, double size, Brush b = null, bool bold = false) => new(s ?? "", X.Inv, FlowDirection.LeftToRight, Fonts2.Face(r.Ctx.ThemeFont(s != null && s.Any(Fonts2.IsEa) ? "+mn-ea" : "+mn-lt"), bold, false), Math.Max(1, size), b ?? text, 1);

    static string Fmt(double v, string f)
    {
        if (string.IsNullOrEmpty(f) || f is "General" or "標準") return Math.Abs(v) >= 1e10 ? v.ToString("0.##E+0", X.Inv) : Math.Round(v, 8).ToString("0.########", X.Inv);
        f = f.Split(';')[0].Replace("\\", "").Replace("_)", "").Replace("_(", "").Replace("* ", "").Replace("[$¥-411]", "¥").Replace("\"", "");
        f = System.Text.RegularExpressions.Regex.Replace(f, @"\[[^\]]*\]", "");
        try { return v.ToString(f, X.Inv); } catch (FormatException) { return v.ToString(X.Inv); }
    }

    Pen LinePen(XElement sp, Color def, double w)
    {
        var ln = sp.El(N.A + "ln");
        if (ln == null) return new Pen(new SolidColorBrush(def), w);
        if (X.FillOf(ln) == null) return new Pen(new SolidColorBrush(def), ln.Px("w", w)) { LineJoin = PenLineJoin.Round };
        var p = r.Pen(ln, 100, 100, out _);
        return p;
    }

    Color Accent(int i)
    {
        var c = r.Ctx.Scheme("accent" + (i % 6 + 1).ToString(X.Inv));
        int k = i / 6;
        return k == 0 ? c : ColorMath.Mix(c, k % 2 == 1 ? Colors.Black : Colors.White, .4);
    }

    public void Draw(DrawingContext d, Size size)
    {
        dc = d;
        var area = new Rect(size);
        var csp = root.Element(C + "spPr");
        if (csp != null) d.DrawRectangle(r.Brush(X.FillOf(csp), size.Width, size.Height, null, part), csp.Element(N.A + "ln") is XElement cl ? r.Pen(cl, size.Width, size.Height, out _) : null, area);
        d.PushClip(new RectangleGeometry(area));
        area.Inflate(-Math.Min(8, size.Width / 20), -Math.Min(8, size.Height / 20));
        var groups = plot.Elements().Where(e => e.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal)).ToList();
        var sers = groups.SelectMany(g => g.Elements(C + "ser").Select(s => Read(s, g))).ToList();
        var title = chart.Element(C + "title");
        string tt = Charts.TitleText(title);
        if (title != null && string.IsNullOrEmpty(tt) && sers.Count == 1) tt = sers[0].Name;
        if (!string.IsNullOrEmpty(tt) && !chart.Element(C + "autoTitleDeleted").Bool("val"))
        {
            var ft = T(tt, SizeOf(title, 14) * 96 / 72, TextColor(title) is Color tc ? new SolidColorBrush(tc) : null);
            ft.MaxTextWidth = Math.Max(10, area.Width); ft.TextAlignment = TextAlignment.Center;
            d.DrawText(ft, area.TopLeft);
            if (!title.Element(C + "overlay").Bool("val")) area = Cut(area, "t", ft.Height + 6);
        }
        bool pie = groups.Any(g => g.Name.LocalName is "pieChart" or "pie3DChart" or "doughnutChart" or "ofPieChart");
        if (chart.Element(C + "legend") is XElement lg) area = Legend(area, lg, sers, pie);
        if (area.Width > 10 && area.Height > 10)
        {
            if (pie) Pie(area, sers);
            else if (groups.Any(g => g.Name.LocalName == "radarChart")) Radar(area, sers);
            else if (groups.Count > 0) Cartesian(area, groups, sers);
        }
        d.Pop();
    }

    static Rect Cut(Rect a, string side, double by) => side switch
    {
        "t" => new Rect(a.X, a.Y + Math.Min(by, a.Height), a.Width, Math.Max(0, a.Height - by)),
        "b" => new Rect(a.X, a.Y, a.Width, Math.Max(0, a.Height - by)),
        "l" => new Rect(a.X + Math.Min(by, a.Width), a.Y, Math.Max(0, a.Width - by), a.Height),
        _ => new Rect(a.X, a.Y, Math.Max(0, a.Width - by), a.Height),
    };

    Ser Read(XElement s, XElement g)
    {
        int i = s.Element(C + "idx").Int("val");
        var sp = s.Element(C + "spPr");
        var t = g.Name.LocalName;
        var val = s.Element(C + "val") ?? s.Element(C + "yVal");
        var q = new Ser { El = s, Group = g, Idx = i, Type = t, Name = Charts.Cache(s.Element(C + "tx")).FirstOrDefault() ?? (string)s.At(C + "tx", C + "v") ?? "系列 " + (i + 1).ToString(X.Inv), Vals = Charts.Nums(val), Cats = Charts.Cache(s.Element(C + "cat")), Xs = Charts.Nums(s.Element(C + "xVal")), Sizes = Charts.Nums(s.Element(C + "bubbleSize")), Fmt = (string)val?.Descendants(C + "formatCode").FirstOrDefault() ?? "General" };
        var c = Accent(i);
        q.Fill = X.FillOf(sp) is XElement f ? r.Brush(f, 100, 100, null, part) : new SolidColorBrush(c);
        q.Line = LinePen(sp, c, t is "lineChart" or "scatterChart" or "radarChart" ? 2.5 : 0);
        if (t is "barChart" or "bar3DChart" or "areaChart" or "area3DChart" or "bubbleChart" && sp.El(N.A + "ln") == null) q.Line = null;
        var m = s.Element(C + "marker");
        q.Mark = m.El(C + "symbol").Str("val") ?? (t is "lineChart" or "scatterChart" && g.Element(C + "marker").Bool("val", t == "scatterChart") ? "circle" : "none");
        q.MarkSize = m.El(C + "size").Num("val", 5) * 96 / 72;
        q.MarkFill = X.FillOf(m.El(C + "spPr")) is XElement mf ? r.Brush(mf, 10, 10, null, part) : q.Line?.Brush ?? new SolidColorBrush(c);
        q.Smooth = s.Element(C + "smooth").Bool("val", s.Element(C + "smooth") != null);
        return q;
    }

    // ---- legend --------------------------------------------------------------------

    Rect Legend(Rect a, XElement lg, List<Ser> sers, bool pie)
    {
        double fs = SizeOf(lg.Element(C + "txPr"), baseSize * 72 / 96) * 96 / 72, k = fs * .7;
        var gone = new HashSet<int>(lg.Elements(C + "legendEntry").Where(e => e.Element(C + "delete").Bool("val")).Select(e => e.Element(C + "idx").Int("val")));
        var items = pie && sers.Count > 0
            ? sers[0].Cats.Select((c, i) => (Name: c, Fill: PointFill(sers[0], i), Line: (Pen)null)).ToList()
            : sers.Where(s => !(X.FillOf(s.El.Element(C + "spPr"))?.Name.LocalName == "noFill")).Select(s => (Name: s.Name, Fill: s.Type is "lineChart" or "scatterChart" or "radarChart" && s.Line != null ? null : s.Type is "scatterChart" or "lineChart" ? s.MarkFill : s.Fill, Line: s.Type is "lineChart" or "scatterChart" or "radarChart" ? s.Line : null)).ToList();
        items = items.Where((_, i) => !gone.Contains(i)).ToList();
        if (items.Count == 0) return a;
        var pos = lg.Element(C + "legendPos").Str("val") ?? "r";
        var ts = items.Select(i => T(i.Name, fs)).ToList();
        void Key(double x, double y, int i)
        {
            if (items[i].Line != null) dc.DrawLine(items[i].Line, new Point(x - k * .5, y + fs * .65), new Point(x + k, y + fs * .65));
            else dc.DrawRectangle(items[i].Fill, null, new Rect(x, y + fs * .3, k, k));
            dc.DrawText(ts[i], new Point(x + k * 1.5, y));
        }
        double lh = ts.Max(t => t.Height) * 1.1;
        if (pos is "t" or "b")
        {
            var rows = new List<List<int>> { new() };
            double w = 0;
            for (int i = 0; i < ts.Count; i++)
            {
                double iw = ts[i].Width + k * 3;
                if (w + iw > a.Width && rows[rows.Count - 1].Count > 0) { rows.Add(new List<int>()); w = 0; }
                rows[rows.Count - 1].Add(i); w += iw;
            }
            double h = rows.Count * lh + 6, y = pos == "t" ? a.Y : a.Bottom - h + 6;
            foreach (var row in rows)
            {
                double x = a.X + (a.Width - row.Sum(i => ts[i].Width + k * 3)) / 2 + k * .5;
                foreach (var i in row) { Key(x, y, i); x += ts[i].Width + k * 3; }
                y += lh;
            }
            return Cut(a, pos, h);
        }
        double cw = Math.Min(a.Width * .45, ts.Max(t => t.Width) + k * 3), y0 = pos == "tr" ? a.Y : a.Y + Math.Max(0, (a.Height - lh * ts.Count) / 2), x0 = pos == "l" ? a.X + k * .5 : a.Right - cw + k;
        for (int i = 0; i < ts.Count; i++) { ts[i].MaxTextWidth = Math.Max(10, cw - k * 2); ts[i].MaxLineCount = 1; ts[i].Trimming = TextTrimming.CharacterEllipsis; Key(x0, y0 + i * lh, i); }
        return Cut(a, pos == "l" ? "l" : "r", cw + 4);
    }

    Brush PointFill(Ser s, int i)
    {
        var p = s.El.Elements(C + "dPt").FirstOrDefault(d => d.Element(C + "idx").Int("val") == i);
        if (X.FillOf(p.El(C + "spPr")) is XElement f) return r.Brush(f, 100, 100, null, part);
        bool vary = s.Group.Element(C + "varyColors").Bool("val") && s.Type.Contains("ie") || s.Type == "doughnutChart";
        return vary ? new SolidColorBrush(Accent(i)) : s.Fill;
    }

    // ---- pie -----------------------------------------------------------------------------

    void Pie(Rect a, List<Ser> sers)
    {
        var g = sers[0].Group;
        bool ring = g.Name.LocalName == "doughnutChart";
        double hole = ring ? g.Element(C + "holeSize").Num("val", 50) / 100 : 0, rad = Math.Min(a.Width, a.Height) / 2 * .94, st = g.Element(C + "firstSliceAng").Num("val");
        var ct = new Point(a.X + a.Width / 2, a.Y + a.Height / 2);
        bool outside = sers.Any(s => Labels(s)?.Element(C + "dLblPos").Str("val") == "outEnd");
        if (outside) rad *= .85;
        int n = ring ? sers.Count : 1;
        for (int k = 0; k < n; k++)
        {
            var s = sers[k];
            double r1 = ring ? rad * (hole + (1 - hole) * (k + 1) / n) : rad, r0 = ring ? rad * (hole + (1 - hole) * k / n) : 0, sum = s.Vals.Sum(v => Math.Abs(v ?? 0)), ang = st - 90;
            if (sum <= 0) continue;
            for (int i = 0; i < s.Vals.Count; i++)
            {
                double v = Math.Abs(s.Vals[i] ?? 0), sw = v / sum * 360, mid = (ang + sw / 2) * Math.PI / 180;
                if (sw <= 0) continue;
                var dp = s.El.Elements(C + "dPt").FirstOrDefault(d => d.Element(C + "idx").Int("val") == i);
                double ex = (dp.El(C + "explosion") ?? s.El.Element(C + "explosion")).Num("val") / 100 * rad;
                var o = ct + new Vector(Math.Cos(mid), Math.Sin(mid)) * ex;
                Geometry slice;
                if (sw > 359.99) slice = new EllipseGeometry(o, r1, r1);
                else
                {
                    Point P(double rr, double deg) => o + new Vector(Math.Cos(deg * Math.PI / 180), Math.Sin(deg * Math.PI / 180)) * rr;
                    var sg = new StreamGeometry();
                    using (var c = sg.Open())
                    {
                        c.BeginFigure(P(r1, ang), true, true);
                        c.ArcTo(P(r1, ang + sw), new Size(r1, r1), 0, sw > 180, SweepDirection.Clockwise, true, false);
                        if (r0 > 0) { c.LineTo(P(r0, ang + sw), true, false); c.ArcTo(P(r0, ang), new Size(r0, r0), 0, sw > 180, SweepDirection.Counterclockwise, true, false); }
                        else c.LineTo(o, true, false);
                    }
                    slice = sg;
                }
                if (r0 > 0 && sw > 359.99) slice = Geometry.Combine(slice, new EllipseGeometry(o, r0, r0), GeometryCombineMode.Exclude, null);
                var pen = dp.El(C + "spPr").El(N.A + "ln") is XElement pl ? r.Pen(pl, 1, 1, out _) : new Pen(new SolidColorBrush(r.Ctx.Scheme("bg1")), 1.5);
                dc.DrawGeometry(PointFill(s, i), pen, slice);
                if (Labels(s) is XElement lb)
                {
                    var ft = T(LabelText(lb, s, i, v, v / sum), SizeOf(lb.Element(C + "txPr"), baseSize * 72 / 96) * 96 / 72, LabelBrush(lb, outside && !ring ? null : PointFill(s, i)));
                    double lr = outside && !ring ? r1 + ft.Height * .9 : ring ? (r0 + r1) / 2 : r1 * .65;
                    var p = o + new Vector(Math.Cos(mid), Math.Sin(mid)) * lr;
                    dc.DrawText(ft, new Point(p.X - ft.Width / 2 + (outside && !ring ? Math.Cos(mid) * ft.Width / 2 : 0), p.Y - ft.Height / 2));
                }
                ang += sw;
            }
        }
    }

    XElement Labels(Ser s)
    {
        var l = s.El.Element(C + "dLbls") ?? s.Group.Element(C + "dLbls");
        return l == null || l.Element(C + "delete").Bool("val") || !new[] { "showVal", "showPercent", "showCatName", "showSerName" }.Any(k => l.Element(C + k).Bool("val")) ? null : l;
    }

    Brush LabelBrush(XElement lb, Brush on)
    {
        if (TextColor(lb.Element(C + "txPr")) is Color c) return new SolidColorBrush(c);
        return on is SolidColorBrush s && ColorMath.Luminance(s.Color) < .4 ? Brushes.White : on is SolidColorBrush ? Brushes.Black : text;
    }

    string LabelText(XElement lb, Ser s, int i, double v, double pct)
    {
        var l = new List<string>();
        if (lb.Element(C + "showSerName").Bool("val")) l.Add(s.Name);
        if (lb.Element(C + "showCatName").Bool("val")) l.Add(s.Cats.ElementAtOrDefault(i));
        var f = lb.Element(C + "numFmt").Str("formatCode");
        if (lb.Element(C + "showVal").Bool("val")) l.Add(Fmt(v, f ?? s.Fmt));
        if (lb.Element(C + "showPercent").Bool("val")) l.Add((pct * 100).ToString("0", X.Inv) + "%");
        return string.Join((string)lb.Element(C + "separator") ?? "\n", l);
    }

    // ---- radar -------------------------------------------------------------------------------

    void Radar(Rect a, List<Ser> sers)
    {
        var cats = sers.OrderByDescending(s => s.Cats.Count).First().Cats;
        int n = Math.Max(3, Math.Max(cats.Count, sers.Max(s => s.Vals.Count)));
        var sc = MakeScale(plot.Element(C + "valAx"), sers.SelectMany(s => s.Vals).Where(v => v != null).Select(v => v.Value), true, false);
        double fs = baseSize, rad = Math.Min(a.Width, a.Height) / 2 - fs * 1.8;
        var ct = new Point(a.X + a.Width / 2, a.Y + a.Height / 2);
        Point P(int i, double v) { double t = -Math.PI / 2 + 2 * Math.PI * i / n, k = rad * (v - sc.Min) / (sc.Max - sc.Min); return ct + new Vector(Math.Cos(t), Math.Sin(t)) * k; }
        var grid = new Pen(new SolidColorBrush(ColorMath.Mix(r.Ctx.Scheme("tx1"), r.Ctx.Scheme("bg1"), .85)), 1);
        for (double v = sc.Min + sc.Step; v <= sc.Max + sc.Step / 100; v += sc.Step)
        {
            dc.DrawGeometry(null, grid, Poly(Enumerable.Range(0, n).Select(i => P(i, v)).ToList(), true));
            var t = T(Fmt(v, sc.Fmt), fs * .85); dc.DrawText(t, new Point(ct.X - t.Width - 3, P(0, v).Y - t.Height / 2));
        }
        for (int i = 0; i < n; i++)
        {
            dc.DrawLine(grid, ct, P(i, sc.Max));
            var t = T(cats.ElementAtOrDefault(i), fs); var p = P(i, sc.Max); var d = p - ct; d.Normalize();
            dc.DrawText(t, new Point(p.X + d.X * (t.Width / 2 + 6) - t.Width / 2, p.Y + d.Y * fs - t.Height / 2));
        }
        foreach (var s in sers)
        {
            bool fill = s.Group.Element(C + "radarStyle").Str("val") == "filled";
            var pts = Enumerable.Range(0, n).Select(i => P(i, s.Vals.ElementAtOrDefault(i) ?? sc.Min)).ToList();
            if (fill) { dc.PushOpacity(.75); dc.DrawGeometry(s.Fill, null, Poly(pts, true)); dc.Pop(); }
            else dc.DrawGeometry(null, s.Line, Poly(pts, true));
            if (!fill) foreach (var p in pts) Marker(s, p);
        }
    }

    static StreamGeometry Poly(IList<Point> p, bool close)
    {
        var g = new StreamGeometry();
        if (p.Count == 0) return g;
        using (var c = g.Open()) { c.BeginFigure(p[0], close, close); c.PolyLineTo(p.Skip(1).ToList(), true, true); }
        return g;
    }

    static Geometry SmoothLine(IList<Point> p)
    {
        if (p.Count < 3) return Poly(p, false);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(p[0], false, false);
            for (int i = 0; i < p.Count - 1; i++)
            {
                Point a = p[Math.Max(0, i - 1)], b = p[i], d = p[i + 1], e = p[Math.Min(p.Count - 1, i + 2)];
                c.BezierTo(b + (d - a) / 6, d - (e - b) / 6, d, true, true);
            }
        }
        return g;
    }

    void Marker(Ser s, Point p)
    {
        double m = s.MarkSize / 2;
        switch (s.Mark)
        {
            case "none": return;
            case "square": dc.DrawRectangle(s.MarkFill, null, new Rect(p.X - m, p.Y - m, 2 * m, 2 * m)); break;
            case "diamond": dc.DrawGeometry(s.MarkFill, null, Poly(new[] { new Point(p.X, p.Y - m), new Point(p.X + m, p.Y), new Point(p.X, p.Y + m), new Point(p.X - m, p.Y) }, true)); break;
            case "triangle": dc.DrawGeometry(s.MarkFill, null, Poly(new[] { new Point(p.X, p.Y - m), new Point(p.X + m, p.Y + m), new Point(p.X - m, p.Y + m) }, true)); break;
            case "dash": dc.DrawRectangle(s.MarkFill, null, new Rect(p.X - m, p.Y - m / 3, 2 * m, m * .7)); break;
            case "x": case "star": case "plus": { var pen = new Pen(s.MarkFill, 1.5); if (s.Mark != "plus") { dc.DrawLine(pen, new Point(p.X - m, p.Y - m), new Point(p.X + m, p.Y + m)); dc.DrawLine(pen, new Point(p.X - m, p.Y + m), new Point(p.X + m, p.Y - m)); } if (s.Mark != "x") { dc.DrawLine(pen, new Point(p.X, p.Y - m), new Point(p.X, p.Y + m)); dc.DrawLine(pen, new Point(p.X - m, p.Y), new Point(p.X + m, p.Y)); } break; }
            default: dc.DrawEllipse(s.MarkFill, null, p, m, m); break;
        }
    }

    // ---- cartesian -------------------------------------------------------------------------------

    Scale MakeScale(XElement ax, IEnumerable<double> values, bool zero, bool pct)
    {
        var l = values.ToList();
        double lo = l.DefaultIfEmpty(0).Min(), hi = l.DefaultIfEmpty(1).Max();
        var s = new Scale { Axis = ax, Deleted = ax == null || ax.Element(C + "delete").Bool("val"), Fmt = ax.El(C + "numFmt").Str("formatCode") ?? "General", Rev = ax.El(C + "scaling").El(C + "orientation").Str("val") == "maxMin" };
        XElement mx = ax.El(C + "scaling").El(C + "max"), mn = ax.El(C + "scaling").El(C + "min");
        if (pct) { lo = Math.Min(0, lo); hi = 1; }
        if (zero || lo > 0 && lo < hi * 5 / 6) lo = Math.Min(0, lo);
        if (hi < 0) hi = 0;
        if (hi - lo < 1e-12) hi = lo + 1;
        double max = mx != null ? mx.Num("val") : hi, min = mn != null ? mn.Num("val") : lo;
        if (max <= min) max = min + 1;
        double raw = (max - min) / 6, mag = Math.Pow(10, Math.Floor(Math.Log10(raw))), q = raw / mag;
        s.Step = ax.El(C + "majorUnit") is XElement mu && mu.Num("val") > 0 ? mu.Num("val") : pct ? .1 : (q <= 1 ? 1 : q <= 2 ? 2 : q <= 5 ? 5 : 10) * mag;
        if ((max - min) / s.Step > 60) s.Step = (max - min) / 10;
        s.Max = mx != null ? max : pct ? 1 : Math.Ceiling(max / s.Step + (max > 0 && !pct ? .05 : 0)) * s.Step;
        s.Min = mn != null ? min : Math.Floor(min / s.Step - (min < 0 ? .05 : 0)) * s.Step;
        return s;
    }

    static string Grouping(XElement g) => g.Element(C + "grouping").Str("val") ?? "standard";

    void Cartesian(Rect a, List<XElement> groups, List<Ser> sers)
    {
        var axes = plot.Elements().Where(e => e.Name.LocalName.EndsWith("Ax", StringComparison.Ordinal)).ToDictionary(e => e.Element(C + "axId").Str("val") ?? "", e => e);
        XElement[] AxOf(XElement g) => g.Elements(C + "axId").Select(i => axes.TryGetValue(i.Str("val") ?? "", out var x) ? x : null).ToArray();
        bool xy = groups.All(g => g.Name.LocalName is "scatterChart" or "bubbleChart");
        bool hor = groups[0].Name.LocalName.StartsWith("bar", StringComparison.Ordinal) && groups[0].Element(C + "barDir").Str("val") == "bar";
        XElement catAx = AxOf(groups[0]).FirstOrDefault(), valAx = AxOf(groups[0]).ElementAtOrDefault(1);
        XElement secAx = null;
        foreach (var g in groups.Skip(1)) if (AxOf(g).ElementAtOrDefault(1) is XElement v && v != valAx) { secAx = v; foreach (var s in sers.Where(s => s.Group == g)) s.Sec = true; }

        List<double> Range(bool sec)
        {
            var l = new List<double>();
            foreach (var g in groups)
            {
                var ss = sers.Where(s => s.Group == g && s.Sec == sec).ToList();
                if (ss.Count == 0) continue;
                if (Grouping(g) == "stacked")
                    for (int i = 0; i < ss.Max(s => s.Vals.Count); i++) { l.Add(ss.Sum(s => Math.Max(0, s.Vals.ElementAtOrDefault(i) ?? 0))); l.Add(ss.Sum(s => Math.Min(0, s.Vals.ElementAtOrDefault(i) ?? 0))); }
                else if (Grouping(g) == "percentStacked") { l.Add(0); l.Add(1); }
                else l.AddRange(ss.SelectMany(s => s.Vals).Where(v => v != null).Select(v => v.Value));
            }
            return l;
        }
        bool anyBar = groups.Any(g => g.Name.LocalName.StartsWith("bar", StringComparison.Ordinal) || g.Name.LocalName.StartsWith("area", StringComparison.Ordinal));
        var vs = MakeScale(valAx, Range(false), anyBar, groups.Any(g => Grouping(g) == "percentStacked"));
        var v2 = secAx == null ? null : MakeScale(secAx, Range(true), false, false);
        var xs = xy ? MakeScale(catAx, sers.SelectMany(s => s.Xs.Count > 0 ? s.Xs.Where(v => v != null).Select(v => v.Value) : Enumerable.Range(1, s.Vals.Count).Select(i => (double)i)), false, false) : null;
        var cats = sers.OrderByDescending(s => s.Cats.Count).FirstOrDefault()?.Cats ?? new List<string>();
        int n = Math.Max(1, Math.Max(cats.Count, sers.Select(s => s.Vals.Count).DefaultIfEmpty(1).Max()));
        bool catRev = catAx.El(C + "scaling").El(C + "orientation").Str("val") == "maxMin", catHidden = catAx == null || catAx.Element(C + "delete").Bool("val") || catAx.Element(C + "tickLblPos").Str("val") == "none", valHidden = vs.Deleted || valAx.Element(C + "tickLblPos").Str("val") == "none";

        // room for titles and labels
        double fs = baseSize;
        if (Charts.TitleText(catAx.El(C + "title")) is string ct && ct.Length > 0) a = AxisTitle(a, ct, hor ? "l" : "b");
        if (Charts.TitleText(valAx.El(C + "title")) is string vt && vt.Length > 0) a = AxisTitle(a, vt, hor ? "b" : "l");
        if (Charts.TitleText(secAx.El(C + "title")) is string st && st.Length > 0) a = AxisTitle(a, st, "r");
        List<double> Ticks(Scale s) { var l = new List<double>(); for (int i = 0; i < 100; i++) { double v = s.Min + i * s.Step; if (v > s.Max + s.Step * 1e-6) break; l.Add(Math.Round(v, 10)); } return l; }
        double valW = Ticks(vs).Select(t => T(Fmt(t, vs.Fmt), fs).Width).DefaultIfEmpty(0).Max() + 8, v2W = v2 == null || v2.Deleted ? 0 : Ticks(v2).Select(t => T(Fmt(t, v2.Fmt), fs).Width).Max() + 8;
        double catW = hor ? Math.Min(a.Width * .35, cats.Select(c => T(c, fs).Width).DefaultIfEmpty(0).Max() + 8) : 0, lab = fs * 1.6;
        bool table = plot.Element(C + "dTable") != null && !hor && !xy;
        double tableH = table ? lab * (sers.Count + 1) : 0;
        double left = hor ? catHidden ? 0 : catW : valHidden ? 0 : valW, bottom = hor ? valHidden ? 0 : lab : table ? tableH : catHidden ? 0 : lab;
        if (table) left = Math.Max(left, sers.Max(s => T(s.Name, fs).Width) + 12);
        var p = new Rect(a.X + left, a.Y + fs * .4, Math.Max(5, a.Width - left - v2W - (v2W > 0 ? 0 : fs * .5)), Math.Max(5, a.Height - bottom - fs * .4));
        bool slant = !hor && !xy && !catHidden && !table && cats.Any(c => T(c, fs).Width > p.Width / n * 1.05);
        if (slant) { double need = Math.Min(a.Height * .3, cats.Max(c => T(c, fs).Width) * .7 + fs); p.Height = Math.Max(5, p.Height - Math.Max(0, need - lab)); }
        if (X.FillOf(plot.Element(C + "spPr")) is XElement pf && r.Brush(pf, p.Width, p.Height, null, part) is Brush pb) dc.DrawRectangle(pb, null, p);

        double VPos(double v, Scale s) { double t = (v - s.Min) / (s.Max - s.Min); if (s.Rev) t = 1 - t; return hor ? p.X + p.Width * t : p.Bottom - p.Height * t; }
        double XPos(double v) { double t = (v - xs.Min) / (xs.Max - xs.Min); return p.X + p.Width * (xs.Rev ? 1 - t : t); }
        bool between = valAx.El(C + "crossBetween").Str("val") != "midCat" || anyBar && !groups.All(g => g.Name.LocalName.StartsWith("area", StringComparison.Ordinal));
        double band = (hor ? p.Height : p.Width) / (between ? n : Math.Max(1, n - 1));
        double CPos(double i) { double t = (i + (between ? .5 : 0)) * band; return hor ? catRev ? p.Y + t : p.Bottom - t : catRev ? p.Right - t : p.X + t; }

        // grid and value labels
        var gridC = ColorMath.Mix(r.Ctx.Scheme("tx1"), r.Ctx.Scheme("bg1"), .85);
        void Grid(XElement ax, string k, IEnumerable<double> at, bool vertical) { if (ax.El(C + k) is XElement g && LinePen(g.Element(C + "spPr"), gridC, 1) is Pen pen) foreach (var t in at) if (vertical) dc.DrawLine(pen, new Point(t, p.Y), new Point(t, p.Bottom)); else dc.DrawLine(pen, new Point(p.X, t), new Point(p.Right, t)); }
        Grid(valAx, "minorGridlines", Enumerable.Range(0, (int)((vs.Max - vs.Min) / vs.Step * 5) + 1).Select(i => VPos(vs.Min + i * vs.Step / 5, vs)), hor);
        Grid(valAx, "majorGridlines", Ticks(vs).Select(t => VPos(t, vs)), hor);
        if (xy) Grid(catAx, "majorGridlines", Ticks(xs).Select(XPos), true);
        else Grid(catAx, "majorGridlines", Enumerable.Range(0, n + 1).Select(i => CPos(i - .5)), !hor);
        double lastRight = double.NegativeInfinity;
        if (!valHidden) foreach (var t in Ticks(vs)) { var f = T(Fmt(t, vs.Fmt), fs); if (hor) { double lx = VPos(t, vs) - f.Width / 2; if (lx > lastRight + 4) { dc.DrawText(f, new Point(lx, p.Bottom + 4)); lastRight = lx + f.Width; } } else dc.DrawText(f, new Point(p.X - f.Width - 6, VPos(t, vs) - f.Height / 2)); }
        if (v2 != null && !v2.Deleted) foreach (var t in Ticks(v2)) { var f = T(Fmt(t, v2.Fmt), fs); dc.DrawText(f, new Point(p.Right + 6, VPos(t, v2) - f.Height / 2)); }

        double zero = VPos(Math.Max(vs.Min, Math.Min(vs.Max, 0)), vs);
        Point At(double c, double v) => hor ? new Point(v, c) : new Point(c, v);

        // series
        foreach (var g in groups.OrderBy(g => g.Name.LocalName.StartsWith("area", StringComparison.Ordinal) ? 0 : g.Name.LocalName.StartsWith("bar", StringComparison.Ordinal) ? 1 : 2))
        {
            var ss = sers.Where(s => s.Group == g).ToList();
            if (ss.Count == 0) continue;
            string grp = Grouping(g), type = g.Name.LocalName;
            bool stack = grp is "stacked" or "percentStacked";
            var sc = ss[0].Sec && v2 != null ? v2 : vs;
            double[] Sums() => Enumerable.Range(0, n).Select(i => ss.Sum(s => Math.Abs(s.Vals.ElementAtOrDefault(i) ?? 0))).ToArray();
            var sums = grp == "percentStacked" ? Sums() : null;
            double Val(Ser s, int i) { double v = s.Vals.ElementAtOrDefault(i) ?? 0; return sums == null ? v : sums[i] == 0 ? 0 : v / sums[i]; }
            if (type.StartsWith("bar", StringComparison.Ordinal))
            {
                double gap = g.Element(C + "gapWidth").Num("val", 150) / 100, ov = g.Element(C + "overlap").Num("val", stack ? 100 : 0) / 100, m = stack ? 1 : ss.Count;
                double w = band / (m - (m - 1) * ov + gap), full = w * (m - (m - 1) * ov);
                double[] pos = new double[n], neg = new double[n];
                for (int k = 0; k < ss.Count; k++)
                    for (int i = 0; i < Math.Min(n, ss[k].Vals.Count); i++)
                    {
                        if (ss[k].Vals[i] == null) continue;
                        double v = Val(ss[k], i), from = stack ? v >= 0 ? pos[i] : neg[i] : Math.Max(sc.Min, Math.Min(sc.Max, 0)), to = stack ? from + v : v;
                        if (stack) { if (v >= 0) pos[i] = to; else neg[i] = to; }
                        double dir = hor && !catRev || !hor && catRev ? -1 : 1, c0 = CPos(i) + dir * (-full / 2 + (stack ? 0 : k * w * (1 - ov)) + w / 2) - w / 2;
                        double y0 = VPos(Math.Max(sc.Min, Math.Min(sc.Max, from)), sc), y1 = VPos(Math.Max(sc.Min, Math.Min(sc.Max, to)), sc);
                        var rc = new Rect(At(c0, y0), At(c0 + w, y1));
                        var f = PointFill(ss[k], i);
                        if (f is GradientBrush or SolidColorBrush || f != null) dc.DrawRectangle(f, ss[k].Line, rc);
                        ErrorBar(ss[k], i, v, sc, VPos, c0 + w / 2, hor);
                        if (Labels(ss[k]) is XElement lb)
                        {
                            var lp = lb.Element(C + "dLblPos").Str("val") ?? (stack ? "ctr" : "outEnd");
                            var ft = T(LabelText(lb, ss[k], i, ss[k].Vals[i].Value, 0), SizeOf(lb.Element(C + "txPr"), fs * 72 / 96) * 96 / 72, LabelBrush(lb, lp == "outEnd" ? null : f));
                            double sgn = v >= 0 ? 1 : -1;
                            Point q = hor ? new Point(lp == "ctr" ? rc.X + rc.Width / 2 - ft.Width / 2 : lp == "inEnd" ? y1 - (sgn > 0 ? ft.Width + 3 : -3) : lp == "inBase" ? y0 + (sgn > 0 ? 3 : -ft.Width - 3) : y1 + (sgn > 0 ? 4 : -ft.Width - 4), rc.Y + rc.Height / 2 - ft.Height / 2)
                                : new Point(rc.X + rc.Width / 2 - ft.Width / 2, lp == "ctr" ? rc.Y + rc.Height / 2 - ft.Height / 2 : lp == "inEnd" ? y1 + (sgn > 0 ? 2 : -ft.Height - 2) : lp == "inBase" ? y0 - (sgn > 0 ? ft.Height + 2 : -2) : y1 - (sgn > 0 ? ft.Height + 1 : -1));
                            dc.DrawText(ft, q);
                        }
                    }
                if (!stack) foreach (var s in ss) Trend(s, i => CPos(i), v => VPos(v, sc), Enumerable.Range(0, s.Vals.Count).Select(i => (double)i).ToList(), hor, p);
                continue;
            }
            if (type.StartsWith("area", StringComparison.Ordinal))
            {
                var acc = new double[n];
                var tops = new List<(Ser S, List<Point> Top)>();
                foreach (var s in ss)
                {
                    var top = Enumerable.Range(0, n).Select(i => new Point(CPos(i), VPos((stack ? acc[i] : 0) + Val(s, i), sc))).ToList();
                    var bot = Enumerable.Range(0, n).Select(i => new Point(CPos(i), stack ? VPos(acc[i], sc) : zero)).Reverse();
                    dc.DrawGeometry(s.Fill, s.Line, Poly(top.Concat(bot).ToList(), true));
                    if (stack) for (int i = 0; i < n; i++) acc[i] += Val(s, i);
                    tops.Add((s, top));
                }
                foreach (var (s, top) in tops) PointLabels(s, top, fs);
                continue;
            }
            if (type is "scatterChart" or "bubbleChart")
            {
                double big = ss.SelectMany(s => s.Sizes).Select(z => Math.Abs(z ?? 0)).DefaultIfEmpty(1).Max();
                foreach (var s in ss)
                {
                    var idx = Enumerable.Range(0, s.Vals.Count).Where(i => s.Vals[i] != null && (s.Xs.Count == 0 || s.Xs.ElementAtOrDefault(i) != null)).ToList();
                    var xv = idx.Select(i => s.Xs.Count == 0 ? i + 1 : s.Xs[i].Value).ToList();
                    var pts = idx.Select((i, k) => new Point(XPos(xv[k]), VPos(s.Vals[i].Value, sc))).ToList();
                    if (type == "bubbleChart")
                    {
                        dc.PushOpacity(.75);
                        for (int k = 0; k < pts.Count; k++) { double rr = Math.Sqrt(Math.Abs(s.Sizes.ElementAtOrDefault(idx[k]) ?? 1) / Math.Max(1e-9, big)) * Math.Min(p.Width, p.Height) / 8 * g.Element(C + "bubbleScale").Num("val", 100) / 100; dc.DrawEllipse(s.Fill, s.Line, pts[k], rr, rr); }
                        dc.Pop();
                    }
                    else
                    {
                        if (s.Line != null && s.El.At(C + "spPr", N.A + "ln", N.A + "noFill") == null) dc.DrawGeometry(null, s.Line, s.Smooth ? SmoothLine(pts) : Poly(pts, false));
                        for (int k = 0; k < pts.Count; k++) { ErrorBar(s, idx[k], s.Vals[idx[k]].Value, sc, VPos, pts[k].X, false); Marker(s, pts[k]); }
                        Trend(s, v => XPos(v), v => VPos(v, sc), xv, false, p);
                    }
                    PointLabels(s, pts, fs);
                }
                continue;
            }
            // line and stock
            if (type == "stockChart" || g.Element(C + "hiLowLines") != null)
            {
                var pen = LinePen(g.Element(C + "hiLowLines").El(C + "spPr"), r.Ctx.Scheme("tx1"), 1);
                for (int i = 0; i < n; i++) { var v = ss.Select(s => s.Vals.ElementAtOrDefault(i)).Where(x => x != null).Select(x => x.Value).ToList(); if (v.Count > 1) dc.DrawLine(pen, new Point(CPos(i), VPos(v.Min(), sc)), new Point(CPos(i), VPos(v.Max(), sc))); }
            }
            // up/down bars: from the first series to the last in each category
            if (g.Element(C + "upDownBars") is XElement ud && ss.Count > 1)
            {
                double gap = ud.Element(C + "gapWidth").Num("val", 150) / 100, wbar = band / (1 + gap);
                var upF = X.FillOf(ud.At(C + "upBars", C + "spPr")) is XElement uf ? r.Brush(uf, 10, 10, null, part) : new SolidColorBrush(r.Ctx.Scheme("bg1"));
                var dnF = X.FillOf(ud.At(C + "downBars", C + "spPr")) is XElement df ? r.Brush(df, 10, 10, null, part) : new SolidColorBrush(ColorMath.Mix(r.Ctx.Scheme("tx1"), r.Ctx.Scheme("bg1"), .25));
                var edge = new Pen(new SolidColorBrush(r.Ctx.Scheme("tx1")), .75);
                for (int i = 0; i < n; i++)
                {
                    if (ss[0].Vals.ElementAtOrDefault(i) is not double v0 || ss[ss.Count - 1].Vals.ElementAtOrDefault(i) is not double v1) continue;
                    double ya = VPos(v0, sc), yb = VPos(v1, sc);
                    dc.DrawRectangle(v1 >= v0 ? upF : dnF, edge, new Rect(CPos(i) - wbar / 2, Math.Min(ya, yb), wbar, Math.Max(1, Math.Abs(ya - yb))));
                }
            }
            var drop = g.Element(C + "dropLines") is XElement dl ? LinePen(dl.Element(C + "spPr"), ColorMath.Mix(r.Ctx.Scheme("tx1"), r.Ctx.Scheme("bg1"), .4), .75) : null;
            double floor = VPos(Math.Max(sc.Min, Math.Min(sc.Max, 0)), sc);
            var sum2 = new double[n];
            foreach (var s in ss)
            {
                var seg = new List<Point>(); var all = new List<Point>();
                void Flush() { if (seg.Count > 1 && s.Line != null) dc.DrawGeometry(null, s.Line, s.Smooth ? SmoothLine(seg) : Poly(seg, false)); seg = new List<Point>(); }
                for (int i = 0; i < Math.Min(n, s.Vals.Count); i++)
                {
                    if (s.Vals[i] == null) { Flush(); continue; }
                    double v = Val(s, i); if (stack) v = sum2[i] += v;
                    var q = new Point(CPos(i), VPos(v, sc)); seg.Add(q); all.Add(q);
                    ErrorBar(s, i, v, sc, VPos, q.X, false);
                }
                Flush();
                if (drop != null) foreach (var q in all) dc.DrawLine(drop, q, new Point(q.X, floor));
                foreach (var q in all) Marker(s, q);
                Trend(s, i => CPos(i), v => VPos(v, sc), Enumerable.Range(0, s.Vals.Count).Select(i => (double)i).ToList(), false, p);
                PointLabels(s, all, fs);
            }
        }

        // axes
        var axC = ColorMath.Mix(r.Ctx.Scheme("tx1"), r.Ctx.Scheme("bg1"), .75);
        if (catAx != null && !catAx.Element(C + "delete").Bool("val") && LinePen(catAx.Element(C + "spPr"), axC, 1) is Pen cp) { if (hor) dc.DrawLine(cp, new Point(zero, p.Y), new Point(zero, p.Bottom)); else dc.DrawLine(cp, new Point(p.X, xy ? p.Bottom : zero), new Point(p.Right, xy ? p.Bottom : zero)); }
        if (!vs.Deleted && LinePen(valAx.Element(C + "spPr"), axC, 1) is Pen vp) { if (hor) dc.DrawLine(vp, p.BottomLeft, p.BottomRight); else dc.DrawLine(vp, p.TopLeft, p.BottomLeft); }
        if (table) DataTable(p, cats, sers, n, band, lab, left, fs);
        else if (!catHidden)
        {
            if (xy) foreach (var t in Ticks(xs)) { var f = T(Fmt(t, xs.Fmt), fs); dc.DrawText(f, new Point(XPos(t) - f.Width / 2, p.Bottom + 4)); }
            else
            {
                int skip = hor ? Math.Max(1, (int)Math.Ceiling(fs * 1.15 / band)) : slant ? Math.Max(1, (int)Math.Ceiling(fs * 1.1 / band)) : 1;
                for (int i = 0; i < cats.Count; i += skip)
                {
                    var f = T(cats[i], fs);
                    if (hor) { f.MaxTextWidth = Math.Max(10, catW); f.MaxLineCount = 1; f.Trimming = TextTrimming.CharacterEllipsis; f.TextAlignment = TextAlignment.Right; dc.DrawText(f, new Point(p.X - 6 - f.MaxTextWidth, CPos(i) - f.Height / 2)); }
                    else if (slant) { dc.PushTransform(new RotateTransform(-45, CPos(i), p.Bottom + 4)); dc.DrawText(f, new Point(CPos(i) - f.Width, p.Bottom + 4)); dc.Pop(); }
                    else dc.DrawText(f, new Point(CPos(i) - f.Width / 2, p.Bottom + 4));
                }
            }
        }
    }

    void DataTable(Rect p, List<string> cats, List<Ser> sers, int n, double band, double h, double left, double fs)
    {
        var pen = new Pen(new SolidColorBrush(ColorMath.Mix(r.Ctx.Scheme("tx1"), r.Ctx.Scheme("bg1"), .8)), 1);
        for (int k = 0; k <= sers.Count + 1; k++) dc.DrawLine(pen, new Point(k == 0 ? p.X : p.X - left, p.Bottom + k * h), new Point(p.Right, p.Bottom + k * h));
        for (int i = 0; i <= n; i++) dc.DrawLine(pen, new Point(p.X + i * band, p.Bottom), new Point(p.X + i * band, p.Bottom + (sers.Count + 1) * h));
        void Cell(string s, double x, double w, int row) { var f = T(s, fs * .9); f.MaxTextWidth = Math.Max(4, w); f.MaxLineCount = 1; f.Trimming = TextTrimming.CharacterEllipsis; f.TextAlignment = TextAlignment.Center; dc.DrawText(f, new Point(x, p.Bottom + row * h + (h - f.Height) / 2)); }
        for (int i = 0; i < n; i++) { Cell(cats.ElementAtOrDefault(i), p.X + i * band, band, 0); for (int k = 0; k < sers.Count; k++) Cell(sers[k].Vals.ElementAtOrDefault(i) is double v ? Fmt(v, sers[k].Fmt) : "", p.X + i * band, band, k + 1); }
        for (int k = 0; k < sers.Count; k++) Cell(sers[k].Name, p.X - left, left - 4, k + 1);
    }

    Rect AxisTitle(Rect a, string s, string side)
    {
        var f = T(s, baseSize * 1.05);
        if (side == "b") { dc.DrawText(f, new Point(a.X + (a.Width - f.Width) / 2, a.Bottom - f.Height)); return Cut(a, "b", f.Height + 4); }
        double x = side == "l" ? a.X : a.Right - f.Height, y = a.Y + (a.Height + f.Width) / 2;
        dc.PushTransform(new RotateTransform(-90, x, y)); dc.DrawText(f, new Point(x, y)); dc.Pop();
        return Cut(a, side, f.Height + 4);
    }

    void PointLabels(Ser s, List<Point> pts, double fs)
    {
        if (Labels(s) is not XElement lb) return;
        var pos = lb.Element(C + "dLblPos").Str("val") ?? "t";
        int k = 0;
        for (int i = 0; i < s.Vals.Count && k < pts.Count; i++)
        {
            if (s.Vals[i] == null) continue;
            var f = T(LabelText(lb, s, i, s.Vals[i].Value, 0), SizeOf(lb.Element(C + "txPr"), fs * 72 / 96) * 96 / 72, LabelBrush(lb, null));
            var p = pts[k++];
            dc.DrawText(f, pos switch { "b" => new Point(p.X - f.Width / 2, p.Y + 5), "l" => new Point(p.X - f.Width - 6, p.Y - f.Height / 2), "r" => new Point(p.X + 6, p.Y - f.Height / 2), "ctr" => new Point(p.X - f.Width / 2, p.Y - f.Height / 2), _ => new Point(p.X - f.Width / 2, p.Y - f.Height - 5) });
        }
    }

    void ErrorBar(Ser s, int i, double v, Scale sc, Func<double, Scale, double> vpos, double c, bool hor)
    {
        if (s.El.Element(C + "errBars") is not XElement e) return;
        var vals = s.Vals.Where(x => x != null).Select(x => x.Value).ToList();
        double q = e.Element(C + "val").Num("val", 1), avg = vals.Average(), sd = Math.Sqrt(vals.Sum(x => (x - avg) * (x - avg)) / Math.Max(1, vals.Count - 1));
        double d = e.Element(C + "errValType").Str("val") switch { "percentage" => Math.Abs(v) * q / 100, "stdDev" => sd * q, "stdErr" => sd / Math.Sqrt(vals.Count), _ => q };
        var pen = LinePen(e.Element(C + "spPr"), r.Ctx.Scheme("tx1"), 1);
        double a = vpos(Math.Max(sc.Min, v - d), sc), b = vpos(Math.Min(sc.Max, v + d), sc);
        void L(double c0, double v0, double c1, double v1) => dc.DrawLine(pen, hor ? new Point(v0, c0) : new Point(c0, v0), hor ? new Point(v1, c1) : new Point(c1, v1));
        L(c, a, c, b);
        if (!e.Element(C + "noEndCap").Bool("val")) { L(c - 4, a, c + 4, a); L(c - 4, b, c + 4, b); }
        _ = i;
    }

    void Trend(Ser s, Func<double, double> xp, Func<double, double> yp, List<double> xv, bool hor, Rect clip)
    {
        foreach (var t in s.El.Elements(C + "trendline"))
        {
            var d = xv.Select((x, i) => (X: x, Y: s.Vals.Where(v => v != null).Select(v => v.Value).ElementAtOrDefault(i))).ToList();
            if (d.Count < 2) return;
            var type = t.Element(C + "trendlineType").Str("val");
            Func<double, double> f;
            (double A, double B) Fit(IEnumerable<(double X, double Y)> q) { var l = q.ToList(); double mx = l.Average(v => v.X), my = l.Average(v => v.Y), den = l.Sum(v => (v.X - mx) * (v.X - mx)), b = den == 0 ? 0 : l.Sum(v => (v.X - mx) * (v.Y - my)) / den; return (my - b * mx, b); }
            if (type == "movingAvg")
            {
                int per = Math.Max(2, t.Element(C + "period").Int("val", 2));
                var pts = Enumerable.Range(per - 1, Math.Max(0, d.Count - per + 1)).Select(i => new Point(xp(d[i].X), yp(d.Skip(i - per + 1).Take(per).Average(v => v.Y)))).ToList();
                dc.DrawGeometry(null, LinePen(t.Element(C + "spPr"), Accent(s.Idx), 1.5), Poly(pts, false));
                continue;
            }
            if (type == "exp" && d.All(v => v.Y > 0)) { var (a, b) = Fit(d.Select(v => (v.X, Math.Log(v.Y)))); f = x => Math.Exp(a + b * x); }
            else if (type == "log") { double off = d.Min(v => v.X) <= 0 ? 1 - d.Min(v => v.X) : 0; var (a, b) = Fit(d.Select(v => (Math.Log(v.X + off), v.Y))); f = x => a + b * Math.Log(x + off); }
            else if (type == "poly" && d.Count > 2) f = Quad(d);
            else { var (a, b) = Fit(d); f = x => a + b * x; }
            double lo = d.Min(v => v.X), hi = d.Max(v => v.X);
            var line = Enumerable.Range(0, 41).Select(i => lo + (hi - lo) * i / 40).Select(x => hor ? new Point(yp(f(x)), xp(x)) : new Point(xp(x), yp(f(x)))).ToList();
            dc.PushClip(new RectangleGeometry(clip));
            dc.DrawGeometry(null, LinePen(t.Element(C + "spPr"), Accent(s.Idx), 1.5), Poly(line, false));
            dc.Pop();
        }
    }

    static Func<double, double> Quad(List<(double X, double Y)> d)
    {
        double S(int p, int q) => d.Sum(v => Math.Pow(v.X, p) * (q == 1 ? v.Y : 1));
        var m = new[,] { { d.Count, S(1, 0), S(2, 0), S(0, 1) }, { S(1, 0), S(2, 0), S(3, 0), S(1, 1) }, { S(2, 0), S(3, 0), S(4, 0), S(2, 1) } };
        for (int i = 0; i < 3; i++)
        {
            if (Math.Abs(m[i, i]) < 1e-12) return _ => d.Average(v => v.Y);
            for (int k = 0; k < 3; k++) if (k != i) { double f = m[k, i] / m[i, i]; for (int j = i; j < 4; j++) m[k, j] -= f * m[i, j]; }
        }
        double a = m[0, 3] / m[0, 0], b = m[1, 3] / m[1, 1], c = m[2, 3] / m[2, 2];
        return x => a + b * x + c * x * x;
    }
}
