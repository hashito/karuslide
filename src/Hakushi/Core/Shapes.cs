namespace Hakushi;

/// <summary>Position of a shape in the coordinate space of its parent, in pixels.</summary>
struct Box
{
    public double X, Y, W, H, Rot;
    public bool FlipH, FlipV;

    public Box(double x, double y, double w, double h) { X = x; Y = y; W = w; H = h; Rot = 0; FlipH = FlipV = false; }

    public Rect Rect => new(X, Y, Math.Max(0, W), Math.Max(0, H));
    public Point Center => new(X + W / 2, Y + H / 2);

    /// <summary>Maps local shape coordinates (0,0 - W,H) to the parent, with rotation but without flipping.</summary>
    public Matrix Matrix
    {
        get
        {
            var m = Matrix.Identity;
            if (Rot != 0) m.RotateAt(Rot, W / 2, H / 2);
            m.Translate(X, Y);
            return m;
        }
    }

    /// <summary>Axis aligned bounds including rotation.</summary>
    public Rect Bounds => System.Windows.Rect.Transform(new Rect(0, 0, Math.Max(0, W), Math.Max(0, H)), Matrix);
}

/// <summary>Helpers that read and write single shape elements.</summary>
static class Shp
{
    static readonly HashSet<string> Kinds = new() { "sp", "pic", "graphicFrame", "cxnSp", "grpSp", "contentPart", "AlternateContent" };

    public static bool IsShape(XElement e) => Kinds.Contains(e.Name.LocalName) && (e.Name.Namespace == N.P || e.Name.Namespace == N.MC || e.Name.Namespace == N.DSP);
    public static IEnumerable<XElement> Children(XElement tree) => tree?.Elements().Where(IsShape) ?? Enumerable.Empty<XElement>();
    public static XElement Tree(Part p) => p.Root.At(N.P + "cSld", N.P + "spTree");

    /// <summary>The variant of an mc:AlternateContent wrapper that is displayed, or the element itself.</summary>
    public static XElement Inner(XElement e)
    {
        if (e.Name != N.MC + "AlternateContent") return e;
        var ch = e.Element(N.MC + "Choice");
        if (ch?.Str("Requires") == "a14") return ch.Elements().FirstOrDefault() ?? e;
        return e.Element(N.MC + "Fallback")?.Elements().FirstOrDefault(IsShape) ?? ch?.Elements().FirstOrDefault(IsShape) ?? e;
    }

    static IEnumerable<XElement> Variants(XElement e) => e.Name == N.MC + "AlternateContent" ? e.Elements().SelectMany(c => c.Elements()).Where(IsShape) : new[] { e };

    public static string Kind(XElement e) => Inner(e).Name.LocalName;

    public static XElement NvPr(XElement e)
    {
        var i = Inner(e);
        return i.Elements().FirstOrDefault(x => x.Name.LocalName.StartsWith("nv", StringComparison.Ordinal))?.Elements().FirstOrDefault(x => x.Name.LocalName == "cNvPr");
    }

    /// <summary>The p:nvPr element that holds placeholder and media information.</summary>
    public static XElement AppPr(XElement e) => Inner(e).Elements().FirstOrDefault(x => x.Name.LocalName.StartsWith("nv", StringComparison.Ordinal))?.Element(N.P + "nvPr");

    public static int Id(XElement e) => NvPr(e).Int("id");
    public static string Name(XElement e) => NvPr(e).Str("name") ?? "";
    public static string Alt(XElement e) => NvPr(e).Str("descr") ?? "";
    public static bool Hidden(XElement e) => NvPr(e).Bool("hidden");
    public static void SetNv(XElement e, string attr, object v) { foreach (var i in Variants(e)) NvPr(i)?.SetAttributeValue(attr, v); }

    public static int NextId(XElement any)
    {
        var tree = any.AncestorsAndSelf(N.P + "spTree").LastOrDefault() ?? any;
        return tree.Descendants().Where(d => d.Name.LocalName == "cNvPr").Select(d => d.Int("id")).DefaultIfEmpty(1).Max() + 1;
    }

