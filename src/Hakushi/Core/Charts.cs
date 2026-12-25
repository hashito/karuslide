using System.IO.Compression;

namespace Hakushi;

sealed class ChartSeries { public string Name = "", Color; public List<double?> Values = new(); public List<double?> Sizes = new(); public string Kind; public bool Secondary; }

/// <summary>Editable view of a chart: a kind plus a table of categories and series.</summary>
sealed class ChartData
{
    public string Kind = "col";
    public List<string> Cats = new();
    public List<ChartSeries> Series = new();

    public static ChartData Sample(string kind)
    {
        var d = new ChartData { Kind = kind, Cats = { "カテゴリ 1", "カテゴリ 2", "カテゴリ 3", "カテゴリ 4" } };
        void S(string n, params double[] v) => d.Series.Add(new ChartSeries { Name = n, Values = v.Select(x => (double?)x).ToList() });
        switch (kind)
        {
            case "pie": case "doughnut": case "funnel": d.Cats = new List<string> { "第 1 四半期", "第 2 四半期", "第 3 四半期", "第 4 四半期" }; S("売上高", 8.2, 3.2, 1.4, 1.2); break;
            case "scatter": case "scatterLine": case "scatterSmooth": d.Cats = new List<string> { "0.7", "1.8", "2.6", "3.5" }; S("Y の値", 2.7, 3.2, .8, 2.1); break;
            case "bubble": d.Cats = new List<string> { "0.7", "1.8", "2.6" }; S("Y の値", 2.7, 3.2, .8); d.Series[0].Sizes = new List<double?> { 10, 4, 8 }; break;
            case "waterfall": d.Cats = new List<string> { "開始", "増加 1", "減少 1", "増加 2", "減少 2" }; S("金額", 100, 30, -45, 25, -20); break;
            case "histogram": case "pareto": d.Cats = new List<string> { "A", "B", "C", "D", "E" }; S("度数", 42, 27, 15, 9, 4); break;
            case "stock": d.Cats = new List<string> { "1/5", "1/6", "1/7", "1/8", "1/9" }; S("高値", 55, 57, 57, 58, 58); S("安値", 11, 12, 13, 11, 25); S("終値", 32, 35, 34, 35, 43); break;
            default: S("系列 1", 4.3, 2.5, 3.5, 4.5); S("系列 2", 2.4, 4.4, 1.8, 2.8); S("系列 3", 2, 2, 3, 5); break;
        }
        return d;
    }
}

/// <summary>Creates and edits c:chartSpace parts together with their embedded workbook.</summary>
static class Charts
{
    public static readonly (string Id, string Label, string Group)[] Kinds =
    {
        ("col", "集合縦棒", "縦棒"), ("colStacked", "積み上げ縦棒", "縦棒"), ("colPct", "100% 積み上げ縦棒", "縦棒"),
        ("bar", "集合横棒", "横棒"), ("barStacked", "積み上げ横棒", "横棒"), ("barPct", "100% 積み上げ横棒", "横棒"),
        ("line", "折れ線", "折れ線"), ("lineMarker", "マーカー付き折れ線", "折れ線"), ("lineStacked", "積み上げ折れ線", "折れ線"), ("lineSmooth", "スムーズな線", "折れ線"),
        ("pie", "円", "円"), ("doughnut", "ドーナツ", "円"),
        ("area", "面", "面"), ("areaStacked", "積み上げ面", "面"), ("areaPct", "100% 積み上げ面", "面"),
        ("scatter", "散布図", "散布図"), ("scatterLine", "散布図 (直線)", "散布図"), ("scatterSmooth", "散布図 (平滑線)", "散布図"), ("bubble", "バブル", "散布図"),
        ("radar", "レーダー", "その他"), ("radarFilled", "塗りつぶしレーダー", "その他"), ("stock", "株価 (高値-安値-終値)", "その他"), ("combo", "集合縦棒と折れ線", "組み合わせ"), ("comboSec", "集合縦棒と折れ線 (第 2 軸)", "組み合わせ"),
        ("waterfall", "ウォーターフォール", "分析"), ("histogram", "ヒストグラム", "分析"), ("pareto", "パレート図", "分析"), ("funnel", "じょうご", "分析"),
    };

    static readonly XNamespace C = N.C;
    static XElement E(string n, params object[] c) => new(C + n, c);
    static XElement V(string n, object v) => new(C + n, new XAttribute("val", v is bool b ? (b ? "1" : "0") : v));
    static string F(double v) => v.ToString("R", X.Inv);

