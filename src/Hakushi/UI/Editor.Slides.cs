using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>Slides, clipboard and other document wide commands.</summary>
sealed partial class Editor
{
    /// <summary>Slides marked in the thumbnail list or the sorter.</summary>
    public readonly List<Part> SlideSel = new();

    public List<Part> MarkedSlides()
    {
        var l = Slides.Where(SlideSel.Contains).ToList();
        return l.Count > 0 ? l : Slides.Contains(Part) ? new List<Part> { Part } : new List<Part>();
    }

    void Open(Part p) { EndText(); Sel.Clear(); Cells = null; Part = p; SlideSel.Clear(); if (p != null) SlideSel.Add(p); PartChanged?.Invoke(); }

    public void NewSlide(Part layout = null)
    {
        EndText();
        int i = Slides.Count == 0 ? 0 : Index < 0 ? Slides.Count : Index + 1;
        var cur = Index >= 0 ? Deck.LayoutOf(Part) : null;
        layout ??= cur == null || cur.Root.Str("type") == "title" ? Deck.LayoutByType(cur == null && Slides.Count == 0 ? "title" : "obj") : cur;
        Part p = null;
        Do("新しいスライド", () => { p = Deck.AddSlide(i, layout); Open(p); });
    }

    public void DuplicateSlides()
    {
        var l = MarkedSlides();
        if (l.Count == 0) return;
        EndText();
        Do("スライドの複製", () =>
        {
            int at = Slides.IndexOf(l[l.Count - 1]) + 1;
            var made = l.Select((s, k) => Deck.DuplicateSlide(s, at + k)).ToList();
            Open(made[0]); SlideSel.Clear(); SlideSel.AddRange(made);
        });
    }

    public void DeleteSlides()
    {
        var l = MarkedSlides();
        if (l.Count == 0) return;
        EndText();
        Do("スライドの削除", () =>
        {
            int at = Slides.IndexOf(l[0]);
            foreach (var s in l) Deck.DeleteSlide(s);
            var rest = Slides;
            Open(rest.Count == 0 ? Deck.Masters[0] : rest[Math.Min(at, rest.Count - 1)]);
        });
    }

    public void MoveSlides(int to)
    {
        var l = MarkedSlides();
        Do("スライドの移動", () =>
        {
            int before = Slides.Take(to).Count(s => !l.Contains(s));
            foreach (var s in l) Deck.MoveSlide(s, Slides.Count - 1);
            for (int i = 0; i < l.Count; i++) Deck.MoveSlide(l[i], before + i);
        });
    }

    public void ShiftSlides(int d)
    {
        var l = MarkedSlides();
        if (l.Count == 0) return;
        int a = Slides.IndexOf(l[0]), b = Slides.IndexOf(l[l.Count - 1]);
        if (d == int.MinValue) MoveSlides(0);
        else if (d == int.MaxValue) MoveSlides(Slides.Count);
        else if (d < 0 && a > 0) MoveSlides(a - 1); else if (d > 0 && b < Slides.Count - 1) MoveSlides(b + 2);
    }

    public void HideSlides() { var l = MarkedSlides(); if (l.Count > 0) { bool v = !Deck.IsHidden(l[0]); Do(v ? "非表示スライド" : "スライドの表示", () => { foreach (var s in l) Deck.SetHidden(s, v); }); } }
    public void SetLayout(Part layout) { EndText(); Do("レイアウト", () => { foreach (var s in MarkedSlides()) Deck.ApplyLayout(s, layout); Sel.Clear(); }); }
    public void ResetSlides() { EndText(); Do("リセット", () => { foreach (var s in MarkedSlides()) Deck.ResetSlide(s); Sel.Clear(); }); }

    public void Transition(string name, Action<TransitionInfo> edit, bool all = false) => Do(name, () =>
    {
        foreach (var s in all ? Slides : MarkedSlides()) { var t = Transitions.Read(s.Root); edit(t); Transitions.Write(s.Root, t); }
    });

    public void Animate(string name, Action<List<Effect>> edit) => Do(name, () => { var l = Anims.Read(Part.Root); edit(l); Anims.Write(Part.Root, l); });

    public void Background(XElement fill, bool all) => Do("背景", () =>
    {
        foreach (var p in all ? Deck.Masters.Concat(Slides) : IsMasterView ? new List<Part> { Part } : MarkedSlides())
            if (all && p.Root.Name.LocalName == "sld") p.Root.Element(N.P + "cSld").Element(N.P + "bg")?.Remove(); else Deck.SetBackground(p, fill == null ? null : new XElement(fill));
    });

