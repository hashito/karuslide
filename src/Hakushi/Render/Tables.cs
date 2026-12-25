namespace Hakushi;

/// <summary>Table style definitions: the well known ones plus own designs stored inside the file.</summary>
static class TableStyles
{
    public static readonly (string Id, string Name)[] All;
    static readonly Dictionary<string, XElement> defs = new(StringComparer.OrdinalIgnoreCase);

    static string Fill(string c, string mods = "") => $"<a:tcStyle><a:tcBdr/><a:fill><a:solidFill><a:schemeClr val=\"{c}\">{mods}</a:schemeClr></a:solidFill></a:fill></a:tcStyle>";
    static string Line(string side, double pt, string c) => $"<a:{side}><a:ln w=\"{(int)(pt * 12700)}\" cmpd=\"sng\"><a:solidFill><a:schemeClr val=\"{c}\"/></a:solidFill></a:ln></a:{side}>";
    static string Borders(double pt, string c, params string[] sides) => string.Concat(sides.Select(s => Line(s, pt, c)));
    static string Tint(int v) => $"<a:tint val=\"{v}\"/>";
    static string Text(string c, bool bold = false) => $"<a:tcTxStyle{(bold ? " b=\"on\"" : "")}><a:fontRef idx=\"minor\"><a:prstClr val=\"black\"/></a:fontRef><a:schemeClr val=\"{c}\"/></a:tcTxStyle>";

    static (string, string) Add(string id, string name, string parts)
    {
        defs[id] = Shp.Frag($"<a:tblStyle styleId=\"{id}\" styleName=\"{name}\">{parts}</a:tblStyle>");
        return (id, name);
    }

    static readonly string[] Sides = { "left", "right", "top", "bottom", "insideH", "insideV" };

    static string Medium2(string c) =>
        $"<a:wholeTbl>{Text("dk1")}<a:tcStyle><a:tcBdr>{Borders(1, "lt1", Sides)}</a:tcBdr><a:fill><a:solidFill><a:schemeClr val=\"{c}\">{Tint(20000)}</a:schemeClr></a:solidFill></a:fill></a:tcStyle></a:wholeTbl><a:band1H>{Fill(c, Tint(40000))}</a:band1H><a:band2H><a:tcStyle><a:tcBdr/></a:tcStyle></a:band2H><a:band1V>{Fill(c, Tint(40000))}</a:band1V><a:band2V><a:tcStyle><a:tcBdr/></a:tcStyle></a:band2V>"
        + $"<a:lastCol>{Text("lt1", true)}{Fill(c)}</a:lastCol><a:firstCol>{Text("lt1", true)}{Fill(c)}</a:firstCol><a:lastRow>{Text("lt1", true)}<a:tcStyle><a:tcBdr>{Line("top", 3, "lt1")}</a:tcBdr><a:fill><a:solidFill><a:schemeClr val=\"{c}\"/></a:solidFill></a:fill></a:tcStyle></a:lastRow><a:firstRow>{Text("lt1", true)}<a:tcStyle><a:tcBdr>{Line("bottom", 3, "lt1")}</a:tcBdr><a:fill><a:solidFill><a:schemeClr val=\"{c}\"/></a:solidFill></a:fill></a:tcStyle></a:firstRow>";

    static string Lines(string c) =>
        $"<a:wholeTbl>{Text("tx1")}<a:tcStyle><a:tcBdr>{Borders(1, c, "top", "bottom")}{Borders(.5, c, "insideH")}</a:tcBdr><a:fill><a:noFill/></a:fill></a:tcStyle></a:wholeTbl><a:band1H><a:tcStyle><a:tcBdr/><a:fill><a:solidFill><a:schemeClr val=\"{c}\"><a:alpha val=\"12000\"/></a:schemeClr></a:solidFill></a:fill></a:tcStyle></a:band1H><a:band1V><a:tcStyle><a:tcBdr/><a:fill><a:solidFill><a:schemeClr val=\"{c}\"><a:alpha val=\"12000\"/></a:schemeClr></a:solidFill></a:fill></a:tcStyle></a:band1V>"
        + $"<a:lastCol>{Text("tx1", true)}<a:tcStyle><a:tcBdr/></a:tcStyle></a:lastCol><a:firstCol>{Text("tx1", true)}<a:tcStyle><a:tcBdr/></a:tcStyle></a:firstCol><a:lastRow>{Text("tx1", true)}<a:tcStyle><a:tcBdr>{Line("top", 1.5, c)}</a:tcBdr></a:tcStyle></a:lastRow><a:firstRow>{Text(c, true)}<a:tcStyle><a:tcBdr>{Line("bottom", 1.5, c)}</a:tcBdr></a:tcStyle></a:firstRow>";

    static string Grid(string c) =>
        $"<a:wholeTbl>{Text("tx1")}<a:tcStyle><a:tcBdr>{Borders(1, c, Sides)}</a:tcBdr><a:fill><a:noFill/></a:fill></a:tcStyle></a:wholeTbl><a:band1H><a:tcStyle><a:tcBdr/><a:fill><a:solidFill><a:schemeClr val=\"{c}\"><a:alpha val=\"10000\"/></a:schemeClr></a:solidFill></a:fill></a:tcStyle></a:band1H><a:lastCol>{Text("tx1", true)}<a:tcStyle><a:tcBdr/></a:tcStyle></a:lastCol><a:firstCol>{Text("tx1", true)}<a:tcStyle><a:tcBdr/></a:tcStyle></a:firstCol><a:lastRow>{Text("tx1", true)}<a:tcStyle><a:tcBdr/></a:tcStyle></a:lastRow><a:firstRow>{Text("bg1", true)}{Fill(c)}</a:firstRow>";

    static string Dark(string c) =>
        $"<a:wholeTbl>{Text("lt1")}<a:tcStyle><a:tcBdr>{Borders(.5, "lt1", "insideH")}</a:tcBdr><a:fill><a:solidFill><a:schemeClr val=\"{c}\"><a:shade val=\"75000\"/></a:schemeClr></a:solidFill></a:fill></a:tcStyle></a:wholeTbl><a:band1H>{Fill(c, "<a:shade val=\"60000\"/>")}</a:band1H><a:lastCol>{Text("lt1", true)}{Fill(c, "<a:shade val=\"45000\"/>")}</a:lastCol><a:firstCol>{Text("lt1", true)}{Fill(c, "<a:shade val=\"45000\"/>")}</a:firstCol><a:lastRow>{Text("lt1", true)}{Fill(c, "<a:shade val=\"45000\"/>")}</a:lastRow><a:firstRow>{Text("lt1", true)}{Fill("dk1")}</a:firstRow>";

    static TableStyles()
    {
        string[] m2 = { "{073A0DAA-6AF3-43AB-8588-CEC1D06C72B9}", "{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}", "{21E4AEA4-8DFA-4A89-87EB-49C32662AFE0}", "{F5AB1C69-6EDB-4FF4-983F-18BD219EF322}", "{00A15C55-8517-42AA-B614-E9B94910E393}", "{7DF18680-E054-41AD-8BC1-D1AEF772440D}", "{93296810-A885-4BE3-A3E7-6D5BEEA58F35}" };
        string[] clr = { "dk1", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6" };
        var l = new List<(string, string)>
        {
            Add("{2D5ABB26-0587-4C30-8999-92F81FD0307C}", "スタイルなし、表のグリッド線なし", $"<a:wholeTbl>{Text("tx1")}<a:tcStyle><a:tcBdr/><a:fill><a:noFill/></a:fill></a:tcStyle></a:wholeTbl>"),
            Add("{5940675A-B579-460E-94D1-54222C63F5DA}", "スタイルなし、表のグリッド線あり", $"<a:wholeTbl>{Text("tx1")}<a:tcStyle><a:tcBdr>{Borders(1, "tx1", Sides)}</a:tcBdr><a:fill><a:noFill/></a:fill></a:tcStyle></a:wholeTbl>"),
        };
        for (int i = 0; i < 7; i++) l.Add(Add(m2[i], "中間スタイル 2" + (i == 0 ? "" : " - アクセント " + i), Medium2(clr[i])));
        for (int i = 0; i < 7; i++) l.Add(Add($"{{4A5B0001-6C1D-4E52-9A10-0000000000{i:00}}}", "淡色 - 横線 " + (i + 1), Lines(i == 0 ? "tx1" : clr[i])));
        for (int i = 0; i < 7; i++) l.Add(Add($"{{4A5B0002-6C1D-4E52-9A10-0000000000{i:00}}}", "淡色 - 格子 " + (i + 1), Grid(i == 0 ? "tx1" : clr[i])));
        for (int i = 0; i < 7; i++) l.Add(Add($"{{4A5B0003-6C1D-4E52-9A10-0000000000{i:00}}}", "濃色 " + (i + 1), Dark(clr[i])));
        All = l.ToArray();
    }

    public static XElement Get(Deck deck, string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        var p = deck.Pkg.TargetOfType(deck.Pres, "tableStyles");
        return p?.Root.Elements(N.A + "tblStyle").FirstOrDefault(e => string.Equals(e.Str("styleId"), id, StringComparison.OrdinalIgnoreCase)) ?? (defs.TryGetValue(id, out var d) ? d : null);
    }

    /// <summary>Stores the definition in the file so that other programs can draw it.</summary>
    public static void Ensure(Deck deck, string id)
    {
        var p = deck.Pkg.TargetOfType(deck.Pres, "tableStyles");
        if (p == null)
        {
            p = deck.Pkg.Add("/ppt/tableStyles.xml", N.Pml + "tableStyles+xml", XElement.Parse($"<a:tblStyleLst xmlns:a=\"{N.A}\" def=\"{Shp.DefaultTableStyle}\"/>"));
            deck.Pkg.Relate(deck.Pres, p, "tableStyles");
        }
        if (defs.TryGetValue(id, out var d) && !p.Root.Elements().Any(e => string.Equals(e.Str("styleId"), id, StringComparison.OrdinalIgnoreCase))) p.Root.Add(new XElement(d));
    }
}

