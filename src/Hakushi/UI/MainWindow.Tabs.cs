using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Hakushi;

sealed partial class MainWindow
{
    Func<bool> sel, text, slide;

    void Tabs()
    {
        sel = () => E.Sel.Count > 0; text = () => E.HasText; slide = () => E.Deck != null && !E.IsMasterView;

        ribbon.Add("home", "文字と段落", Home); ribbon.Add("insert", "足す", InsertTab); ribbon.Add("draw", "描く", DrawTab); ribbon.Add("design", "デザイン", Design); ribbon.Add("trans", "切り替え", TransitionTab); ribbon.Add("anim", "動き", AnimationTab);
        ribbon.Add("show", "発表", ShowTab); ribbon.Add("review", "見直す", Review); ribbon.Add("view", "表示", ViewTab); ribbon.Add("master", "ひな形", MasterTab, () => E.IsMasterView);
        ribbon.Add("shape", "図形", ShapeTab, () => E.Sel.Any(s => Shp.Kind(s) is "sp" or "cxnSp" or "grpSp")); ribbon.Add("picture", "画像", PictureTab, () => E.Sel.Any(Shp.IsPicture)); ribbon.Add("table", "表", TableTab, () => E.Tbl != null);
        ribbon.Add("chart", "グラフ", ChartTab, () => E.One != null && Shp.ChartRel(E.One) != null); ribbon.Add("diagram", "図表", DiagramTab, () => E.One != null && (Diagram.Source(E.One) != null || IsSmartArt(E.One))); ribbon.Add("media", "音と動画", MediaTab, () => E.One != null && Shp.Media(E.One) != null);
        ribbon.Order(Chapters.Select(c => c.Tab).ToArray());
    }

    // ---- shared pieces ------------------------------------------------------------------------------------------

