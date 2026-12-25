using System.Text.RegularExpressions;

namespace Hakushi;

/// <summary>Reads the static drawing subset of SVG: paths, basic shapes, text, groups, gradients and simple CSS.</summary>
sealed class SvgImport
{
    public sealed class Piece { public Geometry Geo; public Brush Fill; public Pen Pen; public double Opacity = 1; public Color? Solid, Stroke; }

    readonly Dictionary<string, XElement> ids = new();
    readonly Dictionary<string, Dictionary<string, string>> css = new();
    public readonly List<Piece> Pieces = new();
    public Rect View;

    SvgImport(XElement root)
    {
        foreach (var e in root.DescendantsAndSelf()) if (e.Str("id") is string id) ids[id] = e;
        foreach (var st in root.Descendants().Where(e => e.Name.LocalName == "style"))
            foreach (Match m in Regex.Matches(Regex.Replace(st.Value, @"/\*.*?\*/", "", RegexOptions.Singleline), @"([^{}]+)\{([^}]*)\}"))
                foreach (var sel in m.Groups[1].Value.Split(',')) { var k = sel.Trim(); if (!css.TryGetValue(k, out var d)) css[k] = d = new Dictionary<string, string>(); Decl(m.Groups[2].Value, d); }
        var vb = Nums(root.Str("viewBox") ?? "");
        double w = Len(root.Str("width"), vb.Count == 4 ? vb[2] : 300), h = Len(root.Str("height"), vb.Count == 4 ? vb[3] : 150);
        if (root.Str("width")?.EndsWith("%", StringComparison.Ordinal) == true && vb.Count == 4) { w = vb[2]; h = vb[3]; }
        View = new Rect(0, 0, Math.Max(1, w), Math.Max(1, h));
        var m0 = Matrix.Identity;
        if (vb.Count == 4 && vb[2] > 0 && vb[3] > 0) { double k = Math.Min(w / vb[2], h / vb[3]); m0.Translate(-vb[0] - vb[2] / 2, -vb[1] - vb[3] / 2); m0.Scale(k, k); m0.Translate(w / 2, h / 2); }
        Walk(root, m0, new Dictionary<string, string>(), 1, 0);
    }

