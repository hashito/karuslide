using System.Windows.Controls;
using System.Windows.Input;

namespace Hakushi;

/// <summary>Mouse work on the canvas.</summary>
sealed partial class SlideView
{
    /// <summary>A running mouse operation.</summary>
    sealed class Drag { public Action<Point, ModifierKeys> Move; public Action<bool> End; public Point From; public bool Started, Immediate; }

    Drag drag;
    ViewState before;
    List<Point> hoverSites;
    XElement crop, nodeShape;

    bool Near(Point a, Point b, double r = 8) => (a - b).Length <= r;

    void Begin(Point at, Action<Point, ModifierKeys> move, Action<bool> end, bool immediate = false)
    {
        drag = new Drag { From = at, Move = move, End = end, Immediate = immediate, Started = immediate };
        before = E.Mark();
        last = at;
        if (!scripted) CaptureMouse();
    }

    void CancelDrag()
    {
        drag = null; snaps.Clear(); band = Rect.Empty; hint = null; hoverSites = null; draft.Clear();
        ReleaseMouseCapture();
        E.Cancel();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) { if (drag != null) CancelDrag(); base.OnLostMouseCapture(e); }

    Point last;
    bool scripted;

    /// <summary>Presses, moves and releases the left button without the real mouse, for tests.</summary>
    internal void Script(Point from, Point? to = null, ModifierKeys mod = 0, int clicks = 1)
    {
        scripted = true;
        try
        {
            Press(ToView(from), from, mod, clicks);
            if (to is Point t) { Point a = ToView(from), b = ToView(t); for (int i = 1; i <= 8; i++) Hover(a + (b - a) * i / 8, mod); }
            Release();
        }
        finally { scripted = false; }
    }

    internal bool Script(Key k, bool ctrl = false, bool shift = false) { if (k == Key.Escape) { Escape(); return true; } return E.Editing ? TextKey(k, ctrl, shift) : ShapeKey(k, ctrl, shift); }

    protected override void OnMouseMove(MouseEventArgs e) => Hover(e.GetPosition(this), Keyboard.Modifiers);

    void Hover(Point p, ModifierKeys mod)
    {
        last = p;
        if (drag != null)
        {
            if (!drag.Started && (p - drag.From).Length < 4) return;
            drag.Started = true;
            drag.Move(p, mod);
            Overlay();
            return;
        }
        if (tool is "poly" or "curve" && draft.Count > 0) { if (draft.Count > 1) draft[draft.Count - 1] = ToSlide(p); Overlay(); return; }
        if (tool?.StartsWith("line:", StringComparison.Ordinal) == true) { Sites(ToSlide(p)); Overlay(); return; }
        if (tool != null) return;
        Cursor = CursorAt(p);
        if (InsertIcons().Any()) Overlay();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e) => Release();

    void Release()
    {
        if (drag == null) return;
        var d = drag; drag = null;
        snaps.Clear(); band = Rect.Empty; hint = null; hoverSites = null;
        ReleaseMouseCapture();
        Ui.Guard(() => d.End(d.Started));
        Overlay();
    }

    static Cursor SizeCursor(Vector v)
    {
        double a = (Math.Atan2(v.Y, v.X) * 180 / Math.PI + 360 + 22.5) % 180;
        return a < 45 ? Cursors.SizeWE : a < 90 ? Cursors.SizeNWSE : a < 135 ? Cursors.SizeNS : Cursors.SizeNESW;
    }

    Cursor CursorAt(Point p)
    {
        if (InsertIcons().Any(i => i.R.Contains(p))) return Cursors.Hand;
        if (nodes != null) return NodeAt(p) != null ? Cursors.SizeAll : Cursors.Cross;
        foreach (var s in crop != null ? new List<XElement> { crop } : E.Sel)
        {
            if (Editor.Locked(s) || s.Document == null) continue;
            if (Shp.IsLine(s) && E.Sel.Count == 1) { var (a, b) = E.Ends(s); if (Near(p, ToView(a)) || Near(p, ToView(b))) return Cursors.Cross; continue; }
            if (AdjustHandles(s).Any(h => Near(p, h.P))) return Cursors.Hand;
            if (crop == null && CanRotate(s) && Near(p, RotateHandle(s))) return Cursors.Hand;
            foreach (var h in Handles(s)) if (Near(p, h.P)) { var m = ShapeMatrix(s); return SizeCursor(m.Transform(new Vector(h.X, h.Y))); }
        }
        if (crop != null) return Cursors.SizeAll;
        if (E.One != null && Find(E.One)?.Table is TableView t && TableEdge(p, t) is (int, int) te) return te.Item1 == 0 ? Cursors.SizeWE : Cursors.SizeNS;
        if (ShowGuides && GuideAt(p) is (int, int) g) return g.Item1 == 0 ? Cursors.SizeWE : Cursors.SizeNS;
        var hit = HitAll(ToSlide(p), true).FirstOrDefault();
        if (hit == null) return null;
        if (E.TextShape == hit && !OnBorder(hit, p) || Shp.Table(hit) != null && !OnBorder(hit, p) || Deck.IsEmptyPlaceholder(hit) && !OnBorder(hit, p)) return Cursors.IBeam;
        return Cursors.SizeAll;
    }

    bool OnBorder(XElement s, Point p)
    {
        var m = ShapeToView(s);
        if (!m.HasInverse) return false;
        m.Invert();
        var b = Shp.GetBox(s, E.Ctx);
        var q = m.Transform(p);
        double t = 5 / Zoom;
        return q.X < t || q.Y < t || q.X > b.W - t || q.Y > b.H - t;
    }

    (int Kind, int Index)? GuideAt(Point p)
    {
        for (int i = 0; i < GuideX.Count; i++) if (Math.Abs(ToView(new Point(GuideX[i], 0)).X - p.X) < 4) return (0, i);
        for (int i = 0; i < GuideY.Count; i++) if (Math.Abs(ToView(new Point(0, GuideY[i])).Y - p.Y) < 4) return (1, i);
        return null;
    }

