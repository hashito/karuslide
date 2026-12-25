using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace Hakushi;

sealed partial class MainWindow
{
    string paneId, paneKey;
    bool paneStale;
    static readonly Dictionary<string, string> PaneNames = new() { ["format"] = "書式設定", ["selection"] = "選択", ["anim"] = "アニメーション ウィンドウ", ["comments"] = "コメント", ["find"] = "検索と置換", ["spell"] = "スペル チェック", ["order"] = "読み上げ順序", ["access"] = "アクセシビリティ", ["compare"] = "変更履歴" };

    internal void Pane(string id, bool force = false)
    {
        if (pane.IsVisible && paneId == id && !force) { pane.Visibility = Visibility.Collapsed; Later(); return; }
        bool same = pane.IsVisible && paneId == id;
        paneId = id; paneKey = null; pane.Visibility = Visibility.Visible;
        if (!same || id != "find") SyncPane(); else (findBox ?? notes).Focus();
        Later();
    }

    /// <summary>Rebuilds the pane when what it shows has changed, but never under the cursor of the user.</summary>
    void SyncPane()
    {
        if (!pane.IsVisible || E.Deck == null) return;
        if (paneId is "find" or "compare" && paneKey != null) return;
        var key = paneId + E.Part?.Name + (paneId is "spell" or "access" ? "" : string.Join(",", E.Sel.Select(Shp.Id)));
        if (key == paneKey && (!paneStale || pane.IsKeyboardFocusWithin && Keyboard.FocusedElement is TextBox && paneId != "format")) return;
        if (paneId is "spell" && key == paneKey) return;
        paneKey = key; paneStale = false;
        double at = (pane.Child as DockPanel)?.Children.OfType<ScrollViewer>().FirstOrDefault()?.VerticalOffset ?? 0;
        var d = new DockPanel { Width = 306 };
        var x = Ui.IconBtn("close", "閉じる", () => { pane.Visibility = Visibility.Collapsed; Later(); }, 11); DockPanel.SetDock(x, Dock.Right);
        var head = new DockPanel { Margin = new Thickness(14, 8, 8, 4), Children = { x, Ui.Text(PaneNames[paneId], 14, null, true) } }; DockPanel.SetDock(head, Dock.Top);
        FrameworkElement body = paneId switch { "format" => FormatPane(), "selection" => SelectionPane(), "anim" => AnimPane(), "comments" => CommentPane(), "find" => FindPane(), "spell" => SpellPane(), "access" => AccessPane(), "order" => ReadingOrderPane(), _ => ComparePane() };
        body.Margin = new Thickness(14, 4, 14, 14);
        var sv = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        d.Children.Add(head); d.Children.Add(sv); pane.Child = d; sv.ScrollToVerticalOffset(at);
        L.Apply(pane);
    }

    // ---- format -----------------------------------------------------------------------------------------------

