using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>Modal windows built from code.</summary>
static class Dialogs
{
    static Window Owner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;

    public static Window Win(string title, UIElement content, double width = double.NaN, double height = double.NaN)
    {
        var w = new Window { Title = title, Content = content, Background = Brushes.White, FontFamily = Ui.Font, FontSize = 12, UseLayoutRounding = true, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = double.IsNaN(height) ? ResizeMode.NoResize : ResizeMode.CanResize };
        var o = Owner;
        if (o != null && o.IsVisible) w.Owner = o; else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        w.SizeToContent = double.IsNaN(width) ? double.IsNaN(height) ? SizeToContent.WidthAndHeight : SizeToContent.Width : double.IsNaN(height) ? SizeToContent.Height : SizeToContent.Manual;
        if (!double.IsNaN(width)) w.Width = width;
        if (!double.IsNaN(height)) w.Height = height;
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; w.Close(); } };
        L.Apply(w);
        return w;
    }

    /// <summary>Shows content with OK and cancel; returns true on OK.</summary>
    public static bool Form(string title, UIElement content, string ok = "OK", double width = 420, double height = double.NaN, Func<bool> check = null)
    {
        if (Ai.Active) return Ai.Form(title, content, check);
        bool res = false;
        Window w = null;
        var b = new Button { Content = ok, Style = Ui.Res<Style>("Primary"), IsDefault = true, MinWidth = 88 };
        var c = new Button { Content = "キャンセル", Margin = new Thickness(8, 0, 0, 0), MinWidth = 88 };
        b.Click += (_, _) => { b.Focus(); if (check != null && !check()) return; res = true; w.Close(); };
        c.Click += (_, _) => w.Close();
        var foot = Ui.Row(b, c); foot.HorizontalAlignment = HorizontalAlignment.Right; foot.Margin = new Thickness(0, 16, 0, 0);
        var d = new DockPanel { Margin = new Thickness(20) };
        DockPanel.SetDock(foot, Dock.Bottom);
        d.Children.Add(foot); d.Children.Add(content);
        w = Win(title, d, width, height);
        w.ShowDialog();
        return res;
    }

    public static int Ask(string title, string text, params string[] buttons)
    {
        if (Ai.Active) return Ai.Ask(title, text, buttons);
        int res = -1;
        Window w = null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        for (int i = 0; i < buttons.Length; i++)
        {
            int k = i;
            var b = new Button { Content = buttons[i], MinWidth = 80, Margin = new Thickness(i > 0 ? 8 : 0, 0, 0, 0), IsDefault = i == 0 };
            if (i == 0) b.Style = Ui.Res<Style>("Primary");
            b.Click += (_, _) => { res = k; w.Close(); };
            row.Children.Add(b);
        }
        w = Win(title, Ui.Col(Ui.Text(text, 13), row).With(p => p.Margin = new Thickness(22)), 440);
        w.ShowDialog();
        return res;
    }

    public static void Message(string title, string text) => Ask(title, text, "OK");
    public static bool Confirm(string title, string text, string yes = "はい") => Ask(title, text, yes, "キャンセル") == 0;

    public static string Input(string title, string label, string value, bool multi = false)
    {
        var t = new TextBox { Text = value ?? "", AcceptsReturn = multi, Height = multi ? 140 : 28, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalContentAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center };
        t.Loaded += (_, _) => { t.Focus(); t.SelectAll(); };
        return Form(title, Ui.Col(Ui.Text(label, 12, Ui.Muted).Margin(0, 0, 0, 6), t)) ? t.Text : null;
    }

    /// <summary>Shows a window built with <see cref="Win"/> as a modal dialog; for AI its fields and buttons are driven by the arguments.</summary>
    public static void Modal(Window w) { if (Ai.Active) Ai.Modal(w); else w.ShowDialog(); }

    public static string OpenFile(string filter, string title = null) { if (Ai.Active) return Ai.OpenPath(filter, title); var d = new Microsoft.Win32.OpenFileDialog { Filter = Kinds(filter), Title = L.T(title ?? "") }; return d.ShowDialog(Owner) == true ? d.FileName : null; }
    public static string[] OpenFiles(string filter) { if (Ai.Active) return Ai.OpenPaths(filter); var d = new Microsoft.Win32.OpenFileDialog { Filter = Kinds(filter), Multiselect = true }; return d.ShowDialog(Owner) == true ? d.FileNames : null; }
    public static string SaveFile(string filter, string name) { if (Ai.Active) return Ai.SavePath(filter, name); var d = new Microsoft.Win32.SaveFileDialog { Filter = Kinds(filter), FileName = L.T(name) }; return d.ShowDialog(Owner) == true ? d.FileName : null; }

    /// <summary>A file type list with its descriptions in the screen language (the patterns stay).</summary>
    static string Kinds(string filter) => filter == null ? null : string.Join("|", filter.Split('|').Select((x, i) => i % 2 == 0 ? L.T(x) : x));

    public static readonly string ImageFilter = "画像|" + string.Join(";", Editor.ImageExt.Select(e => "*" + e));
    public const string DeckFilter = "プレゼンテーション (*.pptx)|*.pptx;*.pptm;*.ppsx;*.ppsm;*.potx;*.potm|すべてのファイル|*.*";

    // ---- links ------------------------------------------------------------------------------------

    static readonly (string Id, string Label)[] Jumps = { ("ppaction://hlinkshowjump?jump=nextslide", "次のスライド"), ("ppaction://hlinkshowjump?jump=previousslide", "前のスライド"), ("ppaction://hlinkshowjump?jump=firstslide", "最初のスライド"), ("ppaction://hlinkshowjump?jump=lastslide", "最後のスライド"), ("ppaction://hlinkshowjump?jump=lastslideviewed", "最後に表示したスライド"), ("ppaction://hlinkshowjump?jump=endshow", "スライド ショーの終了") };

    public static void Link(Editor e, bool hover)
    {
        var cur = e.GetLink(hover);
        var kinds = new[] { "Web ページ・ファイル", "このプレゼンテーション内", "動作", "メール" };
        int kind = cur == null ? 0 : cur.Url != null ? cur.Url.StartsWith("mailto:", StringComparison.Ordinal) ? 3 : 0 : cur.Slide != null ? 1 : cur.Action != null ? 2 : 0;
        var url = new TextBox { Text = kind == 0 ? cur?.Url ?? "" : "", Height = 28 };
        var mail = new TextBox { Text = kind == 3 ? cur.Url.Substring(7) : "", Height = 28 };
        var slides = new ListBox { Height = 190 };
        foreach (var s in e.Slides) slides.Items.Add($"{slides.Items.Count + 1}. {Deck.Title(s)}");
        slides.SelectedIndex = cur?.Slide == null ? 0 : e.Slides.IndexOf(cur.Slide);
        var shows = e.Deck.CustomShows.Select((c, i) => ("ppaction://customshow?id=" + i + "&return=true", "目的別: " + c.Key)).ToArray();
        string jump = cur?.Action ?? Jumps[0].Id;
        var jumps = Ui.Combo(Jumps.Concat(shows).ToArray(), jump, v => jump = v, 300);
        var text = new TextBox { Text = e.Editing && e.Len > 0 ? Txt.Plain(e.Body).Substring(e.Start, e.Len) : "", Height = 28 };
        var tip = new TextBox { Text = cur?.Tip ?? "", Height = 28 };
        var host = new Border { MinHeight = 60, Margin = new Thickness(0, 8, 0, 8) };
        var browse = Ui.Btn("ファイルを選択…", () => { if (OpenFile("すべてのファイル|*.*") is string f) url.Text = new Uri(f).AbsoluteUri; }, null, false);
        void Show() => host.Child = kind switch { 1 => slides, 2 => jumps, 3 => mail, _ => Ui.Col(url, browse.Margin(0, 6).With(b => b.HorizontalAlignment = HorizontalAlignment.Left)) };
        Show();
        var body = Ui.Col(Ui.Combo(kinds, kinds[kind], v => { kind = Array.IndexOf(kinds, v); (url.Parent as Panel)?.Children.Clear(); Show(); }, 240), host,
            e.Editing && e.Len == 0 && cur == null ? Ui.Field("表示文字列", text) : null, Ui.Field("ヒント", tip));
        if (cur != null) body.Children.Add(Ui.Btn("リンクを削除", () => { e.SetLink(null, hover); Window.GetWindow(body)?.Close(); }, null, false).Margin(0, 10).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        if (!Form(hover ? "マウスの通過時の動作" : "リンクの挿入", body)) return;
        var l = new Editor.LinkInfo { Tip = tip.Text, Text = text.Text };
        switch (kind)
        {
            case 0:
                var u = url.Text.Trim();
                if (u.Length == 0) return;
                l.Url = u.Contains(":") ? u : "https://" + u;
                break;
            case 1: if (slides.SelectedIndex < 0) return; l.Slide = e.Slides[slides.SelectedIndex]; break;
            case 2: l.Action = jump; break;
            default: if (mail.Text.Trim().Length == 0) return; l.Url = "mailto:" + mail.Text.Trim(); break;
        }
        if (string.IsNullOrEmpty(l.Text)) l.Text = l.Url ?? (l.Slide != null ? Deck.Title(l.Slide) : "リンク");
        e.SetLink(l, hover);
    }

    // ---- headers, size, shows --------------------------------------------------------------------------

    public static void HeaderFooter(Editor e)
    {
        var h = Deck.GetFooter(e.MarkedSlides().FirstOrDefault() ?? e.Slides.First());
        var fixedText = new TextBox { Text = h.DateText, Height = 26, Width = 200 };
        var foot = new TextBox { Text = h.Text, Height = 26 };
        var fmt = Ui.Combo(Txt.DateFormats.Select(f => (f.Key, DateTime.Now.ToString(f.Value, CultureInfo.CurrentCulture))).ToArray(), h.DateType, v => h.DateType = v, 200);
        bool all = true;
        var c = Ui.Col(Ui.Check("日付と時刻", h.Date, v => h.Date = v),
            Ui.Row(Ui.Check("自動更新", h.AutoDate, v => h.AutoDate = v).Margin(22, 4, 12, 4), fmt), Ui.Row(Ui.Text("固定").Margin(44, 0, 30), fixedText),
            Ui.Check("スライド番号", h.Number, v => h.Number = v), Ui.Check("フッター", h.Footer, v => h.Footer = v), foot.Margin(22), Ui.Check("タイトル スライドに表示しない", h.NotOnTitle, v => h.NotOnTitle = v), new Separator { Margin = new Thickness(0, 8, 0, 4) }, Ui.Check("すべてのスライドに適用", true, v => all = v));
        if (!Form("ヘッダーとフッター", c)) return;
        h.DateText = fixedText.Text; h.Text = foot.Text;
        e.Do("ヘッダーとフッター", () => e.Deck.SetFooter(all ? e.Slides : e.MarkedSlides(), h));
    }

    public static void SlideSize(Editor e)
    {
        var s = e.Deck.Size;
        double w = s.Width / 96 * 2.54, h = s.Height / 96 * 2.54;
        var sizes = new (string Id, string Label)[] { ("33.867,19.05", "ワイド画面 (16:9)"), ("25.4,19.05", "標準 (4:3)"), ("25.4,15.875", "画面 (16:10)"), ("27.517,19.05", "A4 横"), ("19.05,27.517", "A4 縦"), ("39.2,27.1", "A3 横"), ("21.59,27.94", "レター 縦"), ("19.05,19.05", "正方形"), ("19.05,33.867", "縦長 (9:16)"), ("20.32,2.54", "バナー") };
        NumBox nw = null, nh = null;
        nw = new NumBox(w, 2.54, 142, .5, "cm", v => w = v, 110); nh = new NumBox(h, 2.54, 142, .5, "cm", v => h = v, 110);
        int mode = 1, first = e.Deck.Pres.Root.Int("firstSlideNum", 1);
        var modes = new[] { ("0", "内容を拡大縮小しない"), ("1", "サイズに合わせて縮小"), ("2", "最大化") };
        var c = Ui.Col(Ui.Field("サイズ", Ui.Combo(sizes, null, v => { var p = v.Split(','); w = double.Parse(p[0], X.Inv); h = double.Parse(p[1], X.Inv); nw.Value = w; nh.Value = h; }, 200)), Ui.Field("幅", nw), Ui.Field("高さ", nh), Ui.Field("内容の調整", Ui.Combo(modes, "1", v => mode = v[0] - '0', 200)), Ui.Field("開始番号", new NumBox(first, 0, 9999, 1, "", v => first = (int)v)));
        if (!Form("スライドのサイズ", c)) return;
        e.Do("スライドのサイズ", () => { if (Math.Abs(w / 2.54 * 96 - s.Width) > .5 || Math.Abs(h / 2.54 * 96 - s.Height) > .5) e.Deck.SetSize(w / 2.54 * 96, h / 2.54 * 96, mode); e.Deck.Pres.Root.Set("firstSlideNum", first == 1 ? null : X.S((long)first)); });
    }

    public static void ShowSettings(Editor e)
    {
        var p = e.Deck.ShowPr(false);
        string kind = p.El(N.P + "browse") != null ? "browse" : p.El(N.P + "kiosk") != null ? "kiosk" : "present";
        bool loop = p.Bool("loop"), narr = p.Bool("showNarration"), anim = p.Bool("showAnimation", true), timing = p.Bool("useTimings", true), presenter = Settings.Get("presenter", true);
        var rg = p.El(N.P + "sldRg"); var cs = p.El(N.P + "custShow");
        int from = rg.Int("st", 1), to = rg.Int("end", Math.Max(1, e.Slides.Count));
        string range = rg != null ? "range" : cs != null ? "c" + cs.Str("id") : "all";
        var pen = p.El(N.P + "penClr"); var pc = pen == null ? Colors.Red : e.Ctx.ClrIn(pen) ?? Colors.Red;
        var shows = e.Deck.CustomShows;
        var screens = new[] { ("-1", "自動") }.Concat(Screens.All().Select((s, i) => (i.ToString(X.Inv), $"モニター {i + 1} ({s.Width:0}×{s.Height:0}){(s.Primary ? " 主" : "")}"))).ToArray();
        string screen = Settings.Get("screen", "-1");
        var c = Ui.Col(
            Ui.Field("種類", Ui.Combo(new[] { ("present", "発表者として使用 (フル スクリーン)"), ("browse", "出席者として閲覧 (ウィンドウ)"), ("kiosk", "自動プレゼンテーション (フル スクリーン)") }, kind, v => kind = v, 270)),
            Ui.Field("スライド", Ui.Combo(new[] { ("all", "すべて"), ("range", "範囲を指定") }.Concat(shows.Select((x, i) => ("c" + i, "目的別: " + x.Key))).ToArray(), range, v => range = v, 270)),
            Ui.Field("範囲", Ui.Row(new NumBox(from, 1, 9999, 1, "", v => from = (int)v), Ui.Text("～").Margin(8, 0, 8), new NumBox(to, 1, 9999, 1, "", v => to = (int)v))),
            Ui.Check("Esc キーが押されるまで繰り返す", loop, v => loop = v), Ui.Check("ナレーションを付けない", !narr && p != null, v => narr = !v), Ui.Check("アニメーションを表示しない", !anim, v => anim = !v), Ui.Check("保存済みのタイミングで切り替える", timing, v => timing = v),
            Ui.Field("モニター", Ui.Combo(screens, screen, v => screen = v, 270)), Ui.Check("発表者ツールを使用する (2 画面のとき)", presenter, v => presenter = v),
            Ui.Field("ペンの色", Ui.Combo(new[] { ("FF0000", "赤"), ("0000FF", "青"), ("00A000", "緑"), ("000000", "黒"), ("FFFF00", "黄") }, ColorMath.Hex(pc), v => pc = ColorMath.Hex(v), 120)));
        if (!Form("スライド ショーの設定", c, width: 440)) return;
        Settings.Set("presenter", presenter); Settings.Set("screen", screen);
        e.Do("スライド ショーの設定", () =>
        {
            var q = e.Deck.ShowPr(true);
            q.RemoveNodes();
            q.Set("loop", loop || kind == "kiosk" ? "1" : null).Set("showNarration", narr || p == null ? "1" : "0").Set("showAnimation", anim ? null : "0").Set("useTimings", timing ? null : "0");
            q.Add(new XElement(N.P + kind));
            q.Add(range == "all" ? new XElement(N.P + "sldAll") : range == "range" ? new XElement(N.P + "sldRg", new XAttribute("st", Math.Min(from, to)), new XAttribute("end", Math.Max(from, to))) : new XElement(N.P + "custShow", new XAttribute("id", range.Substring(1))));
            q.Add(new XElement(N.P + "penClr", new XElement(N.A + "srgbClr", new XAttribute("val", ColorMath.Hex(pc)))));
        });
    }

    public static string CustomShows(Editor e)
    {
        string start = null;
        var shows = e.Deck.CustomShows;
        var l = new ListBox { Height = 180, Width = 260 };
        void Fill() { l.Items.Clear(); foreach (var s in shows) l.Items.Add($"{s.Key}  ({s.Value.Count} 枚)"); }
        Fill();
        bool EditShow(int i)
        {
            var name = new TextBox { Text = i < 0 ? $"目的別スライド ショー {shows.Count + 1}" : shows[i].Key, Height = 28 };
            var all = new ListBox { Height = 240, Width = 210, SelectionMode = SelectionMode.Extended }; foreach (var s in e.Slides) all.Items.Add($"{all.Items.Count + 1}. {Deck.Title(s)}");
            var mine = i < 0 ? new List<Part>() : shows[i].Value.ToList();
            var sel = new ListBox { Height = 240, Width = 210 };
            void F() { sel.Items.Clear(); foreach (var s in mine) sel.Items.Add($"{e.Slides.IndexOf(s) + 1}. {Deck.Title(s)}"); }
            F();
            void Mv(int d) { int k = sel.SelectedIndex; if (k < 0 || k + d < 0 || k + d >= mine.Count) return; var x = mine[k]; mine.RemoveAt(k); mine.Insert(k + d, x); F(); sel.SelectedIndex = k + d; }
            var mid = Ui.Col(Ui.Btn("追加 →", () => { foreach (string t in all.SelectedItems.Cast<string>().ToList()) mine.Add(e.Slides[all.Items.IndexOf(t)]); F(); }, null, false), Ui.Btn("削除", () => { if (sel.SelectedIndex >= 0) { mine.RemoveAt(sel.SelectedIndex); F(); } }, null, false).Margin(0, 6), Ui.Btn("↑", () => Mv(-1), "上へ", false).Margin(0, 6), Ui.Btn("↓", () => Mv(1), "下へ", false).Margin(0, 6));
            mid.Margin = new Thickness(10, 0, 10, 0); mid.VerticalAlignment = VerticalAlignment.Center;
            if (!Form("目的別スライド ショーの定義", Ui.Col(Ui.Field("名前", name), Ui.Row(all, mid, sel).Margin(0, 10)), width: 590, check: () => mine.Count > 0 && name.Text.Trim().Length > 0)) return false;
            var kv = new KeyValuePair<string, List<Part>>(name.Text.Trim(), mine);
            if (i < 0) shows.Add(kv); else shows[i] = kv;
            return true;
        }
        Window w = null;
        void Save() { e.Do("目的別スライド ショー", () => e.Deck.SetCustomShows(shows)); Fill(); }
        var side = Ui.Col(Ui.Btn("新規作成…", () => { if (EditShow(-1)) Save(); }, null, false), Ui.Btn("編集…", () => { if (l.SelectedIndex >= 0 && EditShow(l.SelectedIndex)) Save(); }, null, false).Margin(0, 6), Ui.Btn("削除", () => { if (l.SelectedIndex >= 0) { shows.RemoveAt(l.SelectedIndex); Save(); } }, null, false).Margin(0, 6), Ui.Btn("開始", () => { if (l.SelectedIndex >= 0) { start = shows[l.SelectedIndex].Key; w.Close(); } }, null, false).Margin(0, 20), Ui.Btn("閉じる", () => w.Close(), null, false).Margin(0, 6));
        side.Margin = new Thickness(12, 0, 0, 0);
        w = Win("目的別スライド ショー", Ui.Row(l, side).With(r => r.Margin = new Thickness(20)));
        Modal(w);
        return start;
    }

    // ---- content editors ---------------------------------------------------------------------------------------

    /// <summary>Editable grid for chart data. Pasting from a spreadsheet fills the cells.</summary>
    public static bool Chart(string title, ChartData d)
    {
        bool bubble = d.Kind.StartsWith("bubble", StringComparison.Ordinal);
        var g = new List<List<string>>();
        string Num(double? v) => v?.ToString("0.##########", X.Inv) ?? "";
        var head = new List<string> { "" };
        foreach (var s in d.Series) { head.Add(s.Name); if (bubble) head.Add("サイズ"); }
        g.Add(head);
        for (int r = 0; r < Math.Max(d.Cats.Count, d.Series.Select(s => s.Values.Count).DefaultIfEmpty(0).Max()); r++)
        {
            var row = new List<string> { r < d.Cats.Count ? d.Cats[r] : "" };
            foreach (var s in d.Series) { row.Add(r < s.Values.Count ? Num(s.Values[r]) : ""); if (bubble) row.Add(r < s.Sizes.Count ? Num(s.Sizes[r]) : ""); }
            g.Add(row);
        }
        var grid = new Grid();
        var cells = new List<List<TextBox>>();
        void Read() { for (int r = 0; r < cells.Count && r < g.Count; r++) for (int c = 0; c < cells[r].Count && c < g[r].Count; c++) g[r][c] = cells[r][c].Text; }
        void Build()
        {
            grid.Children.Clear(); grid.RowDefinitions.Clear(); grid.ColumnDefinitions.Clear(); cells.Clear();
            int cols = g.Max(r => r.Count);
            for (int c = 0; c < cols; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(c == 0 ? 130 : 92) });
            for (int r = 0; r < g.Count; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });
                var line = new List<TextBox>(); cells.Add(line);
                for (int c = 0; c < cols; c++)
                {
                    while (g[r].Count <= c) g[r].Add("");
                    int rr = r, cc = c;
                    var t = new TextBox { Text = g[r][c], Background = r == 0 || c == 0 ? Ui.Desk : Brushes.White, Margin = new Thickness(0, 0, -1, -1), HorizontalContentAlignment = r > 0 && c > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Left };
                    t.PreviewKeyDown += (_, k) =>
                    {
                        int nr = rr + (k.Key is Key.Enter or Key.Down ? 1 : k.Key == Key.Up ? -1 : 0);
                        if (nr != rr) { k.Handled = true; if (nr >= 0 && nr < cells.Count) { cells[nr][cc].Focus(); cells[nr][cc].SelectAll(); } }
                    };
                    DataObject.AddPastingHandler(t, (_, a) =>
                    {
                        if (a.DataObject.GetData(DataFormats.UnicodeText) is not string s || !s.Contains("\t") && !s.TrimEnd().Contains("\n")) return;
                        a.CancelCommand();
                        Read();
                        var rows = s.TrimEnd('\r', '\n').Replace("\r", "").Split('\n').Select(x => x.Split('\t')).ToArray();
                        for (int i = 0; i < rows.Length; i++) for (int j = 0; j < rows[i].Length; j++) { while (g.Count <= rr + i) g.Add(new List<string>()); while (g[rr + i].Count <= cc + j) g[rr + i].Add(""); g[rr + i][cc + j] = rows[i][j]; }
                        Build();
                    });
                    Grid.SetRow(t, r); Grid.SetColumn(t, c);
                    grid.Children.Add(t); line.Add(t);
                }
            }
        }
        Build();
        int step = bubble ? 2 : 1;
        var bar = Ui.Row(
            Ui.Btn("行を追加", () => { Read(); g.Add(new List<string> { "項目 " + g.Count }); Build(); }, null, false), Ui.Btn("行を削除", () => { Read(); if (g.Count > 2) g.RemoveAt(g.Count - 1); Build(); }, null, false).Margin(6),
            Ui.Btn("系列を追加", () => { Read(); for (int i = 0; i < step; i++) g[0].Add(i == 0 ? "系列 " + ((g[0].Count - 1) / step + 1) : "サイズ"); Build(); }, null, false).Margin(6), Ui.Btn("系列を削除", () => { Read(); if (g[0].Count > 1 + step) foreach (var r in g) r.RemoveRange(Math.Max(1, r.Count - step), Math.Min(step, r.Count - 1)); Build(); }, null, false).Margin(6),
            bubble ? null : Ui.Btn("行/列の切り替え", () => { Read(); int n = g.Max(r => r.Count); var t = Enumerable.Range(0, n).Select(c => g.Select(r => c < r.Count ? r[c] : "").ToList()).ToList(); g.Clear(); g.AddRange(t); Build(); }, null, false).Margin(6),
            Ui.Btn("ファイルから…", () => { if (OpenFile("データ|*.xlsx;*.csv;*.tsv;*.txt") is string f) { var rows = ReadTable(f); if (rows.Count > 1) { g.Clear(); g.AddRange(rows); Build(); } } }, "ブック (.xlsx) または CSV を読み込みます", false).Margin(6));
        bar.Margin = new Thickness(0, 0, 0, 10);
        var dock = new DockPanel(); DockPanel.SetDock(bar, Dock.Top);
        dock.Children.Add(bar); dock.Children.Add(new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        if (!Form(title, dock, width: 760, height: 520)) return false;
        Read();
        while (g.Count > 2 && g[g.Count - 1].All(string.IsNullOrWhiteSpace)) g.RemoveAt(g.Count - 1);
        static double? P(string s) => double.TryParse((s ?? "").Normalize(NormalizationForm.FormKC).Replace(",", "").Replace("¥", "").TrimEnd('%'), NumberStyles.Float, X.Inv, out var v) ? s.Contains("%") ? v / 100 : v : null;
        var old = d.Series.ToList();
        d.Cats = g.Skip(1).Select(r => r[0]).ToList();
        d.Series = new List<ChartSeries>();
        for (int c = 1; c < g[0].Count; c += step)
        {
            if (g.All(r => c >= r.Count || string.IsNullOrWhiteSpace(r[c]))) continue;
            int k = (c - 1) / step;
            var s = k < old.Count ? old[k] : new ChartSeries();
            s.Name = g[0][c]; s.Values = g.Skip(1).Select(r => c < r.Count ? P(r[c]) : null).ToList();
            if (bubble) s.Sizes = g.Skip(1).Select(r => c + 1 < r.Count ? P(r[c + 1]) ?? 1 : (double?)1).ToList();
            d.Series.Add(s);
        }
        return d.Series.Count > 0 && d.Cats.Count > 0;
    }

    public static List<List<string>> ReadTable(string f)
    {
        if (f.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return Xlsx.Read(s); }
        var bytes = File.ReadAllBytes(f);
        string t;
        try { t = new UTF8Encoding(false, true).GetString(bytes); } catch (DecoderFallbackException) { t = Encoding.GetEncoding(932).GetString(bytes); }
        char sep = t.Split('\n')[0].Contains('\t') ? '\t' : ',';
        var rows = new List<List<string>>(); var row = new List<string>(); var sb = new StringBuilder(); bool q = false;
        foreach (var ch in t.TrimStart('﻿').Replace("\r\n", "\n") + "\n")
        {
            if (ch == '"') q = !q;
            else if (ch == sep && !q) { row.Add(sb.ToString()); sb.Clear(); }
            else if (ch == '\n' && !q) { row.Add(sb.ToString()); sb.Clear(); if (row.Any(x => x.Length > 0)) rows.Add(row); row = new List<string>(); }
            else sb.Append(ch);
        }
        return rows;
    }

    public static string DiagramText(string text) => Input("図表のテキスト", "1 行が 1 項目です。行頭の Tab で下の階層になります。", text, true);

    public static string Equation(string latex)
    {
        var t = new TextBox { Text = latex ?? "", Height = 64, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas, Yu Gothic UI"), FontSize = 14, VerticalContentAlignment = VerticalAlignment.Top };
        var img = new Image { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        void Draw()
        {
            try
            {
                var m = MathLayout.Build(MathParser.Inline(t.Text), 28, Brushes.Black);
                var v = new DrawingGroup(); using (var dc = v.Open()) m.Draw(dc, new Point(0, m.Ascent));
                img.Source = new DrawingImage(v);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException) { img.Source = null; }
        }
        t.TextChanged += (_, _) => Draw(); Draw();
        t.Loaded += (_, _) => { t.Focus(); t.CaretIndex = t.Text.Length; };
        var pal = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (label, code) in new[] { ("分数", @"\frac{a}{b}"), ("√", @"\sqrt{x}"), ("ⁿ√", @"\sqrt[n]{x}"), ("x²", "x^{2}"), ("xₙ", "x_{n}"), ("Σ", @"\sum_{k=1}^{n}"), ("∫", @"\int_{a}^{b}"), ("∏", @"\prod_{k=1}^{n}"), ("lim", @"\lim_{x\to 0}"), ("行列", @"\begin{pmatrix}a&b\\c&d\end{pmatrix}"), ("場合分け", @"\begin{cases}a&x>0\\b&x\le 0\end{cases}"), ("( )", @"\left(x\right)"), ("ベクトル", @"\vec{a}"), ("‾", @"\bar{x}"), ("α", @"\alpha"), ("β", @"\beta"), ("θ", @"\theta"), ("λ", @"\lambda"), ("π", @"\pi"), ("σ", @"\sigma"), ("ω", @"\omega"), ("Δ", @"\Delta"), ("∞", @"\infty"), ("±", @"\pm"), ("×", @"\times"), ("÷", @"\div"), ("≤", @"\le"), ("≥", @"\ge"), ("≠", @"\ne"), ("≈", @"\approx"), ("∈", @"\in"), ("∂", @"\partial"), ("→", @"\to"), ("二次方程式", @"x=\frac{-b\pm\sqrt{b^{2}-4ac}}{2a}"), ("円の面積", @"A=\pi r^{2}"), ("ピタゴラス", @"a^{2}+b^{2}=c^{2}") })
            pal.Children.Add(Ui.Btn(label, () => { int i = t.SelectionStart; t.SelectedText = code + " "; t.Focus(); t.CaretIndex = i + code.Length; }, code).With(b => { b.MinWidth = 34; b.MinHeight = 28; }));
        return Form("数式", Ui.Col(new Border { Height = 130, BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = new ScrollViewer { Content = img, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } }, Ui.Text("LaTeX 形式で入力します", 11, Ui.Muted).Margin(0, 10, 0, 4), t, pal), "挿入", 560, check: () => t.Text.Trim().Length > 0) ? t.Text.Replace("\r\n", " ") : null;
    }

    public static string Symbol(string font = null)
    {
        string res = null;
        Window w = null;
        var sets = new (string Id, string Label)[] { ("←↑→↓↔↕⇐⇒⇔⇧⇨⇩↗↘↙↖➔➜➤►◄▲▼△▽▶◀", "矢印"), ("±×÷≠≈≡≤≥∞∑∏∫√∂∆∇∈∉⊂⊃∪∩∧∨¬∀∃∴∵∠⊥∥", "数学記号"), ("○●◎◇◆□■△▲▽▼☆★※〒♠♣♥♦♪♫☀☁☂☃☎☑☒✓✔✗✘✚✦✪❖", "図形と記号"), ("€£¥¢$₩₽₹฿©®™§¶†‡•…‰′″№℡㈱㊤㊥㊦", "通貨と商標"), ("ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩαβγδεζηθικλμνξοπρστυφχψω", "ギリシャ文字"), ("①②③④⑤⑥⑦⑧⑨⑩⑪⑫⑬⑭⑮⑯⑰⑱⑲⑳ⅠⅡⅢⅣⅤⅥⅦⅧⅨⅩ½⅓⅔¼¾", "数字"), ("¹²³⁴⁵⁶⁷⁸⁹⁰ⁿ₀₁₂₃₄₅₆₇₈₉℃℉㎜㎝㎞㎎㎏㏄㎡㎥Å", "単位と添字"), ("àáâãäåæçèéêëìíîïñòóôõöøùúûüýÿßÀÁÂÃÄÅÆÇÈÉÊËÌÍÎÏÑÒÓÔÕÖØÙÚÛÜÝœŒ¿¡«»", "ラテン文字") };
        var p = new WrapPanel { Width = 480 };
        void Fill(string s) { p.Children.Clear(); foreach (var c in s) p.Children.Add(Ui.Btn(new TextBlock { Text = c.ToString(), FontSize = 18 }, () => { res = c.ToString(); w.Close(); }, "U+" + ((int)c).ToString("X4", X.Inv)).With(b => { b.Width = b.Height = 34; })); }
        Fill(sets[0].Id);
        var code = new TextBox { Width = 90, Height = 26 };
        if (Ai.Active && Ai.Str("char") is { Length: > 0 } ch) return ch;
        w = Win("記号と特殊文字", Ui.Col(Ui.Row(Ui.Combo(sets, sets[0].Id, Fill, 180), Ui.Text("文字コード U+").Margin(20, 0, 4), code, Ui.Btn("挿入", () => { if (int.TryParse(code.Text.Replace("U+", ""), NumberStyles.HexNumber, X.Inv, out var v) && v is > 31 and < 0x110000 and not (>= 0xD800 and < 0xE000)) { res = char.ConvertFromUtf32(v); w.Close(); } }, null, false).Margin(6)), new ScrollViewer { Content = p, Height = 250, Margin = new Thickness(0, 12, 0, 0) }).With(c => c.Margin = new Thickness(20)));
        Modal(w);
        return res;
    }

    public static List<Part> PickSlides(Deck deck, string title, bool multi = true, string ok = "挿入")
    {
        var l = new ListBox { SelectionMode = multi ? SelectionMode.Extended : SelectionMode.Single, BorderThickness = new Thickness(0) };
        l.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(WrapPanel)));
        foreach (var s in deck.Slides)
            l.Items.Add(new ListBoxItem { Tag = s, Content = Ui.Col(new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = new Image { Width = 160, Source = Renderer.SlideBitmap(deck, s, 160) } }, Ui.Text($"{l.Items.Count + 1}. {Deck.Title(s)}", 11).With(t => { t.MaxWidth = 160; t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.HorizontalAlignment = HorizontalAlignment.Left; })) });
        return Form(title, l, ok, 780, 560, () => l.SelectedItems.Count > 0) ? deck.Slides.Where(s => l.SelectedItems.Cast<ListBoxItem>().Any(i => i.Tag == s)).ToList() : null;
    }

    public static void Properties(Deck d, Action<string, Action> run)
    {
        XNamespace dc = "http://purl.org/dc/elements/1.1/", cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties", dct = "http://purl.org/dc/terms/";
        var r = d.CoreProps;
        var f = new (XName Name, string Label)[] { (dc + "title", "タイトル"), (dc + "subject", "件名"), (dc + "creator", "作成者"), (cp + "keywords", "キーワード"), (cp + "category", "分類"), (dc + "description", "コメント") };
        var boxes = f.Select(x => new TextBox { Text = (string)r?.Element(x.Name) ?? "", Height = 26 }).ToArray();
        var p = new StackPanel();
        for (int i = 0; i < f.Length; i++) p.Children.Add(Ui.Field(f[i].Label, boxes[i]));
        int words = d.Slides.SelectMany(Editor.Bodies).Sum(b => Txt.Plain(b.Body).Count(c => !char.IsWhiteSpace(c)));
        p.Children.Add(Ui.Text($"スライド {d.Slides.Count} 枚 / 文字数 {words:N0} / 作成 {(string)r?.Element(dct + "created")} / 更新 {(string)r?.Element(dct + "modified")}", 11, Ui.Muted).Margin(0, 10));
        if (!Form("プロパティ", p, width: 480) || r == null) return;
        run("プロパティ", () => { for (int i = 0; i < f.Length; i++) { var e = r.Element(f[i].Name); if (e == null) { if (boxes[i].Text.Length == 0) continue; r.Add(e = new XElement(f[i].Name)); } if (e.Value != boxes[i].Text) e.Value = boxes[i].Text; } });
    }
}

