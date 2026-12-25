namespace Hakushi;

/// <summary>Selection that is stored with every undo step.</summary>
sealed class ViewState { public string Part; public int[] Ids = Array.Empty<int>(); public int TextStart = -1, TextLen, Row = -1, Col = -1; }

/// <summary>The open document with its selection, and every command that changes it.</summary>
sealed partial class Editor
{
    public Deck Deck { get; private set; }
    /// <summary>Slide, layout, master or notes page shown in the editor.</summary>
    public Part Part { get; private set; }
    public readonly List<XElement> Sel = new();

    /// <summary>Shape (or table) whose text is being edited.</summary>
    public XElement TextShape;
    /// <summary>Table cell being edited.</summary>
    public XElement TextCell;
    public int Start, Len;
    /// <summary>Character format for the next typed text.</summary>
    public XElement Pending;
    /// <summary>Selected cells as r0, c0, r1, c1.</summary>
    public int[] Cells;

    public SlideView View;

    /// <summary>Raised after content changed, with the changed parts.</summary>
    public event Action<List<Part>> Changed;
    public event Action SelectionChanged;
    public event Action PartChanged;
    public event Action<string> Status;

    public Ctx Ctx => new(Deck, Part);
    public bool IsMasterView => Part?.Root.Name.LocalName is "sldMaster" or "sldLayout";
    public List<Part> Slides => Deck.Slides;
    public int Index => Deck.Slides.IndexOf(Part);
    public XElement Tree => Shp.Tree(Part);
    public XElement One => Sel.Count == 1 ? Sel[0] : null;
    public XElement Body => TextCell != null ? TextCell.Element(N.A + "txBody") : TextShape == null ? null : Shp.TxBody(TextShape);
    public bool Editing => TextShape != null;

    public void Say(string s) => Status?.Invoke(s);

    public void Load(Deck d)
    {
        Deck = d; Sel.Clear(); TextShape = TextCell = null; Cells = null; Pending = null;
        Part = d.Slides.FirstOrDefault() ?? d.Masters.FirstOrDefault();
        PartChanged?.Invoke();
        Changed?.Invoke(new List<Part>());
        SelectionChanged?.Invoke();
    }

    public void Go(Part p)
    {
        if (p == null || p == Part) return;
        EndText();
        Sel.Clear(); Cells = null; Pending = null;
        Part = p;
        PartChanged?.Invoke();
        SelectionChanged?.Invoke();
    }

    public void Go(int i) { var s = Slides; if (s.Count > 0) Go(s[Math.Max(0, Math.Min(s.Count - 1, i))]); }

    // ---- undo --------------------------------------------------------------------

    ViewState Snapshot()
    {
        var v = new ViewState { Part = Part?.Name, Ids = Sel.Select(Shp.Id).ToArray() };
        if (TextShape != null) { v.TextStart = Start; v.TextLen = Len; if (TextCell != null) Where(TextCell, out v.Row, out v.Col); }
        return v;
    }

    public static void Where(XElement tc, out int row, out int col) { col = tc.ElementsBeforeSelf(N.A + "tc").Count(); row = tc.Parent.ElementsBeforeSelf(N.A + "tr").Count(); }

    void Restore(ViewState v)
    {
        var p = v == null ? null : Deck.Pkg[v.Part];
        bool alive = p != null && (p.Root.Name.LocalName != "sld" || Deck.Slides.Contains(p));
        if (!alive) p = Part.Root.Name.LocalName == "sld" && Deck.Slides.Contains(Part) ? Part : Deck.Slides.FirstOrDefault() ?? Deck.Masters[0];
        TextShape = TextCell = null; Cells = null; Pending = null;
        bool moved = p != Part;
        Part = p;
        Sel.Clear();
        if (v != null && alive) Reselect(v.Ids);
        if (moved) PartChanged?.Invoke();
        if (v != null && v.TextStart >= 0 && One != null)
        {
            var tbl = Shp.Table(One);
            var tc = tbl == null ? null : TableView.CellAt(tbl, v.Row, v.Col);
            if (tbl == null && Shp.TxBody(One) != null || tc != null) { TextShape = One; TextCell = tc; Start = v.TextStart; Len = v.TextLen; }
        }
    }

    void Reselect(int[] ids)
    {
        Sel.Clear();
        var all = All(Tree).GroupBy(Shp.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var i in ids) if (all.TryGetValue(i, out var e)) Sel.Add(e);
    }