    public static string ColName(int i) { var s = ""; for (i++; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s; return s; }

    static XElement StrRef(string f, IList<string> v) => E("strRef", E("f", f), E("strCache", V("ptCount", v.Count), v.Select((s, i) => E("pt", new XAttribute("idx", i), E("v", s ?? "")))));
    static XElement NumRef(string f, IList<double?> v, string fmt = "General") => E("numRef", E("f", f), E("numCache", E("formatCode", fmt), V("ptCount", v.Count), v.Select((d, i) => d == null ? null : E("pt", new XAttribute("idx", i), E("v", F(d.Value))))));

    static double? Num(string s) => double.TryParse(s, NumberStyles.Any, X.Inv, out var d) || double.TryParse(s, NumberStyles.Any, CultureInfo.CurrentCulture, out d) ? d : null;

    static XElement Fill(string clr) => clr == null ? null : E("spPr", clr == "none" ? new XElement(N.A + "noFill") : Shp.Solid(clr));
    static XElement LineSp(string clr, double pt) => E("spPr", new XElement(N.A + "ln", new XAttribute("w", (int)(pt * 12700)), new XAttribute("cap", "rnd"), pt <= 0 ? new XElement(N.A + "noFill") : Shp.Solid(clr), new XElement(N.A + "round")));

    static string Clr(ChartSeries s, int i) => s.Color ?? "accent" + (i % 6 + 1).ToString(X.Inv);

    /// <summary>Helper series for kinds that are assembled from stacked bars or lines.</summary>
    static ChartData Expand(ChartData d, out string kind)
    {
        kind = d.Kind;
        var v = d.Series.FirstOrDefault()?.Values.Select(x => x ?? 0).ToList() ?? new List<double>();
        ChartSeries S(string n, IEnumerable<double> vals, string clr, string k = null, bool sec = false) => new() { Name = n, Values = vals.Select(x => (double?)x).ToList(), Color = clr, Kind = k, Secondary = sec };
        var name = d.Series.FirstOrDefault()?.Name ?? "値";
        switch (d.Kind)
        {
            case "waterfall":
                {
                    kind = "colStacked";
                    double run = 0;
                    List<double> bas = new(), up = new(), dn = new();
                    foreach (var x in v) { bas.Add(x >= 0 ? run : run + x); up.Add(Math.Max(0, x)); dn.Add(Math.Max(0, -x)); run += x; }
                    return new ChartData { Kind = kind, Cats = d.Cats, Series = { S("基準", bas, "none"), S(name + " (増加)", up, "accent1"), S(name + " (減少)", dn, "accent2") } };
                }
            case "funnel":
                {
                    kind = "barStacked";
                    double m = v.DefaultIfEmpty(0).Max();
                    return new ChartData { Kind = kind, Cats = d.Cats, Series = { S("余白", v.Select(x => (m - x) / 2), "none"), S(name, v, "accent1") } };
                }
            case "histogram": kind = "col"; return new ChartData { Kind = kind, Cats = d.Cats, Series = { S(name, v, d.Series.FirstOrDefault()?.Color) } };
            case "pareto":
                {
                    kind = "combo";
                    var order = Enumerable.Range(0, v.Count).OrderByDescending(i => v[i]).ToList();
                    double sum = Math.Max(1e-9, v.Sum()), acc = 0;
                    return new ChartData { Kind = kind, Cats = order.Select(i => d.Cats.ElementAtOrDefault(i) ?? "").ToList(), Series = { S(name, order.Select(i => v[i]), "accent1"), S("累積 %", order.Select(i => (acc += v[i]) / sum), "accent2", "line", true) } };
                }
        }
        return d;
    }

    public static XElement Build(ChartData src)
    {
        var d = Expand(src, out var kind);
        int n = Math.Max(1, d.Cats.Count);
        bool xy = kind.StartsWith("scatter", StringComparison.Ordinal) || kind == "bubble";
        int col = 1;
        XElement Ser(ChartSeries s, int i, string k)
        {
            int c = col++;
            var cn = ColName(c);
            string clr = Clr(s, i);
            var e = E("ser", V("idx", i), V("order", i), E("tx", StrRef($"Sheet1!${cn}$1", new[] { s.Name })));
            bool line = k.StartsWith("line", StringComparison.Ordinal) || k.StartsWith("scatter", StringComparison.Ordinal) || k is "radar" or "stock";
            if (k == "scatter" || k == "stock") e.Add(LineSp(clr, 0)); else if (line) e.Add(LineSp(clr, 2.25)); else if (k is not ("pie" or "doughnut")) e.Add(Fill(clr));
            if (line) e.Add(E("marker", V("symbol", k is "lineMarker" or "scatter" or "scatterLine" or "scatterSmooth" or "lineCombo" ? "circle" : k == "stock" && i == 2 ? "dash" : "none"), k is "line" or "lineSmooth" or "lineStacked" or "radar" ? null : V("size", 6), k is "line" or "lineSmooth" or "lineStacked" or "radar" ? null : E("spPr", Shp.Solid(clr))));
            else if (k.StartsWith("bar", StringComparison.Ordinal) || k.StartsWith("col", StringComparison.Ordinal) || k == "bubble") e.Add(V("invertIfNegative", false));
            if (k is "pie" or "doughnut") for (int p = 0; p < n; p++) e.Add(E("dPt", V("idx", p), V("bubble3D", false), E("spPr", Shp.Solid("accent" + (p % 6 + 1).ToString(X.Inv)), new XElement(N.A + "ln", new XAttribute("w", 19050), Shp.Solid("lt1")))));
            var vals = Enumerable.Range(0, n).Select(p => s.Values.ElementAtOrDefault(p)).ToList();
            if (xy)
            {
                e.Add(E("xVal", NumRef($"Sheet1!$A$2:$A${n + 1}", d.Cats.Select(Num).ToList())), E("yVal", NumRef($"Sheet1!${cn}$2:${cn}${n + 1}", vals)));
                if (k == "bubble") { var zn = ColName(col++); e.Add(E("bubbleSize", NumRef($"Sheet1!${zn}$2:${zn}${n + 1}", Enumerable.Range(0, n).Select(p => s.Sizes.ElementAtOrDefault(p) ?? 1d).Select(x => (double?)x).ToList())), V("bubble3D", false)); }
                else e.Add(V("smooth", k == "scatterSmooth"));
            }
            else
            {
                e.Add(E("cat", StrRef($"Sheet1!$A$2:$A${n + 1}", d.Cats)), E("val", NumRef($"Sheet1!${cn}$2:${cn}${n + 1}", vals, src.Kind == "pareto" && s.Secondary ? "0%" : "General")));
                if (k.StartsWith("line", StringComparison.Ordinal) || k == "stock") e.Add(V("smooth", k == "lineSmooth"));
            }
            return e;
        }
        var plot = E("plotArea", E("layout"));
        XElement Group(string k, List<(ChartSeries S, int I)> ser, string a1, string a2)
        {
            string grouping = k.EndsWith("Stacked", StringComparison.Ordinal) ? "stacked" : k.EndsWith("Pct", StringComparison.Ordinal) ? "percentStacked" : k is "col" or "bar" ? "clustered" : "standard";
            var sers = ser.Select(s => Ser(s.S, s.I, k)).ToList();
            object[] ax = { V("axId", a1), V("axId", a2) };
            if (k.StartsWith("col", StringComparison.Ordinal) || k.StartsWith("bar", StringComparison.Ordinal))
                return E("barChart", V("barDir", k[0] == 'b' ? "bar" : "col"), V("grouping", grouping), V("varyColors", false), sers, V("gapWidth", src.Kind is "histogram" or "pareto" ? 5 : src.Kind is "waterfall" or "funnel" ? 40 : grouping == "clustered" ? 120 : 80), grouping == "clustered" ? V("overlap", src.Kind is "histogram" ? 0 : -10) : V("overlap", 100), ax);
            if (k.StartsWith("line", StringComparison.Ordinal)) return E("lineChart", V("grouping", grouping), V("varyColors", false), sers, V("marker", true), ax);
            if (k.StartsWith("area", StringComparison.Ordinal)) return E("areaChart", V("grouping", grouping), V("varyColors", false), sers, ax);
            if (k == "pie") return E("pieChart", V("varyColors", true), sers, V("firstSliceAng", 0));
            if (k == "doughnut") return E("doughnutChart", V("varyColors", true), sers, V("firstSliceAng", 0), V("holeSize", 60));
            if (k == "bubble") return E("bubbleChart", V("varyColors", false), sers, V("bubbleScale", 100), V("showNegBubbles", false), ax);
            if (k.StartsWith("scatter", StringComparison.Ordinal)) return E("scatterChart", V("scatterStyle", k == "scatterSmooth" ? "smoothMarker" : "lineMarker"), V("varyColors", false), sers, ax);
            if (k == "stock") return E("stockChart", sers, E("hiLowLines", E("spPr", new XElement(N.A + "ln", new XAttribute("w", 12700), Shp.Solid("tx1")))), ax);
            return E("radarChart", V("radarStyle", k == "radarFilled" ? "filled" : "marker"), V("varyColors", false), sers, ax);
        }
        var all = d.Series.Select((s, i) => (S: s, I: i)).ToList();
        bool sec = false;
        if (kind is "combo" or "comboSec")
        {
            bool explicitKind = all.Any(s => s.S.Kind != null);
            var lines = all.Where(s => explicitKind ? s.S.Kind == "line" : s.I == all.Count - 1 && all.Count > 1).ToList();
            sec = kind == "comboSec" || lines.Any(l => l.S.Secondary);
            plot.Add(Group("col", all.Except(lines).ToList(), "111", "222"));
            if (lines.Count > 0) plot.Add(Group("lineMarker", lines, sec ? "333" : "111", sec ? "444" : "222"));
        }
        else plot.Add(Group(kind, all, "111", "222"));
        if (kind is not ("pie" or "doughnut"))
        {
            bool hor = kind.StartsWith("bar", StringComparison.Ordinal);
            string fmt = kind.EndsWith("Pct", StringComparison.Ordinal) ? "0%" : "General";
            plot.Add(Axis(xy ? "valAx" : "catAx", "111", "222", hor ? "l" : "b", xy, "General", src.Kind == "funnel", false));
            plot.Add(Axis("valAx", "222", "111", hor ? "b" : "l", true, fmt, false, src.Kind == "funnel"));
            if (sec) { plot.Add(Axis("valAx", "444", "333", "r", false, src.Kind == "pareto" ? "0%" : "General", false, false)); plot.Add(Axis("catAx", "333", "444", "b", false, "General", false, true)); }
        }
        bool legend = d.Series.Count > 1 && src.Kind is not ("waterfall" or "funnel") || kind is "pie" or "doughnut";
        var root = new XElement(C + "chartSpace", new XAttribute(XNamespace.Xmlns + "c", C.NamespaceName), new XAttribute(XNamespace.Xmlns + "a", N.A.NamespaceName), new XAttribute(XNamespace.Xmlns + "r", N.R.NamespaceName),
            V("date1904", false), V("roundedCorners", false),
            E("chart", V("autoTitleDeleted", true), plot, legend ? Legend("b") : null, V("plotVisOnly", true), V("dispBlanksAs", "gap")),
            E("txPr", new XElement(N.A + "bodyPr"), new XElement(N.A + "lstStyle"), Shp.Frag("<a:p><a:pPr><a:defRPr sz=\"1200\"/></a:pPr><a:endParaRPr lang=\"ja-JP\"/></a:p>")));
        return root;
    }

    static XElement Axis(string type, string id, string cross, string pos, bool grid, string fmt, bool reverse, bool hide)
    {
        var line = new XElement(N.A + "ln", new XAttribute("w", 9525), Shp.Solid("tx1", "<a:lumMod val=\"15000\"/><a:lumOff val=\"85000\"/>"));
        var a = E(type, V("axId", id), E("scaling", V("orientation", reverse ? "maxMin" : "minMax")), V("delete", hide), V("axPos", pos));
        if (grid) a.Add(E("majorGridlines", E("spPr", new XElement(line))));
        a.Add(E("numFmt", new XAttribute("formatCode", fmt), new XAttribute("sourceLinked", "0")), V("majorTickMark", "none"), V("minorTickMark", "none"), V("tickLblPos", "nextTo"));
        a.Add(E("spPr", type == "valAx" && pos is "l" or "r" ? new XElement(N.A + "ln", new XElement(N.A + "noFill")) : new XElement(line)), V("crossAx", cross), V("crosses", id is "444" ? "max" : "autoZero"));
        if (type == "catAx") a.Add(V("auto", true), V("lblAlgn", "ctr"), V("lblOffset", 100), V("noMultiLvlLbl", false));
        else a.Add(V("crossBetween", grid && pos == "b" && cross == "222" ? "midCat" : "between"));
        return a;
    }

    public static XElement Legend(string pos) => E("legend", V("legendPos", pos), V("overlay", false));

    // ---- reading -----------------------------------------------------------------

    public static List<string> Cache(XElement host)
    {
        var c = host?.Descendants().FirstOrDefault(e => e.Name.LocalName is "strCache" or "numCache" or "strLit" or "numLit" or "lvl" && e.Elements(C + "pt").Any());
        if (c == null) return new List<string>();
        int n = (c.Element(C + "ptCount") ?? c.Parent.Element(C + "ptCount")).Int("val", c.Elements(C + "pt").Count());
        var r = Enumerable.Repeat((string)null, Math.Min(n, 100000)).ToList();
        foreach (var p in c.Elements(C + "pt")) { int i = p.Int("idx"); if (i < r.Count) r[i] = (string)p.Element(C + "v"); }
        return r;
    }

    public static List<double?> Nums(XElement host) => Cache(host).Select(s => s == null ? null : Num(s)).ToList();
    public static IEnumerable<XElement> Groups(XElement root) => root.At(C + "chart", C + "plotArea").Elements().Where(e => e.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal));