    /// <summary>Gives fresh ids to a shape and everything inside; connections that leave the set are dropped.</summary>
    public static void Renumber(IEnumerable<XElement> shapes, int from)
    {
        var map = new Dictionary<string, string>();
        var list = shapes.ToList();
        foreach (var s in list)
        {
            foreach (var c in s.DescendantsAndSelf().Where(d => d.Name.LocalName == "cNvPr"))
            {
                var old = c.Str("id") ?? "";
                if (s.Name == N.MC + "AlternateContent" && map.TryGetValue(old, out var same)) { c.Set("id", same); continue; }
                map[old] = X.S((long)from);
                c.Set("id", (long)from++);
            }
        }
        foreach (var c in list.SelectMany(s => s.DescendantsAndSelf()).Where(d => d.Name.LocalName is "stCxn" or "endCxn").ToList())
            if (map.TryGetValue(c.Str("id") ?? "", out var n)) c.Set("id", n); else c.Remove();
    }

    public static XElement SpPr(XElement e) { var i = Inner(e); return i.Elements().FirstOrDefault(x => x.Name.LocalName is "spPr" or "grpSpPr"); }
    public static XElement TxBody(XElement e) => Inner(e).Elements().FirstOrDefault(x => x.Name.LocalName == "txBody");
    public static bool IsConnector(XElement e) => Kind(e) == "cxnSp";
    public static bool IsLine(XElement e) => Kind(e) == "cxnSp" || SpPr(e).El(N.A + "prstGeom").Str("prst") is "line" or "straightConnector1";
    public static bool IsGroup(XElement e) => Kind(e) == "grpSp";
    public static XElement Table(XElement e) => Inner(e).At(N.A + "graphic", N.A + "graphicData", N.A + "tbl");
    public static string ChartRel(XElement e) => Inner(e).At(N.A + "graphic", N.A + "graphicData", N.C + "chart").Str(N.R + "id");
    public static bool IsPicture(XElement e) => Kind(e) == "pic" && Media(e) == null;

    /// <summary>The a:videoFile / a:audioFile element when the picture stands for a media clip.</summary>
    public static XElement Media(XElement e) => AppPr(e)?.Elements().FirstOrDefault(x => x.Name.LocalName is "videoFile" or "audioFile" or "quickTimeFile" or "wavAudioFile");

    static XElement RawXfrm(XElement e) => e.Name.LocalName == "graphicFrame" ? e.Element(N.P + "xfrm") : e.Elements().FirstOrDefault(x => x.Name.LocalName is "spPr" or "grpSpPr").El(N.A + "xfrm");

    public static XElement Xfrm(XElement e, Ctx ctx)
    {
        var i = Inner(e);
        var x = RawXfrm(i);
        if (x?.Element(N.A + "off") != null || ctx == null) return x;
        return ctx.Chain(i).Select(RawXfrm).FirstOrDefault(v => v?.Element(N.A + "off") != null) ?? x;
    }

    public static Box GetBox(XElement e, Ctx ctx)
    {
        var x = Xfrm(e, ctx);
        if (x == null) return default;
        XElement off = x.Element(N.A + "off"), ext = x.Element(N.A + "ext");
        return new Box { X = off.Px("x"), Y = off.Px("y"), W = ext.Px("cx"), H = ext.Px("cy"), Rot = x.Num("rot") / 60000, FlipH = x.Bool("flipH"), FlipV = x.Bool("flipV") };
    }

