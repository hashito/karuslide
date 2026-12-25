using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Hakushi;

/// <summary>
/// The single command registry of the window. Keys, the top bar, the action bar, the bottom bar, the file menu,
/// the toolbox and the search all run commands by id through <see cref="RunCommand"/>; the AI protocol does too.
/// </summary>
sealed partial class MainWindow
{
    Registry cmds;
    internal Registry Commands => cmds;

    /// <summary>Runs a command; with arguments when it accepts them directly (otherwise its dialogs read them in AI mode).</summary>
    internal void RunCommand(string id, IDictionary<string, object> args = null)
    {
        var c = cmds.Find(id) ?? throw new ArgumentException("コマンドがありません: " + id);
        Invoke(c, args);
    }

    void Invoke(Cmd c, IDictionary<string, object> args)
    {
        if (E.Deck == null) return;
        if (c.Direct != null && args != null && args.Count > 0) Ui.Guard(() => c.Direct(args));
        else Ui.Guard(c.Run);
        Later();
    }

    void Commands0()
    {
        cmds = new Registry(() => { ribbon.BuildAll(); return ribbon.Commands; });
        ribbon.Invoke = Invoke;
        Cmd C(string id, string name, string icon, Action run, string keys = null, string tab = null, string tip = null, Func<bool> enabled = null) => cmds.Add(new Cmd { Id = id, Name = name, Icon = icon, Run = run, Keys = keys, Tab = tab, Group = tab == null ? "ファイル" : null, Tip = tip ?? keys, Enabled = enabled ?? (() => true) });

        // ---- file
        C("file.new", "新規", "new", () => NewDeck(), "Ctrl+N");
        C("file.open", "開く", "open", OpenDialog, "Ctrl+O").Args.Add(new ArgSpec("path", "path", true, null, null, ".pptx などのファイル"));
        C("file.save", "上書き保存", "save", () => Save(), "Ctrl+S");
        C("file.saveAs", "名前を付けて保存", "save", () => SaveAs(), "F12").Args.Add(new ArgSpec("path", "path", true, null, null, ".pptx / .ppsx / .potx"));
        C("file.saveCopy", "コピーを保存", "save", () => { E.EndText(); if (Dialogs.SaveFile("プレゼンテーション (*.pptx)|*.pptx", "コピー") is string f) E.Deck.SaveTo(f, true); }).Args.Add(new ArgSpec("path", "path", true));
        C("file.templates", "テンプレートから新規", "new", null).With(c => { c.Menu = () => Hakushi.Template.Themes.Select(t => (object)Ui.Item(t.Name, () => NewDeck(t))).ToArray(); c.Run = () => Ui.Menu(c.Menu()).Open(fileName); });
        C("file.recent", "最近使ったファイル", "open", null).With(c => { c.Menu = () => Settings.Recent.Where(File.Exists).Take(12).Select(f => (object)Ui.Item(System.IO.Path.GetFileName(f), () => OpenPath(f))).ToArray(); c.Run = () => Ui.Menu(c.Menu()).Open(fileName); });
        C("file.pdf", "PDF に書き出す", "pdf", ExportPdf);
        C("file.images", "画像に書き出す (PNG / JPEG)", "picture", ExportImages);
        C("file.video", "ビデオに書き出す (MP4)", "video", () => ExportFilm(false));
        C("file.gif", "GIF に書き出す", "play", () => ExportFilm(true));
        C("file.outline", "アウトラインをテキストに書き出す", "outlineview", () => { if (Dialogs.SaveFile("テキスト|*.txt", "アウトライン") is string f) File.WriteAllText(f, Outline.Text(E.Deck).Replace("\n", "\r\n"), new UTF8Encoding(true)); });
        C("file.print", "印刷", "print", Print, "Ctrl+P").NoAi = "Windows の印刷ダイアログ（プリンターの選択）を使うため。PDF に書き出して印刷してください";
        C("file.properties", "プロパティ", "info", () => Dialogs.Properties(E.Deck, (n, a) => E.Do(n, a)));
        C("file.compress", "画像の圧縮", "picture", Compress);
        C("file.inspect", "ドキュメント検査", "check", Inspect);
        C("file.final", "最終版にする / 解除する", "check", MarkFinal).Checked = () => Final;
        C("file.compare", "比較", "sorter", Compare);
        C("file.options", "オプション", "settings", OptionsDialog);
        C("file.about", App.Japanese + " について", "info", About);
        C("file.license", "ライセンス", "info", Licenses);
        C("file.newWindow", "新しいウィンドウ", "new", () => NewWindow(null));
        C("file.close", "閉じる", "close", Close, "Ctrl+W");
        C("file.menu", "ファイル", "open", () => FileMenu(fileName), null, null, "開く・保存・書き出し").Menu = FileItems;

        // ---- edit
        const string H = "home";
        C("edit.undo", "元に戻す", "undo", E.Undo, "Ctrl+Z", H, null, () => E.Deck?.Pkg.CanUndo == true);
        C("edit.redo", "やり直し", "redo", E.Redo, "Ctrl+Y", H, null, () => E.Deck?.Pkg.CanRedo == true);
        C("edit.repeat", "繰り返し", "redo", E.Repeat, "F4", H);
        C("edit.selectAll", "すべて選択", "select", () => { if (ListFocused) { thumbs.SelectAll(); sorter.SelectAll(); } else E.SelectAll(); }, "Ctrl+A", H);
        C("edit.copy", "コピー", "copy", () => { if (ListFocused) E.CopySlides(false); else E.Copy(); }, "Ctrl+C", H);
        C("edit.cut", "切り取り", "cut", () => { if (ListFocused) E.CopySlides(true); else E.Copy(true); }, "Ctrl+X", H);
        C("edit.paste", "貼り付け", "paste", () => E.Paste(), "Ctrl+V", H);
        C("edit.pasteSpecial", "形式を選択して貼り付け", "paste", PasteSpecial, "Ctrl+Alt+V", H);
        C("edit.pastePlain", "書式の貼り付け / テキストのみ貼り付け", "paste", () => { if (E.HasLook) E.ApplyFormat(); else E.Paste("text"); }, "Ctrl+Shift+V", H);
        C("edit.pickFormat", "書式のコピー", "painter", E.PickFormat, "Ctrl+Shift+C", H);
        C("edit.duplicate", "複製", "copy", () => { if (ListFocused) E.DuplicateSlides(); else E.Duplicate(); }, "Ctrl+D", H);
        C("edit.delete", "削除", "delete", E.Delete, "Delete", H, null, () => E.Sel.Count > 0);
        C("edit.find", "検索", "search", () => Pane("find", true), "Ctrl+F", H);
        C("edit.replace", "置換", "replace", () => Pane("find", true), "Ctrl+H", H).With(c =>
        {
            c.Args.Add(new ArgSpec("find", "string", true)); c.Args.Add(new ArgSpec("replace", "string", true)); c.Args.Add(new ArgSpec("case", "bool", false, null, false, "大文字と小文字を区別"));
            c.Direct = a => { int n = E.ReplaceAll(Ai.Str(a, "find") ?? throw new ArgumentException("find がありません。"), Ai.Str(a, "replace") ?? "", Ai.Bool(a, "case"), Ai.Bool(a, "word")); E.Say($"{n} 個を置換しました"); };
        });

        // ---- text
        C("text.bold", "太字", "bold", E.Bold, "Ctrl+B", H);
        C("text.italic", "斜体", "italic", E.Italic, "Ctrl+I", H);
        C("text.underline", "下線", "underline", () => E.Underline(), "Ctrl+U", H);
        C("text.clear", "書式のクリア", "clear", E.ClearFormat, "Ctrl+Space", H);
        C("text.fontDialog", "フォントの詳細設定", "font", FontDialog, "Ctrl+T", H);
        C("text.grow", "文字を大きく", "font+", () => E.Grow(1), "Ctrl+Shift+>", H);
        C("text.shrink", "文字を小さく", "font-", () => E.Grow(-1), "Ctrl+Shift+<", H);
        C("text.cycleCase", "大文字と小文字の切り替え", "case", E.CycleCase, "Shift+F3", H);
        C("text.superscript", "上付き", "sup", () => E.Baseline(30), "Ctrl+Shift++", H);
        C("text.subscript", "下付き", "sup", () => E.Baseline(-25), "Ctrl+=", H);
        C("text.alignLeft", "左揃え", "left", () => E.Align2("l"), "Ctrl+L", H);
        C("text.alignCenter", "中央揃え", "center", () => E.Align2("ctr"), "Ctrl+E", H);
        C("text.alignRight", "右揃え", "right", () => E.Align2("r"), "Ctrl+R", H);
        C("text.justify", "両端揃え", "just", () => E.Align2("just"), "Ctrl+J", H);
        C("text.color", "文字の色", "fontcolor", () => ColorMenu.Open(view, E, c => E.TextFill(c == null ? null : new XElement(N.A + "solidFill", c)), "自動"), null, H);
        C("text.link", "リンク", "link", () => Dialogs.Link(E, false), null, H);
        C("text.equation", "数式", "equation", InsertEquation, "Alt+=", H);
        C("text.levelUp", "レベルを上げる", "indent-", () => E.Level(-1), "Alt+Shift+←", H);
        C("text.levelDown", "レベルを下げる", "indent+", () => E.Level(1), "Alt+Shift+→", H);
        C("text.parasUp", "段落を上へ", "up", () => E.MoveParas(true), "Alt+Shift+↑", H);
        C("text.parasDown", "段落を下へ", "down", () => E.MoveParas(false), "Alt+Shift+↓", H);
        C("text.font", "フォント", "font", () => { if (Dialogs.Input("フォント", "フォント名", run == null ? "" : FontLabel(run)) is { Length: > 0 } f) E.Font(f); }, null, H).With(c => { c.Args.Add(new ArgSpec("name", "string", true, null, null, "フォント名")); c.Direct = a => E.Font(Ai.Str(a, "name") ?? throw new ArgumentException("name がありません。")); });
        C("text.size", "フォント サイズ", "font", () => { if (Dialogs.Input("フォント サイズ", "サイズ (pt)", run == null ? "18" : run.Size.ToString("0.#", X.Inv)) is string s && double.TryParse(s, NumberStyles.Float, X.Inv, out var v)) E.FontSize(v); }, null, H).With(c => { c.Args.Add(new ArgSpec("size", "number", true, null, null, "pt")); c.Direct = a => E.FontSize(Ai.Num(a, "size")); });

        // ---- shapes
        const string S = "shape";
        C("shape.group", "グループ化", "group", E.Group, "Ctrl+G", S);
        C("shape.ungroup", "グループ解除", "ungroup", E.Ungroup, "Ctrl+Shift+G", S);
        C("shape.regroup", "再グループ化", "group", E.Regroup, "Ctrl+Shift+J", S);
        C("shape.front", "最前面へ移動", "front", () => E.Order("front"), "Ctrl+Shift+]", S);
        C("shape.back", "最背面へ移動", "back", () => E.Order("back"), "Ctrl+Shift+[", S);
        C("shape.rotateLeft", "左へ 15 度回転", "rotate", () => E.Rotate(-15), "Alt+←", S);
        C("shape.rotateRight", "右へ 15 度回転", "rotate", () => E.Rotate(15), "Alt+→", S);
        C("shape.fill", "塗りつぶし", "fill", () => FillMenu(view), null, S);
        C("shape.line", "枠線", "outline", () => LineMenu(view), null, S);
        C("menu.shape", "図形のメニュー", "more", () => ShapeMenu().Open(view, PlacementMode.MousePoint), null, S, "右クリックのメニュー").Menu = () => ShapeMenu().Items.Cast<object>().ToArray();

        // ---- slides
        const string L = "insert";
        C("slide.add", "新しいスライド", "slide+", () => E.NewSlide(), "Ctrl+M", L).With(c =>
        {
            c.Args.Add(new ArgSpec("layout", "string", false, null, null, "レイアウト名（例: タイトルとコンテンツ）")); c.Args.Add(new ArgSpec("at", "number", false, null, null, "入れる位置（1 から）"));
            c.Direct = a =>
            {
                Part lay = null;
                if (Ai.Str(a, "layout") is string n) lay = E.Deck.Masters.SelectMany(E.Deck.LayoutsOf).FirstOrDefault(y => Registry.Norm(Deck.LayoutName(y)) == Registry.Norm(n)) ?? E.Deck.Masters.SelectMany(E.Deck.LayoutsOf).FirstOrDefault(y => Hakushi.Template.LayoutAliases(n).Any(x => Registry.Norm(Deck.LayoutName(y)) == Registry.Norm(x))) ?? throw new ArgumentException("レイアウトがありません: " + n);
                if (Ai.Get(a, "at") != null) E.Go(Math.Max(0, (int)Ai.Num(a, "at") - 2));
                if (Ai.Get(a, "at") != null && (int)Ai.Num(a, "at") <= 1) { E.NewSlide(lay); if (E.Index != 0) E.MoveSlides(0); }
                else E.NewSlide(lay);
            };
        });
        C("slide.delete", "スライドの削除", "delete", E.DeleteSlides, null, L).With(c => { c.Args.Add(new ArgSpec("slide", "number", false, null, null, "番号（1 から）。省略すると今のスライド")); c.Direct = a => { E.Go((int)Ai.Num(a, "slide") - 1); E.DeleteSlides(); }; });
        C("slide.duplicate", "スライドの複製", "copy", E.DuplicateSlides, "Ctrl+Shift+D", L);
        C("slide.move", "スライドの移動", "sorter", () => { if (Dialogs.Input("スライドの移動", "移動先の番号", (E.Index + 1).ToString(X.Inv)) is string s && int.TryParse(s, out var to)) MoveSlideTo(E.Index, to); }, null, L).With(c =>
        {
            c.Args.Add(new ArgSpec("slide", "number", false, null, null, "動かすスライド（1 から）。省略すると今のスライド")); c.Args.Add(new ArgSpec("to", "number", true, null, null, "移動先（1 から）"));
            c.Direct = a => MoveSlideTo(Ai.Get(a, "slide") == null ? E.Index : (int)Ai.Num(a, "slide") - 1, (int)Ai.Num(a, "to"));
        });
        C("slide.up", "スライドを前へ", "up", () => E.ShiftSlides(-1), "Ctrl+↑ (一覧)", L);
        C("slide.down", "スライドを後へ", "down", () => E.ShiftSlides(1), "Ctrl+↓ (一覧)", L);
        C("slide.first", "スライドを先頭へ", "up", () => E.MoveSlides(0), "Ctrl+Shift+↑ (一覧)", L);
        C("slide.last", "スライドを最後へ", "down", () => E.MoveSlides(E.Slides.Count), "Ctrl+Shift+↓ (一覧)", L);
        C("slide.go", "スライドへ移動", "next", () => { if (Dialogs.Input("スライドへ移動", "番号", (E.Index + 1).ToString(X.Inv)) is string s && int.TryParse(s, out var n)) E.Go(n - 1); }, null, L).With(c => { c.Args.Add(new ArgSpec("slide", "number", true)); c.Direct = a => E.Go((int)Ai.Num(a, "slide") - 1); });
        C("slide.next", "次のスライド", "next", () => E.Go(E.Index + 1), "PageDown", L);
        C("slide.prev", "前のスライド", "prev", () => E.Go(E.Index - 1), "PageUp", L);
        C("slide.hide", "非表示スライド", "hide", E.HideSlides, null, L);
        C("menu.slide", "スライドのメニュー", "more", () => SlideMenu(null).Open(thumbs, PlacementMode.MousePoint), null, L, "スライド一覧の右クリック").Menu = () => SlideMenu(null).Items.Cast<object>().ToArray();
        C("comment.add", "新しいコメント", "comment", () => AddComment(null), "Ctrl+Alt+M", "review");

        // ---- show
        const string W = "show";
        C("show.start", "最初から発表", "show", () => Show(0), "F5", W).With(c => { c.Args.Add(new ArgSpec("from", "number", false, null, 1, "始めるスライド（1 から）")); c.Direct = a => Show((int)Ai.Num(a, "from", 1) - 1); });
        C("show.fromCurrent", "今のスライドから発表", "slide", () => Show(E.Index), "Shift+F5", W);
        C("show.presenter", "発表者ツールで発表", "monitor", () => SlideShow.Run(E, E.Index, presenter: true), "Alt+F5", W);
        C("show.stop", "発表を終える", "stop", () => SlideShow.Current?.Close(), "Esc (発表中)", W, null, () => SlideShow.Current != null);
        C("show.next", "発表: 次へ", "next", () => SlideShow.Current?.Player.Next(), "→ (発表中)", W, null, () => SlideShow.Current != null);
        C("show.prev", "発表: 前へ", "prev", () => SlideShow.Current?.Player.Prev(), "← (発表中)", W, null, () => SlideShow.Current != null);

        // ---- view
        const string V = "view";
        C("view.palette", "やりたいことを入力", "search", OpenPalette, "Alt+Q / Ctrl+K", V).Palette = false;
        C("view.toolbox", "道具箱を開く / 閉じる", "tools", () => { if (drawer.IsVisible) CloseDrawer(); else OpenDrawer(ribbon.Current ?? "home"); }, "Ctrl+F1", V);
        C("view.formatTools", "書式の道具", "settings", () => OpenDrawer(ContextTab() ?? "home"), null, V, "選んだものの道具箱を開く");
        C("view.help", "キー操作の一覧", "help", Help, "F1", V);
        C("view.guides", "ガイドの表示", "guides", () => Flag("guides"), "Alt+F9", V).Checked = () => view.ShowGuides;
        C("view.grid", "グリッドの表示", "grid", () => Flag("grid"), "Shift+F9", V).Checked = () => view.ShowGrid;
        C("view.ruler", "ルーラーの表示", "ruler", () => ShowRuler(!rulerH.IsVisible), "Alt+Shift+F9", V).Checked = () => rulerH.IsVisible;
        C("view.selection", "オブジェクトの選択と表示", "list", () => Pane("selection"), "Alt+F10", V);
        C("view.spell", "スペル チェック", "spell", () => Pane("spell", true), "F7", V);
        C("view.fit", "ウィンドウに合わせる", "fit", view.ZoomFit, "Ctrl+Alt+O", V);
        C("view.zoom", "表示倍率", "search", ZoomDialog, null, V).With(c => { c.Args.Add(new ArgSpec("percent", "number", true, null, null, "10〜400")); c.Direct = a => view.SetZoom(Math.Max(10, Math.Min(400, Ai.Num(a, "percent"))) / 100); });
        C("view.thumbs", "スライドの一覧を出す / しまう", "list", () => ShowThumbs(!thumbScroll.IsVisible), null, V).Checked = () => thumbScroll.IsVisible;
        C("view.notes", "ノートを出す / しまう", "notes", () => ShowNotes(center.RowDefinitions[2].ActualHeight < 10), null, V);
        C("view.sorter", "並べて見る", "sorter", () => Mode(mode == "sorter" ? "normal" : "sorter"), null, V).Checked = () => mode == "sorter";
        C("view.focusNext", "次の場所へ (スライド / 一覧 / ノート)", "next", () => { if (view.HasFocus) thumbs.Focus(); else if (thumbs.IsKeyboardFocused) notes.Focus(); else view.TakeFocus(); }, "F6", V).NoAi = "キーボードの移動だけの操作のため（AI には select を使ってください）";
        foreach (var c in cmds.All.Where(c => c.Id.StartsWith("file.", StringComparison.Ordinal))) c.Tip ??= "ファイル";
    }