    public static string KindOf(XElement root)
    {
        var gs = Groups(root).ToList();
        if (gs.Count == 0) return "col";
        if (gs.Count > 1) return root.At(C + "chart", C + "plotArea").Elements(C + "valAx").Count() > 1 ? "comboSec" : "combo";
        var g = gs[0];
        string suf = g.Element(C + "grouping").Str("val") switch { "stacked" => "Stacked", "percentStacked" => "Pct", _ => "" };
        bool smooth = g.Descendants(C + "smooth").Any(s => s.Str("val") == "1");
        switch (g.Name.LocalName)
        {
            case "barChart": case "bar3DChart": return (g.Element(C + "barDir").Str("val") == "bar" ? "bar" : "col") + suf;
            case "lineChart": case "line3DChart": return suf != "" ? "lineStacked" : smooth ? "lineSmooth" : g.Descendants(C + "symbol").Any(s => s.Str("val") != "none") ? "lineMarker" : "line";
            case "areaChart": case "area3DChart": return "area" + suf;
            case "pieChart": case "pie3DChart": case "ofPieChart": return "pie";
            case "doughnutChart": return "doughnut";
            case "bubbleChart": return "bubble";
            case "scatterChart": return smooth ? "scatterSmooth" : g.Element(C + "ser").At(C + "spPr", N.A + "ln", N.A + "noFill") != null ? "scatter" : "scatterLine";
            case "stockChart": return "stock";
            case "radarChart": return g.Element(C + "radarStyle").Str("val") == "filled" ? "radarFilled" : "radar";
            default: return "col";
        }
    }