    public static void SetBox(XElement e, Box b)
    {
        foreach (var i in Variants(e))
        {
            XElement x;
            if (i.Name.LocalName == "graphicFrame")
            {
                x = i.Element(N.P + "xfrm");
                if (x == null) { x = new XElement(N.P + "xfrm"); i.Element(N.P + "nvGraphicFramePr").AddAfterSelf(x); }
            }
            else
            {
                var pr = i.Elements().FirstOrDefault(v => v.Name.LocalName is "spPr" or "grpSpPr");
                if (pr == null) continue;
                x = pr.Child(N.A + "xfrm", X.SpPrOrder);
            }
            double rot = b.Rot % 360;
            if (rot < 0) rot += 360;
            x.Set("rot", Math.Abs(rot) < .001 ? null : X.S((long)Math.Round(rot * 60000)));
            x.Set("flipH", b.FlipH ? "1" : null).Set("flipV", b.FlipV ? "1" : null);
            var off = x.Element(N.A + "off");
            if (off == null) { off = new XElement(N.A + "off"); x.AddFirst(off); }
            var ext = x.Element(N.A + "ext");
            if (ext == null) { ext = new XElement(N.A + "ext"); off.AddAfterSelf(ext); }
            off.Set("x", X.ToEmu(b.X)).Set("y", X.ToEmu(b.Y));
            long cx = X.ToEmu(Math.Max(0, b.W)), cy = X.ToEmu(Math.Max(0, b.H));
            if (Table(i) is XElement tbl) ScaleTable(tbl, cx, cy);
            ext.Set("cx", cx).Set("cy", cy);
        }
    }

    static void ScaleTable(XElement tbl, long cx, long cy)
    {
        var cols = tbl.Element(N.A + "tblGrid").Elements(N.A + "gridCol").ToList();
        var rows = tbl.Elements(N.A + "tr").ToList();
        double sw = cols.Sum(c => c.Num("w")), sh = rows.Sum(r => r.Num("h"));
        if (sw > 0 && Math.Abs(sw - cx) > 20) foreach (var c in cols) c.Set("w", (long)Math.Round(c.Num("w") * cx / sw));
        if (sh > 0 && Math.Abs(sh - cy) > 20) foreach (var r in rows) r.Set("h", (long)Math.Round(r.Num("h") * cy / sh));
    }

    /// <summary>Maps coordinates inside a group to the group's parent.</summary>
    public static Matrix GroupMatrix(XElement grp, Ctx ctx)
    {
        var b = GetBox(grp, ctx);
        var x = Xfrm(grp, ctx);
        XElement co = x.El(N.A + "chOff"), ce = x.El(N.A + "chExt");
        double cw = ce.Px("cx", b.W), ch = ce.Px("cy", b.H);
        var m = Matrix.Identity;
        m.Translate(-co.Px("x", b.X), -co.Px("y", b.Y));
        m.Scale(cw > 0 ? b.W / cw : 1, ch > 0 ? b.H / ch : 1);
        if (b.FlipH || b.FlipV) m.ScaleAt(b.FlipH ? -1 : 1, b.FlipV ? -1 : 1, b.W / 2, b.H / 2);
        m.Append(b.Matrix);
        return m;
    }

    /// <summary>Maps the parent space of a shape to slide space.</summary>
    public static Matrix ParentMatrix(XElement e, Ctx ctx)
    {
        var m = Matrix.Identity;
        foreach (var g in e.Ancestors(N.P + "grpSp")) m.Append(GroupMatrix(g, ctx));
        return m;
    }

    public static Rect SlideBounds(XElement e, Ctx ctx) => Rect.Transform(GetBox(e, ctx).Bounds, ParentMatrix(e, ctx));