    /// <summary>All shapes including those inside groups.</summary>
    public static IEnumerable<XElement> All(XElement tree) => Shp.Children(tree).SelectMany(c => c.Name == N.P + "grpSp" ? new[] { c }.Concat(All(c)) : new[] { c });

    public void Do(string name, Action a, string merge = null)
    {
        var before = Snapshot();
        try { a(); }
        catch
        {
            Deck.Pkg.Rollback();
            Restore(before);
            Changed?.Invoke(new List<Part> { Part });
            throw;
        }
        Finish(name, before, merge);
    }

    /// <summary>Changes made step by step while the mouse is down are committed here.</summary>
    public void Finish(string name, ViewState before = null, string merge = null)
    {
        var parts = Deck.Pkg.Commit(name, before ?? Snapshot(), Snapshot(), merge);
        Changed?.Invoke(parts);
        SelectionChanged?.Invoke();
    }

    public ViewState Mark() => Snapshot();

    public void Cancel()
    {
        var v = Snapshot();
        Deck.Pkg.Rollback();
        Restore(v);
        Changed?.Invoke(new List<Part> { Part });
        SelectionChanged?.Invoke();
    }

    public void Undo()
    {
        if (!Deck.Pkg.CanUndo) return;
        var p = Deck.Pkg.Undo(out var v);
        Restore(v as ViewState);
        Changed?.Invoke(p);
        SelectionChanged?.Invoke();
        View?.SyncText();
    }

    public void Redo()
    {
        if (!Deck.Pkg.CanRedo) { Repeat(); return; }
        var p = Deck.Pkg.Redo(out var v);
        Restore(v as ViewState);
        Changed?.Invoke(p);
        SelectionChanged?.Invoke();
        View?.SyncText();
    }

    /// <summary>The last format command, for F4 / Ctrl+Y.</summary>
    Action last;
    public void Repeat() => last?.Invoke();

    // ---- selection ------------------------------------------------------------------

    public void Select(IEnumerable<XElement> e)
    {
        var l = e.Where(x => x != null).ToList();
        EndText();
        Cells = null;
        Sel.Clear(); Sel.AddRange(l);
        SelectionChanged?.Invoke();
    }

    public void Select(XElement e) => Select(new[] { e });

    public void Toggle(XElement e)
    {
        EndText();
        if (!Sel.Remove(e)) { if (Sel.Count > 0 && Sel[0].Parent != e.Parent) Sel.Clear(); Sel.Add(e); }
        SelectionChanged?.Invoke();
    }

    public void SelectAll()
    {
        if (Editing) { Start = 0; Len = Txt.Plain(Body).Length; View.SyncText(); SelectionChanged?.Invoke(); return; }
        Select(Shp.Children(Tree).Where(s => !Shp.Hidden(s) && !Locked(s)));
    }

    public void SelectText(int start, int len) { Start = start; Len = len; Pending = null; SelectionChanged?.Invoke(); }

    public void Cycle(bool back)
    {
        var l = Shp.Children(Tree).Where(s => !Shp.Hidden(s)).ToList();
        if (l.Count == 0) return;
        int i = Sel.Count == 0 ? back ? 0 : -1 : l.IndexOf(Sel[Sel.Count - 1]);
        Select(l[((back ? i - 1 : i + 1) % l.Count + l.Count) % l.Count]);
    }

    public void BeginText(XElement shape, XElement cell = null, int start = -1, int len = 0)
    {
        if (TextShape != null && (TextShape != shape || TextCell != cell)) EndText();
        if (cell == null && Shp.TxBody(shape) == null)
        {
            if (Shp.Kind(shape) != "sp") return;
            Shp.Inner(shape).Add(Shp.Frag("<p:txBody><a:bodyPr rtlCol=\"0\" anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr algn=\"ctr\"/><a:endParaRPr lang=\"ja-JP\"/></a:p></p:txBody>"));
            Deck.Pkg.Commit("テキスト", Snapshot(), Snapshot());
        }
        if (!Sel.Contains(shape)) { Sel.Clear(); Sel.Add(shape); }
        TextShape = shape; TextCell = cell; Cells = null; Pending = null;
        Start = start < 0 ? Txt.Plain(Body).Length : start; Len = len;
        Deck.Pkg.BreakMerge();
        Changed?.Invoke(new List<Part> { Part });
        SelectionChanged?.Invoke();
        View?.SyncText();
    }