    const string SrcUri = "{7C1C5F0E-2A7B-4C55-8E1D-6D0B6F1C9A11}";

    public static ChartData Read(XElement root)
    {
        // derived charts keep their original table in an extension
        if (root.Element(C + "extLst")?.Elements().FirstOrDefault(e => e.Str("uri") == SrcUri)?.Elements().FirstOrDefault() is XElement own)
            return new ChartData { Kind = own.Str("kind"), Cats = own.Elements().First().Elements().Select(x => x.Value).ToList(), Series = own.Elements().Skip(1).Select(s => new ChartSeries { Name = s.Str("name"), Values = s.Elements().Select(x => Num(x.Value)).ToList() }).ToList() };
        var d = new ChartData { Kind = KindOf(root) };
        foreach (var g in Groups(root))
            foreach (var s in g.Elements(C + "ser"))
            {
                var cats = Cache(s.Element(C + "cat") ?? s.Element(C + "xVal"));
                if (cats.Count > d.Cats.Count) d.Cats = cats.Select(c => c ?? "").ToList();
                var v = Nums(s.Element(C + "val") ?? s.Element(C + "yVal"));
                var sp = s.Element(C + "spPr");
                var clr = X.FillOf(sp) ?? X.FillOf(sp.El(N.A + "ln"));
                d.Series.Add(new ChartSeries { Name = Cache(s.Element(C + "tx")).FirstOrDefault() ?? (string)s.At(C + "tx", C + "v") ?? "", Values = v, Sizes = Nums(s.Element(C + "bubbleSize")), Kind = g.Name.LocalName == "lineChart" && d.Kind.StartsWith("combo", StringComparison.Ordinal) ? "line" : null, Color = clr?.Elements().FirstOrDefault()?.Elements().Any() == false ? clr.Elements().First().Str("val") : null });
            }
        int n = d.Series.Select(s => s.Values.Count).DefaultIfEmpty(0).Max();
        while (d.Cats.Count < n) d.Cats.Add((d.Cats.Count + 1).ToString(X.Inv));
        return d;
    }

    // ---- package ----------------------------------------------------------------------

    public static Part Create(Deck deck, ChartData d)
    {
        var p = deck.Pkg.Add(deck.Pkg.NewName("/ppt/charts/chart{0}.xml"), "application/vnd.openxmlformats-officedocument.drawingml.chart+xml", Build(d));
        Attach(deck, p, d);
        return p;
    }

    static void Attach(Deck deck, Part p, ChartData d)
    {
        var x = deck.Pkg.Add(deck.Pkg.NewName("/ppt/embeddings/Workbook{0}.xlsx"), Package.MediaType("xlsx"), Xlsx.Write(Sheet(Expand(d, out _), d)));
        foreach (var r in deck.Pkg.Rels(p).Where(r => Package.IsType(r, "package")).ToList()) r.Remove();
        p.Root.Element(C + "externalData")?.Remove();
        p.Root.Element(C + "extLst")?.Remove();
        var ed = new XElement(C + "externalData", new XAttribute(N.R + "id", deck.Pkg.Relate(p, x, "package")), V("autoUpdate", false));
        var us = p.Root.Element(C + "userShapes");
        if (us != null) us.AddBeforeSelf(ed); else p.Root.Add(ed);
        if (d.Kind is "waterfall" or "funnel" or "pareto" or "histogram")
        {
            XNamespace h = "urn:hakushi:chart";
            p.Root.Add(new XElement(C + "extLst", new XElement(C + "ext", new XAttribute("uri", SrcUri), new XElement(h + "src", new XAttribute(XNamespace.Xmlns + "h", h.NamespaceName), new XAttribute("kind", d.Kind), new XElement(h + "cats", d.Cats.Select(c => new XElement(h + "c", c))), d.Series.Select(s => new XElement(h + "ser", new XAttribute("name", s.Name), s.Values.Select(v => new XElement(h + "v", v == null ? "" : F(v.Value)))))))));
        }
    }

    static List<List<object>> Sheet(ChartData e, ChartData src)
    {
        bool bubble = src.Kind == "bubble", xy = bubble || src.Kind.StartsWith("scatter", StringComparison.Ordinal);
        var rows = new List<List<object>> { new() { xy ? "X の値" : " " } };
        foreach (var s in e.Series) { rows[0].Add(s.Name); if (bubble) rows[0].Add("サイズ"); }
        for (int i = 0; i < e.Cats.Count; i++)
        {
            var r = new List<object> { xy ? (object)(Num(e.Cats[i]) ?? i + 1d) : e.Cats[i] };
            foreach (var s in e.Series) { r.Add(s.Values.ElementAtOrDefault(i)); if (bubble) r.Add(s.Sizes.ElementAtOrDefault(i) ?? 1d); }
            rows.Add(r);
        }
        return rows;
    }

    /// <summary>Replaces data and kind while keeping title, legend and axis settings.</summary>
    public static void Update(Deck deck, Part p, ChartData d)
    {
        var old = p.Root;
        var n = Build(d);
        var oc = old.Element(C + "chart");
        var nc = n.Element(C + "chart");
        if (oc.Element(C + "title") is XElement t) { nc.AddFirst(new XElement(t)); nc.Element(C + "autoTitleDeleted").Set("val", "0"); }
        bool same = KindOf(old) == KindOf(n);
        if (same || oc.Element(C + "legend") != null) { nc.Element(C + "legend")?.Remove(); if (oc.Element(C + "legend") is XElement l) nc.Element(C + "plotArea").AddAfterSelf(new XElement(l)); }
        if (same)
        {
            var oa = oc.Element(C + "plotArea").Elements().Where(e => e.Name.LocalName.EndsWith("Ax", StringComparison.Ordinal)).ToList();
            var na = nc.Element(C + "plotArea").Elements().Where(e => e.Name.LocalName.EndsWith("Ax", StringComparison.Ordinal)).ToList();
            var map = new Dictionary<string, string>();
            if (oa.Count == na.Count)
                for (int i = 0; i < na.Count; i++) { map[na[i].Element(C + "axId").Str("val")] = oa[i].Element(C + "axId").Str("val"); na[i].ReplaceWith(new XElement(oa[i])); }
            foreach (var a in nc.Element(C + "plotArea").Descendants(C + "axId").Where(a => a.Parent.Name.LocalName.EndsWith("Chart", StringComparison.Ordinal))) if (map.TryGetValue(a.Str("val"), out var v)) a.Set("val", v);
            // per series formatting
            var os = Groups(old).SelectMany(g => g.Elements(C + "ser")).ToList();
            var ns = Groups(n).SelectMany(g => g.Elements(C + "ser")).ToList();
            for (int i = 0; i < Math.Min(os.Count, ns.Count); i++)
                foreach (var k in new[] { "spPr", "marker", "dLbls", "trendline", "errBars", "explosion" })
                {
                    var o = os[i].Elements(C + k).Select(x => new XElement(x)).ToList();
                    if (o.Count == 0) continue;
                    ns[i].Elements(C + k).Remove();
                    foreach (var x in o) X.InsertOrdered(ns[i], x, SerOrder);
                }
            foreach (var (g1, g2) in Groups(old).Zip(Groups(n), (a, b) => (a, b)))
                foreach (var k in new[] { "gapWidth", "overlap", "holeSize", "firstSliceAng", "dLbls" })
                    if (g1.Element(C + k) is XElement v) { g2.Element(C + k)?.Remove(); X.InsertOrdered(g2, new XElement(v), GroupOrder); }
        }
        oc.ReplaceWith(nc);
        Attach(deck, p, d);
    }

