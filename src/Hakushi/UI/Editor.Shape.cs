namespace Hakushi;

/// <summary>Looks of shapes, pictures and tables.</summary>
sealed partial class Editor
{
    /// <summary>Selected shapes with groups resolved to their members.</summary>
    public List<XElement> Leaves() => (Editing && TextCell == null ? new List<XElement> { TextShape } : Sel).SelectMany(s => Shp.IsGroup(s) ? All(s).Where(x => !Shp.IsGroup(x)) : new[] { s }).ToList();

    public void Props(string name, Action<XElement, XElement> edit, string merge = null)
    {
        var l = Leaves().Where(s => Shp.SpPr(s) != null).ToList();
        if (l.Count == 0) return;
        last = () => Props(name, edit);
        Do(name, () => { foreach (var s in l) edit(s, Shp.SpPr(s)); }, merge);
    }

    bool OnCells => TextCell != null || One != null && Shp.Table(One) != null;

    public void Fill(XElement fill, string merge = null)
    {
        if (OnCells) { CellPr("塗りつぶし", p => X.SetFill(p, fill == null ? null : new XElement(fill), TcOrder)); return; }
        if (ChartOf(One) is Part cp) { Do("塗りつぶし", () => X.SetFill(cp.Root.Child(N.C + "spPr", new[] { "date1904", "roundedCorners", "AlternateContent", "style", "clrMapOvr", "protection", "chart", "spPr", "txPr", "externalData", "printSettings", "userShapes", "extLst" }), new XElement(fill), X.SpPrOrder)); return; }
        Props("図形の塗りつぶし", (s, p) => X.SetFill(p, fill == null ? null : new XElement(fill), X.SpPrOrder), merge);
    }

    public void PictureFill(byte[] data, string ext) => Do("図で塗りつぶし", () =>
    {
        var id = Deck.Pkg.Relate(Part, Deck.Pkg.AddMedia(data, ext), "image");
        foreach (var s in Leaves().Where(s => Shp.Kind(s) == "sp")) X.SetFill(Shp.SpPr(s), BlipFill(id), X.SpPrOrder);
    });