    public void EndText()
    {
        if (TextShape == null) return;
        var s = TextShape;
        bool empty = TextCell == null && Txt.Plain(Shp.TxBody(s)).Length == 0 && Shp.Inner(s).Descendants(N.P + "cNvSpPr").FirstOrDefault().Bool("txBox") && X.FillOf(Shp.SpPr(s))?.Name.LocalName is null or "noFill" && X.FillOf(Shp.SpPr(s).El(N.A + "ln")) == null;
        TextShape = TextCell = null; Pending = null;
        Deck.Pkg.BreakMerge();
        View?.SyncText();
        // an empty text box would be invisible rubbish
        if (empty && s.Parent != null) { Sel.Remove(s); s.Remove(); Deck.Pkg.Commit("テキスト ボックス", Snapshot(), Snapshot()); }
        Changed?.Invoke(new List<Part> { Part });
        SelectionChanged?.Invoke();
    }

    public static bool Locked(XElement e) => Shp.Inner(e).Elements().FirstOrDefault(x => x.Name.LocalName.StartsWith("nv", StringComparison.Ordinal))?.Descendants().Any(l => l.Name.LocalName.EndsWith("Locks", StringComparison.Ordinal) && l.Bool("noMove")) == true;

    public void SetLocked(bool v) => Do(v ? "ロック" : "ロック解除", () =>
    {
        foreach (var e in Sel)
        {
            var nv = Shp.Inner(e).Elements().First(x => x.Name.LocalName.StartsWith("nv", StringComparison.Ordinal)).Elements().ElementAt(1);
            var n = N.A + (nv.Name.LocalName switch { "cNvSpPr" => "spLocks", "cNvPicPr" => "picLocks", "cNvCxnSpPr" => "cxnSpLocks", "cNvGrpSpPr" => "grpSpLocks", _ => "graphicFrameLocks" });
            var l = nv.Element(n);
            if (l == null) nv.AddFirst(l = new XElement(n));
            l.Set("noMove", v ? "1" : null).Set("noResize", v ? "1" : null);
        }
    });

    // ---- adding shapes -------------------------------------------------------------------

    public void Put(XElement e, XElement tree = null)
    {
        tree ??= Tree;
        Shp.Renumber(new[] { e }, Shp.NextId(tree));
        if (Regex(Shp.Name(e))) Shp.SetNv(e, "name", Shp.Name(e) + " " + Shp.Id(e).ToString(X.Inv));
        var ext = tree.Element(N.P + "extLst");
        if (ext != null) ext.AddBeforeSelf(e); else tree.Add(e);
        static bool Regex(string s) => s.Length == 0 || !char.IsDigit(s[s.Length - 1]);
    }

    public void Insert(string name, XElement e)
    {
        EndText();
        Do(name, () => { Put(e); Sel.Clear(); Sel.Add(e); Cells = null; });
    }

    /// <summary>Uses an empty placeholder for pictures, tables and charts when there is one.</summary>
    public Box Spot(double w, double h, out XElement placeholder)
    {
        var s = Deck.Size;
        placeholder = (One != null && Deck.IsEmptyPlaceholder(One) ? new[] { One } : Shp.Children(Tree)).FirstOrDefault(p => Deck.IsEmptyPlaceholder(p) && Ctx.PhType(p) is "obj" or "pic" or "chart" or "tbl" or "media" or "dgm" && Deck.IsEmptyPlaceholder(p));
        if (placeholder != null)
        {
            var b = Shp.GetBox(placeholder, Ctx);
            if (w <= 0) return b;
            double k = Math.Min(b.W / w, b.H / h);
            return new Box(b.X + (b.W - w * k) / 2, b.Y + (b.H - h * k) / 2, w * k, h * k);
        }
        if (w <= 0) { w = s.Width * .64; h = s.Height * .6; }
        double f = Math.Min(1, Math.Min(s.Width * .8 / w, s.Height * .8 / h));
        return new Box((s.Width - w * f) / 2, (s.Height - h * f) / 2, w * f, h * f);
    }

    void Fill(XElement placeholder, XElement e)
    {
        if (placeholder == null) return;
        var ph = Ctx.Ph(placeholder);
        Shp.AppPr(e).AddFirst(new XElement(ph));
        placeholder.Remove();
    }