    public void BackgroundPicture(byte[] data, string ext) => Do("背景の図", () => { foreach (var p in IsMasterView ? new List<Part> { Part } : MarkedSlides()) Deck.SetBackground(p, BlipFill(Deck.Pkg.Relate(p, Deck.Pkg.AddMedia(data, ext), "image"))); });

    // ---- clipboard -----------------------------------------------------------------------------

    const string ShapeFormat = "Hakushi.Shapes", SlideFormat = "Hakushi.Slides", TextFormat = "Hakushi.Text";
    int pasteCount;
    Part pasteHome;

    static void ToClipboard(DataObject d)
    {
        // another program may hold the clipboard for a moment
        for (int i = 0; ; i++)
            try { Clipboard.SetDataObject(d, true); return; }
            catch (System.Runtime.InteropServices.COMException) when (i < 8) { System.Threading.Thread.Sleep(30); }
    }

    static IDataObject FromClipboard()
    {
        for (int i = 0; ; i++)
            try { return Clipboard.GetDataObject(); }
            catch (System.Runtime.InteropServices.COMException) when (i < 8) { System.Threading.Thread.Sleep(30); }
    }

    static byte[] Bytes(IDataObject d, string f) => d.GetDataPresent(f) && d.GetData(f) is MemoryStream m ? m.ToArray() : null;

    /// <summary>A small presentation that carries copied shapes together with their pictures and charts.</summary>
    byte[] Carry(IEnumerable<XElement> shapes)
    {
        var d = new Deck(Template.Blank());
        var s = d.AddSlide(0, d.LayoutByType("blank"));
        var tree = Shp.Tree(s);
        Shp.Children(tree).ToList().ForEach(x => x.Remove());
        foreach (var e in shapes)
        {
            var b = Shp.GetBox(e, Ctx);
            var c = new XElement(e);
            if (Shp.Xfrm(e, Ctx)?.Document != e.Document || Ctx.Ph(Shp.Inner(e)) != null) Shp.SetBox(c, b);
            d.ImportShapeRels(Deck, Part, s, c);
            tree.Add(c);
        }
        return d.Pkg.ToBytes();
    }

    public void Copy(bool cut = false)
    {
        var d = new DataObject();
        if (Editing)
        {
            if (Len == 0) return;
            var t = Txt.Plain(Body).Substring(Start, Len).Replace(Txt.Br, '\n').Replace("\n", "\r\n");
            d.SetText(t);
            d.SetData(TextFormat, new XElement("t", Txt.Copy(Body, Start, Len)).ToString(SaveOptions.DisableFormatting));
            ToClipboard(d);
            if (cut) { Type(Start, Len, "", false); View.SyncText(); }
            return;
        }
        if (Cells != null)
        {
            var sb = new StringBuilder();
            for (int r = Cells[0]; r <= Cells[2]; r++) sb.AppendLine(string.Join("\t", Enumerable.Range(Cells[1], Cells[3] - Cells[1] + 1).Select(c => Txt.Plain(TableView.CellAt(Tbl, r, c).Element(N.A + "txBody")).Replace('\n', ' '))));
            d.SetText(sb.ToString());
            ToClipboard(d);
            if (cut) Delete();
            return;
        }
        if (Sel.Count == 0) { CopySlides(cut); return; }
        var l = Sel.OrderBy(s => s.ElementsBeforeSelf().Count()).ToList();
        d.SetData(ShapeFormat, new MemoryStream(Carry(l)));
        d.SetData("PNG", new MemoryStream(Imaging.Png(Picture(l, 2))));
        var text = string.Join("\r\n", l.Select(s => Txt.Plain(Shp.TxBody(s)).Replace("\n", "\r\n")).Where(s => s.Length > 0));
        if (text.Length > 0) d.SetText(text);
        ToClipboard(d);
        pasteCount = cut ? 0 : 1; pasteHome = Part;
        if (cut) Delete();
    }

    public void CopySlides(bool cut)
    {
        var l = MarkedSlides();
        if (l.Count == 0) return;
        var t = new Deck(Template.Blank());
        var def = t.Masters[0];
        for (int i = 0; i < l.Count; i++) t.ImportSlide(Deck, l[i], i, true);
        t.DeleteMaster(def);
        var d = new DataObject();
        d.SetData(SlideFormat, new MemoryStream(t.Pkg.ToBytes()));
        d.SetData("PNG", new MemoryStream(Imaging.Png(Renderer.SlideBitmap(Deck, l[0], 1280))));
        ToClipboard(d);
        if (cut) DeleteSlides();
    }

