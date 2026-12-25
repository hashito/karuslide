using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace Hakushi;

/// <summary>Text input. A hidden TextBox holds the same text and delivers keyboard and IME input; the slide renderer shows it.</summary>
sealed partial class SlideView
{
    bool syncing;
    int anchor, active, compStart = -1, compLen;

    void InitText()
    {
        box.TextChanged += (_, _) => { if (!syncing) Pull(); };
        box.SelectionChanged += (_, _) => { if (!syncing && E.Editing && box.Text == Txt.Plain(E.Body)) { anchor = box.SelectionStart; active = anchor + box.SelectionLength; if (E.Start != anchor || E.Len != box.SelectionLength) E.SelectText(anchor, box.SelectionLength); } };
        box.PreviewKeyDown += Keys;
        box.PreviewTextInput += (_, e) => { if (!E.Editing && e.Text.Length > 0 && !char.IsControl(e.Text[0])) StartTyping(); };
        TextCompositionManager.AddPreviewTextInputStartHandler(box, (_, e) => Comp(e));
        TextCompositionManager.AddPreviewTextInputUpdateHandler(box, (_, e) => Comp(e));
        TextCompositionManager.AddPreviewTextInputHandler(box, (_, _) => { compStart = -1; Overlay(); });
        box.LostKeyboardFocus += (_, _) => { blink.Stop(); caret.Opacity = 0; };
        box.GotKeyboardFocus += (_, _) => { if (E.Editing) { caret.Opacity = 1; blink.Start(); } };
        CommandManager.AddPreviewExecutedHandler(box, (_, e) => { if (e.Command == ApplicationCommands.Paste || e.Command == ApplicationCommands.Cut || e.Command == ApplicationCommands.Copy || e.Command == ApplicationCommands.Undo || e.Command == ApplicationCommands.Redo) e.Handled = true; });
    }

    void Comp(TextCompositionEventArgs e)
    {
        if (e.TextComposition is FrameworkTextComposition c && c.CompositionLength > 0) { compStart = c.CompositionOffset; compLen = c.CompositionLength; } else compStart = -1;
        Dispatcher.BeginInvoke((Action)Overlay);
    }

    public bool HasFocus => box.IsKeyboardFocused;
    public void TakeFocus() { if (!box.IsKeyboardFocused) box.Focus(); }

    void StartTyping()
    {
        var s = E.One;
        if (s == null || Shp.Kind(s) != "sp") { if (E.Cells != null && E.Tbl != null) { var tc = TableView.CellAt(E.Tbl, E.Cells[0], E.Cells[1]); E.BeginText(s, tc, 0, Txt.Plain(tc.Element(N.A + "txBody")).Length); } return; }
        E.BeginText(s, null, 0, 0);
        E.SelectText(0, Txt.Plain(E.Body).Length);
        SyncText();
    }

    /// <summary>Brings the hidden box in line with the document.</summary>
    public void SyncText()
    {
        syncing = true;
        try
        {
            var t = E.Editing ? Txt.Plain(E.Body) : "";
            if (box.Text != t) box.Text = t;
            int s = Math.Min(E.Start, t.Length), l = Math.Min(E.Len, t.Length - s);
            if (!E.Editing) s = l = 0;
            if (active == s && anchor == s + l) { } else { anchor = s; active = s + l; }
            box.Select(s, l);
        }
        finally { syncing = false; }
        if (E.Editing) TakeFocus();
        PlaceBox();
        Overlay();
    }

    /// <summary>Takes over what the box received: the difference to the document is one replacement.</summary>
    void Pull()
    {
        if (!E.Editing) { syncing = true; box.Text = ""; syncing = false; return; }
        string a = Txt.Plain(E.Body), b = box.Text;
        if (a == b) return;
        int caretAt = box.SelectionStart, p = 0, max = Math.Min(Math.Min(a.Length, b.Length), Math.Max(0, Math.Min(E.Start, caretAt)));
        while (p < max && a[p] == b[p]) p++;
        int q = 0;
        while (q < a.Length - p && q < b.Length - p && a[a.Length - 1 - q] == b[b.Length - 1 - q]) q++;
        onlyText = true;
        try { Ui.Guard(() => E.Type(p, a.Length - p - q, b.Substring(p, b.Length - p - q))); }
        finally { onlyText = false; }
        anchor = active = E.Start;
        if (Txt.Plain(E.Body) != box.Text) SyncText(); else PlaceBox();
    }