    // ---- press -----------------------------------------------------------------------------------

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        var sp = ToSlide(p);
        var mod = Keyboard.Modifiers;
        TakeFocus();
        e.Handled = true;
        if (drag != null) return;
        if (e.ChangedButton == MouseButton.Middle) { var sv = Parent as ScrollViewer; if (sv != null) { double hx = sv.HorizontalOffset, vy = sv.VerticalOffset; var s0 = e.GetPosition(sv); Begin(p, (_, _) => { var n = Mouse.GetPosition(sv); sv.ScrollToHorizontalOffset(hx - n.X + s0.X); sv.ScrollToVerticalOffset(vy - n.Y + s0.Y); }, _ => { }); } return; }
        if (e.ChangedButton == MouseButton.Right)
        {
            if (tool != null) { if (draft.Count > 1) FinishDraft(false); else Tool = null; return; }
            var h = HitAll(sp, false).FirstOrDefault();
            if (E.Editing && E.TextShape == HitAll(sp, true).FirstOrDefault() && E.TextCell == CellAt(E.TextShape, p)?.Tc) { int i = IndexAt(p); if (i < E.Start || i > E.Start + E.Len) MoveCaret(i, false); }
            else if (h == null) E.Select(Enumerable.Empty<XElement>());
            else if (!(E.Cells != null && E.One == h) && !E.Sel.Contains(h) && !E.Sel.Contains(HitAll(sp, true).FirstOrDefault())) E.Select(h);
            Menu?.Invoke(p);
            return;
        }
        if (e.ChangedButton != MouseButton.Left) return;
        Ui.Guard(() => Press(p, sp, mod, e.ClickCount));
    }

    void Press(Point p, Point sp, ModifierKeys mod, int clicks)
    {
        if (tool != null) { ToolPress(p, sp, clicks); return; }
        if (nodes != null) { NodePress(p, sp, mod); return; }
        if (crop != null) { CropPress(p); return; }
        foreach (var (r, icon, s) in InsertIcons()) if (r.Contains(p)) { E.Select(s); PlaceholderClick?.Invoke(icon, s); return; }
        if (Marks && !E.IsMasterView) foreach (var c in Comments.Read(E.Deck, E.Part)) { var q = ToView(c.Pos); if (new Rect(q.X, q.Y, 20, 19).Contains(p)) { CommentClick?.Invoke(c); return; } }

        bool ctrl = (mod & ModifierKeys.Control) != 0, shift = (mod & ModifierKeys.Shift) != 0;

        foreach (var s in E.Sel.ToList())
        {
            if (Editor.Locked(s)) continue;
            if (Shp.IsLine(s) && E.Sel.Count == 1)
            {
                var (a, b) = E.Ends(s);
                if (Near(p, ToView(a))) { DragEnd(p, s, true); return; }
                if (Near(p, ToView(b))) { DragEnd(p, s, false); return; }
            }
            foreach (var (hp, h) in AdjustHandles(s)) if (Near(p, hp)) { DragAdjust(p, s, h); return; }
            if (Shp.IsLine(s)) continue;
            if (CanRotate(s) && Near(p, RotateHandle(s), 9)) { DragRotate(p, s); return; }
            foreach (var h in Handles(s)) if (Near(p, h.P)) { DragSize(p, s, h.X, h.Y); return; }
        }

        if (E.One != null && Find(E.One)?.Table is TableView tv && TableEdge(p, tv) is (int, int) te) { DragEdge(p, tv, te.Item1, te.Item2); return; }

        // text of the shape being edited
        var deep = HitAll(sp, true).FirstOrDefault();
        if (E.Editing && deep == E.TextShape && !OnBorder(deep, p) && !ctrl)
        {
            var c = CellAt(deep, p);
            if (E.TextCell == null || c?.Tc == E.TextCell) { PressText(p, clicks, shift); return; }
        }
        if (deep != null && Shp.Table(deep) != null && !OnBorder(deep, p) && !ctrl && !shift) { PressCell(p, deep); return; }

        var hit = HitAll(sp, false).FirstOrDefault();
        if (hit == null)
        {
            if (ShowGuides && GuideAt(p) is (int, int) g) { DragGuide(p, g.Item1, g.Item2, ctrl); return; }
            if (!shift && !ctrl) E.Select(Enumerable.Empty<XElement>());
            Band(p, shift || ctrl);
            return;
        }

        // a click inside a selected group reaches its member
        bool inGroup = hit != deep && deep != null;
        var target = inGroup && (E.Sel.Contains(deep) || E.Sel.Any(x => x.Parent == deep.Parent && x != hit)) ? deep : hit;
        if (clicks == 2) { DoubleClick(deep ?? hit, p); return; }
        bool was = E.Sel.Contains(target), groupWas = inGroup && E.Sel.Contains(hit);
        if (shift || ctrl && !was) { if (!(ctrl && !was && E.Sel.Count == 0)) { E.Toggle(target); if (!E.Sel.Contains(target)) return; was = true; } else E.Select(target); }
        else if (!was) E.Select(target);
        else if (E.Editing) { E.EndText(); if (!E.Sel.Contains(target) && target.Parent != null) E.Select(target); }
        DragMove(p, ctrl, () =>
        {
            if (shift || ctrl) return;
            if (groupWas) { E.Select(deep); return; }
            if (E.Sel.Count > 1) { E.Select(target); return; }
            var v = Find(target);
            if (v?.Text == null || Shp.Kind(target) != "sp" || OnBorder(target, p)) return;
            // a click on text starts editing there
            var m = ShapeToView(target); m.Invert();
            var tb = v.Text.TextBounds();
            bool empty = Txt.Plain(Shp.TxBody(target)).Length == 0, ph = Deck.IsEmptyPlaceholder(target);
            if (ph || !empty && (tb.Contains(m.Transform(p)) || !v.Filled) || was && !empty && Ctx.Ph(target) != null) { E.BeginText(target); MoveCaret(IndexAt(p), false); }
        });
    }

    void DoubleClick(XElement s, Point p)
    {
        if (Shp.Kind(s) == "sp") { E.Select(s); E.BeginText(s); MoveCaret(IndexAt(p), false); PressText(p, 2, false); return; }
        E.Select(s);
        DoubleClicked?.Invoke(s);
    }

    public event Action<XElement> DoubleClicked;

    void PressText(Point p, int clicks, bool extend)
    {
        int i = IndexAt(p);
        var s = Txt.Plain(E.Body);
        if (clicks == 2) { int a = Math.Max(0, Word(s, Math.Min(s.Length, i + 1), -1)), b = Math.Max(a, Word(s, a, 1)); while (b > a && s[b - 1] == ' ') b--; MoveCaret(a, false); MoveCaret(b, true); return; }
        if (clicks >= 3) { int a = i > 0 ? s.LastIndexOf('\n', i - 1) + 1 : 0, b = s.IndexOf('\n', Math.Min(i, s.Length)); MoveCaret(a, false); MoveCaret(b < 0 ? s.Length : b, true); return; }
        MoveCaret(i, extend);
        Begin(p, (q, _) => MoveCaret(IndexAt(q), true), _ => { }, true);
    }

    // ---- tables ---------------------------------------------------------------------------------------

    TableView.Cell CellAt(XElement s, Point p)
    {
        var t = Find(s)?.Table;
        if (t == null) return null;
        var m = ShapeToView(s); m.Invert();
        return t.At(m.Transform(p));
    }

    (int Kind, int Index)? TableEdge(Point p, TableView t)
    {
        var m = ShapeToView(E.One); m.Invert();
        var q = m.Transform(p);
        double d = 4 / Zoom;
        if (q.Y > 0 && q.Y < t.Height) for (int i = 1; i < t.X.Length; i++) if (Math.Abs(q.X - t.X[i]) < d) return (0, i);
        if (q.X > 0 && q.X < t.Width) for (int i = 1; i < t.Y.Length; i++) if (Math.Abs(q.Y - t.Y[i]) < d) return (1, i);
        return null;
    }

    void DragEdge(Point p, TableView t, int kind, int i)
    {
        var s = E.One;
        var tbl = E.Tbl;
        var cols = tbl.Element(N.A + "tblGrid").Elements().ToList();
        var rows = TableView.Rows(tbl);
        double a = kind == 0 ? t.X[i] - t.X[i - 1] : t.Y[i] - t.Y[i - 1], b = kind == 0 && i < cols.Count ? t.X[i + 1] - t.X[i] : 0;
        Begin(p, (q, mod) =>
        {
            double d = (kind == 0 ? q.X - p.X : q.Y - p.Y) / Zoom;
            if (kind == 0)
            {
                bool only = i >= cols.Count || (mod & ModifierKeys.Shift) != 0;
                d = Math.Max(8 - a, only ? d : Math.Min(b - 8, d));
                cols[i - 1].Set("w", X.S(X.ToEmu(a + d)));
                if (!only) cols[i].Set("w", X.S(X.ToEmu(b - d)));
            }
            else rows[i - 1].Set("h", X.S(X.ToEmu(Math.Max(4, a + d))));
            E.AfterText(s);
            RefreshShape(s);
        }, ok => { if (ok) E.Finish(kind == 0 ? "列の幅" : "行の高さ", before); });
    }

    void PressCell(Point p, XElement s)
    {
        var c = CellAt(s, p);
        if (c == null) { E.Select(s); return; }
        if (!E.Sel.Contains(s) || E.Sel.Count > 1) E.Select(s);
        E.BeginText(s, c.Tc, 0);
        MoveCaret(IndexAt(p), false);
        Begin(p, (q, _) =>
        {
            var d = CellAt(s, q);
            if (d == null || d == c && E.Cells == null || d.Tc == c.Tc && E.Cells == null) { if (E.Editing) MoveCaret(IndexAt(q), true); return; }
            if (E.Editing) E.EndText();
            var l = new[] { c, d };
            E.Cells = new[] { l.Min(x => x.Row), l.Min(x => x.Col), l.Max(x => x.Row + x.RowSpan - 1), l.Max(x => x.Col + x.ColSpan - 1) };
        }, _ => { if (E.Cells != null) E.SelectText(0, 0); });
    }

    // ---- moving --------------------------------------------------------------------------------------------

    void Band(Point p, bool add)
    {
        var from = ToSlide(p);
        Begin(p, (q, _) => band = new Rect(from, ToSlide(q)), ok =>
        {
            if (!ok) return;
            var r = new Rect(from, ToSlide(last));
            var l = Shp.Children(E.Tree).Where(s => !Shp.Hidden(s) && !Editor.Locked(s) && r.Contains(Shp.SlideBounds(s, E.Ctx))).ToList();
            E.Select(add ? E.Sel.Concat(l.Where(x => !E.Sel.Contains(x))).ToList() : l);
        });
    }

    void DragGuide(Point p, int kind, int i, bool copy)
    {
        var l = kind == 0 ? GuideX : GuideY;
        if (copy) { l.Add(l[i]); i = l.Count - 1; }
        Begin(p, (q, _) => { var s = ToSlide(q); l[i] = Math.Round(kind == 0 ? s.X : s.Y); hint = (((kind == 0 ? l[i] - E.Deck.Size.Width / 2 : l[i] - E.Deck.Size.Height / 2)) / 96 * 2.54).ToString("0.00", X.Inv) + " cm"; },
            _ => { double max = kind == 0 ? E.Deck.Size.Width : E.Deck.Size.Height; if (l[i] < 0 || l[i] > max) l.RemoveAt(i); });
    }

    void DragMove(Point p, bool copy, Action click)
    {
        Dictionary<XElement, Box> start = null;
        Rect all = Rect.Empty;
        Vector moved = default;
        bool copied = false;
        Begin(p, (q, mod) =>
        {
            if (start == null)
            {
                if (E.Sel.All(Editor.Locked)) return;
                if (copy || (Keyboard.Modifiers & ModifierKeys.Control) != 0) { E.CloneForDrag(); copied = true; Rebuild(); }
                start = E.Sel.Where(s => !Editor.Locked(s)).ToDictionary(s => s, s => Shp.GetBox(s, E.Ctx));
                foreach (var s in start.Keys) all.Union(Shp.SlideBounds(s, E.Ctx));
            }
            var d = (q - p) / Zoom;
            if ((mod & ModifierKeys.Shift) != 0) { if (Math.Abs(d.X) > Math.Abs(d.Y)) d.Y = 0; else d.X = 0; }
            d = SnapMove(all, d, (mod & ModifierKeys.Alt) != 0);
            moved = d;
            foreach (var s in start)
            {
                var b = s.Value;
                var v = d;
                if (s.Key.Parent.Name == N.P + "grpSp") { var m = Shp.ParentMatrix(s.Key, E.Ctx); m.Invert(); v = m.Transform(d); }
                b.X += v.X; b.Y += v.Y;
                Shp.SetBox(s.Key, b);
                if (Shp.IsConnector(s.Key) && start.Count == 1) { Editor.Connect(s.Key, true, null, 0); Editor.Connect(s.Key, false, null, 0); }
            }
            Redraw(start.Keys);
        }, ok =>
        {
            if (!ok || start == null) { click(); return; }
            foreach (var g in start.Keys.Select(s => s.Parent).Where(x => x?.Name == N.P + "grpSp").Distinct().ToList()) Shp.RefitGroup(g, E.Ctx);
            E.LearnStep(copied ? moved : new Vector(16, 16));
            E.Finish(copied ? "コピー" : "移動", before);
        });
    }

    void Redraw(IEnumerable<XElement> l)
    {
        var all = l.Concat(E.Reroute(l)).Select(Top).Distinct().ToList();
        foreach (var s in all) RefreshShape(s);
    }

    /// <summary>Edges and centres a moved rectangle can catch on.</summary>
    void Lines(out List<(double V, double A, double B)> xs, out List<(double V, double A, double B)> ys)
    {
        xs = new(); ys = new();
        var z = E.Deck.Size;
        if (ShowGuides) { foreach (var x in GuideX) xs.Add((x, 0, z.Height)); foreach (var y in GuideY) ys.Add((y, 0, z.Width)); }
        if (!Smart) return;
        xs.Add((0, 0, z.Height)); xs.Add((z.Width / 2, 0, z.Height)); xs.Add((z.Width, 0, z.Height));
        ys.Add((0, 0, z.Width)); ys.Add((z.Height / 2, 0, z.Width)); ys.Add((z.Height, 0, z.Width));
        foreach (var s in Shp.Children(E.Tree))
        {
            if (Shp.Hidden(s) || E.Sel.Contains(s) || E.Sel.Any(x => x.Ancestors().Contains(s)) || Shp.IsConnector(s)) continue;
            var r = Shp.SlideBounds(s, E.Ctx);
            xs.Add((r.X, r.Y, r.Bottom)); xs.Add((r.X + r.Width / 2, r.Y, r.Bottom)); xs.Add((r.Right, r.Y, r.Bottom));
            ys.Add((r.Y, r.X, r.Right)); ys.Add((r.Y + r.Height / 2, r.X, r.Right)); ys.Add((r.Bottom, r.X, r.Right));
        }
    }

    Vector SnapMove(Rect r, Vector d, bool off)
    {
        snaps.Clear();
        if (off) return d;
        var t = Rect.Offset(r, d);
        if (SnapGrid) { d.X += Math.Round(t.X / GridStep) * GridStep - t.X; d.Y += Math.Round(t.Y / GridStep) * GridStep - t.Y; }
        Lines(out var xs, out var ys);
        double lim = 6 / Zoom;
        double bx = lim, by = lim, sx = 0, sy = 0;
        foreach (var x in xs) foreach (var v in new[] { t.X, t.X + t.Width / 2, t.Right }) if (Math.Abs(x.V - v) < Math.Abs(bx)) { bx = x.V - v; sx = bx; }
        foreach (var y in ys) foreach (var v in new[] { t.Y, t.Y + t.Height / 2, t.Bottom }) if (Math.Abs(y.V - v) < Math.Abs(by)) { by = y.V - v; sy = by; }
        if (Math.Abs(bx) < lim) d.X += sx; if (Math.Abs(by) < lim) d.Y += sy;
        if (Smart) Spacing(r, ref d, lim, Math.Abs(bx) < lim, Math.Abs(by) < lim);
        t = Rect.Offset(r, d);
        foreach (var x in xs) foreach (var v in new[] { t.X, t.X + t.Width / 2, t.Right }) if (Math.Abs(x.V - v) < .05) snaps.Add((new Point(x.V, Math.Min(x.A, t.Y)), new Point(x.V, Math.Max(x.B, t.Bottom))));
        foreach (var y in ys) foreach (var v in new[] { t.Y, t.Y + t.Height / 2, t.Bottom }) if (Math.Abs(y.V - v) < .05) snaps.Add((new Point(Math.Min(y.A, t.X), y.V), new Point(Math.Max(y.B, t.Right), y.V)));
        return d;
    }

    /// <summary>Equal gaps to the neighbours on both sides.</summary>
    void Spacing(Rect r, ref Vector d, double lim, bool hasX, bool hasY)
    {
        var t = Rect.Offset(r, d);
        var l = Shp.Children(E.Tree).Where(s => !E.Sel.Contains(s) && !Shp.Hidden(s) && !Shp.IsConnector(s)).Select(s => Shp.SlideBounds(s, E.Ctx)).ToList();
        if (!hasX)
        {
            var row = l.Where(o => o.Bottom > t.Y && o.Y < t.Bottom).ToList();
            var a = row.Where(o => o.Right <= t.X + lim).OrderByDescending(o => o.Right).Cast<Rect?>().FirstOrDefault(); var b = row.Where(o => o.X >= t.Right - lim).OrderBy(o => o.X).Cast<Rect?>().FirstOrDefault();
            if (a is Rect p && b is Rect q) { double v = (p.Right + q.X - t.Width) / 2 - t.X; if (Math.Abs(v) < lim) { d.X += v; double y = t.Y + t.Height / 2; snaps.Add((new Point(p.Right, y), new Point(q.X, y))); } }
        }
        if (!hasY)
        {
            var col = l.Where(o => o.Right > t.X && o.X < t.Right).ToList();
            var a = col.Where(o => o.Bottom <= t.Y + lim).OrderByDescending(o => o.Bottom).Cast<Rect?>().FirstOrDefault(); var b = col.Where(o => o.Y >= t.Bottom - lim).OrderBy(o => o.Y).Cast<Rect?>().FirstOrDefault();
            if (a is Rect p && b is Rect q) { double v = (p.Bottom + q.Y - t.Height) / 2 - t.Y; if (Math.Abs(v) < lim) { d.Y += v; double x = t.X + t.Width / 2; snaps.Add((new Point(x, p.Bottom), new Point(x, q.Y))); } }
        }
    }

    Point SnapPoint(Point p, bool off)
    {
        if (off) return p;
        if (SnapGrid) p = new Point(Math.Round(p.X / GridStep) * GridStep, Math.Round(p.Y / GridStep) * GridStep);
        Lines(out var xs, out var ys);
        double lim = 6 / Zoom;
        foreach (var x in xs.OrderBy(x => Math.Abs(x.V - p.X)).Take(1)) if (Math.Abs(x.V - p.X) < lim) { p.X = x.V; snaps.Add((new Point(x.V, Math.Min(x.A, p.Y)), new Point(x.V, Math.Max(x.B, p.Y)))); }
        foreach (var y in ys.OrderBy(y => Math.Abs(y.V - p.Y)).Take(1)) if (Math.Abs(y.V - p.Y) < lim) { p.Y = y.V; snaps.Add((new Point(Math.Min(y.A, p.X), y.V), new Point(Math.Max(y.B, p.X), y.V))); }
        return p;
    }

    // ---- size, rotation, adjust handles ------------------------------------------------------------------------

    static bool KeepsAspect(XElement s) => Shp.Kind(s) == "pic" || Shp.Inner(s).Descendants().Any(d => d.Name.LocalName.EndsWith("Locks", StringComparison.Ordinal) && d.Bool("noChangeAspect"));

    /// <summary>New frame after dragging the handle (hx, hy) to a point given in the parent space of the shape.</summary>
    public static Box Resize(Box b, int hx, int hy, Point to, bool ratio, bool center)
    {
        var inv = b.Matrix; inv.Invert();
        var q = inv.Transform(to);
        double w = hx == 0 ? b.W : center ? Math.Abs(q.X - b.W / 2) * 2 * Math.Sign(hx * (q.X - b.W / 2)) : hx > 0 ? q.X : b.W - q.X;
        double h = hy == 0 ? b.H : center ? Math.Abs(q.Y - b.H / 2) * 2 * Math.Sign(hy * (q.Y - b.H / 2)) : hy > 0 ? q.Y : b.H - q.Y;
        if (ratio && b.W > .01 && b.H > .01 && hx != 0 && hy != 0) { double k = Math.Max(Math.Abs(w) / b.W, Math.Abs(h) / b.H); w = b.W * k * (w < 0 ? -1 : 1); h = b.H * k * (h < 0 ? -1 : 1); }
        double x0 = hx == 0 ? 0 : center ? (b.W - w) / 2 : hx > 0 ? 0 : b.W - w, y0 = hy == 0 ? 0 : center ? (b.H - h) / 2 : hy > 0 ? 0 : b.H - h;
        var c = b.Matrix.Transform(new Point(x0 + w / 2, y0 + h / 2));
        var r = b;
        r.W = Math.Abs(w); r.H = Math.Abs(h); r.X = c.X - r.W / 2; r.Y = c.Y - r.H / 2;
        if (w < 0) r.FlipH = !r.FlipH;
        if (h < 0) r.FlipV = !r.FlipV;
        return r;
    }

    void DragSize(Point p, XElement s, int hx, int hy)
    {
        var start = E.Sel.Where(x => !Editor.Locked(x)).ToDictionary(x => x, x => Shp.GetBox(x, E.Ctx));
        var inv = Shp.ParentMatrix(s, E.Ctx); inv.Invert();
        var b0 = start[s];
        var off = ToSlide(p) - ShapeMatrix(s).Transform(new Point(b0.W * (hx + 1) / 2, b0.H * (hy + 1) / 2));
        Begin(p, (q, mod) =>
        {
            bool ratio = ((mod & ModifierKeys.Shift) != 0) ^ (KeepsAspect(s) && hx != 0 && hy != 0), center = (mod & ModifierKeys.Control) != 0;
            snaps.Clear();
            var at = ToSlide(q) - off;
            if (Math.Abs(b0.Rot % 90) < .01 && !ratio) { var z = SnapPoint(at, (mod & ModifierKeys.Alt) != 0); if (hx != 0 || b0.Rot % 180 != 0) at.X = z.X; if (hy != 0 || b0.Rot % 180 != 0) at.Y = z.Y; }
            var n = Resize(b0, hx, hy, inv.Transform(at), ratio, center);
            double kx = b0.W > .01 ? n.W / b0.W : 1, ky = b0.H > .01 ? n.H / b0.H : 1;
            foreach (var x in start)
            {
                var b = n;
                if (x.Key != s)
                {
                    var o = x.Value;
                    var corner = o.Matrix.Transform(new Point(o.W * (hx + 1) / 2 + (hx == 0 ? 0 : hx * o.W * (kx - 1) / (center ? 2 : 1)), o.H * (hy + 1) / 2 + (hy == 0 ? 0 : hy * o.H * (ky - 1) / (center ? 2 : 1))));
                    b = Resize(o, hx, hy, corner, false, center);
                }
                if (Shp.Table(x.Key) != null) { b.W = Math.Max(20, b.W); b.H = Math.Max(10, b.H); b.FlipH = b.FlipV = false; }
                Shp.SetBox(x.Key, b);
                if (Shp.Kind(x.Key) == "sp" && Shp.TxBody(x.Key) != null || Shp.Table(x.Key) != null) E.AfterText(x.Key);
            }
            Redraw(start.Keys);
            hint = $"{n.W / 96 * 2.54:0.0} × {n.H / 96 * 2.54:0.0} cm";
        }, ok =>
        {
            if (!ok) return;
            foreach (var g in start.Keys.Select(x => x.Parent).Where(x => x?.Name == N.P + "grpSp").Distinct().ToList()) Shp.RefitGroup(g, E.Ctx);
            E.Finish("サイズ変更", before);
        });
    }

    void DragRotate(Point p, XElement s)
    {
        var start = E.Sel.Where(x => CanRotate(x) && !Editor.Locked(x)).ToDictionary(x => x, x => Shp.GetBox(x, E.Ctx));
        var b0 = start[s];
        var c = ToView(Shp.ParentMatrix(s, E.Ctx).Transform(b0.Center));
        Begin(p, (q, mod) =>
        {
            double a = Math.Atan2(q.Y - c.Y, q.X - c.X) * 180 / Math.PI + 90;
            if ((mod & ModifierKeys.Shift) != 0) a = Math.Round(a / 15) * 15; else foreach (var k in new[] { 0, 90, 180, 270, 360 }) if (Math.Abs(a - k) < 2) a = k;
            double d = a - b0.Rot;
            foreach (var x in start) { var b = x.Value; b.Rot += d; Shp.SetBox(x.Key, b); }
            Redraw(start.Keys);
            hint = $"{(a % 360 + 360) % 360:0}°";
        }, ok => { if (ok) E.Finish("回転", before); });
    }

    void DragAdjust(Point p, XElement s, Handle h)
    {
        var pg = Shp.SpPr(s).Element(N.A + "prstGeom");
        var def = Presets.Get(pg.Str("prst"));
        var b = Shp.GetBox(s, E.Ctx);
        var m = Matrix.Identity;
        if (b.FlipH || b.FlipV) m.ScaleAt(b.FlipH ? -1 : 1, b.FlipV ? -1 : 1, b.W / 2, b.H / 2);
        m.Append(ShapeToView(s));
        m.Invert();
        Begin(p, (q, _) =>
        {
            var t = m.Transform(q);
            var a = (double[])ShapeGeo.Adjust(pg, def).Clone();
            // handles are functions of the values, so the value is found by search
            double Dist() { var v = h.Pos(ShapeGeo.Build(def, a, b.W, b.H)); return (v.X - t.X) * (v.X - t.X) + (v.Y - t.Y) * (v.Y - t.Y); }
            for (int pass = 0; pass < (h.Adj.Length > 1 ? 3 : 1); pass++)
                foreach (var i in h.Adj)
                {
                    double lo = h.Min, hi = h.Max, best = a[i], bd = Dist();
                    for (int r = 0; r < 4; r++)
                    {
                        double st = (hi - lo) / 24;
                        for (int k = 0; k <= 24; k++) { a[i] = lo + k * st; double d = Dist(); if (d < bd) { bd = d; best = a[i]; } }
                        lo = Math.Max(h.Min, best - st); hi = Math.Min(h.Max, best + st);
                    }
                    a[i] = best;
                }
            ShapeGeo.SetAdjust(pg, a);
            RefreshShape(s);
        }, ok => { if (ok) E.Finish("図形の調整", before); });
    }

    // ---- connectors ------------------------------------------------------------------------------------------------

    (XElement S, int I, Point P, Vector Out)? Sites(Point sp, XElement not = null)
    {
        hoverSites = null;
        foreach (var s in Editor.All(E.Tree).Reverse())
        {
            if (s == not || Shp.IsGroup(s) || Shp.IsConnector(s) || Shp.Hidden(s)) continue;
            var r = Shp.SlideBounds(s, E.Ctx);
            r.Inflate(14 / Zoom, 14 / Zoom);
            if (!r.Contains(sp)) continue;
            var l = E.Sites(s);
            hoverSites = l.Select(x => x.P).ToList();
            int i = Enumerable.Range(0, l.Count).OrderBy(k => (l[k].P - sp).Length).First();
            return (l[i].P - sp).Length < 14 / Zoom ? (s, i, l[i].P, l[i].Out) : null;
        }
        return null;
    }

    void DragEnd(Point p, XElement s, bool start)
    {
        var (a, b) = E.Ends(s);
        bool cx = Shp.IsConnector(s);
        Begin(p, (q, mod) =>
        {
            snaps.Clear();
            var t = ToSlide(q);
            var other = start ? b : a;
            var hit = cx ? Sites(t, s) : null;
            if (hit != null) t = hit.Value.P;
            else if ((mod & ModifierKeys.Shift) != 0) { var v = t - other; double an = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * Math.PI / 4, len = v.X * Math.Cos(an) + v.Y * Math.Sin(an); t = new Point(other.X + len * Math.Cos(an), other.Y + len * Math.Sin(an)); }
            else t = SnapPoint(t, (mod & ModifierKeys.Alt) != 0);
            E.SetEnds(s, start ? t : a, start ? b : t);
            if (cx) { Editor.Connect(s, start, hit == null ? null : Shp.Id(hit.Value.S), hit?.I ?? 0); Attach(s); }
            RefreshShape(s);
        }, ok => { if (ok) E.Finish("線の変更", before); });
    }

    void Attach(XElement s)
    {
        var l = Shp.Inner(s).Descendants(N.P + "cNvCxnSpPr").First().Elements().Where(x => x.Name.LocalName is "stCxn" or "endCxn").Select(x => x.Int("id")).ToList();
        if (l.Count > 0) E.Reroute(Editor.All(E.Tree).Where(x => l.Contains(Shp.Id(x))).Take(1));
    }

    // ---- drawing tools ------------------------------------------------------------------------------------------------

    void ToolPress(Point p, Point sp, int clicks)
    {
        var t = tool;
        if (t == "painter")
        {
            var h = HitAll(sp, true).FirstOrDefault();
            if (h == null) { EndTool(); return; }
            E.Select(h);
            var v = Find(h);
            if (Shp.Kind(h) == "sp" && v?.Text != null && Txt.Plain(Shp.TxBody(h)).Length > 0 && !OnBorder(h, p) && !v.Filled) { E.BeginText(h); MoveCaret(IndexAt(p), false); Begin(p, (q, _) => MoveCaret(IndexAt(q), true), _ => { E.ApplyFormat(); var st = Sticky; E.EndText(); Sticky = st; tool = "painter"; EndTool(); }, true); return; }
            E.ApplyFormat(); EndTool(); return;
        }
        if (t == "comment") { Tool = null; CommentAt?.Invoke(sp); return; }
        if (t == "pick") { var c = ColorAt(sp); Tool = null; Picked?.Invoke(c); return; }
        if (t == "eraser") { Begin(p, (q, _) => Erase(ToSlide(q)), ok => { if (E.Deck.Pkg.HasOpenChanges) E.Finish("消しゴム", before); }, true); Erase(sp); return; }
        if (t is "pen" or "marker" or "inkshape" or "scribble" or "path")
        {
            draft.Clear(); draft.Add(sp);
            Begin(p, (q, _) => { var s = ToSlide(q); if ((s - draft[draft.Count - 1]).Length > 1.5 / Zoom) draft.Add(s); }, _ => FinishDraft(false), true);
            return;
        }
        if (t is "curve" or "poly")
        {
            if (clicks == 2) { FinishDraft(false); return; }
            if (draft.Count > 3 && Near(p, ToView(draft[0]), 9)) { draft.RemoveAt(draft.Count - 1); FinishDraft(true); return; }
            if (draft.Count == 0) draft.Add(sp);
            draft.Add(sp);
            Overlay();
            return;
        }
        DrawShape(p, sp, t);
    }

    public event Action<Point> CommentAt;

    Color ColorAt(Point sp)
    {
        var v = new Renderer(E.Deck, E.Part).Slide();
        var root = new ContainerVisual { Transform = new TranslateTransform(-sp.X, -sp.Y), Children = { v } };
        var b = Renderer.ToBitmap(root, new Size(1, 1), 1);
        var px = new byte[4];
        b.CopyPixels(new Int32Rect(0, 0, 1, 1), px, 4, 0);
        return Color.FromRgb(px[2], px[1], px[0]);
    }

    XElement MakeShape(string t, Box b)
    {
        bool ln = t.StartsWith("line:", StringComparison.Ordinal), text = t.StartsWith("textbox", StringComparison.Ordinal);
        var parts = t.Split(':');
        if (ln) return Shp.NewConnector(parts[1], b, parts[1].StartsWith("bent", StringComparison.Ordinal) || parts[1].StartsWith("curved", StringComparison.Ordinal) ? "コネクタ" : "直線コネクタ", parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null, parts.Length > 3 ? parts[3] : null);
        if (text) return Shp.NewTextBox(b, "テキスト ボックス", t == "textboxv");
        var def = Presets.Get(parts[1]);
        var n = Shp.NewShape(parts[1], b, def?.Label ?? "図形");
        // open forms such as brackets look wrong with a fill
        if (parts[1].Contains("racket") || parts[1].Contains("race") || parts[1] == "arc") { Shp.Inner(n).Element(N.P + "style").Element(N.A + "fillRef").Set("idx", "0"); Shp.Inner(n).Element(N.P + "style").Element(N.A + "fontRef").Elements().First().Set("val", "tx1"); }
        if (parts[1].StartsWith("actionButton", StringComparison.Ordinal)) Shp.NvPr(n).Add(Shp.Frag($"<a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump={parts[1] switch { "actionButtonBackPrevious" => "previousslide", "actionButtonHome" or "actionButtonBeginning" => "firstslide", "actionButtonEnd" => "lastslide", "actionButtonReturn" => "lastslideviewed", _ => "nextslide" }}\"/>"));
        return n;
    }

    void DrawShape(Point p, Point sp, string t)
    {
        bool ln = t.StartsWith("line:", StringComparison.Ordinal), text = t.StartsWith("textbox", StringComparison.Ordinal);
        XElement e = null;
        var from = ln ? null : (Point?)SnapPoint(sp, false);
        var s0 = ln ? Sites(sp) : null;
        var a = s0?.P ?? from ?? sp;
        var parts = t.Split(':');
        XElement Make(Box b) => MakeShape(t, b);
        E.Select(Enumerable.Empty<XElement>());
        Begin(p, (q, mod) =>
        {
            snaps.Clear();
            var b = ToSlide(q);
            if (e == null) { e = Make(new Box(a.X, a.Y, 1, 1)); E.Put(e); shapes.Children.Add(R().Shape(e) ?? new ShapeVisual { El = e }); E.Sel.Add(e); if (ln && s0 != null) Editor.Connect(e, true, Shp.Id(s0.Value.S), s0.Value.I); }
            if (ln)
            {
                var h = Sites(b, e);
                if (h != null) b = h.Value.P;
                else if ((mod & ModifierKeys.Shift) != 0) { var v = b - a; double an = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * Math.PI / 4, len = v.X * Math.Cos(an) + v.Y * Math.Sin(an); b = new Point(a.X + len * Math.Cos(an), a.Y + len * Math.Sin(an)); }
                else b = SnapPoint(b, (mod & ModifierKeys.Alt) != 0);
                E.SetEnds(e, a, b, s0?.Out ?? default);
                Editor.Connect(e, false, h == null ? null : Shp.Id(h.Value.S), h?.I ?? 0);
            }
            else
            {
                b = SnapPoint(b, (mod & ModifierKeys.Alt) != 0);
                if ((mod & ModifierKeys.Shift) != 0) { double m = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y)); b = new Point(a.X + m * Math.Sign(b.X - a.X), a.Y + m * Math.Sign(b.Y - a.Y)); }
                var r = (mod & ModifierKeys.Control) != 0 ? new Rect(a - (b - a), b) : new Rect(a, b);
                Shp.SetBox(e, new Box(r.X, r.Y, Math.Max(1, r.Width), Math.Max(1, r.Height)));
                hint = $"{r.Width / 96 * 2.54:0.0} × {r.Height / 96 * 2.54:0.0} cm";
            }
            RefreshShape(e);
        }, ok =>
        {
            if (!ok)
            {
                // a plain click places the default size
                if (text) { Tool = null; E.InsertTextBox(new Box(sp.X, sp.Y, t == "textboxv" ? 40 : 60, t == "textboxv" ? 160 : 36), t == "textboxv", t == "textboxv"); return; }
                e = Make(ln ? new Box(a.X, a.Y, 96, 96) : new Box(a.X, a.Y, 96, 96));
                E.Insert("図形の挿入", e); EndTool(); return;
            }
            if (text) E.AfterText(e);
            var made = e;
            E.Finish(text ? "テキスト ボックス" : "図形の挿入", before);
            if (text) { Tool = null; E.BeginText(made); } else EndTool();
        });
    }

    /// <summary>
    /// Finishes the current tool without the mouse (for AI): "rect" [x, y, w, h] or "at" [x, y] in points places shapes, lines,
    /// text boxes and comments; "points" [[x, y], ...] draws pen, curve, polyline, freeform and motion paths; "target" (a shape id)
    /// receives the copied format. Without a place, shapes go to the middle of the slide.
    /// </summary>
    internal void Script(IDictionary<string, object> a)
    {
        var t = tool;
        if (t == null) return;
        const double k = 96.0 / 72;
        static double[] Nums(object o) => o is System.Collections.IEnumerable e and not string ? e.Cast<object>().Select(v => Convert.ToDouble(v, X.Inv)).ToArray() : null;
        var size = E.Deck.Size;
        var r = Nums(Ai.Get(a, "rect")) is { Length: 4 } q ? new Rect(q[0] * k, q[1] * k, Math.Max(1, q[2] * k), Math.Max(1, q[3] * k)) : new Rect(size.Width / 2 - 96, size.Height / 2 - 48, 192, 96);
        var at = Nums(Ai.Get(a, "at")) is { Length: 2 } pt ? new Point(pt[0] * k, pt[1] * k) : r.TopLeft;
        var pts = Ai.Get(a, "points") is System.Collections.IEnumerable pl and not string ? pl.Cast<object>().Select(Nums).Where(x => x is { Length: 2 }).Select(x => new Point(x[0] * k, x[1] * k)).ToList() : null;
        if (t == "painter")
        {
            var id = Ai.Str(a, "target") ?? throw Ai.Missing(Ai.Field("target", "shape", true, null, null, "書式を貼り付ける図形の ID"));
            var h = Shp.Children(Shp.Tree(E.Part)).FirstOrDefault(x => Shp.Id(x).ToString(X.Inv) == id || Shp.Name(x) == id) ?? throw new AiError("not_found", "図形がありません: " + id);
            E.Select(h); E.ApplyFormat(); Tool = null; return;
        }
        if (t == "comment") { Tool = null; CommentAt?.Invoke(at); return; }
        if (t == "pick") { Tool = null; Picked?.Invoke(ColorAt(at)); return; }
        if (t is "pen" or "marker" or "inkshape" or "scribble" or "path" or "curve" or "poly" or "eraser")
        {
            if (pts == null || pts.Count < 2) throw Ai.Missing(Ai.Field("points", "point[]", true, null, null, "[[x, y], ...] (pt)。閉じるときは closed: true"));
            if (t == "eraser") { var mark = E.Mark(); foreach (var p in pts) Erase(p); if (E.Deck.Pkg.HasOpenChanges) E.Finish("消しゴム", mark); Tool = null; return; }
            draft.Clear(); draft.AddRange(pts);
            FinishDraft(Ai.Bool(a, "closed"));
            if (tool is "pen" or "marker" or "inkshape") Tool = null;
            return;
        }
        bool text = t.StartsWith("textbox", StringComparison.Ordinal);
        if (text) { Tool = null; E.InsertTextBox(new Box(r.X, r.Y, r.Width, r.Height), t == "textboxv", t == "textboxv"); if (Ai.Str(a, "text") is string s && E.One != null) { E.EndText(); var one = E.One; E.Do("テキスト", () => Txt.SetPlain(Shp.TxBody(one), s)); } return; }
        var e = MakeShape(t, new Box(r.X, r.Y, r.Width, r.Height));
        if (t.StartsWith("line:", StringComparison.Ordinal)) E.SetEnds(e, r.TopLeft, r.BottomRight, default);
        Tool = null;
        E.Insert(t.StartsWith("line:", StringComparison.Ordinal) ? "線の挿入" : "図形の挿入", e);
    }

    void FinishDraft(bool closed)
    {
        var l = draft.ToList();
        var t = tool;
        if (t is "curve" or "poly" && !closed && l.Count > 1 && (l[l.Count - 1] - l[l.Count - 2]).Length < 2 / Zoom) l.RemoveAt(l.Count - 1);
        draft.Clear();
        if (l.Count < 2) { if (t is not ("pen" or "marker")) EndTool(); return; }
        if (t == "path") { Tool = null; PathDone?.Invoke(l); return; }
        bool ink = t is "pen" or "marker" or "inkshape";
        if (t is "pen" or "marker" or "inkshape" or "scribble") { closed |= t == "scribble" && (l[0] - l[l.Count - 1]).Length < 12 / Zoom; l = Simplify(l, .6 / Zoom); }
        if (t == "inkshape" && Recognize(l) is XElement known) { Ink(known, false); E.Insert("図形に変換", known); return; }
        PathGeometry g = t == "poly" || l.Count < 3 ? new PathGeometry(new[] { new PathFigure(l[0], new[] { new PolyLineSegment(l.Skip(1), true) }, closed) }) : Curve(l, closed);
        var r = g.Bounds;
        var e = Editor.Freeform(g, r, ink ? "インク" : "フリーフォーム");
        if (ink) Ink(e, t == "marker");
        else if (!closed) { var sp = Shp.SpPr(e); X.SetFill(sp, new XElement(N.A + "noFill"), X.SpPrOrder); }
        E.Insert(ink ? "インク" : "フリーフォーム", e);
        if (ink) { E.Select(Enumerable.Empty<XElement>()); tool = t; Overlay(); } else EndTool();
    }

    void Ink(XElement e, bool marker) => Ink(e, marker, InkColor, InkWidth);

    public static void Ink(XElement e, bool marker, Color color, double width)
    {
        var sp = Shp.SpPr(e);
        X.SetFill(sp, new XElement(N.A + "noFill"), X.SpPrOrder);
        sp.Element(N.A + "ln")?.Remove();
        X.InsertOrdered(sp, Shp.Frag($"<a:ln w=\"{(long)((marker ? width * 3.75 : width) * 12700)}\" cap=\"rnd\"><a:solidFill><a:srgbClr val=\"{ColorMath.Hex(color)}\">{(marker ? "<a:alpha val=\"43000\"/>" : "")}</a:srgbClr></a:solidFill><a:round/></a:ln>"), X.SpPrOrder);
    }

    void Erase(Point p)
    {
        foreach (var s in HitAll(p, false).Where(x => Shp.Name(x).StartsWith("インク", StringComparison.Ordinal)).ToList())
        {
            s.Remove();
            var v = shapes.Children.OfType<ShapeVisual>().FirstOrDefault(x => x.El == s);
            if (v != null) shapes.Children.Remove(v);
        }
    }

    /// <summary>Removes points that hardly change the line (Douglas-Peucker).</summary>
    public static List<Point> Simplify(List<Point> p, double eps)
    {
        if (p.Count < 3) return p;
        var keep = new bool[p.Count];
        keep[0] = keep[p.Count - 1] = true;
        var st = new Stack<(int, int)>(); st.Push((0, p.Count - 1));
        while (st.Count > 0)
        {
            var (a, b) = st.Pop();
            double max = 0; int at = -1;
            var d = p[b] - p[a];
            for (int i = a + 1; i < b; i++) { double v = d.Length < 1e-6 ? (p[i] - p[a]).Length : Math.Abs(Vector.CrossProduct(d, p[i] - p[a])) / d.Length; if (v > max) { max = v; at = i; } }
            if (max > eps) { keep[at] = true; st.Push((a, at)); st.Push((at, b)); }
        }
        return p.Where((_, i) => keep[i]).ToList();
    }

    /// <summary>Turns a rough sketch into a line, ellipse, triangle, rectangle or diamond.</summary>
    public static XElement Recognize(List<Point> l)
    {
        double x0 = l.Min(p => p.X), y0 = l.Min(p => p.Y), w = l.Max(p => p.X) - x0, h = l.Max(p => p.Y) - y0, size = Math.Max(w, h);
        var box = new Box(x0, y0, w, h);
        if (size < 8) return null;
        if ((l[0] - l[l.Count - 1]).Length > size * .25)
        {
            var d = l[l.Count - 1] - l[0];
            if (l.Max(p => Math.Abs(Vector.CrossProduct(d, p - l[0])) / d.Length) > size * .08) return null;
            return Shp.NewConnector("line", new Box(Math.Min(l[0].X, l[l.Count - 1].X), Math.Min(l[0].Y, l[l.Count - 1].Y), Math.Abs(d.X), Math.Abs(d.Y)) { FlipH = d.X < 0, FlipV = d.Y < 0 }, "直線");
        }
        var c = Simplify(l, size * .09);
        // the start point of a closed sketch is often in the middle of a side
        var corners = c.Take(c.Count - 1).ToList();
        for (int i = corners.Count - 1; i >= 0 && corners.Count > 3; i--) { var a = corners[(i + corners.Count - 1) % corners.Count]; var b = corners[(i + 1) % corners.Count]; if (Math.Abs(Vector.AngleBetween(corners[i] - a, b - corners[i])) < 28) corners.RemoveAt(i); }
        double area = 0; for (int i = 0; i < l.Count; i++) { var a = l[i]; var b = l[(i + 1) % l.Count]; area += a.X * b.Y - b.X * a.Y; }
        double full = Math.Abs(area / 2) / Math.Max(1, w * h);
        if (corners.Count == 3) return Shp.NewShape("triangle", box, "二等辺三角形");
        if (full > .86) return Shp.NewShape("rect", box, "正方形/長方形");
        if (corners.Count == 4 && full < .62) return Shp.NewShape("diamond", box, "ひし形");
        return full is > .68 and < .86 ? Shp.NewShape("ellipse", box, "楕円") : null;
    }

    // ---- crop -----------------------------------------------------------------------------------------------------------

    public void StartCrop() { if (E.One != null && Shp.IsPicture(E.One)) { crop = crop == E.One ? null : E.One; Overlay(); } }
    public bool Cropping => crop != null;

    Rect FullImage(Box b, double[] c) { double w = b.W / (1 - c[0] - c[2]), h = b.H / (1 - c[1] - c[3]); return new Rect(-w * c[0], -h * c[1], w, h); }

    void DrawCrop(DrawingContext dc)
    {
        var b = Shp.GetBox(crop, E.Ctx);
        var r = FullImage(b, Editor.GetCrop(crop));
        dc.PushTransform(new MatrixTransform(ShapeToView(crop)));
        var img = ImageStore.Get(E.Part, Shp.Inner(crop).Descendants(N.A + "blip").First(), E.Ctx);
        dc.PushOpacity(.3); dc.DrawImage(img, r); dc.Pop();
        dc.Pop();
        var m = ShapeToView(crop);
        Point C(double x, double y) => m.Transform(new Point(b.W * x, b.H * y));
        dc.DrawGeometry(null, P(Brushes.Black, 1.5), Reveal.Poly(C(0, 0), C(1, 0), C(1, 1), C(0, 1)));
        foreach (var (p, _, _) in Handles(crop)) Knob(dc, p, Brushes.Black, false);
    }

    void CropPress(Point p)
    {
        var s = crop;
        var b0 = Shp.GetBox(s, E.Ctx);
        var c0 = Editor.GetCrop(s);
        var full = FullImage(b0, c0);
        var inv = b0.Matrix; inv.Invert();
        var pi = Shp.ParentMatrix(s, E.Ctx); pi.Invert();
        Point L(Point v) => inv.Transform(pi.Transform(ToSlide(v)));
        void Set(Rect r, Rect f)
        {
            var c = b0.Matrix.Transform(new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
            var n = b0; n.W = r.Width; n.H = r.Height; n.X = c.X - r.Width / 2; n.Y = c.Y - r.Height / 2;
            Shp.SetBox(s, n);
            Editor.SetCrop(s, new[] { (r.X - f.X) / f.Width, (r.Y - f.Y) / f.Height, (f.Right - r.Right) / f.Width, (f.Bottom - r.Bottom) / f.Height });
            RefreshShape(s);
        }
        foreach (var h in Handles(s))
            if (Near(p, h.P))
            {
                Begin(p, (q, _) =>
                {
                    var v = L(q);
                    double l = h.X < 0 ? Math.Min(v.X, b0.W - 8) : 0, t = h.Y < 0 ? Math.Min(v.Y, b0.H - 8) : 0, r = h.X > 0 ? Math.Max(v.X, 8) : b0.W, d = h.Y > 0 ? Math.Max(v.Y, 8) : b0.H;
                    Set(new Rect(new Point(l, t), new Point(r, d)), full);
                }, ok => { if (ok) E.Finish("トリミング", before); });
                return;
            }
        var from = L(p);
        if (!full.Contains(from)) { crop = null; Overlay(); return; }
        Begin(p, (q, _) => Set(new Rect(0, 0, b0.W, b0.H), Rect.Offset(full, L(q) - from)), ok => { if (ok) E.Finish("トリミング", before); });
    }

    // ---- edit points ---------------------------------------------------------------------------------------------------------

    sealed class Node { public Point P, In, Out; public bool Curved; }
    sealed class Figure { public List<Node> N = new(); public bool Closed; }
    List<Figure> nodes;
    Node current;

    public void StartPoints()
    {
        var s = E.One;
        if (s == null || Shp.Kind(s) != "sp") return;
        if (nodes != null) { nodes = null; Overlay(); return; }
        nodeShape = s; nodes = new List<Figure>(); current = null;
        foreach (var f in PathGeometry.CreateFromGeometry(E.SlideGeometry(s)).Figures)
        {
            var g = new Figure { Closed = f.IsClosed };
            g.N.Add(new Node { P = f.StartPoint, In = f.StartPoint, Out = f.StartPoint });
            void To(Point p) => g.N.Add(new Node { P = p, In = p, Out = p });
            void Bez(Point a, Point b, Point p) { var l = g.N[g.N.Count - 1]; l.Out = a; l.Curved = true; g.N.Add(new Node { P = p, In = b, Out = p, Curved = true }); }
            foreach (var x in f.Segments)
                switch (x)
                {
                    case LineSegment l: To(l.Point); break;
                    case PolyLineSegment pl: foreach (var p in pl.Points) To(p); break;
                    case BezierSegment b: Bez(b.Point1, b.Point2, b.Point3); break;
                    case PolyBezierSegment pb: for (int i = 0; i + 2 < pb.Points.Count; i += 3) Bez(pb.Points[i], pb.Points[i + 1], pb.Points[i + 2]); break;
                    case QuadraticBezierSegment q: { var a = g.N[g.N.Count - 1].P; Bez(a + (q.Point1 - a) * 2 / 3, q.Point2 + (q.Point1 - q.Point2) * 2 / 3, q.Point2); break; }
                    case ArcSegment ar: { var fl = new PathGeometry(new[] { new PathFigure(g.N[g.N.Count - 1].P, new PathSegment[] { ar.Clone() }, false) }).GetFlattenedPathGeometry(.5, ToleranceType.Absolute); foreach (var ps in fl.Figures[0].Segments) if (ps is PolyLineSegment z) foreach (var p in z.Points) To(p); else if (ps is LineSegment z1) To(z1.Point); break; }
                }
            // the closing segment usually ends on the start point
            if (g.Closed && g.N.Count > 2 && (g.N[0].P - g.N[g.N.Count - 1].P).Length < .05) { g.N[0].In = g.N[g.N.Count - 1].In; g.N.RemoveAt(g.N.Count - 1); }
            nodes.Add(g);
        }
        Overlay();
    }

    PathGeometry FromNodes()
    {
        var r = new PathGeometry { FillRule = FillRule.Nonzero };
        foreach (var f in nodes)
        {
            var g = new PathFigure { StartPoint = f.N[0].P, IsClosed = f.Closed, IsFilled = true };
            for (int i = 1; i <= (f.Closed ? f.N.Count : f.N.Count - 1); i++)
            {
                Node a = f.N[i - 1], b = f.N[i % f.N.Count];
                if (a.Out == a.P && b.In == b.P) { if (i < f.N.Count) g.Segments.Add(new LineSegment(b.P, true)); } else g.Segments.Add(new BezierSegment(a.Out, b.In, b.P, true));
            }
            r.Figures.Add(g);
        }
        return r;
    }

    void DrawNodes(DrawingContext dc)
    {
        var g = FromNodes(); g.Transform = new MatrixTransform(Zoom, 0, 0, Zoom, origin.X, origin.Y);
        dc.DrawGeometry(null, P(snapBrush, 1.2), g);
        if (current != null) foreach (var c in new[] { current.In, current.Out }) if (c != current.P) { dc.DrawLine(line, ToView(current.P), ToView(c)); Knob(dc, ToView(c)); }
        foreach (var n in nodes.SelectMany(f => f.N)) dc.DrawRectangle(n == current ? accent : Brushes.Black, P(Brushes.White), new Rect(ToView(n.P) - new Vector(4, 4), new Size(8, 8)));
    }

    Node NodeAt(Point p) => nodes.SelectMany(f => f.N).FirstOrDefault(n => Near(p, ToView(n.P)));

    void NodePress(Point p, Point sp, ModifierKeys mod)
    {
        void Done(string name) { E.SetOutline(nodeShape, FromNodes()); var keep = nodes; var ks = nodeShape; E.Finish(name, before); nodes = keep; nodeShape = ks; Overlay(); }
        before = E.Mark();
        if (current != null)
            foreach (var isIn in new[] { true, false })
                if ((isIn ? current.In : current.Out) != current.P && Near(p, ToView(isIn ? current.In : current.Out)))
                {
                    var c = current;
                    Begin(p, (q, m) =>
                    {
                        var v = ToSlide(q);
                        if (isIn) c.In = v; else c.Out = v;
                        if ((m & ModifierKeys.Alt) == 0) { var o = c.P - (v - c.P); if (isIn && c.Out != c.P) c.Out = o; else if (!isIn && c.In != c.P) c.In = o; }
                    }, ok => { if (ok) Done("頂点の編集"); });
                    return;
                }
        var n = NodeAt(p);
        if (n != null)
        {
            current = n;
            if ((mod & ModifierKeys.Control) != 0) { var f = nodes.First(x => x.N.Contains(n)); if (f.N.Count > 3) { f.N.Remove(n); current = null; Done("頂点の削除"); } return; }
            Overlay();
            Vector i = n.In - n.P, o = n.Out - n.P;
            Begin(p, (q, _) => { snaps.Clear(); n.P = ToSlide(q); n.In = n.P + i; n.Out = n.P + o; }, ok => { if (ok) Done("頂点の編集"); });
            return;
        }
        // a press on the outline adds a point
        foreach (var f in nodes)
            for (int i = 0; i < (f.Closed ? f.N.Count : f.N.Count - 1); i++)
            {
                Node a = f.N[i], b = f.N[(i + 1) % f.N.Count];
                for (double t = .02; t < 1; t += .02)
                {
                    Point L(Point u, Point v) => u + (v - u) * t;
                    Point q0 = L(a.P, a.Out), q1 = L(a.Out, b.In), q2 = L(b.In, b.P), r0 = L(q0, q1), r1 = L(q1, q2), z = L(r0, r1);
                    bool straight = a.Out == a.P && b.In == b.P;
                    if (straight) z = L(a.P, b.P);
                    if ((z - sp).Length > 6 / Zoom) continue;
                    var nn = new Node { P = z, In = straight ? z : r0, Out = straight ? z : r1 };
                    if (!straight) { a.Out = q0; b.In = q2; }
                    f.N.Insert(i + 1, nn); current = nn;
                    Begin(p, (q, _) => { var d = ToSlide(q) - nn.P; nn.P += d; nn.In += d; nn.Out += d; }, _ => Done("頂点の追加"));
                    return;
                }
            }
        nodes = null; Overlay();
    }

    /// <summary>Makes the current point a corner or a smooth point.</summary>
    public void NodeKind(bool smooth)
    {
        if (nodes == null || current == null) return;
        var f = nodes.First(x => x.N.Contains(current));
        int i = f.N.IndexOf(current);
        Node a = f.N[(i + f.N.Count - 1) % f.N.Count], b = f.N[(i + 1) % f.N.Count];
        if (smooth) { var d = (b.P - a.P) / 6; current.In = current.P - d; current.Out = current.P + d; } else current.In = current.Out = current.P;
        before = E.Mark();
        E.SetOutline(nodeShape, FromNodes());
        var keep = nodes; E.Finish("頂点の編集", before); nodes = keep; Overlay();
    }

    public bool EditingPoints => nodes != null;

    // ---- files dropped on the slide ---------------------------------------------------------------------------------------------

    protected override void OnDragOver(DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }

    protected override void OnDrop(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        var p = ToSlide(e.GetPosition(this));
        e.Handled = true;
        foreach (var f in files) Ui.Guard(() => E.InsertFile(f, p));
    }
}