    /// <summary>Renders some shapes of the slide without background.</summary>
    public BitmapSource Picture(IEnumerable<XElement> shapes, double scale)
    {
        var r = new Renderer(Deck, Part);
        var root = new ContainerVisual();
        var area = Rect.Empty;
        foreach (var s in shapes)
        {
            if (r.Shape(s) is not ShapeVisual v) continue;
            root.Children.Add(new ContainerVisual { Transform = new MatrixTransform(Shp.ParentMatrix(s, Ctx)), Children = { v } });
            area.Union(Shp.SlideBounds(s, Ctx));
        }
        if (area.IsEmpty) area = new Rect(0, 0, 1, 1);
        area.Inflate(6, 6);
        var b = VisualTreeHelper.GetDescendantBounds(root);
        if (!b.IsEmpty) { b.Intersect(new Rect(area.X - 100, area.Y - 100, area.Width + 200, area.Height + 200)); area.Union(b); }
        root.Transform = new TranslateTransform(-area.X, -area.Y);
        return Renderer.ToBitmap(root, area.Size, Math.Min(scale, 8000 / Math.Max(area.Width, area.Height)));
    }

    /// <summary>how: "" (destination theme), keep (source look), text, picture.</summary>
    public void Paste(string how = "")
    {
        var d = FromClipboard();
        if (d == null) return;
        if (Editing)
        {
            if (how == "" && d.GetDataPresent(TextFormat) || how == "keep" && d.GetDataPresent(TextFormat))
            {
                var ps = XElement.Parse((string)d.GetData(TextFormat)).Elements(N.A + "p").ToList();
                Do("貼り付け", () => { if (Len > 0) Txt.Delete(Body, Start, Len); Start = Txt.Paste(Body, Start, ps); Len = 0; AfterText(TextShape); });
                View.SyncText();
                return;
            }
            if (d.GetDataPresent(DataFormats.UnicodeText))
            {
                var t = Clean((string)d.GetData(DataFormats.UnicodeText));
                if (TextCell != null && t.Contains("\t")) { PasteCells(t); return; }
                Type(Start, Len, t, false); View.SyncText();
                return;
            }
        }
        if (how == "picture" && d.GetDataPresent("PNG")) { InsertPicture(Bytes(d, "PNG"), "png"); return; }
        if (how != "text")
        {
            if (Bytes(d, SlideFormat) is byte[] sl) { PasteSlides(sl, how == "keep"); return; }
            if (Bytes(d, ShapeFormat) is byte[] sh) { PasteShapes(sh); return; }
            if (d.GetDataPresent(DataFormats.FileDrop) && d.GetData(DataFormats.FileDrop) is string[] files) { foreach (var f in files) InsertFile(f); return; }
            bool text = d.GetDataPresent(DataFormats.UnicodeText);
            if (text && ((string)d.GetData(DataFormats.UnicodeText)).TrimEnd().Contains("\t")) { PasteTable((string)d.GetData(DataFormats.UnicodeText)); return; }
            if (Bytes(d, "PNG") is byte[] png) { InsertPicture(png, "png"); return; }
            if (!text && d.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is BitmapSource img) { InsertPicture(Imaging.Png(new FormatConvertedBitmap(img, PixelFormats.Bgr32, null, 0)), "png"); return; }
        }
        if (!d.GetDataPresent(DataFormats.UnicodeText)) return;
        var s = Clean((string)d.GetData(DataFormats.UnicodeText));
        if (s.Length == 0) return;
        if (Tbl != null && Cells != null) { PasteCells(s); return; }
        if (s.TrimStart().StartsWith("<svg", StringComparison.OrdinalIgnoreCase)) { InsertPicture(Encoding.UTF8.GetBytes(s), "svg"); return; }
        var e = Shp.NewTextBox(new Box(Deck.Size.Width * .2, Deck.Size.Height * .4, Deck.Size.Width * .6, 40), "テキスト ボックス", false, s.Replace(Txt.Br, '\n'));
        Insert("貼り付け", e);
        Do("貼り付け", () => AfterText(e));
    }