    TextLayout Layout(out Matrix toView)
    {
        toView = Matrix.Identity;
        var v = Find(E.TextShape);
        if (v == null) return null;
        var t = E.TextCell != null ? v.Table?.Find(E.TextCell)?.Text : v.Text;
        if (t == null) return null;
        var m = t.ToShape;
        if (E.TextCell == null && v.Box.FlipV) m.RotateAt(180, v.TextFrame.X + v.TextFrame.Width / 2, v.TextFrame.Y + v.TextFrame.Height / 2);
        m.Append(ShapeToView(E.TextShape));
        toView = m;
        return t;
    }

    /// <summary>Index in the edited text for a view point.</summary>
    int IndexAt(Point view)
    {
        var t = Layout(out var m);
        if (t == null || !m.HasInverse) return 0;
        m.Invert();
        return Deck.IsEmptyPlaceholder(E.TextShape) && E.TextCell == null ? 0 : t.Hit(t.ToShape.Transform(m.Transform(view)));
    }

    void DrawTextSelection(DrawingContext dc)
    {
        using var cd = caret.RenderOpen();
        if (!E.Editing) { blink.Stop(); return; }
        var t = Layout(out var m);
        if (t == null) return;
        if (E.Len > 0)
        {
            dc.PushTransform(new MatrixTransform(m));
            foreach (var r in t.Selection(E.Start, E.Len)) dc.DrawRectangle(soft, null, r);
            dc.Pop();
        }
        if (compStart >= 0)
        {
            dc.PushTransform(new MatrixTransform(m));
            foreach (var r in t.Selection(compStart, compLen)) dc.DrawLine(P(Brushes.Black, 1 / Zoom), r.BottomLeft, r.BottomRight);
            dc.Pop();
        }
        var c = t.Caret(active);
        cd.DrawLine(P(Brushes.Black, 1.4), m.Transform(c.TopLeft), m.Transform(c.BottomLeft));
        if (box.IsKeyboardFocused) { caret.Opacity = E.Len > 0 && compStart < 0 ? 0 : 1; blink.Stop(); if (E.Len == 0) blink.Start(); }
    }

    /// <summary>Moves the hidden box so that its caret, and with it the IME window, sits at the visible caret.</summary>
    void PlaceBox()
    {
        var p = new Point(origin.X, origin.Y);
        double h = 16;
        if (E.Editing && Layout(out var m) is TextLayout t) { var c = t.Caret(active); p = m.Transform(c.TopLeft); h = Math.Max(8, Math.Min(200, (m.Transform(c.BottomLeft) - p).Length)); }
        // The IME asks for the caret rectangle on every layout pass, so this must not change anything
        // when nothing moved: any change starts another pass and the two keep waking each other up.
        if (Math.Abs(box.FontSize - h * .75) > .01) box.FontSize = h * .75;
        box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = new Size(Math.Max(10, box.DesiredSize.Width + 10), Math.Max(10, box.DesiredSize.Height));
        if (box.RenderSize != size || !box.IsArrangeValid) box.Arrange(new Rect(size));
        var r = box.GetRectFromCharacterIndex(Math.Min(box.Text.Length, active));
        double x = r.IsEmpty ? p.X : p.X - r.X, y = r.IsEmpty ? p.Y : p.Y - r.Y;
        if (box.RenderTransform is TranslateTransform tt && !tt.IsFrozen) { if (Math.Abs(tt.X - x) > .01) tt.X = x; if (Math.Abs(tt.Y - y) > .01) tt.Y = y; }
        else box.RenderTransform = new TranslateTransform(x, y);
    }

    void MoveCaret(int to, bool extend)
    {
        to = Math.Max(0, Math.Min(Txt.Plain(E.Body).Length, to));
        active = to;
        if (!extend) anchor = to;
        int a = anchor, b = active;
        E.SelectText(Math.Min(a, b), Math.Abs(a - b));
        syncing = true; box.Select(E.Start, E.Len); syncing = false;
        anchor = a; active = b;
        E.Deck.Pkg.BreakMerge();
        PlaceBox(); Overlay();
    }

    static int Word(string s, int i, int d)
    {
        static int K(char c) => char.IsWhiteSpace(c) ? 0 : char.IsLetterOrDigit(c) ? Fonts2.IsEa(c) ? c is >= '぀' and < '゠' ? 2 : c is >= '゠' and < '㄀' ? 3 : 4 : 1 : 5;
        if (d > 0) { if (i >= s.Length) return i; int k = K(s[i]); while (i < s.Length && K(s[i]) == k) i++; while (i < s.Length && s[i] == ' ') i++; return i; }
        while (i > 0 && s[i - 1] == ' ') i--;
        if (i == 0) return 0;
        int q = K(s[i - 1]); while (i > 0 && K(s[i - 1]) == q) i--;
        return i;
    }