    /// <summary>A scrolling popup of buttons in named groups.</summary>
    static Popup Gallery(UIElement at, int cols, double cell, IEnumerable<(string Group, string Label, Func<UIElement> Face, Action Run)> items, bool names = true, params (string Label, Action Run)[] foot)
    {
        var p = new StackPanel(); Popup pop = null;
        foreach (var g in items.GroupBy(i => i.Group))
        {
            if (!string.IsNullOrEmpty(g.Key)) p.Children.Add(Ui.Text(g.Key, 11, Ui.Muted).Margin(4, p.Children.Count > 0 ? 8 : 0, 0, 4));
            var u = new WrapPanel { Width = cols * cell };
            foreach (var i in g)
            {
                var face = i.Face();
                var b = Ui.Btn(names ? Ui.Col(face, Ui.Text(i.Label, 10.5).With(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 4, 0, 0); t.TextWrapping = TextWrapping.Wrap; t.HorizontalAlignment = HorizontalAlignment.Center; })) : face, () => { pop.IsOpen = false; i.Run(); }, i.Label);
                b.Width = cell; if (!names) b.Height = cell; b.Padding = new Thickness(3); b.VerticalContentAlignment = names ? VerticalAlignment.Top : VerticalAlignment.Center;
                System.Windows.Automation.AutomationProperties.SetName(b, i.Label);
                u.Children.Add(b);
            }
            p.Children.Add(u);
        }
        var all = Ui.Col(new ScrollViewer { Content = p, MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        foreach (var (l, r) in foot) all.Children.Add(Ui.Btn(l, () => { pop.IsOpen = false; r(); }).With(b => b.HorizontalContentAlignment = HorizontalAlignment.Left));
        return pop = Ui.Pop(at, all);
    }

    static UIElement ShapeFace(ShapeDef d, double size = 20)
    {
        double w = size, h = d.Group == "線" ? size : size * (d.Id.IndexOf("rect", StringComparison.OrdinalIgnoreCase) >= 0 ? .72 : .92);
        try
        {
            var g = ShapeGeo.Build(Shp.Frag($"<p:spPr><a:prstGeom prst=\"{d.Id}\"><a:avLst/></a:prstGeom></p:spPr>"), w, h);
            var c = new Canvas { Width = w, Height = h };
            foreach (var x in g.Paths) c.Children.Add(new System.Windows.Shapes.Path { Data = x.Geo, Stroke = Ui.Ink, StrokeThickness = .9, Fill = x.Fill == PathFill.None || d.Group == "線" ? null : new SolidColorBrush(Color.FromRgb(0xEE, 0xF2, 0xFC)) });
            return c;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { Log.Write(ex); return Ui.Text(d.Label, 9); }
    }

    static readonly (string Tool, string Label, string Geo)[] Lines = { ("line:line", "直線", "M2,16 L18,2"), ("line:line:triangle", "矢印", "M2,16 L17,3 M11,3 H17 V9"), ("line:line:triangle:triangle", "両矢印", "M3,15 L17,3 M11,3 H17 V9 M3,9 V15 H9"), ("line:bentConnector3", "コネクタ: カギ線", "M2,3 H10 V16 H18"), ("line:bentConnector3:triangle", "コネクタ: カギ線矢印", "M2,3 H10 V16 H18 M14,12 L18,16 14,20"), ("line:curvedConnector3", "コネクタ: 曲線", "M2,3 C14,3 6,16 18,16"), ("line:curvedConnector3:triangle", "コネクタ: 曲線矢印", "M2,3 C14,3 6,16 18,16 M14,12 L18,16 14,20"), ("curve", "曲線", "M2,14 C6,0 12,20 18,4"), ("poly", "フリーフォーム: 図形", "M2,16 L6,3 13,9 18,4"), ("scribble", "フリーフォーム: フリーハンド", "M2,10 C5,2 7,18 10,10 C13,2 15,18 18,8") };

    void Shapes(UIElement at, Action<string> change = null)
    {
        var l = new List<(string, string, Func<UIElement>, Action)>();
        var recent = Settings.Get("shapes").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        void Pick(string id) { if (change != null) { change(id); return; } Settings.Set("shapes", string.Join(",", new[] { id }.Concat(recent.Where(r => r != id)).Take(14))); view.Tool = "shape:" + id; }
        var defs = Presets.All.Where(d => d.Label != null && d.Group != "線" && !d.Id.Contains("Connector")).ToList();
        if (change == null)
        {
            foreach (var r in recent) if (Presets.Get(r) is ShapeDef d) l.Add(("最近使用した図形", d.Label, () => ShapeFace(d), () => Pick(r)));
            foreach (var (t, n, g) in Lines) l.Add(("線", n, () => new System.Windows.Shapes.Path { Data = Geometry.Parse(g), Stroke = Ui.Ink, Width = 20, Height = 20 }, () => view.Tool = t));
        }
        foreach (var d in defs) l.Add((d.Group, d.Label, () => ShapeFace(d), () => Pick(d.Id)));
        Gallery(at, 12, 31, l, false);
    }

    void Layouts(UIElement at, Action<Part> pick, bool extra)
    {
        var l = new List<(string, string, Func<UIElement>, Action)>();
        foreach (var m in E.Deck.Masters) foreach (var y in E.Deck.LayoutsOf(m)) l.Add((E.Deck.Pkg.TargetOfType(m, "theme")?.Root.Str("name") ?? "", Deck.LayoutName(y), () => new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = new Host(new Renderer(E.Deck, y, new RenderOptions { Edit = true }).Slide(), E.Deck.Size, 112) }, () => pick(y)));
        if (extra) Gallery(at, 3, 128, l, true, ("選択したスライドの複製", E.DuplicateSlides), ("アウトラインからスライド…", FromOutline), ("スライドの再利用…", Reuse)); else Gallery(at, 3, 128, l);
    }

    void FromOutline() { if (Dialogs.OpenFile("アウトライン|*.txt;*.md;*.docx") is string f) { var t = f.EndsWith(".docx", StringComparison.OrdinalIgnoreCase) ? DocxOutline(f) : File.ReadAllText(f); E.FromOutline(t); } }

    /// <summary>Headings of a .docx file as tabbed lines.</summary>
    internal static string DocxOutline(string f)
    {
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        using var z = System.IO.Compression.ZipFile.OpenRead(f);
        using var s = (z.GetEntry("word/document.xml") ?? throw new InvalidDataException("文書 (.docx) を読み取れませんでした。")).Open();
        var b = new StringBuilder();
        using var xr = System.Xml.XmlReader.Create(s, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null });
        foreach (var p in XDocument.Load(xr).Descendants(w + "p"))
        {
            var t = string.Concat(p.Descendants(w + "t").Select(x => x.Value)).Trim();
            if (t.Length == 0) continue;
            var st = (string)p.Element(w + "pPr")?.Element(w + "pStyle")?.Attribute(w + "val") ?? "";
            var digit = st.Reverse().FirstOrDefault(char.IsDigit);
            int lv = st.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) || st.Length == 1 && char.IsDigit(st[0]) ? digit - '1' : st == "Title" ? 0 : 1;
            b.Append('\t', Math.Max(0, Math.Min(5, lv))).Append(t).Append('\n');
        }
        return b.ToString();
    }

    void Reuse()
    {
        if (Dialogs.OpenFile(Dialogs.DeckFilter) is not string f) return;
        var d = Deck.Open(f);
        if (Dialogs.PickSlides(d, "スライドの再利用") is List<Part> l) E.ImportSlides(d, l, Dialogs.Ask("スライドの再利用", "元のデザインを保持しますか?", "貼り付け先に合わせる", "元の書式を保持") == 1);
    }

    void PasteSpecial()
    {
        string how = "keep";
        if (Dialogs.Form("形式を選択して貼り付け", Ui.Field("形式", Ui.Combo(new[] { ("", "貼り付け先のテーマを使用"), ("keep", "元の書式を保持"), ("picture", "図"), ("text", "テキストのみ") }, how, v => how = v, 220)), "貼り付け")) E.Paste(how);
    }

    // ---- home --------------------------------------------------------------------------------------------------------

    static string[] fonts;
    static string[] FontNames()
    {
        if (fonts != null) return fonts;
        var ja = System.Windows.Markup.XmlLanguage.GetLanguage("ja-jp");
        return fonts = System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.FamilyNames.TryGetValue(ja, out var n) ? n : f.Source).Distinct().OrderBy(n => n[0] < 128 ? 1 : 0).ThenBy(n => n, StringComparer.CurrentCulture).ToArray();
    }

    ComboBox FontBox(double w, Action<string> set, Func<string> get)
    {
        var c = new ComboBox { IsEditable = true, Width = w, Height = 25, MaxDropDownHeight = 420, IsTextSearchEnabled = true };
        c.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
        System.Windows.Automation.AutomationProperties.SetName(c, "フォント"); c.ToolTip = "フォント";
        c.DropDownOpened += (_, _) => { if (c.Items.Count == 0) { var t = c.Text; c.Items.Add("+mj-lt"); c.Items[0] = new ComboBoxItem { Content = "見出しのフォント (テーマ)", Tag = "+mj-lt" }; c.Items.Add(new ComboBoxItem { Content = "本文のフォント (テーマ)", Tag = "+mn-lt" }); foreach (var f in FontNames()) c.Items.Add(new ComboBoxItem { Content = f, Tag = f, FontFamily = new FontFamily(f), FontSize = 13 }); c.Text = t; } };
        bool set1 = false;
        c.DropDownClosed += (_, _) => { if (c.SelectedItem is ComboBoxItem i && !set1) { set1 = true; Ui.Guard(() => set((string)i.Tag)); c.SelectedItem = null; set1 = false; view.TakeFocus(); Later(); } };
        c.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && !c.IsDropDownOpen && c.Text.Trim().Length > 0) { var t = c.Text.Trim(); e.Handled = true; Ui.Guard(() => set(t)); view.TakeFocus(); } else if (e.Key == Key.Escape) { view.TakeFocus(); Later(); } };
        ribbon.OnSync(() => { if (!c.IsKeyboardFocusWithin && !c.IsDropDownOpen) c.Text = get() ?? ""; });
        return c;
    }

    RunProps run; ParaProps para; BodyProps bodyProps;
    void ReadText() { run = null; para = null; bodyProps = null; if (E.HasText) E.Current(out run, out para, out bodyProps); }

    void Home(Ribbon.Tab t)
    {
        ribbon.OnSync(ReadText);
        ribbon.Group("クリップボード");
        ButtonBase pb = null; pb = ribbon.Big("paste", "貼り付け", () => E.Paste(), "Ctrl+V");
        pb.ContextMenu = Ui.Menu(Ui.Item("貼り付け先のテーマを使用", () => E.Paste()), Ui.Item("元の書式を保持", () => E.Paste("keep")), Ui.Item("図", () => E.Paste("picture")), Ui.Item("テキストのみ", () => E.Paste("text")));
        ribbon.Stack(ribbon.Small("cut", "切り取り", () => E.Copy(true), true, "Ctrl+X", sel), ribbon.Small("copy", "コピー", () => E.Copy(), true, "Ctrl+C", sel), ribbon.Small("painter", "書式のコピー", () => { E.PickFormat(); view.Tool = "painter"; }, true, "Ctrl+Shift+C", sel, () => view.Tool == "painter"));
        ribbon.Group("スライド");
        ribbon.DropUi("slide+", "新しい スライド", at => Layouts(at, E.NewSlide, true), slide);
        ribbon.Stack(ribbon.SmallUi("layout", "レイアウト", at => Layouts(at, E.SetLayout, false), true, slide), ribbon.Small("reset", "リセット", E.ResetSlides, true, null, slide), ribbon.SmallDrop("section", "セクション", SectionItems, true, slide));
        ribbon.Group("フォント");
        var font = FontBox(150, E.Font, () => run == null ? "" : FontLabel(run));
        var size = new ComboBox { IsEditable = true, Width = 58, Height = 25, Margin = new Thickness(3, 0, 3, 0), ToolTip = "フォント サイズ", IsTextSearchEnabled = false };
        System.Windows.Automation.AutomationProperties.SetName(size, "フォント サイズ");
        foreach (var s in new[] { 8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 40, 44, 48, 54, 60, 66, 72, 80, 88, 96 }) size.Items.Add(s.ToString(X.Inv));
        bool own = false;
        void SetSize(string v) { if (double.TryParse(v.Normalize(NormalizationForm.FormKC), NumberStyles.Float, X.Inv, out var n)) Ui.Guard(() => E.FontSize(n)); view.TakeFocus(); }
        size.SelectionChanged += (_, _) => { if (!own && size.SelectedItem is string s) { own = true; SetSize(s); own = false; } };
        size.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SetSize(size.Text); } };
        ribbon.OnSync(() => { if (size.IsKeyboardFocusWithin) return; own = true; size.SelectedItem = null; size.Text = run == null ? "" : run.Size.ToString("0.#", X.Inv); own = false; });
        ButtonBase B(string icon, string label, Action a, string keys = null, Func<bool> on = null) => ribbon.Small(icon, label, a, false, keys, text, on).With(x => { x.Width = 27; x.Height = 25; x.HorizontalContentAlignment = HorizontalAlignment.Center; });
        ribbon.Stack(Ribbon.Line(font, size, B("font+", "フォント サイズの拡大", () => E.Grow(1), "Ctrl+Shift+>"), B("font-", "フォント サイズの縮小", () => E.Grow(-1), "Ctrl+Shift+<"), B("clear", "書式のクリア", E.ClearFormat, "Ctrl+Space"), ribbon.SmallDrop("case", "文字種の変換", () => new (string, string)[] { ("sentence", "文の先頭文字を大文字にする"), ("lower", "すべて小文字にする"), ("upper", "すべて大文字にする"), ("title", "各単語の先頭文字を大文字にする"), ("toggle", "大文字と小文字を入れ替える"), ("narrow", "半角"), ("wide", "全角") }.Select(c => (object)Ui.Item(c.Item2, () => E.Case(c.Item1))).ToArray(), false, text)),
            Ribbon.Line(B("bold", "太字", E.Bold, "Ctrl+B", () => run?.Bold == true), B("italic", "斜体", E.Italic, "Ctrl+I", () => run?.Italic == true), B("underline", "下線", () => E.Underline(), "Ctrl+U", () => run != null && run.Underline != "none"), B("strike", "取り消し線", () => E.Strike(), null, () => run != null && run.Strike != "noStrike"), B("effects", "文字の影", E.Shadow), B("sup", "上付き", () => E.Baseline(30), "Ctrl+Shift++", () => run?.Baseline > 0),
                ribbon.SmallUi("highlight", "蛍光ペンの色", at => ColorMenu.Open(at, E, E.Highlight, "色なし"), false, text), ribbon.SmallUi("fontcolor", "フォントの色", at => ColorMenu.Open(at, E, c => E.TextFill(c == null ? null : new XElement(N.A + "solidFill", c)), "自動"), false, text), ribbon.Small("more", "フォントの詳細設定", FontDialog, false, "Ctrl+T", text)));
        ribbon.Group("段落");
        ribbon.Stack(Ribbon.Line(ribbon.SmallUi("bullets", "箇条書き", BulletGallery, false, text), ribbon.SmallUi("numbers", "段落番号", NumberGallery, false, text), B("indent-", "レベルを上げる", () => E.Level(-1), "Alt+Shift+←"), B("indent+", "レベルを下げる", () => E.Level(1), "Alt+Shift+→"), ribbon.SmallDrop("spacing", "行間", () => new[] { 1, 1.2, 1.5, 2, 2.5, 3 }.Select(v => (object)Ui.Item(v.ToString("0.0", X.Inv), () => E.LineSpacing(v), null, null, true, para != null && Math.Abs(para.LnPct - v) < .01)).Concat(new object[] { new Separator(), Ui.Item("行間のオプション…", ParagraphDialog) }).ToArray(), false, text)),
            Ribbon.Line(B("left", "左揃え", () => E.Align2("l"), "Ctrl+L", () => para?.Align == "l"), B("center", "中央揃え", () => E.Align2("ctr"), "Ctrl+E", () => para?.Align == "ctr"), B("right", "右揃え", () => E.Align2("r"), "Ctrl+R", () => para?.Align == "r"), B("just", "両端揃え", () => E.Align2("just"), "Ctrl+J", () => para?.Align == "just"), B("dist", "均等割り付け", () => E.Align2("dist"), null, () => para?.Align == "dist"), B("more", "段落の詳細設定", ParagraphDialog)));
        ribbon.Stack(ribbon.SmallDrop("textdir", "文字列の方向", () => new object[] { Ui.Item("横書き", () => E.Direction("horz")), Ui.Item("縦書き", () => E.Direction("eaVert")), Ui.Item("右へ 90 度回転", () => E.Direction("vert")), Ui.Item("左へ 90 度回転", () => E.Direction("vert270")), Ui.Item("縦書き (半角文字含む)", () => E.Direction("wordArtVert")) }, true, text),
            ribbon.SmallDrop("vmid", "文字の配置", () => new object[] { Ui.Item("上揃え", () => E.Anchor("t"), "vtop"), Ui.Item("上下中央揃え", () => E.Anchor("ctr"), "vmid"), Ui.Item("下揃え", () => E.Anchor("b"), "vbot") }, true, text),
            ribbon.SmallDrop("columns", "段組み", () => new object[] { Ui.Item("1 段", () => E.Columns(1)), Ui.Item("2 段", () => E.Columns(2)), Ui.Item("3 段", () => E.Columns(3)), Ui.Item("図表に変換", ToDiagram, "diagram", null, E.One != null && Shp.Kind(E.One) == "sp") }, true, text));
        ribbon.Group("図形描画");
        ribbon.DropUi("shapes", "図形", at => Shapes(at)); ribbon.DropDown("arrange", "配置", ArrangeItems, sel); ribbon.DropUi("wand", "クイック スタイル", Styles, sel);
        ribbon.Stack(ribbon.SmallUi("fill", "塗りつぶし", FillMenu, true, sel), ribbon.SmallUi("outline", "枠線", LineMenu, true, sel), ribbon.SmallDrop("effects", "効果", EffectItems, true, sel));
        ribbon.Group("編集");
        ribbon.Stack(ribbon.Small("search", "検索と置換", () => Pane("find", true), true, "Ctrl+F"), ribbon.Small("replace", "フォントの置換", ReplaceFonts), ribbon.SmallDrop("select", "選択", () => new object[] { Ui.Item("すべて選択", E.SelectAll, null, "Ctrl+A"), Ui.Item("オブジェクトの選択と表示", () => Pane("selection", true), null, "Alt+F10") }));
    }

    string FontLabel(RunProps r) { var n = r.Ea is { Length: > 0 } ea && !ea.StartsWith("+", StringComparison.Ordinal) && (r.Latin == null || r.Latin.StartsWith("+", StringComparison.Ordinal)) ? ea : r.Latin; return n?.StartsWith("+", StringComparison.Ordinal) == true ? E.Ctx.ThemeFont(n) + (n.StartsWith("+mj", StringComparison.Ordinal) ? " (見出し)" : " (本文)") : n; }

    object[] SectionItems()
    {
        var secs = E.Deck.Sections; var id = E.Deck.SlideId(E.Part); var s = secs.FirstOrDefault(x => x.SlideIds.Contains(id));
        void Set(string n, Action<List<Section>> a) => E.Do(n, () => { var l = E.Deck.Sections; a(l); E.Deck.SetSections(l); });
        return new object[] { Ui.Item("セクションの追加…", () => { if (Dialogs.Input("セクションの追加", "セクション名", "セクション " + (secs.Count + 1)) is { Length: > 0 } n) E.Do("セクションの追加", () => E.Deck.AddSection(E.Part, n)); }),
            Ui.Item("セクション名の変更…", () => { if (Dialogs.Input("セクション名の変更", "セクション名", s.Name) is { Length: > 0 } n) Set("セクション名の変更", l => l.First(x => x.Id == s.Id).Name = n); }, null, null, s != null),
            Ui.Item("セクションの削除", () => Set("セクションの削除", l => { int i = l.FindIndex(x => x.Id == s.Id); if (i > 0) l[i - 1].SlideIds.AddRange(l[i].SlideIds); else if (l.Count > 1) l[1].SlideIds.InsertRange(0, l[0].SlideIds); l.RemoveAt(i); }), null, null, s != null),
            Ui.Item("セクションとスライドの削除", () => E.Do("セクションとスライドの削除", () => { var parts = s.SlideIds.Select(E.Deck.SlideById).Where(p => p != null).ToList(); E.Sel.Clear(); foreach (var p in parts) E.Deck.DeleteSlide(p); var l = E.Deck.Sections; l.RemoveAll(x => x.Id == s.Id); E.Deck.SetSections(l); }), null, null, s != null && s.SlideIds.Count < E.Slides.Count),
            Ui.Item("セクションを上へ移動", () => MoveSection(s, -1), null, null, s != null && secs.FindIndex(x => x.Id == s.Id) > 0), Ui.Item("セクションを下へ移動", () => MoveSection(s, 1), null, null, s != null && secs.FindIndex(x => x.Id == s.Id) < secs.Count - 1),
            Ui.Item("すべてのセクションの削除", () => Set("すべてのセクションの削除", l => l.Clear()), null, null, secs.Count > 0), new Separator(), Ui.Item("すべて折りたたみ", () => { thumbs.Collapse(true); sorter.Collapse(true); }), Ui.Item("すべて展開", () => { thumbs.Collapse(false); sorter.Collapse(false); }) };
    }

    void MoveSection(Section s, int d) => E.Do("セクションの移動", () =>
    {
        var l = E.Deck.Sections; int i = l.FindIndex(x => x.Id == s.Id);
        var x = l[i]; l.RemoveAt(i); l.Insert(i + d, x);
        int at = 0; foreach (var id in l.SelectMany(q => q.SlideIds).ToList()) if (E.Deck.SlideById(id) is Part p) E.Deck.MoveSlide(p, at++);
        E.Deck.SetSections(l);
    });

    void BulletGallery(UIElement at)
    {
        var l = new List<(string, string, Func<UIElement>, Action)> { ("", "なし", () => Ui.Text("なし", 12), () => E.Bullets(new XElement(N.A + "buNone"))) };
        foreach (var c in new[] { "•", "○", "■", "□", "◆", "◇", "▶", "➢", "✓", "★", "※", "–" }) l.Add(("", c, () => Ui.Text(c + " ―\n" + c + " ―", 13), () => E.Bullets(Editor.BuChar(c), "Arial")));
        Gallery(at, 5, 58, l, false, ("図を行頭文字にする…", () => { if (Dialogs.OpenFile(Dialogs.ImageFilter) is string f) E.PictureBullet(File.ReadAllBytes(f), System.IO.Path.GetExtension(f)); }), ("記号を選択…", () => { if (Dialogs.Symbol() is string s) E.Bullets(Editor.BuChar(s)); }), ("サイズと色…", BulletDialog));
    }

    void NumberGallery(UIElement at)
    {
        var l = new List<(string, string, Func<UIElement>, Action)> { ("", "なし", () => Ui.Text("なし", 12), () => E.Bullets(new XElement(N.A + "buNone"))) };
        foreach (var (id, s) in new[] { ("arabicPeriod", "1.\n2."), ("arabicParenR", "1)\n2)"), ("romanUcPeriod", "I.\nII."), ("alphaUcPeriod", "A.\nB."), ("alphaLcParenR", "a)\nb)"), ("alphaLcPeriod", "a.\nb."), ("romanLcPeriod", "i.\nii."), ("circleNumDbPlain", "①\n②"), ("ea1JpnKorPeriod", "一.\n二.") }) l.Add(("", s.Replace("\n", " "), () => Ui.Text(s, 13), () => E.Bullets(Editor.BuNum(id))));
        Gallery(at, 5, 58, l, false, ("開始番号…", () => { if (Dialogs.Input("段落番号", "開始番号", "1") is string s && int.TryParse(s, out var n)) E.Bullets(Editor.BuNum(para?.AutoType ?? "arabicPeriod", n)); }), ("サイズと色…", BulletDialog));
    }

    void BulletDialog()
    {
        double pct = (para?.BuPct ?? 1) * 100; string clr = null;
        if (!Dialogs.Form("行頭文字", Ui.Col(Ui.Field("サイズ", new NumBox(pct, 25, 400, 5, "%", v => pct = v)), Ui.Field("色", Ui.Btn("色を選択…", () => clr = ColorMenu.Custom("2B5FD9"), null, false))))) return;
        E.Para("行頭文字", p => { p.Element(N.A + "buSzPct")?.Remove(); p.Element(N.A + "buSzPts")?.Remove(); p.Element(N.A + "buSzTx")?.Remove(); X.InsertOrdered(p, new XElement(N.A + "buSzPct", new XAttribute("val", (int)(pct * 1000))), X.PPrOrder); if (clr != null) { p.Element(N.A + "buClr")?.Remove(); p.Element(N.A + "buClrTx")?.Remove(); X.InsertOrdered(p, new XElement(N.A + "buClr", new XElement(N.A + "srgbClr", new XAttribute("val", clr))), X.PPrOrder); } });
    }

    void FontDialog()
    {
        ReadText(); if (run == null) return;
        string u = run.Underline, st = run.Strike, cap = run.Cap; double spc = run.Spacing, bas = run.Baseline * 100;
        if (!Dialogs.Form("フォント", Ui.Col(Ui.Field("下線", Ui.Combo(new[] { ("none", "なし"), ("sng", "一重線"), ("dbl", "二重線"), ("heavy", "太線"), ("dotted", "点線"), ("dash", "破線"), ("dotDash", "一点鎖線"), ("wavy", "波線") }, u, v => u = v)), Ui.Field("取り消し線", Ui.Combo(new[] { ("noStrike", "なし"), ("sngStrike", "一重"), ("dblStrike", "二重") }, st, v => st = v)), Ui.Field("大文字", Ui.Combo(new[] { ("none", "なし"), ("all", "すべて大文字"), ("small", "小型英大文字") }, cap, v => cap = v)), Ui.Field("文字の間隔", new NumBox(spc, -100, 100, .5, "pt", v => spc = v)), Ui.Field("相対位置", new NumBox(bas, -100, 100, 5, "%", v => bas = v))))) return;
        E.Char("フォント", e => e.Set("u", u).Set("strike", st).Set("cap", cap).Set("spc", X.S((long)(spc * 100))).Set("baseline", X.S((long)(bas * 1000))));
    }

    void ClearTimes(IEnumerable<Part> slides) => E.Do("タイミングのクリア", () => { foreach (var s in slides.ToList()) { var i = Transitions.Read(s.Root); i.After = null; Transitions.Write(s.Root, i); } });

    void ClearNarration(IEnumerable<Part> slides) => E.Do("ナレーションのクリア", () =>
    {
        E.Sel.Clear();
        foreach (var s in slides.ToList())
            foreach (var x in Shp.Children(Shp.Tree(s)).Where(q => Shp.Name(q) == "ナレーション").ToList()) { int id = Shp.Id(x); x.Remove(); var l = Anims.Read(s.Root); l.RemoveAll(f => f.Shape == id); Anims.Write(s.Root, l); }
    });

    void ZoomDialog()
    {
        double z = Math.Round(view.Zoom * 100);
        if (Dialogs.Form("ズーム", Ui.Field("倍率", new NumBox(z, 10, 400, 10, "%", v => z = v)))) view.SetZoom(z / 100);
    }

    void GridDialog()
    {
        double cm = Math.Round(SlideView.GridStep * 2.54 / 96, 2);
        bool snap = view.SnapGrid, show = view.ShowGrid, guides = view.ShowGuides, smart = view.Smart;
        if (!Dialogs.Form("グリッドとガイド", Ui.Col(Ui.Check("描画オブジェクトをグリッドに合わせる", snap, v => snap = v), Ui.Field("間隔", new NumBox(cm, .05, 5, .05, "cm", v => cm = v)), Ui.Check("グリッドを表示", show, v => show = v), Ui.Check("ガイドを表示", guides, v => guides = v), Ui.Check("図形の整列時にスマート ガイドを表示", smart, v => smart = v)))) return;
        SlideView.GridStep = cm * 96 / 2.54; Settings.Set("gridcm", cm.ToString(X.Inv));
        if (snap != view.SnapGrid) Flag("snapgrid");
        if (show != view.ShowGrid) Flag("grid");
        if (guides != view.ShowGuides) Flag("guides");
        if (smart != view.Smart) Flag("smart");
        view.InvalidateVisual();
    }

    void ParagraphDialog()
    {
        ReadText(); if (para == null) return;
        double l = para.MarL / 96 * 2.54, f = para.Indent / 96 * 2.54, b = para.BefPts, a = para.AftPts, ln = para.LnPts > 0 ? para.LnPts : para.LnPct; bool pts = para.LnPts > 0;
        string al = para.Align, tabs = string.Join(", ", (para.Tabs ?? new()).Select(t => (t.Key / 96 * 2.54).ToString("0.##", X.Inv)));
        var tb = new TextBox { Text = tabs, Height = 26 };
        if (!Dialogs.Form("段落", Ui.Col(Ui.Field("配置", Ui.Combo(new[] { ("l", "左揃え"), ("ctr", "中央揃え"), ("r", "右揃え"), ("just", "両端揃え"), ("dist", "均等割り付け") }, al, v => al = v)), Ui.Field("左インデント", new NumBox(l, 0, 50, .25, "cm", v => l = v)), Ui.Field("最初の行", new NumBox(f, -50, 50, .25, "cm", v => f = v)), Ui.Field("段落前", new NumBox(b, 0, 1000, 6, "pt", v => b = v)), Ui.Field("段落後", new NumBox(a, 0, 1000, 6, "pt", v => a = v)), Ui.Field("行間", Ui.Row(new NumBox(ln, .1, 1500, .1, "", v => ln = v), Ui.Combo(new[] { ("x", "倍数"), ("p", "固定値 (pt)") }, pts ? "p" : "x", v => pts = v == "p", 110).Margin(8))), Ui.Field("タブ位置 (cm)", tb)))) return;
        E.Para("段落", p =>
        {
            p.Set("algn", al).Set("marL", X.S(X.ToEmu(l / 2.54 * 96))).Set("indent", X.S(X.ToEmu(f / 2.54 * 96)));
            foreach (var n in new[] { "lnSpc", "spcBef", "spcAft", "tabLst" }) p.Element(N.A + n)?.Remove();
            X.InsertOrdered(p, Shp.Frag(pts ? $"<a:lnSpc><a:spcPts val=\"{(int)(ln * 100)}\"/></a:lnSpc>" : $"<a:lnSpc><a:spcPct val=\"{(int)(ln * 1e5)}\"/></a:lnSpc>"), X.PPrOrder);
            X.InsertOrdered(p, Shp.Frag($"<a:spcBef><a:spcPts val=\"{(int)(b * 100)}\"/></a:spcBef>"), X.PPrOrder); X.InsertOrdered(p, Shp.Frag($"<a:spcAft><a:spcPts val=\"{(int)(a * 100)}\"/></a:spcAft>"), X.PPrOrder);
            var ts = tb.Text.Split(new[] { ',', ' ', '、' }, StringSplitOptions.RemoveEmptyEntries).Select(s => double.TryParse(s, NumberStyles.Float, X.Inv, out var v) ? v : 0).Where(v => v > 0).OrderBy(v => v).ToList();
            if (ts.Count > 0) X.InsertOrdered(p, new XElement(N.A + "tabLst", ts.Select(v => new XElement(N.A + "tab", new XAttribute("pos", X.ToEmu(v / 2.54 * 96)), new XAttribute("algn", "l")))), X.PPrOrder);
        });
    }

    void ToDiagram()
    {
        var b = Shp.TxBody(E.One); if (b == null) return;
        var t = string.Join("\n", b.Elements(N.A + "p").Where(p => Txt.ParaText(p).Length > 0).Select(p => new string('\t', p.Element(N.A + "pPr").Int("lvl")) + Txt.ParaText(p)));
        if (t.Length == 0) return;
        var old = E.One; var box = Shp.GetBox(old, E.Ctx);
        E.EndText();
        E.Do("図表に変換", () => { var g = Diagram.Build("listBlock", t, box); old.ReplaceWith(g); Shp.Renumber(new[] { g }, Shp.NextId(E.Tree)); E.Sel.Clear(); E.Sel.Add(g); });
    }

    void ReplaceFonts()
    {
        var used = E.UsedFonts().ToArray(); if (used.Length == 0) return;
        string from = used[0], to = FontNames().FirstOrDefault();
        if (Dialogs.Form("フォントの置換", Ui.Col(Ui.Field("置換前", Ui.Combo(used, from, v => from = v, 220)), Ui.Field("置換後", Ui.Combo(FontNames(), to, v => to = v, 220))), "置換")) E.ReplaceFont(from, to);
    }

    // ---- insert -----------------------------------------------------------------------------------------------------------

    void InsertTab(Ribbon.Tab t)
    {
        ribbon.Group("スライド"); ribbon.DropUi("slide+", "新しい スライド", at => Layouts(at, E.NewSlide, true), slide);
        ribbon.Group("表"); ribbon.DropUi("table", "表", TablePicker);
        ribbon.Group("画像");
        ribbon.Big("picture", "画像", InsertPictures);
        ribbon.Stack(ribbon.Small("camera", "スクリーンショット", Screenshot), ribbon.Small("picture", "フォト アルバム", Album), ribbon.Small("link", "オンライン画像", OnlinePicture));
        ribbon.Group("図");
        ribbon.DropUi("shapes", "図形", at => Shapes(at)); ribbon.DropUi("star", "アイコン", Icons); ribbon.DropUi("diagram", "図表", DiagramPicker); ribbon.DropUi("chart", "グラフ", ChartPicker);
        ribbon.Group("リンク");
        ribbon.DropDown("zoom", "ズーム", () => new object[] { Ui.Item("サマリー ズーム…", () => Zoom("summary")), Ui.Item("セクション ズーム", () => Zoom("section"), null, null, E.Deck.Sections.Count > 0), Ui.Item("スライド ズーム…", () => Zoom("slide")) }, slide);
        ribbon.Stack(ribbon.Small("link", "リンク", () => Dialogs.Link(E, false), true, "Ctrl+K", sel), ribbon.Small("play", "動作 (マウスの通過)", () => Dialogs.Link(E, true), true, null, sel), ribbon.Small("comment", "コメント", () => AddComment(null), true, "Ctrl+Alt+M", slide));
        ribbon.Group("テキスト");
        ribbon.DropDown("textbox", "テキスト ボックス", () => new object[] { Ui.Item("横書き", () => view.Tool = "textbox", "textbox"), Ui.Item("縦書き", () => view.Tool = "textboxv", "textboxv") });
        ribbon.DropUi("wordart", "飾り文字", WordArt);
        ribbon.Stack(ribbon.Small("header", "ヘッダーとフッター", () => Dialogs.HeaderFooter(E), true, null, slide), ribbon.SmallDrop("calendar", "日付と時刻", () => Txt.DateFormats.Select(f => (object)Ui.Item(DateTime.Now.ToString(f.Value, CultureInfo.CurrentCulture), () => NeedText(() => E.InsertField(f.Key, DateTime.Now.ToString(f.Value, CultureInfo.CurrentCulture))))).ToArray()), ribbon.Small("number", "スライド番号", () => NeedText(() => E.InsertField("slidenum", (E.Index + 1).ToString(X.Inv)))));
        ribbon.Group("記号と特殊文字"); ribbon.Big("equation", "数式", InsertEquation, "Alt+="); ribbon.Big("symbol", "記号", () => { if (Dialogs.Symbol() is string s) NeedText(() => { E.Type(E.Start, E.Len, s, false); view.SyncText(); }); });
        ribbon.Group("メディア");
        ribbon.Big("video", "ビデオ", () => { if (Dialogs.OpenFile("ビデオ|" + string.Join(";", Editor.VideoExt.Select(x => "*" + x))) is string f) E.InsertMedia(f, false); });
        ribbon.DropDown("audio", "オーディオ", () => new object[] { Ui.Item("ファイルから…", () => { if (Dialogs.OpenFile("オーディオ|" + string.Join(";", Editor.AudioExt.Select(x => "*" + x))) is string f) E.InsertMedia(f, true); }), Ui.Item("録音…", RecordAudio, "mic") });
        ribbon.Big("record", "画面録画", RecordScreen);
        ribbon.Group("ファイル"); ribbon.Big("open", "オブジェクト", InsertObject);
    }

    void NeedText(Action a) { if (!E.Editing) { if (E.One != null && Shp.TxBody(E.One) != null) E.BeginText(E.One); else E.InsertTextBox(new Box(E.Deck.Size.Width / 2 - 120, E.Deck.Size.Height / 2 - 20, 240, 40), false, false); } a(); }
    void InsertPictures() { foreach (var f in Dialogs.OpenFiles(Dialogs.ImageFilter) ?? Array.Empty<string>()) E.InsertFile(f); }
    void InsertEquation() { var at = E.Editing ? E.EquationAt() : null; if (Dialogs.Equation(at == null ? "" : MathParser.ToLatex(at)) is string s) E.InsertEquation(s); }

    void OnlinePicture()
    {
        if (Dialogs.Input("オンライン画像", "画像の URL (https)", "https://") is not { Length: > 8 } u || !Uri.TryCreate(u, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme != "https") { Dialogs.Message("オンライン画像", "安全のため https の URL だけを受け付けます。"); return; }
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
            var d = Download(uri, 50 * 1024 * 1024); ImageStore.FromBytes(d);
            E.InsertPicture(d, d[0] == 0xFF ? ".jpg" : d[0] == 'G' ? ".gif" : ".png");
        }
        catch (System.Net.WebException ex) { Dialogs.Message("オンライン画像", "取得できませんでした: " + ex.Message); }
        finally { Mouse.OverrideCursor = null; }
    }

    /// <summary>Reads at most max bytes; a server that sends more, or redirects away from https, is refused.</summary>
    static byte[] Download(Uri uri, int max)
    {
        var q = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(uri);
        q.Timeout = 30000; q.ReadWriteTimeout = 30000; q.AllowAutoRedirect = true; q.MaximumAutomaticRedirections = 5;
        using var r = q.GetResponse();
        if (r.ResponseUri.Scheme != "https") throw new System.Net.WebException("https 以外へ転送されました。");
        if (r.ContentLength > max) throw new System.Net.WebException("画像が大きすぎます (50 MB まで)。");
        using var s = r.GetResponseStream(); using var m = new MemoryStream();
        var buf = new byte[81920]; int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0) { m.Write(buf, 0, n); if (m.Length > max) throw new System.Net.WebException("画像が大きすぎます (50 MB まで)。"); }
        return m.ToArray();
    }

    void InsertObject()
    {
        if (Dialogs.OpenFile("挿入できるファイル|*.pptx;*.csv;*.tsv;*.xlsx;*.txt;*.svg|すべてのファイル|*.*") is not string f) return;
        switch (System.IO.Path.GetExtension(f).ToLowerInvariant())
        {
            case ".pptx": { var d = Deck.Open(f); if (Dialogs.PickSlides(d, "スライドの挿入") is List<Part> l) E.ImportSlides(d, l, false); break; }
            case ".csv":
            case ".tsv":
            case ".xlsx":
                { var rows = Dialogs.ReadTable(f).Take(40).ToList(); if (rows.Count == 0) return; int c = Math.Min(20, rows.Max(r => r.Count)); E.InsertTable(rows.Count, c, rows.Select(r => r.Take(c).ToArray()).ToArray()); break; }
            case ".svg": if (SvgImport.ToShapes(File.ReadAllBytes(f), new Box(E.Deck.Size.Width / 2 - 200, E.Deck.Size.Height / 2 - 200, 400, 400)) is XElement g) E.Insert("SVG の挿入", g); break;
            case ".txt": NeedText(() => { E.Type(E.Start, E.Len, File.ReadAllText(f).Replace("\r\n", "\n"), false); view.SyncText(); }); break;
            default: E.InsertFile(f); break;
        }
    }

    void TablePicker(UIElement at)
    {
        Popup pop = null; var label = Ui.Text("表の挿入", 11, Ui.Muted); var g = new UniformGrid { Columns = 10, Rows = 8 }; var cells = new Border[80];
        for (int i = 0; i < 80; i++)
        {
            int r = i / 10, c = i % 10; var b = cells[i] = new Border { Width = 19, Height = 19, Margin = new Thickness(1), BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Background = Brushes.White };
            b.MouseEnter += (_, _) => { label.Text = L.F("{0} 列 × {1} 行", c + 1, r + 1); for (int k = 0; k < 80; k++) cells[k].Background = k / 10 <= r && k % 10 <= c ? new SolidColorBrush(Color.FromRgb(0xD6, 0xE2, 0xFB)) : Brushes.White; };
            b.MouseLeftButtonUp += (_, _) => { pop.IsOpen = false; Ui.Guard(() => E.InsertTable(r + 1, c + 1)); };
            g.Children.Add(b);
        }
        pop = Ui.Pop(at, Ui.Col(label, g.Margin(0, 6, 0, 6), Ui.Btn("行数と列数を指定…", () => { pop.IsOpen = false; int r = 3, c = 4; if (Dialogs.Form("表の挿入", Ui.Col(Ui.Field("列数", new NumBox(c, 1, 50, 1, "", v => c = (int)v)), Ui.Field("行数", new NumBox(r, 1, 75, 1, "", v => r = (int)v))))) E.InsertTable(r, c); })));
    }

    void ChartPicker(UIElement at) => Gallery(at, 5, 92, Charts.Kinds.Select(k => (k.Group, k.Label, (Func<UIElement>)(() => ChartFace(k.Id)), (Action)(() => { var d = ChartData.Sample(k.Id); if (Dialogs.Chart("グラフのデータ", d)) E.InsertChart(d); }))));

    /// <summary>Preview of the selected chart after a change, for the style and layout galleries.</summary>
    UIElement ChartFace(Action<XElement> change)
    {
        var root = new XElement(E.ChartOf(E.One)?.Root ?? Charts.Build(ChartData.Sample("col")));
        change(root);
        var v = new DrawingVisual(); var box = new Rect(0, 0, 300, 200);
        using (var dc = v.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, box); new ChartRenderer(new Renderer(E.Deck, E.Part), Package.Loose(root)).Draw(dc, box.Size); }
        return new Host(v, box.Size, 92);
    }

    UIElement ChartFace(string kind)
    {
        var v = new DrawingVisual(); var box = new Rect(0, 0, 300, 200);
        using (var dc = v.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, box); new ChartRenderer(new Renderer(E.Deck, E.Part), Package.Loose(Charts.Build(ChartData.Sample(kind)))).Draw(dc, box.Size); }
        return new Host(v, box.Size, 78);
    }

    UIElement DiagramFace(string kind, string scheme = "accent1")
    {
        var g = Diagram.Build(kind, "A\nB\nC", new Box(0, 0, 480, 300), scheme); var v = new ContainerVisual();
        if (new Renderer(E.Deck, E.Part).Shape(g) is ShapeVisual s) v.Children.Add(s);
        return new Host(v, new Size(480, 300), 86);
    }

    void DiagramPicker(UIElement at) => Gallery(at, 5, 100, Diagram.Kinds.Select(k => (k.Group, k.Label, (Func<UIElement>)(() => DiagramFace(k.Id)), (Action)(() => { if (Dialogs.DiagramText(Diagram.SampleText) is string s) E.InsertDiagram(k.Id, s); }))));

    /// <summary>The application's own icons (IconSet), inserted as editable shapes.</summary>
    void Icons(UIElement at)
    {
        var l = new List<(string, string, Func<UIElement>, Action)>();
        foreach (var i in IconSet.All) { var ic = i; l.Add((ic.Group, ic.Label, () => IconFace(ic), () => InsertIcon(ic))); }
        Gallery(at, 8, 44, l, false, ("SVG ファイルを図形として挿入…", () => { if (Dialogs.OpenFile("SVG|*.svg") is string f && SvgImport.ToShapes(File.ReadAllBytes(f), new Box(E.Deck.Size.Width / 2 - 120, E.Deck.Size.Height / 2 - 120, 240, 240)) is XElement g) E.Insert("SVG の挿入", g); }));
    }

    static UIElement IconFace(IconSet.Icon i) => new Viewbox { Width = 24, Height = 24, Child = new Canvas { Width = 24, Height = 24, Children = { new System.Windows.Shapes.Path { Data = IconSet.Geometry(i), Fill = i.Fill ? Ui.Ink : null, Stroke = i.Fill ? null : Ui.Ink, StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round } } } };

    /// <summary>Puts an icon in the middle of the slide, 120 px high, filled or outlined with the first accent colour.</summary>
    internal void InsertIcon(IconSet.Icon i)
    {
        const double size = 120, k = size / 24;
        var g = IconSet.Geometry(i).Clone();
        double x = E.Deck.Size.Width / 2 - size / 2, y = E.Deck.Size.Height / 2 - size / 2;
        g.Transform = new MatrixTransform(k, 0, 0, k, x, y);
        var p = PathGeometry.CreateFromGeometry(g); if (p.Bounds.IsEmpty) return;
        var e = Editor.Freeform(p, p.Bounds, "アイコン: " + i.Label); var sp = Shp.SpPr(e);
        sp.Element(N.A + "ln")?.Remove();
        if (i.Fill) { X.SetFill(sp, Shp.Solid("accent1"), X.SpPrOrder); X.InsertOrdered(sp, Shp.Frag("<a:ln><a:noFill/></a:ln>"), X.SpPrOrder); }
        else { X.SetFill(sp, new XElement(N.A + "noFill"), X.SpPrOrder); X.InsertOrdered(sp, Shp.Frag($"<a:ln w=\"{X.ToEmu(1.6 * k)}\" cap=\"rnd\"><a:solidFill><a:schemeClr val=\"accent1\"/></a:solidFill><a:round/></a:ln>"), X.SpPrOrder); }
        E.Insert("アイコンの挿入", e);
    }

    void WordArt(UIElement at)
    {
        (string, string)[] fx = { ("solid", "accent1"), ("solid", "accent2"), ("outline", "accent1"), ("outline", "accent6"), ("grad", "accent1"), ("grad", "accent2"), ("grad", "accent4"), ("shadow", "tx1"), ("shadow", "accent5"), ("glow", "accent3") };
        string RPr(string k, string c) => k switch
        {
            "outline" => $"<a:ln w=\"19050\"><a:solidFill><a:schemeClr val=\"{c}\"/></a:solidFill></a:ln><a:noFill/>",
            "grad" => $"<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"{c}\"/></a:gs><a:gs pos=\"100000\"><a:schemeClr val=\"{c}\"><a:lumMod val=\"50000\"/><a:lumOff val=\"50000\"/></a:schemeClr></a:gs></a:gsLst><a:lin ang=\"5400000\"/></a:gradFill>",
            "shadow" => $"<a:solidFill><a:schemeClr val=\"{c}\"/></a:solidFill><a:effectLst><a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\"><a:prstClr val=\"black\"><a:alpha val=\"45000\"/></a:prstClr></a:outerShdw></a:effectLst>",
            "glow" => $"<a:solidFill><a:schemeClr val=\"bg1\"/></a:solidFill><a:effectLst><a:glow rad=\"101600\"><a:schemeClr val=\"{c}\"/></a:glow></a:effectLst>",
            _ => $"<a:solidFill><a:schemeClr val=\"{c}\"/></a:solidFill>",
        };
        XElement Make(string k, string c, Box b, string s, int z) { var e = Shp.NewTextBox(b, "飾り文字", false, s); var r = e.Descendants(N.A + "r").First(); r.Element(N.A + "rPr")?.Remove(); r.AddFirst(Shp.Frag($"<a:rPr lang=\"ja-JP\" altLang=\"en-US\" sz=\"{z}\" b=\"1\">{RPr(k, c)}</a:rPr>")); return e; }
        UIElement Face(string k, string c) { var v = new ContainerVisual(); if (new Renderer(E.Deck, E.Part).Shape(Make(k, c, new Box(0, 0, 100, 80), "A", 4800)) is ShapeVisual s) v.Children.Add(s); return new Host(v, new Size(100, 80), 52); }
        Gallery(at, 5, 60, fx.Select(f => ("", "飾り文字", (Func<UIElement>)(() => Face(f.Item1, f.Item2)), (Action)(() =>
        {
            if (E.Editing || E.One != null && Shp.TxBody(E.One) != null) { E.Char("飾り文字", e => { foreach (var n in new[] { "ln", "noFill", "solidFill", "gradFill", "pattFill", "blipFill", "effectLst" }) e.Elements(N.A + n).Remove(); foreach (var x in Shp.Frag($"<a:rPr>{RPr(f.Item1, f.Item2)}</a:rPr>").Elements().ToList()) X.InsertOrdered(e, new XElement(x), X.RPrOrder); }); return; }
            var w = Make(f.Item1, f.Item2, new Box(E.Deck.Size.Width / 2 - 260, E.Deck.Size.Height / 2 - 50, 520, 100), "ここに文字を入力", 5400); E.Insert("飾り文字", w); E.AfterText(w); E.BeginText(w, null, 0, 8);
        }))), false);
    }

    void Zoom(string kind)
    {
        if (kind == "slide") { if (Dialogs.PickSlides(E.Deck, "スライド ズーム") is List<Part> l) E.InsertZoom(l); return; }
        if (kind == "section") { E.InsertZoom(E.Deck.Sections.Select(s => s.SlideIds.Select(E.Deck.SlideById).FirstOrDefault()).Where(p => p != null).ToList()); return; }
        if (Dialogs.PickSlides(E.Deck, "サマリー ズーム") is not List<Part> m) return;
        E.NewSlide(E.Deck.LayoutByType("titleOnly")); E.InsertZoom(m);
    }

    void Album()
    {
        if (Dialogs.OpenFiles(Dialogs.ImageFilter) is not string[] f) return;
        int per = 1; bool cap = false;
        if (Dialogs.Form("フォト アルバム", Ui.Col(Ui.Text($"{f.Length} 枚の画像"), Ui.Field("1 ページの枚数", Ui.Combo(new[] { "1", "2", "4" }, "1", v => per = int.Parse(v, X.Inv))), Ui.Check("ファイル名を表示する", false, v => cap = v)), "作成")) E.PhotoAlbum(f, per, cap);
    }

    void Away(Action a) { WindowState was = WindowState; WindowState = WindowState.Minimized; Imaging.Pump(() => false, 450); try { a(); } finally { WindowState = was; Activate(); } }

    void Screenshot()
    {
        Ai.Refuse("画面を撮る範囲を人が選ぶため（AI は screenshot メソッドか、画像ファイルを「画像」で挿入してください）");
        System.Windows.Media.Imaging.BitmapSource img = null;
        Away(() => img = ScreenPicker.Capture());
        if (img != null) E.InsertPicture(Imaging.Png(img), ".png", "スクリーンショット");
    }

    void RecordAudio()
    {
        Ai.Refuse("マイクで録音する操作のため（音声ファイルは「オーディオ」で挿入できます）");
        var r = new Recorder(); r.Start(); string f = null;
        Dialogs.Ask("録音", "録音しています。終わったら「停止」を押してください。", "停止");
        f = r.Stop();
        if (f != null) { var wav = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(f), "録音.wav"); File.Copy(f, wav, true); Recorder.Discard(f); E.InsertMedia(wav, true); Recorder.Discard(wav); }
    }

    void RecordScreen()
    {
        Ai.Refuse("画面を録画する範囲を人が選ぶため（動画ファイルは「ビデオ」で挿入できます）");
        bool sound = true;
        if (!Dialogs.Form("画面録画", Ui.Col(Ui.Text("録画する範囲をドラッグで選びます。停止ボタンは画面の上に表示されます。"), Ui.Check("マイクの音声を録音する", true, v => sound = v)), "範囲を選択")) return;
        string f = null;
        Away(() =>
        {
            if (ScreenPicker.Pick() is not System.Drawing.Rectangle r || r.Width < 32) return;
            var rec = new ScreenRecorder(r, System.IO.Path.Combine(System.IO.Path.GetTempPath(), "画面録画.mp4"));
            rec.Start(sound);
            var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, SizeToContent = SizeToContent.WidthAndHeight, Background = Brushes.White, ShowInTaskbar = false, Top = 4, Left = SystemParameters.PrimaryScreenWidth / 2 - 70 };
            w.Content = new Button { Content = Ui.Row(Ui.Icon("stop", 13, Brushes.Red), Ui.Text("録画を停止").Margin(8)), Margin = new Thickness(6) }; ((Button)w.Content).Click += (_, _) => w.Close();
            w.ShowDialog();
            f = rec.Stop();
        });
        if (f != null) { E.InsertMedia(f, false); Recorder.Discard(f); }
    }

    // ---- draw -----------------------------------------------------------------------------------------------------------------

    void DrawTab(Ribbon.Tab t)
    {
        void Tool(string id, string icon, string label) => ribbon.Big(icon, label, () => view.Tool = view.Tool == id ? null : id, null, null, () => view.Tool == id);
        ribbon.Group("描画ツール");
        ribbon.Big("select", "選択", () => view.Tool = null, null, null, () => view.Tool == null);
        Tool("eraser", "eraser", "消しゴム"); Tool("pen", "pen", "ペン"); Tool("marker", "highlight", "蛍光ペン");
        ribbon.Group("ペンの設定");
        ribbon.DropUi("color", "色", at => ColorMenu.Open(at, E, c => { if (c != null) view.InkColor = E.Ctx.Clr(c); }));
        ribbon.Stack(ribbon.Num("太さ", .25, 20, .25, "pt", () => view.InkWidth, v => view.InkWidth = v));
        ribbon.Group("変換"); Tool("inkshape", "shapes", "インクを 図形に変換"); ribbon.Big("equation", "数式", InsertEquation);
        ribbon.Group("再生"); ribbon.Big("play", "インクの 再生", () => { var l = Shp.Children(E.Tree).Where(s => Shp.Name(s)?.StartsWith("インク", StringComparison.Ordinal) == true).ToList(); if (l.Count == 0) { E.Say("インクがありません"); return; } ReplayInk(l); }, null, slide);
        ribbon.Group("すべて"); ribbon.Big("delete", "インクを すべて削除", () => E.Do("インクの削除", () => { E.Sel.Clear(); foreach (var s in Shp.Children(E.Tree).Where(s => Shp.Name(s)?.StartsWith("インク", StringComparison.Ordinal) == true).ToList()) s.Remove(); }));
    }

    /// <summary>Adds a wipe for each stroke, which replays the writing in order.</summary>
    void ReplayInk(List<XElement> l)
    {
        E.Animate("インクの再生", fx => { fx.RemoveAll(f => l.Any(s => Shp.Id(s) == f.Shape)); bool first = true; foreach (var s in l) { fx.Add(Anims.Create(Anims.Find("entr", 22), Shp.Id(s), -1, first ? Trigger.Click : Trigger.After, 8, .4)); first = false; } });
        Preview(false);
    }

    // ---- design --------------------------------------------------------------------------------------------------------------------

    UIElement ThemeFace(ThemeDef d)
    {
        var v = new DrawingVisual(); SolidColorBrush B(string h) => new(ColorMath.Hex(h));
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(B(d.Colors[d.Dark ? 0 : 1]), null, new Rect(0, 0, 100, 56));
            var f = new FormattedText("Aa", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(d.Major), 24, B(d.Colors[d.Dark ? 1 : 0]), 1); dc.DrawText(f, new Point(8, 6));
            for (int i = 0; i < 6; i++) dc.DrawRectangle(B(d.Colors[4 + i]), null, new Rect(8 + i * 14, 42, 12, 7));
        }
        return new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = new Image { Source = Renderer.ToBitmap(v, new Size(100, 56), 1.5), Width = 100 } };
    }

    void Themes(UIElement at) => Gallery(at, 4, 112, Hakushi.Template.Themes.Select(d => ("", d.Name, (Func<UIElement>)(() => ThemeFace(d)), (Action)(() => { E.EndText(); E.Do("テーマ", () => E.Deck.ApplyTheme(Master, d)); }))), true, ("ファイルからデザインを適用…", () => { if (Dialogs.OpenFile("プレゼンテーションとテーマ|*.pptx;*.potx;*.thmx") is string f) { var s = Deck.Open(f); E.EndText(); E.Do("デザインの適用", () => { E.Sel.Clear(); E.Deck.ApplyDesignOf(s); }); if (E.IsMasterView && !E.Deck.Masters.Contains(E.Deck.MasterOf(E.Part))) E.Go(E.Deck.Masters[0]); } }));
    Part Master => E.Deck.MasterOf(E.Part) ?? E.Deck.Masters[0];

    object[] Variants() => new object[]
    {
        Ui.Sub("配色", Hakushi.Template.Themes.Select(d => (object)Ui.Item(d.Name, () => E.Do("配色", () => E.Deck.SetColors(Master, Hakushi.Template.Colors(d)))).With(i => i.Icon = Ui.Row(d.Colors.Skip(4).Take(4).Select(c => (UIElement)new Border { Width = 5, Height = 12, Background = new SolidColorBrush(ColorMath.Hex(c)) }).ToArray()))).Concat(new object[] { new Separator(), Ui.Item("配色のカスタマイズ…", CustomColors) })),
        Ui.Sub("フォント", Hakushi.Template.Themes.Select(d => (object)Ui.Item($"{d.MajorEa} / {d.MinorEa}", () => E.Do("テーマのフォント", () => E.Deck.SetFonts(Master, Hakushi.Template.Fonts(d))))).GroupBy(i => ((TextBlock)((MenuItem)i).Header).Text).Select(g => g.First()).Concat(new object[] { new Separator(), Ui.Item("フォントのカスタマイズ…", CustomFonts) })),
    };

    void CustomColors()
    {
        var names = new[] { "テキスト/背景 (濃い)", "テキスト/背景 (淡い)", "テキスト/背景 2 (濃い)", "テキスト/背景 2 (淡い)", "アクセント 1", "アクセント 2", "アクセント 3", "アクセント 4", "アクセント 5", "アクセント 6", "ハイパーリンク", "表示済みのリンク" };
        var cs = E.Deck.Pkg.TargetOfType(Master, "theme").Root.At(N.A + "themeElements", N.A + "clrScheme"); var v = Hakushi.Template.ColorNames.Select(n => ColorMath.Hex(E.Ctx.ClrIn(cs.Element(N.A + n)) ?? Colors.Black)).ToArray();
        var p = new StackPanel();
        for (int i = 0; i < v.Length; i++) { int k = i; var b = new Border { Width = 60, Height = 18, Background = new SolidColorBrush(ColorMath.Hex(v[i])), BorderBrush = Ui.Line, BorderThickness = new Thickness(1) }; p.Children.Add(Ui.Field(names[i], Ui.Btn(b, () => { if (ColorMenu.Custom(v[k]) is string h) { v[k] = h; b.Background = new SolidColorBrush(ColorMath.Hex(h)); } }).With(x => x.HorizontalAlignment = HorizontalAlignment.Left), 150)); }
        if (!Dialogs.Form("配色のカスタマイズ", p)) return;
        E.Do("配色", () => { var n = new XElement(cs); n.Set("name", "カスタム"); for (int i = 0; i < v.Length; i++) { var x = n.Element(N.A + Hakushi.Template.ColorNames[i]); x.RemoveNodes(); x.Add(new XElement(N.A + "srgbClr", new XAttribute("val", v[i]))); } E.Deck.SetColors(Master, n); });
    }

    void CustomFonts()
    {
        var fs = E.Deck.Pkg.TargetOfType(Master, "theme").Root.At(N.A + "themeElements", N.A + "fontScheme");
        XElement F(XElement r, string a, string b) => r.Element(N.A + a).Element(N.A + b);
        var v = new[] { ("majorFont", "latin"), ("majorFont", "ea"), ("minorFont", "latin"), ("minorFont", "ea") }; var now = v.Select(x => F(fs, x.Item1, x.Item2).Str("typeface") ?? "").ToArray(); var names = new[] { "見出し (英数字)", "見出し (日本語)", "本文 (英数字)", "本文 (日本語)" };
        if (!Dialogs.Form("フォントのカスタマイズ", Ui.Col(names.Select((n, i) => (UIElement)Ui.Field(n, Ui.Combo(FontNames(), now[i], s => now[i] = s, 220), 130)).ToArray()))) return;
        E.Do("テーマのフォント", () => { var n = new XElement(fs); n.Set("name", "カスタム"); for (int i = 0; i < 4; i++) { F(n, v[i].Item1, v[i].Item2).Set("typeface", now[i]); if (i % 2 == 1) n.Element(N.A + v[i].Item1).Elements(N.A + "font").Where(x => x.Str("script") == "Jpan").Remove(); } E.Deck.SetFonts(Master, n); });
    }

    void Design(Ribbon.Tab t)
    {
        ribbon.Group("テーマ");
        foreach (var d in Hakushi.Template.Themes.Take(6)) { var b = ribbon.Big("theme", d.Name, () => { E.EndText(); E.Do("テーマ", () => E.Deck.ApplyTheme(Master, d)); }); ((StackPanel)b.Content).Children.RemoveAt(0); ((StackPanel)b.Content).Children.Insert(0, new Viewbox { Child = ThemeFace(d), Width = 68 }); }
        ribbon.DropUi("theme", "その他の テーマ", Themes); ribbon.DropDown("color", "配色と フォント", Variants);
        ribbon.Group("ユーザー設定"); ribbon.Big("size", "スライドの サイズ", () => Dialogs.SlideSize(E));
        ribbon.DropUi("bg", "背景", BackgroundMenu); ribbon.DropUi("bg", "背景の スタイル", BackgroundStyles);
        ribbon.Group("テーマの管理"); ribbon.Stack(ribbon.Small("save", "現在のテーマを保存", SaveTheme), ribbon.Small("open", "テーマの参照", BrowseTheme));
        ribbon.Stack(ribbon.Small("reset", "背景のリセット", () => E.Do("背景のリセット", () => { foreach (var p in E.IsMasterView ? new List<Part> { E.Part } : E.MarkedSlides()) if (p.Root.Name.LocalName != "sldMaster") p.Root.At(N.P + "cSld", N.P + "bg")?.Remove(); })), ribbon.Small("slide", "背景をすべてに適用", () => { var b = E.Part.Root.At(N.P + "cSld", N.P + "bg", N.P + "bgPr"); if (X.FillOf(b) is XElement f && f.Name.LocalName != "blipFill") E.Background(new XElement(f), true); else E.Say("色・グラデーション・パターンの背景に適用できます"); }, true, null, slide), ribbon.Check("背景グラフィックを表示しない", () => E.Part != null && !E.Part.Root.Bool("showMasterSp", true), v => E.Do("背景グラフィック", () => { foreach (var p in E.IsMasterView ? new List<Part> { E.Part } : E.MarkedSlides()) p.Root.Set("showMasterSp", v ? "0" : null); })));
    }

    void BackgroundMenu(UIElement at) => ColorMenu.Fill(at, E, f => E.Background(f, false), E.BackgroundPicture, null);

    // ---- transitions -------------------------------------------------------------------------------------------------------------------

    static readonly Dictionary<string, ImageSource> trFaces = new();
    static ImageSource TransitionFace(TransitionDef d)
    {
        if (trFaces.TryGetValue(d.Id, out var r)) return r;
        BitmapSource2(Colors.White, Color.FromRgb(0x9F, 0xB6, 0xEE), "A", out var a); BitmapSource2(Color.FromRgb(0x2B, 0x5F, 0xD9), Colors.White, "B", out var b);
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) { dc.PushClip(new RectangleGeometry(new Rect(0, 0, 160, 90))); if (d.Id == "none") dc.DrawImage(a, new Rect(0, 0, 160, 90)); else Transitions.Draw(dc, Transitions.Resolve(new TransitionInfo { Id = d.Id, Option = d.Options.FirstOrDefault().Id, Dur = d.Dur }, 3), a, b, new Size(160, 90), .32); dc.DrawRectangle(null, new Pen(Brushes.LightGray, 2), new Rect(0, 0, 160, 90)); }
        return trFaces[d.Id] = Renderer.ToBitmap(v, new Size(160, 90), .6);
    }
    static void BitmapSource2(Color bg, Color fg, string t, out ImageSource img) { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.DrawRectangle(new SolidColorBrush(bg), null, new Rect(0, 0, 160, 90)); var f = new FormattedText(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 56, new SolidColorBrush(fg), 1); dc.DrawText(f, new Point(80 - f.Width / 2, 45 - f.Height / 2)); } img = Renderer.ToBitmap(v, new Size(160, 90), 1); }

    TransitionInfo Tr => E.IsMasterView || E.Part == null ? new TransitionInfo { Id = "none" } : Transitions.Read(E.Part.Root);

    void TransitionTab(Ribbon.Tab t)
    {
        ribbon.Group("プレビュー"); ribbon.Big("play", "プレビュー", () => Preview(true), null, slide);
        ribbon.Group("画面切り替え");
        ribbon.DropUi("slide", "効果の 選択", at => Gallery(at, 7, 86, Transitions.All.Select(d => (d.Group, d.Label, (Func<UIElement>)(() => new Image { Source = TransitionFace(d), Width = 70 }), (Action)(() => { E.Transition("画面切り替え", i => { i.Id = d.Id; i.Option = d.Options.FirstOrDefault().Id; i.Dur = d.Dur; }); if (d.Id != "none") Preview(true); })))), slide);
        foreach (var id in new[] { "none", "morph", "fade", "push", "wipe", "split", "reveal", "cut" }.Where(i => Transitions.All.Any(x => x.Id == i))) { var d = Transitions.Find(id); var b = ribbon.Big("slide", d.Label, () => { E.Transition("画面切り替え", i => { i.Id = id; i.Option = d.Options.FirstOrDefault().Id; i.Dur = d.Dur; }); if (id != "none") Preview(true); }, null, slide, () => Tr.Id == id); ((StackPanel)b.Content).Children.RemoveAt(0); ((StackPanel)b.Content).Children.Insert(0, new Image { Source = TransitionFace(d), Width = 52, Height = 30 }); }
        ribbon.DropDown("settings", "効果の オプション", () => Transitions.Find(Tr.Id).Options.Select(o => (object)Ui.Item(o.Label, () => { E.Transition("効果のオプション", i => i.Option = o.Id); Preview(true); }, null, null, true, Tr.Option == o.Id)).ToArray(), () => slide() && Transitions.Find(Tr.Id).Options.Length > 0);
        ribbon.Group("タイミング");
        ribbon.Stack(ribbon.Num("期間", .01, 59, .25, "秒", () => Tr.Dur, v => E.Transition("期間", i => i.Dur = v)), ribbon.SmallDrop("audio", "サウンド", () => new object[] { Ui.Item("なし", () => E.Transition("サウンド", i => i.Sound = null)), Ui.Item("ファイルから (WAV)…", TransitionSound), Ui.Item("次のサウンドまで繰り返す", () => E.Transition("サウンド", i => i.Loop = !i.Loop), null, null, Tr.Sound != null, Tr.Loop) }, true, slide), ribbon.Small("copy", "すべてに適用", () => { var c = Tr; E.Transition("すべてに適用", i => { i.Id = c.Id; i.Option = c.Option; i.Dur = c.Dur; i.OnClick = c.OnClick; i.After = c.After; }, true); }, true, null, slide));
        ribbon.Stack(ribbon.Check("クリック時に切り替え", () => Tr.OnClick, v => E.Transition("クリック時", i => i.OnClick = v)), ribbon.Check("自動的に切り替え", () => Tr.After != null, v => E.Transition("自動切り替え", i => i.After = v ? i.After ?? 5 : null)), ribbon.Num("秒数", 0, 3600, 1, "秒", () => Tr.After ?? double.NaN, v => E.Transition("自動切り替え", i => i.After = v)));
    }

    void TransitionSound() { if (Dialogs.OpenFile("サウンド|*.wav") is string f) { var b = File.ReadAllBytes(f); E.Do("サウンド", () => { var m = E.Deck.Pkg.AddMedia(b, ".wav"); foreach (var s in E.MarkedSlides()) { var i = Transitions.Read(s.Root); i.Sound = E.Deck.Pkg.Relate(s, m, "audio"); Transitions.Write(s.Root, i); } }); } }

    // ---- animations ------------------------------------------------------------------------------------------------------------------------

    static Brush ClassBrush(string c) => new SolidColorBrush(c switch { "entr" => Color.FromRgb(0x2E, 0x9E, 0x5B), "exit" => Color.FromRgb(0xD0, 0x3B, 0x3B), "emph" => Color.FromRgb(0xE0, 0xA0, 0x20), _ => Color.FromRgb(0x2B, 0x5F, 0xD9) });
    static string ClassName(string c) => c switch { "entr" => "開始", "exit" => "終了", "emph" => "強調", "path" => "アニメーションの軌跡", _ => "メディア" };
    readonly List<int> animSel = new();

    /// <summary>Effects picked in the pane, otherwise all effects of the selected shapes.</summary>
    List<int> AnimIndices() { if (E.IsMasterView || E.Part == null) return new(); var l = Anims.Read(E.Part.Root); var p = animSel.Where(i => i < l.Count).ToList(); return p.Count > 0 && pane.IsVisible && paneId == "anim" ? p : Enumerable.Range(0, l.Count).Where(i => E.Sel.Any(s => Shp.Id(s) == l[i].Shape)).ToList(); }
    Effect FirstAnim() { var i = AnimIndices(); return i.Count == 0 ? null : Anims.Read(E.Part.Root)[i[0]]; }
    void Anim(string name, Action<Effect> a) { var ix = AnimIndices(); if (ix.Count > 0) E.Animate(name, l => { foreach (var i in ix) a(l[i]); }); }

    void AnimGallery(UIElement at, bool add) => Gallery(at, 7, 82, Anims.All.Where(a => a.Class != "mediacall" || E.One != null && Shp.Media(E.One) != null).Select(a => (ClassName(a.Class), a.Label, (Func<UIElement>)(() => Ui.Icon(a.Class == "path" ? "path" : "star", 22, ClassBrush(a.Class))), (Action)(() => SetAnim(a, add)))), true,
        ("カスタムの軌跡を描く", () => { if (E.One == null) return; var s = E.One; view.PathDone = p => { var o = Shp.SlideBounds(s, E.Ctx); var c = new Point(o.X + o.Width / 2, o.Y + o.Height / 2); var q = SlideView.Simplify(p, 2); E.Animate("カスタムの軌跡", l => { if (!add) l.RemoveAll(f => f.Shape == Shp.Id(s)); var fx = Anims.Create(Anims.All.First(a => a.Class == "path"), Shp.Id(s)); Anims.SetPath(fx, "M 0 0 " + string.Join(" ", q.Skip(1).Select(x => $"L {((x.X - q[0].X) / E.Deck.Size.Width).ToString("0.####", X.Inv)} {((x.Y - q[0].Y) / E.Deck.Size.Height).ToString("0.####", X.Inv)}")) + " E"); fx.Duration = 2; l.Add(fx); }); Preview(false); }; view.Tool = "path"; E.Say("軌跡をドラッグして描いてください"); }
    ));

    void SetAnim(AnimDef d, bool add)
    {
        var ids = E.Sel.Select(Shp.Id).ToList(); if (ids.Count == 0) return;
        E.Animate("アニメーション", l => { if (!add) l.RemoveAll(f => ids.Contains(f.Shape) && f.Class != "mediacall"); bool first = true; foreach (var i in ids) { l.Add(Anims.Create(d, i, -1, first ? Trigger.Click : Trigger.With)); first = false; } });
        Preview(false);
    }

    List<Effect> painter;
    void AnimationTab(Ribbon.Tab t)
    {
        Func<bool> any = () => AnimIndices().Count > 0, can = () => slide() && sel();
        ribbon.Group("プレビュー"); ribbon.Big("play", "プレビュー", () => Preview(false), null, slide);
        ribbon.Group("アニメーション");
        ribbon.DropUi("star", "効果の 選択", at => AnimGallery(at, false), can);
        ribbon.Big("clear", "なし", () => { var ids = E.Sel.Select(Shp.Id).ToList(); E.Animate("アニメーションの削除", l => l.RemoveAll(f => ids.Contains(f.Shape))); }, null, () => can() && any());
        foreach (var (c, id) in new[] { ("entr", 1), ("entr", 10), ("entr", 2), ("entr", 22), ("emph", 6), ("exit", 10) }) if (Anims.Find(c, id) is AnimDef d) { var b = ribbon.Big("star", d.Label, () => SetAnim(d, false), null, can, () => FirstAnim() is Effect f && f.Class == c && f.Preset == id); ((StackPanel)b.Content).Children.RemoveAt(0); ((StackPanel)b.Content).Children.Insert(0, Ui.Icon("star", 20, ClassBrush(c))); }
        ribbon.DropDown("settings", "効果の オプション", AnimOptions, any);
        ribbon.Group("アニメーションの詳細設定");
        ribbon.DropUi("add", "追加", at => AnimGallery(at, true), can);
        ribbon.Stack(ribbon.Small("list", "アニメーション ウィンドウ", () => Pane("anim"), true, null, slide, () => paneId == "anim" && pane.IsVisible), ribbon.SmallDrop("play", "開始のタイミング (トリガー)", () => new object[] { Ui.Item("なし", () => Anim("トリガー", f => f.TriggerShape = 0)) }.Concat(Shp.Children(E.Tree).Select(s => (object)Ui.Item(Shp.Name(s), () => { int id = Shp.Id(s); Anim("トリガー", f => f.TriggerShape = id); }, null, null, true, FirstAnim()?.TriggerShape == Shp.Id(s)))).ToArray(), true, any), ribbon.Small("painter", "アニメーションのコピー/貼り付け", () => { if (any() && painter == null) { var ix = AnimIndices(); var l = Anims.Read(E.Part.Root); painter = ix.Select(i => l[i]).ToList(); E.Say("貼り付け先を選択して、もう一度押してください"); } else if (painter != null) { var p = painter; painter = null; E.Animate("アニメーションの貼り付け", l => { foreach (var s in E.Sel) { l.RemoveAll(f => f.Shape == Shp.Id(s)); foreach (var f in p) { var n = Anims.Create(f.Def ?? Anims.Find("entr", 10), Shp.Id(s), -1, f.Trigger, f.Sub, f.Duration); n.Delay = f.Delay; n.Repeat = f.Repeat; n.AutoReverse = f.AutoReverse; f.CopyExtrasTo(n); if (Anims.PathOf(f) is string q) Anims.SetPath(n, q); l.Add(n); } } }); } }, true, null, can));
        ribbon.Group("タイミング");
        ribbon.Stack(ribbon.SmallDrop("play", "開始", () => new object[] { Ui.Item("クリック時", () => Anim("開始", f => f.Trigger = Trigger.Click), null, null, true, FirstAnim()?.Trigger == Trigger.Click), Ui.Item("直前の動作と同時", () => Anim("開始", f => f.Trigger = Trigger.With), null, null, true, FirstAnim()?.Trigger == Trigger.With), Ui.Item("直前の動作の後", () => Anim("開始", f => f.Trigger = Trigger.After), null, null, true, FirstAnim()?.Trigger == Trigger.After) }, true, any), ribbon.Num("継続時間", .01, 600, .25, "秒", () => FirstAnim()?.Duration ?? double.NaN, v => Anim("継続時間", f => f.Duration = v), 54), ribbon.Num("遅延", 0, 600, .25, "秒", () => FirstAnim()?.Delay ?? double.NaN, v => Anim("遅延", f => f.Delay = v), 54));
        ribbon.Stack(ribbon.Small("up", "順番を前にする", () => ShiftAnim(-1), true, null, any), ribbon.Small("down", "順番を後にする", () => ShiftAnim(1), true, null, any));
    }

    void ShiftAnim(int d)
    {
        var ix = AnimIndices(); var l0 = Anims.Read(E.Part.Root);
        if (ix.Count == 0 || d < 0 && ix[0] == 0 || d > 0 && ix[ix.Count - 1] == l0.Count - 1) return;
        E.Animate("順番の変更", l => { foreach (var i in d < 0 ? ix : Enumerable.Reverse(ix).ToList()) { var x = l[i]; l.RemoveAt(i); l.Insert(i + d, x); } });
        for (int i = 0; i < animSel.Count; i++) animSel[i] += d;
        paneStale = true; Later();
    }

    object[] AnimOptions()
    {
        var f = FirstAnim(); if (f == null) return Array.Empty<object>();
        var l = new List<object>();
        if (f.Def != null) foreach (var d in f.Def.Dirs) l.Add(Ui.Item(d.Label, () => { var ix = AnimIndices(); E.Animate("効果のオプション", a => { foreach (var i in ix) if (a[i].Def is AnimDef q && q.Dirs.Any(x => x.Sub == d.Sub)) a[i] = Anims.Change(a[i], q, d.Sub); }); Preview(false); }, null, null, true, f.Sub == d.Sub));
        var s = Editor.All(E.Tree).FirstOrDefault(x => Shp.Id(x) == f.Shape);
        int ps = s == null ? 0 : Shp.TxBody(s)?.Elements(N.A + "p").Count(p => Txt.ParaText(p).Length > 0) ?? 0;
        if (ps > 1 && f.Class != "path")
        {
            if (l.Count > 0) l.Add(new Separator());
            void Seq(string how) => E.Animate("段落ごとのアニメーション", a =>
            {
                int at = a.FindIndex(x => x.Shape == f.Shape && x.Class == f.Class && x.Preset == f.Preset); if (at < 0) return;
                var one = a[at]; a.RemoveAll(x => x.Shape == f.Shape && x.Class == f.Class && x.Preset == f.Preset);
                var def = one.Def ?? Anims.Find("entr", 10);
                if (how == "one") { a.Insert(at, Anims.Create(def, f.Shape, -1, one.Trigger, one.Sub, one.Duration)); return; }
                var body = Shp.TxBody(s).Elements(N.A + "p").ToList(); bool first = true;
                for (int i = 0; i < body.Count; i++) { if (Txt.ParaText(body[i]).Length == 0) continue; bool sub = body[i].Element(N.A + "pPr").Int("lvl") > 0; a.Insert(at++, Anims.Create(def, f.Shape, i, first ? one.Trigger : how == "all" || how == "top" && sub ? Trigger.With : Trigger.Click, one.Sub, one.Duration)); first = false; }
            });
            l.Add(Ui.Item("1 つのオブジェクトとして", () => Seq("one"), null, null, true, f.Para < 0)); l.Add(Ui.Item("すべて同時", () => Seq("all"))); l.Add(Ui.Item("第 1 レベルの段落まで", () => Seq("top"))); l.Add(Ui.Item("段落別", () => Seq("each")));
        }
        l.Add(new Separator()); l.Add(Ui.Item("効果のオプション (サウンド・暗くする・文字単位など)…", AnimDialog));
        return l.ToArray();
    }

    void AnimDialog()
    {
        var f = FirstAnim(); if (f == null) return;
        double rep = f.Repeat > 1000 ? 0 : f.Repeat; bool loop = f.Repeat > 1000, rev = f.AutoReverse, rew = f.Rewind;
        double dur = Math.Max(.01, f.Duration), acc = f.Accel * dur, dec = f.Decel * dur, gap = f.IterDelay * 100;
        string after = f.AfterKind, iter = f.Iterate, snd = f.Sound == null ? "none" : "keep";
        var sounds = new List<(string, string)> { ("none", "サウンドなし") };
        if (f.Sound != null) sounds.Add(("keep", "今のサウンド"));
        sounds.Add(("file", "WAV ファイルから…"));
        var afters = new List<(string, string)> { ("none", "暗くしない"), ("7F7F7F", "灰色にする"), ("BFBFBF", "薄い灰色にする"), ("1F1D1A", "墨色にする"), ("CF4A2E", "朱色にする"), ("2B5FD9", "青にする"), ("hideNext", "次のクリックで隠す"), ("hide", "終わったらすぐ隠す") };
        if (!afters.Any(a => a.Item1 == after)) afters.Insert(1, (after, "#" + after + " にする"));
        bool text = Editor.All(E.Tree).FirstOrDefault(x => Shp.Id(x) == f.Shape) is XElement sp && Shp.TxBody(sp) != null && f.Class is "entr" or "exit" or "emph";
        var body = Ui.Col(
            Ui.Head("効果"),
            Ui.Field("サウンド", Ui.Combo(sounds.ToArray(), snd, v => snd = v, 200)),
            Ui.Field("動いたあと", Ui.Combo(afters.ToArray(), after, v => after = v, 200)),
            text ? Ui.Field("テキスト", Ui.Combo(new[] { ("el", "すべて同時"), ("wd", "単語単位"), ("lt", "文字単位") }, iter, v => iter = v, 200)) : null,
            text ? Ui.Field("文字の間隔", new NumBox(gap, 0, 100, 5, "% (継続時間に対して)", v => gap = v)) : null,
            Ui.Head("なめらかさ"),
            Ui.Field("ゆっくり始める", new NumBox(acc, 0, dur, .1, "秒", v => acc = v)),
            Ui.Field("ゆっくり終わる", new NumBox(dec, 0, dur, .1, "秒", v => dec = v)),
            Ui.Head("くり返し"),
            Ui.Field("繰り返し", new NumBox(Math.Max(1, rep), 1, 1000, 1, "回", v => rep = v)), Ui.Check("スライドの最後まで繰り返す", loop, v => loop = v), Ui.Check("自動的に逆再生", rev, v => rev = v), Ui.Check("再生が終了したら巻き戻す", rew, v => rew = v));
        if (!Dialogs.Form("効果のオプション", body)) return;
        byte[] wav = null;
        if (snd == "file") { if (Dialogs.OpenFile("サウンド|*.wav") is not string fn) return; wav = File.ReadAllBytes(fn); if (wav.Length < 12 || Encoding.ASCII.GetString(wav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(wav, 8, 4) != "WAVE") { E.Say("WAV ファイルとして読めませんでした"); return; } }
        string rel = null;
        Anim("効果のオプション", x =>
        {
            x.Repeat = loop ? double.PositiveInfinity : rep; x.AutoReverse = rev; x.Rewind = rew;
            double d = Math.Max(.01, x.Duration);
            x.Accel = Math.Min(1, acc / d); x.Decel = Math.Min(1 - x.Accel, dec / d);
            if (text) { x.Iterate = iter; x.IterDelay = gap / 100; }
            if (snd == "none") x.Sound = null;
            else if (wav != null) { rel ??= E.Deck.Pkg.Relate(E.Part, E.Deck.Pkg.AddMedia(wav, ".wav"), "audio"); x.Sound = rel; }
            x.AfterKind = after;
        });
    }

    // ---- show, review, view, master ------------------------------------------------------------------------------------------------------------

    void ShowTab(Ribbon.Tab t)
    {
        ribbon.Group("スライド ショーの開始"); ribbon.Big("show", "最初から", () => Show(0), "F5"); ribbon.Big("slide", "現在の スライドから", () => Show(E.Index), "Shift+F5"); ribbon.Big("monitor", "発表者 ツール", () => SlideShow.Run(E, E.Index, presenter: true), "Alt+F5"); ribbon.Big("list", "目的別 スライドショー", () => { if (Dialogs.CustomShows(E) is string s) SlideShow.Run(E, 0, s); });
        ribbon.Group("設定"); ribbon.Big("settings", "スライドショーの 設定", () => Dialogs.ShowSettings(E)); ribbon.Big("hide", "非表示 スライド", E.HideSlides, null, slide, () => slide() && Deck.IsHidden(E.Part)); ribbon.Big("timer", "リハーサル", () => SlideShow.Run(E, 0, rehearse: true));
        ribbon.Group("録画"); ribbon.DropDown("mic", "ナレーションの 録音", () => new object[] { Ui.Item("最初から録音", () => SlideShow.Run(E, 0, record: true)), Ui.Item("現在のスライドから録音", () => SlideShow.Run(E, E.Index, record: true)), new Separator(), Ui.Sub("タイミングをクリア", new object[] { Ui.Item("現在のスライドのタイミングをクリア", () => ClearTimes(new[] { E.Part })), Ui.Item("すべてのスライドのタイミングをクリア", () => ClearTimes(E.Slides)) }), Ui.Sub("ナレーションをクリア", new object[] { Ui.Item("現在のスライドのナレーションをクリア", () => ClearNarration(new[] { E.Part })), Ui.Item("すべてのスライドのナレーションをクリア", () => ClearNarration(E.Slides)) }) }); ribbon.Big("record", "画面録画", RecordScreen); ribbon.Big("video", "ビデオに エクスポート", () => ExportFilm(false));
        ribbon.Group("オプション");
        ribbon.Stack(ribbon.Check("タイミングを使用", () => E.Deck?.ShowPr(false).Bool("useTimings", true) ?? true, v => E.Do("タイミングの使用", () => E.Deck.ShowPr(true).Set("useTimings", v ? null : "0"))), ribbon.Check("アニメーションを表示", () => E.Deck?.ShowPr(false).Bool("showAnimation", true) ?? true, v => E.Do("アニメーションの表示", () => E.Deck.ShowPr(true).Set("showAnimation", v ? null : "0"))), ribbon.Check("発表者ツールを使用する", () => Settings.Get("presenter", true), v => Settings.Set("presenter", v)));
    }

    void Review(Ribbon.Tab t)
    {
        ribbon.Group("文章校正"); ribbon.Big("spell", "スペル チェック", () => Pane("spell", true), "F7"); ribbon.Big("accessibility", "アクセシビリティ チェック", () => Pane("access", true)); ribbon.Big("list", "読み上げ 順序", () => Pane("order", true));
        ribbon.Group("コメント"); ribbon.Big("comment", "新しい コメント", () => AddComment(null), "Ctrl+Alt+M", slide); ribbon.Big("list", "コメントの 表示", () => Pane("comments"), null, slide, () => paneId == "comments" && pane.IsVisible);
        ribbon.Stack(ribbon.Small("up", "前へ", () => NextComment(-1), true, null, slide), ribbon.Small("down", "次へ", () => NextComment(1), true, null, slide), ribbon.SmallDrop("delete", "削除", () => new object[] { Ui.Item("このスライドのコメントをすべて削除", () => E.Do("コメントの削除", () => Comments.DeleteAll(E.Deck, E.Part))), Ui.Item("すべてのコメントを削除", () => E.Do("コメントの削除", () => { foreach (var s in E.Slides) Comments.DeleteAll(E.Deck, s); })) }, true, slide));
        ribbon.Stack(ribbon.Check("コメント マークを表示", () => view.Marks, v => { view.Marks = v; view.Overlay(); }));
        ribbon.Group("比較"); ribbon.Big("copy", "比較", Compare);
        ribbon.Group("保護"); ribbon.Big("check", "最終版に する", MarkFinal, null, null, () => Final); ribbon.Big("search", "ドキュメント 検査", Inspect);
    }

    void NextComment(int d) { var l = E.Slides.Where(s => Comments.Read(E.Deck, s).Count > 0).ToList(); if (l.Count == 0) { E.Say("コメントはありません"); return; } var ix = l.Select(s => E.Slides.IndexOf(s)).ToList(); int n = d > 0 ? ix.Where(i => i > E.Index).DefaultIfEmpty(ix[0]).First() : ix.Where(i => i < E.Index).DefaultIfEmpty(ix[ix.Count - 1]).Last(); E.Go(n); Pane("comments", true); }

    void ViewTab(Ribbon.Tab t)
    {
        ribbon.Group("プレゼンテーションの表示");
        foreach (var (m, i, l) in new[] { ("normal", "normal", "標準"), ("outline", "outlineview", "アウトライン 表示"), ("sorter", "sorter", "スライド 一覧") }) ribbon.Big(i, l, () => Mode(m), null, null, () => mode == m);
        ribbon.Big("notes", "ノート", NotesPage, null, slide); ribbon.Big("reading", "閲覧表示", () => SlideShow.Run(E, E.Index, reading: true));
        ribbon.Group("マスター表示"); ribbon.Big("master", "スライド マスター", () => Mode(mode == "master" ? "normal" : "master"), null, null, () => mode == "master");
        ribbon.Stack(ribbon.Small("sorter", "配布資料のレイアウト", Print), ribbon.Small("notes", "ノートの印刷", Print));
        ribbon.Group("表示");
        ribbon.Stack(ribbon.Check("ルーラー", () => rulerH.IsVisible, ShowRuler), ribbon.Check("グリッド線", () => view.ShowGrid, _ => Flag("grid")), ribbon.Check("ガイド", () => view.ShowGuides, _ => Flag("guides")), ribbon.Small("grid", "グリッドとガイドの設定", GridDialog));
        ribbon.Stack(ribbon.Check("グリッドに合わせる", () => view.SnapGrid, _ => Flag("snapgrid")), ribbon.Check("スマート ガイド", () => view.Smart, _ => Flag("smart")), ribbon.Check("ノート", () => center.RowDefinitions[2].ActualHeight > 10, ShowNotes));
        ribbon.Stack(ribbon.Small("guides", "縦のガイドを追加", () => { view.GuideX.Add(E.Deck.Size.Width / 2 + 40); view.ShowGuides = true; view.Overlay(); }), ribbon.Small("guides", "横のガイドを追加", () => { view.GuideY.Add(E.Deck.Size.Height / 2 + 40); view.ShowGuides = true; view.Overlay(); }));
        ribbon.Group("ズーム"); ribbon.DropDown("search", "ズーム", () => new[] { 400, 200, 150, 100, 66, 50, 33 }.Select(z => (object)Ui.Item(z + "%", () => view.SetZoom(z / 100.0))).Concat(new object[] { new Separator(), Ui.Item("指定…", ZoomDialog) }).ToArray()); ribbon.Big("fit", "ウィンドウに 合わせる", view.ZoomFit, "Ctrl+Alt+O");
        ribbon.Group("カラー/グレースケール"); ribbon.DropDown("color", "表示色", () => new object[] { Ui.Item("カラー", () => Tone(null)), Ui.Item("グレースケール", () => Tone("gray")), Ui.Item("白黒", () => Tone("bw")) });
        ribbon.Group("ウィンドウ"); ribbon.Big("new", "新しい ウィンドウ", () => NewWindow(E.Deck.Pkg.Dirty ? null : E.Deck.Path));
        ribbon.Stack(ribbon.Small("sorter", "整列", ArrangeWindows), ribbon.SmallDrop("show", "ウィンドウの切り替え", SwitchMenu));
    }

    GrayWindow tone;
    void Tone(string t) { tone?.Close(); tone = null; if (t != null) { tone = new GrayWindow(E, t) { Owner = this }; tone.Closed += (_, _) => tone = null; tone.Show(); } }

    void NotesPage()
    {
        StoreNotes();
        var t = new TextBox { Text = E.Deck.GetNotes(E.Part), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, FontSize = 15, Padding = new Thickness(10), Margin = new Thickness(0, 14, 0, 0) };
        var d = new DockPanel(); var im = new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, Child = new Image { Width = 480, Source = Renderer.SlideBitmap(E.Deck, E.Part, 960) } };
        DockPanel.SetDock(im, Dock.Top); d.Children.Add(im); d.Children.Add(t);
        if (Dialogs.Form($"ノート - スライド {E.Index + 1}", d, "保存", 620, 780)) { notes.Text = t.Text; StoreNotes(); }
    }

    void MasterTab(Ribbon.Tab t)
    {
        Func<bool> lay = () => E.Part?.Root.Name.LocalName == "sldLayout";
        ribbon.Group("マスターの編集"); ribbon.Big("master", "マスターの 挿入", () => { E.Do("マスターの挿入", () => E.Deck.AddMaster(Hakushi.Template.Themes[0])); E.Go(E.Deck.Masters.Last()); }); ribbon.Big("layout", "レイアウトの 挿入", () => { Part n = null; E.Do("レイアウトの挿入", () => n = E.Deck.AddLayout(Master, "ユーザー設定レイアウト")); E.Go(n); });
        ribbon.Stack(ribbon.Small("copy", "複製", () => { Part n = null; var src = E.Part; E.Do("レイアウトの複製", () => n = E.Deck.AddLayout(Master, Deck.LayoutName(src) + " のコピー", src)); E.Go(n); }, true, null, lay), ribbon.Small("delete", "削除", DeleteMasterPart), ribbon.Small("edit", "名前の変更", () => { var r = E.Part; var host = lay() ? r.Root.Element(N.P + "cSld") : E.Deck.Pkg.TargetOfType(r, "theme").Root; if (Dialogs.Input("名前の変更", "名前", host.Str("name")) is { Length: > 0 } s) E.Do("名前の変更", () => host.Set("name", s)); }));
        ribbon.Group("マスター レイアウト");
        ribbon.DropDown("add", "プレースホルダーの 挿入", () => new[] { ("obj", "コンテンツ"), ("body", "テキスト"), ("pic", "図"), ("chart", "グラフ"), ("tbl", "表"), ("dgm", "図表"), ("media", "メディア") }.Select(p => (object)Ui.Item(p.Item2, () => AddPlaceholder(p.Item1, p.Item2))).ToArray(), lay);
        ribbon.Stack(ribbon.Check("タイトル", () => Has("title"), v => TogglePh(v, "title")), ribbon.Check("フッター", () => Has("ftr"), v => TogglePh(v, "ftr", "dt", "sldNum")), ribbon.Check("背景グラフィックを表示しない", () => E.Part != null && !E.Part.Root.Bool("showMasterSp", true), v => E.Do("背景グラフィック", () => E.Part.Root.Set("showMasterSp", v ? "0" : null))));
        ribbon.Group("テーマの編集"); ribbon.DropUi("theme", "テーマ", Themes); ribbon.DropDown("color", "配色と フォント", Variants); ribbon.DropUi("bg", "背景", BackgroundMenu); ribbon.Big("size", "スライドの サイズ", () => Dialogs.SlideSize(E));
        ribbon.Group("閉じる"); ribbon.Big("close", "マスター表示を 閉じる", () => Mode("normal"));
    }

    bool Has(string type) => E.IsMasterView && Shp.Children(E.Tree).Any(s => Ctx.PhType(s) == type || type == "title" && Ctx.PhType(s) == "ctrTitle");
    void TogglePh(bool on, params string[] types) => E.Do("プレースホルダー", () =>
    {
        E.Sel.Clear();
        foreach (var t in types)
            if (!on) Shp.Children(E.Tree).Where(s => Ctx.PhType(s) == t || t == "title" && Ctx.PhType(s) == "ctrTitle").ToList().ForEach(s => s.Remove());
            else if (!Has(t)) { var src = (E.Part == Master ? XElement.Parse(Hakushi.Template.Master().ToString()).Descendants(N.P + "spTree").First().Elements() : Shp.Children(Shp.Tree(Master))).FirstOrDefault(s => Ctx.PhType(s) == t); if (src != null) { var n = new XElement(src); Shp.SetNv(n, "id", Shp.NextId(E.Tree)); E.Tree.Add(n); } }
    });

    void AddPlaceholder(string type, string label) => E.Do("プレースホルダーの挿入", () =>
    {
        int idx = Math.Max(12, Shp.Children(E.Tree).Select(s => Ctx.Ph(s).Int("idx")).DefaultIfEmpty(0).Max()) + 1;
        double w = E.Deck.Size.Width * .35, h = E.Deck.Size.Height * .4; var b = new Box((E.Deck.Size.Width - w) / 2, (E.Deck.Size.Height - h) / 2, w, h);
        var e = Shp.Frag($"<p:sp><p:nvSpPr><p:cNvPr id=\"{Shp.NextId(E.Tree)}\" name=\"{label} プレースホルダー {idx}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph {(type == "obj" ? "" : $"type=\"{type}\" ")}sz=\"quarter\" idx=\"{idx}\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{X.ToEmu(b.X)}\" y=\"{X.ToEmu(b.Y)}\"/><a:ext cx=\"{X.ToEmu(b.W)}\" cy=\"{X.ToEmu(b.H)}\"/></a:xfrm></p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"ja-JP\" altLang=\"en-US\"/><a:t>{(type is "obj" or "body" ? "マスター テキストの書式設定" : "アイコンをクリックして" + label + "を追加")}</a:t></a:r></a:p></p:txBody></p:sp>");
        E.Tree.Add(e); E.Sel.Clear(); E.Sel.Add(e);
    });

    void DeleteMasterPart()
    {
        if (!E.IsMasterView) return;
        var p = E.Part; bool ok = false, l = p.Root.Name.LocalName == "sldLayout"; var m = Master;
        E.Go(l ? m : E.Deck.Masters.FirstOrDefault(x => x != p) ?? p);
        E.Do(l ? "レイアウトの削除" : "マスターの削除", () => ok = l ? E.Deck.DeleteLayout(p) : E.Deck.DeleteMaster(p));
        if (!ok) { E.Go(p); Dialogs.Message("削除できません", "スライドで使用中か、最後の 1 つのため削除できません。"); }
    }
}
