namespace Hakushi;

/// <summary>SmartArt style diagrams, built as editable groups of shapes from an indented outline.</summary>
static class Diagram
{
    public static readonly (string Id, string Label, string Group)[] Kinds =
    {
        ("listBlock", "カード型リスト", "リスト"), ("listVertical", "縦方向箇条書きリスト", "リスト"), ("listHorizontal", "横方向箇条書きリスト", "リスト"), ("listIcon", "番号付きリスト", "リスト"),
        ("process", "基本ステップ", "手順"), ("chevron", "プロセス (矢印型)", "手順"), ("processVertical", "縦方向プロセス", "手順"), ("timeline", "タイムライン", "手順"), ("steps", "段階的な上昇", "手順"), ("arrowProcess", "矢印上のプロセス", "手順"),
        ("cycle", "基本の循環", "循環"), ("cycleBlock", "ブロック循環", "循環"), ("radial", "放射", "循環"),
        ("org", "組織図", "階層構造"), ("orgHorizontal", "横方向階層", "階層構造"),
        ("venn", "基本ベン図", "集合関係"), ("target", "ターゲット", "集合関係"), ("balance", "対比", "集合関係"), ("funnel", "じょうご", "集合関係"),
        ("matrix", "基本マトリックス", "マトリックス"), ("pyramid", "基本ピラミッド", "ピラミッド"), ("pyramidInv", "反転ピラミッド", "ピラミッド"),
    };

    public const string SampleText = "項目 1\n\t説明\n項目 2\n\t説明\n項目 3\n\t説明";

    public sealed class Node { public string Text; public List<Node> Kids = new(); public double X, W; }

    public static List<Node> Parse(string text)
    {
        var root = new Node();
        var stack = new List<(int L, Node N)> { (-1, root) };
        foreach (var line in (text ?? "").Replace("\r", "").Split('\n'))
        {
            if (line.Trim().Length == 0) continue;
            int lv = line.TakeWhile(c => c == '\t').Count();
            while (stack.Count > 1 && stack[stack.Count - 1].L >= lv) stack.RemoveAt(stack.Count - 1);
            var n = new Node { Text = line.Trim() };
            stack[stack.Count - 1].N.Kids.Add(n);
            stack.Add((lv, n));
        }
        return root.Kids;
    }

    const string Uri = "{5F9E5B1C-7D0B-49A5-9E0E-4B5B6A0D7E21}";
    static readonly XNamespace H = "urn:hakushi:diagram";

    public static (string Kind, string Text)? Source(XElement grp)
    {
        var s = Shp.IsGroup(grp) ? Shp.NvPr(grp)?.Descendants(H + "src").FirstOrDefault() : null;
        return s == null ? null : (s.Str("kind"), s.Value);
    }

    static string Clr(int i, string scheme) => scheme == "colorful" ? "accent" + (i % 6 + 1).ToString(X.Inv) : scheme ?? "accent1";