/// <summary>Layout and drawing of one a:tbl.</summary>
sealed class TableView
{
    public sealed class Cell { public XElement Tc; public int Row, Col, RowSpan = 1, ColSpan = 1; public Rect Rect; public TextLayout Text; public TextEnv Env; public BodyProps Body; public Brush Fill; }

    public readonly ContainerVisual Visual = new();
    public readonly List<Cell> Cells = new();
    public readonly double[] X, Y;
    public double Width => X[X.Length - 1];
    public double Height => Y[Y.Length - 1];

    readonly Renderer r;
    readonly XElement tbl, style, pr;
    readonly int rows, cols;

    static BodyProps CellBody(XElement tc)
    {
        var p = tc.Element(N.A + "tcPr");
        return new BodyProps { L = p.Px("marL", 9.6), R = p.Px("marR", 9.6), T = p.Px("marT", 4.8), B = p.Px("marB", 4.8), Anchor = p.Str("anchor") ?? "t", Vert = p.Str("vert") ?? "horz" };
    }

    public TableView(Renderer r, Part part, XElement tbl, RenderOptions opt)
    {
        this.r = r; this.tbl = tbl;
        pr = tbl.Element(N.A + "tblPr");
        style = TableStyles.Get(r.Deck, ((string)pr.El(N.A + "tableStyleId"))?.Trim());
        var gc = tbl.Element(N.A + "tblGrid").Elements(N.A + "gridCol").ToList();
        var trs = tbl.Elements(N.A + "tr").ToList();
        rows = trs.Count; cols = gc.Count;
        X = new double[cols + 1]; Y = new double[rows + 1];
        for (int i = 0; i < cols; i++) X[i + 1] = X[i] + gc[i].Px("w");
        var hs = trs.Select(t => t.Px("h")).ToArray();
        for (int i = 0; i < rows; i++)
        {
            var tcs = trs[i].Elements(N.A + "tc").ToList();
            for (int j = 0; j < Math.Min(cols, tcs.Count); j++)
            {
                if (tcs[j].Bool("hMerge") || tcs[j].Bool("vMerge")) continue;
                var c = new Cell { Tc = tcs[j], Row = i, Col = j, RowSpan = Math.Min(rows - i, Math.Max(1, tcs[j].Int("rowSpan", 1))), ColSpan = Math.Min(cols - j, Math.Max(1, tcs[j].Int("gridSpan", 1))) };
                c.Body = CellBody(c.Tc);
                var tx = StyleParts(c).Select(p => p.Element(N.A + "tcTxStyle")).Where(t => t != null).ToList();
                c.Env = new TextEnv(r.Ctx, new[] { r.Deck.Pres.Root.Element(N.P + "defaultTextStyle"), c.Tc.At(N.A + "txBody", N.A + "lstStyle") }.Where(x => x != null).ToList(), null, rp =>
                {
                    foreach (var t in tx)
                    {
                        if (t.Str("b") != null) rp.Bold = t.Str("b") == "on";
                        if (t.Str("i") != null) rp.Italic = t.Str("i") == "on";
                        var clr = t.Elements().LastOrDefault(e => e.Name.LocalName.EndsWith("Clr", StringComparison.Ordinal));
                        if (clr != null) rp.Fill = new XElement(N.A + "solidFill", new XElement(clr));
                    }
                    rp.Latin ??= "+mn-lt"; rp.Ea ??= "+mn-ea";
                });
                Cells.Add(c);
                if (c.RowSpan == 1 && c.Body.Vert == "horz") hs[i] = Math.Max(hs[i], Measure(c, opt) + c.Body.T + c.Body.B);
            }
        }
        foreach (var c in Cells.Where(c => c.RowSpan > 1 && c.Body.Vert == "horz"))
        {
            double need = Measure(c, opt) + c.Body.T + c.Body.B - hs.Skip(c.Row).Take(c.RowSpan).Sum();
            if (need > 0) hs[c.Row + c.RowSpan - 1] += need;
        }
        for (int i = 0; i < rows; i++) Y[i + 1] = Y[i] + hs[i];
        Draw(opt, part);
    }

