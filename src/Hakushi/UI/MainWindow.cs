using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Hakushi;

/// <summary>The application window: the slide on washi white, with a top band, a toolbox drawer, page dots and side panes.</summary>
sealed partial class MainWindow : Window
{
    readonly Editor E = new();
    readonly SlideView view;
    internal Editor Ed => E;
    internal SlideView Canvas => view;
    readonly Ribbon ribbon = new();
    readonly ThumbList thumbs, sorter;
    readonly ScrollViewer canvas = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, CanContentScroll = false };
    readonly ScrollViewer thumbScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, sorterScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Visibility = Visibility.Collapsed };
    readonly TextBox notes = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(14, 8, 14, 8), VerticalContentAlignment = VerticalAlignment.Top, FontSize = 13 };
    readonly TextBox outline = new() { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.NoWrap, BorderThickness = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Visibility = Visibility.Collapsed, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10) };
    readonly Grid body = new(), center = new(), stage = new() { ClipToBounds = true };
    readonly Border pane = new() { Background = Brushes.White, BorderThickness = new Thickness(1, 0, 0, 0), Visibility = Visibility.Collapsed };
    readonly TextBlock status = Ui.Text("", 11.5), where = Ui.Text("", 11.5), zoomText = Ui.Text("100%", 11.5);
    readonly Slider zoom = new() { Minimum = Math.Log(.1), Maximum = Math.Log(4), Width = 110, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
    readonly DispatcherTimer autosave = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(2) }, sync = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(40) };
    readonly Ruler rulerH, rulerV;
    readonly string recovery;
    string mode = "normal";
    bool busy;

    public MainWindow()
    {
        Title = App.Name; Width = Math.Min(1440, SystemParameters.WorkArea.Width * .92); Height = Math.Min(900, SystemParameters.WorkArea.Height * .92); MinWidth = 720; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Brushes.White; FontFamily = Ui.Font; FontSize = 12; UseLayoutRounding = true; SnapsToDevicePixels = true;
        System.Windows.Media.TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        recovery = System.IO.Path.Combine(Log.Folder, "recovery", System.Diagnostics.Process.GetCurrentProcess().Id + ".pptx");
        view = new SlideView(E); E.View = view;
        thumbs = new ThumbList(E, false); sorter = new ThumbList(E, true) { ThumbWidth = 220 };
        rulerH = new Ruler(view, canvas, false); rulerV = new Ruler(view, canvas, true);
        canvas.Content = view; thumbScroll.Content = thumbs; sorterScroll.Content = sorter;
        Chrome(); Layout(); Tabs(); Commands0(); Wire();
        // the toolbox is built when it is first opened: most sessions start with it closed
        if (drawer.Visibility == Visibility.Visible) ribbon.Show("home");
    }

    void Layout()
    {
        var root = new DockPanel();
        var top = TopBar(); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        var dr = Drawer(); DockPanel.SetDock(dr, Dock.Top); root.Children.Add(dr);
        var foot = BottomBar(); DockPanel.SetDock(foot, Dock.Bottom); root.Children.Add(foot);
        toast.Child = status; status.Foreground = Brushes.White;
        var main = new Grid { Children = { body, FloatBar(), toast, Palette() } };
        root.Children.Add(main);
        body.Background = Ui.Desk;
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210), MinWidth = 90, MaxWidth = 520 });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 200 });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        GridSplitter Sp(bool v) => new() { Width = v ? 4 : double.NaN, Height = v ? double.NaN : 4, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, ResizeBehavior = GridResizeBehavior.PreviousAndNext, Focusable = false };
        var s1 = Sp(true); Grid.SetColumn(s1, 1); body.Children.Add(s1);
        body.Children.Add(thumbScroll); body.Children.Add(outline);
        Grid.SetColumn(center, 2); body.Children.Add(center);
        Grid.SetColumnSpan(sorterScroll, 3); body.Children.Add(sorterScroll);
        pane.BorderBrush = Ui.Line; Grid.SetColumn(pane, 3); body.Children.Add(pane);
        center.RowDefinitions.Add(new RowDefinition { MinHeight = 80 }); center.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); center.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Settings.Get("notes", false) ? 64 : 0) });
        var s2 = Sp(false); Grid.SetRow(s2, 1); center.Children.Add(s2);
        stage.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); stage.ColumnDefinitions.Add(new ColumnDefinition()); stage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); stage.RowDefinitions.Add(new RowDefinition());
        Grid.SetColumn(rulerH, 1); Grid.SetRow(rulerV, 1); Grid.SetColumn(canvas, 1); Grid.SetRow(canvas, 1);
        stage.Children.Add(canvas); stage.Children.Add(rulerH); stage.Children.Add(rulerV);
        center.Children.Add(stage);
        var nb = new Border { Background = Brushes.White, BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = new Grid { Children = { notes, hint } } };
        Grid.SetRow(nb, 2); center.Children.Add(nb);
        System.Windows.Automation.AutomationProperties.SetName(notes, "ノート"); System.Windows.Automation.AutomationProperties.SetName(outline, "アウトライン");
        Content = root;
        ShowRuler(Settings.Get("ruler", false));
        if (Settings.Get("drawer", false)) drawer.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke((Action)(() => ShowThumbs(Settings.Get("thumbs", false))), DispatcherPriority.Loaded);
    }

    readonly TextBlock hint = new() { Text = "クリックしてノートを入力", Foreground = Brushes.Gray, Margin = new Thickness(17, 9, 0, 0), IsHitTestVisible = false, FontSize = 13 };

    void ShowRuler(bool v) { rulerH.Visibility = rulerV.Visibility = v ? Visibility.Visible : Visibility.Collapsed; Settings.Set("ruler", v); }

    void ShowNotes(bool v) { center.RowDefinitions[2].Height = new GridLength(v ? 110 : 0); Settings.Set("notes", v); if (v) notes.Focus(); }

    // ---- events ----------------------------------------------------------------------------------------------

    void Wire()
    {
        canvas.SizeChanged += (_, _) => view.SetViewport(new Size(canvas.ActualWidth, canvas.ActualHeight));
        canvas.ScrollChanged += (_, _) => { rulerH.InvalidateVisual(); rulerV.InvalidateVisual(); SyncFloat(); };
        thumbScroll.ScrollChanged += (_, _) => thumbs.OnScrolled(); sorterScroll.ScrollChanged += (_, _) => sorter.OnScrolled();
        zoom.ValueChanged += (_, e) => { if (!busy) view.SetZoom(Math.Exp(e.NewValue)); };
        view.ZoomChanged += () => { busy = true; zoom.Value = Math.Log(view.Zoom); busy = false; zoomText.Text = $"{view.Zoom * 100:0}%"; SyncFloat(); rulerH.InvalidateVisual(); rulerV.InvalidateVisual(); };
        view.Menu += p => ShapeMenu().Open(view, PlacementMode.MousePoint);
        view.ToolChanged += Later; view.PlaceholderClick += FillPlaceholder; view.CommentClick += _ => Pane("comments", true);
        view.CommentAt += p => AddComment(p);
        view.DoubleClicked += OnDouble;
        thumbs.Menu += (p, s) => SlideMenu(s).Open(thumbs, PlacementMode.MousePoint); sorter.Menu += (p, s) => SlideMenu(s).Open(sorter, PlacementMode.MousePoint);
        sorter.Open += p => { E.Go(p); Mode("normal"); };
        thumbs.DeleteMaster += DeleteMasterPart;
        E.Status += Toast;
        E.Changed += parts => { Later(); if (!notesBusy && (parts.Count == 0 || parts.Any(p => p.Name.Contains("notes")))) LoadNotes(); if (outline.IsVisible && !outline.IsKeyboardFocused) LoadOutline(); paneStale = true; };
        E.SelectionChanged += Later; E.PartChanged += () => { LoadNotes(); Later(); };
        sync.Tick += (_, _) => { sync.Stop(); Sync(); };
        notes.LostKeyboardFocus += (_, _) => StoreNotes();
        notes.TextChanged += (_, _) => { hint.Visibility = notes.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
        outline.LostKeyboardFocus += (_, _) => StoreOutline();
        autosave.Tick += (_, _) => Ui.Guard(Autosave);
        autosave.Start();
        PreviewKeyDown += Keys;
        PreviewMouseWheel += (_, e) => { if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && canvas.IsMouseOver) { view.SetZoom(view.Zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12)); e.Handled = true; } };
        Loaded += (_, _) => SyncPipe();
        Closed += (_, _) => StopPipe();
        Closing += (_, e) => { EndPreview(); StoreNotes(); StoreOutline(); E.EndText(); if (!AskSave()) { e.Cancel = true; return; } DropRecovery(); };
        AllowDrop = true;
        Drop += (_, e) => { if (!e.Handled && e.Data.GetData(DataFormats.FileDrop) is string[] f && f.Length > 0 && IsDeck(f[0])) Ui.Guard(() => OpenPath(f[0])); };
    }

    static bool IsDeck(string f) => System.IO.Path.GetExtension(f).ToLowerInvariant() is ".pptx" or ".pptm" or ".ppsx" or ".ppsm" or ".potx" or ".potm";

    void Later() { if (!sync.IsEnabled) sync.Start(); }

    void Sync()
    {
        if (E.Deck == null) return;
        var d = E.Deck;
        var name = d.Path == null ? L.T("無題") : System.IO.Path.GetFileNameWithoutExtension(d.Path);
        Title = name + (d.Pkg.Dirty ? " *" : "") + " - " + App.Name;
        fileName.Text = name; saved.Text = L.T(d.Pkg.Dirty ? "● 未保存" : d.Path == null ? "" : "保存済み");
        saved.Foreground = d.Pkg.Dirty ? Indigo : Ui.Muted;
        SyncDots(); SyncFloat();
        ribbon.Sync();
        SyncPane();
    }

    bool notesBusy;
    Part notesOf;
    void LoadNotes() { if (notes.IsKeyboardFocused) StoreNotes(); notesOf = E.Part; notes.IsEnabled = E.Part != null && !E.IsMasterView; notes.Text = notes.IsEnabled ? E.Deck.GetNotes(E.Part) : ""; notes.IsUndoEnabled = false; notes.IsUndoEnabled = true; }
    void StoreNotes()
    {
        if (notesOf == null || notesBusy || E.Deck == null || !E.Slides.Contains(notesOf)) return;
        var t = notes.Text.Replace("\r\n", "\n");
        if (t == E.Deck.GetNotes(notesOf).Replace("\r\n", "\n")) return;
        notesBusy = true;
        try { var p = notesOf; E.Do("ノート", () => E.Deck.SetNotes(p, t)); } finally { notesBusy = false; }
    }

    // ---- outline view: one block per slide, tabs give the level -------------------------------------------------

    string outlineWas;
    void LoadOutline() { outline.Text = outlineWas = Outline.Text(E.Deck); }
    void StoreOutline()
    {
        if (!outline.IsVisible || E.Deck == null) return;
        var t = outline.Text.Replace("\r\n", "\n");
        if (t == outlineWas) return;
        Ui.Guard(() => { E.EndText(); E.Do("アウトラインの編集", () => Outline.Apply(E.Deck, t)); if (!E.Slides.Contains(E.Part)) E.Go(0); });
        LoadOutline();
    }

    void Mode(string m)
    {
        StoreOutline(); E.EndText(); EndPreview();
        bool master = m == "master";
        if (master != E.IsMasterView) { if (master) { slideWas = E.Part; E.Go(E.Deck.LayoutOf(E.Part) ?? E.Deck.Masters.First()); } else E.Go(E.Slides.Contains(slideWas) ? slideWas : E.Slides.FirstOrDefault()); }
        mode = m;
        sorterScroll.Visibility = m == "sorter" ? Visibility.Visible : Visibility.Collapsed;
        center.Visibility = m == "sorter" ? Visibility.Collapsed : Visibility.Visible;
        outline.Visibility = m == "outline" ? Visibility.Visible : Visibility.Collapsed;
        thumbScroll.Visibility = m is "normal" or "master" && Settings.Get("thumbs", false) ? Visibility.Visible : Visibility.Collapsed;
        if (m == "outline") { LoadOutline(); if (body.ColumnDefinitions[0].ActualWidth < 320) body.ColumnDefinitions[0].Width = new GridLength(340); }
        if (m == "sorter") sorter.Focus();
        if (master) ribbon.Show("master"); else if (ribbon.Current == "master") ribbon.Show("home");
        Later();
    }
    Part slideWas;

    // ---- files -----------------------------------------------------------------------------------------------------

    public void Open(Deck d) { EndPreview(); if (E.Deck != null) E.EndText(); E.Load(d); Mode("normal"); notesOf = E.Part; LoadNotes(); Later(); }

    public void NewDeck(ThemeDef t = null) { if (AskSave()) { var d = Deck.New(t); Open(d); d.Pkg.MarkSaved(); Later(); } }

    public void OpenPath(string f)
    {
        if (!AskSave()) return;
        f = System.IO.Path.GetFullPath(f);
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var d = Deck.Open(f);
            if (System.IO.Path.GetExtension(f).ToLowerInvariant() is ".potx" or ".potm") d.Path = null;
            Open(d); Settings.AddRecent(f);
        }
        finally { Mouse.OverrideCursor = null; }
    }

    void OpenDialog() { if (Dialogs.OpenFile(Dialogs.DeckFilter) is string f) OpenPath(f); }

    bool Save()
    {
        StoreNotes(); StoreOutline(); E.EndText();
        if (E.Deck.Path == null || !File.Exists(E.Deck.Path)) return SaveAs();
        E.Deck.SaveTo(E.Deck.Path); DropRecovery(); E.Say("保存しました"); Later();
        return true;
    }

    bool SaveAs()
    {
        StoreNotes(); StoreOutline(); E.EndText();
        bool macro = E.Deck.Path?.EndsWith("m", StringComparison.OrdinalIgnoreCase) == true;
        var f = Dialogs.SaveFile((macro ? "マクロ有効プレゼンテーション (*.pptm)|*.pptm|" : "") + "プレゼンテーション (*.pptx)|*.pptx|スライド ショー (*.ppsx)|*.ppsx|テンプレート (*.potx)|*.potx", System.IO.Path.GetFileNameWithoutExtension(E.Deck.Path ?? (Deck.Title(E.Slides.FirstOrDefault() ?? E.Part) is { Length: > 0 } t ? Clean(t) : "プレゼンテーション1")));
        if (f == null) return false;
        E.Deck.SaveTo(f); Settings.AddRecent(f); DropRecovery(); E.Say("保存しました: " + f); Later();
        return true;
    }

    static string Clean(string t) => new string(t.Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) || c == '\n' ? ' ' : c).ToArray()).Trim() is { Length: > 0 } s ? s.Substring(0, Math.Min(60, s.Length)) : "プレゼンテーション1";

    bool AskSave()
    {
        if (E.Deck == null || !E.Deck.Pkg.Dirty) return true;
        int r = Dialogs.Ask(App.Name, $"「{(E.Deck.Path == null ? "無題" : System.IO.Path.GetFileName(E.Deck.Path))}」への変更を保存しますか?", "保存", "保存しない", "キャンセル");
        if (r != 0) return r == 1;
        bool ok = false; Ui.Guard(() => ok = Save()); return ok;
    }

    int savedAt = -1;
    void Autosave()
    {
        if (E.Deck == null || !E.Deck.Pkg.Dirty || E.Deck.Pkg.HasOpenChanges || !Settings.Get("autosave", true)) return;
        int v = E.Deck.Pkg.Parts.Sum(p => p.Version);
        if (v == savedAt) return;
        savedAt = v;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(recovery));
        E.Deck.SaveTo(recovery, true);
        File.WriteAllText(recovery + ".txt", E.Deck.Path ?? "");
    }
    void DropRecovery() { foreach (var f in new[] { recovery, recovery + ".txt" }) if (File.Exists(f)) File.Delete(f); }

    /// <summary>Offers files left behind by a crash.</summary>
    public bool Recover()
    {
        var dir = System.IO.Path.GetDirectoryName(recovery);
        if (!Directory.Exists(dir)) return false;
        foreach (var f in Directory.GetFiles(dir, "*.pptx"))
        {
            if (int.TryParse(System.IO.Path.GetFileNameWithoutExtension(f), out var id)) try { using var p = System.Diagnostics.Process.GetProcessById(id); if (p.ProcessName == System.Diagnostics.Process.GetCurrentProcess().ProcessName && p.Id != System.Diagnostics.Process.GetCurrentProcess().Id) continue; } catch (ArgumentException) { /* the process is gone, so its file is free */ }
            var was = File.Exists(f + ".txt") ? File.ReadAllText(f + ".txt") : "";
            int r = Dialogs.Ask("自動回復", $"前回保存されなかったファイルがあります。\n{(was.Length > 0 ? was : "無題")} ({File.GetLastWriteTime(f):M/d H:mm})", "開く", "破棄", "後で");
            if (r == 0) { var d = Deck.Open(f); d.Path = was.Length > 0 ? was : null; Open(d); d.Pkg.MarkDirty(); }
            if (r is 0 or 1) { File.Delete(f); if (File.Exists(f + ".txt")) File.Delete(f + ".txt"); }
            if (r == 0) return true;
        }
        return false;
    }

    void Progress(string title, Action<Func<double, bool>> work)
    {
        if (Ai.Active) { work(_ => true); return; }
        var bar = new ProgressBar { Height = 6, Maximum = 1, BorderThickness = new Thickness(0), Foreground = Ui.Accent, Background = Ui.Desk };
        bool stop = false;
        var w = Dialogs.Win(title, Ui.Col(bar, Ui.Btn("キャンセル", () => stop = true, null, false).Margin(0, 14).With(b => b.HorizontalAlignment = HorizontalAlignment.Right)).With(c => c.Margin = new Thickness(20)), 380);
        w.Closing += (_, _) => stop = true;
        IsEnabled = false; w.Show();
        try { work(p => { bar.Value = p; Dispatcher.Invoke(() => { }, DispatcherPriority.Background); return !stop; }); }
        finally { IsEnabled = true; w.Close(); Activate(); }
        E.Say(stop ? "キャンセルしました" : "書き出しました");
    }

    void ExportPdf()
    {
        var o = PageSetup("PDF の書き出し", false);
        if (o == null || Dialogs.SaveFile("PDF|*.pdf", System.IO.Path.GetFileNameWithoutExtension(E.Deck.Path ?? "プレゼンテーション")) is not string f) return;
        Progress("PDF を作成しています", p => Pages.SavePdf(E.Deck, f, o, p));
    }

    void ExportImages()
    {
        string ext = "png"; double w = 1920; bool all = true;
        if (!Dialogs.Form("画像として書き出し", Ui.Col(Ui.Field("形式", Ui.Combo(new[] { ("png", "PNG"), ("jpg", "JPEG"), ("tif", "TIFF"), ("bmp", "BMP") }, ext, v => ext = v)), Ui.Field("幅", new NumBox(w, 100, 8000, 10, "px", v => w = v)), Ui.Check("すべてのスライド", true, v => all = v)))) return;
        var name = System.IO.Path.GetFileNameWithoutExtension(E.Deck.Path ?? "スライド");
        if (Dialogs.SaveFile($"{ext.ToUpperInvariant()}|*.{ext}", name) is not string f) return;
        var l = all ? E.Slides : E.MarkedSlides();
        Progress("画像を作成しています", p => { for (int i = 0; i < l.Count; i++) { File.WriteAllBytes(l.Count == 1 ? f : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(f), $"{System.IO.Path.GetFileNameWithoutExtension(f)}-{i + 1:00}.{ext}"), Imaging.Encode(Renderer.SlideBitmap(E.Deck, l[i], w), ext)); if (!p((i + 1.0) / l.Count)) break; } });
    }

    void ExportFilm(bool gif)
    {
        double h = gif ? 480 : 1080, sec = gif ? 2 : 5, fps = gif ? 10 : 30; bool timing = true;
        var sizes = gif ? new[] { ("720", "大 (720p)"), ("480", "中 (480p)"), ("320", "小 (320p)") } : new[] { ("2160", "Ultra HD (4K)"), ("1080", "フル HD (1080p)"), ("720", "HD (720p)"), ("480", "標準 (480p)") };
        if (!Dialogs.Form(gif ? "アニメーション GIF の作成" : "ビデオの作成", Ui.Col(Ui.Field("品質", Ui.Combo(sizes, h.ToString(X.Inv), v => h = double.Parse(v, X.Inv))), Ui.Field("各スライドの秒数", new NumBox(sec, .5, 600, .5, "秒", v => sec = v), 120), Ui.Field("フレーム/秒", new NumBox(fps, 1, gif ? 25 : 60, 1, "", v => fps = v), 120), Ui.Check("記録されたタイミングとナレーションを使用する", true, v => timing = v)))) return;
        if (Dialogs.SaveFile(gif ? "GIF|*.gif" : "MPEG-4 ビデオ|*.mp4", System.IO.Path.GetFileNameWithoutExtension(E.Deck.Path ?? "プレゼンテーション")) is not string f) return;
        var s = E.Deck.Size;
        var px = new Size(Math.Round(h * s.Width / s.Height / 2) * 2, h);
        Progress(gif ? "GIF を作成しています" : "ビデオを作成しています", p => { var film = new Film(E.Deck, E.Slides.Where(x => !Deck.IsHidden(x)), px, sec, timing); if (gif) film.SaveGif(f, fps, p); else film.SaveMp4(f, fps, p); });
    }

    PageOptions PageSetup(string title, bool print)
    {
        StoreNotes(); E.EndText();
        var o = new PageOptions(); var range = new TextBox { Height = 26 };
        var papers = new[] { ("793.7,1122.5", "A4"), ("1122.5,1587.4", "A3"), ("971.3,1375.7", "B4"), ("687.9,971.3", "B5"), ("816,1056", "レター") };
        var header = new TextBox { Height = 26 };
        var img = new Image { Width = 300, Height = 300, Stretch = Stretch.Uniform }; var count = Ui.Text("", 11, Ui.Muted);
        void Show()
        {
            o.Slides = range.Text.Trim().Length == 0 ? null : Pages.Range(range.Text, E.Slides.Count); o.Header = header.Text;
            var p = Pages.Build(E.Deck, o, !print).FirstOrDefault();
            if (p == null) { img.Source = null; return; }
            var host = new DrawingVisual(); using (var dc = host.RenderOpen()) dc.DrawRectangle(Brushes.White, null, new Rect(p.Size));
            host.Children.Add(p.Visual); img.Source = Renderer.ToBitmap(host, p.Size, 300 / Math.Max(p.Size.Width, p.Size.Height) * 1.5);
            int n = Pages.Chosen(E.Deck, o).Count; count.Text = int.TryParse(o.Layout, out var per) ? $"{(n + per - 1) / per} ページ" : $"{n} スライド";
        }
        range.LostFocus += (_, _) => Show(); header.LostFocus += (_, _) => Show();
        var left = Ui.Col(Ui.Field("レイアウト", Ui.Combo(Pages.Layouts, o.Layout, v => { o.Layout = v; Show(); }, 220)), Ui.Field("スライド", range), Ui.Text("例: 1-3, 5 (空欄はすべて)", 11, Ui.Muted).Margin(104, 0, 0, 4), Ui.Field("色", Ui.Combo(new[] { ("color", "カラー"), ("gray", "グレースケール"), ("bw", "単純白黒") }, "color", v => { o.Color = v; Show(); })), Ui.Field("用紙", Ui.Combo(papers, papers[0].Item1, v => { var q = v.Split(','); o.Paper = new Size(double.Parse(q[0], X.Inv), double.Parse(q[1], X.Inv)); Show(); })), Ui.Field("ヘッダー", header), Ui.Check("横向き (配布資料・ノート)", false, v => { o.Landscape = v; Show(); }), Ui.Check("スライドに枠を付ける", false, v => { o.Frame = v; Show(); }), Ui.Check("非表示スライドを含める", false, v => { o.Hidden = v; Show(); }), Ui.Check("日付とページ番号", true, v => { o.Date = o.Number = v; Show(); }));
        left.Width = 330;
        Show();
        if (!Dialogs.Form(title, Ui.Row(left, Ui.Col(new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Background = Ui.Desk, Padding = new Thickness(8), Child = img }, count.Margin(0, 6)).Margin(20)), print ? "印刷…" : "書き出し", 740)) return null;
        Show();
        return o;
    }

    void Print() { Ai.Refuse("Windows の印刷ダイアログでプリンターを選ぶため（PDF に書き出してください）"); if (PageSetup("印刷", true) is PageOptions o) Pages.Print(E.Deck, o, System.IO.Path.GetFileName(E.Deck.Path ?? App.Name)); }

    void FileMenu(UIElement at) => Ui.Menu(FileItems()).Open(at);

    static void NewWindow(string file) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetEntryAssembly().Location, file == null ? "/new" : "\"" + file + "\"") { UseShellExecute = false })?.Dispose();

    void Compress()
    {
        double dpi = 150; bool crop = true;
        if (!Dialogs.Form("画像の圧縮", Ui.Col(Ui.Field("解像度", Ui.Combo(new[] { ("330", "高品質 (330 ppi)"), ("220", "印刷用 (220 ppi)"), ("150", "Web 用 (150 ppi)"), ("96", "メール用 (96 ppi)") }, "150", v => dpi = double.Parse(v, X.Inv), 200)), Ui.Check("トリミング部分を削除する", true, v => crop = v)))) return;
        int n = E.CompressPictures(dpi, crop); E.Say($"{n} 個の画像を圧縮しました");
    }

    void Inspect()
    {
        bool com = true, note = false, prop = true, off = false, ink = false, hid = false;
        if (!Dialogs.Form("ドキュメント検査", Ui.Col(Ui.Text("削除する情報を選択します。元に戻すこともできます。"), Ui.Check("コメント", com, v => com = v), Ui.Check("ドキュメントのプロパティと作成者", prop, v => prop = v), Ui.Check("発表者のノート", note, v => note = v), Ui.Check("スライド外のオブジェクト", off, v => off = v), Ui.Check("非表示のオブジェクト", hid, v => hid = v), Ui.Check("インク", ink, v => ink = v)), "削除")) return;
        E.EndText();
        E.Do("ドキュメント検査", () =>
        {
            E.Sel.Clear();
            foreach (var s in E.Slides)
            {
                if (com) Comments.DeleteAll(E.Deck, s);
                if (note && E.Deck.GetNotes(s).Length > 0) E.Deck.SetNotes(s, "");
                var cx = new Ctx(E.Deck, s); var page = new Rect(E.Deck.Size);
                foreach (var x in Shp.Children(Shp.Tree(s)).ToList()) if (off && !Shp.SlideBounds(x, cx).IntersectsWith(page) || hid && Shp.Hidden(x) || ink && Shp.Name(x)?.StartsWith("インク", StringComparison.Ordinal) == true) x.Remove();
            }
            if (prop && E.Deck.CoreProps is XElement c) c.Elements().Where(x => x.Name.LocalName is "creator" or "lastModifiedBy" or "title" or "subject" or "keywords" or "description" or "category").Remove();
        });
        E.Say("検査が完了しました");
    }

    static readonly XNamespace Cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    bool Final => (string)E.Deck?.CoreProps?.Element(Cp + "contentStatus") == "最終版";
    void MarkFinal() { bool v = !Final; E.Do("最終版", () => { E.Deck.CoreProps?.Element(Cp + "contentStatus")?.Remove(); if (v) E.Deck.CoreProps?.Add(new XElement(Cp + "contentStatus", "最終版")); }); E.Say(v ? "最終版として設定しました" : "最終版の設定を解除しました"); }

    void OptionsDialog()
    {
        var name = new TextBox { Text = Settings.Author, Height = 26 };
        string lang = L.Choice, was = L.Choice;
        if (!Dialogs.Form("オプション", Ui.Col(Ui.Field("ユーザー名", name), Ui.Field("言語", Ui.Combo(new[] { ("auto", "Windows に合わせる"), ("ja", "日本語"), ("en", "English") }, lang, v => lang = v, 180).Named("言語")), Ui.Check("オートコレクト (記号、箇条書き、リンク)", Settings.AutoCorrect, v => Settings.Set("autocorrect", v)), Ui.Check("2 分ごとに自動回復用データを保存", Settings.Get("autosave", true), v => Settings.Set("autosave", v)), Ui.Check("スマート ガイド", view.Smart, v => { view.Smart = v; Settings.Set("smart", v); }), Ui.Check("複数画面で発表者ツールを使う", Settings.Get("presenter", true), v => Settings.Set("presenter", v)), Ui.Check("AI からの操作を受け付ける", Settings.Get("aipipe", true), v => Settings.Set("aipipe", v)), Ui.Text("この PC の中の名前付きパイプだけを使います。ほかの PC からは操作できません。", 11, Ui.Muted).Margin(24, 0, 0, 0)))) return;
        Settings.Set("author", name.Text);
        SyncPipe();
        if (lang != was)
        {
            Settings.Set("lang", lang);
            // the screen is built once; a new window shows the new language
            if (!Ai.Active && Dialogs.Confirm(L.T("言語"), L.T("言語は再起動すると切り替わります。今すぐ再起動しますか?"), L.T("再起動")) && AskSave())
            {
                E.Deck.Pkg.MarkSaved();
                NewWindow(E.Deck.Path);
                Close();
            }
        }
    }

    internal Deck Deck0 => E.Deck;

    // ---- keyboard ------------------------------------------------------------------------------------------------------

    void Keys(object s, KeyEventArgs e)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
        var m = Keyboard.Modifiers;
        bool typing = Keyboard.FocusedElement is TextBox && !view.HasFocus;
        if (player != null && k == Key.Escape) { EndPreview(); e.Handled = true; return; }
        var id = KeyCommand(m, k, typing);
        if (id == null || E.Deck == null) return;
        e.Handled = true;
        RunCommand(id);
    }

    public void StartShow() => Show(0);
    void Show(int from) { StoreNotes(); StoreOutline(); EndPreview(); SlideShow.Run(E, from); }

    void Flag(string id)
    {
        switch (id) { case "guides": view.ShowGuides = !view.ShowGuides; Settings.Set(id, view.ShowGuides); break; case "grid": view.ShowGrid = !view.ShowGrid; Settings.Set(id, view.ShowGrid); break; case "snapgrid": view.SnapGrid = !view.SnapGrid; Settings.Set(id, view.SnapGrid); break; case "smart": view.Smart = !view.Smart; Settings.Set(id, view.Smart); break; }
        view.InvalidateVisual(); view.Overlay(); Later();
    }

    static void Help() => Dialogs.Message("ショートカット キー", "新しいスライド  Ctrl+M\nスライドの複製  Ctrl+Shift+D\nスライド ショー  F5 / Shift+F5\n複製  Ctrl+D\nグループ化 / 解除  Ctrl+G / Ctrl+Shift+G\n最前面 / 最背面  Ctrl+Shift+] / [\n15 度回転  Alt+← / →\n文字サイズ  Ctrl+Shift+> / <\n書式のコピー / 貼り付け  Ctrl+Shift+C / V\n段落のレベル  Alt+Shift+← / →\n次のプレースホルダー  Ctrl+Enter\n数式  Alt+=\nやりたいことを入力  Alt+Q / Ctrl+K\nガイド / グリッド  Alt+F9 / Shift+F9\n道具箱の表示  Ctrl+F1");

    // ---- preview inside the editor ------------------------------------------------------------------------------------

    SlidePlayer player;
    void Preview(bool transition)
    {
        if (E.IsMasterView || E.Part == null) return;
        EndPreview(); E.EndText();
        player = new SlidePlayer(E.Deck, E.Slides) { PlayMedia = false, UseTimings = false };
        Grid.SetColumn(player, 1); Grid.SetRow(player, 1);
        player.Finished += () => Dispatcher.BeginInvoke((Action)EndPreview);
        player.MouseDown += (_, e) => { e.Handled = true; EndPreview(); };
        var m = view.TransformToAncestor(stage).TransformBounds(view.ToView(new Rect(E.Deck.Size)));
        var c = canvas.TransformToAncestor(stage).Transform(new Point());
        player.HorizontalAlignment = HorizontalAlignment.Left; player.VerticalAlignment = VerticalAlignment.Top; player.Width = m.Width; player.Height = m.Height; player.Margin = new Thickness(m.X - c.X, m.Y - c.Y, -5000, -5000);
        stage.Children.Add(player);
        player.UpdateLayout();
        if (transition) player.PreviewTransition(E.Index > 0 ? E.Slides[E.Index - 1] : null, E.Part); else player.PreviewAnimations(E.Part);
    }
    void EndPreview() { if (player == null) return; var p = player; player = null; stage.Children.Remove(p); p.Dispose(); }
}