    static string Clean(string s) => new(s.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\v', Txt.Br).Where(c => c >= ' ' || c is '\n' or '\t').ToArray());

    void PasteShapes(byte[] data)
    {
        Deck src;
        using (var ms = new MemoryStream(data)) src = new Deck(Package.Load(ms));
        var from = src.Slides[0];
        if (pasteHome != Part) { pasteHome = Part; pasteCount = 0; }
        double off = pasteCount++ * 16;
        EndText();
        Do("貼り付け", () =>
        {
            Sel.Clear(); Cells = null;
            foreach (var c in Shp.Children(Shp.Tree(from)).ToList())
            {
                var e = new XElement(c);
                Deck.ImportShapeRels(src, from, Part, e);
                if (Shp.Table(e) is XElement t && (string)t.Element(N.A + "tblPr").El(N.A + "tableStyleId") is string id) TableStyles.Ensure(Deck, id);
                // an empty placeholder of the same kind takes the content
                if (Ctx.Ph(Shp.Inner(e)) is XElement ph)
                {
                    var same = Shp.Children(Tree).FirstOrDefault(x => Ctx.Ph(Shp.Inner(x)) is XElement q && (q.Str("type") ?? "obj") == (ph.Str("type") ?? "obj") && Deck.IsEmptyPlaceholder(x));
                    if (same != null) { ph.ReplaceWith(new XElement(Ctx.Ph(same))); same.Remove(); }
                    else if (Ctx.Layout != null && !Shp.Children(Shp.Tree(Ctx.Layout)).Any(x => Ctx.Ph(x) is XElement q && q.Str("type") == ph.Str("type") && q.Str("idx") == ph.Str("idx"))) ph.Remove();
                }
                if (Shp.Xfrm(e, Ctx) != null) { var b = Shp.GetBox(e, Ctx); b.X += off; b.Y += off; Shp.SetBox(e, b); }
                Put(e); Sel.Add(e);
            }
        });
    }

    void PasteSlides(byte[] data, bool keep)
    {
        Deck src;
        using (var ms = new MemoryStream(data)) src = new Deck(Package.Load(ms));
        ImportSlides(src, src.Slides, keep);
    }

    public void ImportSlides(Deck src, IList<Part> slides, bool keep)
    {
        EndText();
        Do("スライドの貼り付け", () =>
        {
            var l = MarkedSlides();
            int at = l.Count == 0 ? Slides.Count : Slides.IndexOf(l[l.Count - 1]) + 1;
            var made = slides.Select((s, i) => Deck.ImportSlide(src, s, at + i, keep)).ToList();
            if (made.Count == 0) return;
            Open(made[0]); SlideSel.Clear(); SlideSel.AddRange(made);
        });
    }

    static string[][] Grid(string s) => s.TrimEnd('\n', '\r').Replace("\r", "").Split('\n').Select(l => l.Split('\t')).ToArray();
    void PasteTable(string s) { var g = Grid(s); InsertTable(Math.Min(75, g.Length), Math.Min(75, g.Max(r => r.Length)), g); }

    void PasteCells(string s)
    {
        var g = Grid(s);
        var a = Range();
        TableDo("貼り付け", (t, _) =>
        {
            for (int r = 0; r < g.Length; r++) for (int c = 0; c < g[r].Length; c++) if (TableView.CellAt(t, a[0] + r, a[1] + c)?.Element(N.A + "txBody") is XElement b) Txt.SetPlain(b, g[r][c]);
            if (Editing) { Start = Txt.Plain(Body).Length; Len = 0; }
        });
    }

    public void Duplicate()
    {
        if (Sel.Count == 0 || Editing && Sel.Count == 0) { DuplicateSlides(); return; }
        EndText();
        Do("複製", () =>
        {
            var l = Sel.OrderBy(s => s.ElementsBeforeSelf().Count()).ToList();
            Sel.Clear();
            foreach (var s in l)
            {
                var b = Shp.GetBox(s, Ctx);
                var e = new XElement(s);
                Deck.ImportShapeRels(Deck, Part, Part, e);
                b.X += dupStep.X; b.Y += dupStep.Y;
                Shp.SetBox(e, b);
                Shp.Renumber(new[] { e }, Shp.NextId(Tree));
                (s.Parent.Elements().Last(Shp.IsShape)).AddAfterSelf(e);
                Sel.Add(e);
            }
        });
    }

    /// <summary>Distance of the next duplicate; follows the last move of a duplicate like PowerPoint does.</summary>
    Vector dupStep = new(16, 16);
    public void LearnStep(Vector v) => dupStep = v;

    /// <summary>Copies the selection in place so that Ctrl+drag moves the copy.</summary>
    public void CloneForDrag()
    {
        var l = Sel.OrderBy(s => s.ElementsBeforeSelf().Count()).ToList();
        Sel.Clear();
        foreach (var s in l)
        {
            var b = Shp.GetBox(s, Ctx);
            var e = new XElement(s);
            Deck.ImportShapeRels(Deck, Part, Part, e);
            Shp.SetBox(e, b);
            Shp.Renumber(new[] { e }, Shp.NextId(Tree));
            s.Parent.Elements().Last(Shp.IsShape).AddAfterSelf(e);
            Sel.Add(e);
        }
    }

    // ---- diagrams and zoom links -------------------------------------------------------------------

    public void InsertDiagram(string kind, string text)
    {
        EndText();
        Do("図表の挿入", () =>
        {
            var b = Spot(0, 0, out var ph);
            var e = Diagram.Build(kind, text, b);
            ph?.Remove();
            Put(e); Sel.Clear(); Sel.Add(e);
        });
    }

    public void ChangeDiagram(string kind, string text, string scheme = null)
    {
        if (One == null || Diagram.Source(One) is not { } src) return;
        Do("図表の変更", () =>
        {
            var e = Diagram.Build(kind ?? src.Kind, text ?? src.Text, Shp.GetBox(One, Ctx), scheme ?? Diagram.Scheme(One));
            int id = Shp.Id(One);
            One.AddAfterSelf(e); One.Remove();
            Shp.Renumber(new[] { e }, Shp.NextId(Tree)); Shp.SetNv(e, "id", id);
            Sel.Clear(); Sel.Add(e);
        });
    }

    /// <summary>Thumbnail pictures that jump to slides.</summary>
    public void InsertZoom(IList<Part> targets)
    {
        EndText();
        Do("ズーム", () =>
        {
            Sel.Clear();
            int n = targets.Count, cols = (int)Math.Ceiling(Math.Sqrt(n));
            double w = Math.Min(Deck.Size.Width * .8 / cols - 20, Deck.Size.Width / 3), h = w * Deck.Size.Height / Deck.Size.Width, x0 = (Deck.Size.Width - cols * (w + 20) + 20) / 2, y0 = (Deck.Size.Height - ((n + cols - 1) / cols) * (h + 20) + 20) / 2;
            for (int i = 0; i < n; i++)
            {
                var img = Imaging.Png(Renderer.SlideBitmap(Deck, targets[i], 960));
                var e = Shp.NewPicture(Deck.Pkg.Relate(Part, Deck.Pkg.AddMedia(img, "png"), "image"), new Box(x0 + i % cols * (w + 20), y0 + i / cols * (h + 20), w, h), "スライド ズーム");
                Shp.NvPr(e).Add(LinkElement(null, targets[i], null, null));
                Shp.SetNv(e, "descr", "スライド " + (Slides.IndexOf(targets[i]) + 1) + " へ");
                X.InsertOrdered(Shp.SpPr(e), Shp.Frag("<a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"BFBFBF\"/></a:solidFill></a:ln>"), X.SpPrOrder);
                Put(e); Sel.Add(e);
            }
        });
    }

    /// <summary>One slide per picture (or two / four), as the photo album command does.</summary>
    public void PhotoAlbum(string[] files, int per, bool captions)
    {
        Do("フォト アルバム", () =>
        {
            int at = Slides.Count;
            Part first = null;
            for (int i = 0; i < files.Length; i += per)
            {
                var s = Deck.AddSlide(at++, Deck.LayoutByType("blank"));
                first ??= s;
                int n = Math.Min(per, files.Length - i), cols = per == 1 ? 1 : 2, rows = per > 2 ? 2 : 1;
                double cw = Deck.Size.Width / cols, ch = Deck.Size.Height / rows;
                for (int k = 0; k < n; k++)
                {
                    var f = files[i + k];
                    var data = File.ReadAllBytes(f);
                    var img = ImageStore.FromBytes(data);
                    double cap = captions ? 40 : 0, m = per == 1 ? 24 : 16, z = Math.Min((cw - 2 * m) / img.Width, (ch - 2 * m - cap) / img.Height), w = img.Width * z, h = img.Height * z, x = cw * (k % cols) + (cw - w) / 2, y = ch * (k / cols) + (ch - cap - h) / 2;
                    Put(Shp.NewPicture(Deck.Pkg.Relate(s, Deck.Pkg.AddMedia(data, System.IO.Path.GetExtension(f)), "image"), new Box(x, y, w, h), System.IO.Path.GetFileNameWithoutExtension(f)), Shp.Tree(s));
                    if (captions) { var t = Shp.NewTextBox(new Box(cw * (k % cols) + m, y + h + 4, cw - 2 * m, 36), "キャプション", false, System.IO.Path.GetFileNameWithoutExtension(f)); Txt.FormatParas(Shp.TxBody(t), 0, 999, p => p.Set("algn", "ctr")); Put(t, Shp.Tree(s)); }
                }
            }
            if (first != null) Open(first);
        });
    }

    /// <summary>Adds slides from an indented text outline.</summary>
    public void FromOutline(string text)
    {
        Do("アウトラインからスライド", () =>
        {
            Part cur = null, first = null;
            var body = new List<(int Level, string Text)>();
            void Flush()
            {
                if (cur == null || body.Count == 0) return;
                var ph = Shp.Children(Shp.Tree(cur)).FirstOrDefault(s => Ctx.PhType(s) is "obj" or "body");
                if (ph == null) return;
                var b = Shp.TxBody(ph);
                b.Elements(N.A + "p").Remove();
                foreach (var l in body) { var p = Txt.Para(l.Text); if (l.Level > 0) Txt.PPr(p).Set("lvl", X.S((long)Math.Min(8, l.Level))); b.Add(p); }
                body.Clear();
            }
            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                if (raw.Trim().Length == 0) continue;
                var line = raw.Replace("    ", "\t");
                int lv = line.Length - line.TrimStart('\t').Length;
                var m = System.Text.RegularExpressions.Regex.Match(line, @"^(#+)\s+(.*)$");
                if (m.Success) { lv = m.Groups[1].Length <= 2 ? 0 : 1; line = m.Groups[2].Value; }
                else { var li = System.Text.RegularExpressions.Regex.Match(line, @"^(\s*)[-*+・]\s*(.*)$"); if (li.Success) { lv = 1 + li.Groups[1].Value.Replace("\t", "  ").Length / 2; line = li.Groups[2].Value; } }
                if (lv == 0)
                {
                    Flush();
                    cur = Deck.AddSlide(Slides.Count, Deck.LayoutByType("obj"));
                    first ??= cur;
                    var t = Shp.Children(Shp.Tree(cur)).FirstOrDefault(s => Ctx.PhType(s) is "title");
                    if (t != null) Txt.SetPlain(Shp.TxBody(t), line.Trim());
                }
                else if (cur != null) body.Add((lv - 1, line.Trim()));
            }
            Flush();
            if (first != null) Open(first);
        });
    }
}