    double CellWidth(Cell c) => X[c.Col + c.ColSpan] - X[c.Col];

    TextLayout Layout(Cell c, double h, RenderOptions opt) => new(c.Env, c.Tc.Element(N.A + "txBody"), c.Body, new Rect(X[c.Col], Y[c.Row], Math.Max(1, CellWidth(c)), Math.Max(0, h)), opt.SlideNumber, f => r.Brush(f, 100, 30, null, null), _ => null);

    double Measure(Cell c, RenderOptions opt)
    {
        if (c.Tc.Element(N.A + "txBody") == null) return 0;
        using var t = Layout(c, 1e4, opt);
        return t.ContentHeight;
    }

    /// <summary>Style sections that apply to a cell, weakest first.</summary>
    IEnumerable<XElement> StyleParts(Cell c)
    {
        if (style == null) yield break;
        XElement P(string n) => style.Element(N.A + n);
        bool fr = pr.Bool("firstRow"), lr = pr.Bool("lastRow"), fc = pr.Bool("firstCol"), lc = pr.Bool("lastCol");
        if (P("wholeTbl") is XElement w) yield return w;
        if (pr.Bool("bandCol") && !(fc && c.Col == 0)) if (P((c.Col - (fc ? 1 : 0)) % 2 == 0 ? "band1V" : "band2V") is XElement b) yield return b;
        if (pr.Bool("bandRow") && !(fr && c.Row == 0) && !(lr && c.Row == rows - 1)) if (P((c.Row - (fr ? 1 : 0)) % 2 == 0 ? "band1H" : "band2H") is XElement b) yield return b;
        if (lc && c.Col + c.ColSpan == cols && P("lastCol") is XElement l) yield return l;
        if (fc && c.Col == 0 && P("firstCol") is XElement f) yield return f;
        if (lr && c.Row + c.RowSpan == rows && P("lastRow") is XElement lrw) yield return lrw;
        if (fr && c.Row == 0 && P("firstRow") is XElement frw) yield return frw;
    }