    public static XElement Build(string kind, string text, Box b, string scheme = "accent1")
    {
        var g = Shp.NewGroup(b, "図表");
        var nodes = Parse(text);
        if (nodes.Count == 0) nodes.Add(new Node { Text = "[テキスト]" });
        int n = nodes.Count, k = 0;
        double W = b.W, HH = b.H;

        static string Inside(Node nd) => string.Join("\n", Flat(nd.Kids, 0));
        static IEnumerable<string> Flat(IEnumerable<Node> l, int lv) => l.SelectMany(x => new[] { new string('　', lv) + "・" + x.Text }.Concat(Flat(x.Kids, lv + 1)));

        static double Fit(string t, double w, double h, double max)
        {
            var lines = (t ?? "").Split('\n');
            for (double s = max; s > 8; s -= 1)
            {
                double px = s * 96 / 72; var wide = lines.Select(l => l.Sum(c => c < 0x2000 ? .6 : 1.04) * px / Math.Max(1, w - 16)).ToList();
                if (s > 11 && lines.Where((l, i) => l.Length <= 8 && wide[i] > 1).Any()) continue; // short labels stay on one line
                double rows = wide.Sum(v => Math.Max(1, Math.Ceiling(v)));
                if (rows * px * 1.8 <= h - 6) return s;
            }
            return 8;
        }

        XElement Add(string prst, double x, double y, double w, double h, string t, string fill, bool soft = false, bool plain = false, string align = "ctr", double max = 24, double rot = 0, string adj = null, string line = "lt1")
        {
            var s = Shp.NewShape(prst, new Box(b.X + x, b.Y + y, Math.Max(1, w), Math.Max(1, h)) { Rot = rot }, "図形 " + (++k).ToString(X.Inv), t);
            var sp = Shp.SpPr(s);
            if (adj != null) sp.Element(N.A + "prstGeom").Element(N.A + "avLst").Add(adj.Split(';').Select(a => a.Split('=')).Select(a => new XElement(N.A + "gd", new XAttribute("name", a[0]), new XAttribute("fmla", "val " + a[1]))));
            sp.Add(plain ? new XElement(N.A + "noFill") : Shp.Solid(fill, soft ? "<a:lumMod val=\"20000\"/><a:lumOff val=\"80000\"/>" : ""));
            sp.Add(plain ? Shp.Frag("<a:ln><a:noFill/></a:ln>") : new XElement(N.A + "ln", new XAttribute("w", 12700), Shp.Solid(line)));
            var body = Shp.TxBody(s);
            body.Element(N.A + "bodyPr").Set("lIns", 60000L).Set("rIns", 60000L).Set("tIns", 30000L).Set("bIns", 30000L);
            double round = prst == "ellipse" ? .7 : prst == "triangle" ? .5 : 1, size = Fit(t, w * round, h * round, max);
            foreach (var p in body.Elements(N.A + "p"))
            {
                p.Element(N.A + "pPr")?.Set("algn", align);
                foreach (var r in p.Descendants().Where(e => e.Name.LocalName is "rPr" or "endParaRPr"))
                {
                    r.Set("sz", (long)(size * 100));
                    if (soft || plain) r.AddFirst(Shp.Solid("tx1"));
                }
            }
            g.Add(s);
            return s;
        }
        void Line(double x1, double y1, double x2, double y2, string clr, string tail = null, double w = 1.5)
        {
            var c = Shp.NewConnector("line", new Box(b.X + Math.Min(x1, x2), b.Y + Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1)) { FlipH = x2 < x1, FlipV = y2 < y1 }, "線 " + (++k).ToString(X.Inv), tail);
            var ln = Shp.SpPr(c).Element(N.A + "ln");
            ln.Set("w", (long)(w * 12700));
            X.SetFill(ln, Shp.Solid(clr), X.LnOrder);
            g.Add(c);
        }