    static int Step(string s, int i, int d)
    {
        i += d;
        if (i > 0 && i < s.Length && char.IsLowSurrogate(s[i]) && char.IsHighSurrogate(s[i - 1])) i += d;
        return i;
    }

    void Keys(object sender, KeyEventArgs e)
    {
        var mod = Keyboard.Modifiers;
        bool ctrl = (mod & ModifierKeys.Control) != 0, shift = (mod & ModifierKeys.Shift) != 0, alt = (mod & ModifierKeys.Alt) != 0;
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (e.Key == Key.ImeProcessed) { if (!E.Editing && e.ImeProcessedKey is >= Key.A and <= Key.Z or Key.Oem1 or Key.OemMinus) StartTyping(); return; }
        if (k == Key.Escape) { e.Handled = true; Escape(); return; }
        if (alt) return;
        e.Handled = E.Editing ? TextKey(k, ctrl, shift) : ShapeKey(k, ctrl, shift);
    }

    void Escape()
    {
        if (drag != null) { CancelDrag(); return; }
        if (draft.Count > 0 || tool != null) { Sticky = false; Tool = null; return; }
        if (crop != null) { crop = null; Overlay(); return; }
        if (nodes != null) { nodes = null; Overlay(); return; }
        if (E.Editing) { var s = E.TextShape; E.EndText(); if (s.Parent != null) E.Select(s); return; }
        if (E.Cells != null) { E.Cells = null; Overlay(); return; }
        E.Select(Enumerable.Empty<XElement>());
    }

    bool TextKey(Key k, bool ctrl, bool shift)
    {
        var t = Layout(out _);
        var s = Txt.Plain(E.Body);
        if (t == null) return false;
        var v = Find(E.TextShape);
        bool vert = (E.TextCell != null ? v.Table.Find(E.TextCell)?.Body : v.Body)?.Vertical == true;
        if (vert) k = k switch { Key.Left => Key.Down, Key.Right => Key.Up, Key.Up => Key.Left, Key.Down => Key.Right, _ => k };
        switch (k)
        {
            case Key.Left: MoveCaret(!shift && E.Len > 0 ? E.Start : ctrl ? Word(s, active, -1) : Step(s, active, -1), shift); return true;
            case Key.Right: MoveCaret(!shift && E.Len > 0 ? E.Start + E.Len : ctrl ? Word(s, active, 1) : Step(s, active, 1), shift); return true;
            case Key.Up:
            case Key.Down:
                int d = k == Key.Up ? -1 : 1, n = ctrl ? d < 0 ? s.LastIndexOf('\n', Math.Max(0, active - 2)) + 1 : s.IndexOf('\n', Math.Min(s.Length, active)) is int x and >= 0 ? x + 1 : s.Length : t.MoveLine(active, d);
                if (E.TextCell != null && !shift && (n == active || d < 0 && n == 0 && t.LineEdge(active, false) == 0 || d > 0 && n == s.Length && t.LineEdge(active, true) == s.Length)) { NextCell(0, d); return true; }
                MoveCaret(n, shift); return true;
            case Key.Home: MoveCaret(ctrl ? 0 : t.LineEdge(active, false), shift); return true;
            case Key.End: MoveCaret(ctrl ? s.Length : t.LineEdge(active, true), shift); return true;
            case Key.PageUp: case Key.PageDown: E.Go(E.Index + (k == Key.PageUp ? -1 : 1)); return true;
            case Key.Enter:
                if (ctrl) { NextPlaceholder(); return true; }
                Edit(() => { if (shift) E.Type(E.Start, E.Len, Txt.Br.ToString()); else E.Enter(); }); return true;
            case Key.Tab:
                if (E.TextCell != null && !ctrl) { NextCell(shift ? -1 : 1, 0); return true; }
                bool head = E.Start == 0 || s[E.Start - 1] == '\n';
                if (!ctrl && (head || shift)) Edit(() => E.Level(shift ? -1 : 1)); else Edit(() => E.Type(E.Start, E.Len, "\t"));
                return true;
            case Key.Back:
                if (E.Len == 0 && !ctrl && (E.Start == 0 || s[E.Start - 1] == '\n'))
                {
                    // Backspace at the start of a list item removes the bullet first
                    E.Current(out _, out var p, out _);
                    if (p != null && p.Bullet != Bullet.None) { Edit(() => E.Bullets(null)); return true; }
                }
                { int a = E.Len > 0 ? E.Start : Math.Max(0, ctrl ? Word(s, active, -1) : Step(s, active, -1)), l = E.Len > 0 ? E.Len : active - a; if (l > 0) Edit(() => E.Type(a, l, "")); return true; }
            case Key.Delete:
                { int b = E.Len > 0 ? E.Start + E.Len : Math.Min(s.Length, ctrl ? Word(s, active, 1) : Step(s, active, 1)), a = E.Len > 0 ? E.Start : active; if (b > a) Edit(() => E.Type(a, b - a, "")); return true; }
        }
        return false;
    }