    public void InsertPicture(byte[] data, string ext, string name = "図", Point? at = null)
    {
        byte[] svg = null;
        if (ext.Trim('.').ToLowerInvariant() == "svg") { svg = data; data = SvgImport.ToPng(svg); ext = "png"; }
        var img = ext.Trim('.').ToLowerInvariant() is "emf" or "wmf" ? null : ImageStore.FromBytes(data);
        double w = img?.Width ?? 400, h = img?.Height ?? 300;
        if (ext.Trim('.').ToLowerInvariant() is "webp" or "heic" or "ico" or "bmp" or "tif" or "tiff") { data = Imaging.Png(img); ext = "png"; }
        EndText();
        Do("図の挿入", () =>
        {
            XElement ph = null;
            var b = at == null ? Spot(w, h, out ph) : new Box(at.Value.X - w / 2, at.Value.Y - h / 2, w, h);
            var e = Shp.NewPicture(Deck.Pkg.Relate(Part, Deck.Pkg.AddMedia(data, ext), "image"), b, name);
            if (svg != null)
            {
                var rel = Deck.Pkg.Relate(Part, Deck.Pkg.AddMedia(svg, "svg"), "image");
                e.Descendants(N.A + "blip").First().Add(new XElement(N.A + "extLst", new XElement(N.A + "ext", new XAttribute("uri", "{96DAC541-7B7A-43D3-8B79-37D633B846F1}"), new XElement(N.SVG + "svgBlip", new XAttribute(XNamespace.Xmlns + "asvg", N.SVG.NamespaceName), new XAttribute(N.R + "embed", rel)))));
            }
            Fill(ph, e); Put(e);
            Sel.Clear(); Sel.Add(e);
        });
    }