    Pen Border(Cell c, string side)
    {
        // local border first, then the style
        var own = c.Tc.Element(N.A + "tcPr").El(N.A + (side switch { "left" => "lnL", "right" => "lnR", "top" => "lnT", _ => "lnB" }));
        if (own != null && X2.FillOf(own) != null) return r.Pen(own, 100, 30, out _);
        Pen res = null;
        foreach (var p in StyleParts(c))
        {
            bool edge = side switch { "left" => c.Col == 0, "right" => c.Col + c.ColSpan == cols, "top" => c.Row == 0, _ => c.Row + c.RowSpan == rows };
            var sect = p.Name.LocalName;
            if (sect == "firstRow" && side == "bottom" || sect == "lastRow" && side == "top") edge = true;
            var b = p.At(N.A + "tcStyle", N.A + "tcBdr");
            var e = b.El(N.A + (edge ? side : side is "left" or "right" ? "insideV" : "insideH"));
            if (e == null) continue;
            if (e.Element(N.A + "ln") is XElement ln) res = r.Pen(ln, 100, 30, out _);
            else if (e.Element(N.A + "lnRef") is XElement lr && r.Ctx.ClrIn(lr) is Color cc) res = lr.Int("idx") == 0 ? null : new Pen(new SolidColorBrush(cc), lr.Int("idx") * .667);
        }
        return res;
    }