    FrameworkElement FormatPane()
    {
        var p = new StackPanel();
        if (E.Sel.Count == 0)
        {
            p.Children.Add(Ui.Head("背景"));
            p.Children.Add(Ui.Btn("塗りつぶしを変更…", () => BackgroundMenu(p), null, false).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
            p.Children.Add(Ui.Text("図形を選ぶと、塗りつぶし、線、効果、位置、文字の設定が表示されます。", 12, Ui.Muted).Margin(0, 14));
            return p;
        }
        var s = E.Sel[0]; var sp = Shp.SpPr(s); var b0 = First; var leaf = Shp.Kind(s) is "sp" or "pic" or "cxnSp"; bool line = Shp.IsLine(s);
        Button Pick(string t, Action<UIElement> open) { Button b = null; b = Ui.Btn(t, () => open(b), null, false); b.HorizontalAlignment = HorizontalAlignment.Left; return b; }
        NumBox Nb(double v, double min, double max, double step, string unit, Action<double> set) => new(v, min, max, step, unit, set, 96);
        if (leaf && !line)
        {
            p.Children.Add(Ui.Head("塗りつぶし"));
            p.Children.Add(Ui.Field("色・画像", Pick("変更…", FillMenu)));
            if (X.FillOf(sp) is XElement f && f.Name.LocalName == "solidFill" && f.Elements().FirstOrDefault() is XElement c) p.Children.Add(Ui.Field("透明度", Nb(100 - c.Element(N.A + "alpha").Num("val", 1e5) / 1000, 0, 100, 5, "%", v => E.Props("透明度", (_, q) => { if (X.FillOf(q)?.Elements().FirstOrDefault() is XElement k) { k.Element(N.A + "alpha")?.Remove(); if (v > 0) k.Add(new XElement(N.A + "alpha", new XAttribute("val", (int)((100 - v) * 1000)))); } }))));
        }
        if (leaf)
        {
            var ln = sp.El(N.A + "ln");
            p.Children.Add(Ui.Head("線")); p.Children.Add(Ui.Field("色", Pick("変更…", LineMenu)));
            p.Children.Add(Ui.Field("幅", Nb(ln.Num("w", 12700) / 12700, 0, 200, .25, "pt", E.LineWidth)));
            p.Children.Add(Ui.Field("実線/点線", Ui.Combo(DashNames, ln.El(N.A + "prstDash").Str("val") ?? "solid", E.LineDash)));
            p.Children.Add(Ui.Field("一重/多重線", Ui.Combo(new[] { ("sng", "一重線"), ("dbl", "二重線"), ("thickThin", "太線と細線"), ("thinThick", "細線と太線"), ("tri", "三重線") }, ln.Str("cmpd") ?? "sng", E.LineCompound)));
            p.Children.Add(Ui.Field("線の先端", Ui.Combo(new[] { ("flat", "フラット"), ("rnd", "丸"), ("sq", "四角") }, ln.Str("cap") ?? "flat", E.LineCap)));
            p.Children.Add(Ui.Field("線の結合", Ui.Combo(new[] { ("round", "丸"), ("bevel", "面取り"), ("miter", "角") }, ln?.Elements().FirstOrDefault(x => x.Name.LocalName is "round" or "bevel" or "miter")?.Name.LocalName ?? "miter", E.LineJoin)));
            if (line || Shp.Kind(s) == "cxnSp" || Shp.SpPr(s).El(N.A + "custGeom") != null)
            {
                var sizes = new[] { ("sm", "小"), ("med", "中"), ("lg", "大") }; XElement h = ln.El(N.A + "headEnd"), t = ln.El(N.A + "tailEnd");
                p.Children.Add(Ui.Field("始点の矢印", Ui.Row(Ui.Combo(ArrowNames, h.Str("type") ?? "none", v => E.Arrow(true, v), 100), Ui.Combo(sizes, h.Str("w") ?? "med", v => E.Arrow(true, null, v, v), 52).Margin(4))));
                p.Children.Add(Ui.Field("終点の矢印", Ui.Row(Ui.Combo(ArrowNames, t.Str("type") ?? "none", v => E.Arrow(false, v), 100), Ui.Combo(sizes, t.Str("w") ?? "med", v => E.Arrow(false, null, v, v), 52).Margin(4))));
            }
            var sh = sp.El(N.A + "effectLst").El(N.A + "outerShdw");
            double blur = sh.Px("blurRad", 6), dist = sh.Px("dist", 4), dir = sh.Num("dir", 2700000) / 60000, al = sh?.Descendants(N.A + "alpha").FirstOrDefault().Num("val", 1e5) / 1000 ?? 40, sx = sh.Num("sx", 1e5) / 1000; string clr = sh == null ? "000000" : ColorMath.Hex(E.Ctx.ClrIn(sh) ?? Colors.Black);
            void Sh() => E.Effect("outerShdw", Shadow("outerShdw", blur, dist, dir, al / 100, clr, sx), "shadow");
            p.Children.Add(Ui.Head("影")); p.Children.Add(Ui.Check("影を付ける", sh != null, v => { if (v) Sh(); else E.Effect("outerShdw", null); }));
            if (sh != null)
            {
                p.Children.Add(Ui.Field("色", Pick("変更…", at => ColorMenu.Open(at, E, c => { clr = ColorMath.Hex(E.Ctx.Clr(c)); Sh(); }))));
                p.Children.Add(Ui.Field("透明度", Nb(100 - al, 0, 100, 5, "%", v => { al = 100 - v; Sh(); }))); p.Children.Add(Ui.Field("サイズ", Nb(sx, 1, 200, 1, "%", v => { sx = v; Sh(); }))); p.Children.Add(Ui.Field("ぼかし", Nb(blur * .75, 0, 100, 1, "pt", v => { blur = v / .75; Sh(); }))); p.Children.Add(Ui.Field("角度", Nb(dir, 0, 359, 15, "°", v => { dir = v; Sh(); }))); p.Children.Add(Ui.Field("距離", Nb(dist * .75, 0, 200, 1, "pt", v => { dist = v / .75; Sh(); })));
            }
            p.Children.Add(Ui.Field("その他の効果", Pick("選択…", at => Ui.Menu(EffectItems()).Open(at))));
        }
        p.Children.Add(Ui.Head("サイズと位置"));
        p.Children.Add(Ui.Field("高さ", Nb(b0.H / Cm, 0, 500, .1, "cm", v => Resize(null, v * Cm)))); p.Children.Add(Ui.Field("幅", Nb(b0.W / Cm, 0, 500, .1, "cm", v => Resize(v * Cm, null))));
        p.Children.Add(Ui.Field("回転", Nb(b0.Rot, -3600, 3600, 5, "°", v => E.Boxes("回転", (_, b) => { b.Rot = v; return b; })))); p.Children.Add(Ui.Field("横位置", Nb(b0.X / Cm, -500, 500, .1, "cm", v => E.Boxes("位置", (_, b) => { b.X = v * Cm; return b; })))); p.Children.Add(Ui.Field("縦位置", Nb(b0.Y / Cm, -500, 500, .1, "cm", v => E.Boxes("位置", (_, b) => { b.Y = v * Cm; return b; }))));
        if (Shp.Inner(s).Elements().FirstOrDefault(x => x.Name.LocalName.StartsWith("nv", StringComparison.Ordinal))?.Elements().FirstOrDefault(x => x.Name.LocalName is "cNvSpPr" or "cNvPicPr") is XElement nv)
        {
            var lk = nv.Elements().FirstOrDefault(x => x.Name.LocalName is "spLocks" or "picLocks");
            p.Children.Add(Ui.Check("縦横比を固定する", lk.Bool("noChangeAspect"), v => E.Do("縦横比の固定", () => { if (lk == null) nv.AddFirst(lk = new XElement(N.A + (nv.Name.LocalName == "cNvPicPr" ? "picLocks" : "spLocks"))); lk.Set("noChangeAspect", v ? "1" : null); })));
        }
        if (Shp.TxBody(s) != null)
        {
            ReadText(); var bp = bodyProps ?? new BodyProps();
            p.Children.Add(Ui.Head("テキスト ボックス"));
            p.Children.Add(Ui.Field("垂直方向", Ui.Combo(new[] { ("t", "上揃え"), ("ctr", "上下中央"), ("b", "下揃え") }, bp.Anchor, E.Anchor)));
            p.Children.Add(Ui.Field("自動調整", Ui.Combo(new[] { ("noAutofit", "自動調整なし"), ("normAutofit", "はみ出す場合だけ縮小"), ("spAutoFit", "図形のサイズを調整") }, bp.Fit == "shape" ? "spAutoFit" : bp.Fit == "font" ? "normAutofit" : bp.Fit is "none" or null ? "noAutofit" : bp.Fit, E.Autofit)));
            p.Children.Add(Ui.Check("図形内でテキストを折り返す", bp.Wrap != "none", v => E.BodyPr("折り返し", e => e.Set("wrap", v ? "square" : "none"))));
            foreach (var (l, a, v0) in new[] { ("左余白", "lIns", bp.L), ("右余白", "rIns", bp.R), ("上余白", "tIns", bp.T), ("下余白", "bIns", bp.B) }) p.Children.Add(Ui.Field(l, Nb(v0 / Cm, 0, 50, .1, "cm", v => E.BodyPr("余白", e => e.Set(a, X.S(X.ToEmu(v * Cm)))))));
        }
        p.Children.Add(Ui.Head("名前と説明"));
        var name = new TextBox { Text = Shp.Name(s), Height = 26 }; name.LostKeyboardFocus += (_, _) => { if (name.Text.Length > 0 && s.Parent != null && name.Text != Shp.Name(s)) Ui.Guard(() => E.Rename(s, name.Text)); };
        p.Children.Add(Ui.Field("名前", name)); p.Children.Add(Ui.Field("代替テキスト", Ui.Btn("編集…", AltText, null, false)));
        return p;
    }

    // ---- selection -----------------------------------------------------------------------------------------------

    FrameworkElement SelectionPane()
    {
        var p = new StackPanel();
        p.Children.Add(Ui.Row(Ui.Btn("すべて表示", () => E.Hide(Editor.All(E.Tree), false), null, false), Ui.Btn("すべて非表示", () => E.Hide(Shp.Children(E.Tree), true), null, false).Margin(6), Ui.IconBtn("up", "前面へ移動", () => E.Order("forward"), 13).Margin(8), Ui.IconBtn("down", "背面へ移動", () => E.Order("backward"), 13)).Margin(0, 0, 0, 8));
        void Add(XElement s, int lv)
        {
            bool on = E.Sel.Contains(s); var row = new DockPanel { Height = 28, Background = on ? Ui.Res<Brush>("On") : Brushes.Transparent };
            var eye = Ui.IconBtn(Shp.Hidden(s) ? "hide" : "eye", "表示/非表示", () => E.Hide(new[] { s }, !Shp.Hidden(s)), 13); var lk = Ui.IconBtn("lock", Editor.Locked(s) ? "ロック解除" : "ロック", () => { E.Select(s); E.SetLocked(!Editor.Locked(s)); }, 12); lk.Opacity = Editor.Locked(s) ? 1 : .25;
            DockPanel.SetDock(eye, Dock.Right); DockPanel.SetDock(lk, Dock.Right); row.Children.Add(eye); row.Children.Add(lk);
            var t = Ui.Text(Shp.Name(s) ?? "", 12).With(x => { x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; x.Margin = new Thickness(6 + lv * 16, 0, 4, 0); }); row.Children.Add(t);
            row.MouseLeftButtonDown += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject o && (eye.IsMouseOver || lk.IsMouseOver)) return;
                if (e.ClickCount == 2) { if (Dialogs.Input("名前の変更", "名前", Shp.Name(s)) is { Length: > 0 } n) E.Rename(s, n); return; }
                E.EndText(); if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) E.Toggle(s); else E.Select(s);
            };
            p.Children.Add(row);
            if (Shp.IsGroup(s)) foreach (var c in Shp.Children(s).Reverse()) Add(c, lv + 1);
        }
        foreach (var s in Shp.Children(E.Tree).Reverse()) Add(s, 0);
        return p;
    }

    // ---- animation ---------------------------------------------------------------------------------------------------

    FrameworkElement AnimPane()
    {
        var p = new StackPanel(); if (E.IsMasterView) return p;
        var l = Anims.Read(E.Part.Root); animSel.RemoveAll(i => i >= l.Count);
        p.Children.Add(Ui.Row(Ui.Btn(Ui.Row(Ui.Icon("play", 12), Ui.Text("再生").Margin(6)), () => Preview(false), null, false), Ui.IconBtn("up", "前へ移動", () => ShiftAnim(-1), 13).Margin(8), Ui.IconBtn("down", "後へ移動", () => ShiftAnim(1), 13), Ui.IconBtn("delete", "削除", DeleteAnims, 13)).Margin(0, 0, 0, 8));
        if (l.Count == 0) p.Children.Add(Ui.Text("図形を選んで「追加」から効果を付けます。", 12, Ui.Muted));
        int n = 0; var names = Editor.All(E.Tree).GroupBy(Shp.Id).ToDictionary(g => g.Key, g => g.First()); double t = 0, end = 0; int trig = 0;
        double total = Math.Max(2, l.Sum(f => f.Delay + Math.Min(f.Total, 20)) / 2);
        for (int i = 0; i < l.Count; i++)
        {
            var f = l[i]; int k = i;
            if (f.TriggerShape != trig) { trig = f.TriggerShape; if (trig != 0) p.Children.Add(Ui.Text("トリガー: " + (names.TryGetValue(trig, out var q) ? Shp.Name(q) : "?"), 11, Ui.Muted).Margin(0, 8, 0, 2)); }
            if (f.Trigger == Trigger.Click) { if (trig == 0) n++; t = end = 0; } else if (f.Trigger == Trigger.After) t = end;
            double at = t + f.Delay; end = Math.Max(end, at + Math.Min(f.Total, 60));
            var who = names.TryGetValue(f.Shape, out var s) ? Shp.Name(s) + (f.Para >= 0 && Shp.TxBody(s)?.Elements(N.A + "p").ElementAtOrDefault(f.Para) is XElement pp ? ": " + Txt.ParaText(pp) : "") : "?";
            var row = new DockPanel { MinHeight = 34, Background = animSel.Contains(i) || animSel.Count == 0 && E.Sel.Any(x => Shp.Id(x) == f.Shape) ? Ui.Res<Brush>("On") : Brushes.Transparent, ToolTip = $"{f.Label} - {who}" };
            var no = Ui.Text(f.Trigger == Trigger.Click && trig == 0 ? n.ToString(X.Inv) : f.Trigger == Trigger.Click ? "▸" : f.Trigger == Trigger.After ? "◷" : "", 11, Ui.Muted); no.Width = 22; no.TextAlignment = TextAlignment.Center; row.Children.Add(no); row.Children.Add(Ui.Icon(f.Class == "path" ? "path" : "star", 14, ClassBrush(f.Class)));
            var bar = new Border { Height = 4, Width = Math.Max(3, Math.Min(190, f.Total / total * 190)), Margin = new Thickness(Math.Min(180, at / total * 190), 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Background = ClassBrush(f.Class), CornerRadius = new CornerRadius(2) };
            row.Children.Add(Ui.Col(Ui.Text($"{f.Label}  {who}", 11.5).With(x => { x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; }), bar).With(c => { c.Margin = new Thickness(8, 3, 0, 3); c.VerticalAlignment = VerticalAlignment.Center; }));
            row.MouseLeftButtonDown += (_, e) => { bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0; if (!ctrl) animSel.Clear(); if (!animSel.Remove(k)) animSel.Add(k); animSel.Sort(); if (s != null && !ctrl) E.Select(s); paneStale = true; Later(); };
            row.MouseRightButtonUp += (_, _) => { if (!animSel.Contains(k)) { animSel.Clear(); animSel.Add(k); } Ui.Menu(Ui.Item("クリック時", () => Anim("開始", x => x.Trigger = Trigger.Click)), Ui.Item("直前の動作と同時", () => Anim("開始", x => x.Trigger = Trigger.With)), Ui.Item("直前の動作の後", () => Anim("開始", x => x.Trigger = Trigger.After)), new Separator(), Ui.Sub("効果のオプション", AnimOptions()), Ui.Item("削除", DeleteAnims, "delete")).IsOpen = true; };
            p.Children.Add(row);
        }
        return p;
    }
    void DeleteAnims() { var ix = AnimIndices(); animSel.Clear(); E.Animate("アニメーションの削除", l => { foreach (var i in Enumerable.Reverse(ix)) l.RemoveAt(i); }); }

    // ---- comments ---------------------------------------------------------------------------------------------------------

    void AddComment(Point? at)
    {
        if (E.IsMasterView) return;
        var p = at ?? (E.Sel.Count > 0 ? Shp.SlideBounds(E.Sel[0], E.Ctx).TopRight : new Point(20, 20));
        if (Dialogs.Input("新しいコメント", "コメント", "", true) is { Length: > 0 } t) { E.Do("コメント", () => Comments.Add(E.Deck, E.Part, Settings.Author, t, p)); Pane("comments", true); }
    }

    FrameworkElement CommentPane()
    {
        var p = new StackPanel(); if (E.IsMasterView) return p;
        p.Children.Add(Ui.Btn(Ui.Row(Ui.Icon("add", 12), Ui.Text("新規").Margin(6)), () => AddComment(null), null, false).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 10); }));
        var l = Comments.Read(E.Deck, E.Part);
        if (l.Count == 0) p.Children.Add(Ui.Text("このスライドにコメントはありません。", 12, Ui.Muted));
        foreach (var c in l)
        {
            var box = new StackPanel();
            void One(Comment x, bool reply)
            {
                var r = new StackPanel { Margin = new Thickness(reply ? 14 : 0, reply ? 8 : 0, 0, 0) };
                r.Children.Add(Ui.Row(Ui.Text(x.Author ?? "", 12, null, true), Ui.Text(x.Time.ToString("M/d H:mm", X.Inv), 11, Ui.Muted).Margin(8))); r.Children.Add(Ui.Text(x.Text, 12.5).Margin(0, 3));
                r.Children.Add(Ui.Row(reply ? null : Ui.Btn("返信", () => { if (Dialogs.Input("返信", "返信", "", true) is { Length: > 0 } t) E.Do("返信", () => Comments.Add(E.Deck, E.Part, Settings.Author, t, c.Pos, c)); }), Ui.Btn("編集", () => { if (Dialogs.Input("コメントの編集", "コメント", x.Text, true) is { Length: > 0 } t) E.Do("コメントの編集", () => Comments.Edit(x, t)); }), reply || !x.Modern ? null : Ui.Btn(x.Resolved ? "再び開く" : "解決", () => E.Do("コメントの解決", () => Comments.Resolve(x, !x.Resolved))), Ui.Btn("削除", () => E.Do("コメントの削除", () => Comments.Delete(E.Deck, E.Part, x)))).Margin(-6, 2));
                box.Children.Add(r);
            }
            One(c, false); foreach (var r in c.Replies) One(r, true);
            p.Children.Add(new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8), Opacity = c.Resolved ? .55 : 1, Child = box });
        }
        return p;
    }

    // ---- find ------------------------------------------------------------------------------------------------------------------

    TextBox findBox;
    FrameworkElement FindPane()
    {
        bool mc = false, word = false; var what = findBox = new TextBox { Height = 28 }; var with = new TextBox { Height = 28 }; var info = Ui.Text("", 11.5, Ui.Muted);
        if (E.Editing && E.Len > 0) what.Text = Txt.Plain(E.Body).Substring(E.Start, E.Len);
        void Next(bool back) { if (what.Text.Length == 0) return; info.Text = E.FindNext(what.Text, mc, word, back) ? $"{E.Find(what.Text, mc, word).Count()} 件" : "見つかりませんでした"; what.Focus(); }
        what.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Ui.Guard(() => Next((Keyboard.Modifiers & ModifierKeys.Shift) != 0)); } };
        what.Loaded += (_, _) => { what.Focus(); what.SelectAll(); };
        return Ui.Col(Ui.Text("検索する文字列", 12, Ui.Muted).Margin(0, 0, 0, 4), what, Ui.Text("置換後の文字列", 12, Ui.Muted).Margin(0, 10, 0, 4), with, Ui.Check("大文字と小文字を区別する", false, v => mc = v).Margin(0, 10), Ui.Check("完全に一致する単語だけ", false, v => word = v), Ui.Row(Ui.Btn("次を検索", () => Next(false), "Enter", false), Ui.Btn("前を検索", () => Next(true), "Shift+Enter", false).Margin(6)).Margin(0, 10), Ui.Row(Ui.Btn("置換", () => { E.ReplaceOne(what.Text, with.Text, mc, word); view.SyncText(); }, null, false), Ui.Btn("すべて置換", () => { if (what.Text.Length > 0) info.Text = $"{E.ReplaceAll(what.Text, with.Text, mc, word)} 件を置換しました"; }, null, false).Margin(6)).Margin(0, 6), info.Margin(0, 10));
    }

    // ---- spelling: the dictionary of Windows through the spell checker of the framework ----------------------------------------------

    FrameworkElement SpellPane()
    {
        var p = new StackPanel(); int n = 0;
        var t = new TextBox { SpellCheck = { IsEnabled = true }, Language = System.Windows.Markup.XmlLanguage.GetLanguage("en-US"), AcceptsReturn = true, Width = 10, Height = 10, Opacity = 0 };
        p.Children.Add(t);
        p.Children.Add(Ui.Text("英単語のつづりを調べます。日本語の文法は対象外です。", 11.5, Ui.Muted).Margin(0, 0, 0, 8));
        var ignore = new HashSet<string>(Settings.Get("words").Split(','), StringComparer.OrdinalIgnoreCase);
        foreach (var s in E.Slides)
            foreach (var (shape, cell, body) in Editor.Bodies(s))
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(Txt.Plain(body), @"[A-Za-z][a-z']{2,}"))
                {
                    if (n >= 100 || ignore.Contains(m.Value)) continue;
                    t.Text = m.Value;
                    if (t.GetSpellingError(0) is not SpellingError er) continue;
                    n++; var sug = er.Suggestions.Take(4).ToList(); var part = s; int at = m.Index; var word = m.Value;
                    var w = new WrapPanel { Margin = new Thickness(0, 3, 0, 0) };
                    foreach (var g in sug) w.Children.Add(Ui.Btn(g, () => { Fix(part, shape, cell, at, word, g); }, "置き換える", false).With(b => b.Margin = new Thickness(0, 0, 4, 4)));
                    w.Children.Add(Ui.Btn("無視", () => { ignore.Add(word); Settings.Set("words", string.Join(",", ignore)); paneKey = null; Later(); }));
                    p.Children.Add(new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 6, 0, 6), Child = Ui.Col(Ui.Btn(Ui.Row(Ui.Text(word, 13, new SolidColorBrush(Color.FromRgb(0xC0, 0x30, 0x30)), true), Ui.Text($"スライド {E.Slides.IndexOf(s) + 1}", 11, Ui.Muted).Margin(8)), () => E.Show(new Editor.Hit { Slide = part, Shape = shape, Cell = cell, Body = body, Start = at, Len = word.Length })).With(b => b.HorizontalAlignment = HorizontalAlignment.Left), w) });
                }
        if (n == 0) p.Children.Add(Ui.Text("問題は見つかりませんでした。"));
        return p;
    }
    void Fix(Part part, XElement shape, XElement cell, int at, string word, string g)
    {
        E.Show(new Editor.Hit { Slide = part, Shape = shape, Cell = cell, Start = at, Len = word.Length });
        if (Txt.Plain(E.Body).Length >= at + word.Length && Txt.Plain(E.Body).Substring(at, word.Length) == word) { E.Type(at, word.Length, g, false); view.SyncText(); }
        paneKey = null; Later();
    }

    // ---- accessibility ----------------------------------------------------------------------------------------------------------------

    public static IEnumerable<(Part Slide, XElement Shape, string Kind, string Text)> Check(Deck d)
    {
        var titles = new HashSet<string>();
        foreach (var s in d.Slides)
        {
            var c = new Ctx(d, s); var t = Shp.Children(Shp.Tree(s)).FirstOrDefault(e => Ctx.PhType(e) is "title" or "ctrTitle"); var txt = t == null ? "" : Txt.Plain(Shp.TxBody(t)).Trim();
            if (txt.Length == 0) yield return (s, t, "エラー", "スライドのタイトルがありません"); else if (!titles.Add(txt)) yield return (s, t, "ヒント", "タイトルが他のスライドと重複しています");
            foreach (var e in Editor.All(Shp.Tree(s)))
            {
                if (Shp.Hidden(e) || Editor.Decorative(e)) continue;
                if (Shp.Kind(e) is "pic" or "graphicFrame" && Shp.Table(e) == null && string.IsNullOrWhiteSpace(Shp.Alt(e))) yield return (s, e, "エラー", "代替テキストがありません: " + Shp.Name(e));
                if (Shp.Table(e) is XElement tb && !tb.Element(N.A + "tblPr").Bool("firstRow")) yield return (s, e, "エラー", "表に見出し行がありません");
                if (Shp.TxBody(e) is XElement b && Txt.Plain(b).Trim().Length > 0 && Low(d, s, c, e, b) is double r && r > 0) yield return (s, e, "警告", $"文字と背景のコントラストが低い ({r:0.0}:1)");
            }
        }
    }

    /// <summary>The contrast ratio when it is below the recommendation, otherwise zero.</summary>
    static double Low(Deck d, Part s, Ctx c, XElement e, XElement b)
    {
        var fills = c.Chain(Shp.Inner(e)).Select(x => X.FillOf(Shp.SpPr(x))).FirstOrDefault(f => f != null);
        Color bg;
        if (fills?.Name.LocalName == "solidFill") bg = c.ClrIn(fills) ?? Colors.White;
        else if (fills == null || fills.Name.LocalName == "noFill") { if (e.Elements(N.P + "style").Elements(N.A + "fillRef").FirstOrDefault() is XElement fr && fr.Int("idx") > 0 && fills == null) bg = c.ClrIn(fr) ?? Colors.White; else if (new Renderer(d, s).BackgroundBrush() is SolidColorBrush sb) bg = sb.Color; else return 0; }
        else return 0;
        var run = b.Descendants(N.A + "r").FirstOrDefault(); var f1 = run?.Element(N.A + "rPr").El(N.A + "solidFill");
        Color fg; if (f1 != null) fg = c.ClrIn(f1) ?? Colors.Black; else if (e.Elements(N.P + "style").Elements(N.A + "fontRef").FirstOrDefault() is XElement q && c.ClrIn(q) is Color k) fg = k; else fg = c.Scheme("tx1");
        static double L(Color x) { static double F(byte v) { double u = v / 255.0; return u <= .03928 ? u / 12.92 : Math.Pow((u + .055) / 1.055, 2.4); } return .2126 * F(x.R) + .7152 * F(x.G) + .0722 * F(x.B); }
        double a = L(fg), z = L(bg), r = (Math.Max(a, z) + .05) / (Math.Min(a, z) + .05);
        return r < 3 ? r : 0;
    }

    FrameworkElement AccessPane()
    {
        var p = new StackPanel(); var l = Check(E.Deck).Take(200).ToList();
        if (l.Count == 0) p.Children.Add(Ui.Text("問題は見つかりませんでした。"));
        foreach (var g in l.GroupBy(x => x.Kind))
        {
            p.Children.Add(Ui.Head($"{g.Key} ({g.Count()})"));
            foreach (var (s, e, _, t) in g)
            {
                p.Children.Add(Ui.Btn(Ui.Text($"スライド {E.Slides.IndexOf(s) + 1}: {t}").With(x => x.MaxWidth = 240), () => { E.Go(s); if (e?.Parent != null) { E.Select(e); if (t.StartsWith("代替", StringComparison.Ordinal)) AltText(); } }).With(b => b.HorizontalContentAlignment = HorizontalAlignment.Left));
                if (QuickFix(s, e, t) is { } fix) p.Children.Add(Ui.Btn(Ui.Row(Ui.Icon("check", 12, Ui.Accent), Ui.Text(fix.Label, 11.5, Ui.Accent).Margin(6)), () => { fix.Run(); paneStale = true; SyncPane(); }, "ワンクリックで修正").With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(14, 0, 0, 6); }));
            }
        }
        p.Children.Add(Ui.Text("読み上げ順序は「選択」ウィンドウで、下から上の順になります。", 11, Ui.Muted).Margin(0, 14));
        return p;
    }

    // ---- compare --------------------------------------------------------------------------------------------------------------------------

    Deck other;
    void Compare() { if (Dialogs.OpenFile(Dialogs.DeckFilter, "比較するプレゼンテーション") is string f) { other = Deck.Open(f); Pane("compare", true); } }

    public static List<(Part Mine, Part Theirs, string What)> Diff(Deck a, Deck b)
    {
        var res = new List<(Part, Part, string)>(); var used = new HashSet<Part>();
        static string All(Part s) => string.Join("\n", Editor.Bodies(s).Select(x => Txt.Plain(x.Body)));
        foreach (var m in a.Slides)
        {
            var id = a.SlideId(m); var t = b.SlideById(id);
            if (t == null || used.Contains(t) || Deck.Title(t) != Deck.Title(m) && All(t) != All(m)) t = b.Slides.FirstOrDefault(x => !used.Contains(x) && Deck.Title(x) == Deck.Title(m)) ?? (t != null && !used.Contains(t) ? t : null);
            if (t == null) { res.Add((m, null, "比較先にないスライド")); continue; }
            used.Add(t);
            if (All(m) != All(t)) res.Add((m, t, "文章が異なります"));
            else if (Shp.Tree(m).Elements().Skip(2).Count() != Shp.Tree(t).Elements().Skip(2).Count()) res.Add((m, t, "オブジェクトの数が異なります"));
            else if (Shp.Tree(m).ToString(SaveOptions.DisableFormatting) != Shp.Tree(t).ToString(SaveOptions.DisableFormatting)) res.Add((m, t, "配置または書式が異なります"));
        }
        foreach (var t in b.Slides.Where(t => !used.Contains(t))) res.Add((null, t, "比較先で追加されたスライド"));
        return res;
    }

    FrameworkElement ComparePane()
    {
        var p = new StackPanel(); if (other == null) return p;
        var l = Diff(E.Deck, other);
        p.Children.Add(Ui.Text($"{System.IO.Path.GetFileName(other.Path)} との違い: {l.Count} 件", 12, Ui.Muted));
        foreach (var (m, t, what) in l)
        {
            UIElement Img(Deck d, Part s) => s == null ? new Border { Width = 124 } : new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Child = new Image { Width = 122, Source = Renderer.SlideBitmap(d, s, 244) } };
            var b = t == null ? Ui.Btn("このスライドを削除", () => { E.Do("比較の反映", () => E.Deck.DeleteSlide(m)); if (!E.Slides.Contains(E.Part)) E.Go(0); paneKey = null; Later(); }, null, false) : Ui.Btn(m == null ? "追加する" : "比較先の内容にする", () => { int at = m == null ? Math.Min(E.Slides.Count, other.Slides.IndexOf(t)) : E.Slides.IndexOf(m); Part n = null; E.Do("比較の反映", () => { n = E.Deck.ImportSlide(other, t, at, false); if (m != null) E.Deck.DeleteSlide(m); }); E.Go(n); paneKey = null; Later(); }, null, false);
            b.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(new Border { BorderBrush = Ui.Line, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8, 0, 8), Child = Ui.Col(Ui.Text((m == null ? "" : $"スライド {E.Slides.IndexOf(m) + 1}: ") + what), Ui.Row(Img(E.Deck, m), Img(other, t)).Margin(0, 4, 0, 4), b) });
        }
        return p;
    }
}