    public static readonly string[] SerOrder = { "idx", "order", "tx", "spPr", "invertIfNegative", "pictureOptions", "marker", "explosion", "dPt", "dLbls", "trendline", "errBars", "cat", "xVal", "val", "yVal", "bubbleSize", "bubble3D", "smooth", "shape", "extLst" };
    public static readonly string[] GroupOrder = { "barDir", "wireframe", "ofPieType", "scatterStyle", "radarStyle", "grouping", "varyColors", "ser", "dLbls", "gapWidth", "gapDepth", "overlap", "serLines", "dropLines", "hiLowLines", "upDownBars", "marker", "smooth", "firstSliceAng", "holeSize", "bubbleScale", "showNegBubbles", "sizeRepresents", "axId", "extLst" };
    public static readonly string[] AxisOrder = { "axId", "scaling", "delete", "axPos", "majorGridlines", "minorGridlines", "title", "numFmt", "majorTickMark", "minorTickMark", "tickLblPos", "spPr", "txPr", "crossAx", "crosses", "crossesAt", "auto", "lblAlgn", "lblOffset", "noMultiLvlLbl", "crossBetween", "majorUnit", "minorUnit", "dispUnits", "extLst" };
    public static readonly string[] ChartOrder = { "title", "autoTitleDeleted", "pivotFmts", "view3D", "floor", "sideWall", "backWall", "plotArea", "legend", "plotVisOnly", "dispBlanksAs", "extLst" };

    // ---- elements -------------------------------------------------------------------------

    public static XElement RichTitle(string text, int size) => E("title", E("tx", E("rich", new XElement(N.A + "bodyPr"), new XElement(N.A + "lstStyle"), text.Split('\n').Select(l => Shp.Frag($"<a:p><a:pPr><a:defRPr sz=\"{size}\"/></a:pPr><a:r><a:rPr lang=\"ja-JP\" sz=\"{size}\"/><a:t>{Shp.Esc(l)}</a:t></a:r></a:p>")))), V("overlay", false));
    public static string TitleText(XElement t) => t == null ? null : t.At(C + "tx", C + "rich") is XElement r ? Txt.Plain(r) : Cache(t.Element(C + "tx")).FirstOrDefault() ?? "";

    public static void SetTitle(XElement root, string text)
    {
        var c = root.Element(C + "chart");
        c.Element(C + "title")?.Remove();
        if (!string.IsNullOrEmpty(text)) c.AddFirst(RichTitle(text, 1800));
        c.Child(C + "autoTitleDeleted", ChartOrder).Set("val", string.IsNullOrEmpty(text) ? "1" : "0");
    }

    /// <summary>Shows the values under the plot (keys: with legend markers), or removes the table when off.</summary>
    public static void SetDataTable(XElement root, bool on, bool keys = true)
    {
        var plot = root.Element(C + "chart")?.Element(C + "plotArea");
        if (plot == null) return;
        plot.Element(C + "dTable")?.Remove();
        if (!on) return;
        XElement V(string n, bool v) => E(n, new XAttribute("val", v ? "1" : "0"));
        var t = E("dTable", V("showHorzBorder", true), V("showVertBorder", true), V("showOutline", true), V("showKeys", keys));
        // the table goes after the axes and before the plot area's own formatting
        if (plot.Elements().FirstOrDefault(x => x.Name == C + "spPr" || x.Name == C + "extLst") is XElement after) after.AddBeforeSelf(t); else plot.Add(t);
    }

    public static void SetLegend(XElement root, string pos)
    {
        var c = root.Element(C + "chart");
        c.Element(C + "legend")?.Remove();
        if (pos != null) X.InsertOrdered(c, Legend(pos), ChartOrder);
    }

    /// <summary>pos: null removes labels; otherwise a c:dLblPos value or "" for the default.</summary>
    public static void SetLabels(XElement root, string pos, bool percent = false, bool category = false)
    {
        foreach (var g in Groups(root))
        {
            g.Element(C + "dLbls")?.Remove();
            foreach (var s in g.Elements(C + "ser"))
            {
                s.Element(C + "dLbls")?.Remove();
                if (pos == null || s.Element(C + "spPr").El(N.A + "noFill") != null) continue;
                bool pie = g.Name.LocalName is "pieChart" or "doughnutChart";
                X.InsertOrdered(s, E("dLbls", E("spPr", new XElement(N.A + "noFill"), new XElement(N.A + "ln", new XElement(N.A + "noFill"))), LabelPos(g.Name.LocalName, pos) is string lp ? V("dLblPos", lp) : null, V("showLegendKey", false), V("showVal", !(percent && pie)), V("showCatName", category), V("showSerName", false), V("showPercent", percent && pie), V("showBubbleSize", false)), SerOrder);
            }
        }
    }

    /// <summary>A label position the chart type accepts (PowerPoint refuses others), or null for the default.</summary>
    static string LabelPos(string group, string pos)
    {
        if (string.IsNullOrEmpty(pos)) return null;
        string[] ok = group switch
        {
            "barChart" => new[] { "ctr", "inEnd", "inBase", "outEnd" },
            "pieChart" => new[] { "bestFit", "ctr", "inEnd", "outEnd" },
            "lineChart" or "scatterChart" or "bubbleChart" or "stockChart" => new[] { "t", "b", "l", "r", "ctr" },
            _ => Array.Empty<string>(),
        };
        if (ok.Contains(pos)) return pos;
        return ok.Length == 5 ? pos switch { "outEnd" => "t", "inEnd" => "b", _ => null } : null;
    }