    /// <summary>Shrinks or grows a group frame so that it fits its children again.</summary>
    public static void RefitGroup(XElement grp, Ctx ctx)
    {
        var r = Rect.Empty;
        foreach (var c in Children(grp)) r.Union(GetBox(c, ctx).Bounds);
        if (r.IsEmpty) return;
        var m = GroupMatrix(grp, ctx);
        var b = GetBox(grp, ctx);
        var ct = m.Transform(new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
        var x = Xfrm(grp, ctx);
        double cw = x.El(N.A + "chExt").Px("cx"), ch = x.El(N.A + "chExt").Px("cy");
        b.W = r.Width * (cw > 0 ? b.W / cw : 1); b.H = r.Height * (ch > 0 ? b.H / ch : 1);
        b.X = ct.X - b.W / 2; b.Y = ct.Y - b.H / 2;
        SetBox(grp, b);
        SetChildFrame(grp, r);
    }

    public static void SetChildFrame(XElement grp, Rect r)
    {
        var x = grp.Element(N.P + "grpSpPr").Element(N.A + "xfrm");
        x.Element(N.A + "chOff")?.Remove(); x.Element(N.A + "chExt")?.Remove();
        x.Add(new XElement(N.A + "chOff", new XAttribute("x", X.ToEmu(r.X)), new XAttribute("y", X.ToEmu(r.Y))), new XElement(N.A + "chExt", new XAttribute("cx", X.ToEmu(r.Width)), new XAttribute("cy", X.ToEmu(r.Height))));
    }

    // ---- creation --------------------------------------------------------------

    /// <summary>Parses a fragment that uses the a:, p: and r: prefixes.</summary>
    public static XElement Frag(string xml)
    {
        int i = xml.IndexOfAny(new[] { ' ', '>', '/' }, 1);
        var e = XElement.Parse(xml.Insert(i, " " + Template.NsDecl), LoadOptions.PreserveWhitespace);
        e.Attributes().Where(a => a.IsNamespaceDeclaration && a.Name.LocalName is "a" or "r" or "p").Remove();
        return e;
    }

    public static string Esc(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    static string Xf(Box b) => $"<a:xfrm{(b.Rot != 0 ? $" rot=\"{(long)(b.Rot * 60000)}\"" : "")}{(b.FlipH ? " flipH=\"1\"" : "")}{(b.FlipV ? " flipV=\"1\"" : "")}><a:off x=\"{X.ToEmu(b.X)}\" y=\"{X.ToEmu(b.Y)}\"/><a:ext cx=\"{X.ToEmu(b.W)}\" cy=\"{X.ToEmu(b.H)}\"/></a:xfrm>";

    public static string Paras(string text) => string.Concat((text ?? "").Replace("\r", "").Split('\n').Select(l => l.Length == 0 ? "<a:p><a:endParaRPr lang=\"ja-JP\"/></a:p>" : $"<a:p><a:r><a:rPr lang=\"ja-JP\"/><a:t>{Esc(l)}</a:t></a:r></a:p>"));

    const string ShapeStyle = "<p:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"><a:shade val=\"50000\"/></a:schemeClr></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef><a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></p:style>";

    static string CenterBody(string text) => "<p:txBody><a:bodyPr rtlCol=\"0\" anchor=\"ctr\"/><a:lstStyle/>" + Paras(text).Replace("<a:p>", "<a:p><a:pPr algn=\"ctr\"/>") + "</p:txBody>";

    public static XElement NewShape(string prst, Box b, string name, string text = null) => Frag(
        $"<p:sp><p:nvSpPr><p:cNvPr id=\"0\" name=\"{Esc(name)}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>{Xf(b)}<a:prstGeom prst=\"{prst}\"><a:avLst/></a:prstGeom>{(prst is "arc" || prst.EndsWith("Bracket", StringComparison.Ordinal) || prst.EndsWith("Brace", StringComparison.Ordinal) || prst is "bracketPair" or "bracePair" ? "<a:noFill/>" : "")}</p:spPr>{ShapeStyle}{CenterBody(text)}</p:sp>");

    public static XElement NewFreeform(string pathXml, Box b, string name) => Frag(
        $"<p:sp><p:nvSpPr><p:cNvPr id=\"0\" name=\"{Esc(name)}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>{Xf(b)}<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/><a:pathLst>{pathXml}</a:pathLst></a:custGeom></p:spPr>{ShapeStyle}{CenterBody(null)}</p:sp>");

