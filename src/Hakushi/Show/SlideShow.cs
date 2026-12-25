using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Hakushi;

/// <summary>Strokes and the laser pointer above the running slide.</summary>
sealed class InkLayer : FrameworkElement
{
    public sealed class Stroke { public List<Point> P = new(); public Color Color; public double Width; public bool Marker; }
    readonly SlidePlayer player;
    public readonly Dictionary<Part, List<Stroke>> Ink = new();
    public Stroke Draft;
    public readonly List<(Point P, int Time)> Laser = new();
    public Point? Dot;
    public bool Hidden;

    public InkLayer(SlidePlayer p) { player = p; IsHitTestVisible = false; }
    public List<Stroke> Here { get { if (player.Current == null) return new List<Stroke>(); if (!Ink.TryGetValue(player.Current, out var l)) Ink[player.Current] = l = new List<Stroke>(); return l; } }

    protected override void OnRender(DrawingContext dc)
    {
        if (player.Ended || player.Current == null) return;
        dc.PushTransform(new MatrixTransform(player.Map));
        if (!Hidden) foreach (var s in Draft == null ? Here : Here.Concat(new[] { Draft }))
        {
            var pen = new Pen(new SolidColorBrush(s.Marker ? Color.FromArgb(110, s.Color.R, s.Color.G, s.Color.B) : s.Color), s.Width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            if (s.P.Count == 1) dc.DrawLine(pen, s.P[0], s.P[0] + new Vector(.1, 0));
            else { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(s.P[0], false, false); c.PolyLineTo(s.P.Skip(1).ToList(), true, true); } dc.DrawGeometry(null, pen, g); }
        }
        dc.Pop();
        if (Dot is Point d)
        {
            var b = new RadialGradientBrush { GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(Color.FromRgb(255, 40, 40), .35), new GradientStop(Color.FromArgb(0, 255, 0, 0), 1) } };
            dc.DrawEllipse(b, null, d, 14, 14);
        }
    }
}

/// <summary>The full screen show, optionally with a presenter window on another monitor.</summary>
sealed class SlideShow : Window
{
    public sealed class Options { public List<Part> Slides; public int Start; public bool Windowed, Rehearse, Record, Presenter, Kiosk; }

    readonly Editor E;
    readonly Options o;
    readonly SlidePlayer player;
    readonly InkLayer ink;
    readonly Grid layers = new();
    readonly Border cover = new() { Visibility = Visibility.Collapsed };
    readonly StackPanel bar;
    readonly DispatcherTimer idle;
    readonly System.Diagnostics.Stopwatch total = System.Diagnostics.Stopwatch.StartNew();
    readonly Dictionary<Part, double> times = new();
    readonly Dictionary<Part, string> takes = new();
    PresenterView presenter;
    Border rehearseBar;
    TextBlock rehearseText;
    string tool = "arrow", digits = "";
    Color penColor = Colors.Red;
    bool pointerHidden, paused, done;
    Recorder mic;

    public SlidePlayer Player => player;
    public InkLayer InkLayer => ink;
    public TimeSpan Elapsed => total.Elapsed;
    public Editor Editor => E;

    static SlideShow open;
    /// <summary>Where tests put the windows instead of covering a monitor.</summary>
    internal static Point? Park;
    internal static SlideShow Current => open;
    static void Parked(Window w) { var p = Park.Value; w.WindowState = WindowState.Normal; w.WindowStartupLocation = WindowStartupLocation.Manual; w.ShowActivated = false; w.ShowInTaskbar = false; w.Topmost = false; w.Left = p.X; w.Top = p.Y; w.Width = 1200; w.Height = 720; }