/// <summary>Slides as indented text and back.</summary>
static class Outline
{
    static XElement TitleOf(Part s) => Shp.Children(Shp.Tree(s)).FirstOrDefault(e => Ctx.PhType(e) is "title" or "ctrTitle");
    static XElement BodyOf(Part s) => Shp.Children(Shp.Tree(s)).FirstOrDefault(e => Ctx.Ph(e) != null && Ctx.PhType(e) is "body" or "obj" or "subTitle" && Shp.TxBody(e) != null);

    public static string Text(Deck d)
    {
        var b = new StringBuilder();
        foreach (var s in d.Slides)
        {
            b.Append((TitleOf(s) is XElement t ? Txt.Plain(Shp.TxBody(t)) : "").Replace('\n', ' ').Replace('\u2028', ' ') is { Length: > 0 } h ? h : "（無題）").Append('\n');
            if (BodyOf(s) is XElement x) foreach (var p in Shp.TxBody(x).Elements(N.A + "p")) if (Txt.ParaText(p).Length > 0) b.Append('\t', p.Element(N.A + "pPr").Int("lvl") + 1).Append(Txt.ParaText(p).Replace('\u2028', ' ')).Append('\n');
        }
        return b.ToString().TrimEnd('\n');
    }

    /// <summary>Changes only what differs. Unchanged paragraphs keep their formatting.</summary>
    public static void Apply(Deck d, string text)
    {
        var want = new List<(string Title, List<(int L, string T)> Body)>();
        foreach (var line in text.Split('\n'))
        {
            if (line.Trim().Length == 0) continue;
            int l = line.TakeWhile(c => c == '\t').Count();
            if (l == 0 || want.Count == 0) want.Add((line.Trim(), new List<(int, string)>())); else want[want.Count - 1].Body.Add((Math.Min(8, l - 1), line.Trim()));
        }
        var old = Text(d).Split('\n').Where(l => !l.StartsWith("\t", StringComparison.Ordinal)).ToList();
        var slides = d.Slides; var used = new HashSet<Part>(); var plan = new Part[want.Count];
        // equal titles keep their slide, then the remaining ones are paired in order
        for (int i = 0; i < want.Count; i++) { int k = Enumerable.Range(0, slides.Count).Where(j => !used.Contains(slides[j]) && j < old.Count && old[j] == want[i].Title).DefaultIfEmpty(-1).First(); if (k >= 0) { plan[i] = slides[k]; used.Add(slides[k]); } }
        for (int i = 0; i < want.Count; i++) if (plan[i] == null && i < slides.Count && !used.Contains(slides[i])) { plan[i] = slides[i]; used.Add(slides[i]); }
        foreach (var s in slides.Where(s => !used.Contains(s)).ToList()) d.DeleteSlide(s);
        for (int i = 0; i < want.Count; i++)
        {
            var s = plan[i] ?? d.AddSlide(d.Slides.Count, d.LayoutByType("obj"));
            if (d.Slides.IndexOf(s) != i) d.MoveSlide(s, i);
            if (TitleOf(s) is XElement t && want[i].Title != "（無題）" && Txt.Plain(Shp.TxBody(t)).Replace('\n', ' ').Replace('\u2028', ' ') != want[i].Title) Txt.SetPlain(Shp.TxBody(t), want[i].Title);
            if (BodyOf(s) is not XElement b) continue;
            var body = Shp.TxBody(b);
            var ps = body.Elements(N.A + "p").Where(p => Txt.ParaText(p).Length > 0).ToList();
            if (ps.Select(p => (p.Element(N.A + "pPr").Int("lvl"), Txt.ParaText(p).Replace('\u2028', ' '))).SequenceEqual(want[i].Body)) continue;
            var pool = ps.ToList(); var res = new List<XElement>();
            foreach (var (l, tx) in want[i].Body)
            {
                var hit = pool.FirstOrDefault(p => Txt.ParaText(p).Replace('\u2028', ' ') == tx);
                if (hit != null) pool.Remove(hit);
                var n = hit != null ? new XElement(hit) : Txt.Para(tx);
                if (l > 0 || n.Element(N.A + "pPr") != null) Txt.PPr(n).Set("lvl", l > 0 ? X.S((long)l) : null);
                res.Add(n);
            }
            body.Elements(N.A + "p").Remove();
            body.Add(res.Count > 0 ? res : new List<XElement> { Txt.Para("") });
        }
    }
}

