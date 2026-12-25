namespace Hakushi;

sealed class Section { public string Name, Id; public List<string> SlideIds = new(); }

/// <summary>Presentation level operations on top of the package.</summary>
sealed partial class Deck
{
    public readonly Package Pkg;
    public readonly Part Pres;
    public string Path;

    public Deck(Package pkg)
    {
        Pkg = pkg;
        Pres = pkg.TargetOfType(null, "officeDocument");
        if (Pres == null || Pres.Root.Name != N.P + "presentation") throw new InvalidDataException("プレゼンテーションファイルではありません。");
        Pkg.ClearHistory();
    }

    public static Deck New(ThemeDef theme = null)
    {
        var d = new Deck(Template.Blank(theme));
        if (!string.IsNullOrEmpty(theme?.Decor)) d.ApplyTheme(d.Masters[0], theme);
        d.AddSlide(0, d.LayoutByType("title"));
        d.Pkg.ClearHistory();
        return d;
    }

    public static Deck Open(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        if (data.Length > 8 && data[0] == 0xD0 && data[1] == 0xCF) throw new InvalidDataException("古い形式 (.ppt) またはパスワード付きのファイルは開けません。作成したアプリで .pptx に変換してください。");
        using var ms = new MemoryStream(data, false);
        return new Deck(Package.Load(ms)) { Path = path };
    }