    public static XElement NewTextBox(Box b, string name, bool vertical = false, string text = null, bool wrap = true) => Frag(
        $"<p:sp><p:nvSpPr><p:cNvPr id=\"0\" name=\"{Esc(name)}\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr>{Xf(b)}<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:noFill/></p:spPr>"
        + $"<p:txBody><a:bodyPr {(vertical ? "vert=\"eaVert\" " : "")}wrap=\"{(wrap ? "square" : "none")}\" rtlCol=\"0\"><a:spAutoFit/></a:bodyPr><a:lstStyle/>{Paras(text)}</p:txBody></p:sp>");

    /// <summary>Presets that are lines. Only these may be a connector (cxnSp): PowerPoint refuses to open a file where a closed shape such as flowChartConnector is one.</summary>
    public static bool IsLinePreset(string prst) => prst == "line" || prst.StartsWith("straightConnector", StringComparison.Ordinal) || prst.StartsWith("bentConnector", StringComparison.Ordinal) || prst.StartsWith("curvedConnector", StringComparison.Ordinal);

    public static XElement NewConnector(string prst, Box b, string name, string tail = null, string head = null) => !IsLinePreset(prst) ? throw new ArgumentException("not a line: " + prst) : Frag(
        $"<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"0\" name=\"{Esc(name)}\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr>{Xf(b)}<a:prstGeom prst=\"{prst}\"><a:avLst/></a:prstGeom><a:ln w=\"19050\">{(head == null ? "" : $"<a:headEnd type=\"{head}\"/>")}{(tail == null ? "" : $"<a:tailEnd type=\"{tail}\"/>")}</a:ln></p:spPr>"
        + "<p:style><a:lnRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef><a:fontRef idx=\"minor\"><a:schemeClr val=\"tx1\"/></a:fontRef></p:style></p:cxnSp>");

    public static XElement NewPicture(string relId, Box b, string name, string nv = "", string click = "") => Frag(
        $"<p:pic><p:nvPicPr><p:cNvPr id=\"0\" name=\"{Esc(name)}\">{click}</p:cNvPr><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr>{nv}</p:nvPr></p:nvPicPr><p:blipFill><a:blip r:embed=\"{relId}\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr>{Xf(b)}<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>");

    public static XElement NewGroup(Box b, string name)
    {
        long x = X.ToEmu(b.X), y = X.ToEmu(b.Y), w = X.ToEmu(b.W), h = X.ToEmu(b.H);
        return Frag($"<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"0\" name=\"{Esc(name)}\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"{x}\" y=\"{y}\"/><a:ext cx=\"{w}\" cy=\"{h}\"/><a:chOff x=\"{x}\" y=\"{y}\"/><a:chExt cx=\"{w}\" cy=\"{h}\"/></a:xfrm></p:grpSpPr></p:grpSp>");
    }

    static string Frame(Box b, string name, string uri, string data) =>
        $"<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"0\" name=\"{Esc(name)}\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"{X.ToEmu(b.X)}\" y=\"{X.ToEmu(b.Y)}\"/><a:ext cx=\"{X.ToEmu(b.W)}\" cy=\"{X.ToEmu(b.H)}\"/></p:xfrm><a:graphic><a:graphicData uri=\"{uri}\">{data}</a:graphicData></a:graphic></p:graphicFrame>";

    public static XElement NewChart(string relId, Box b, string name) => Frag(Frame(b, name, N.C.NamespaceName, $"<c:chart xmlns:c=\"{N.C}\" r:id=\"{relId}\"/>"));

    public const string DefaultTableStyle = "{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}";

    public static XElement NewTable(int rows, int cols, Box b, string name, string style = DefaultTableStyle)
    {
        long cw = X.ToEmu(b.W / cols), rh = X.ToEmu(b.H / rows);
        string cell = "<a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"ja-JP\"/></a:p></a:txBody><a:tcPr/></a:tc>";
        return Frag(Frame(b, name, "http://schemas.openxmlformats.org/drawingml/2006/table",
            $"<a:tbl><a:tblPr firstRow=\"1\" bandRow=\"1\"><a:tableStyleId>{style}</a:tableStyleId></a:tblPr><a:tblGrid>{string.Concat(Enumerable.Repeat($"<a:gridCol w=\"{cw}\"/>", cols))}</a:tblGrid>"
            + string.Concat(Enumerable.Repeat($"<a:tr h=\"{rh}\">{string.Concat(Enumerable.Repeat(cell, cols))}</a:tr>", rows)) + "</a:tbl>"));
    }

    /// <summary>a:solidFill from a six digit hex value or a theme colour name.</summary>
    public static XElement Solid(string color, string mods = "")
    {
        var t = color.Length == 6 && color.All(Uri.IsHexDigit) ? "srgbClr" : "schemeClr";
        return Frag($"<a:solidFill><a:{t} val=\"{color}\">{mods}</a:{t}></a:solidFill>");
    }
}