/// <summary>Monitors in device independent pixels of the primary scale.</summary>
static class Screens
{
    public struct Info { public double X, Y, Width, Height; public bool Primary; public System.Drawing.Rectangle Px; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct MI { public int Size; public RECT Mon, Work; public int Flags; }
    delegate bool Proc(IntPtr m, IntPtr dc, ref RECT r, IntPtr p);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, Proc p, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MI i);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);

    public static List<Info> All()
    {
        var l = new List<Info>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr _, ref RECT _, IntPtr _) =>
        {
            var i = new MI { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MI)) };
            if (GetMonitorInfo(m, ref i)) l.Add(new Info { X = i.Mon.L, Y = i.Mon.T, Width = i.Mon.R - i.Mon.L, Height = i.Mon.B - i.Mon.T, Primary = (i.Flags & 1) != 0, Px = System.Drawing.Rectangle.FromLTRB(i.Mon.L, i.Mon.T, i.Mon.R, i.Mon.B) });
            return true;
        }, IntPtr.Zero);
        return l;
    }

    /// <summary>Covers a monitor completely, independent of its scaling.</summary>
    public static void Cover(Window w, Info s)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
        SetWindowPos(h, IntPtr.Zero, s.Px.X, s.Px.Y, s.Px.Width, s.Px.Height, 0x0004 | 0x0010);
    }
}
