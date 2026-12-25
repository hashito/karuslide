using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Hakushi;

/// <summary>Slide thumbnails as a column or as the sorter grid. Only what is visible is rendered.</summary>
sealed class ThumbList : FrameworkElement
{
    sealed class Item { public Part Part; public Rect R; public Section Section; public int Number; public int Indent; }

    readonly Editor E;
    readonly bool grid;
    readonly List<Item> items = new();
    readonly Dictionary<Part, (BitmapSource Img, double W)> cache = new();
    readonly HashSet<Part> stale = new();
    readonly HashSet<string> closed = new();
    bool queued;
    int anchor = -1, drop = -1;
    Point? press;
    Part pressed;

    public double ThumbWidth = 160;
    public event Action<Point, Section> Menu;
    public event Action<Part> Open;

    public ThumbList(Editor e, bool grid)
    {
        E = e; this.grid = grid; Focusable = true; FocusVisualStyle = null; ClipToBounds = true; AllowDrop = false;
        System.Windows.Automation.AutomationProperties.SetName(this, grid ? "スライド一覧" : "スライドのサムネイル");
        e.Changed += OnChanged;
        e.PartChanged += () => { if (!E.SlideSel.Contains(E.Part)) { E.SlideSel.Clear(); if (E.Part != null) E.SlideSel.Add(E.Part); } InvalidateMeasure(); InvalidateVisual(); Dispatcher.BeginInvoke((Action)Reveal, DispatcherPriority.Loaded); };
    }

    void OnChanged(List<Part> parts)
    {
        var own = parts.Where(p => p.Name.StartsWith("/ppt/slides/", StringComparison.Ordinal)).ToList();
        if (parts.Count == 0 || parts.Any(p => !p.Name.StartsWith("/ppt/slides/", StringComparison.Ordinal) && !p.Name.StartsWith("/ppt/notesSlides/", StringComparison.Ordinal) && p != E.Deck.Pres && !p.Name.Contains("/comment") && !p.Name.StartsWith("/docProps", StringComparison.Ordinal))) foreach (var k in cache.Keys.ToList()) stale.Add(k);
        foreach (var p in own) stale.Add(p.Name.EndsWith(".rels", StringComparison.Ordinal) ? E.Deck.Pkg[p.Name.Replace("/_rels/", "/").Replace(".rels", "")] ?? p : p);
        if (parts.Count == 0) { cache.Clear(); closed.Clear(); }
        InvalidateMeasure(); InvalidateVisual();
    }

    ScrollViewer Sv => Parent as ScrollViewer;

    protected override Size MeasureOverride(Size a)
    {
        items.Clear();
        if (E.Deck == null) return new Size(0, 0);
        double width = Math.Max(80, double.IsInfinity(a.Width) ? 200 : a.Width), ratio = E.Deck.Size.Height / E.Deck.Size.Width;
        if (E.IsMasterView)
        {
            double y0 = 10;
            foreach (var m in E.Deck.Masters)
            {
                double w = grid ? ThumbWidth : width - 44;
                items.Add(new Item { Part = m, R = new Rect(30, y0, w, w * ratio) }); y0 += w * ratio + 12;
                foreach (var l in E.Deck.LayoutsOf(m)) { double lw = w * .82; items.Add(new Item { Part = l, Indent = 1, R = new Rect(30 + w - lw, y0, lw, lw * ratio) }); y0 += lw * ratio + 12; }
            }
            return new Size(width, y0);
        }
        var slides = E.Slides;
        var secs = E.Deck.Sections;
        double tw = grid ? ThumbWidth : width - 48, th = tw * ratio, x = 0, y = 10;
        int cols = grid ? Math.Max(1, (int)((width - 20) / (tw + 34))) : 1, n = 0, col = 0;
        void Put(Part p) { n++; x = grid ? 34 + col * (tw + 34) : 34; items.Add(new Item { Part = p, Number = n, R = new Rect(x, y, tw, th) }); if (++col >= cols) { col = 0; y += th + (grid ? 30 : 12); } }
        void End() { if (col > 0) { col = 0; y += th + (grid ? 30 : 12); } }
        if (secs.Count == 0) foreach (var s in slides) Put(s);
        else
            foreach (var s in secs)
            {
                End();
                items.Add(new Item { Section = s, R = new Rect(6, y, width - 12, 24) }); y += 30;
                foreach (var p in s.SlideIds.Select(E.Deck.SlideById).Where(p => p != null)) if (closed.Contains(s.Id)) n++; else Put(p);
            }
        End();
        return new Size(width, y + 10);
    }