    public static XElement BlipFill(string id, bool tile = false) => Shp.Frag($"<a:blipFill dpi=\"0\" rotWithShape=\"1\"><a:blip r:embed=\"{id}\"/><a:srcRect/>{(tile ? "<a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\"/>" : "<a:stretch><a:fillRect/></a:stretch>")}</a:blipFill>");

    public void Line(string name, Action<XElement> edit, string merge = null) => Props(name, (s, p) => edit(p.Child(N.A + "ln", X.SpPrOrder)), merge);
    public void LineFill(XElement fill) { if (OnCells) { Borders("all", fill, null, null); return; } Line("枠線の色", l => X.SetFill(l, new XElement(fill), X.LnOrder)); }
    public void LineWidth(double pt) => Line("枠線の太さ", l => { l.Set("w", X.S((long)(pt * 12700))); });
    public void LineDash(string d) => Line("枠線の種類", l => Txt.SetChoice(l, new[] { "prstDash", "custDash" }, new XElement(N.A + "prstDash", new XAttribute("val", d)), X.LnOrder));
    public void LineCompound(string c) => Line("線の種類", l => l.Set("cmpd", c));
    public void LineCap(string c) => Line("線の先端", l => l.Set("cap", c));
    public void LineJoin(string j) => Line("線の結合", l => Txt.SetChoice(l, new[] { "round", "bevel", "miter" }, j == "miter" ? new XElement(N.A + j, new XAttribute("lim", "800000")) : new XElement(N.A + j), X.LnOrder));
    public void Arrow(bool head, string type, string w = null, string len = null) => Line("矢印", l => { var e = l.Child(N.A + (head ? "headEnd" : "tailEnd"), X.LnOrder); e.Set("type", type ?? e.Str("type") ?? "none"); if (w != null) e.Set("w", w).Set("len", len); });

    /// <summary>Adds, replaces or removes one effect. An empty list is kept because it switches theme effects off.</summary>
    public void Effect(string kind, XElement e, string merge = null) => Props("図形の効果", (s, p) =>
    {
        var l = p.Child(N.A + "effectLst", X.SpPrOrder);
        l.Element(N.A + kind)?.Remove();
        if (kind is "outerShdw" or "innerShdw") l.Elements().Where(x => x.Name.LocalName is "outerShdw" or "innerShdw" or "prstShdw").Remove();
        if (e != null) X.InsertOrdered(l, new XElement(e), X.EffOrder);
    }, merge);

    public void Bevel(string prst) => Props("面取り", (s, p) =>
    {
        p.Element(N.A + "sp3d")?.Remove();
        if (prst == null) { p.Element(N.A + "scene3d")?.Remove(); return; }
        if (p.Element(N.A + "scene3d") == null) X.InsertOrdered(p, Shp.Frag("<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>"), X.SpPrOrder);
        X.InsertOrdered(p, Shp.Frag($"<a:sp3d><a:bevelT w=\"139700\" h=\"88900\" prst=\"{prst}\"/></a:sp3d>"), X.SpPrOrder);
    });

    /// <summary>Quick style: theme colour with one of six looks.</summary>
    public void QuickStyle(string clr, int kind) => Do("図形のスタイル", () =>
    {
        foreach (var s in Leaves().Where(x => Shp.Kind(x) is "sp" or "cxnSp"))
        {
            var e = Shp.Inner(s);
            var p = Shp.SpPr(s);
            X.FillOf(p)?.Remove(); p.Element(N.A + "ln")?.Remove(); p.Element(N.A + "effectLst")?.Remove();
            string ln = kind switch { 0 => "2", 1 => "2", 2 => "2", _ => "0" }, fr = kind switch { 0 or 2 => "1", 1 or 3 => "1", 4 => "2", _ => "3" }, ef = kind switch { 4 => "2", 5 => "3", _ => "0" };
            string fill = kind switch { 0 => "<a:schemeClr val=\"lt1\"/>", 2 => $"<a:schemeClr val=\"{clr}\"><a:lumMod val=\"20000\"/><a:lumOff val=\"80000\"/></a:schemeClr>", _ => $"<a:schemeClr val=\"{clr}\"/>" };
            string line = kind == 1 ? $"<a:schemeClr val=\"{clr}\"><a:shade val=\"50000\"/></a:schemeClr>" : $"<a:schemeClr val=\"{clr}\"/>";
            bool cx = Shp.IsConnector(s);
            e.Element(N.P + "style")?.Remove();
            var st = Shp.Frag($"<p:style><a:lnRef idx=\"{(cx ? Math.Min(3, kind / 2 + 1).ToString(X.Inv) : ln)}\">{(cx ? $"<a:schemeClr val=\"{clr}\"/>" : line)}</a:lnRef><a:fillRef idx=\"{(cx ? "0" : fr)}\">{fill}</a:fillRef><a:effectRef idx=\"{ef}\"><a:schemeClr val=\"{clr}\"/></a:effectRef><a:fontRef idx=\"minor\"><a:schemeClr val=\"{(kind is 0 or 2 || cx ? "dk1" : "lt1")}\"/></a:fontRef></p:style>");
            p.AddAfterSelf(st);
        }
    });

    public void ChangeShape(string prst) => Props("図形の変更", (s, p) =>
    {
        p.Elements().Where(x => x.Name.LocalName is "prstGeom" or "custGeom").Remove();
        X.InsertOrdered(p, new XElement(N.A + "prstGeom", new XAttribute("prst", prst), new XElement(N.A + "avLst")), X.SpPrOrder);
        AfterText(s);
    });

    public void Alt(string text, bool? decorative = null) => Do("代替テキスト", () =>
    {
        const string uri = "{C183D7F6-B498-43B3-948B-1728B52AA6E4}";
        XNamespace adec = "http://schemas.microsoft.com/office/drawing/2017/decorative";
        foreach (var s in Sel)
        {
            Shp.SetNv(s, "descr", string.IsNullOrEmpty(text) ? null : text);
            if (decorative == null) continue;
            var nv = Shp.NvPr(s);
            nv.Element(N.A + "extLst")?.Elements().Where(x => x.Str("uri") == uri).Remove();
            if (decorative == true) nv.Child(N.A + "extLst", new[] { "hlinkClick", "hlinkHover", "extLst" }).Add(new XElement(N.A + "ext", new XAttribute("uri", uri), new XElement(adec + "decorative", new XAttribute(XNamespace.Xmlns + "adec", adec.NamespaceName), new XAttribute("val", "1"))));
            else if (nv.Element(N.A + "extLst")?.HasElements == false) nv.Element(N.A + "extLst").Remove();
        }
    });

    public static bool Decorative(XElement s) => Shp.NvPr(s)?.Descendants().Any(d => d.Name.LocalName == "decorative" && d.Bool("val")) == true;
    public void Rename(XElement s, string name) => Do("名前の変更", () => Shp.SetNv(s, "name", name));
    public void Hide(IEnumerable<XElement> l, bool v) { var a = l.ToList(); Do(v ? "非表示" : "表示", () => { foreach (var s in a) Shp.SetNv(s, "hidden", v ? "1" : null); }); }

    // ---- format painter -------------------------------------------------------------------

    sealed class Look { public XElement SpPr, Style, RPr, PPr; }
    Look picked;
    public bool HasLook => picked != null;

    public void PickFormat()
    {
        var t = Targets().FirstOrDefault();
        picked = new Look();
        if (t.Body != null)
        {
            picked.RPr = Txt.RPrAt(t.Body, Math.Max(0, t.Start) + (t.Start < 0 || t.Len > 0 ? 1 : 0));
            picked.PPr = Txt.ParasIn(t.Body, Math.Max(0, t.Start), 0).FirstOrDefault().El(N.A + "pPr");
            if (picked.PPr != null) picked.PPr = new XElement(picked.PPr);
        }
        if (!Editing && One != null && Shp.SpPr(One) != null) { picked.SpPr = new XElement(Shp.SpPr(One)); if (Shp.Inner(One).Element(N.P + "style") is XElement st) picked.Style = new XElement(st); }
    }

    public void ApplyFormat()
    {
        if (picked == null) return;
        var ts = Targets();
        Do("書式の貼り付け", () =>
        {
            if (!Editing && picked.SpPr != null)
                foreach (var s in Leaves().Where(x => Shp.SpPr(x) != null))
                {
                    var p = Shp.SpPr(s);
                    foreach (var n in X.Fills.Concat(new[] { "ln", "effectLst", "scene3d", "sp3d" }))
                    {
                        p.Element(N.A + n)?.Remove();
                        if (picked.SpPr.Element(N.A + n) is XElement v && !(n == "blipFill")) X.InsertOrdered(p, new XElement(v), X.SpPrOrder);
                    }
                    if (picked.Style != null && Shp.Kind(s) is "sp" or "cxnSp" && picked.Style != null) { Shp.Inner(s).Element(N.P + "style")?.Remove(); p.AddAfterSelf(new XElement(picked.Style)); }
                }
            foreach (var t in ts)
            {
                int a = t.Start, n = t.Len;
                if (a >= 0 && n == 0) { a = WordStart(t.Body, t.Start); n = WordEnd(t.Body, t.Start) - a; }
                if (picked.RPr != null) Txt.FormatRuns(t.Body, a, n, e => { var k = e.Element(N.A + "hlinkClick"); e.RemoveAttributes(); e.RemoveNodes(); foreach (var x in picked.RPr.Attributes()) e.SetAttributeValue(x.Name, x.Value); e.Add(picked.RPr.Elements().Where(x => x.Name.LocalName != "hlinkClick").Select(x => new XElement(x))); if (k != null) X.InsertOrdered(e, k, X.RPrOrder); });
                if (picked.PPr != null) Txt.FormatParas(t.Body, Math.Max(0, a), a < 0 ? int.MaxValue / 2 : n, e => { var l = e.Str("lvl"); e.RemoveAttributes(); e.RemoveNodes(); foreach (var x in picked.PPr.Attributes()) e.SetAttributeValue(x.Name, x.Value); e.Add(picked.PPr.Elements().Select(x => new XElement(x))); e.Set("lvl", l); });
            }
            After(ts);
        });
    }

    // ---- merge shapes and freeforms -------------------------------------------------------------

    public Geometry SlideGeometry(XElement s)
    {
        var v = new Renderer(Deck, Part, new RenderOptions { Edit = true }).Shape(s);
        Geometry g = v.Outline;
        // the outline of text takes part like any other form
        if (!v.Filled && v.Text != null && Txt.Plain(Shp.TxBody(s)).Length > 0 && v.TextVisual != null) g = Outline(v.TextVisual);
        var m = v.Local; m.Append(Shp.ParentMatrix(s, Ctx));
        return new GeometryGroup { FillRule = FillRule.Nonzero, Children = { g }, Transform = new MatrixTransform(m) };
    }

    static Geometry Outline(DrawingVisual v)
    {
        var res = new GeometryGroup { FillRule = FillRule.Nonzero };
        void Walk(Drawing d, Matrix m)
        {
            if (d is DrawingGroup g) { if (g.Transform != null) m = Matrix.Multiply(g.Transform.Value, m); foreach (var c in g.Children) Walk(c, m); }
            else if (d is GlyphRunDrawing r) { var o = r.GlyphRun.BuildGeometry().Clone(); o.Transform = new MatrixTransform(Matrix.Multiply(o.Transform?.Value ?? Matrix.Identity, m)); res.Children.Add(o); }
            else if (d is GeometryDrawing q && q.Brush != null) { var o = q.Geometry.Clone(); o.Transform = new MatrixTransform(Matrix.Multiply(o.Transform?.Value ?? Matrix.Identity, m)); res.Children.Add(o); }
        }
        if (v.Drawing != null) Walk(v.Drawing, Matrix.Identity);
        return res;
    }

    public void MergeShapes(string how)
    {
        var l = Sel.Where(s => Shp.Kind(s) is "sp" or "pic").ToList();
        if (l.Count < 2) { Say("結合する図形を 2 つ以上選んでください"); return; }
        var gs = l.Select(SlideGeometry).ToList();
        Geometry Op(Geometry a, Geometry b, GeometryCombineMode m) => Geometry.Combine(a, b, m, null, .05, ToleranceType.Absolute);
        var parts = new List<Geometry>();
        switch (how)
        {
            case "union": parts.Add(gs.Skip(1).Aggregate(gs[0], (a, b) => Op(a, b, GeometryCombineMode.Union))); break;
            case "combine": parts.Add(gs.Skip(1).Aggregate(gs[0], (a, b) => Op(a, b, GeometryCombineMode.Xor))); break;
            case "intersect": parts.Add(gs.Skip(1).Aggregate(gs[0], (a, b) => Op(a, b, GeometryCombineMode.Intersect))); break;
            case "subtract": parts.Add(gs.Skip(1).Aggregate(gs[0], (a, b) => Op(a, b, GeometryCombineMode.Exclude))); break;
            default:
                parts.Add(gs[0]);
                foreach (var g in gs.Skip(1))
                {
                    var next = new List<Geometry>();
                    Geometry rest = g;
                    foreach (var p in parts) { next.Add(Op(p, g, GeometryCombineMode.Intersect)); next.Add(Op(p, g, GeometryCombineMode.Exclude)); rest = Op(rest, p, GeometryCombineMode.Exclude); }
                    next.Add(rest);
                    parts = next.Where(x => x.GetArea() > .5).ToList();
                }
                break;
        }
        parts = parts.Where(p => p.GetArea() > .5).ToList();
        if (parts.Count == 0) { Say("重なる部分がありません"); return; }
        Do("図形の結合", () =>
        {
            var first = l[0];
            var made = new List<XElement>();
            foreach (var p in parts)
            {
                var r = p.Bounds;
                var e = Freeform(p, r, "フリーフォーム");
                CopyLook(first, e, r);
                Put(e); made.Add(e);
            }
            foreach (var s in l) s.Remove();
            Sel.Clear(); Sel.AddRange(made);
            CleanTiming();
        });
    }

    void CopyLook(XElement from, XElement to, Rect r)
    {
        var p = Shp.SpPr(to);
        foreach (var n in X.Fills.Concat(new[] { "ln", "effectLst" })) if (Shp.SpPr(from).Element(N.A + n) is XElement v) { p.Element(N.A + n)?.Remove(); X.InsertOrdered(p, new XElement(v), X.SpPrOrder); }
        if (Shp.Inner(from).Element(N.P + "style") is XElement st) { Shp.Inner(to).Element(N.P + "style")?.Remove(); p.AddAfterSelf(new XElement(st)); }
        if (Shp.Kind(from) != "pic") return;
        // a picture becomes the fill, placed so that the image stays where it was
        var b = Shp.GetBox(from, Ctx);
        var bf = new XElement(N.A + "blipFill", Shp.Inner(from).Element(N.P + "blipFill").Elements().Select(x => new XElement(x)));
        bf.Element(N.A + "stretch")?.Remove();
        string Pct(double v) => X.S((long)Math.Round(v * 1e5));
        bf.Add(new XElement(N.A + "stretch", new XElement(N.A + "fillRect", new XAttribute("l", Pct((b.X - r.X) / r.Width)), new XAttribute("t", Pct((b.Y - r.Y) / r.Height)), new XAttribute("r", Pct((r.Right - b.X - b.W) / r.Width)), new XAttribute("b", Pct((r.Bottom - b.Y - b.H) / r.Height)))));
        X.SetFill(p, bf, X.SpPrOrder);
        X.SetFill(p.Child(N.A + "ln", X.SpPrOrder), new XElement(N.A + "noFill"), X.LnOrder);
    }

    /// <summary>New freeform from a geometry in slide coordinates.</summary>
    public static XElement Freeform(Geometry g, Rect r, string name)
    {
        var c = new GeometryGroup { FillRule = FillRule.Nonzero, Children = { g }, Transform = new TranslateTransform(-r.X, -r.Y) };
        return Shp.NewFreeform(CustomGeo.ToPath(c, Math.Max(.1, r.Width), Math.Max(.1, r.Height)), new Box(r.X, r.Y, Math.Max(.1, r.Width), Math.Max(.1, r.Height)), name);
    }

    /// <summary>Replaces the outline of a shape by a path given in slide coordinates.</summary>
    public void SetOutline(XElement s, PathGeometry g)
    {
        var r = g.Bounds;
        if (r.IsEmpty) return;
        var b = Shp.GetBox(s, Ctx);
        var n = Freeform(g, r, "");
        var p = Shp.SpPr(s);
        p.Elements().Where(x => x.Name.LocalName is "prstGeom" or "custGeom").Remove();
        X.InsertOrdered(p, new XElement(Shp.SpPr(n).Element(N.A + "custGeom")), X.SpPrOrder);
        Shp.SetBox(s, new Box(r.X, r.Y, r.Width, r.Height));
        _ = b;
    }

    // ---- pictures ----------------------------------------------------------------------------------

    XElement Blip(XElement s) => Shp.Inner(s).Descendants(N.A + "blip").FirstOrDefault();

    /// <summary>Colour corrections are stored as blip effects (lum, grayscl, biLevel, duotone, alphaModFix).</summary>
    public void BlipEffect(string name, string[] remove, XElement add) => Do(name, () =>
    {
        foreach (var s in Leaves()) if (Blip(s) is XElement b) { foreach (var r in remove) b.Elements(N.A + r).Remove(); if (add != null) b.AddFirst(new XElement(add)); }
    });

    public void Lum(int bright, int contrast) => BlipEffect("明るさとコントラスト", new[] { "lum" }, bright == 0 && contrast == 0 ? null : new XElement(N.A + "lum", new XAttribute("bright", bright * 1000), new XAttribute("contrast", contrast * 1000)));
    public void PictureAlpha(double a) => BlipEffect("透明度", new[] { "alphaModFix" }, a >= 1 ? null : new XElement(N.A + "alphaModFix", new XAttribute("amt", (int)(a * 1e5))));

    public void Recolor(string how, string clr = null) => BlipEffect("色の変更", new[] { "grayscl", "biLevel", "duotone" }, how switch
    {
        "gray" => new XElement(N.A + "grayscl"),
        "bw" => new XElement(N.A + "biLevel", new XAttribute("thresh", "50000")),
        "duo" => Shp.Frag($"<a:duotone><a:prstClr val=\"black\"/><a:schemeClr val=\"{clr}\"><a:tint val=\"45000\"/><a:satMod val=\"400000\"/></a:schemeClr></a:duotone>"),
        _ => null,
    });

    /// <summary>Replaces the pixels of the selected picture, e.g. for effects, background removal or compression.</summary>
    public void EditPixels(string name, Func<System.Windows.Media.Imaging.BitmapSource, System.Windows.Media.Imaging.BitmapSource> f)
    {
        if (One == null || Blip(One) is not XElement b) return;
        var src = ImageStore.FromBytes(Deck.Pkg.Target(Part, b.Str(N.R + "embed")).Bytes);
        var png = Imaging.Png(f(src));
        Do(name, () => { DropSvg(b); b.SetAttributeValue(N.R + "embed", Deck.Pkg.Relate(Part, Deck.Pkg.AddMedia(png, "png"), "image")); });
    }

    static void DropSvg(XElement blip) => blip.Element(N.A + "extLst")?.Remove();

    public void ReplacePicture(byte[] data, string ext)
    {
        var img = ImageStore.FromBytes(data);
        Do("図の変更", () =>
        {
            foreach (var s in Sel.Where(x => Blip(x) != null))
            {
                DropSvg(Blip(s));
                Blip(s).SetAttributeValue(N.R + "embed", Deck.Pkg.Relate(Part, Deck.Pkg.AddMedia(data, ext), "image"));
                Shp.Inner(s).Descendants(N.A + "srcRect").Remove();
                var b = Shp.GetBox(s, Ctx);
                double h = b.W * img.Height / img.Width; b.Y += (b.H - h) / 2; b.H = h;
                Shp.SetBox(s, b);
            }
        });
    }

    public void ResetPicture(bool size) => Do("図のリセット", () =>
    {
        foreach (var s in Sel.Where(x => Blip(x) != null))
        {
            Blip(s).Elements().Where(x => x.Name.LocalName != "extLst").Remove();
            var p = Shp.SpPr(s);
            p.Elements().Where(x => x.Name.LocalName is "ln" or "effectLst" or "scene3d" or "sp3d").Remove();
            if (p.Element(N.A + "prstGeom") is XElement g) g.Set("prst", "rect");
            if (!size) continue;
            Shp.Inner(s).Descendants(N.A + "srcRect").Remove();
            var img = ImageStore.FromBytes(Deck.Pkg.Target(Part, Blip(s).Str(N.R + "embed")).Bytes);
            var b = Shp.GetBox(s, Ctx); b.W = img.Width; b.H = img.Height; b.Rot = 0;
            Shp.SetBox(s, b);
        }
    });

    /// <summary>Crop as fractions of the image (l, t, r, b).</summary>
    public static double[] GetCrop(XElement s) { var r = Shp.Inner(s).Descendants(N.A + "srcRect").FirstOrDefault(); return new[] { r.Num("l") / 1e5, r.Num("t") / 1e5, r.Num("r") / 1e5, r.Num("b") / 1e5 }; }

    public static void SetCrop(XElement s, double[] c)
    {
        var f = Shp.Inner(s).Element(N.P + "blipFill");
        f.Element(N.A + "srcRect")?.Remove();
        if (c.All(v => Math.Abs(v) < 1e-5)) return;
        f.Element(N.A + "blip").AddAfterSelf(new XElement(N.A + "srcRect", new XAttribute("l", (int)(c[0] * 1e5)), new XAttribute("t", (int)(c[1] * 1e5)), new XAttribute("r", (int)(c[2] * 1e5)), new XAttribute("b", (int)(c[3] * 1e5))));
    }

    /// <summary>Crops to an aspect ratio (w/h) around the middle.</summary>
    public void CropAspect(double ratio) => Do("トリミング", () =>
    {
        foreach (var s in Sel.Where(Shp.IsPicture))
        {
            var b = Shp.GetBox(s, Ctx);
            var c = GetCrop(s);
            double fw = b.W / (1 - c[0] - c[2]), fh = b.H / (1 - c[1] - c[3]);
            if (b.W / b.H > ratio) { double w = b.H * ratio, d = (b.W - w) / 2; c[0] += d / fw; c[2] += d / fw; b.X += d; b.W = w; }
            else { double h = b.W / ratio, d = (b.H - h) / 2; c[1] += d / fh; c[3] += d / fh; b.Y += d; b.H = h; }
            SetCrop(s, c); Shp.SetBox(s, b);
        }
    });

    public int CompressPictures(double dpi, bool dropCrop)
    {
        int n = 0;
        Do("図の圧縮", () =>
        {
            foreach (var p in Slides)
            {
                var ctx = new Ctx(Deck, p);
                foreach (var s in All(Shp.Tree(p)).Where(Shp.IsPicture).ToList())
                {
                    var blip = Blip(s);
                    var part = Deck.Pkg.Target(p, blip.Str(N.R + "embed"));
                    if (part == null || !(part.Name.EndsWith("png", StringComparison.OrdinalIgnoreCase) || part.Name.EndsWith("jpg", StringComparison.OrdinalIgnoreCase) || part.Name.EndsWith("jpeg", StringComparison.OrdinalIgnoreCase))) continue;
                    var img = ImageStore.FromBytes(part.Bytes);
                    var b = Shp.SlideBounds(s, ctx);
                    var c = GetCrop(s);
                    System.Windows.Media.Imaging.BitmapSource o = img;
                    if (dropCrop && c.All(v => v >= 0) && c.Any(v => v > 0)) { int x = (int)(img.PixelWidth * c[0]), y = (int)(img.PixelHeight * c[1]); o = new System.Windows.Media.Imaging.CroppedBitmap(img, new Int32Rect(x, y, Math.Max(1, (int)(img.PixelWidth * (1 - c[2])) - x), Math.Max(1, (int)(img.PixelHeight * (1 - c[3])) - y))); }
                    double vis = o == img ? 1 - c[0] - c[2] : 1, k = Math.Min(1, b.Width / vis / 96 * dpi / o.PixelWidth);
                    if (k > .95 && o == img) continue;
                    if (k < 1) o = new System.Windows.Media.Imaging.TransformedBitmap(o, new ScaleTransform(k, k));
                    bool png = part.Name.EndsWith("png", StringComparison.OrdinalIgnoreCase);
                    var data = png ? Imaging.Png(o) : Imaging.Jpeg(o, 85);
                    if (data.Length >= part.Bytes.Length) continue;
                    if (o != img && dropCrop) SetCrop(s, new double[4]);
                    DropSvg(blip);
                    blip.SetAttributeValue(N.R + "embed", Deck.Pkg.Relate(p, Deck.Pkg.AddMedia(data, png ? "png" : "jpg"), "image"));
                    n++;
                }
            }
        });
        return n;
    }

    // ---- tables --------------------------------------------------------------------------------------

    public static readonly string[] TcOrder = { "lnL", "lnR", "lnT", "lnB", "lnTlToBr", "lnBlToTr", "cell3D", "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill", "headers", "extLst" };

    public XElement Tbl => One == null ? null : Shp.Table(One);

    /// <summary>Rows and columns a table command applies to.</summary>
    public int[] Range()
    {
        if (Cells != null) return Cells;
        if (TextCell != null) { Where(TextCell, out var r, out var c); return new[] { r, c, r + TextCell.Int("rowSpan", 1) - 1, c + TextCell.Int("gridSpan", 1) - 1 }; }
        return new[] { 0, 0, TableView.Rows(Tbl).Count - 1, Tbl.Element(N.A + "tblGrid").Elements().Count() - 1 };
    }

    public List<XElement> CellList()
    {
        var a = Range();
        var res = new List<XElement>();
        for (int r = a[0]; r <= a[2]; r++) for (int c = a[1]; c <= a[3]; c++) if (TableView.CellAt(Tbl, r, c) is XElement t && !t.Bool("hMerge") && !t.Bool("vMerge")) res.Add(t);
        return res;
    }

    void EachCell(Action<XElement> a) { foreach (var c in CellList()) a(c); }

    static XElement TcPr(XElement tc) { var p = tc.Element(N.A + "tcPr"); if (p == null) { p = new XElement(N.A + "tcPr"); tc.Element(N.A + "txBody").AddAfterSelf(p); } return p; }

    public void CellPr(string name, Action<XElement> edit) { if (Tbl != null) Do(name, () => { EachCell(c => edit(TcPr(c))); AfterText(One); }); }

    public void TableDo(string name, Action<XElement, int[]> a)
    {
        if (Tbl == null) return;
        var r = Range();
        bool was = Editing;
        Do(name, () =>
        {
            a(Tbl, r);
            if (TableView.Rows(Tbl).Count == 0 || !Tbl.Element(N.A + "tblGrid").HasElements) { var s = One; TextShape = TextCell = null; Cells = null; Sel.Clear(); s.Remove(); return; }
            if (was && TextCell?.Document == null) { TextShape = TextCell = null; }
            int rows = TableView.Rows(Tbl).Count, cols = Tbl.Element(N.A + "tblGrid").Elements().Count();
            if (Cells != null && (Cells[2] >= rows || Cells[3] >= cols)) Cells = null;
            AfterText(One);
        });
        View.SyncText();
    }

    public void InsertRow(bool below) => TableDo("行の挿入", (t, r) => { int n = r[2] - r[0] + 1; for (int i = 0; i < n; i++) TableView.InsertRow(t, below ? r[2] + 1 : r[0]); });
    public void InsertCol(bool right) => TableDo("列の挿入", (t, r) => { int n = r[3] - r[1] + 1; for (int i = 0; i < n; i++) TableView.InsertCol(t, right ? r[3] + 1 : r[1]); });
    public void DeleteRow() => TableDo("行の削除", (t, r) => TableView.DeleteRows(t, r[0], r[2]));
    public void DeleteCol() => TableDo("列の削除", (t, r) => TableView.DeleteCols(t, r[1], r[3]));
    public void MergeCells() => TableDo("セルの結合", (t, r) => { if (r[0] != r[2] || r[1] != r[3]) { TableView.Merge(t, r[0], r[1], r[2], r[3]); if (Cells != null) Cells = new[] { r[0], r[1], r[2], r[3] }; } });

    public void SplitCell(int cols, int rows) => TableDo("セルの分割", (t, r) =>
    {
        TableView.Split(t, r[0], r[1]);
        if (cols > 1 && r[1] == r[3])
        {
            var g = t.Element(N.A + "tblGrid").Elements(N.A + "gridCol").ElementAt(r[1]);
            double w = g.Num("w") / cols;
            for (int i = 1; i < cols; i++) TableView.InsertCol(t, r[1] + 1);
            foreach (var x in t.Element(N.A + "tblGrid").Elements().Skip(r[1]).Take(cols)) x.Set("w", (long)w);
            for (int i = 0; i < TableView.Rows(t).Count; i++) if (i != r[0] && !TableView.CellAt(t, i, r[1]).Bool("vMerge")) TableView.Merge(t, i, r[1], i, r[1] + cols - 1);
        }
        if (rows > 1 && r[0] == r[2])
        {
            var tr = TableView.Rows(t)[r[0]];
            double h = tr.Num("h") / rows;
            for (int i = 1; i < rows; i++) TableView.InsertRow(t, r[0] + 1);
            foreach (var x in TableView.Rows(t).Skip(r[0]).Take(rows)) x.Set("h", (long)h);
            for (int j = 0; j < t.Element(N.A + "tblGrid").Elements().Count(); j++) if ((j < r[1] || j >= r[1] + cols) && !TableView.CellAt(t, r[0], j).Bool("hMerge")) TableView.Merge(t, r[0], j, r[0] + rows - 1, j);
        }
        Cells = null;
    });

    public void Distribute(bool rows) => TableDo(rows ? "行の高さを揃える" : "列の幅を揃える", (t, r) =>
    {
        var l = rows ? TableView.Rows(t).Skip(r[0]).Take(r[2] - r[0] + 1).ToList() : t.Element(N.A + "tblGrid").Elements().Skip(r[1]).Take(r[3] - r[1] + 1).ToList();
        var a = rows ? "h" : "w";
        long v = (long)l.Average(x => x.Num(a));
        foreach (var x in l) x.Set(a, v);
    });

    public void CellSize(double? w, double? h) => TableDo("セルのサイズ", (t, r) =>
    {
        if (w != null) foreach (var x in t.Element(N.A + "tblGrid").Elements().Skip(r[1]).Take(r[3] - r[1] + 1)) x.Set("w", X.ToEmu(w.Value));
        if (h != null) foreach (var x in TableView.Rows(t).Skip(r[0]).Take(r[2] - r[0] + 1)) x.Set("h", X.ToEmu(h.Value));
    });

    public void TableStyle(string id) => TableDo("表のスタイル", (t, _) =>
    {
        TableStyles.Ensure(Deck, id);
        var pr = t.Element(N.A + "tblPr");
        pr.Element(N.A + "tableStyleId")?.Remove();
        pr.Add(new XElement(N.A + "tableStyleId", id));
        foreach (var p in t.Descendants(N.A + "tcPr")) { X.FillOf(p)?.Remove(); p.Elements().Where(x => x.Name.LocalName.StartsWith("ln", StringComparison.Ordinal)).Remove(); }
    });

    public void TableOption(string attr, bool v) => TableDo("表スタイルのオプション", (t, _) => t.Element(N.A + "tblPr").Set(attr, v ? "1" : null));

    /// <summary>where: all, none, out, in, top, bottom, left, right, inH, inV, diagD, diagU.</summary>
    public void Borders(string where, XElement fill, double? pt, string dash) => TableDo("罫線", (t, r) =>
    {
        fill ??= Shp.Solid("tx1");
        XElement Ln(string n) => where == "none" ? new XElement(N.A + n, new XAttribute("w", "12700"), new XElement(N.A + "noFill")) : new XElement(N.A + n, new XAttribute("w", (int)((pt ?? 1) * 12700)), new XAttribute("cap", "flat"), new XAttribute("cmpd", "sng"), new XAttribute("algn", "ctr"), new XElement(fill), new XElement(N.A + "prstDash", new XAttribute("val", dash ?? "solid")));
        void Put(int row, int col, string n) { if (TableView.CellAt(t, row, col) is XElement c) { var p = TcPr(c); p.Element(N.A + n)?.Remove(); X.InsertOrdered(p, Ln(n), TcOrder); } }
        bool all = where is "all" or "none", outer = all || where == "out", inner = all || where == "in";
        for (int i = r[0]; i <= r[2]; i++)
            for (int j = r[1]; j <= r[3]; j++)
            {
                // a border belongs to both neighbours, otherwise the other one wins
                if (i == r[0] ? outer || where == "top" : inner || where == "inH") { Put(i, j, "lnT"); Put(i - 1, j, "lnB"); }
                if (i == r[2] ? outer || where == "bottom" : inner || where == "inH") { Put(i, j, "lnB"); Put(i + 1, j, "lnT"); }
                if (j == r[1] ? outer || where == "left" : inner || where == "inV") { Put(i, j, "lnL"); Put(i, j - 1, "lnR"); }
                if (j == r[3] ? outer || where == "right" : inner || where == "inV") { Put(i, j, "lnR"); Put(i, j + 1, "lnL"); }
                if (where == "diagD" || where == "none") Put(i, j, "lnTlToBr");
                if (where == "diagU" || where == "none") Put(i, j, "lnBlToTr");
            }
    });

    public void CellMargin(double l, double t, double r, double b) => CellPr("セルの余白", p => p.Set("marL", X.S(X.ToEmu(l))).Set("marT", X.S(X.ToEmu(t))).Set("marR", X.S(X.ToEmu(r))).Set("marB", X.S(X.ToEmu(b))));
}