    public static void SetGrid(XElement axis, string which, bool on)
    {
        axis.Element(C + which)?.Remove();
        if (on) X.InsertOrdered(axis, E(which, E("spPr", new XElement(N.A + "ln", new XAttribute("w", which[1] == 'i' ? 6350 : 9525), Shp.Solid("tx1", "<a:lumMod val=\"15000\"/><a:lumOff val=\"85000\"/>")))), AxisOrder);
    }

    public static void SetAxisTitle(XElement axis, string text)
    {
        axis.Element(C + "title")?.Remove();
        if (string.IsNullOrEmpty(text)) return;
        var t = RichTitle(text, 1200);
        if (axis.Element(C + "axPos").Str("val") is "l" or "r") t.At(C + "tx", C + "rich", N.A + "bodyPr").Set("rot", "-5400000").Set("vert", "horz");
        X.InsertOrdered(axis, t, AxisOrder);
    }

    public static void SetScale(XElement axis, double? min, double? max, double? unit)
    {
        var s = axis.Element(C + "scaling");
        string[] o = { "logBase", "orientation", "max", "min" };
        s.Element(C + "max")?.Remove(); s.Element(C + "min")?.Remove(); axis.Element(C + "majorUnit")?.Remove();
        if (max != null) X.InsertOrdered(s, V("max", F(max.Value)), o);
        if (min != null) X.InsertOrdered(s, V("min", F(min.Value)), o);
        if (unit > 0) X.InsertOrdered(axis, V("majorUnit", F(unit.Value)), AxisOrder);
    }

    public static void SetTrend(XElement root, string type)
    {
        foreach (var s in Groups(root).Where(g => g.Name.LocalName is "barChart" or "lineChart" or "scatterChart" or "areaChart" or "bubbleChart").SelectMany(g => g.Elements(C + "ser")))
        {
            s.Elements(C + "trendline").Remove();
            if (type != null) X.InsertOrdered(s, E("trendline", E("spPr", new XElement(N.A + "ln", new XAttribute("w", 19050), X.FillOf(s.Element(C + "spPr")) ?? X.FillOf(s.At(C + "spPr", N.A + "ln")), new XElement(N.A + "prstDash", new XAttribute("val", "sysDot")))), V("trendlineType", type), type == "movingAvg" ? V("period", 2) : type == "poly" ? V("order", 2) : null, V("dispRSqr", false), V("dispEq", false)), SerOrder);
        }
    }

    public static void SetErrorBars(XElement root, string type, double value)
    {
        foreach (var g in Groups(root).Where(g => g.Name.LocalName is "barChart" or "lineChart" or "scatterChart" or "areaChart"))
            foreach (var s in g.Elements(C + "ser"))
            {
                s.Elements(C + "errBars").Remove();
                if (type != null) X.InsertOrdered(s, E("errBars", g.Name.LocalName == "barChart" ? null : V("errDir", "y"), V("errBarType", "both"), V("errValType", type), V("noEndCap", false), type == "stdErr" ? null : V("val", F(value))), SerOrder);
            }
    }

    /// <summary>Recolours all series from a list of theme colours or hex values.</summary>
    public static void SetColors(XElement root, string[] colors)
    {
        int i = 0;
        foreach (var s in Groups(root).SelectMany(g => g.Elements(C + "ser")))
        {
            var pts = s.Elements(C + "dPt").ToList();
            if (pts.Count > 0) { foreach (var p in pts) if (p.Element(C + "spPr") is XElement ps) X.SetFill(ps, Shp.Solid(colors[p.Element(C + "idx").Int("val") % colors.Length]), X.SpPrOrder); continue; }
            var sp = s.Element(C + "spPr");
            if (sp == null) { sp = E("spPr"); X.InsertOrdered(s, sp, SerOrder); }
            var f = Shp.Solid(colors[i++ % colors.Length]);
            if (X.FillOf(sp)?.Name.LocalName == "noFill") { i--; continue; }
            if (sp.Element(N.A + "ln") is XElement ln && X.FillOf(sp) == null) { if (X.FillOf(ln)?.Name.LocalName != "noFill") X.SetFill(ln, f, X.LnOrder); }
            else X.SetFill(sp, f, X.SpPrOrder);
            if (s.At(C + "marker", C + "spPr") is XElement ms) X.SetFill(ms, new XElement(f), X.SpPrOrder);
        }
    }

    // ---- styles, quick layouts and lines ------------------------------------------------------

    public static readonly (int Id, string Label)[] Styles = { (1, "標準"), (2, "白い区切り"), (3, "淡い塗り"), (4, "輪郭だけ"), (5, "グラデーション"), (6, "濃い背景"), (7, "淡い背景"), (8, "太く・目盛線なし") };

    static XElement BaseClr(XElement sp, int i)
    {
        var f = X.FillOf(sp);
        var c = (f?.Name.LocalName == "gradFill" ? f.Descendants(N.A + "gs").FirstOrDefault() : f?.Name.LocalName == "solidFill" ? f : null)?.Elements().FirstOrDefault()
            ?? sp.El(N.A + "ln")?.Element(N.A + "solidFill")?.Elements().FirstOrDefault();
        return c == null ? new XElement(N.A + "schemeClr", new XAttribute("val", "accent" + (i % 6 + 1).ToString(X.Inv))) : new XElement(c.Name, c.Attributes());
    }

    static XElement Tint(XElement c, string mods) => new(c.Name, c.Attributes(), mods.Length == 0 ? null : Shp.Frag("<x>" + mods + "</x>").Elements().Select(e => new XElement(e)));
    static XElement SolidOf(XElement c, string mods = "") => new(N.A + "solidFill", Tint(c, mods));