    /// <summary>Starts a show from the settings of the presentation.</summary>
    public static void Run(Editor e, int start, string custom = null, bool rehearse = false, bool record = false, bool presenter = false, bool reading = false)
    {
        if (open != null) { open.Activate(); return; }
        if (e.Slides.Count == 0) return;
        e.EndText();
        var p = e.Deck.ShowPr(false);
        var all = e.Slides;
        var list = all.ToList();
        custom ??= p.El(N.P + "custShow") is XElement cs && start <= 0 ? e.Deck.CustomShows.ElementAtOrDefault(cs.Int("id")).Key : null;
        if (custom != null) { list = e.Deck.CustomShows.FirstOrDefault(c => c.Key == custom).Value ?? list; start = 0; }
        else if (p.El(N.P + "sldRg") is XElement rg && start <= 0) { list = all.Skip(rg.Int("st", 1) - 1).Take(rg.Int("end", all.Count) - rg.Int("st", 1) + 1).ToList(); start = 0; }
        if (list.Count == 0) list = all.ToList();
        start = Math.Max(0, start);
        if (start == 0) while (start < list.Count - 1 && Deck.IsHidden(list[start])) start++;
        bool kiosk = p.El(N.P + "kiosk") != null && !rehearse && !record;
        var w = new SlideShow(e, new Options { Slides = list, Start = start, Windowed = reading || p.El(N.P + "browse") != null, Rehearse = rehearse || record, Record = record, Kiosk = kiosk, Presenter = presenter || Settings.Get("presenter", true) && Screens.All().Count > 1 && !rehearse && !reading });
        w.player.Animate = p.Bool("showAnimation", true); w.player.UseTimings = p.Bool("useTimings", true) && !rehearse && !record; w.player.Loop = p.Bool("loop") || kiosk;
        if (p.El(N.P + "penClr") is XElement pc && e.Ctx.ClrIn(pc) is Color c) w.penColor = c;
        open = w;
        w.Closed += (_, _) => open = null;
        w.Begin();
    }

    SlideShow(Editor e, Options o)
    {
        E = e; this.o = o;
        Title = "スライド ショー - " + App.Name; Background = Brushes.Black; UseLayoutRounding = true; FontFamily = Ui.Font;
        player = new SlidePlayer(e.Deck, o.Slides);
        ink = new InkLayer(player);
        System.Windows.Automation.AutomationProperties.SetName(player, "スライド ショー");
        bar = Toolbar();
        layers.Children.Add(player); layers.Children.Add(ink); layers.Children.Add(cover); layers.Children.Add(bar);
        Content = layers;
        if (o.Windowed) { Width = 1000; Height = 640; WindowStartupLocation = WindowStartupLocation.CenterScreen; Title = "閲覧表示 - " + App.Name; }
        else { WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = true; Topmost = !System.Diagnostics.Debugger.IsAttached && !o.Presenter; }
        player.Finished += Close;
        player.Moved += OnMoved;
        player.OpenUrl += Url;
        player.CustomShow += id => { if (int.TryParse(id, out var n) && e.Deck.CustomShows.ElementAtOrDefault(n).Value is List<Part> l && l.Count > 0) { player.Slides = l; player.Go(0); } };
        idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        idle.Tick += (_, _) => { idle.Stop(); if (!bar.IsMouseOver && tool == "arrow") { Cursor = Cursors.None; bar.Opacity = 0; } };
        MouseMove += (_, a) => Move(a); MouseLeftButtonDown += Down; MouseLeftButtonUp += Up; MouseWheel += (_, a) => Wheel(a);
        MouseRightButtonUp += (_, a) => { if (!o.Kiosk) { Cursor = Cursors.Arrow; Context().IsOpen = true; } };
        PreviewKeyDown += Keys;
        Deactivated += (_, _) => Cursor = Cursors.Arrow;
        Closed += (_, _) => Finish();
    }

    void Begin()
    {
        if (Park != null)
        {
            Parked(this); Show();
            if (o.Rehearse) Rehearsal();
            if (o.Presenter) { presenter = new PresenterView(this); Parked(presenter); presenter.Show(); }
            player.Go(o.Start);
            return;
        }
        var screens = Screens.All();
        int want = int.TryParse(Settings.Get("screen", "-1"), out var k) && k >= 0 && k < screens.Count ? k : -1;
        var main = screens.FirstOrDefault(s => s.Primary);
        var target = want >= 0 ? screens[want] : screens.Count > 1 && o.Presenter ? screens.First(s => !s.Primary) : main;
        if (!o.Windowed && screens.Count > 0) { Left = target.X; Top = target.Y; Screens.Cover(this, target); }
        if (o.Presenter && screens.Count < 2 && !o.Windowed)
        {
            // one monitor: only the presenter window is visible and the show runs behind it
            Topmost = false;
        }
        Show();
        if (!o.Windowed && screens.Count > 0) Screens.Cover(this, target);
        if (o.Rehearse) Rehearsal();
        if (o.Presenter) { presenter = new PresenterView(this) { Owner = null }; presenter.Closed += (_, _) => { presenter = null; Close(); }; presenter.Show(); presenter.Activate(); }
        else Activate();
        Dispatcher.BeginInvoke((Action)(() => player.Go(o.Start)), DispatcherPriority.Loaded);
        Focus();
    }