    /// <summary>Writes to a temporary file first so a failure never destroys the original.</summary>
    public void SaveTo(string path, bool copy = false)
    {
        TouchProps();
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        var old = Pres.ContentType;
        bool macro = old.Contains("macroEnabled") && ext is ".pptm" or ".ppsm" or ".potm";
        XElement vba = null;
        if (!macro)
        {
            Pres.ContentType = N.Pml + (ext switch { ".ppsx" => "slideshow", ".potx" => "template", _ => "presentation" }) + ".main+xml";
            vba = Pkg.Rels(Pres).FirstOrDefault(r => Package.IsType(r, "vbaProject"));
            if (vba != null) { Pkg.Suspended = true; vba.Remove(); Pkg.Suspended = false; }
        }
        try
        {
            var tmp = path + ".tmp";
            using (var fs = File.Create(tmp)) Pkg.Save(fs);
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
        finally
        {
            if (copy)
            {
                Pres.ContentType = old;
                if (vba != null) { Pkg.Suspended = true; Pkg.RelsRoot(Pres.Name).Add(vba); Pkg.Suspended = false; }
            }
        }
        if (copy) return;
        Path = path;
        Pkg.MarkSaved();
    }

    void TouchProps()
    {
        XNamespace dct = "http://purl.org/dc/terms/";
        var m = CoreProps?.Element(dct + "modified");
        if (m == null) return;
        Pkg.Suspended = true;
        m.Value = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", X.Inv);
        Pkg.Suspended = false;
    }

    public XElement CoreProps => Pkg.TargetOfType(null, "core-properties")?.Root;

    public Size Size
    {
        get { var s = Pres.Root.Element(N.P + "sldSz"); return new Size(s.Px("cx", 1280), s.Px("cy", 720)); }
    }

    // ---- slides ----------------------------------------------------------------

    XElement IdList
    {
        get
        {
            var l = Pres.Root.Element(N.P + "sldIdLst");
            if (l == null) { l = new XElement(N.P + "sldIdLst"); X.InsertOrdered(Pres.Root, l, X.PresOrder); }
            return l;
        }
    }

    public List<Part> Slides
    {
        get
        {
            var l = new List<Part>();
            foreach (var e in IdList.Elements(N.P + "sldId")) if (Pkg.Target(Pres, e.Str(N.R + "id")) is Part p) l.Add(p);
            return l;
        }
    }

    public XElement IdOf(Part slide) => IdList.Elements(N.P + "sldId").FirstOrDefault(e => Pkg.Target(Pres, e.Str(N.R + "id")) == slide);
    public string SlideId(Part slide) => IdOf(slide).Str("id");
    public Part SlideById(string id) => Pkg.Target(Pres, IdList.Elements(N.P + "sldId").FirstOrDefault(e => e.Str("id") == id).Str(N.R + "id"));

    public List<Part> Masters => Pres.Root.Element(N.P + "sldMasterIdLst")?.Elements().Select(e => Pkg.Target(Pres, e.Str(N.R + "id"))).Where(p => p != null).ToList() ?? new List<Part>();
    public List<Part> LayoutsOf(Part master) => master.Root.Element(N.P + "sldLayoutIdLst")?.Elements().Select(e => Pkg.Target(master, e.Str(N.R + "id"))).Where(p => p != null).ToList() ?? new List<Part>();
    public Part LayoutOf(Part slide) => Pkg.TargetOfType(slide, "slideLayout");
    public Part MasterOf(Part p) => p.Root.Name.LocalName switch { "sldMaster" => p, "sldLayout" => Pkg.TargetOfType(p, "slideMaster"), _ => Pkg.TargetOfType(LayoutOf(p), "slideMaster") };
    public static string LayoutName(Part layout) => layout.Root.Element(N.P + "cSld").Str("name") ?? "レイアウト";
    public Part LayoutByType(string type) => Masters.SelectMany(LayoutsOf).FirstOrDefault(l => l.Root.Str("type") == type) ?? Masters.SelectMany(LayoutsOf).FirstOrDefault();

    void InsertId(int index, Part slide)
    {
        long id = Math.Max(255, IdList.Elements().Select(e => (long)e.Num("id")).DefaultIfEmpty(255).Max()) + 1;
        var e = new XElement(N.P + "sldId", new XAttribute("id", id), new XAttribute(N.R + "id", Pkg.Relate(Pres, slide, "slide")));
        var list = IdList.Elements(N.P + "sldId").ToList();
        if (index >= list.Count) IdList.Add(e); else list[index].AddBeforeSelf(e);
        var secs = SectionRoot;
        if (secs == null) return;
        // join the section of the preceding slide
        var prev = index > 0 && index - 1 < list.Count ? list[index - 1].Str("id") : null;
        var entry = prev == null ? null : secs.Descendants(N.P14 + "sldId").FirstOrDefault(x => x.Str("id") == prev);
        var n = new XElement(N.P14 + "sldId", new XAttribute("id", id));
        if (entry != null) entry.AddAfterSelf(n);
        else secs.Element(N.P14 + "section")?.Element(N.P14 + "sldIdLst")?.AddFirst(n);
    }

    public Part AddSlide(int index, Part layout)
    {
        var s = Pkg.Add(Pkg.NewName("/ppt/slides/slide{0}.xml"), N.Pml + "slide+xml", Template.EmptySlide());
        Pkg.Relate(s, layout, "slideLayout");
        FillPlaceholders(s, layout);
        InsertId(index, s);
        return s;
    }

    static readonly string[] FooterTypes = { "dt", "ftr", "sldNum" };
    static bool IsFooter(XElement e) => Array.IndexOf(FooterTypes, Ctx.PhType(e)) >= 0;

    static XElement PlaceholderFrom(XElement src, string text = null)
    {
        var ph = new XElement(Ctx.Ph(src));
        ph.SetAttributeValue("hasCustomPrompt", null);
        var sp = Shp.Frag($"<p:sp><p:nvSpPr><p:cNvPr id=\"0\" name=\"{Shp.Esc(Shp.Name(src))}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/>{Shp.Paras(text)}</p:txBody></p:sp>");
        Shp.AppPr(sp).Add(ph);
        return sp;
    }

    void FillPlaceholders(Part slide, Part layout)
    {
        var tree = Shp.Tree(slide);
        foreach (var e in Shp.Children(Shp.Tree(layout)))
        {
            if (Ctx.PhType(e) == null || IsFooter(e)) continue;
            var n = PlaceholderFrom(e);
            Shp.SetNv(n, "id", Shp.NextId(tree));
            tree.Add(n);
        }
        // a new slide shows the same footers as the others
        var like = Slides.FirstOrDefault(s => s != slide && Shp.Children(Shp.Tree(s)).Any(IsFooter));
        if (like == null) return;
        foreach (var e in Shp.Children(Shp.Tree(like)).Where(IsFooter))
        {
            var c = new XElement(e);
            Shp.SetNv(c, "id", Shp.NextId(tree));
            tree.Add(c);
        }
    }

    public static bool IsEmptyPlaceholder(XElement e) => Ctx.Ph(e) != null && e.Name == N.P + "sp" && !(Shp.TxBody(e)?.Descendants().Any(d => d.Name.LocalName is "t" or "fld" or "oMath") ?? false) && X.FillOf(Shp.SpPr(e)) == null;

    /// <summary>Puts the empty placeholder back after its picture, table or chart was deleted.</summary>
    public void RestorePlaceholder(Part slide, XElement ph)
    {
        var t = Shp.Children(Shp.Tree(LayoutOf(slide) ?? slide)).FirstOrDefault(e => Ctx.Ph(e) is XElement q && q.Str("idx") == ph.Str("idx") && q.Str("type") == ph.Str("type"));
        if (t == null || slide.Root.Name.LocalName != "sld") return;
        var n = PlaceholderFrom(t);
        Shp.SetNv(n, "id", Shp.NextId(Shp.Tree(slide)));
        Shp.Tree(slide).Add(n);
    }

    static string PhKind(XElement e) => Ctx.PhType(e) switch { "title" or "ctrTitle" => "title", "dt" or "ftr" or "sldNum" => "footer", _ => "body" };

    /// <summary>Changes the layout, moving placeholder content to the matching new placeholders.</summary>
    public void ApplyLayout(Part slide, Part layout)
    {
        Pkg.Rels(slide).FirstOrDefault(r => Package.IsType(r, "slideLayout"))?.Remove();
        Pkg.Relate(slide, layout, "slideLayout");
        var tree = Shp.Tree(slide);
        foreach (var e in Shp.Children(tree).Where(e => IsEmptyPlaceholder(e) && !IsFooter(e)).ToList()) e.Remove();
        var target = Shp.Children(Shp.Tree(layout)).Where(e => Ctx.Ph(e) != null && !IsFooter(e)).ToList();
        foreach (var e in Shp.Children(tree).Where(e => Ctx.Ph(e) != null && !IsFooter(e)).ToList())
        {
            var k = PhKind(e);
            var m = target.FirstOrDefault(t => PhKind(t) == k);
            if (m == null) continue;
            target.Remove(m);
            var ph = new XElement(Ctx.Ph(m));
            ph.SetAttributeValue("hasCustomPrompt", null);
            Ctx.Ph(e).ReplaceWith(ph);
            if (e.Name == N.P + "sp") Shp.SpPr(e).Element(N.A + "xfrm")?.Remove();
        }
        foreach (var t in target)
        {
            var n = PlaceholderFrom(t);
            Shp.SetNv(n, "id", Shp.NextId(tree));
            if (PhKind(t) == "title") tree.Element(N.P + "grpSpPr").AddAfterSelf(n); else tree.Add(n);
        }
    }

    /// <summary>Restores position, size and formatting of all placeholders and adds missing ones.</summary>
    public void ResetSlide(Part slide)
    {
        foreach (var e in Shp.Children(Shp.Tree(slide)).Where(e => Ctx.Ph(e) != null && e.Name == N.P + "sp"))
        {
            Shp.SpPr(e).RemoveNodes();
            var tx = Shp.TxBody(e);
            if (tx == null) continue;
            var bp = tx.Element(N.A + "bodyPr"); bp.RemoveAttributes(); bp.RemoveNodes();
            tx.Element(N.A + "lstStyle")?.RemoveNodes();
            foreach (var r in tx.Descendants().Where(d => d.Name.LocalName is "rPr" or "endParaRPr").ToList())
            {
                var keep = r.Element(N.A + "hlinkClick");
                var lang = r.Str("lang");
                r.RemoveAttributes(); r.RemoveNodes(); r.Set("lang", lang);
                if (keep != null) r.Add(keep);
            }
            foreach (var p in tx.Descendants(N.A + "pPr").ToList()) { var l = p.Str("lvl"); p.RemoveAttributes(); p.RemoveNodes(); p.Set("lvl", l); }
        }
        ApplyLayout(slide, LayoutOf(slide));
    }

    public void DeleteSlide(Part slide)
    {
        var e = IdOf(slide);
        if (e == null) return;
        var id = e.Str("id");
        SectionRoot?.Descendants(N.P14 + "sldId").Where(x => x.Str("id") == id).Remove();
        var rid = e.Str(N.R + "id");
        Pres.Root.Element(N.P + "custShowLst")?.Descendants(N.P + "sld").Where(x => x.Str(N.R + "id") == rid).Remove();
        e.Remove();
        Pkg.RemoveRel(Pres, rid);
        // links that pointed to the slide would keep it alive in the file
        foreach (var s in Slides)
            foreach (var r in Pkg.Rels(s).Where(r => Package.IsType(r, "slide") && Pkg.Target(s, r.Str("Id")) == slide).ToList())
            {
                var lid = r.Str("Id");
                s.Root.Descendants().Where(h => h.Name.LocalName is "hlinkClick" or "hlinkMouseOver" && h.Str(N.R + "id") == lid).Remove();
                r.Remove();
            }
    }

    public void MoveSlide(Part slide, int index)
    {
        var e = IdOf(slide);
        e.Remove();
        var list = IdList.Elements(N.P + "sldId").ToList();
        index = Math.Max(0, Math.Min(index, list.Count));
        if (index >= list.Count) IdList.Add(e); else list[index].AddBeforeSelf(e);
        var root = SectionRoot;
        if (root == null) return;
        var id = e.Str("id");
        root.Descendants(N.P14 + "sldId").FirstOrDefault(x => x.Str("id") == id)?.Remove();
        var entry = new XElement(N.P14 + "sldId", new XAttribute("id", id));
        var prev = index > 0 ? root.Descendants(N.P14 + "sldId").FirstOrDefault(x => x.Str("id") == list[index - 1].Str("id")) : null;
        if (prev != null) prev.AddAfterSelf(entry); else root.Elements().First().Element(N.P14 + "sldIdLst").AddFirst(entry);
    }

    public Part DuplicateSlide(Part src, int index)
    {
        var s = Pkg.Add(Pkg.NewName("/ppt/slides/slide{0}.xml"), src.ContentType, new XElement(src.Root));
        CopyRels(src, s, Pkg, new Dictionary<Part, Part> { [src] = s });
        InsertId(index, s);
        return s;
    }

    static readonly string[] PrivateTypes = { "chart", "notesSlide", "package", "chartUserShapes", "chartStyle", "chartColorStyle", "diagramData", "diagramLayout", "diagramQuickStyle", "diagramColors", "diagramDrawing" };

    /// <summary>Copies relationships keeping their ids. Editable sub parts are cloned, media is shared.</summary>
    void CopyRels(Part from, Part to, Package srcPkg, Dictionary<Part, Part> done)
    {
        bool other = srcPkg != Pkg;
        foreach (var r in srcPkg.Rels(from).ToList())
        {
            var type = r.Str("Type") ?? "";
            type = type.Substring(type.LastIndexOf('/') + 1);
            if (type is "comments" or "comment") continue;
            var n = new XElement(r);
            if (r.Str("TargetMode") != "External")
            {
                var t = srcPkg.Target(from, r.Str("Id"));
                if (t == null) continue;
                if (!done.TryGetValue(t, out var copy))
                {
                    if (type == "slide" && other) continue;
                    if (!other && Array.IndexOf(PrivateTypes, type) < 0) copy = t;
                    else if (other && type == "notesMaster") copy = EnsureNotesMaster();
                    else if (other && !t.IsXml && t.Name.Contains("/media/")) copy = Pkg.AddMedia(t.Bytes, System.IO.Path.GetExtension(t.Name));
                    else
                    {
                        var name = Pkg.NewName(System.Text.RegularExpressions.Regex.Replace(t.Name, @"\d*(\.[^./]+)$", "{0}$1"));
                        copy = t.IsXml ? Pkg.Add(name, t.ContentType, new XElement(t.Root)) : Pkg.Add(name, t.ContentType, t.Bytes);
                        done[t] = copy;
                        CopyRels(t, copy, srcPkg, done);
                    }
                    done[t] = copy;
                }
                n.Set("Target", copy.Name);
            }
            Pkg.RelsRoot(to.Name, true).Add(n);
        }
    }

    /// <summary>Copies a slide of another presentation, adopting this design or keeping the source one.</summary>
    public Part ImportSlide(Deck src, Part slide, int index, bool keepDesign)
    {
        if (src == this) return DuplicateSlide(slide, index);
        var s = Pkg.Add(Pkg.NewName("/ppt/slides/slide{0}.xml"), slide.ContentType, new XElement(slide.Root));
        var map = new Dictionary<Part, Part> { [slide] = s };
        var srcLayout = src.LayoutOf(slide);
        var name = LayoutName(srcLayout);
        if (keepDesign) ImportMaster(src, src.MasterOf(slide), map);
        else map[srcLayout] = Masters.SelectMany(LayoutsOf).FirstOrDefault(l => LayoutName(l) == name) ?? LayoutByType(srcLayout.Root.Str("type") ?? "obj");
        CopyRels(slide, s, src.Pkg, map);
        InsertId(index, s);
        return s;
    }

    /// <summary>Copies the parts a pasted shape refers to and rewrites its relationship ids.</summary>
    public void ImportShapeRels(Deck src, Part from, Part to, XElement shape)
    {
        var ids = shape.DescendantsAndSelf().Attributes().Where(a => a.Name.Namespace == N.R && a.Value.Length > 0).ToList();
        var map = new Dictionary<string, string>();
        foreach (var a in ids)
        {
            if (!map.TryGetValue(a.Value, out var id))
            {
                var r = src.Pkg.Rel(from, a.Value);
                if (r == null) continue;
                if (r.Str("TargetMode") == "External") id = Pkg.RelateExternal(to, r.Str("Type"), r.Str("Target"));
                else
                {
                    var t = src.Pkg.Target(from, a.Value);
                    if (t == null) continue;
                    var type = r.Str("Type");
                    var kind = type.Substring(type.LastIndexOf('/') + 1);
                    Part copy;
                    if (kind == "slide") { if (src != this) continue; copy = t; }
                    else if (src == this && Array.IndexOf(PrivateTypes, kind) < 0) copy = t;
                    else if (!t.IsXml && t.Name.Contains("/media/")) copy = Pkg.AddMedia(t.Bytes, System.IO.Path.GetExtension(t.Name));
                    else
                    {
                        var name = Pkg.NewName(System.Text.RegularExpressions.Regex.Replace(t.Name, @"\d*(\.[^./]+)$", "{0}$1"));
                        copy = t.IsXml ? Pkg.Add(name, t.ContentType, new XElement(t.Root)) : Pkg.Add(name, t.ContentType, t.Bytes);
                        CopyRels(t, copy, src.Pkg, new Dictionary<Part, Part> { [t] = copy });
                    }
                    id = Pkg.Relate(to, copy, type);
                }
                map[a.Value] = id;
            }
            a.Value = id;
        }
    }

    readonly Dictionary<string, Part> importedMasters = new();

    Part ImportMaster(Deck src, Part master, Dictionary<Part, Part> map)
    {
        var key = (src.Path ?? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(src).ToString(X.Inv)) + master.Name;
        var layouts = src.LayoutsOf(master);
        if (importedMasters.TryGetValue(key, out var m) && Masters.Contains(m))
        {
            var mine = LayoutsOf(m);
            for (int i = 0; i < layouts.Count && i < mine.Count; i++) map[layouts[i]] = mine[i];
            return map[master] = m;
        }
        m = Pkg.Add(Pkg.NewName("/ppt/slideMasters/slideMaster{0}.xml"), master.ContentType, new XElement(master.Root));
        map[master] = m;
        foreach (var l in layouts) map[l] = Pkg.Add(Pkg.NewName("/ppt/slideLayouts/slideLayout{0}.xml"), l.ContentType, new XElement(l.Root));
        CopyRels(master, m, src.Pkg, map);
        foreach (var l in layouts) CopyRels(l, map[l], src.Pkg, map);
        importedMasters[key] = m;
        RegisterMaster(m);
        return m;
    }

    long NextMasterId() => Math.Max(2147483647, Pres.Root.Element(N.P + "sldMasterIdLst").Elements().Select(e => (long)e.Num("id"))
        .Concat(Masters.SelectMany(p => p.Root.Element(N.P + "sldLayoutIdLst")?.Elements().Select(e => (long)e.Num("id")) ?? Enumerable.Empty<long>())).DefaultIfEmpty(0).Max()) + 1;

    void RegisterMaster(Part m)
    {
        long id = NextMasterId();
        Pres.Root.Element(N.P + "sldMasterIdLst").Add(new XElement(N.P + "sldMasterId", new XAttribute("id", id++), new XAttribute(N.R + "id", Pkg.Relate(Pres, m, "slideMaster"))));
        foreach (var l in m.Root.Element(N.P + "sldLayoutIdLst").Elements()) l.Set("id", id++);
    }

    public Part AddMaster(ThemeDef t)
    {
        var src = new Deck(Template.Blank(t));
        var m = ImportMaster(src, src.Masters[0], new Dictionary<Part, Part>());
        ApplyTheme(m, t);
        return m;
    }

    /// <summary>Takes the design of another file and applies it to all slides.</summary>
    public void ApplyDesignOf(Deck src)
    {
        var m = ImportMaster(src, src.Masters[0], new Dictionary<Part, Part>());
        var layouts = LayoutsOf(m);
        var old = Masters.Where(x => x != m).ToList();
        foreach (var s in Slides)
        {
            var cur = LayoutOf(s);
            ApplyLayout(s, layouts.FirstOrDefault(l => l.Root.Str("type") == cur.Root.Str("type") && cur.Root.Str("type") != null) ?? layouts.FirstOrDefault(l => LayoutName(l) == LayoutName(cur)) ?? layouts[Math.Min(1, layouts.Count - 1)]);
        }
        foreach (var o in old) DeleteMaster(o);
    }

    public Part AddLayout(Part master, string name, Part copyOf = null)
    {
        var l = Pkg.Add(Pkg.NewName("/ppt/slideLayouts/slideLayout{0}.xml"), N.Pml + "slideLayout+xml", copyOf == null ? Template.EmptyLayout(name) : new XElement(copyOf.Root));
        if (copyOf != null)
        {
            l.Root.Set("type", null); l.Root.Element(N.P + "cSld").Set("name", name);
            CopyRels(copyOf, l, Pkg, new Dictionary<Part, Part> { [copyOf] = l });
        }
        else Pkg.Relate(l, master, "slideMaster");
        var id = NextMasterId();
        master.Root.Element(N.P + "sldLayoutIdLst").Add(new XElement(N.P + "sldLayoutId", new XAttribute("id", id), new XAttribute(N.R + "id", Pkg.Relate(master, l, "slideLayout"))));
        return l;
    }

    public bool DeleteLayout(Part layout)
    {
        if (Slides.Any(s => LayoutOf(s) == layout)) return false;
        var m = MasterOf(layout);
        if (LayoutsOf(m).Count <= 1) return false;
        var e = m.Root.Element(N.P + "sldLayoutIdLst").Elements().First(x => Pkg.Target(m, x.Str(N.R + "id")) == layout);
        var rid = e.Str(N.R + "id");
        e.Remove(); Pkg.RemoveRel(m, rid);
        return true;
    }

    public bool DeleteMaster(Part master)
    {
        if (Masters.Count <= 1 || Slides.Any(s => MasterOf(s) == master)) return false;
        var e = Pres.Root.Element(N.P + "sldMasterIdLst").Elements().First(x => Pkg.Target(Pres, x.Str(N.R + "id")) == master);
        var rid = e.Str(N.R + "id");
        e.Remove(); Pkg.RemoveRel(Pres, rid);
        return true;
    }

    // ---- design ------------------------------------------------------------------

    public void ApplyTheme(Part master, ThemeDef t)
    {
        Pkg.TargetOfType(master, "theme").Root.Set("name", t.Name);
        SetColors(master, Template.Colors(t));
        SetFonts(master, Template.Fonts(t));
        var tree = Shp.Tree(master);
        Shp.Children(tree).Where(e => Shp.Name(e) is Template.DecorName or Template.EnDecorName or Template.OldDecorName).ToList().ForEach(e => e.Remove());
        XNode at = tree.Element(N.P + "grpSpPr");
        foreach (var d in Template.Decor(t.Decor, Size.Width, Size.Height)) { Shp.SetNv(d, "id", Shp.NextId(tree)); at.AddAfterSelf(d); at = at.NextNode; }
        var c = master.Root.Element(N.P + "cSld");
        c.Element(N.P + "bg")?.Remove();
        c.AddFirst(Shp.Frag("<p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg>"));
    }

    public void SetColors(Part master, XElement scheme) => Pkg.TargetOfType(master, "theme").Root.At(N.A + "themeElements", N.A + "clrScheme").ReplaceWith(Strip(scheme));
    public void SetFonts(Part master, XElement scheme) => Pkg.TargetOfType(master, "theme").Root.At(N.A + "themeElements", N.A + "fontScheme").ReplaceWith(Strip(scheme));

    static XElement Strip(XElement e) { e = new XElement(e); e.Attributes().Where(a => a.IsNamespaceDeclaration).Remove(); return e; }

    /// <summary>Resizes all pages. mode 0 fits the content, 1 fills the page, 2 keeps sizes.</summary>
    public void SetSize(double w, double h, int mode)
    {
        var old = Size;
        Pres.Root.Element(N.P + "sldSz").Set("cx", X.ToEmu(w)).Set("cy", X.ToEmu(h)).Set("type", null);
        double sx = w / old.Width, sy = h / old.Height;
        double k = mode == 0 ? Math.Min(sx, sy) : mode == 1 ? Math.Max(sx, sy) : 1;
        foreach (var p in Slides) Rescale(Shp.Tree(p), k, k, (w - old.Width * k) / 2, (h - old.Height * k) / 2);
        foreach (var m in Masters)
        {
            // masters follow the page shape so that placeholders keep their margins
            Rescale(Shp.Tree(m), sx, sy, 0, 0);
            foreach (var l in LayoutsOf(m)) Rescale(Shp.Tree(l), sx, sy, 0, 0);
        }
    }

    static void Rescale(XElement tree, double sx, double sy, double dx, double dy)
    {
        foreach (var e in Shp.Children(tree).ToList())
        {
            if (Shp.Xfrm(e, null)?.Element(N.A + "off") == null) continue;
            var b = Shp.GetBox(e, null);
            b.X = b.X * sx + dx; b.Y = b.Y * sy + dy; b.W *= sx; b.H *= sy;
            Shp.SetBox(e, b);
        }
    }

    // ---- sections ------------------------------------------------------------------

    const string SectionUri = "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}";

    public XElement SectionRoot => Pres.Root.Element(N.P + "extLst")?.Elements().FirstOrDefault(e => e.Str("uri") == SectionUri)?.Element(N.P14 + "sectionLst");

    public List<Section> Sections => SectionRoot?.Elements(N.P14 + "section").Select(s => new Section { Name = s.Str("name"), Id = s.Str("id"), SlideIds = s.Descendants(N.P14 + "sldId").Select(x => x.Str("id")).ToList() }).ToList() ?? new List<Section>();

    public void SetSections(List<Section> list)
    {
        var ext = Pres.Root.Element(N.P + "extLst");
        ext?.Elements().Where(e => e.Str("uri") == SectionUri).Remove();
        if (list.Count == 0) { if (ext != null && !ext.HasElements) ext.Remove(); return; }
        if (ext == null) { ext = new XElement(N.P + "extLst"); Pres.Root.Add(ext); }
        ext.Add(new XElement(N.P + "ext", new XAttribute("uri", SectionUri), new XElement(N.P14 + "sectionLst", new XAttribute(XNamespace.Xmlns + "p14", N.P14.NamespaceName),
            list.Select(s => new XElement(N.P14 + "section", new XAttribute("name", s.Name), new XAttribute("id", s.Id ?? NewGuid()), new XElement(N.P14 + "sldIdLst", s.SlideIds.Select(i => new XElement(N.P14 + "sldId", new XAttribute("id", i)))))))));
    }

    public static string NewGuid() => "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";

    /// <summary>Starts a new section at the slide.</summary>
    public void AddSection(Part slide, string name)
    {
        var l = Sections;
        var id = SlideId(slide);
        if (l.Count == 0)
        {
            var all = IdList.Elements(N.P + "sldId").Select(e => e.Str("id")).ToList();
            int i = all.IndexOf(id);
            if (i > 0) l.Add(new Section { Name = "既定のセクション", SlideIds = all.Take(i).ToList() });
            l.Add(new Section { Name = name, SlideIds = all.Skip(i).ToList() });
        }
        else
        {
            int s = Math.Max(0, l.FindIndex(x => x.SlideIds.Contains(id)));
            int i = Math.Max(0, l[s].SlideIds.IndexOf(id));
            l.Insert(s + 1, new Section { Name = name, SlideIds = l[s].SlideIds.Skip(i).ToList() });
            l[s].SlideIds = l[s].SlideIds.Take(i).ToList();
        }
        SetSections(l);
    }

    // ---- notes -----------------------------------------------------------------------

    public Part NotesPart(Part slide) => Pkg.TargetOfType(slide, "notesSlide");

    public static XElement NotesBody(Part n)
    {
        var sp = n == null ? null : Shp.Children(Shp.Tree(n)).FirstOrDefault(e => Ctx.PhType(e) == "body");
        return sp == null ? null : Shp.TxBody(sp);
    }

    public string GetNotes(Part slide)
    {
        var b = NotesBody(NotesPart(slide));
        return b == null ? "" : Txt.Plain(b);
    }

    public Part EnsureNotesMaster()
    {
        var m = Pkg.TargetOfType(Pres, "notesMaster");
        if (m != null) return m;
        m = Pkg.Add("/ppt/notesMasters/notesMaster1.xml", N.Pml + "notesMaster+xml", Template.NotesMaster());
        Pkg.Relate(m, Pkg.Add(Pkg.NewName("/ppt/theme/theme{0}.xml"), "application/vnd.openxmlformats-officedocument.theme+xml", Template.Theme(Template.Themes[0])), "theme");
        X.InsertOrdered(Pres.Root, new XElement(N.P + "notesMasterIdLst", new XElement(N.P + "notesMasterId", new XAttribute(N.R + "id", Pkg.Relate(Pres, m, "notesMaster")))), X.PresOrder);
        return m;
    }

    public Part EnsureNotes(Part slide)
    {
        var n = NotesPart(slide);
        if (n != null) return n;
        var m = EnsureNotesMaster();
        n = Pkg.Add(Pkg.NewName("/ppt/notesSlides/notesSlide{0}.xml"), N.Pml + "notesSlide+xml", Template.NotesSlide(""));
        Pkg.Relate(n, m, "notesMaster"); Pkg.Relate(n, slide, "slide"); Pkg.Relate(slide, n, "notesSlide");
        return n;
    }

    public void SetNotes(Part slide, string text)
    {
        text = (text ?? "").Replace("\r", "");
        if (NotesPart(slide) == null && text.Length == 0) return;
        var b = NotesBody(EnsureNotes(slide));
        if (b == null || Txt.Plain(b) == text) return;
        b.Elements(N.A + "p").ToList().ForEach(p => p.Remove());
        foreach (var l in text.Split('\n')) b.Add(Txt.Para(l));
    }

    // ---- slide properties --------------------------------------------------------------

    public static bool IsHidden(Part slide) => !slide.Root.Bool("show", true);
    public static void SetHidden(Part slide, bool v) => slide.Root.Set("show", v ? "0" : null);

    public static string Title(Part slide)
    {
        var t = Shp.Children(Shp.Tree(slide)).FirstOrDefault(e => Ctx.PhType(e) is "title" or "ctrTitle");
        return t == null || Shp.TxBody(t) == null ? "" : Txt.Plain(Shp.TxBody(t)).Replace('\n', ' ').Replace('\u2028', ' ').Trim();
    }

    /// <summary>Puts a background fill in place; null returns to the layout background.</summary>
    public static void SetBackground(Part p, XElement fill)
    {
        var c = p.Root.Element(N.P + "cSld");
        c.Element(N.P + "bg")?.Remove();
        if (fill != null) c.AddFirst(new XElement(N.P + "bg", new XElement(N.P + "bgPr", fill, new XElement(N.A + "effectLst"))));
    }

    public sealed class HeaderFooter { public bool Date, AutoDate = true, Number, Footer, NotOnTitle; public string DateText = "", Text = "", DateType = "datetime1"; }

    public static HeaderFooter GetFooter(Part slide)
    {
        var h = new HeaderFooter();
        foreach (var e in Shp.Children(Shp.Tree(slide)))
        {
            var t = Ctx.PhType(e);
            if (t == "sldNum") h.Number = true;
            else if (t == "ftr") { h.Footer = true; h.Text = Txt.Plain(Shp.TxBody(e)); }
            else if (t == "dt")
            {
                h.Date = true;
                var f = e.Descendants(N.A + "fld").FirstOrDefault();
                h.AutoDate = f != null;
                if (f != null) h.DateType = f.Str("type"); else h.DateText = Txt.Plain(Shp.TxBody(e));
            }
        }
        return h;
    }

    public void SetFooter(IEnumerable<Part> slides, HeaderFooter h)
    {
        foreach (var s in slides)
        {
            var tree = Shp.Tree(s);
            Shp.Children(tree).Where(IsFooter).ToList().ForEach(e => e.Remove());
            var lay = LayoutOf(s);
            if (h.NotOnTitle && lay.Root.Str("type") == "title") continue;
            foreach (var src in Shp.Children(Shp.Tree(lay)).Where(IsFooter).ToList())
            {
                var t = Ctx.PhType(src);
                if (t == "dt" && !h.Date || t == "ftr" && !h.Footer || t == "sldNum" && !h.Number) continue;
                var n = PlaceholderFrom(src, t == "ftr" ? h.Text : t == "dt" && !h.AutoDate ? h.DateText : null);
                Shp.SetNv(n, "id", Shp.NextId(tree));
                if (t == "sldNum" || t == "dt" && h.AutoDate)
                {
                    var body = Shp.TxBody(n);
                    body.Element(N.A + "p").Remove();
                    body.Add(Shp.Frag($"<a:p><a:fld id=\"{NewGuid()}\" type=\"{(t == "sldNum" ? "slidenum" : h.DateType)}\"><a:rPr lang=\"ja-JP\"/><a:t>{(t == "sldNum" ? "‹#›" : DateTime.Today.ToString("yyyy/M/d", X.Inv))}</a:t></a:fld><a:endParaRPr lang=\"ja-JP\"/></a:p>"));
                }
                tree.Add(n);
            }
        }
    }

    // ---- show settings -------------------------------------------------------------------

    public Part PresProps
    {
        get
        {
            var p = Pkg.TargetOfType(Pres, "presProps");
            if (p == null) { p = Pkg.Add("/ppt/presProps.xml", N.Pml + "presProps+xml", XElement.Parse($"<p:presentationPr {Template.NsDecl}/>")); Pkg.Relate(Pres, p, "presProps"); }
            return p;
        }
    }

    public XElement ShowPr(bool create)
    {
        var r = PresProps.Root;
        var s = r.Element(N.P + "showPr");
        if (s == null && create)
        {
            s = new XElement(N.P + "showPr", new XElement(N.P + "present"));
            X.InsertOrdered(r, s, new[] { "htmlPubPr", "webPr", "prnPr", "showPr", "clrMru", "extLst" });
        }
        return s;
    }

    public List<KeyValuePair<string, List<Part>>> CustomShows => Pres.Root.Element(N.P + "custShowLst")?.Elements().Select(c => new KeyValuePair<string, List<Part>>(c.Str("name"), c.Descendants(N.P + "sld").Select(s => Pkg.Target(Pres, s.Str(N.R + "id"))).Where(p => p != null).ToList())).ToList() ?? new List<KeyValuePair<string, List<Part>>>();

    public void SetCustomShows(List<KeyValuePair<string, List<Part>>> shows)
    {
        Pres.Root.Element(N.P + "custShowLst")?.Remove();
        if (shows.Count == 0) return;
        X.InsertOrdered(Pres.Root, new XElement(N.P + "custShowLst", shows.Select((s, i) => new XElement(N.P + "custShow", new XAttribute("name", s.Key), new XAttribute("id", i), new XElement(N.P + "sldLst", s.Value.Select(p => new XElement(N.P + "sld", new XAttribute(N.R + "id", Pkg.Relate(Pres, p, "slide")))))))), X.PresOrder);
    }
}