    void Edit(Action a)
    {
        onlyText = true;
        try { Ui.Guard(a); }
        finally { onlyText = false; }
        anchor = active = E.Start;
        SyncText();
    }

    void NextPlaceholder()
    {
        var l = Shp.Children(E.Tree).Where(s => Ctx.Ph(Shp.Inner(s)) != null && Shp.TxBody(s) != null && Ctx.PhType(Shp.Inner(s)) is not ("dt" or "ftr" or "sldNum")).ToList();
        int i = l.IndexOf(E.TextShape);
        if (i + 1 < l.Count) E.BeginText(l[i + 1]); else { E.NewSlide(); var f = Shp.Children(E.Tree).FirstOrDefault(Deck.IsEmptyPlaceholder); if (f != null) E.BeginText(f); }
    }

    void NextCell(int dc, int dr)
    {
        var tbl = E.Tbl;
        Editor.Where(E.TextCell, out int r, out int c);
        int rows = TableView.Rows(tbl).Count, cols = tbl.Element(N.A + "tblGrid").Elements().Count();
        XElement n;
        do
        {
            c += dc; r += dr;
            if (c >= cols) { c = 0; r++; }
            if (c < 0) { c = cols - 1; r--; }
            if (r < 0 || dr != 0 && r >= rows) return;
            // Tab in the last cell adds a row
            if (r >= rows) { E.InsertRow(true); tbl = E.Tbl; rows++; }
            n = TableView.CellAt(tbl, r, c);
        } while (n != null && (n.Bool("hMerge") || n.Bool("vMerge")));
        if (n == null) return;
        int len = Txt.Plain(n.Element(N.A + "txBody")).Length;
        E.BeginText(E.One, n, dr != 0 ? len : 0, dr != 0 ? 0 : len);
    }

    bool ShapeKey(Key k, bool ctrl, bool shift)
    {
        double step = ctrl ? 1 / Math.Max(.25, Zoom) : SnapGrid ? GridStep : 8;
        if (E.Sel.Count > 0 && k is Key.Left or Key.Right or Key.Up or Key.Down && E.Sel.Count > 0)
        {
            int x = k == Key.Left ? -1 : k == Key.Right ? 1 : 0, y = k == Key.Up ? -1 : k == Key.Down ? 1 : 0;
            if (nodes != null) return true;
            if (shift) Ui.Guard(() => E.Boxes("サイズ変更", (_, b) => { double w = b.W * (1 + x * .1), h = b.H * (1 - y * .1); b.X -= (w - b.W) / 2; b.Y -= (h - b.H) / 2; b.W = w; b.H = h; return b; }, "size"));
            else Ui.Guard(() => E.Nudge(x * step, y * step));
            return true;
        }
        switch (k)
        {
            case Key.Delete: case Key.Back: if (E.Sel.Count > 0) { Ui.Guard(E.Delete); return true; } return false;
            case Key.Tab: E.Cycle(shift); return true;
            case Key.Enter:
            case Key.F2:
                if (draft.Count > 1) { FinishDraft(false); return true; }
                if (crop != null) { crop = null; Overlay(); return true; }
                if (E.One != null && Shp.Kind(E.One) == "sp") { int n = Txt.Plain(Shp.TxBody(E.One)).Length; E.BeginText(E.One, null, 0, n); SyncText(); return true; }
                if (E.Tbl != null) { E.BeginText(E.One, TableView.CellAt(E.Tbl, 0, 0)); return true; }
                return false;
            case Key.PageUp: case Key.Up: case Key.Left: E.Go(E.Index - 1); return true;
            case Key.PageDown: case Key.Down: case Key.Right: E.Go(E.Index + 1); return true;
            case Key.Home: E.Go(0); return true;
            case Key.End: E.Go(E.Slides.Count - 1); return true;
            case Key.Space: return E.One == null || Shp.Kind(E.One) != "sp";
        }
        return false;
    }
}