    // ---- leaving -----------------------------------------------------------------------------

    void Finish()
    {
        if (done) return;
        done = true;
        idle.Stop();
        StoreTime(); StopTake();
        player.Dispose();
        if (presenter != null) { var p = presenter; presenter = null; p.Close(); }
        var last = player.Current;
        Application.Current.MainWindow?.Activate();
        if (last != null && E.Slides.Contains(last) && !E.IsMasterView) E.Go(last);
        if (o.Rehearse && times.Count > 0)
        {
            var sum = TimeSpan.FromSeconds(times.Values.Sum());
            if (Dialogs.Ask(o.Record ? "録音" : "リハーサル", $"所要時間は {sum:h\\:mm\\:ss} です。スライドのタイミング{(takes.Count > 0 ? "とナレーション" : "")}を保存しますか?", "保存", "保存しない") == 0) Ui.Guard(SaveTimes);
            foreach (var f in takes.Values) Recorder.Discard(f);
        }
        if (ink.Ink.Values.Any(l => l.Count > 0) && Dialogs.Ask("インク注釈", "スライド ショーで書き込んだインクを保存しますか?", "保存", "破棄") == 0) Ui.Guard(SaveInk);
    }

    void SaveTimes() => E.Do("タイミングの記録", () =>
    {
        foreach (var kv in times)
        {
            var t = Transitions.Read(kv.Key.Root);
            t.After = Math.Round(kv.Value, 1);
            Transitions.Write(kv.Key.Root, t);
            if (takes.TryGetValue(kv.Key, out var f) && File.Exists(f)) E.AddNarration(kv.Key, File.ReadAllBytes(f));
        }
    });

    void SaveInk() => E.Do("インク注釈", () =>
    {
        foreach (var kv in ink.Ink)
            foreach (var s in kv.Value.Where(s => s.P.Count > 1))
            {
                var l = SlideView.Simplify(s.P, .6);
                var g = l.Count < 3 ? new PathGeometry(new[] { new PathFigure(l[0], new[] { new PolyLineSegment(l.Skip(1), true) }, false) }) : SlideView.Curve(l, false);
                var x = Editor.Freeform(g, g.Bounds, "インク");
                SlideView.Ink(x, s.Marker, s.Color, (s.Marker ? s.Width / 3.75 : s.Width) * .75);
                E.Put(x, Shp.Tree(kv.Key));
            }
    });