    static class X2 { public static XElement FillOf(XElement e) => Hakushi.X.FillOf(e); }

    Brush FillOf(Cell c, Part part)
    {
        var own = X2.FillOf(c.Tc.Element(N.A + "tcPr"));
        if (own != null) return r.Brush(own, CellWidth(c), c.Rect.Height, null, part);
        Brush res = null;
        foreach (var p in StyleParts(c))
        {
            var ts = p.Element(N.A + "tcStyle");
            if (ts.El(N.A + "fill") is XElement f) res = r.Brush(X2.FillOf(f), CellWidth(c), 30, null, part);
            else if (ts.El(N.A + "fillRef") is XElement fr && r.Ctx.ClrIn(fr) is Color cc) res = fr.Int("idx") == 0 ? null : new SolidColorBrush(cc);
        }
        return res;
    }

    void Draw(RenderOptions opt, Part part)
    {
        var d = new DrawingVisual();
        Visual.Children.Add(d);
        using var dc = d.RenderOpen();
        foreach (var c in Cells)
        {
            c.Rect = new Rect(X[c.Col], Y[c.Row], X[c.Col + c.ColSpan] - X[c.Col], Y[c.Row + c.RowSpan] - Y[c.Row]);
            c.Fill = FillOf(c, part);
            if (c.Fill != null) dc.DrawRectangle(c.Fill, null, c.Rect);
        }
        foreach (var c in Cells)
        {
            var q = c.Rect;
            void L(string s, Point a, Point b) { var p = Border(c, s); if (p != null) { p.StartLineCap = p.EndLineCap = PenLineCap.Flat; dc.DrawLine(p, a, b); } }
            L("left", q.TopLeft, q.BottomLeft); L("top", q.TopLeft, q.TopRight); L("right", q.TopRight, q.BottomRight); L("bottom", q.BottomLeft, q.BottomRight);
            var tp = c.Tc.Element(N.A + "tcPr");
            if (tp.El(N.A + "lnTlToBr") is XElement d1 && r.Pen(d1, 1, 1, out _) is Pen p1) dc.DrawLine(p1, q.TopLeft, q.BottomRight);
            if (tp.El(N.A + "lnBlToTr") is XElement d2 && r.Pen(d2, 1, 1, out _) is Pen p2) dc.DrawLine(p2, q.BottomLeft, q.TopRight);
            if (c.Tc.Element(N.A + "txBody") == null) continue;
            c.Text = Layout(c, q.Height, opt);
            if (opt.SkipText != c.Tc) c.Text.Draw(dc);
        }
    }