    bool ListFocused => thumbs.IsKeyboardFocused || sorter.IsKeyboardFocused;

    /// <summary>Moves slide i (0-based) so that it ends up at position to (1-based).</summary>
    void MoveSlideTo(int i, int to)
    {
        if (i < 0 || i >= E.Slides.Count) throw new ArgumentException("スライドの番号が範囲外です。");
        to = Math.Max(1, Math.Min(E.Slides.Count, to));
        E.Go(i);
        E.MoveSlides(to - 1 > i ? to : to - 1);
    }

    object[] FileItems()
    {
        var recent = Settings.Recent.Where(File.Exists).Take(12).Select(f => (object)Ui.Item(System.IO.Path.GetFileName(f), () => OpenPath(f)).With(i => i.ToolTip = f)).ToList();
        MenuItem I(string id) { var c = cmds.Find(id); return Ui.Item(c.Name, () => Invoke(c, null), c.Icon, c.Keys, c.Enabled()); }
        return new object[] { I("file.new"), Ui.Sub("テンプレートから新規", Hakushi.Template.Themes.Select(t => (object)Ui.Item(t.Name, () => NewDeck(t)))), I("file.newWindow"), I("file.open"), recent.Count > 0 ? Ui.Sub("最近使ったファイル", recent) : null, new Separator(),
            I("file.save"), I("file.saveAs"), I("file.saveCopy"),
            Ui.Sub("エクスポート", new object[] { I("file.pdf"), I("file.images"), I("file.video"), I("file.gif"), I("file.outline") }, "export"),
            I("file.print"), new Separator(),
            I("file.properties"), I("file.compress"), I("file.inspect"), Ui.Item(Final ? "最終版の設定を解除" : "最終版にする", () => RunCommand("file.final")), I("file.compare"), I("file.options"), I("file.about"), I("file.license"), new Separator(), I("file.close") };
    }