    void Url(string u)
    {
        if (!Uri.TryCreate(u, UriKind.RelativeOrAbsolute, out var uri)) return;
        if (!uri.IsAbsoluteUri && E.Deck.Path != null) uri = new Uri(new Uri(E.Deck.Path), uri);
        if (!uri.IsAbsoluteUri) return;
        var v = LinkSafety.Check(uri);
        Topmost = false;
        if (v == LinkSafety.Verdict.Block) { Dialogs.Message("リンク", "安全のため、このリンクは開きません（プログラムを実行できる種類です）。\n\n" + uri); return; }
        // anything that is not a plain web address can start a program, so it is confirmed first
        if (v == LinkSafety.Verdict.Ask && Dialogs.Ask("リンクを開く", $"次の場所を開きます。信頼できる場合だけ続けてください。\n\n{uri}", "開く", "キャンセル") != 0) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.IsFile ? uri.LocalPath : uri.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException) { Dialogs.Message("リンク", "開けませんでした: " + ex.Message); }
    }

    // ---- rehearsal and recording --------------------------------------------------------------------

    Part timed; System.Diagnostics.Stopwatch slideWatch = new();
    void OnMoved()
    {
        if (o.Rehearse && player.Current != timed) { StoreTime(); StopTake(); if (!player.Ended) { timed = player.Current; slideWatch.Restart(); StartTake(); } else timed = null; }
        ink.InvalidateVisual();
        presenter?.Sync();
    }
    void StoreTime() { if (o.Rehearse && timed != null) times[timed] = slideWatch.Elapsed.TotalSeconds; }
    void StartTake()
    {
        if (!o.Record || timed == null) return;
        try { mic = new Recorder(); mic.Start(); }
        catch (InvalidOperationException ex) { mic = null; if (rehearseText != null) rehearseText.ToolTip = ex.Message; }
    }
    void StopTake() { if (mic == null) return; var f = mic.Stop(); mic = null; if (timed != null && f != null) { if (takes.TryGetValue(timed, out var old)) Recorder.Discard(old); takes[timed] = f; } }

    void Rehearsal()
    {
        rehearseText = new TextBlock { Foreground = Brushes.White, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
        Button B(string icon, string tip, Action a) => Ui.Btn(Ui.Icon(icon, 15, Brushes.White), a, tip).With(b => { b.Width = 32; b.Height = 30; });
        rehearseBar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(220, 35, 35, 38)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(16),
            Cursor = Cursors.Arrow,
            Child = Ui.Row(B("next", "次へ", player.Next), B("pause", "一時停止", Pause), B("undo", "このスライドをやり直す", Redo), o.Record ? new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = Brushes.Red, Margin = new Thickness(8, 0, 0, 0) } : null, rehearseText, B("close", "終了", Close))
        };
        rehearseBar.MouseLeftButtonDown += (_, e) => e.Handled = true;
        layers.Children.Add(rehearseBar);
        var t = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => rehearseText.Text = $"{slideWatch.Elapsed:m\\:ss}   合計 {total.Elapsed:h\\:mm\\:ss}", Dispatcher);
        Closed += (_, _) => t.Stop();
    }
    void Pause() { paused = !paused; if (paused) { slideWatch.Stop(); total.Stop(); mic?.Pause(); } else { slideWatch.Start(); total.Start(); mic?.Resume(); } }
    void Redo() { StopTake(); int i = player.Index; timed = null; player.Go(i, false); }

    // ---- toolbar and menu --------------------------------------------------------------------------------

    StackPanel Toolbar()
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24), Opacity = 0, Cursor = Cursors.Arrow };
        void Add(string icon, string tip, Action a)
        {
            var b = Ui.Btn(Ui.Icon(icon, 15, Brushes.White), a, tip);
            b.Width = b.Height = 36; b.Margin = new Thickness(3); b.Background = new SolidColorBrush(Color.FromArgb(150, 60, 60, 64)); b.Focusable = false;
            p.Children.Add(b);
        }
        Add("prev", "前へ", player.Prev); Add("next", "次へ", player.Next);
        Add("pen", "ペンとレーザー ポインター", () => { var m = Ui.Menu(PenItems().ToArray()); m.Open(p, System.Windows.Controls.Primitives.PlacementMode.Top); });
        Add("sorter", "すべてのスライドを表示", Overview); Add("search", "拡大", () => Tool("zoom")); Add("more", "その他", () => Context().IsOpen = true);
        p.MouseLeftButtonDown += (_, e) => e.Handled = true;
        if (o.Kiosk) p.Visibility = Visibility.Collapsed;
        return p;
    }

    public IEnumerable<object> PenItems()
    {
        yield return Ui.Item("矢印", () => Tool("arrow"), "select", "Ctrl+A", true, tool == "arrow");
        yield return Ui.Item("レーザー ポインター", () => Tool("laser"), null, "Ctrl+L", true, tool == "laser");
        yield return Ui.Item("ペン", () => Tool("pen"), "pen", "Ctrl+P", true, tool == "pen");
        yield return Ui.Item("蛍光ペン", () => Tool("marker"), "highlight", "Ctrl+I", true, tool == "marker");
        yield return Ui.Item("消しゴム", () => Tool("eraser"), "eraser", "Ctrl+E", true, tool == "eraser");
        yield return Ui.Item("スライド上のインクをすべて消去", Erase, null, "E");
        yield return Ui.Sub("インクの色", new[] { ("赤", Colors.Red), ("青", Colors.Blue), ("緑", Color.FromRgb(0, 160, 0)), ("黄", Colors.Yellow), ("白", Colors.White), ("黒", Colors.Black) }.Select(c => (object)Ui.Item(c.Item1, () => penColor = c.Item2, null, null, true, penColor == c.Item2)));
    }

    ContextMenu Context() => Ui.Menu(
        Ui.Item("次へ", player.Next, "next", "N"), Ui.Item("前へ", player.Prev, "prev", "P"), Ui.Item("最後に表示したスライド", player.LastViewed), Ui.Item("すべてのスライドを表示", Overview, "sorter", "Ctrl+S"), null,
        Ui.Sub("セクション", E.Deck.Sections.Select(s => (object)Ui.Item(s.Name, () => { if (s.SlideIds.Select(E.Deck.SlideById).FirstOrDefault() is Part q) player.Go(Math.Max(0, player.Slides.IndexOf(q))); }))), Ui.Sub("目的別スライド ショー", E.Deck.CustomShows.Select(c => (object)Ui.Item(c.Key, () => { if (c.Value.Count > 0) { player.Slides = c.Value; player.Go(0); } }))),
        Ui.Sub("ポインター オプション", PenItems()), Ui.Item("画面を拡大", () => Tool("zoom"), "search"), Ui.Sub("スクリーン", new object[] { Ui.Item("黒い画面", () => Cover(Brushes.Black), null, "B"), Ui.Item("白い画面", () => Cover(Brushes.White), null, "W"), Ui.Item("インクの表示/非表示", () => { ink.Hidden = !ink.Hidden; ink.InvalidateVisual(); }, null, "Ctrl+M") }), null,
        Ui.Item("ヘルプ", Help, "help", "F1"), Ui.Item("スライド ショーの終了", Close, "close", "Esc"));

    public void Tool(string t)
    {
        if (t == "zoom" && player.Zoom > 1) t = "arrow";
        if (t != "zoom") { player.Zoom = 1; player.Replace(); }
        tool = t; ink.Dot = null; ink.InvalidateVisual();
        Cursor = t switch { "laser" => Cursors.None, "pen" or "marker" => Cursors.Pen, "eraser" => Cursors.Cross, "zoom" => Cursors.Cross, _ => Cursors.Arrow };
    }

    public void Erase() { ink.Here.Clear(); ink.InvalidateVisual(); presenter?.Sync(); }
    public void Cover(Brush b) { bool same = cover.Visibility == Visibility.Visible && cover.Background == b; cover.Background = b; cover.Visibility = same ? Visibility.Collapsed : Visibility.Visible; }

    public void Overview()
    {
        bool top = Topmost; Topmost = false;
        Cursor = Cursors.Arrow;
        var l = Dialogs.PickSlides(E.Deck, "すべてのスライド", false, "表示");
        Topmost = top;
        if (l?.Count > 0) { int i = player.Slides.IndexOf(l[0]); if (i >= 0) player.Go(i); else player.Go(l[0], true, false, player.Index); }
        Activate();
    }

    void Help()
    {
        Topmost = false; Cursor = Cursors.Arrow;
        Dialogs.Message("スライド ショーのヘルプ", "次へ: N, Enter, Space, →, ↓, PageDown\n前へ: P, BackSpace, ←, ↑, PageUp\nスライドへ移動: 番号 + Enter\n最初 / 最後: Home / End\n次の非表示スライド: H\n黒い画面 / 白い画面: B / W\nすべてのスライド: Ctrl+S、または G\nレーザー ポインター: Ctrl+L\nペン / 蛍光ペン / 消しゴム: Ctrl+P / Ctrl+I / Ctrl+E\n矢印に戻す: Ctrl+A\nインクを消去 / 表示切替: E / Ctrl+M\n拡大 / 縮小: Ctrl+プラス / Ctrl+マイナス\nメディアの再生 / 停止 / ミュート: Alt+P / Alt+Q / Alt+U\n終了: Esc");
        Activate();
    }

    // ---- input ---------------------------------------------------------------------------------------------

    void Move(MouseEventArgs a)
    {
        var p = a.GetPosition(player);
        if (tool == "laser") { ink.Dot = p; ink.InvalidateVisual(); return; }
        if (ink.Draft != null) { ink.Draft.P.Add(player.ToSlide(p)); ink.InvalidateVisual(); return; }
        if (tool == "eraser" && a.LeftButton == MouseButtonState.Pressed) { Rub(p); return; }
        if (tool == "zoom" && player.Zoom > 1 && a.LeftButton == MouseButtonState.Pressed) { player.ZoomAt = Point.Subtract(player.ZoomAt, (p - pan) / player.Map.M11); pan = p; player.Replace(); return; }
        if (tool != "arrow") return;
        player.Hover(p);
        if (pointerHidden) return;
        Cursor = player.Interactive(p) ? Cursors.Hand : Cursors.Arrow;
        bar.Opacity = 1; idle.Stop(); idle.Start();
    }

    Point pan; bool panned;
    void Down(object s, MouseButtonEventArgs a)
    {
        if (a.Handled) return;
        var p = a.GetPosition(player);
        if (cover.Visibility == Visibility.Visible) { cover.Visibility = Visibility.Collapsed; return; }
        if (tool is "pen" or "marker") { ink.Draft = new InkLayer.Stroke { Color = tool == "marker" && penColor == Colors.Red ? Colors.Yellow : penColor, Width = tool == "marker" ? 16 : 4, Marker = tool == "marker", P = { player.ToSlide(p) } }; CaptureMouse(); return; }
        if (tool == "eraser") { Rub(p); return; }
        if (tool == "zoom") { pan = p; panned = player.Zoom > 1; if (!panned) { player.ZoomAt = player.ToSlide(p); player.Zoom = 2.5; player.Replace(); ink.InvalidateVisual(); } return; }
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { tool = "laser"; ink.Dot = p; ink.InvalidateVisual(); held = true; return; }
        if (player.Click(p)) return;
        if (o.Kiosk) return;
        if (player.Current == null || player.Ended || Transitions.Read(player.Current.Root).OnClick) player.Next();
    }
    bool held;

    void Up(object s, MouseButtonEventArgs a)
    {
        if (held) { held = false; Tool("arrow"); return; }
        if (ink.Draft == null) return;
        ReleaseMouseCapture();
        ink.Here.Add(ink.Draft); ink.Draft = null; ink.InvalidateVisual(); presenter?.Sync();
    }

    void Rub(Point p) { var q = player.ToSlide(p); if (ink.Here.RemoveAll(s => s.P.Any(x => (x - q).Length < 12 + s.Width / 2)) > 0) ink.InvalidateVisual(); }

    void Wheel(MouseWheelEventArgs a)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) { Zoom(a.Delta > 0 ? 1.25 : .8, player.ToSlide(a.GetPosition(player))); return; }
        if (o.Kiosk) return;
        if (a.Delta < 0) player.Next(); else player.Prev();
    }

    void Zoom(double by, Point at)
    {
        double z = Math.Max(1, Math.Min(6, player.Zoom * by));
        if (player.Zoom <= 1) player.ZoomAt = at;
        player.Zoom = z; tool = z > 1 ? "zoom" : "arrow"; Cursor = z > 1 ? Cursors.SizeAll : Cursors.Arrow;
        player.Replace(); ink.InvalidateVisual();
    }

    void Keys(object s, KeyEventArgs e) => e.Handled = Key(e);

    /// <summary>Handles the show keys; the presenter window forwards its keys here too.</summary>
    public bool Key(KeyEventArgs e)
    {
        var k = e.Key == System.Windows.Input.Key.System ? e.SystemKey : e.Key;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
        if (k == System.Windows.Input.Key.Escape) { if (cover.Visibility == Visibility.Visible) cover.Visibility = Visibility.Collapsed; else if (tool != "arrow") Tool("arrow"); else Close(); return true; }
        if (o.Kiosk) return false;
        if (alt) switch (k) { case System.Windows.Input.Key.P: player.MediaKey("play"); return true; case System.Windows.Input.Key.Q: player.MediaKey("stop"); return true; case System.Windows.Input.Key.U: player.MediaKey("mute"); return true; case System.Windows.Input.Key.Up: player.MediaKey("up"); return true; case System.Windows.Input.Key.Down: player.MediaKey("down"); return true; default: return false; }
        if (ctrl)
        {
            switch (k)
            {
                case System.Windows.Input.Key.L: Tool(tool == "laser" ? "arrow" : "laser"); return true;
                case System.Windows.Input.Key.P: Tool("pen"); return true;
                case System.Windows.Input.Key.I: Tool("marker"); return true;
                case System.Windows.Input.Key.E: Tool("eraser"); return true;
                case System.Windows.Input.Key.A: pointerHidden = false; Tool("arrow"); return true;
                case System.Windows.Input.Key.H: pointerHidden = true; Cursor = Cursors.None; bar.Opacity = 0; return true;
                case System.Windows.Input.Key.U: pointerHidden = false; return true;
                case System.Windows.Input.Key.M: ink.Hidden = !ink.Hidden; ink.InvalidateVisual(); return true;
                case System.Windows.Input.Key.S: Overview(); return true;
                case System.Windows.Input.Key.OemPlus: case System.Windows.Input.Key.Add: Zoom(1.25, new Point(E.Deck.Size.Width / 2, E.Deck.Size.Height / 2)); return true;
                case System.Windows.Input.Key.OemMinus: case System.Windows.Input.Key.Subtract: Zoom(.8, player.ZoomAt); return true;
                case System.Windows.Input.Key.T: Topmost = !Topmost; return true;
            }
            return false;
        }
        if (k >= System.Windows.Input.Key.D0 && k <= System.Windows.Input.Key.D9) { digits += (char)('0' + (k - System.Windows.Input.Key.D0)); return true; }
        if (k >= System.Windows.Input.Key.NumPad0 && k <= System.Windows.Input.Key.NumPad9) { digits += (char)('0' + (k - System.Windows.Input.Key.NumPad0)); return true; }
        if (k == System.Windows.Input.Key.Enter && digits.Length > 0) { if (int.TryParse(digits, out var n)) player.Go(Math.Max(1, Math.Min(player.Slides.Count, n)) - 1); digits = ""; return true; }
        digits = "";
        bool covered = cover.Visibility == Visibility.Visible;
        switch (k)
        {
            case System.Windows.Input.Key.N: case System.Windows.Input.Key.Enter: case System.Windows.Input.Key.Space: case System.Windows.Input.Key.Right: case System.Windows.Input.Key.Down: case System.Windows.Input.Key.PageDown: if (covered) cover.Visibility = Visibility.Collapsed; else player.Next(); return true;
            case System.Windows.Input.Key.P: case System.Windows.Input.Key.Back: case System.Windows.Input.Key.Left: case System.Windows.Input.Key.Up: case System.Windows.Input.Key.PageUp: if (covered) cover.Visibility = Visibility.Collapsed; else player.Prev(); return true;
            case System.Windows.Input.Key.Home: player.Go(0); return true;
            case System.Windows.Input.Key.End: player.Go(player.Slides.Count - 1); return true;
            case System.Windows.Input.Key.B: case System.Windows.Input.Key.OemPeriod: Cover(Brushes.Black); return true;
            case System.Windows.Input.Key.W: case System.Windows.Input.Key.OemComma: Cover(Brushes.White); return true;
            case System.Windows.Input.Key.E: Erase(); return true;
            case System.Windows.Input.Key.G: Overview(); return true;
            case System.Windows.Input.Key.S: player.UseTimings = !player.UseTimings; return true;
            case System.Windows.Input.Key.H: { int i = player.Slides.FindIndex(player.Index + 1, Deck.IsHidden); if (i >= 0) player.Go(i); return true; }
            case System.Windows.Input.Key.R: if (o.Rehearse) Redo(); return true;
            case System.Windows.Input.Key.F1: Help(); return true;
        }
        return false;
    }
}