/// <summary>Shows the current slide without colours.</summary>
sealed class GrayWindow : Window
{
    readonly Editor e; readonly string kind; readonly Image img = new();
    public GrayWindow(Editor e, string kind) { this.e = e; this.kind = kind; Title = kind == "gray" ? "グレースケール表示" : "白黒表示"; Width = 700; Height = 440; Content = img; Background = Brushes.White; e.Changed += On; e.PartChanged += Draw; Closed += (_, _) => { e.Changed -= On; e.PartChanged -= Draw; }; Draw(); }
    void On(List<Part> _) => Draw();
    void Draw() { if (e.Part != null) img.Source = new FormatConvertedBitmap(Imaging.OnWhite(Renderer.SlideBitmap(e.Deck, e.Part, 1280)), kind == "gray" ? PixelFormats.Gray8 : PixelFormats.BlackWhite, null, 0); }
}

/// <summary>Lets the user drag a rectangle over the whole desktop.</summary>
static class ScreenPicker
{
    static BitmapSource Grab(System.Drawing.Rectangle r)
    {
        using var b = new System.Drawing.Bitmap(r.Width, r.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(r.Location, System.Drawing.Point.Empty, r.Size);
        var d = b.LockBits(new System.Drawing.Rectangle(0, 0, r.Width, r.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat);
        try { var s = BitmapSource.Create(r.Width, r.Height, 96, 96, PixelFormats.Bgr32, null, d.Scan0, d.Stride * r.Height, d.Stride); s.Freeze(); return s; } finally { b.UnlockBits(d); }
    }

    static System.Drawing.Rectangle Desktop() { var l = Screens.All(); return l.Select(s => s.Px).Aggregate(System.Drawing.Rectangle.Union); }

    public static BitmapSource Capture()
    {
        var all = Desktop(); var img = Grab(all);
        return Pick(img) is System.Drawing.Rectangle r && r.Width > 3 && r.Height > 3 ? new CroppedBitmap(img, new Int32Rect(r.X - all.X, r.Y - all.Y, r.Width, r.Height)) : null;
    }

    public static System.Drawing.Rectangle? Pick(BitmapSource back = null)
    {
        Ai.Refuse("画面の範囲を人がドラッグで選ぶため");
        var all = Desktop(); back ??= Grab(all); System.Drawing.Rectangle? res = null; Point? a = null;
        var sel = new System.Windows.Shapes.Rectangle { Stroke = Brushes.White, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), Visibility = Visibility.Collapsed }; var c = new Canvas { Children = { sel } };
        var g = new Grid { Children = { new Image { Source = back, Stretch = Stretch.Fill }, new Border { Background = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)) }, c } };
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, ShowInTaskbar = false, Content = g, Cursor = Cursors.Cross, Background = Brushes.Black };
        w.SourceInitialized += (_, _) => Screens.Cover(w, new Screens.Info { Px = all }); w.Loaded += (_, _) => { Screens.Cover(w, new Screens.Info { Px = all }); w.Activate(); };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        g.MouseLeftButtonDown += (_, e) => { a = e.GetPosition(g); g.CaptureMouse(); };
        g.MouseMove += (_, e) => { if (a is Point p) { var r = new Rect(p, e.GetPosition(g)); sel.Visibility = Visibility.Visible; Canvas.SetLeft(sel, r.X); Canvas.SetTop(sel, r.Y); sel.Width = r.Width; sel.Height = r.Height; } };
        g.MouseLeftButtonUp += (_, e) => { if (a is not Point p) return; var r = new Rect(p, e.GetPosition(g)); double kx = all.Width / g.ActualWidth, ky = all.Height / g.ActualHeight; res = new System.Drawing.Rectangle(all.X + (int)(r.X * kx), all.Y + (int)(r.Y * ky), (int)(r.Width * kx), (int)(r.Height * ky)); g.ReleaseMouseCapture(); w.Close(); };
        w.ShowDialog();
        return res;
    }
}