    public static readonly string[] ImageExt = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".tif", ".tiff", ".emf", ".wmf", ".svg", ".webp", ".heic", ".ico" };
    public static readonly string[] VideoExt = { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mpg", ".mpeg", ".mkv" };
    public static readonly string[] AudioExt = { ".mp3", ".m4a", ".wav", ".wma", ".aac", ".flac" };
    static bool In(string[] l, string f) => l.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant());

    public void InsertFile(string f, Point? at = null)
    {
        if (In(ImageExt, f)) InsertPicture(File.ReadAllBytes(f), System.IO.Path.GetExtension(f), System.IO.Path.GetFileNameWithoutExtension(f), at);
        else if (In(VideoExt, f) || In(AudioExt, f)) InsertMedia(f, In(AudioExt, f));
        else throw new NotSupportedException("この形式のファイルは挿入できません: " + System.IO.Path.GetExtension(f));
    }

    public void InsertMedia(string f, bool audio)
    {
        var data = File.ReadAllBytes(f);
        var ext = System.IO.Path.GetExtension(f);
        var poster = audio ? Imaging.AudioIcon() : Imaging.VideoFrame(f, 0);
        var ps = audio ? new Size(64, 64) : new Size(ImageStore.FromBytes(poster).Width, ImageStore.FromBytes(poster).Height);
        EndText();
        Do(audio ? "オーディオの挿入" : "ビデオの挿入", () =>
        {
            XElement ph = null;
            var b = audio ? new Box(Deck.Size.Width / 2 - 32, Deck.Size.Height / 2 - 32, 64, 64) : Spot(ps.Width, ps.Height, out ph);
            var media = Deck.Pkg.AddMedia(data, ext);
            string link = Deck.Pkg.Relate(Part, media, audio ? "audio" : "video"), emb = Deck.Pkg.Relate(Part, media, "http://schemas.microsoft.com/office/2007/relationships/media");
            var e = Shp.NewPicture(Deck.Pkg.Relate(Part, Deck.Pkg.AddMedia(poster, "png"), "image"), b, System.IO.Path.GetFileNameWithoutExtension(f), $"<a:{(audio ? "audio" : "video")}File r:link=\"{link}\"/><p:extLst><p:ext uri=\"{{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}}\"><p14:media xmlns:p14=\"{N.P14}\" r:embed=\"{emb}\"/></p:ext></p:extLst>", "<a:hlinkClick r:id=\"\" action=\"ppaction://media\"/>");
            Fill(ph, e); Put(e);
            Sel.Clear(); Sel.Add(e);
            Anims.SetMedia(Part.Root, e, new Anims.MediaOptions());
        });
    }

    /// <summary>Adds a recording that plays by itself with the slide. Called inside a change.</summary>
    public void AddNarration(Part slide, byte[] wav)
    {
        foreach (var old in Shp.Children(Shp.Tree(slide)).Where(s => Shp.Name(s) == "ナレーション").ToList()) old.Remove();
        var media = Deck.Pkg.AddMedia(wav, ".wav");
        string link = Deck.Pkg.Relate(slide, media, "audio"), emb = Deck.Pkg.Relate(slide, media, "http://schemas.microsoft.com/office/2007/relationships/media");
        var e = Shp.NewPicture(Deck.Pkg.Relate(slide, Deck.Pkg.AddMedia(Imaging.AudioIcon(), "png"), "image"), new Box(Deck.Size.Width - 80, Deck.Size.Height - 80, 48, 48), "ナレーション", $"<a:audioFile r:link=\"{link}\"/><p:extLst><p:ext uri=\"{{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}}\"><p14:media xmlns:p14=\"{N.P14}\" r:embed=\"{emb}\"/></p:ext></p:extLst>");
        Put(e, Shp.Tree(slide));
        Anims.SetMedia(slide.Root, e, new Anims.MediaOptions { Start = "auto", HideWhenStopped = true });
    }

    public void InsertTable(int rows, int cols) => InsertTable(rows, cols, null);

    public void InsertTable(int rows, int cols, string[][] text)
    {
        EndText();
        Do("表の挿入", () =>
        {
            var s = Spot(0, 0, out var ph);
            s.H = Math.Min(s.H, rows * 39); if (ph == null) { s.W = Deck.Size.Width * .7; s.X = (Deck.Size.Width - s.W) / 2; }
            var e = Shp.NewTable(rows, cols, s, "表");
            if (text != null) { var rs = TableView.Rows(Shp.Table(e)); for (int r = 0; r < rows; r++) for (int c = 0; c < Math.Min(cols, text[r].Length); c++) Txt.SetPlain(rs[r].Elements(N.A + "tc").ElementAt(c).Element(N.A + "txBody"), text[r][c]); }
            TableStyles.Ensure(Deck, Shp.DefaultTableStyle);
            Fill(ph, e); Put(e);
            Sel.Clear(); Sel.Add(e);
            AfterText(e);
        });
    }

    public void InsertChart(ChartData d)
    {
        EndText();
        Do("グラフの挿入", () =>
        {
            var p = Charts.Create(Deck, d);
            var b = Spot(0, 0, out var ph);
            var e = Shp.NewChart(Deck.Pkg.Relate(Part, p, "chart"), b, "グラフ");
            Fill(ph, e); Put(e);
            Sel.Clear(); Sel.Add(e);
        });
    }

    public Part ChartOf(XElement e) => e == null ? null : Deck.Pkg.Target(Part, Shp.ChartRel(e));

    public void EditChart(string name, Action<Part> a) { if (ChartOf(One) is Part p) Do(name, () => a(p)); }

    public void InsertTextBox(Box b, bool vertical, bool wrap)
    {
        EndText();
        var e = Shp.NewTextBox(b, "テキスト ボックス", vertical, null, wrap);
        Do("テキスト ボックス", () => { Put(e); Sel.Clear(); Sel.Add(e); AfterText(e); });
        BeginText(e);
    }

    // ---- arranging ---------------------------------------------------------------------------

    public void Delete()
    {
        if (Cells != null && One != null) { Do("セルのクリア", () => EachCell(tc => Txt.SetPlain(tc.Element(N.A + "txBody"), ""))); return; }
        if (Sel.Count == 0) return;
        Do("削除", () =>
        {
            foreach (var e in Sel.ToList())
            {
                // clearing a filled placeholder leaves the empty one
                var ph = Ctx.Ph(Shp.Inner(e));
                var parent = e.Parent;
                e.Remove();
                if (ph != null && Shp.Kind(e) != "sp" && !IsMasterView) Deck.RestorePlaceholder(Part, ph);
                while (parent?.Name == N.P + "grpSp" && !Shp.Children(parent).Skip(1).Any()) parent = Dissolve(parent);
                if (parent?.Name == N.P + "grpSp") Shp.RefitGroup(parent, Ctx);
            }
            Sel.Clear();
            CleanTiming();
        });
    }

    /// <summary>Drops animations of shapes that no longer exist.</summary>
    void CleanTiming()
    {
        if (Part.Root.Element(N.P + "timing") == null) return;
        Anims.Write(Part.Root, Anims.Read(Part.Root));
        var ids = new HashSet<int>(All(Tree).Select(Shp.Id));
        foreach (var c in Part.Root.Descendants().Where(d => d.Name.LocalName is "stCxn" or "endCxn" && !ids.Contains(d.Int("id"))).ToList()) c.Remove();
    }

    XElement Dissolve(XElement g)
    {
        var parent = g.Parent;
        Explode(g);
        return parent;
    }

    /// <summary>Moves the children of a group to its parent and keeps their look.</summary>
    List<XElement> Explode(XElement g)
    {
        var m = Shp.GroupMatrix(g, Ctx);
        var gb = Shp.GetBox(g, Ctx);
        var res = new List<XElement>();
        double sx = Math.Sqrt(m.M11 * m.M11 + m.M12 * m.M12), sy = Math.Sqrt(m.M21 * m.M21 + m.M22 * m.M22);
        foreach (var c in Shp.Children(g).ToList())
        {
            var b = Shp.GetBox(c, Ctx);
            var ct = m.Transform(b.Center);
            bool flip = gb.FlipH ^ gb.FlipV;
            b.W *= sx; b.H *= sy; b.X = ct.X - b.W / 2; b.Y = ct.Y - b.H / 2;
            if (flip) b.Rot = -b.Rot;
            b.Rot += gb.Rot; b.FlipH ^= gb.FlipH; b.FlipV ^= gb.FlipV;
            c.Remove(); g.AddBeforeSelf(c);
            Shp.SetBox(c, b);
            res.Add(c);
        }
        g.Remove();
        return res;
    }

    public void Group()
    {
        var l = Sel.Where(s => s.Parent == Sel[0].Parent && Ctx.Ph(Shp.Inner(s)) == null).OrderBy(s => s.ElementsBeforeSelf().Count()).ToList();
        if (l.Count < 2) { Say("グループ化できる図形を 2 つ以上選んでください（プレースホルダーは対象外です）"); return; }
        Do("グループ化", () =>
        {
            var r = Rect.Empty;
            foreach (var s in l) r.Union(Shp.GetBox(s, Ctx).Bounds);
            var g = Shp.NewGroup(new Box(r.X, r.Y, r.Width, r.Height), "グループ化");
            Shp.SetNv(g, "id", Shp.NextId(Tree));
            Shp.SetNv(g, "name", "グループ化 " + Shp.Id(g));
            l[l.Count - 1].AddAfterSelf(g);
            foreach (var s in l) { s.Remove(); g.Add(s); }
            Sel.Clear(); Sel.Add(g);
            CleanTiming();
        });
    }

    int[] lastUngrouped;

    public void Ungroup()
    {
        var gs = Sel.Where(s => Shp.IsGroup(s) || new Renderer(Deck, Part).DiagramDrawing(s) != null).ToList();
        if (gs.Count == 0) return;
        Do("グループ解除", () =>
        {
            var res = new List<XElement>();
            foreach (var g in gs) res.AddRange(Shp.IsGroup(g) ? Explode(g) : ExplodeDiagram(g));
            Sel.Clear(); Sel.AddRange(res);
            lastUngrouped = res.Select(Shp.Id).ToArray();
            CleanTiming();
        });
    }

    /// <summary>SmartArt becomes a normal group that can be edited here.</summary>
    List<XElement> ExplodeDiagram(XElement frame)
    {
        var dp = new Renderer(Deck, Part).DiagramDrawing(frame);
        var b = Shp.GetBox(frame, Ctx);
        var g = Shp.NewGroup(b, Shp.Name(frame));
        foreach (var s in Diagram.ToShapes(dp.Root.Element(N.DSP + "spTree"))) { Deck.ImportShapeRels(Deck, dp, Part, s); g.Add(s); }
        Shp.SetChildFrame(g, new Rect(0, 0, b.W, b.H));
        Shp.Renumber(new[] { g }, Shp.NextId(Tree));
        frame.ReplaceWith(g);
        return new List<XElement> { g };
    }

    public void Regroup()
    {
        if (lastUngrouped == null) return;
        Reselect(lastUngrouped);
        if (Sel.Count > 1) Group();
    }

    public void Order(string how) => Do("順序の変更", () =>
    {
        var l = Sel.Where(s => s.Parent != null).OrderBy(s => s.ElementsBeforeSelf().Count()).ToList();
        if (how is "back" or "forward") l.Reverse();
        foreach (var s in l)
        {
            var tree = s.Parent;
            if (how == "front") { s.Remove(); var ext = tree.Element(N.P + "extLst"); if (ext != null) ext.AddBeforeSelf(s); else tree.Add(s); }
            else if (how == "back") { var f = Shp.Children(tree).First(); if (f == s) continue; s.Remove(); f.AddBeforeSelf(s); }
            else if (how == "forward") { var n = s.ElementsAfterSelf().FirstOrDefault(Shp.IsShape); if (n == null || Sel.Contains(n)) continue; s.Remove(); n.AddAfterSelf(s); }
            else { var p = s.ElementsBeforeSelf().LastOrDefault(Shp.IsShape); if (p == null || Sel.Contains(p)) continue; s.Remove(); p.AddBeforeSelf(s); }
        }
    });

    /// <summary>Writes a box and lets dependent things follow.</summary>
    public void SetBox(XElement e, Box b) => Shp.SetBox(e, b);

    public void Boxes(string name, Func<XElement, Box, Box> f, string merge = null) => Do(name, () =>
    {
        foreach (var e in Sel) Shp.SetBox(e, f(e, Shp.GetBox(e, Ctx)));
        foreach (var g in Sel.Select(s => s.Parent).Where(p => p.Name == N.P + "grpSp").Distinct().ToList()) Shp.RefitGroup(g, Ctx);
        Reroute(Sel);
    }, merge);

    public void Nudge(double dx, double dy) { if (Sel.Any(s => !Locked(s))) Boxes("移動", (e, b) => { if (!Locked(e)) { b.X += dx; b.Y += dy; } return b; }, "nudge" + string.Join(",", Sel.Select(Shp.Id))); }
    public void Rotate(double by) => Boxes("回転", (_, b) => { b.Rot += by; return b; }, "rotate" + string.Join(",", Sel.Select(Shp.Id)));
    public void FlipH() => Boxes("左右反転", (_, b) => { b.FlipH = !b.FlipH; b.Rot = -b.Rot; return b; });
    public void FlipV() => Boxes("上下反転", (_, b) => { b.FlipV = !b.FlipV; b.Rot = -b.Rot; return b; });

    public bool AlignToSlide;

    public void Align(string how)
    {
        var ctx = Ctx;
        var rs = Sel.ToDictionary(s => s, s => Shp.GetBox(s, ctx).Bounds);
        var all = Rect.Empty;
        if (AlignToSlide || Sel.Count == 1) all = new Rect(Deck.Size); else foreach (var r in rs.Values) all.Union(r);
        if (how is "distH" or "distV")
        {
            bool h = how == "distH";
            var o = Sel.OrderBy(s => h ? rs[s].X : rs[s].Y).ToList();
            double sum = o.Sum(s => h ? rs[s].Width : rs[s].Height), gap = ((h ? all.Width : all.Height) - sum) / (AlignToSlide ? o.Count + 1 : Math.Max(1, o.Count - 1)), at = (h ? all.X : all.Y) + (AlignToSlide ? gap : 0);
            var to = new Dictionary<XElement, double>();
            foreach (var s in o) { to[s] = at; at += (h ? rs[s].Width : rs[s].Height) + gap; }
            Boxes("整列", (e, b) => { if (h) b.X += to[e] - rs[e].X; else b.Y += to[e] - rs[e].Y; return b; });
            return;
        }
        Boxes("配置", (e, b) =>
        {
            var r = rs[e];
            switch (how)
            {
                case "l": b.X += all.X - r.X; break;
                case "c": b.X += all.X + all.Width / 2 - r.X - r.Width / 2; break;
                case "r": b.X += all.Right - r.Right; break;
                case "t": b.Y += all.Y - r.Y; break;
                case "m": b.Y += all.Y + all.Height / 2 - r.Y - r.Height / 2; break;
                default: b.Y += all.Bottom - r.Bottom; break;
            }
            return b;
        });
    }

    // ---- connectors ------------------------------------------------------------------------------

    /// <summary>Connection points of a shape in slide coordinates with their outward direction.</summary>
    public List<(Point P, Vector Out)> Sites(XElement e)
    {
        var b = Shp.GetBox(e, Ctx);
        var chain = Ctx.Chain(Shp.Inner(e));
        var sp = chain.Select(Shp.SpPr).FirstOrDefault(s => s.El(N.A + "prstGeom") != null || s.El(N.A + "custGeom") != null);
        var g = sp == null ? new G(b.W, b.H, Array.Empty<double>()) : ShapeGeo.Build(sp, b.W, b.H);
        var m = Matrix.Identity;
        if (b.FlipH || b.FlipV) m.ScaleAt(b.FlipH ? -1 : 1, b.FlipV ? -1 : 1, b.W / 2, b.H / 2);
        m.Append(b.Matrix); m.Append(Shp.ParentMatrix(e, Ctx));
        var c = m.Transform(new Point(b.W / 2, b.H / 2));
        return ShapeGeo.Sites(g).Select(p =>
        {
            var q = m.Transform(p);
            var d = new Vector((q.X - c.X) / Math.Max(1, b.W), (q.Y - c.Y) / Math.Max(1, b.H));
            return (q, Math.Abs(d.X) >= Math.Abs(d.Y) ? new Vector(Math.Sign(d.X), 0) : new Vector(0, Math.Sign(d.Y)));
        }).ToList();
    }

    /// <summary>Start and end point of a line in slide coordinates.</summary>
    public (Point A, Point B) Ends(XElement cxn)
    {
        var b = Shp.GetBox(cxn, Ctx);
        var m = Matrix.Identity;
        if (b.FlipH || b.FlipV) m.ScaleAt(b.FlipH ? -1 : 1, b.FlipV ? -1 : 1, b.W / 2, b.H / 2);
        m.Append(b.Matrix); m.Append(Shp.ParentMatrix(cxn, Ctx));
        return (m.Transform(new Point(0, 0)), m.Transform(new Point(b.W, b.H)));
    }

    public void SetEnds(XElement cxn, Point a, Point b, Vector outA = default)
    {
        var inv = Shp.ParentMatrix(cxn, Ctx);
        if (inv.HasInverse) { inv.Invert(); a = inv.Transform(a); b = inv.Transform(b); }
        double dx = b.X - a.X, dy = b.Y - a.Y;
        bool bent = Shp.SpPr(cxn).El(N.A + "prstGeom").Str("prst") is string p && (p.StartsWith("bent", StringComparison.Ordinal) || p.StartsWith("curved", StringComparison.Ordinal));
        if (bent && outA.Y != 0 && Math.Abs(dy) > 1)
        {
            // leaves the first shape vertically: the same form, turned by a quarter
            double w = Math.Abs(dy), h = Math.Abs(dx);
            var ct = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            Shp.SetBox(cxn, new Box(ct.X - w / 2, ct.Y - h / 2, w, h) { Rot = dy > 0 ? 90 : 270, FlipV = dy > 0 ? dx > 0 : dx < 0 });
            return;
        }
        Shp.SetBox(cxn, new Box(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(dx), Math.Abs(dy)) { FlipH = dx < 0, FlipV = dy < 0 });
    }

    /// <summary>Connectors follow the shapes they are attached to. Returns the ones that changed.</summary>
    public List<XElement> Reroute(IEnumerable<XElement> moved)
    {
        var ids = new HashSet<int>(moved.SelectMany(m => m.Name == N.P + "grpSp" ? All(m).Concat(new[] { m }) : new[] { m }).Select(Shp.Id));
        var res = new List<XElement>();
        var all = All(Tree).ToList();
        foreach (var c in all.Where(Shp.IsConnector))
        {
            var pr = Shp.Inner(c).Descendants(N.P + "cNvCxnSpPr").FirstOrDefault();
            XElement s = pr.El(N.A + "stCxn"), e = pr.El(N.A + "endCxn");
            if (!(s != null && ids.Contains(s.Int("id")) || e != null && ids.Contains(e.Int("id")))) continue;
            var (a, b) = Ends(c);
            Vector oa = default;
            (Point P, Vector Out)? Site(XElement r) { var t = all.FirstOrDefault(x => Shp.Id(x) == r.Int("id")); if (t == null) return null; var l = Sites(t); return l.Count == 0 ? null : l[Math.Min(l.Count - 1, r.Int("idx"))]; }
            if (s != null && Site(s) is (Point, Vector) x1) { a = x1.Item1; oa = x1.Item2; }
            if (e != null && Site(e) is (Point, Vector) x2) b = x2.Item1;
            SetEnds(c, a, b, oa);
            res.Add(c);
        }
        return res;
    }

    public static void Connect(XElement cxn, bool start, int? id, int idx)
    {
        var pr = Shp.Inner(cxn).Descendants(N.P + "cNvCxnSpPr").First();
        var n = N.A + (start ? "stCxn" : "endCxn");
        pr.Element(n)?.Remove();
        if (id == null) return;
        var e = new XElement(n, new XAttribute("id", id), new XAttribute("idx", idx));
        if (start && pr.Element(N.A + "endCxn") is XElement end) end.AddBeforeSelf(e); else if (start && pr.Element(N.A + "cxnSpLocks") is XElement l) l.AddAfterSelf(e); else pr.Add(e);
    }
}