/// <summary>Current slide, next slide, notes and clock for the speaker.</summary>
sealed class PresenterView : Window
{
    readonly SlideShow show;
    readonly Image next = new() { Stretch = Stretch.Uniform };
    readonly TextBlock notes = new() { TextWrapping = TextWrapping.Wrap, FontSize = 18, Foreground = Brushes.White }, clock = new() { Foreground = Brushes.White, FontSize = 24 }, time = new() { Foreground = Brushes.White, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Right }, count = new() { Foreground = Brushes.White, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 16, 0) };
    readonly System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

    public PresenterView(SlideShow s)
    {
        show = s;
        Title = "発表者ツール - " + App.Name; Background = new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x25)); Width = 1200; Height = 760; FontFamily = Ui.Font; UseLayoutRounding = true;
        WindowState = Screens.All().Count > 1 ? WindowState.Maximized : WindowState.Normal; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Button B(string icon, string tip, Action a) => Ui.Btn(Ui.Icon(icon, 17, Brushes.White), a, tip).With(b => { b.Width = 42; b.Height = 38; b.Margin = new Thickness(2); b.Focusable = false; });
        // the live picture mirrors everything the audience sees, including ink
        var live = new Border { Background = new VisualBrush((Visual)s.Content) { Stretch = Stretch.Uniform }, Margin = new Thickness(16, 8, 8, 8) };
        live.MouseLeftButtonDown += (_, _) => show.Player.Next();
        Button pen = null;
        pen = B("pen", "ペンとポインター", () => Ui.Menu(show.PenItems().ToArray()).Open(pen, System.Windows.Controls.Primitives.PlacementMode.Top));
        var bar = Ui.Row(B("prev", "前へ", s.Player.Prev), count, B("next", "次へ", s.Player.Next), pen, B("sorter", "すべてのスライド", s.Overview), B("hide", "黒い画面", () => s.Cover(Brushes.Black)), B("font+", "ノートを大きく", () => notes.FontSize = Math.Min(60, notes.FontSize + 3)), B("font-", "ノートを小さく", () => notes.FontSize = Math.Max(10, notes.FontSize - 3)), B("stop", "スライド ショーの終了", Close));
        bar.HorizontalAlignment = HorizontalAlignment.Center; bar.Margin = new Thickness(0, 4, 0, 12);
        var top = new DockPanel { Margin = new Thickness(16, 10, 8, 0) };
        var tools = Ui.Row(clock, B("pause", "タイマーの一時停止", () => { if (watch.IsRunning) watch.Stop(); else watch.Start(); }), B("reset", "タイマーのリセット", () => { if (watch.IsRunning) watch.Restart(); else watch.Reset(); }));
        top.Children.Add(tools); top.Children.Add(time);
        var left = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom);
        left.Children.Add(top); left.Children.Add(bar); left.Children.Add(live);
        var right = new Grid { Margin = new Thickness(8, 16, 16, 16) };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) }); right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
        var h = new TextBlock { Text = "次のスライド", Foreground = Brushes.LightGray, Margin = new Thickness(0, 0, 0, 8) };
        var sv = new ScrollViewer { Content = notes, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 16, 0, 0) };
        Grid.SetRow(next, 1); Grid.SetRow(sv, 2);
        right.Children.Add(h); right.Children.Add(next); right.Children.Add(sv);
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(right, 1); g.Children.Add(left); g.Children.Add(right);
        Content = g;
        PreviewKeyDown += (_, e) => e.Handled = show.Key(e);
        var t = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => { clock.Text = watch.Elapsed.ToString(@"h\:mm\:ss", X.Inv); time.Text = DateTime.Now.ToString("H:mm", X.Inv); }, Dispatcher);
        Closed += (_, _) => t.Stop();
    }

    Part shown;
    public void Sync()
    {
        var p = show.Player;
        count.Text = L.F("スライド {0} / {1}", Math.Min(p.Index + 1, p.Slides.Count), p.Slides.Count);
        if (p.Current == shown && !p.Ended) return;
        shown = p.Current;
        notes.Text = p.Ended || p.Current == null ? "" : show.Editor.Deck.GetNotes(p.Current) is { Length: > 0 } n ? n : "ノートはありません。";
        int i = p.Index + 1; while (i < p.Slides.Count && Deck.IsHidden(p.Slides[i])) i++;
        next.Source = p.Ended || i >= p.Slides.Count ? null : Renderer.SlideBitmap(show.Editor.Deck, p.Slides[i], 640);
    }
}