    public Cell At(Point p) => Cells.FirstOrDefault(c => c.Rect.Contains(p));
    public Cell Find(XElement tc) => Cells.FirstOrDefault(c => c.Tc == tc);

    // ---- structure edits ----------------------------------------------------------------

    public static List<XElement> Rows(XElement tbl) => tbl.Elements(N.A + "tr").ToList();
    public static XElement CellAt(XElement tbl, int r, int c) => Rows(tbl).ElementAtOrDefault(r)?.Elements(N.A + "tc").ElementAtOrDefault(c);

    static XElement Blank(XElement like)
    {
        var n = new XElement(like);
        n.RemoveAttributes();
        var b = n.Element(N.A + "txBody");
        var rp = b.Descendants().FirstOrDefault(x => x.Name.LocalName is "rPr" or "endParaRPr");
        var pp = b.Element(N.A + "p").El(N.A + "pPr");
        b.Elements(N.A + "p").Remove();
        b.Add(new XElement(N.A + "p", pp, rp == null ? null : new XElement(N.A + "endParaRPr", rp.Attributes(), rp.Elements())));
        return n;
    }

    public static void InsertRow(XElement tbl, int at)
    {
        var rs = Rows(tbl);
        var src = rs[Math.Min(Math.Max(0, at > 0 ? at - 1 : 0), rs.Count - 1)];
        var n = new XElement(N.A + "tr", src.Attributes(), src.Elements(N.A + "tc").Select(Blank));
        if (at >= rs.Count) rs[rs.Count - 1].AddAfterSelf(n); else rs[at].AddBeforeSelf(n);
        // merged areas that span the new row grow with it
        if (at > 0 && at < rs.Count)
            for (int c = 0; c < n.Elements(N.A + "tc").Count(); c++)
                if (rs[at].Elements(N.A + "tc").ElementAt(c).Bool("vMerge"))
                {
                    int o = at - 1;
                    while (o > 0 && rs[o].Elements(N.A + "tc").ElementAt(c).Bool("vMerge")) o--;
                    var org = rs[o].Elements(N.A + "tc").ElementAt(c);
                    var cell = n.Elements(N.A + "tc").ElementAt(c);
                    cell.Set("vMerge", "1");
                    if (org.Bool("hMerge")) cell.Set("hMerge", "1"); else org.Set("rowSpan", (long)org.Int("rowSpan", 1) + 1);
                }
    }