        bool sub = nodes.Any(x => x.Kids.Count > 0);
        switch (kind)
        {
            case "listVertical":
                {
                    double h = HH / n;
                    for (int i = 0; i < n; i++)
                    {
                        double th = sub ? h * .42 : h * .86;
                        Add("roundRect", 0, i * h, W, th, nodes[i].Text, Clr(i, scheme), align: "l");
                        if (sub) Add("rect", 10, i * h + th, W - 10, h * .52, Inside(nodes[i]), "", plain: true, align: "l", max: 18);
                    }
                    break;
                }
            case "listIcon":
                {
                    double h = HH / n, d = Math.Min(h * .8, W * .2);
                    for (int i = 0; i < n; i++)
                    {
                        Add("roundRect", d / 2, i * h + h * .1, W - d / 2, h * .8, "", Clr(i, scheme), true);
                        Add("ellipse", 0, i * h + (h - d) / 2, d, d, (i + 1).ToString(X.Inv), Clr(i, scheme));
                        Add("rect", d * 1.2, i * h + h * .1, W - d * 1.2, h * .8, nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : ""), "", plain: true, align: "l", max: 20);
                    }
                    break;
                }
            case "listHorizontal":
                {
                    double gap = W * .02, w = (W - gap * (n - 1)) / n;
                    for (int i = 0; i < n; i++) { Add("rect", i * (w + gap), 0, w, HH * .22, nodes[i].Text, Clr(i, scheme), line: Clr(i, scheme)); Add("rect", i * (w + gap), HH * .22, w, HH * .78, Inside(nodes[i]), Clr(i, scheme), true, align: "l", max: 18, line: Clr(i, scheme)); }
                    break;
                }
            case "process":
            case "timeline":
            case "arrowProcess":
            case "processVertical":
                {
                    if (kind == "processVertical")
                    {
                        double h = HH / (n * 1.4 - .4), w = Math.Min(W, sub ? W : W * .6);
                        for (int i = 0; i < n; i++)
                        {
                            Add("roundRect", (W - w) / 2, i * h * 1.4, w, h, nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : ""), Clr(i, scheme), max: 22);
                            if (i < n - 1) Add("downArrow", W / 2 - h * .2, i * h * 1.4 + h * 1.04, h * .4, h * .32, "", Clr(i, scheme), true);
                        }
                    }
                    else if (kind == "process")
                    {
                        double w = W / (n * 1.35 - .35), h = Math.Min(HH, w * (sub ? 1.1 : .65)), y = (HH - h) / 2;
                        for (int i = 0; i < n; i++)
                        {
                            Add("roundRect", i * w * 1.35, y, w, h, nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : ""), Clr(i, scheme));
                            if (i < n - 1) Add("rightArrow", i * w * 1.35 + w * 1.06, HH / 2 - w * .12, w * .23, w * .24, "", Clr(i, scheme), true);
                        }
                    }
                    else
                    {
                        bool arrow = kind == "arrowProcess";
                        if (arrow) Add("rightArrow", 0, HH * .1, W, HH * .8, "", Clr(0, scheme), true, adj: "adj1=70000;adj2=35000");
                        else Add("homePlate", 0, HH / 2 - HH * .03, W, HH * .06, "", Clr(0, scheme), true);
                        double w = W * (arrow ? .86 : .96) / n, d = Math.Min(w, HH) * .12;
                        for (int i = 0; i < n; i++)
                        {
                            var t = nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : "");
                            if (arrow) { Add("roundRect", W * .02 + i * w + w * .04, HH * .32, w * .92, HH * .36, t, Clr(i, scheme)); continue; }
                            Add("ellipse", i * w + w / 2 - d / 2, HH / 2 - d / 2, d, d, "", Clr(i, scheme));
                            Add("rect", i * w + w * .04, i % 2 == 0 ? 0 : HH * .58, w * .92, HH * .4, t, "", plain: true, max: 20);
                        }
                    }
                    break;
                }
            case "chevron":
                {
                    double w = W / (n * .9 + .1), h = Math.Min(HH * (sub ? .4 : 1), w * .45), y = sub ? HH * .1 : (HH - h) / 2;
                    for (int i = 0; i < n; i++) { Add(i == 0 ? "homePlate" : "chevron", i * w * .9, y, w, h, nodes[i].Text, Clr(i, scheme), adj: "adj=30000"); if (sub) Add("rect", i * w * .9, y + h + 8, w * .84, HH - y - h - 8, Inside(nodes[i]), "", plain: true, align: "l", max: 18); }
                    break;
                }
            case "steps":
                {
                    double w = W / n;
                    for (int i = 0; i < n; i++) { double h = HH * (.35 + .65 * (i + 1) / n); Add("rect", i * w, HH - h, w * .96, h, nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : ""), Clr(i, scheme), max: 22); }
                    break;
                }
            case "cycle":
            case "cycleBlock":
            case "radial":
                {
                    bool rad = kind == "radial" && n > 1;
                    var ring = rad ? (nodes[0].Kids.Count > 0 ? nodes[0].Kids.Concat(nodes.Skip(1)).ToList() : nodes.Skip(1).ToList()) : nodes;
                    int m = ring.Count;
                    double s = Math.Min(W, HH), w = Math.Min(s * .32, s * 1.9 / Math.Max(3, m)), h = kind == "cycleBlock" ? w * .62 : w, r = (s - h) / 2, wide = kind == "cycleBlock" ? Math.Min(W, W * .9) : s, rx = Math.Min(r * 1.5, (wide - w) / 2), cx = W / 2, cy = HH / 2;
                    if (kind != "cycleBlock") rx = r;
                    Point At(double i) => new(cx + rx * Math.Sin(2 * Math.PI * i / m), cy - r * Math.Cos(2 * Math.PI * i / m));
                    if (rad) for (int i = 0; i < m; i++) Line(cx, cy, At(i).X, At(i).Y, "accent1");
                    for (int i = 0; i < m; i++)
                    {
                        var p = At(i);
                        Add(kind == "cycleBlock" ? "roundRect" : "ellipse", p.X - w / 2, p.Y - h / 2, w, h, ring[i].Text + (!rad && ring[i].Kids.Count > 0 ? "\n" + Inside(ring[i]) : ""), Clr(i, scheme), max: 20);
                        if (rad || m < 2) continue;
                        var q = At(i + .5); var d = At(i + .55) - At(i + .45);
                        double a = w * .22;
                        Add("rightArrow", q.X - a / 2, q.Y - a / 2, a, a, "", Clr(i, scheme), true, rot: (Math.Atan2(d.Y, d.X) * 180 / Math.PI + 360) % 360);
                    }
                    if (rad) Add("ellipse", cx - w * .6, cy - w * .6, w * 1.2, w * 1.2, nodes[0].Text, Clr(0, scheme));
                    break;
                }
            case "org":
            case "orgHorizontal":
                {
                    bool hz = kind == "orgHorizontal";
                    static int Depth(Node x) => 1 + x.Kids.Select(Depth).DefaultIfEmpty(0).Max();
                    static int Leaves(Node x) => x.Kids.Count == 0 ? 1 : x.Kids.Sum(Leaves);
                    int depth = nodes.Max(Depth), leaves = nodes.Sum(Leaves);
                    double span = (hz ? HH : W) / leaves, lvl = (hz ? W : HH) / (depth - .35), bw = hz ? lvl * .65 : Math.Min(span * .88, lvl * 1.5), bh = hz ? Math.Min(span * .82, lvl * .5) : lvl * .65;
                    double Place(Node x, double from, int d)
                    {
                        double c;
                        if (x.Kids.Count == 0) c = from + span / 2;
                        else
                        {
                            var cs = new List<double>(); double f = from;
                            foreach (var y in x.Kids) { cs.Add(Place(y, f, d + 1)); f += Leaves(y) * span; }
                            c = (cs[0] + cs[cs.Count - 1]) / 2;
                            double p1 = d * lvl + (hz ? bw : bh), p2 = (d + 1) * lvl, mid = (p1 + p2) / 2;
                            void L(double a1, double b1, double a2, double b2) { if (hz) Line(b1, a1, b2, a2, "accent1"); else Line(a1, b1, a2, b2, "accent1"); }
                            L(c, p1, c, mid);
                            if (cs.Count > 1) L(cs[0], mid, cs[cs.Count - 1], mid);
                            foreach (var q in cs) L(q, mid, q, p2);
                        }
                        Add("roundRect", hz ? d * lvl : c - bw / 2, hz ? c - bh / 2 : d * lvl, bw, bh, x.Text, Clr(d, scheme), max: 20, adj: "adj=10000");
                        return c;
                    }
                    double at = 0;
                    foreach (var x in nodes) { Place(x, at, 0); at += Leaves(x) * span; }
                    break;
                }
            case "venn":
                {
                    double s = Math.Min(W, HH), d = n == 1 ? s : s * .6, r = n == 1 ? 0 : (s - d) / 2;
                    for (int i = 0; i < n; i++)
                    {
                        double a = 2 * Math.PI * i / n - (n == 2 ? Math.PI / 2 : 0);
                        var e = Add("ellipse", W / 2 + r * Math.Sin(a) - d / 2, HH / 2 - r * Math.Cos(a) - d / 2, d, d, nodes[i].Text, Clr(i, scheme));
                        X.FillOf(Shp.SpPr(e)).Elements().First().Add(new XElement(N.A + "alpha", new XAttribute("val", 55000)));
                    }
                    break;
                }
            case "target":
                {
                    double s = Math.Min(W * .6, HH);
                    for (int i = 0; i < n; i++)
                    {
                        double d = s * (n - i) / n;
                        Add("ellipse", (s - d) / 2, (HH - d) / 2, d, d, "", Clr(i, scheme), i % 2 == 0);
                    }
                    for (int i = 0; i < n; i++)
                    {
                        double y = HH / 2 - s / 2 * (n - i - .5) / n, ty = HH * i / n;
                        Line(s / 2, y, s * 1.08, ty + HH / n / 2, "tx1", w: .75);
                        Add("rect", s * 1.1, ty, W - s * 1.1, HH / n, nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : ""), "", plain: true, align: "l", max: 20);
                    }
                    break;
                }
            case "balance":
                for (int i = 0; i < n; i++)
                {
                    double w = W / n;
                    Add("round2SameRect", i * w + w * .04, 0, w * .92, HH * .2, nodes[i].Text, Clr(i, scheme));
                    Add("rect", i * w + w * .04, HH * .2, w * .92, HH * .8, Inside(nodes[i]), Clr(i, scheme), true, align: "l", max: 20);
                }
                break;
            case "matrix":
                {
                    int c = (int)Math.Ceiling(Math.Sqrt(n)), rws = (int)Math.Ceiling(n / (double)c);
                    double w = W / c, h = HH / rws;
                    for (int i = 0; i < n; i++) Add("roundRect", i % c * w + w * .02, i / c * h + h * .02, w * .96, h * .96, nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : ""), Clr(i, scheme), adj: "adj=6000");
                    break;
                }
            case "pyramid":
            case "pyramidInv":
            case "funnel":
                {
                    bool inv = kind != "pyramid";
                    double h = HH / n, s = Math.Min(W, HH * 1.3), end = kind == "funnel" ? .3 : 0;
                    for (int i = 0; i < n; i++)
                    {
                        double F(int j) => inv ? 1 - (1 - end) * j / n : (double)j / n;
                        double top = s * F(i), bot = s * F(i + 1), w = Math.Max(top, bot), adj = Math.Abs(top - bot) / 2 / Math.Max(1, Math.Min(w, h * .97)) * 100000;
                        if (!inv && i == 0 || kind == "pyramidInv" && i == n - 1) { Add("triangle", (W - w) / 2, i * h, w, h * .97, nodes[i].Text, Clr(i, scheme), rot: inv ? 180 : 0, max: 18); if (inv) Shp.TxBody(g.Elements().Last()).Element(N.A + "bodyPr").Set("rot", "10800000"); }
                        else { var e = Add("trapezoid", (W - w) / 2, i * h, w, h * .97, nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : ""), Clr(i, scheme), rot: inv ? 180 : 0, adj: "adj=" + X.S((long)adj), max: 20); if (inv) Shp.TxBody(e).Element(N.A + "bodyPr").Set("rot", "10800000"); }
                    }
                    break;
                }
            default:
                {
                    int c = (int)Math.Ceiling(Math.Sqrt(n * W / Math.Max(1, HH) * .6)), rws = (int)Math.Ceiling(n / (double)Math.Max(1, c));
                    c = Math.Max(1, Math.Min(c, n)); rws = (int)Math.Ceiling(n / (double)c);
                    double w = W / c, h = HH / rws;
                    for (int i = 0; i < n; i++) Add("rect", i % c * w + w * .04, i / c * h + h * .05, w * .92, h * .9, nodes[i].Text + (nodes[i].Kids.Count > 0 ? "\n" + Inside(nodes[i]) : ""), Clr(i, scheme));
                    break;
                }
        }
        Shp.NvPr(g).Add(new XElement(N.A + "extLst", new XElement(N.A + "ext", new XAttribute("uri", Uri), new XElement(H + "src", new XAttribute(XNamespace.Xmlns + "h", H.NamespaceName), new XAttribute("kind", kind), new XAttribute("scheme", scheme ?? "accent1"), string.Join("\n", Dump(nodes, 0))))));
        return g;
    }

    public static string Scheme(XElement grp) => Shp.NvPr(grp)?.Descendants(H + "src").FirstOrDefault().Str("scheme") ?? "accent1";
    static IEnumerable<string> Dump(IEnumerable<Node> l, int d) => l.SelectMany(x => new[] { new string('\t', d) + x.Text }.Concat(Dump(x.Kids, d + 1)));

    /// <summary>Copies the shapes of a SmartArt drawing part (dsp:) as presentation shapes.</summary>
    public static List<XElement> ToShapes(XElement tree)
    {
        static XElement Conv(XElement e)
        {
            var c = new XElement(e.Name.Namespace == N.DSP ? N.P + e.Name.LocalName : e.Name, e.Attributes().Where(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "modelId"));
            foreach (var n in e.Nodes())
            {
                if (n is not XElement x) { c.Add(n is XText t ? new XText(t) : null); continue; }
                if (x.Name == N.DSP + "txXfrm") continue;
                c.Add(Conv(x));
            }
            // the text frame of SmartArt shapes is independent of the geometry; turn it into insets
            if (e.Name == N.DSP + "sp")
            {
                c.Element(N.P + "nvSpPr")?.Add(new XElement(N.P + "nvPr"));
                XElement tx = e.Element(N.DSP + "txXfrm"), xf = e.At(N.DSP + "spPr", N.A + "xfrm"), bp = c.At(N.P + "txBody", N.A + "bodyPr");
                if (tx?.Element(N.A + "off") != null && xf?.Element(N.A + "off") != null && bp != null && tx.Num("rot") == 0 && xf.Num("rot") == 0)
                {
                    double ox = xf.Element(N.A + "off").Num("x"), oy = xf.Element(N.A + "off").Num("y"), tw = xf.Element(N.A + "ext").Num("cx"), th = xf.Element(N.A + "ext").Num("cy");
                    double l = tx.Element(N.A + "off").Num("x") - ox, t = tx.Element(N.A + "off").Num("y") - oy, r = tw - l - tx.Element(N.A + "ext").Num("cx"), b = th - t - tx.Element(N.A + "ext").Num("cy");
                    if (c.At(N.P + "spPr", N.A + "prstGeom").Str("prst") == "rect") bp.Set("lIns", (long)(bp.Num("lIns") + l)).Set("tIns", (long)(bp.Num("tIns") + t)).Set("rIns", (long)(bp.Num("rIns") + r)).Set("bIns", (long)(bp.Num("bIns") + b));
                }
            }
            return c;
        }
        return tree.Elements().Where(e => e.Name.LocalName is "sp" or "grpSp" or "cxnSp" or "pic").Select(Conv).ToList();
    }
}