    static readonly Brush accent = new SolidColorBrush(Color.FromRgb(0x4F, 0x5B, 0xD5));

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        double top = Sv?.VerticalOffset ?? 0, bottom = top + (Sv?.ViewportHeight ?? RenderSize.Height);
        FormattedText T(string s, double z, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), z, b, 1);
        var gray = new SolidColorBrush(Color.FromRgb(0xD4, 0xD4, 0xD8));
        for (int i = 0; i < items.Count; i++)
        {
            var it = items[i];
            if (it.R.Bottom < top - 30 || it.R.Y > bottom + 30) continue;
            if (it.Section != null)
            {
                bool c = closed.Contains(it.Section.Id);
                dc.DrawText(T((c ? "▸ " : "▾ ") + it.Section.Name + $"  ({it.Section.SlideIds.Count})", 11.5, Ui.Ink), new Point(it.R.X + 4, it.R.Y + 5));
                continue;
            }
            bool sel = E.SlideSel.Contains(it.Part), cur = it.Part == E.Part;
            if (cache.TryGetValue(it.Part, out var b)) dc.DrawImage(b.Img, it.R); else dc.DrawRectangle(Brushes.White, null, it.R);
            if (!cache.ContainsKey(it.Part) || stale.Contains(it.Part) || Math.Abs(b.W - it.R.Width) > it.R.Width * .3) Queue();
            bool hidden = it.Number > 0 && Deck.IsHidden(it.Part);
            if (hidden) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), null, it.R);
            var f = it.R; f.Inflate(sel ? 2.5 : .5, sel ? 2.5 : .5);
            dc.DrawRoundedRectangle(null, new Pen(sel ? accent : gray, sel ? cur ? 2.5 : 2 : 1), f, 3, 3);
            if (it.Number > 0)
            {
                var t = T(it.Number.ToString(X.Inv), 11, cur ? accent : Ui.Muted);
                var at = new Point(it.R.X - 9 - t.Width, it.R.Y);
                dc.DrawText(t, at);
                if (hidden) dc.DrawLine(new Pen(Ui.Muted, 1.2), at, new Point(at.X + t.Width, at.Y + t.Height));
                var tr = Transitions.Read(it.Part.Root);
                bool an = it.Part.Root.Element(N.P + "timing") != null;
                if (tr.Id != "none" || an) dc.DrawText(T("★", 10, new SolidColorBrush(Color.FromRgb(0xE0, 0xA0, 0x20))), new Point(it.R.X - 20, it.R.Y + 16));
                if (grid && tr.After is double s) dc.DrawText(T(TimeSpan.FromSeconds(s).ToString(@"mm\:ss", X.Inv), 11, Ui.Muted), new Point(it.R.Right - 32, it.R.Bottom + 5));
            }
        }
        if (drop >= 0)
        {
            var l = items.Where(i => i.Part != null).ToList();
            if (l.Count == 0) return;
            var a = l[Math.Min(drop, l.Count - 1)].R;
            var pen = new Pen(accent, 2.5);
            if (grid) { double x = drop < l.Count ? a.X - 17 : a.Right + 14; dc.DrawLine(pen, new Point(x, a.Y), new Point(x, a.Bottom)); }
            else { double y = drop < l.Count ? a.Y - 6 : a.Bottom + 6; dc.DrawLine(pen, new Point(a.X, y), new Point(a.Right, y)); }
        }
    }

    void Queue() { if (!queued) { queued = true; Dispatcher.BeginInvoke((Action)RenderNext, DispatcherPriority.Background); } }

    void RenderNext()
    {
        queued = false;
        if (!IsVisible || E.Deck == null) return;
        double top = Sv?.VerticalOffset ?? 0, bottom = top + (Sv?.ViewportHeight ?? 2000);
        var next = items.Where(i => i.Part != null && i.R.Bottom > top - 200 && i.R.Y < bottom + 200).OrderBy(i => i.Part == E.Part ? 0 : 1).FirstOrDefault(i => stale.Contains(i.Part) || !cache.TryGetValue(i.Part, out var c) || Math.Abs(c.W - i.R.Width) > i.R.Width * .3);
        if (next == null) return;
        stale.Remove(next.Part);
        double scale = next.R.Width / E.Deck.Size.Width * (PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1);
        var img = Renderer.ToBitmap(new Renderer(E.Deck, next.Part, new RenderOptions { Edit = E.IsMasterView }).Slide(), E.Deck.Size, scale);
        img.Freeze();
        cache[next.Part] = (img, next.R.Width);
        if (cache.Count > 400) foreach (var k in cache.Keys.Where(k => !items.Any(i => i.Part == k && i.R.Bottom > top - 2000 && i.R.Y < bottom + 2000)).ToList()) cache.Remove(k);
        InvalidateVisual();
        Queue();
    }

    public void OnScrolled() => InvalidateVisual();

    void Reveal()
    {
        var i = items.FirstOrDefault(x => x.Part == E.Part);
        if (i == null || Sv == null) return;
        if (i.R.Y < Sv.VerticalOffset) Sv.ScrollToVerticalOffset(i.R.Y - 10); else if (i.R.Bottom > Sv.VerticalOffset + Sv.ViewportHeight) Sv.ScrollToVerticalOffset(i.R.Bottom - Sv.ViewportHeight + 10);
    }

    Item At(Point p) => items.FirstOrDefault(i => new Rect(i.Section != null ? i.R.X : i.R.X - 30, i.R.Y - 4, i.R.Width + (i.Section != null ? 0 : 34), i.R.Height + 8).Contains(p));

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var p = e.GetPosition(this);
        var it = At(p);
        e.Handled = true;
        if (e.ChangedButton == MouseButton.Right) { if (it?.Part != null && !E.SlideSel.Contains(it.Part)) Pick(it.Part, false, false); Menu?.Invoke(p, it?.Section); return; }
        if (e.ChangedButton != MouseButton.Left || it == null) return;
        if (it.Section != null) { if (!closed.Remove(it.Section.Id)) closed.Add(it.Section.Id); InvalidateMeasure(); InvalidateVisual(); return; }
        if (e.ClickCount == 2) { Open?.Invoke(it.Part); return; }
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (ctrl || shift || !E.SlideSel.Contains(it.Part)) Pick(it.Part, ctrl, shift); else if (it.Part != E.Part) Pick(it.Part, true, false, true);
        press = p; pressed = it.Part;
        CaptureMouse();
    }

    void Pick(Part p, bool add, bool range, bool keep = false)
    {
        var l = items.Where(i => i.Part != null).Select(i => i.Part).ToList();
        int i = l.IndexOf(p);
        if (E.IsMasterView) { E.SlideSel.Clear(); E.SlideSel.Add(p); E.Go(p); InvalidateVisual(); return; }
        if (range && anchor >= 0) { E.SlideSel.Clear(); for (int k = Math.Min(anchor, i); k <= Math.Max(anchor, i) && k < l.Count; k++) E.SlideSel.Add(l[k]); }
        else if (add) { if (!keep && E.SlideSel.Contains(p) && E.SlideSel.Count > 1) { E.SlideSel.Remove(p); InvalidateVisual(); return; } if (!E.SlideSel.Contains(p)) E.SlideSel.Add(p); anchor = i; }
        else { E.SlideSel.Clear(); E.SlideSel.Add(p); anchor = i; }
        E.Go(p);
        if (E.Sel.Count > 0) E.Select(Enumerable.Empty<XElement>());
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (press == null || e.LeftButton != MouseButtonState.Pressed || E.IsMasterView) return;
        var p = e.GetPosition(this);
        if (drop < 0 && (p - press.Value).Length < 6) return;
        var l = items.Where(i => i.Part != null).ToList();
        drop = l.Count;
        for (int i = 0; i < l.Count; i++) if (grid ? p.Y < l[i].R.Bottom + 15 && p.X < l[i].R.X + l[i].R.Width / 2 || p.Y < l[i].R.Y - 15 : p.Y < l[i].R.Y + l[i].R.Height / 2) { drop = i; break; }
        if (Sv != null) { var v = e.GetPosition(Sv); if (v.Y < 24) Sv.LineUp(); else if (v.Y > Sv.ViewportHeight - 24) Sv.LineDown(); }
        InvalidateVisual();
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (press == null) return;
        ReleaseMouseCapture();
        int to = drop;
        press = null; drop = -1;
        if (to >= 0)
        {
            var l = items.Where(i => i.Part != null).Select(i => i.Part).ToList();
            int at = to < l.Count ? E.Slides.IndexOf(l[to]) : E.Slides.Count;
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) Ui.Guard(() => { E.DuplicateSlides(); E.MoveSlides(at); }); else Ui.Guard(() => E.MoveSlides(at));
        }
        else if (Keyboard.Modifiers == ModifierKeys.None && E.SlideSel.Count > 1 && e.ChangedButton == MouseButton.Left) Pick(pressed, false, false);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var l = items.Where(i => i.Part != null).Select(i => i.Part).ToList();
        int i = l.IndexOf(E.Part), cols = grid ? Math.Max(1, items.Count(x => x.Part != null && x.R.Y == items.First(y => y.Part != null).R.Y)) : 1;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) return;
        int to = e.Key switch { Key.Up => i - cols, Key.Down => i + cols, Key.Left or Key.PageUp => i - 1, Key.Right or Key.PageDown => i + 1, Key.Home => 0, Key.End => l.Count - 1, _ => int.MinValue };
        if (to != int.MinValue) { if (l.Count > 0) { if (shift && anchor < 0) anchor = i; Pick(l[Math.Max(0, Math.Min(l.Count - 1, to))], false, shift); } e.Handled = true; return; }
        if (e.Key is Key.Delete or Key.Back) { e.Handled = true; Ui.Guard(() => { if (E.IsMasterView) DeleteMaster?.Invoke(); else E.DeleteSlides(); }); }
        else if (e.Key == Key.Enter) { e.Handled = true; Ui.Guard(() => { if (grid) Open?.Invoke(E.Part); else if (!E.IsMasterView) E.NewSlide(); }); }
    }

    public event Action DeleteMaster;
    public void SelectAll() { E.SlideSel.Clear(); E.SlideSel.AddRange(E.Slides); InvalidateVisual(); }
    public void Collapse(bool all) { closed.Clear(); if (all) foreach (var s in E.Deck.Sections) closed.Add(s.Id); InvalidateMeasure(); InvalidateVisual(); }
}