    /// <summary>Gives the series one of the looks in <see cref="Styles"/> and sets the matching background.</summary>
    public static void SetStyle(XElement root, int style)
    {
        int i = 0;
        foreach (var g in Groups(root))
        {
            bool lines = g.Name.LocalName is "lineChart" or "scatterChart" or "stockChart" || g.Name.LocalName == "radarChart" && g.Element(C + "radarStyle").Str("val") != "filled";
            foreach (var s in g.Elements(C + "ser"))
            {
                var sp = s.Element(C + "spPr");
                if (sp == null) { sp = E("spPr"); X.InsertOrdered(s, sp, SerOrder); }
                if (lines)
                {
                    if (sp.Element(N.A + "ln") is XElement l0 && X.FillOf(l0)?.Name.LocalName == "noFill") { i++; continue; }
                    var c = BaseClr(sp, i++);
                    sp.Element(N.A + "ln")?.Remove();
                    X.InsertOrdered(sp, new XElement(N.A + "ln", new XAttribute("w", style switch { 8 => 50800, 4 => 15875, _ => 28575 }), new XAttribute("cap", "rnd"), SolidOf(c), style == 4 ? new XElement(N.A + "prstDash", new XAttribute("val", "sysDash")) : null, new XElement(N.A + "round")), X.SpPrOrder);
                    if (s.Element(C + "marker") is XElement m && m.Element(C + "spPr") is XElement ms)
                    {
                        X.SetFill(ms, style == 2 ? SolidOf(new XElement(N.A + "schemeClr", new XAttribute("val", "bg1"))) : SolidOf(c), X.SpPrOrder);
                        ms.Element(N.A + "ln")?.Remove();
                        if (style == 2) X.InsertOrdered(ms, new XElement(N.A + "ln", new XAttribute("w", 19050), SolidOf(c)), X.SpPrOrder);
                    }
                    continue;
                }
                var pts = s.Elements(C + "dPt").Select(p => (Sp: p.Element(C + "spPr") ?? p.Child(C + "spPr", new[] { "idx", "invertIfNegative", "marker", "bubble3D", "explosion", "spPr", "pictureOptions", "extLst" }), Idx: p.Element(C + "idx").Int("val"))).ToList();
                if (X.FillOf(sp)?.Name.LocalName == "noFill" && pts.Count == 0) { i++; continue; }
                if (pts.Count == 0) Look(sp, BaseClr(sp, i++), style);
                else { foreach (var p in pts) Look(p.Sp, BaseClr(p.Sp, p.Idx), style); i++; }
            }
            if (g.Name.LocalName == "barChart") g.Child(C + "gapWidth", GroupOrder).Set("val", style == 8 ? "50" : g.Element(C + "grouping").Str("val") == "clustered" ? "120" : "80");
        }
        // background, text and gridlines
        var cs = root;
        cs.Element(C + "spPr")?.Remove();
        string bg = style switch { 6 => "tx1", 7 => "bg2", _ => null };
        if (bg != null) X.InsertOrdered(cs, E("spPr", SolidOf(new XElement(N.A + "schemeClr", new XAttribute("val", bg)), style == 6 ? "<a:lumMod val=\"85000\"/><a:lumOff val=\"15000\"/>" : ""), new XElement(N.A + "ln", new XElement(N.A + "noFill"))), SpaceOrder);
        var tx = cs.Element(C + "txPr") ?? cs.Child(C + "txPr", SpaceOrder);
        if (!tx.HasElements) tx.Add(new XElement(N.A + "bodyPr"), new XElement(N.A + "lstStyle"), Shp.Frag("<a:p><a:pPr><a:defRPr sz=\"1200\"/></a:pPr><a:endParaRPr lang=\"ja-JP\"/></a:p>"));
        var rpr = tx.Descendants(N.A + "defRPr").FirstOrDefault();
        if (rpr != null)
        {
            X.SetFill(rpr, style == 6 ? SolidOf(new XElement(N.A + "schemeClr", new XAttribute("val", "bg1"))) : null, new[] { "ln", "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill", "effectLst", "effectDag", "highlight", "uLnTx", "uLn", "uFillTx", "uFill", "latin", "ea", "cs", "sym", "hlinkClick", "hlinkMouseOver", "rtl", "extLst" });
        }
        foreach (var ax in root.At(C + "chart", C + "plotArea")?.Elements().Where(a => a.Name.LocalName == "valAx") ?? Enumerable.Empty<XElement>())
        {
            if (style == 8) { SetGrid(ax, "majorGridlines", false); continue; }
            if (ax.Element(C + "delete").Bool("val")) continue;
            if (ax.Element(C + "crossAx").Str("val") is "333") continue;
            if (ax.Element(C + "majorGridlines") == null) SetGrid(ax, "majorGridlines", true);
            if (style == 6 && ax.At(C + "majorGridlines", C + "spPr", N.A + "ln") is XElement gl) X.SetFill(gl, Shp.Solid("bg1", "<a:alpha val=\"25000\"/>"), X.LnOrder);
        }
        cs.Child(C + "style", SpaceOrder).Set("val", style.ToString(X.Inv));
    }

    static void Look(XElement sp, XElement c, int style)
    {
        sp.Element(N.A + "ln")?.Remove();
        XElement fill = style switch
        {
            3 => SolidOf(c, "<a:alpha val=\"55000\"/>"),
            4 => SolidOf(c, "<a:alpha val=\"15000\"/>"),
            5 => new XElement(N.A + "gradFill", new XAttribute("rotWithShape", 1), new XElement(N.A + "gsLst", new XElement(N.A + "gs", new XAttribute("pos", 0), Tint(c, "")), new XElement(N.A + "gs", new XAttribute("pos", 100000), Tint(c, "<a:lumMod val=\"60000\"/><a:lumOff val=\"40000\"/>"))), new XElement(N.A + "lin", new XAttribute("ang", 5400000), new XAttribute("scaled", 0))),
            _ => SolidOf(c),
        };
        X.SetFill(sp, fill, X.SpPrOrder);
        XElement ln = style switch
        {
            2 => new XElement(N.A + "ln", new XAttribute("w", 19050), SolidOf(new XElement(N.A + "schemeClr", new XAttribute("val", "bg1")))),
            3 => new XElement(N.A + "ln", new XAttribute("w", 12700), SolidOf(c)),
            4 => new XElement(N.A + "ln", new XAttribute("w", 22225), SolidOf(c)),
            _ => null,
        };
        if (ln != null) X.InsertOrdered(sp, ln, X.SpPrOrder);
    }

    public static readonly string[] SpaceOrder = { "date1904", "lang", "roundedCorners", "AlternateContent", "style", "clrMapOvr", "pivotSource", "protection", "chart", "spPr", "txPr", "externalData", "printSettings", "userShapes", "extLst" };

    public static readonly (int Id, string Label)[] Layouts = { (1, "タイトルと下の凡例"), (2, "値を表示・凡例は上"), (3, "右の凡例だけ"), (4, "軸ラベル付き"), (5, "データ テーブル付き"), (6, "値だけ"), (7, "グラフだけ"), (8, "細かい目盛線") };