    /// <summary>Keys: each one names a command of the registry.</summary>
    static readonly Dictionary<(ModifierKeys, Key), string> keys = new()
    {
        [(ModifierKeys.Control, Key.N)] = "file.new",
        [(ModifierKeys.Control, Key.O)] = "file.open",
        [(ModifierKeys.Control, Key.S)] = "file.save",
        [(ModifierKeys.None, Key.F12)] = "file.saveAs",
        [(ModifierKeys.Control, Key.P)] = "file.print",
        [(ModifierKeys.Control, Key.W)] = "file.close",
        [(ModifierKeys.None, Key.F5)] = "show.start",
        [(ModifierKeys.Shift, Key.F5)] = "show.fromCurrent",
        [(ModifierKeys.Alt, Key.F5)] = "show.presenter",
        [(ModifierKeys.Control, Key.F1)] = "view.toolbox",
        [(ModifierKeys.None, Key.F1)] = "view.help",
        [(ModifierKeys.Alt, Key.Q)] = "view.palette",
        [(ModifierKeys.Control, Key.K)] = "view.palette",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.P)] = "view.palette",
        [(ModifierKeys.Alt, Key.F9)] = "view.guides",
        [(ModifierKeys.Shift, Key.F9)] = "view.grid",
        [(ModifierKeys.Alt | ModifierKeys.Shift, Key.F9)] = "view.ruler",
        [(ModifierKeys.Alt, Key.F10)] = "view.selection",
        [(ModifierKeys.Control, Key.F)] = "edit.find",
        [(ModifierKeys.Control, Key.H)] = "edit.replace",
        [(ModifierKeys.None, Key.F7)] = "view.spell",
        [(ModifierKeys.Control, Key.M)] = "slide.add",
        [(ModifierKeys.Control | ModifierKeys.Alt, Key.O)] = "view.fit",
        [(ModifierKeys.Control | ModifierKeys.Alt, Key.M)] = "comment.add",
        [(ModifierKeys.None, Key.F6)] = "view.focusNext",
    };

    /// <summary>Keys that are left to a text field while one has the focus.</summary>
    static readonly Dictionary<(ModifierKeys, Key), string> editKeys = new()
    {
        [(ModifierKeys.Control, Key.Z)] = "edit.undo",
        [(ModifierKeys.Control, Key.Y)] = "edit.redo",
        [(ModifierKeys.None, Key.F4)] = "edit.repeat",
        [(ModifierKeys.Control, Key.A)] = "edit.selectAll",
        [(ModifierKeys.Control, Key.C)] = "edit.copy",
        [(ModifierKeys.Control, Key.Insert)] = "edit.copy",
        [(ModifierKeys.Control, Key.X)] = "edit.cut",
        [(ModifierKeys.Shift, Key.Delete)] = "edit.cut",
        [(ModifierKeys.Control, Key.V)] = "edit.paste",
        [(ModifierKeys.Shift, Key.Insert)] = "edit.paste",
        [(ModifierKeys.Control | ModifierKeys.Alt, Key.V)] = "edit.pasteSpecial",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.V)] = "edit.pastePlain",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.C)] = "edit.pickFormat",
        [(ModifierKeys.Control, Key.D)] = "edit.duplicate",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.D)] = "slide.duplicate",
        [(ModifierKeys.Control, Key.B)] = "text.bold",
        [(ModifierKeys.Control, Key.I)] = "text.italic",
        [(ModifierKeys.Control, Key.U)] = "text.underline",
        [(ModifierKeys.Control, Key.Space)] = "text.clear",
        [(ModifierKeys.Control, Key.T)] = "text.fontDialog",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.OemPeriod)] = "text.grow",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.OemComma)] = "text.shrink",
        [(ModifierKeys.Shift, Key.F3)] = "text.cycleCase",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.OemPlus)] = "text.superscript",
        [(ModifierKeys.Control, Key.OemPlus)] = "text.subscript",
        [(ModifierKeys.Control, Key.E)] = "text.alignCenter",
        [(ModifierKeys.Control, Key.J)] = "text.justify",
        [(ModifierKeys.Control, Key.L)] = "text.alignLeft",
        [(ModifierKeys.Control, Key.R)] = "text.alignRight",
        [(ModifierKeys.Alt, Key.OemPlus)] = "text.equation",
        [(ModifierKeys.Alt | ModifierKeys.Shift, Key.OemMinus)] = "text.equation",
        [(ModifierKeys.Control, Key.G)] = "shape.group",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.G)] = "shape.ungroup",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.J)] = "shape.regroup",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.OemCloseBrackets)] = "shape.front",
        [(ModifierKeys.Control | ModifierKeys.Shift, Key.OemOpenBrackets)] = "shape.back",
        [(ModifierKeys.Alt | ModifierKeys.Shift, Key.Left)] = "text.levelUp",
        [(ModifierKeys.Alt | ModifierKeys.Shift, Key.Right)] = "text.levelDown",
        [(ModifierKeys.Alt | ModifierKeys.Shift, Key.Up)] = "text.parasUp",
        [(ModifierKeys.Alt | ModifierKeys.Shift, Key.Down)] = "text.parasDown",
    };

    /// <summary>The command a key press means here, or null.</summary>
    string KeyCommand(ModifierKeys m, Key k, bool typing)
    {
        if (keys.TryGetValue((m, k), out var id)) return id;
        if (typing) return null;
        bool list = ListFocused;
        if (list && m == ModifierKeys.Control && k == Key.Up) return "slide.up";
        if (list && m == ModifierKeys.Control && k == Key.Down) return "slide.down";
        if (list && m == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.Up) return "slide.first";
        if (list && m == (ModifierKeys.Control | ModifierKeys.Shift) && k == Key.Down) return "slide.last";
        if (m == ModifierKeys.Control && k == Key.OemCloseBrackets && E.Editing) return "text.grow";
        if (m == ModifierKeys.Alt && k is Key.Left or Key.Right && !E.Editing && E.Sel.Count > 0) return k == Key.Left ? "shape.rotateLeft" : "shape.rotateRight";
        return editKeys.TryGetValue((m, k), out id) ? id : null;
    }
}