    public static void InsertCol(XElement tbl, int at)
    {
        var g = tbl.Element(N.A + "tblGrid").Elements(N.A + "gridCol").ToList();
        int s = Math.Min(Math.Max(0, at > 0 ? at - 1 : 0), g.Count - 1);
        var nc = new XElement(N.A + "gridCol", new XAttribute("w", g[s].Str("w")));
        if (at >= g.Count) g[g.Count - 1].AddAfterSelf(nc); else g[at].AddBeforeSelf(nc);
        foreach (var tr in Rows(tbl))
        {
            var cs = tr.Elements(N.A + "tc").ToList();
            var n = Blank(cs[s]);
            if (at > 0 && at < cs.Count && cs[at].Bool("hMerge"))
            {
                int o = at - 1;
                while (o > 0 && cs[o].Bool("hMerge")) o--;
                n.Set("hMerge", "1");
                if (cs[o].Bool("vMerge")) n.Set("vMerge", "1"); else cs[o].Set("gridSpan", (long)cs[o].Int("gridSpan", 1) + 1);
            }
            if (at >= cs.Count) cs[cs.Count - 1].AddAfterSelf(n); else cs[at].AddBeforeSelf(n);
        }
    }

    public static void Split(XElement tbl, int r, int c)
    {
        var t = CellAt(tbl, r, c);
        int rs = t.Int("rowSpan", 1), cs = t.Int("gridSpan", 1);
        for (int i = r; i < r + rs; i++) for (int j = c; j < c + cs; j++) CellAt(tbl, i, j)?.RemoveAttributes();
    }

    public static void Merge(XElement tbl, int r0, int c0, int r1, int c1)
    {
        for (int i = r0; i <= r1; i++) for (int j = c0; j <= c1; j++) Split(tbl, i, j);
        var first = CellAt(tbl, r0, c0);
        var body = first.Element(N.A + "txBody");
        for (int i = r0; i <= r1; i++)
            for (int j = c0; j <= c1; j++)
            {
                if (i == r0 && j == c0) continue;
                var t = CellAt(tbl, i, j);
                if (j > c0) t.Set("hMerge", "1");
                if (i > r0) t.Set("vMerge", "1");
                if (i == r0 && r1 > r0) t.Set("rowSpan", (long)(r1 - r0 + 1));
                if (j == c0 && c1 > c0) t.Set("gridSpan", (long)(c1 - c0 + 1));
                var b = t.Element(N.A + "txBody");
                if (Txt.Plain(b).Length == 0) continue;
                if (Txt.Plain(body).Length == 0) body.Elements(N.A + "p").Remove();
                foreach (var p in b.Elements(N.A + "p").ToList()) { p.Remove(); body.Add(p); }
                b.Add(new XElement(N.A + "p"));
            }
        if (r1 > r0) first.Set("rowSpan", (long)(r1 - r0 + 1));
        if (c1 > c0) first.Set("gridSpan", (long)(c1 - c0 + 1));
    }

    public static void DeleteRows(XElement tbl, int from, int to) { for (int r = from; r <= to; r++) SplitAround(tbl, r, -1); foreach (var t in Rows(tbl).Skip(from).Take(to - from + 1)) t.Remove(); }

    public static void DeleteCols(XElement tbl, int from, int to)
    {
        for (int c = from; c <= to; c++) SplitAround(tbl, -1, c);
        tbl.Element(N.A + "tblGrid").Elements(N.A + "gridCol").Skip(from).Take(to - from + 1).ToList().ForEach(x => x.Remove());
        foreach (var tr in Rows(tbl)) tr.Elements(N.A + "tc").Skip(from).Take(to - from + 1).ToList().ForEach(x => x.Remove());
    }

    /// <summary>Undoes merges that touch a row or column that is about to go away.</summary>
    static void SplitAround(XElement tbl, int row, int col)
    {
        var rs = Rows(tbl);
        for (int i = 0; i < rs.Count; i++)
        {
            var cs = rs[i].Elements(N.A + "tc").ToList();
            for (int j = 0; j < cs.Count; j++)
            {
                int a = cs[j].Int("rowSpan", 1), b = cs[j].Int("gridSpan", 1);
                if (cs[j].Bool("hMerge") || cs[j].Bool("vMerge") || a == 1 && b == 1) continue;
                if (row >= i && row < i + a && a > 1 || col >= j && col < j + b && b > 1) Split(tbl, i, j);
            }
        }
    }
}
