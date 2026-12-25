using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shell;

namespace Hakushi;

/// <summary>
/// The frame around the slide, in the look shared by the karu apps: a white top bar (badge and name, the
/// "やりたいことを入力" search in the middle, save / undo / redo and 発表 on the right), an action bar that floats
/// next to the selection, and a bottom bar with the slide dots and the zoom. The toolbox (tabs) opens only when asked.
/// </summary>
sealed partial class MainWindow
{
    readonly Border drawer = new() { Visibility = Visibility.Collapsed, Background = Brushes.White, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(12, 0, 12, 8), Padding = new Thickness(4, 0, 4, 2) };
    readonly Grid paletteLayer = new() { Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255)) };
    readonly TextBox ask = new() { BorderThickness = new Thickness(0), FontSize = 13, Padding = new Thickness(0), Background = Brushes.Transparent, VerticalContentAlignment = VerticalAlignment.Center };
    readonly StackPanel answers = new();
    readonly TextBlock paletteHead = Ui.Text("", 11);
    readonly System.Windows.Controls.Canvas floatLayer = new();
    readonly Border floatBar = new() { Background = Brushes.White, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(21), Padding = new Thickness(6, 4, 6, 4), Visibility = Visibility.Collapsed, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 14, ShadowDepth = 2, Opacity = .13, Direction = 270 } };
    readonly StackPanel floatText = Ui.Row(), floatShape = Ui.Row();
    readonly StackPanel dots = Ui.Row();
    readonly TextBlock fileName = Ui.Text("無題", 13, null, true), saved = Ui.Text("", 11.5);
    readonly Border toast = new() { Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2F, 0x36)), CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14), Opacity = 0, IsHitTestVisible = false };
    readonly System.Windows.Threading.DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    Button undoBtn, redoBtn, zoomBtn, maxBtn;
    Border pill;

    /// <summary>One row of the search: what it runs, and the small chip on the right (its category).</summary>
    internal sealed record PaletteHit(string Label, Action Run, string Icon, string Tip, string Chip, string Id = null);
    List<PaletteHit> hits = new();
    int pick;
    /// <summary>The category being browsed in the search, or null.</summary>
    string cat;

    /// <summary>The accent of the karu apps (藍).</summary>
    internal static readonly Brush Indigo = Frozen(0x4F, 0x5B, 0xD5), Tint = Frozen(0xEC, 0xEE, 0xFB), Hover = Frozen(0xF2, 0xF3, 0xF5), Sub = Frozen(0x8A, 0x90, 0x99), Edge = Frozen(0xDA, 0xDD, 0xE2);
    static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

    /// <summary>The toolbox chapters, named by what one wants to do rather than by menu.</summary>
    static readonly (string Tab, string Label, string Icon)[] Chapters =
    {
        ("insert", "足す", "add"), ("home", "文字と段落", "font"), ("draw", "描く", "pen"), ("design", "デザイン", "theme"),
        ("trans", "切り替え", "morph"), ("anim", "動き", "star"), ("show", "発表", "show"), ("review", "見直す", "comment"), ("view", "表示", "eye"),
    };

    void Chrome()
    {
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 48, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
        StateChanged += (_, _) => { if (Content is FrameworkElement r) r.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0); if (maxBtn != null) maxBtn.Content = Ui.Icon(WindowState == WindowState.Maximized ? "restore" : "max", 10); };
        toastTimer.Tick += (_, _) => { toastTimer.Stop(); toast.Opacity = 0; };
    }

    static T Live<T>(T e) where T : IInputElement { WindowChrome.SetIsHitTestVisibleInChrome(e, true); return e; }

    /// <summary>The badge: an indigo rounded square with a hand-drawn white ス (the same drawing as the program icon).</summary>
    internal static FrameworkElement Badge(double size = 26) => new Border
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size * .24),
        Background = Indigo,
        Child = new Viewbox { Child = new System.Windows.Controls.Canvas { Width = 100, Height = 100, Children = { new System.Windows.Shapes.Path { Data = Geometry.Parse("M30,27 H69 C62,50 46,66 25,77 M52,57 L75,77"), Stroke = Brushes.White, StrokeThickness = 11, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round } } } },
    };

    // ---- top bar ----------------------------------------------------------------------------------------------

    FrameworkElement TopBar()
    {
        var g = new Grid { Height = 48, Background = Brushes.White };
        g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());

        // left: the badge opens the file menu, then the name of the presentation
        Button seal = null;
        seal = Live(Ui.Btn(Badge(), () => FileMenu(seal), "ファイル (開く・保存・書き出し)"));
        seal.Margin = new Thickness(12, 0, 4, 0); seal.Padding = new Thickness(2);
        saved.Foreground = Ui.Muted;
        var name = Ui.Row(seal, fileName.Margin(6), saved.Margin(10));
        name.VerticalAlignment = VerticalAlignment.Center; name.HorizontalAlignment = HorizontalAlignment.Left;
        fileName.TextTrimming = TextTrimming.CharacterEllipsis; fileName.TextWrapping = TextWrapping.NoWrap; fileName.MaxWidth = 260;
        g.Children.Add(name);

        // centre: the one way in
        var ghost = Ui.Text("やりたいことを入力  Alt+Q", 13, Sub); ghost.IsHitTestVisible = false; ghost.TextWrapping = TextWrapping.NoWrap;
        ask.TextChanged += (_, _) => { ghost.Visibility = ask.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (paletteLayer.IsVisible) Answer(); };
        ask.GotKeyboardFocus += (_, _) => { if (!paletteLayer.IsVisible) ShowPalette(); };
        ask.LostKeyboardFocus += (_, _) => { if (paletteLayer.IsVisible && !paletteLayer.IsMouseOver) ClosePalette(false); };
        ask.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { ClosePalette(); e.Handled = true; }
            else if (e.Key is Key.Down or Key.Up && hits.Count > 0) { pick = (pick + (e.Key == Key.Down ? 1 : hits.Count - 1)) % hits.Count; Render(); e.Handled = true; }
            else if (e.Key == Key.Enter && hits.Count > 0) { Run(hits[Math.Max(0, pick)]); e.Handled = true; }
            else if (e.Key == Key.Back && ask.Text.Length == 0 && cat != null) { cat = null; Answer(); e.Handled = true; }
        };
        System.Windows.Automation.AutomationProperties.SetName(ask, "やりたいことを入力");
        var field = new Grid { Children = { ghost, Live(ask) } };
        var inner = new DockPanel { LastChildFill = true };
        var lens = Ui.Icon("search", 14, Sub); DockPanel.SetDock(lens, Dock.Left); ((FrameworkElement)lens).Margin = new Thickness(0, 0, 9, 0);
        inner.Children.Add(lens); inner.Children.Add(field);
        pill = Live(new Border { Width = 520, Height = 34, CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(1), BorderBrush = Edge, Background = Brushes.White, Padding = new Thickness(14, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.IBeam, Child = inner, Margin = new Thickness(12, 0, 12, 0) });
        pill.MouseLeftButtonDown += (_, e) => { OpenPalette(); e.Handled = true; };
        pill.MouseEnter += (_, _) => pill.BorderBrush = Sub; pill.MouseLeave += (_, _) => pill.BorderBrush = Edge;
        Grid.SetColumn(pill, 1); g.Children.Add(pill);

        // right: save, undo, redo, 発表, then the window buttons
        Button W(string icon, string tip, Action a, bool close = false)
        {
            var b = Live(Ui.Btn(Ui.Icon(icon, 10), a, tip));
            b.Width = 46; b.Height = 48; b.Padding = new Thickness(0);
            b.Focusable = false;
            if (close) { b.MouseEnter += (_, _) => b.Content = Ui.Icon(icon, 10, Brushes.Firebrick); b.MouseLeave += (_, _) => b.Content = Ui.Icon(icon, 10); }
            return b;
        }
        var save = Live(Ui.IconBtn("save", "上書き保存 (Ctrl+S)", () => RunCommand("file.save"), 15));
        undoBtn = Live(Ui.IconBtn("undo", "元に戻す (Ctrl+Z)", () => RunCommand("edit.undo"), 15)); redoBtn = Live(Ui.IconBtn("redo", "やり直し (Ctrl+Y)", () => RunCommand("edit.redo"), 15));
        var go = Live(new Button { Style = Ui.Res<Style>("Primary"), Content = Ui.Row(Ui.Icon("play", 12, Brushes.White), Ui.Text("発表", 12.5, Brushes.White).Margin(6)), Padding = new Thickness(14, 5, 16, 5), Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Focusable = false, ToolTip = "最初から発表 (F5)" });
        System.Windows.Automation.AutomationProperties.SetName(go, "発表");
        go.Click += (_, _) => RunCommand("show.start");
        var right = Ui.Row(save, undoBtn, redoBtn, go, W("min", "最小化", () => WindowState = WindowState.Minimized), maxBtn = W("max", "最大化", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), W("close", "閉じる", Close, true));
        foreach (var b in right.Children.OfType<Button>()) b.Focusable = false;
        right.HorizontalAlignment = HorizontalAlignment.Right; right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(right, 2); g.Children.Add(right);
        E.Changed += _ => { undoBtn.IsEnabled = E.Deck.Pkg.CanUndo; redoBtn.IsEnabled = E.Deck.Pkg.CanRedo; undoBtn.ToolTip = "元に戻す: " + E.Deck.Pkg.UndoName + " (Ctrl+Z)"; };
        return new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = g };
    }

    // ---- toolbox ----------------------------------------------------------------------------------------------

    FrameworkElement Drawer()
    {
        drawer.BorderBrush = Ui.Line;
        var close = Ui.IconBtn("close", "道具箱を閉じる (Ctrl+F1)", CloseDrawer, 11);
        close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new Thickness(0, 6, 4, 0); close.Focusable = false;
        var d = new DockPanel(); DockPanel.SetDock(close, Dock.Right); d.Children.Add(close); d.Children.Add(ribbon);
        drawer.Child = d;
        return drawer;
    }

    void OpenDrawer(string tab)
    {
        drawer.Visibility = Visibility.Visible;
        if (tab != null) ribbon.Show(tab);
        Settings.Set("drawer", true);
    }

    void CloseDrawer() { drawer.Visibility = Visibility.Collapsed; Settings.Set("drawer", false); view.TakeFocus(); }

    // ---- やりたいこと検索 ----------------------------------------------------------------------------------------------

    FrameworkElement Palette()
    {
        paletteHead.Foreground = Sub; paletteHead.Margin = new Thickness(14, 2, 0, 4);
        var card = new Border
        {
            Width = 560,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 4, 0, 0),
            Background = Brushes.White,
            BorderBrush = Ui.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(0, 6, 0, 6),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Opacity = .12, Direction = 270 },
            Child = Ui.Col(paletteHead, new ScrollViewer { Content = answers, MaxHeight = 36 * 12 + 4, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }),
        };
        paletteLayer.Children.Add(card);
        paletteLayer.MouseDown += (_, e) => { if (!card.IsMouseOver) ClosePalette(); };
        Panel.SetZIndex(paletteLayer, 50);
        return paletteLayer;
    }

    void OpenPalette()
    {
        if (!paletteLayer.IsVisible) { ask.Text = ""; cat = null; }
        ShowPalette();
        Dispatcher.BeginInvoke((Action)(() => { ask.Focus(); Keyboard.Focus(ask); }), System.Windows.Threading.DispatcherPriority.Input);
    }

    void ShowPalette()
    {
        ribbon.BuildAll();
        paletteLayer.Visibility = Visibility.Visible;
        Answer();
    }

    /// <summary>For scripted runs: opens the search with a question typed in.</summary>
    internal void Ask(string q) { if (q == "-") { ClosePalette(); return; } cat = null; ShowPalette(); ask.Text = q; Answer(); }

    internal IReadOnlyList<string> Answers => hits.Select(h => h.Label).ToList();
    internal bool ToolboxOpen => drawer.IsVisible;

    internal void Toolbox(string tab) { if (tab == "-") CloseDrawer(); else OpenDrawer(tab); }

    void ClosePalette(bool focus = true)
    {
        if (!paletteLayer.IsVisible) return;
        paletteLayer.Visibility = Visibility.Collapsed; cat = null;
        if (ask.Text.Length > 0) ask.Text = "";
        if (focus) view.TakeFocus();
    }

    void Run(PaletteHit h)
    {
        if (h.Chip == L.T("分類")) { h.Run(); return; }
        ClosePalette();
        var l = Settings.Get("recentcmd").Split('|').Where(x => x.Length > 0 && x != h.Label).Take(5).ToList(); l.Insert(0, h.Label); Settings.Set("recentcmd", string.Join("|", l));
        Ui.Guard(h.Run);
    }

    /// <summary>The chip shown for a command: the chapter or tool it belongs to.</summary>
    string ChipOf(Cmd c) => c.Tab == null ? "ファイル" : Chapters.FirstOrDefault(x => x.Tab == c.Tab).Label ?? ribbon.Tabs.FirstOrDefault(t => t.Id == c.Tab)?.Label ?? "その他";

    IEnumerable<PaletteHit> Everything() => cmds.All.Where(c => c.Palette && c.Enabled()).GroupBy(c => c.Name + "\n" + c.Group).Select(g => g.First()).Select(c => new PaletteHit(L.T(c.Name), () => RunCommand(c.Id), c.Icon, L.T(c.Tip), L.T(ChipOf(c)), c.Id));

    /// <summary>Search finds a command by its name in either language, its hiragana reading, or its tip.</summary>
    internal static bool Matches(Cmd c, string q) => Registry.Norm(c.Name).Contains(q) || Registry.Norm(L.En(c.Name)).Contains(q) || (c.Reading ?? "").Contains(q);

    void Answer()
    {
        var q = Registry.Norm(ask.Text);
        var all = Everything().ToList();
        if (cat != null)
        {
            var label = Chapters.FirstOrDefault(c => c.Tab == cat).Label ?? ribbon.Tabs.FirstOrDefault(t => t.Id == cat)?.Label;
            paletteHead.Text = L.T(label) + L.T("  ・ Backspace で戻る");
            var ids = new HashSet<string>(cmds.All.Where(c => c.Tab == cat).Select(c => c.Id));
            hits = all.Where(h => ids.Contains(h.Id) && (q.Length == 0 || Registry.Norm(h.Label).Contains(q))).ToList();
        }
        else if (q.Length == 0)
        {
            bool ctx = ribbon.Tabs.Any(t => t.Context && t.Id != "master" && t.Visible());
            paletteHead.Text = L.T(ctx ? "選んだものへのアクション・最近・分類" : "最近・分類");
            var recent = Settings.Get("recentcmd").Split('|').Where(x => x.Length > 0).Select(l => all.FirstOrDefault(a => a.Label == l)).Where(a => a != null).ToList();
            var tools = ribbon.Tabs.Where(t => t.Context && t.Visible()).Select(t => { var id = t.Id; return new PaletteHit(L.F("{0}のコマンド", L.T(t.Label)), () => { cat = id; ask.Text = ""; Answer(); }, "edit", L.T("選んだものに使えるもの"), L.T("分類")); });
            var chapters = Chapters.Select(c => { var id = c.Tab; return new PaletteHit(L.T(c.Label), () => { cat = id; ask.Text = ""; Answer(); }, c.Icon, L.T("コマンドを見る"), L.T("分類")); });
            hits = tools.Concat(recent).Concat(chapters).ToList();
        }
        else
        {
            paletteHead.Text = L.T("見つかったコマンド");
            int Score(PaletteHit a) { var l = Registry.Norm(a.Label); var c = a.Id == null ? null : cmds.Find(a.Id); return l == q ? -1 : l.StartsWith(q, StringComparison.Ordinal) ? 0 : l.Contains(q) ? 1 : c != null && Matches(c, q) ? 2 : Registry.Norm(a.Tip ?? "").Contains(q) || Registry.Norm(a.Chip ?? "").Contains(q) ? 3 : 9; }
            hits = all.Select(a => (a, s: Score(a))).Where(x => x.s < 9).OrderBy(x => x.s).ThenBy(x => x.a.Label.Length).Select(x => x.a).Take(40).ToList();
        }
        pick = 0;
        Render();
    }

    void Render()
    {
        answers.Children.Clear();
        for (int i = 0; i < hits.Count; i++)
        {
            var h = hits[i]; bool on = i == pick && (ask.Text.Length > 0 || cat != null);
            var chip = new Border { CornerRadius = new CornerRadius(10), Background = Hover, Padding = new Thickness(8, 1, 8, 2), VerticalAlignment = VerticalAlignment.Center, Child = Ui.Text(h.Chip ?? "", 11, Sub) };
            DockPanel.SetDock(chip, Dock.Right);
            var icon = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(6), Background = on ? Brushes.White : Hover, Child = Ui.Icon(h.Icon ?? "more", 13, on ? Indigo : null) };
            var tip = Ui.Text(h.Tip ?? "", 11, Sub).Margin(10); tip.TextWrapping = TextWrapping.NoWrap; tip.TextTrimming = TextTrimming.CharacterEllipsis;
            var row = new DockPanel { Children = { chip, Ui.Row(icon, Ui.Text(h.Label, 13).Margin(10).With(t => t.TextWrapping = TextWrapping.NoWrap), tip) } };
            var b = Ui.Btn(row, () => Run(h));
            b.Focusable = false; b.Height = 36; b.Margin = new Thickness(6, 0, 6, 0); b.Padding = new Thickness(6, 0, 6, 0); b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            if (on) b.Background = Tint;
            answers.Children.Add(b);
        }
        L.Apply(answers);
        if (hits.Count == 0) answers.Children.Add(Ui.Text("見つかりません。別の言葉で探してみてください。", 12.5, Sub).Margin(14, 8));
    }

    // ---- action bar next to the selection --------------------------------------------------------------------------

    FrameworkElement FloatBar()
    {
        floatBar.BorderBrush = Ui.Line;
        Button B(string icon, string tip, string id) => Ui.IconBtn(icon, tip, () => RunCommand(id), 15).With(b => { b.Focusable = false; b.Width = b.Height = 32; });
        UIElement Sep() => new Border { Width = 1, Background = Ui.Line, Margin = new Thickness(4, 7, 4, 7) };
        floatText.Children.Add(B("bold", "太字 (Ctrl+B)", "text.bold")); floatText.Children.Add(B("italic", "斜体 (Ctrl+I)", "text.italic")); floatText.Children.Add(B("underline", "下線 (Ctrl+U)", "text.underline"));
        floatText.Children.Add(B("fontcolor", "文字の色", "text.color"));
        floatText.Children.Add(B("font-", "小さく", "text.shrink")); floatText.Children.Add(B("font+", "大きく", "text.grow"));
        floatText.Children.Add(B("left", "左揃え (Ctrl+L)", "text.alignLeft")); floatText.Children.Add(B("center", "中央揃え (Ctrl+E)", "text.alignCenter"));
        floatText.Children.Add(Sep());
        floatShape.Children.Add(B("fill", "塗りつぶし", "shape.fill")); floatShape.Children.Add(B("outline", "枠線", "shape.line"));
        floatShape.Children.Add(B("front", "最前面へ", "shape.front")); floatShape.Children.Add(B("back", "最背面へ", "shape.back"));
        floatShape.Children.Add(Sep());
        var fmt = B("settings", "書式の道具 (Ctrl+F1)", "view.formatTools");
        var more = Ui.IconBtn("more", "ほかのアクション (Alt+Q)", OpenPalette, 15).With(b => { b.Focusable = false; b.Width = b.Height = 32; b.Content = Ui.Icon("more", 15, Indigo); });
        floatBar.Child = Ui.Row(floatText, floatShape, fmt, more);
        floatLayer.Children.Add(floatBar);
        return floatLayer;
    }

    string ContextTab() => ribbon.Tabs.Where(t => t.Context && t.Id != "master" && t.Visible()).Select(t => t.Id).FirstOrDefault();

    void SyncFloat()
    {
        bool show = E.Sel.Count > 0 && mode is "normal" or "master" && view.Tool == null && Settings.Get("float", true) && E.Sel.All(s => s.Document != null);
        if (!show) { floatBar.Visibility = Visibility.Collapsed; return; }
        var r = Rect.Empty;
        foreach (var s in E.Sel) r.Union(Shp.SlideBounds(s, E.Ctx));
        if (r.IsEmpty) { floatBar.Visibility = Visibility.Collapsed; return; }
        floatText.Visibility = E.HasText ? Visibility.Visible : Visibility.Collapsed;
        floatShape.Visibility = E.Sel.Any(s => Shp.Kind(s) is "sp" or "cxnSp" or "grpSp") ? Visibility.Visible : Visibility.Collapsed;
        floatBar.Visibility = Visibility.Visible;
        floatBar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var a = view.TranslatePoint(view.ToView(r.TopLeft), floatLayer); var b = view.TranslatePoint(view.ToView(r.BottomRight), floatLayer);
        double w = floatBar.DesiredSize.Width, h = floatBar.DesiredSize.Height;
        // under the selection; above it when there is no room; otherwise at the bottom edge
        double y = b.Y + 14;
        if (y + h > floatLayer.ActualHeight - 6) y = a.Y - h - 34;
        if (y < 6) y = floatLayer.ActualHeight - h - 10;
        double x = Math.Max(6, Math.Min(a.X, floatLayer.ActualWidth - w - 6));
        System.Windows.Controls.Canvas.SetLeft(floatBar, x); System.Windows.Controls.Canvas.SetTop(floatBar, Math.Max(6, y));
    }

    // ---- bottom bar: views, slide dots, zoom -------------------------------------------------------------------------

    FrameworkElement BottomBar()
    {
        var d = new DockPanel { Height = 36, Background = Brushes.White, LastChildFill = true };
        Button V(string icon, string tip, string id) => Ui.IconBtn(icon, tip, () => RunCommand(id), 14).With(b => b.Focusable = false);
        var left = Ui.Row(V("list", "スライドの一覧", "view.thumbs"), V("notes", "ノート", "view.notes"), V("sorter", "並べて見る", "view.sorter"));
        left.Margin = new Thickness(8, 0, 0, 0); left.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(left, Dock.Left); d.Children.Add(left);
        zoomBtn = Ui.Btn(zoomText, () => Ui.Menu(new[] { 400, 200, 150, 100, 75, 50, 33 }.Select(z => (object)Ui.Item(z + "%", () => view.SetZoom(z / 100.0))).Concat(new object[] { new Separator(), Ui.Item("ウィンドウに合わせる", view.ZoomFit, null, "Ctrl+Alt+O"), Ui.Item("指定…", ZoomDialog) }).ToArray()).Open(zoomBtn), "表示倍率");
        zoomBtn.Focusable = false; zoomBtn.MinWidth = 46; zoomText.Foreground = Ui.Ink;
        Button Z(string t, double k) => Ui.Btn(Ui.Text(t, 13, Sub), () => view.SetZoom(view.Zoom * k), k > 1 ? "拡大" : "縮小").With(b => { b.Focusable = false; b.Width = 22; b.Padding = new Thickness(0); });
        zoom.Style = Ui.Res<Style>("Zoom"); zoom.Width = 120;
        var right = Ui.Row(Z("−", 1 / 1.25), zoom, Z("+", 1.25), zoomBtn, V("fit", "ウィンドウに合わせる (Ctrl+Alt+O)", "view.fit")); right.Margin = new Thickness(0, 0, 10, 0); right.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(right, Dock.Right); d.Children.Add(right);
        where.Foreground = Sub; where.Margin = new Thickness(10, 0, 6, 0);
        var mid = Ui.Row(dots, where, V("add", "新しいスライド (Ctrl+M)", "slide.add"));
        mid.HorizontalAlignment = HorizontalAlignment.Center; mid.VerticalAlignment = VerticalAlignment.Center;
        d.Children.Add(mid);
        return new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = d };
    }

    int dotsFor = -1, dotsAt = -1;
    void SyncDots()
    {
        if (E.Deck == null) return;
        int n = E.IsMasterView ? 0 : E.Slides.Count, at = E.IsMasterView ? -1 : E.Index;
        where.Text = E.IsMasterView ? L.T("ひな形の編集") : L.F("スライド {0} / {1}", at + 1, n);
        if (n == dotsFor && at == dotsAt) return;
        dotsFor = n; dotsAt = at;
        dots.Children.Clear();
        if (n > 30) return;
        for (int i = 0; i < n; i++)
        {
            int k = i; bool cur = i == at, hidden = Deck.IsHidden(E.Slides[i]);
            var mark = new Border { Width = cur ? 18 : 7, Height = 7, CornerRadius = new CornerRadius(3.5), Background = cur ? Indigo : hidden ? Brushes.Transparent : Ui.Res<Brush>("Down"), BorderBrush = Ui.Muted, BorderThickness = new Thickness(hidden && !cur ? 1 : 0) };
            var b = Ui.Btn(mark, () => E.Go(k), $"スライド {i + 1}" + (hidden ? " (非表示)" : "")).With(x => { x.Focusable = false; x.Padding = new Thickness(3, 8, 3, 8); });
            dots.Children.Add(b);
        }
    }

    void ShowThumbs(bool v)
    {
        Settings.Set("thumbs", v);
        if (mode is not ("normal" or "master")) return;
        thumbScroll.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
        body.ColumnDefinitions[0].Width = v ? new GridLength(Math.Max(150, double.TryParse(Settings.Get("thumbw", "170"), System.Globalization.NumberStyles.Float, X.Inv, out var w) ? w : 170)) : new GridLength(0);
        body.ColumnDefinitions[0].MinWidth = v ? 90 : 0;
    }

    void Toast(string s)
    {
        if (string.IsNullOrEmpty(s)) return;
        status.Text = L.T(s); status.Foreground = Brushes.White;
        toast.Opacity = 1; toastTimer.Stop(); toastTimer.Start();
    }
}