    public static SvgImport Load(byte[] data)
    {
        using var r = System.Xml.XmlReader.Create(new MemoryStream(data), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Ignore, XmlResolver = null });
        var root = XDocument.Load(r).Root;
        if (root.Name.LocalName != "svg") throw new InvalidDataException("SVG ファイルではありません。");
        return new SvgImport(root);
    }

    public static byte[] ToPng(byte[] data)
    {
        var s = Load(data);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) foreach (var p in s.Pieces) { dc.PushOpacity(p.Opacity); dc.DrawGeometry(p.Fill, p.Pen, p.Geo); dc.Pop(); }
        double k = Math.Max(1, Math.Min(8, 1600 / Math.Max(s.View.Width, s.View.Height)));
        int w = (int)Math.Ceiling(s.View.Width * k), h = (int)Math.Ceiling(s.View.Height * k);
        var b = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96 * k, 96 * k, PixelFormats.Pbgra32);
        b.Render(v);
        return Imaging.Png(b);
    }

    /// <summary>Converts the drawing to a group of editable shapes.</summary>
    public static XElement ToShapes(byte[] data, Box b)
    {
        var s = Load(data);
        var g = Shp.NewGroup(b, "グラフィック");
        Shp.SetChildFrame(g, s.View);
        foreach (var p in s.Pieces)
        {
            var r = p.Geo.Bounds;
            if (r.IsEmpty) continue;
            if (r.Width < .1) r.Width = .1; if (r.Height < .1) r.Height = .1;
            var e = Editor.Freeform(p.Geo, r, "フリーフォーム");
            Shp.Inner(e).Element(N.P + "style")?.Remove();
            var sp = Shp.SpPr(e);
            string a = p.Opacity < 1 ? $"<a:alpha val=\"{(int)(p.Opacity * 1e5)}\"/>" : "";
            X.SetFill(sp, p.Solid is Color c ? Shp.Solid(ColorMath.Hex(c), a) : new XElement(N.A + "noFill"), X.SpPrOrder);
            var ln = sp.Child(N.A + "ln", X.SpPrOrder);
            if (p.Stroke is Color q) ln.Set("w", X.S(X.ToEmu(p.Pen.Thickness * b.W / s.View.Width)));
            X.SetFill(ln, p.Stroke is Color q2 ? Shp.Solid(ColorMath.Hex(q2), a) : new XElement(N.A + "noFill"), X.LnOrder);
            g.Add(e);
        }
        return g;
    }

    static void Decl(string s, Dictionary<string, string> d) { foreach (var p in s.Split(';')) { int i = p.IndexOf(':'); if (i > 0) d[p.Substring(0, i).Trim()] = p.Substring(i + 1).Replace("!important", "").Trim(); } }
    static List<double> Nums(string s) => Regex.Matches(s, @"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?").Cast<Match>().Select(m => double.Parse(m.Value, X.Inv)).ToList();

    static double Len(string s, double def)
    {
        if (string.IsNullOrEmpty(s)) return def;
        var m = Regex.Match(s, @"^\s*([-+]?[\d.]+(?:[eE][-+]?\d+)?)\s*(\w*|%)");
        if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, X.Inv, out var v)) return def;
        return m.Groups[2].Value switch { "pt" => v * 96 / 72, "mm" => v * 96 / 25.4, "cm" => v * 96 / 2.54, "in" => v * 96, "em" => v * 16, "%" => def * v / 100, _ => v };
    }

    static Matrix Transform(string s)
    {
        var m = Matrix.Identity;
        foreach (Match t in Regex.Matches(s ?? "", @"(\w+)\s*\(([^)]*)\)"))
        {
            var a = Nums(t.Groups[2].Value);
            if (a.Count == 0) continue;
            var n = Matrix.Identity;
            switch (t.Groups[1].Value)
            {
                case "matrix" when a.Count == 6: n = new Matrix(a[0], a[1], a[2], a[3], a[4], a[5]); break;
                case "translate": n.Translate(a[0], a.Count > 1 ? a[1] : 0); break;
                case "scale": n.Scale(a[0], a.Count > 1 ? a[1] : a[0]); break;
                case "rotate": if (a.Count > 2) n.RotateAt(a[0], a[1], a[2]); else n.Rotate(a[0]); break;
                case "skewX": n.Skew(a[0], 0); break;
                case "skewY": n.Skew(0, a[0]); break;
            }
            m = Matrix.Multiply(n, m);
        }
        return m;
    }

    static readonly string[] Inherited = { "fill", "stroke", "stroke-width", "stroke-linecap", "stroke-linejoin", "stroke-dasharray", "fill-opacity", "stroke-opacity", "fill-rule", "color", "font-size", "font-family", "font-weight", "font-style", "text-anchor", "visibility" };

    Dictionary<string, string> Style(XElement e, Dictionary<string, string> parent)
    {
        var d = parent.Where(p => Inherited.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
        foreach (var a in e.Attributes().Where(a => a.Name.Namespace == XNamespace.None)) d[a.Name.LocalName] = a.Value;
        void Rule(string k) { if (css.TryGetValue(k, out var r)) foreach (var p in r) d[p.Key] = p.Value; }
        Rule("*"); Rule(e.Name.LocalName);
        foreach (var c in (e.Str("class") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) { Rule("." + c); Rule(e.Name.LocalName + "." + c); }
        if (e.Str("id") is string id) Rule("#" + id);
        Decl(e.Str("style") ?? "", d);
        return d;
    }

    static string Href(XElement e) => (e.Str("href") ?? e.Attributes().FirstOrDefault(a => a.Name.LocalName == "href")?.Value ?? "").TrimStart('#');

    void Walk(XElement e, Matrix m, Dictionary<string, string> parent, double op, int depth)
    {
        if (depth > 60) return;
        var st = Style(e, parent);
        string G(string k, string def = null) => st.TryGetValue(k, out var v) ? v : def;
        if (G("display") == "none" || G("visibility") == "hidden") return;
        m = Matrix.Multiply(Transform(e.Str("transform")), m);
        op *= Math.Min(1, Len(G("opacity"), 1));
        double N1(string a, double def = 0) => Len(e.Str(a), def);
        Geometry g = null;
        switch (e.Name.LocalName)
        {
            case "svg": case "g": case "a": case "switch": foreach (var c in e.Elements()) Walk(c, m, st, op, depth + 1); return;
            case "use":
                if (!ids.TryGetValue(Href(e), out var t) || t == e || e.Ancestors().Contains(t)) return;
                var um = Matrix.Identity; um.Translate(N1("x"), N1("y"));
                if (t.Name.LocalName == "symbol")
                {
                    var vb = Nums(t.Str("viewBox") ?? "");
                    if (vb.Count == 4) { double k = Math.Min(N1("width", vb[2]) / vb[2], N1("height", vb[3]) / vb[3]); var s = new Matrix(k, 0, 0, k, -vb[0] * k, -vb[1] * k); um = Matrix.Multiply(s, um); }
                    foreach (var c in t.Elements()) Walk(c, Matrix.Multiply(um, m), st, op, depth + 1);
                }
                else Walk(t, Matrix.Multiply(um, m), st, op, depth + 1);
                return;
            case "path":
                try { g = Geometry.Parse(FixArcs(e.Str("d") ?? "")); } catch (FormatException) { return; }
                break;
            case "rect": { double rx = N1("rx", N1("ry")), ry = N1("ry", rx); g = new RectangleGeometry(new Rect(N1("x"), N1("y"), Math.Max(0, N1("width")), Math.Max(0, N1("height"))), rx, ry); break; }
            case "circle": g = new EllipseGeometry(new Point(N1("cx"), N1("cy")), N1("r"), N1("r")); break;
            case "ellipse": g = new EllipseGeometry(new Point(N1("cx"), N1("cy")), N1("rx"), N1("ry")); break;
            case "line": g = new LineGeometry(new Point(N1("x1"), N1("y1")), new Point(N1("x2"), N1("y2"))); break;
            case "polyline":
            case "polygon":
                {
                    var n = Nums(e.Str("points") ?? "");
                    if (n.Count < 4) return;
                    var pts = Enumerable.Range(0, n.Count / 2).Select(i => new Point(n[2 * i], n[2 * i + 1])).ToList();
                    g = new PathGeometry(new[] { new PathFigure(pts[0], new[] { new PolyLineSegment(pts.Skip(1), true) }, e.Name.LocalName == "polygon") });
                    break;
                }
            case "text": g = Text(e, st); break;
            default: return;
        }
        if (g == null || g.IsEmpty()) return;
        var pg = PathGeometry.CreateFromGeometry(g);
        pg.FillRule = G("fill-rule") == "evenodd" ? FillRule.EvenOdd : FillRule.Nonzero;
        var box = pg.Bounds;
        pg.Transform = new MatrixTransform(m);
        var flat = PathGeometry.CreateFromGeometry(pg); flat.FillRule = pg.FillRule;
        double scale = Math.Sqrt(Math.Abs(m.Determinant)), sw = Len(G("stroke-width"), 1) * scale;
        var p = new Piece { Geo = flat, Opacity = op };
        var fc = Paint(G("fill", "black"), G("color"), Len(G("fill-opacity"), 1), box, m, out p.Solid);
        var sc = Paint(G("stroke", "none"), G("color"), Len(G("stroke-opacity"), 1), box, m, out p.Stroke);
        if (e.Name.LocalName == "line") { fc = null; p.Solid = null; }
        p.Fill = fc;
        if (sc != null && sw > 0)
        {
            var cap = G("stroke-linecap") switch { "round" => PenLineCap.Round, "square" => PenLineCap.Square, _ => PenLineCap.Flat };
            p.Pen = new Pen(sc, sw) { StartLineCap = cap, EndLineCap = cap, DashCap = cap, LineJoin = G("stroke-linejoin") switch { "round" => PenLineJoin.Round, "bevel" => PenLineJoin.Bevel, _ => PenLineJoin.Miter }, MiterLimit = 4 };
            var da = Nums(G("stroke-dasharray") ?? "");
            if (da.Count > 0 && da.Sum() > 0) p.Pen.DashStyle = new DashStyle(da.Select(x => x * scale / sw), 0);
        }
        else p.Stroke = null;
        if (p.Fill != null || p.Pen != null) Pieces.Add(p);
    }

    /// <summary>Arc flags may be written without separators, which WPF does not accept.</summary>
    static string FixArcs(string d) => Regex.Replace(d, @"([aA])([^a-zA-Z]*)", m =>
    {
        var s = m.Groups[2].Value;
        var num = new Regex(@"\G[\s,]*([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)"); var flag = new Regex(@"\G[\s,]*([01])");
        var o = new StringBuilder(m.Groups[1].Value);
        int at = 0;
        for (int i = 0; ; i++) { var k = (i % 7 is 3 or 4 ? flag : num).Match(s, at); if (!k.Success) break; o.Append(k.Groups[1].Value).Append(' '); at = k.Index + k.Length; }
        return o.ToString();
    });

    static Geometry Text(XElement e, Dictionary<string, string> st)
    {
        var res = new GeometryGroup { FillRule = FillRule.Nonzero };
        double x = Len(e.Str("x"), 0), y = Len(e.Str("y"), 0);
        string G(string k, string def) => st.TryGetValue(k, out var v) ? v : def;
        double size = Len(G("font-size", "16"), 16);
        var face = new Typeface(new FontFamily(G("font-family", "Yu Gothic UI").Replace("'", "").Replace("\"", "")), G("font-style", "") == "italic" ? FontStyles.Italic : FontStyles.Normal, G("font-weight", "") is "bold" or "600" or "700" or "800" or "900" ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        foreach (var n in e.Nodes())
        {
            var t = n is XText q ? q.Value : n is XElement { Name.LocalName: "tspan" } c ? c.Value : null;
            if (n is XElement ts) { x = ts.Str("x") != null ? Len(ts.Str("x"), x) : x; y = ts.Str("y") != null ? Len(ts.Str("y"), y) : y + (ts.Str("dy")?.EndsWith("em", StringComparison.Ordinal) == true ? Nums(ts.Str("dy"))[0] * size : Len(ts.Str("dy"), 0)); }
            t = Regex.Replace(t ?? "", @"\s+", " ");
            if (t.Trim().Length == 0) continue;
            var ft = new FormattedText(t.Trim(), X.Inv, FlowDirection.LeftToRight, face, Math.Max(.1, size), Brushes.Black, 1);
            double off = G("text-anchor", "") switch { "middle" => ft.Width / 2, "end" => ft.Width, _ => 0 };
            res.Children.Add(ft.BuildGeometry(new Point(x - off, y - ft.Baseline)));
            x += ft.WidthIncludingTrailingWhitespace;
        }
        return res;
    }

    static Color? Parse(string s)
    {
        s = s.Trim();
        var m = Regex.Match(s, @"^rgba?\(([^)]*)\)");
        if (m.Success) { var n = Nums(m.Groups[1].Value); if (n.Count < 3) return null; double k = m.Value.Contains("%") ? 2.55 : 1; return Color.FromArgb(n.Count > 3 ? ColorMath.B(n[3]) : (byte)255, (byte)Math.Min(255, n[0] * k), (byte)Math.Min(255, n[1] * k), (byte)Math.Min(255, n[2] * k)); }
        if (s.Length == 5 && s[0] == '#') s = "#" + s[4] + s.Substring(1, 3);
        else if (s.Length == 9 && s[0] == '#') s = "#" + s.Substring(7) + s.Substring(1, 6);
        try { return (Color)ColorConverter.ConvertFromString(s); } catch (FormatException) { return null; }
    }

    Brush Paint(string s, string current, double op, Rect box, Matrix m, out Color? solid)
    {
        solid = null;
        if (string.IsNullOrEmpty(s) || s is "none" or "transparent") return null;
        if (s == "currentColor") s = current ?? "black";
        var u = Regex.Match(s, @"^url\(['""]?#([^)'""]+)['""]?\)");
        if (u.Success)
        {
            if (!ids.TryGetValue(u.Groups[1].Value, out var g)) return null;
            var src = g;
            for (int i = 0; i < 5 && !src.Elements().Any(x => x.Name.LocalName == "stop") && ids.TryGetValue(Href(src), out var n); i++) src = n;
            var stops = new GradientStopCollection();
            foreach (var t in src.Elements().Where(x => x.Name.LocalName == "stop"))
            {
                var d = Style(t, new Dictionary<string, string>());
                var c = Parse(d.TryGetValue("stop-color", out var v) ? v : "black") ?? Colors.Black;
                c.A = ColorMath.B(c.A / 255.0 * Len(d.TryGetValue("stop-opacity", out var o) ? o : "1", 1) * op);
                var of = t.Str("offset") ?? "0";
                stops.Add(new GradientStop(c, of.EndsWith("%", StringComparison.Ordinal) ? Nums(of)[0] / 100 : Len(of, 0)));
            }
            if (stops.Count == 0) return null;
            solid = stops[stops.Count / 2].Color;
            bool user = g.Str("gradientUnits") == "userSpaceOnUse";
            double P(string a, double def) { var v = g.Str(a); return v == null ? def : v.EndsWith("%", StringComparison.Ordinal) ? Nums(v)[0] / 100 : Len(v, def); }
            var gm = Transform(g.Str("gradientTransform"));
            if (!user) { gm.Scale(box.Width, box.Height); gm.Translate(box.X, box.Y); }
            gm.Append(m);
            GradientBrush b = g.Name.LocalName == "radialGradient"
                ? new RadialGradientBrush(stops) { Center = new Point(P("cx", .5), P("cy", .5)), GradientOrigin = new Point(P("fx", P("cx", .5)), P("fy", P("cy", .5))), RadiusX = P("r", .5), RadiusY = P("r", .5) }
                : new LinearGradientBrush(stops, new Point(P("x1", 0), P("y1", 0)), new Point(P("x2", 1), P("y2", 0)));
            b.MappingMode = BrushMappingMode.Absolute; b.Transform = new MatrixTransform(gm);
            return b;
        }
        if (Parse(s) is not Color k) return null;
        k.A = ColorMath.B(k.A / 255.0 * op);
        solid = k;
        return new SolidColorBrush(k);
    }
}