/// <summary>User preferences kept in a small text file.</summary>
static class Settings
{
    static readonly Dictionary<string, string> map = Load();
    static string FileName => Path.Combine(Log.Folder, "settings.txt");

    static Dictionary<string, string> Load()
    {
        var d = new Dictionary<string, string>();
        try { if (File.Exists(FileName)) foreach (var l in File.ReadAllLines(FileName)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); } }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return d;
    }

    public static string Get(string k, string def = "") => map.TryGetValue(k, out var v) ? v : def;
    public static bool Get(string k, bool def) => map.TryGetValue(k, out var v) ? v == "1" : def;

    /// <summary>A copy of all settings, and putting one back (tests).</summary>
    internal static Dictionary<string, string> Copy() => new(map);
    internal static void Restore(Dictionary<string, string> d)
    {
        map.Clear(); foreach (var kv in d) map[kv.Key] = kv.Value;
        try { Directory.CreateDirectory(Log.Folder); File.WriteAllLines(FileName, map.Select(m => m.Key + "=" + m.Value)); }
        catch (IOException ex) { Log.Write(ex); }
        catch (UnauthorizedAccessException ex) { Log.Write(ex); }
    }

    public static void Set(string k, object v)
    {
        var s = v is bool b ? b ? "1" : "0" : Convert.ToString(v, X.Inv).Replace("\r", "").Replace("\n", "");
        if (map.TryGetValue(k, out var o) && o == s) return;
        map[k] = s;
        try { Directory.CreateDirectory(Log.Folder); File.WriteAllLines(FileName, map.Select(m => m.Key + "=" + m.Value)); }
        catch (IOException ex) { Log.Write(ex); }
        catch (UnauthorizedAccessException ex) { Log.Write(ex); }
    }

    public static bool AutoCorrect => Get("autocorrect", true);
    public static string Author => Get("author", Environment.UserName);

    public static List<string> Recent => Get("recent").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToList();
    public static void AddRecent(string path) { var l = Recent; l.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)); l.Insert(0, path); Set("recent", string.Join("|", l.Take(15))); }
}