/// <summary>Microphone recording through the Windows multimedia interface.</summary>
sealed class Recorder
{
    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int mciSendString(string cmd, StringBuilder ret, int len, IntPtr cb);
    static int counter;
    readonly string name = "hakushirec" + ++counter;
    bool on;

    static void Send(string c) { int r = mciSendString(c, null, 0, IntPtr.Zero); if (r != 0) throw new InvalidOperationException("マイクで録音できませんでした (コード " + r + ")。"); }

    public void Start()
    {
        Send($"open new type waveaudio alias {name}");
        mciSendString($"set {name} bitspersample 16 channels 1 samplespersec 44100 bytespersec 88200 alignment 2", null, 0, IntPtr.Zero);
        try { Send($"record {name}"); on = true; } catch (InvalidOperationException) { mciSendString($"close {name}", null, 0, IntPtr.Zero); throw; }
    }
    public void Pause() { if (on) mciSendString($"pause {name}", null, 0, IntPtr.Zero); }
    public void Resume() { if (on) mciSendString($"resume {name}", null, 0, IntPtr.Zero); }

    public string Stop()
    {
        if (!on) return null;
        on = false;
        var f = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"hakushi-{Guid.NewGuid():N}.wav");
        mciSendString($"stop {name}", null, 0, IntPtr.Zero);
        mciSendString($"save {name} \"{f}\"", null, 0, IntPtr.Zero);
        mciSendString($"close {name}", null, 0, IntPtr.Zero);
        return File.Exists(f) ? f : null;
    }

    public static void Discard(string f) { try { File.Delete(f); } catch (IOException) { /* a temporary file in use is cleaned up by Windows later */ } }
}