/// <summary>Centimetre scale along the canvas.</summary>
sealed class Ruler : FrameworkElement
{
    readonly SlideView v; readonly ScrollViewer s; readonly bool vert;
    public Ruler(SlideView v, ScrollViewer s, bool vert) { this.v = v; this.s = s; this.vert = vert; if (vert) Width = 18; else Height = 18; ClipToBounds = true; }
    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(RenderSize));
        if (v.E0?.Deck == null) return;
        var size = v.E0.Deck.Size; double len = vert ? size.Height : size.Width, cm = 96 / 2.54, off = vert ? s.VerticalOffset : s.HorizontalOffset, half = len / 2;
        var pen = new Pen(Ui.Muted, .7);
        Point o = v.ToView(new Point());
        double start = (vert ? o.Y : o.X) - off;
        dc.DrawRectangle(Ui.Desk, null, vert ? new Rect(0, start - 4000, 18, 4000) : new Rect(start - 4000, 0, 4000, 18));
        dc.DrawRectangle(Ui.Desk, null, vert ? new Rect(0, start + len * v.Zoom, 18, 4000) : new Rect(start + len * v.Zoom, 0, 4000, 18));
        int every = v.Zoom < .3 ? 5 : v.Zoom < .6 ? 2 : 1;
        for (int i = -(int)(half / cm); i <= half / cm; i++)
        {
            double p = start + (half + i * cm) * v.Zoom;
            if (i % every != 0) { dc.DrawLine(pen, vert ? new Point(7, p) : new Point(p, 7), vert ? new Point(11, p) : new Point(p, 11)); continue; }
            var t = new FormattedText(Math.Abs(i).ToString(X.Inv), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 9, Ui.Muted, 1);
            if (vert) { dc.PushTransform(new RotateTransform(-90, 9, p)); dc.DrawText(t, new Point(9 - t.Width / 2, p - t.Height / 2)); dc.Pop(); } else dc.DrawText(t, new Point(p - t.Width / 2, 9 - t.Height / 2));
        }
    }
}