    /// <summary>Sets title, legend, labels, axis titles, gridlines and data table in one go.</summary>
    public static void QuickLayout(XElement root, int layout)
    {
        var chart = root.Element(C + "chart");
        string title = TitleText(chart.Element(C + "title"));
        if (string.IsNullOrEmpty(title)) title = "グラフ タイトル";
        bool pie = Groups(root).All(g => g.Name.LocalName is "pieChart" or "doughnutChart" or "pie3DChart" or "ofPieChart");
        SetTitle(root, layout is 3 or 6 or 7 ? null : title);
        SetLegend(root, layout switch { 1 or 5 or 8 => "b", 2 => "t", 3 or 4 => "r", _ => null });
        SetLabels(root, layout is 2 or 6 ? pie ? "bestFit" : "" : null, pie && layout == 6, pie && layout == 6);
        SetDataTable(root, layout == 5 && !pie);
        var axes = chart.Element(C + "plotArea")?.Elements().Where(a => a.Name.LocalName is "valAx" or "catAx" or "dateAx").ToList() ?? new List<XElement>();
        var first = Groups(root).FirstOrDefault()?.Elements(C + "axId").Select(a => a.Str("val")).ToList() ?? new List<string>();
        foreach (var ax in axes)
        {
            bool secondary = !first.Contains(ax.Element(C + "axId").Str("val"));
            var other = axes.FirstOrDefault(a => a.Element(C + "axId").Str("val") == ax.Element(C + "crossAx").Str("val"));
            bool isValue = ax.Name.LocalName == "valAx" && (other?.Name.LocalName != "valAx" || ax.Element(C + "axPos").Str("val") is "l" or "r");
            SetAxisTitle(ax, layout == 4 && !secondary ? isValue ? "値" : "項目" : null);
            if (secondary) continue;
            if (isValue)
            {
                SetGrid(ax, "majorGridlines", layout is 1 or 3 or 4 or 5 or 8);
                SetGrid(ax, "minorGridlines", layout == 8);
                ax.Child(C + "delete", AxisOrder).Set("val", layout is 2 or 6 ? "1" : "0");
            }
            else { SetGrid(ax, "majorGridlines", false); SetGrid(ax, "minorGridlines", false); }
        }
    }

    /// <summary>Drop lines, high-low lines and up/down bars of line charts.</summary>
    public static readonly (string Id, string Label)[] LineKinds = { ("dropLines", "降下線"), ("hiLowLines", "高低線"), ("upDownBars", "ローソク (上昇/下降バー)") };

    public static bool HasLines(XElement root, string kind) => Groups(root).Any(g => g.Element(C + kind) != null);
    public static bool CanLines(XElement root) => Groups(root).Any(g => g.Name.LocalName is "lineChart" or "stockChart");

    public static void SetLines(XElement root, string kind, bool on)
    {
        foreach (var g in Groups(root).Where(g => g.Name.LocalName is "lineChart" or "stockChart"))
        {
            g.Element(C + kind)?.Remove();
            if (!on || kind == "upDownBars" && g.Elements(C + "ser").Count() < 2) continue;
            var line = E("spPr", new XElement(N.A + "ln", new XAttribute("w", 9525), Shp.Solid("tx1", "<a:lumMod val=\"50000\"/><a:lumOff val=\"50000\"/>")));
            X.InsertOrdered(g, kind == "upDownBars"
                ? E("upDownBars", V("gapWidth", 150), E("upBars", E("spPr", Shp.Solid("bg1"), new XElement(N.A + "ln", new XAttribute("w", 9525), Shp.Solid("tx1")))), E("downBars", E("spPr", Shp.Solid("tx1", "<a:lumMod val=\"75000\"/><a:lumOff val=\"25000\"/>"), new XElement(N.A + "ln", new XAttribute("w", 9525), Shp.Solid("tx1")))))
                : E(kind, line), GroupOrder);
        }
    }
}

/// <summary>Minimal workbook reader and writer for chart data.</summary>
static class Xlsx
{
    static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    public static byte[] Write(List<List<object>> rows)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Put(string name, string xml) { using var w = new StreamWriter(z.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml); }
            Put("[Content_Types].xml", $"<Types xmlns=\"{N.CT}\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
            Put("_rels/.rels", $"<Relationships xmlns=\"{N.PR}\"><Relationship Id=\"rId1\" Type=\"{N.RT}officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Put("xl/workbook.xml", $"<workbook xmlns=\"{S}\" xmlns:r=\"{N.R}\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Put("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{N.PR}\"><Relationship Id=\"rId1\" Type=\"{N.RT}worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            var sb = new StringBuilder($"<worksheet xmlns=\"{S}\"><sheetData>");
            for (int r = 0; r < rows.Count; r++)
            {
                sb.Append($"<row r=\"{r + 1}\">");
                for (int c = 0; c < rows[r].Count; c++)
                {
                    var v = rows[r][c];
                    if (v == null) continue;
                    var a = Charts.ColName(c) + (r + 1).ToString(X.Inv);
                    if (v is double d) sb.Append($"<c r=\"{a}\"><v>{d.ToString("R", X.Inv)}</v></c>");
                    else sb.Append($"<c r=\"{a}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Shp.Esc(v.ToString())}</t></is></c>");
                }
                sb.Append("</row>");
            }
            Put("xl/worksheets/sheet1.xml", sb.Append("</sheetData></worksheet>").ToString());
        }
        return ms.ToArray();
    }

    /// <summary>Cell texts of the first sheet.</summary>
    public static List<List<string>> Read(Stream s)
    {
        var k = Package.Load(s);
        var wb = k.TargetOfType(null, "officeDocument");
        var sheet = k.Target(wb, wb.Root.Element(S + "sheets").Elements().First().Str(N.R + "id"));
        var ss = k.TargetOfType(wb, "sharedStrings")?.Root.Elements(S + "si").Select(si => string.Concat(si.Descendants(S + "t").Where(t => t.Parent.Name != S + "rPh").Select(t => t.Value))).ToList() ?? new List<string>();
        var rows = new List<List<string>>();
        foreach (var r in sheet.Root.Element(S + "sheetData").Elements(S + "row"))
        {
            int ri = r.Int("r", rows.Count + 1) - 1;
            while (rows.Count <= ri && rows.Count < 5000) rows.Add(new List<string>());
            if (ri >= rows.Count) break;
            foreach (var c in r.Elements(S + "c"))
            {
                int ci = 0;
                foreach (var ch in (c.Str("r") ?? "").TakeWhile(char.IsLetter)) ci = ci * 26 + ch - 'A' + 1;
                ci = ci == 0 ? rows[ri].Count : ci - 1;
                if (ci > 500) continue;
                while (rows[ri].Count <= ci) rows[ri].Add("");
                var v = (string)c.Element(S + "v");
                rows[ri][ci] = c.Str("t") switch { "s" => int.TryParse(v, out var i) && i < ss.Count ? ss[i] : "", "inlineStr" => string.Concat(c.Descendants(S + "t").Select(t => t.Value)), _ => v ?? "" };
            }
        }
        return rows;
    }
}
