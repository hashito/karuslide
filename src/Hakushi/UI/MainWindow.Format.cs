using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Hakushi;

sealed partial class MainWindow
{
    static bool IsSmartArt(XElement s) => s.Descendants(N.A + "graphicData").FirstOrDefault().Str("uri")?.EndsWith("/diagram", StringComparison.Ordinal) == true;
    const double Cm = 96 / 2.54;

    Box First => E.Sel.Count > 0 ? Shp.GetBox(E.Sel[0], E.Ctx) : default;

    void SizeGroup()
    {
        ribbon.Group("サイズ");
        ribbon.Stack(ribbon.Num("高さ", 0, 500, .1, "cm", () => E.Sel.Count > 0 ? First.H / Cm : double.NaN, v => Resize(null, v * Cm), 34), ribbon.Num("幅", 0, 500, .1, "cm", () => E.Sel.Count > 0 ? First.W / Cm : double.NaN, v => Resize(v * Cm, null), 34), ribbon.Small("settings", "書式設定ウィンドウ", () => Pane("format", true)));
    }

    void Resize(double? w, double? h)
    {
        E.Boxes("サイズ", (e, b) =>
        {
            bool keep = Shp.Inner(e).Descendants().Any(x => x.Name.LocalName is "picLocks" or "spLocks" or "cxnSpLocks" && x.Bool("noChangeAspect"));
            double cx = b.X, cy = b.Y, ow = b.W, oh = b.H;
            if (w is double a) { b.W = a; if (keep && ow > 0) b.H = oh * a / ow; }
            if (h is double c) { b.H = c; if (keep && oh > 0) b.W = ow * c / oh; }
            b.X = cx; b.Y = cy; return b;
        });
        foreach (var s in E.Sel.ToList()) if (Shp.Table(s) != null) E.AfterText(s);
    }

    object[] ArrangeItems() => new object[]
    {
        Ui.Item("最前面へ移動", () => E.Order("front"), "front", "Ctrl+Shift+]"), Ui.Item("前面へ移動", () => E.Order("forward")), Ui.Item("背面へ移動", () => E.Order("backward")), Ui.Item("最背面へ移動", () => E.Order("back"), "back", "Ctrl+Shift+["), new Separator(),
        Ui.Item("グループ化", E.Group, "group", "Ctrl+G", E.Sel.Count > 1), Ui.Item("グループ解除", E.Ungroup, "ungroup", "Ctrl+Shift+G", E.Sel.Any(s => Shp.IsGroup(s) || IsSmartArt(s))), Ui.Item("再グループ化", E.Regroup, null, "Ctrl+Shift+J"), new Separator(),
        Ui.Sub("配置", AlignItems(), "alignL"), Ui.Sub("回転", RotateItems(), "rotate"), new Separator(), Ui.Item("オブジェクトの選択と表示", () => Pane("selection", true), null, "Alt+F10"),
    };
    object[] AlignItems() => new object[] { Ui.Item("左揃え", () => E.Align("l"), "alignL"), Ui.Item("左右中央揃え", () => E.Align("c"), "alignC"), Ui.Item("右揃え", () => E.Align("r"), "alignR"), Ui.Item("上揃え", () => E.Align("t"), "alignT"), Ui.Item("上下中央揃え", () => E.Align("m"), "alignM"), Ui.Item("下揃え", () => E.Align("b"), "alignB"), new Separator(), Ui.Item("左右に整列", () => E.Align("distH"), "distH"), Ui.Item("上下に整列", () => E.Align("distV"), "distV"), new Separator(), Ui.Item("スライドに合わせて配置", () => E.AlignToSlide = true, null, null, true, E.AlignToSlide), Ui.Item("選択したオブジェクトを揃える", () => E.AlignToSlide = false, null, null, true, !E.AlignToSlide) };
    object[] RotateItems() => new object[] { Ui.Item("右へ 90 度回転", () => E.Rotate(90), "rotate"), Ui.Item("左へ 90 度回転", () => E.Rotate(-90)), Ui.Item("上下反転", E.FlipV, "flipV"), Ui.Item("左右反転", E.FlipH, "flipH") };

    void ArrangeGroup()
    {
        ribbon.Group("配置");
        ribbon.Stack(ribbon.Small("front", "前面へ移動", () => E.Order("forward"), true, null, sel), ribbon.Small("back", "背面へ移動", () => E.Order("backward"), true, null, sel), ribbon.Small("list", "選択と表示", () => Pane("selection"), true, "Alt+F10"));
        ribbon.Stack(ribbon.SmallDrop("alignL", "配置", AlignItems, true, sel), ribbon.SmallDrop("group", "グループ化", () => new object[] { Ui.Item("グループ化", E.Group, "group", "Ctrl+G", E.Sel.Count > 1), Ui.Item("グループ解除", E.Ungroup, "ungroup", "Ctrl+Shift+G"), Ui.Item("再グループ化", E.Regroup) }, true, sel), ribbon.SmallDrop("rotate", "回転", RotateItems, true, sel));
    }

    void FillMenu(UIElement at) => ColorMenu.Fill(at, E, f => E.Fill(f), E.PictureFill);

    void LineMenu(UIElement at)
    {
        ColorMenu.Open(at, E, c => E.LineFill(c == null ? new XElement(N.A + "noFill") : new XElement(N.A + "solidFill", c)), "枠線なし", new (string, Action)[] { ("太さ…", () => Ui.Menu(new[] { .25, .5, .75, 1, 1.5, 2.25, 3, 4.5, 6 }.Select(w => (object)Ui.Item(w + " pt", () => E.LineWidth(w))).ToArray()).Open(at)), ("実線/点線…", () => Ui.Menu(DashItems()).Open(at)), ("矢印…", () => Ui.Menu(ArrowItems()).Open(at)) }, true);
    }
    static readonly (string Id, string Label)[] DashNames = { ("solid", "実線"), ("sysDot", "点線 (丸)"), ("sysDash", "点線 (角)"), ("dash", "破線"), ("dashDot", "一点鎖線"), ("lgDash", "長破線"), ("lgDashDot", "長鎖線"), ("lgDashDotDot", "長二点鎖線") };
    static readonly (string Id, string Label)[] ArrowNames = { ("none", "なし"), ("triangle", "三角"), ("arrow", "開いた矢印"), ("stealth", "鋭い矢印"), ("diamond", "ひし形"), ("oval", "円") };
    object[] DashItems() => DashNames.Select(d => (object)Ui.Item(d.Label, () => E.LineDash(d.Id))).ToArray();
    object[] ArrowItems() => new object[] { Ui.Sub("始点", ArrowNames.Select(a => (object)Ui.Item(a.Label, () => E.Arrow(true, a.Id)))), Ui.Sub("終点", ArrowNames.Select(a => (object)Ui.Item(a.Label, () => E.Arrow(false, a.Id)))) };

    static XElement Shadow(string kind, double blur, double dist, double dir, double alpha, string clr = "000000", double scale = 100, string algn = null) => Shp.Frag($"<a:{kind} blurRad=\"{X.ToEmu(blur)}\" dist=\"{X.ToEmu(dist)}\" dir=\"{(long)(dir * 60000)}\"{(kind == "outerShdw" ? $" sx=\"{(int)(scale * 1000)}\" sy=\"{(int)(scale * 1000)}\" algn=\"{algn ?? "ctr"}\" rotWithShape=\"0\"" : "")}><a:srgbClr val=\"{clr}\"><a:alpha val=\"{(int)(alpha * 1e5)}\"/></a:srgbClr></a:{kind}>");

    object[] EffectItems()
    {
        void Fx(string k, XElement x) => E.Effect(k, x);
        return new object[]
        {
            Ui.Sub("影", new object[] { Ui.Item("影なし", () => { Fx("outerShdw", null); Fx("innerShdw", null); }), Ui.Item("右下", () => Fx("outerShdw", Shadow("outerShdw", 6, 4, 45, .4))), Ui.Item("下", () => Fx("outerShdw", Shadow("outerShdw", 6, 4, 90, .4))), Ui.Item("左下", () => Fx("outerShdw", Shadow("outerShdw", 6, 4, 135, .4))), Ui.Item("中央", () => Fx("outerShdw", Shadow("outerShdw", 10, 0, 0, .45, "000000", 102))), Ui.Item("上", () => Fx("outerShdw", Shadow("outerShdw", 6, 4, 270, .4))), Ui.Item("内側", () => Fx("innerShdw", Shadow("innerShdw", 8, 5, 225, .5))), new Separator(), Ui.Item("影のオプション…", () => Pane("format", true)) }),
            Ui.Sub("反射", new object[] { Ui.Item("反射なし", () => Fx("reflection", null)), Ui.Item("弱", () => Fx("reflection", Reflect(35, .35))), Ui.Item("中", () => Fx("reflection", Reflect(55, .5))), Ui.Item("強", () => Fx("reflection", Reflect(90, .5))) }),
            Ui.Sub("光彩", new object[] { Ui.Item("光彩なし", () => Fx("glow", null)) }.Concat(Enumerable.Range(1, 6).Select(i => (object)Ui.Sub("アクセント " + i, new[] { 5, 8, 11, 18 }.Select(r => (object)Ui.Item(r + " pt", () => Fx("glow", Shp.Frag($"<a:glow rad=\"{r * 12700}\"><a:schemeClr val=\"accent{i}\"><a:satMod val=\"175000\"/><a:alpha val=\"40000\"/></a:schemeClr></a:glow>")))))))),
            Ui.Sub("ぼかし", new object[] { Ui.Item("なし", () => Fx("softEdge", null)) }.Concat(new[] { 1, 2.5, 5, 10, 25, 50 }.Select(r => (object)Ui.Item(r + " pt", () => Fx("softEdge", Shp.Frag($"<a:softEdge rad=\"{(int)(r * 12700)}\"/>")))))),
            Ui.Sub("面取り", new object[] { Ui.Item("なし", () => E.Bevel(null)) }.Concat(new[] { ("circle", "丸"), ("relaxedInset", "緩やか"), ("cross", "十字"), ("angle", "角"), ("softRound", "ソフト ラウンド"), ("convex", "凸レンズ"), ("slope", "傾斜"), ("divot", "くぼみ"), ("riblet", "溝"), ("hardEdge", "ハード エッジ"), ("artDeco", "アール デコ") }.Select(b => (object)Ui.Item(b.Item2, () => E.Bevel(b.Item1))))),
            new Separator(), Ui.Item("すべての効果をクリア", () => E.Props("効果のクリア", (s, p) => { foreach (var n in new[] { "effectLst", "scene3d", "sp3d" }) p.Element(N.A + n)?.Remove(); X.InsertOrdered(p, new XElement(N.A + "effectLst"), X.SpPrOrder); })),
        };
    }
    static XElement Reflect(double end, double a) => Shp.Frag($"<a:reflection blurRad=\"6350\" stA=\"{(int)(a * 1e5)}\" endA=\"300\" endPos=\"{(int)(end * 1000)}\" dir=\"5400000\" sy=\"-100000\" algn=\"bl\" rotWithShape=\"0\"/>");

    void Styles(UIElement at)
    {
        var names = new[] { "枠線のみ", "塗りつぶし", "淡色", "グラデーション", "影付き", "強調" };
        UIElement Face(string c, int k)
        {
            var cl = E.Ctx.Scheme(c); var light = ColorMath.Mix(cl, Colors.White, .8);
            return new Border { Width = 46, Height = 30, CornerRadius = new CornerRadius(3), Background = k switch { 0 => Brushes.White, 2 => new SolidColorBrush(light), 3 => new LinearGradientBrush(ColorMath.Mix(cl, Colors.White, .3), cl, 90), _ => new SolidColorBrush(cl) }, BorderBrush = new SolidColorBrush(cl), BorderThickness = new Thickness(k is 0 or 2 ? 1.5 : 0), Child = new TextBlock { Text = "Abc", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = k is 0 or 2 ? Brushes.Black : Brushes.White }, Effect = k >= 4 ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 2, Opacity = .4 } : null };
        }
        var cs = new[] { "tx1", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6" };
        Gallery(at, 7, 56, from k in Enumerable.Range(0, 6) from c in cs select ("", names[k], (Func<UIElement>)(() => Face(c, k)), (Action)(() => E.QuickStyle(c, k))), false);
    }

    void ShapeTab(Ribbon.Tab t)
    {
        ribbon.Group("図形の挿入"); ribbon.DropUi("shapes", "図形", at => Shapes(at));
        ribbon.Stack(ribbon.SmallDrop("points", "図形の編集", () => new object[] { Ui.Item("図形の変更…", () => Shapes(ribbon, E.ChangeShape), "change"), Ui.Item("頂点の編集", view.StartPoints, "points", null, E.One != null), Ui.Item("コネクタの再接続", () => E.Do("コネクタの再接続", () => E.Reroute(E.Sel))) }, true, sel), ribbon.Small("textbox", "テキスト ボックス", () => view.Tool = "textbox"), ribbon.SmallDrop("merge", "図形の結合", () => new object[] { Ui.Item("接合", () => E.MergeShapes("union")), Ui.Item("型抜き/合成", () => E.MergeShapes("combine")), Ui.Item("切り出し", () => E.MergeShapes("fragment")), Ui.Item("重なり抽出", () => E.MergeShapes("intersect")), Ui.Item("単純型抜き", () => E.MergeShapes("subtract")) }, true, () => E.Sel.Count > 1));
        ribbon.Group("図形のスタイル"); ribbon.DropUi("wand", "スタイル", Styles, sel);
        ribbon.Stack(ribbon.SmallUi("fill", "塗りつぶし", FillMenu, true, sel), ribbon.SmallUi("outline", "枠線", LineMenu, true, sel), ribbon.SmallDrop("effects", "効果", EffectItems, true, sel));
        ribbon.Group("飾り文字のスタイル"); ribbon.DropUi("wordart", "スタイル", WordArt, text);
        ribbon.Stack(ribbon.SmallUi("fontcolor", "文字の塗りつぶし", at => ColorMenu.Fill(at, E, E.TextFill), true, text), ribbon.SmallUi("outline", "文字の輪郭", at => ColorMenu.Open(at, E, c => E.TextLine(c == null ? null : Shp.Frag("<a:ln w=\"12700\"/>").With(l => l.Add(new XElement(N.A + "solidFill", c)))), "輪郭なし"), true, text),
            ribbon.SmallDrop("effects", "文字の効果", () => new object[] { Ui.Item("効果なし", () => E.TextEffect(null)), Ui.Item("影", () => E.TextEffect(new XElement(N.A + "effectLst", Shadow("outerShdw", 3, 2, 45, .45)))), Ui.Item("光彩", () => E.TextEffect(Shp.Frag("<a:effectLst><a:glow rad=\"101600\"><a:schemeClr val=\"accent1\"><a:alpha val=\"60000\"/></a:schemeClr></a:glow></a:effectLst>"))), Ui.Sub("変形", new object[] { Ui.Item("変形なし", () => E.WarpText(null)) }.Concat(Warp.Kinds.Select(w => (object)Ui.Item(w.Label, () => E.WarpText(w.Id))))) }, true, text));
        ribbon.Group("アクセシビリティ"); ribbon.Big("accessibility", "代替 テキスト", AltText, null, sel);
        ArrangeGroup(); SizeGroup();
    }

    void AltText()
    {
        if (E.Sel.Count == 0) return;
        var s = E.Sel[0]; bool deco = Editor.Decorative(s); var t = new TextBox { Text = Shp.Alt(s) ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 110, VerticalContentAlignment = VerticalAlignment.Top };
        if (Dialogs.Form("代替テキスト", Ui.Col(Ui.Text("画面を見られない人に、このオブジェクトの内容を伝える説明を書きます。", 12, Ui.Muted).Margin(0, 0, 0, 8), t, Ui.Check("装飾用にする", deco, v => deco = v)))) E.Alt(deco ? "" : t.Text, deco);
    }

    void PictureTab(Ribbon.Tab t)
    {
        ribbon.Group("調整");
        ribbon.Big("wand", "背景の 削除", () => { if (Dialogs.Input("背景の削除", "許容範囲 (5～100)。大きいほど広く消えます。", "34") is string s && double.TryParse(s, NumberStyles.Float, X.Inv, out var v)) E.EditPixels("背景の削除", b => Imaging.RemoveBackground(b, v)); });
        XElement Blip() => E.Sel.Count == 0 ? null : E.Sel[0].Descendants(N.A + "blip").FirstOrDefault(); XElement Lum() => Blip().El(N.A + "lum");
        ribbon.DropUi("wand", "修整", PictureCorrections);
        ribbon.Stack(ribbon.Num("明るさ", -100, 100, 5, "%", () => Lum().Num("bright") / 1000, v => E.Lum((int)v, (int)Lum().Num("contrast") / 1000), 62), ribbon.Num("コントラスト", -100, 100, 5, "%", () => Lum().Num("contrast") / 1000, v => E.Lum((int)Lum().Num("bright") / 1000, (int)v), 62), ribbon.Num("透明度", 0, 100, 5, "%", () => 100 - Blip().El(N.A + "alphaModFix").Num("amt", 1e5) / 1000, v => E.PictureAlpha(1 - v / 100), 62));
        ribbon.Stack(ribbon.SmallDrop("color", "色", () => new object[] { Ui.Item("変更なし", () => E.Recolor(null)), Ui.Item("グレースケール", () => E.Recolor("gray")), Ui.Item("白黒", () => E.Recolor("bw")) }.Concat(Enumerable.Range(1, 6).Select(i => (object)Ui.Item("アクセント " + i, () => E.Recolor("duo", "accent" + i)))).Concat(new object[] { new Separator(), Ui.Item("透明色を指定 (スポイト)", () => { var s = E.One; view.Picked = c => { E.Select(s); E.EditPixels("透明色", b => Imaging.KeyOut(b, c)); }; view.Tool = "pick"; }, null, null, E.One != null) }).ToArray()), ribbon.SmallDrop("effects", "アート効果", () => Imaging.Artistic.Select(a => (object)Ui.Item(a.Label, () => E.EditPixels("アート効果", b => Imaging.Apply(b, a.Id)))).ToArray()), ribbon.Small("size", "図の圧縮", Compress));
        ribbon.Stack(ribbon.Small("change", "図の変更", () => { if (Dialogs.OpenFile(Dialogs.ImageFilter) is string f) E.ReplacePicture(File.ReadAllBytes(f), System.IO.Path.GetExtension(f)); }), ribbon.SmallDrop("reset", "図のリセット", () => new object[] { Ui.Item("図のリセット", () => E.ResetPicture(false)), Ui.Item("図とサイズのリセット", () => E.ResetPicture(true)) }), ribbon.Small("save", "図として保存", SavePicture));
        ribbon.Group("図のスタイル"); ribbon.DropUi("picture", "スタイル", PictureStyles); ribbon.Stack(ribbon.SmallUi("outline", "枠線", LineMenu), ribbon.SmallDrop("effects", "効果", EffectItems));
        ribbon.Group("アクセシビリティ"); ribbon.Big("accessibility", "代替 テキスト", AltText);
        ArrangeGroup();
        ribbon.Group("トリミング"); ribbon.Big("crop", "トリミング", view.StartCrop, null, () => E.One != null, () => view.Cropping);
        ribbon.Stack(ribbon.SmallUi("shapes", "図形に合わせる", at => Shapes(at, E.ChangeShape)), ribbon.SmallDrop("size", "縦横比", () => new[] { (1.0, "1:1"), (16.0 / 9, "16:9"), (4.0 / 3, "4:3"), (3.0 / 2, "3:2"), (2.0 / 3, "2:3"), (3.0 / 4, "3:4"), (9.0 / 16, "9:16") }.Select(r => (object)Ui.Item(r.Item2, () => E.CropAspect(r.Item1))).ToArray()));
        SizeGroup();
    }

    void SavePicture()
    {
        if (E.Sel.Count == 0 || Dialogs.SaveFile("PNG|*.png|JPEG|*.jpg|GIF|*.gif|BMP|*.bmp", Clean(Shp.Name(E.Sel[0]) ?? "図")) is not string f) return;
        File.WriteAllBytes(f, Imaging.Encode(E.Picture(E.Sel, 3), System.IO.Path.GetExtension(f)));
    }

    void PictureStyles(UIElement at)
    {
        var l = new (string N, string Geo, double Line, string Clr, Func<XElement> Fx, string Bevel)[] { ("四角形 (枠なし)", "rect", 0, null, null, null), ("四角形、背景の影付き", "rect", 0, null, () => Shadow("outerShdw", 12, 6, 45, .35), null), ("白枠付き", "rect", 7, "FFFFFF", () => Shadow("outerShdw", 6, 2, 90, .35), null), ("黒枠付き", "rect", 5, "000000", null, null), ("角丸四角形", "roundRect", 0, null, null, null), ("角丸、反射付き", "roundRect", 0, null, () => Reflect(35, .4), null), ("楕円", "ellipse", 0, null, null, null), ("楕円、ぼかし", "ellipse", 0, null, () => Shp.Frag("<a:softEdge rad=\"112500\"/>"), null), ("四角形、ぼかし", "rect", 0, null, () => Shp.Frag("<a:softEdge rad=\"112500\"/>"), null), ("対角を丸めた四角形", "round2DiagRect", 5, "FFFFFF", () => Shadow("outerShdw", 10, 3, 45, .35), null), ("片側の角を切り取り", "snip1Rect", 5, "FFFFFF", () => Shadow("outerShdw", 8, 3, 45, .35), null), ("面取り", "rect", 0, null, null, "relaxedInset") };
        Gallery(at, 4, 110, l.Select(s => ("", s.N, (Func<UIElement>)(() => ShapeFace(Presets.Get(s.Geo), 34)), (Action)(() => E.Props("図のスタイル", (e, p) =>
        {
            foreach (var n in new[] { "prstGeom", "custGeom", "ln", "effectLst", "scene3d", "sp3d" }) p.Element(N.A + n)?.Remove();
            X.InsertOrdered(p, Shp.Frag($"<a:prstGeom prst=\"{s.Geo}\"><a:avLst/></a:prstGeom>"), X.SpPrOrder);
            if (s.Line > 0) X.InsertOrdered(p, Shp.Frag($"<a:ln w=\"{(int)(s.Line * 12700)}\"><a:solidFill><a:srgbClr val=\"{s.Clr}\"/></a:solidFill><a:miter lim=\"800000\"/></a:ln>"), X.SpPrOrder);
            if (s.Fx != null) X.InsertOrdered(p, new XElement(N.A + "effectLst", s.Fx()), X.SpPrOrder);
            if (s.Bevel != null) { X.InsertOrdered(p, Shp.Frag("<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>"), X.SpPrOrder); X.InsertOrdered(p, Shp.Frag($"<a:sp3d><a:bevelT w=\"139700\" h=\"88900\" prst=\"{s.Bevel}\"/></a:sp3d>"), X.SpPrOrder); }
        })))));
    }

    // ---- table -------------------------------------------------------------------------------------------------

    string bClr = "000000", bDash = "solid"; double bPt = 1;
    void TableTab(Ribbon.Tab t)
    {
        bool Opt(string a) => E.Tbl?.Element(N.A + "tblPr").Bool(a) == true;
        ribbon.Group("表スタイルのオプション");
        ribbon.Stack(ribbon.Check("タイトル行", () => Opt("firstRow"), v => E.TableOption("firstRow", v)), ribbon.Check("集計行", () => Opt("lastRow"), v => E.TableOption("lastRow", v)), ribbon.Check("縞模様 (行)", () => Opt("bandRow"), v => E.TableOption("bandRow", v)));
        ribbon.Stack(ribbon.Check("最初の列", () => Opt("firstCol"), v => E.TableOption("firstCol", v)), ribbon.Check("最後の列", () => Opt("lastCol"), v => E.TableOption("lastCol", v)), ribbon.Check("縞模様 (列)", () => Opt("bandCol"), v => E.TableOption("bandCol", v)));
        ribbon.Group("スタイル"); ribbon.DropUi("table", "表の スタイル", TableGallery);
        ribbon.Stack(ribbon.SmallUi("shade", "塗りつぶし", FillMenu), ribbon.SmallDrop("border", "罫線", () => new[] { ("none", "枠なし"), ("all", "格子"), ("outer", "外枠"), ("inner", "内側"), ("t", "上罫線"), ("b", "下罫線"), ("l", "左罫線"), ("r", "右罫線"), ("h", "横罫線 (内側)"), ("v", "縦罫線 (内側)"), ("d1", "斜め罫線 (右下がり)"), ("d2", "斜め罫線 (右上がり)") }.Select(b => (object)Ui.Item(b.Item2, () => E.Borders(b.Item1, Shp.Frag($"<a:solidFill><a:srgbClr val=\"{bClr}\"/></a:solidFill>"), bPt, bDash))).ToArray()), ribbon.SmallDrop("outline", "ペン", () => new object[] { Ui.Item("色…", () => bClr = ColorMenu.Custom(bClr) ?? bClr), Ui.Sub("太さ", new[] { .5, 1, 1.5, 2.25, 3, 4.5, 6 }.Select(w => (object)Ui.Item(w + " pt", () => bPt = w, null, null, true, bPt == w))), Ui.Sub("スタイル", DashNames.Select(d => (object)Ui.Item(d.Label, () => bDash = d.Id, null, null, true, bDash == d.Id))) }));
        ribbon.Group("行と列");
        ribbon.Stack(ribbon.Small("rowA", "上に行を挿入", () => E.InsertRow(false)), ribbon.Small("rowB", "下に行を挿入", () => E.InsertRow(true)), ribbon.SmallDrop("delete", "削除", () => new object[] { Ui.Item("列の削除", E.DeleteCol), Ui.Item("行の削除", E.DeleteRow), Ui.Item("表の削除", () => { E.EndText(); E.Cells = null; E.Delete(); }) }));
        ribbon.Stack(ribbon.Small("colL", "左に列を挿入", () => E.InsertCol(false)), ribbon.Small("colR", "右に列を挿入", () => E.InsertCol(true)), ribbon.SmallDrop("select", "選択", () => new object[] { Ui.Item("表の選択", () => { E.EndText(); E.Cells = null; E.Select(E.One); }), Ui.Item("列の選択", () => PickCells(false)), Ui.Item("行の選択", () => PickCells(true)) }));
        ribbon.Group("結合"); ribbon.Stack(ribbon.Small("cells", "セルの結合", E.MergeCells), ribbon.Small("split", "セルの分割", () => { int c = 2, r = 1; if (Dialogs.Form("セルの分割", Ui.Col(Ui.Field("列数", new NumBox(c, 1, 20, 1, "", v => c = (int)v)), Ui.Field("行数", new NumBox(r, 1, 20, 1, "", v => r = (int)v))))) E.SplitCell(c, r); }));
        ribbon.Group("セルのサイズ");
        ribbon.Stack(ribbon.Num("高さ", .1, 100, .1, "cm", () => CellSize(true), v => E.CellSize(null, v * Cm), 34), ribbon.Num("幅", .1, 100, .1, "cm", () => CellSize(false), v => E.CellSize(v * Cm, null), 34)); ribbon.Stack(ribbon.Small("distV", "高さを揃える", () => E.Distribute(true)), ribbon.Small("distH", "幅を揃える", () => E.Distribute(false)));
        ribbon.Group("配置"); ribbon.Stack(ribbon.SmallDrop("vmid", "縦位置", () => new object[] { Ui.Item("上揃え", () => E.Anchor("t")), Ui.Item("上下中央揃え", () => E.Anchor("ctr")), Ui.Item("下揃え", () => E.Anchor("b")) }), ribbon.SmallDrop("textdir", "文字列の方向", () => new object[] { Ui.Item("横書き", () => E.Direction("horz")), Ui.Item("縦書き", () => E.Direction("eaVert")), Ui.Item("右へ 90 度", () => E.Direction("vert")), Ui.Item("左へ 90 度", () => E.Direction("vert270")) }), ribbon.SmallDrop("border", "セルの余白", () => new object[] { Ui.Item("標準", () => E.CellMargin(9.6, 4.8, 9.6, 4.8)), Ui.Item("なし", () => E.CellMargin(0, 0, 0, 0)), Ui.Item("狭い", () => E.CellMargin(4.8, 4.8, 4.8, 4.8)), Ui.Item("広い", () => E.CellMargin(14.4, 14.4, 14.4, 14.4)), new Separator(), Ui.Item("ユーザー設定の余白…", CellMarginDialog) }));
        ribbon.Stack(ribbon.Small("accessibility", "代替テキスト", AltText));
        ArrangeGroup(); SizeGroup();
    }

    double CellSize(bool h)
    {
        if (E.Tbl == null) return double.NaN;
        var r = E.Range(); int row = r?[0] ?? 0, col = r?[1] ?? 0;
        return (h ? TableView.Rows(E.Tbl).ElementAtOrDefault(row).Px("h") : E.Tbl.Element(N.A + "tblGrid").Elements(N.A + "gridCol").ElementAtOrDefault(col).Px("w")) / Cm;
    }
    void PickCells(bool row) { var r = E.Range(); if (r == null) return; var one = E.One; int rows = TableView.Rows(E.Tbl).Count, cols = E.Tbl.Element(N.A + "tblGrid").Elements().Count(); E.EndText(); E.Select(one); E.Cells = row ? new[] { r[0], 0, r[2], cols - 1 } : new[] { 0, r[1], rows - 1, r[3] }; view.Overlay(); Later(); }

    void TableGallery(UIElement at)
    {
        UIElement Face(string id)
        {
            var e = Shp.NewTable(4, 4, new Box(0, 0, 200, 120), "t"); var tb = Shp.Table(e); tb.Element(N.A + "tblPr").Element(N.A + "tableStyleId")?.SetValue(id);
            foreach (var h in TableView.Rows(tb)) h.Set("h", X.S(X.ToEmu(30)));
            var v = new ContainerVisual(); if (new Renderer(E.Deck, E.Part).Shape(e) is ShapeVisual s) v.Children.Add(s);
            return new Host(v, new Size(200, 130), 76);
        }
        Gallery(at, 7, 86, TableStyles.All.Select(s => ("", s.Name, (Func<UIElement>)(() => Face(s.Id)), (Action)(() => E.TableStyle(s.Id)))), false);
    }

    // ---- chart ----------------------------------------------------------------------------------------------------------

    void ChartTab(Ribbon.Tab t)
    {
        XElement Root() => E.ChartOf(E.One)?.Root;
        void Ed(string n, Action<XElement> a) => E.EditChart(n, p => a(p.Root));
        IEnumerable<XElement> Axes() => Root()?.At(N.C + "chart", N.C + "plotArea").Elements().Where(a => a.Name.LocalName is "catAx" or "valAx" or "dateAx") ?? Enumerable.Empty<XElement>();
        ribbon.Group("データ"); ribbon.Big("table", "データの 編集", EditChartData);
        ribbon.Big("change", "行/列の 切り替え", () => { var p = E.ChartOf(E.One); var d = Charts.Read(p.Root); var n = new ChartData { Kind = d.Kind, Cats = d.Series.Select(s => s.Name).ToList() }; for (int i = 0; i < d.Cats.Count; i++) n.Series.Add(new ChartSeries { Name = d.Cats[i], Values = d.Series.Select(s => i < s.Values.Count ? s.Values[i] : null).ToList() }); E.Do("行/列の切り替え", () => Charts.Update(E.Deck, p, n)); });
        ribbon.Group("種類"); ribbon.DropUi("chart", "種類の 変更", at => Gallery(at, 5, 92, Charts.Kinds.Select(k => (k.Group, k.Label, (Func<UIElement>)(() => ChartFace(k.Id)), (Action)(() => { var p = E.ChartOf(E.One); E.Do("グラフの種類の変更", () => { var d = Charts.Read(p.Root); d.Kind = k.Id; Charts.Update(E.Deck, p, d); }); })))));
        ribbon.Group("グラフの要素");
        ribbon.DropUi("layout", "クイック レイアウト", at => Gallery(at, 4, 100, Charts.Layouts.Select(l => ("", l.Label, (Func<UIElement>)(() => ChartFace(r => Charts.QuickLayout(r, l.Id))), (Action)(() => Ed("クイック レイアウト", r => Charts.QuickLayout(r, l.Id)))))));
        ribbon.Stack(ribbon.Small("textbox", "タイトル", () => { if (Dialogs.Input("グラフ タイトル", "タイトル (空欄で非表示)", Charts.TitleText(Root()?.Element(N.C + "chart").El(N.C + "title")) ?? "", true) is string s) Ed("グラフ タイトル", r => Charts.SetTitle(r, s.Trim().Length == 0 ? null : s.Replace("\r\n", "\n"))); }),
            ribbon.SmallDrop("list", "凡例", () => new[] { ((string)null, "なし"), ("r", "右"), ("t", "上"), ("l", "左"), ("b", "下") }.Select(x => (object)Ui.Item(x.Item2, () => Ed("凡例", r => Charts.SetLegend(r, x.Item1)))).ToArray()),
            ribbon.SmallDrop("number", "データ ラベル", () => new[] { ((string)null, "なし"), ("ctr", "中央"), ("inEnd", "内側"), ("outEnd", "外側") }.Select(x => (object)Ui.Item(x.Item2, () => Ed("データ ラベル", r => Charts.SetLabels(r, x.Item1)))).Concat(new object[] { Ui.Item("パーセンテージと分類名", () => Ed("データ ラベル", r => Charts.SetLabels(r, "bestFit", true, true))) }).ToArray()));
        ribbon.Stack(ribbon.SmallDrop("chart", "軸", () => Axes().Select((a, i) => (object)Ui.Sub(a.Name.LocalName == "valAx" ? $"数値軸 {i + 1}" : $"項目軸 {i + 1}", new object[] { Ui.Item("表示/非表示", () => Ed("軸", _ => { var d = a.Child(N.C + "delete", Charts.AxisOrder); d.Set("val", d.Bool("val") ? "0" : "1"); })), Ui.Item("軸ラベル…", () => { if (Dialogs.Input("軸ラベル", "ラベル (空欄で非表示)", Charts.TitleText(a.Element(N.C + "title")) ?? "") is string s) Ed("軸ラベル", _ => Charts.SetAxisTitle(a, s.Length == 0 ? null : s)); }), Ui.Item("目盛の範囲…", () => AxisScale(a, Ed), null, null, a.Name.LocalName == "valAx"), Ui.Item("目盛線 (主)", () => Ed("目盛線", _ => Charts.SetGrid(a, "majorGridlines", a.Element(N.C + "majorGridlines") == null)), null, null, true, a.Element(N.C + "majorGridlines") != null), Ui.Item("目盛線 (補助)", () => Ed("目盛線", _ => Charts.SetGrid(a, "minorGridlines", a.Element(N.C + "minorGridlines") == null)), null, null, true, a.Element(N.C + "minorGridlines") != null) })).ToArray()),
            ribbon.SmallDrop("table", "データ テーブル", () => new object[] { Ui.Item("なし", () => Ed("データ テーブル", r => Charts.SetDataTable(r, false))), Ui.Item("凡例マーカーあり", () => Ed("データ テーブル", r => Charts.SetDataTable(r, true))), Ui.Item("凡例マーカーなし", () => Ed("データ テーブル", r => Charts.SetDataTable(r, true, false))) }),
            ribbon.SmallDrop("path", "近似曲線", () => new[] { ((string)null, "なし"), ("linear", "線形"), ("exp", "指数"), ("movingAvg", "移動平均"), ("poly", "多項式") }.Select(x => (object)Ui.Item(x.Item2, () => Ed("近似曲線", r => Charts.SetTrend(r, x.Item1)))).ToArray()),
            ribbon.SmallDrop("path", "線", () => Charts.LineKinds.Select(k => (object)Ui.Item(k.Label, () => Ed(k.Label, r => Charts.SetLines(r, k.Id, !Charts.HasLines(r, k.Id))), null, null, true, Root() is XElement r0 && Charts.HasLines(r0, k.Id))).ToArray(), true, () => Root() is XElement r1 && Charts.CanLines(r1)),
            ribbon.SmallDrop("split", "誤差範囲", () => new object[] { Ui.Item("なし", () => Ed("誤差範囲", r => Charts.SetErrorBars(r, null, 0))), Ui.Item("5% の誤差", () => Ed("誤差範囲", r => Charts.SetErrorBars(r, "percentage", 5))), Ui.Item("標準誤差", () => Ed("誤差範囲", r => Charts.SetErrorBars(r, "stdErr", 1))), Ui.Item("標準偏差", () => Ed("誤差範囲", r => Charts.SetErrorBars(r, "stdDev", 1))) }));
        ribbon.Group("スタイル");
        ribbon.DropUi("theme", "グラフ スタイル", at => Gallery(at, 4, 100, Charts.Styles.Select(s => ("", s.Label, (Func<UIElement>)(() => ChartFace(r => Charts.SetStyle(r, s.Id))), (Action)(() => Ed("グラフ スタイル", r => Charts.SetStyle(r, s.Id)))))));
        ribbon.DropDown("color", "色の変更", () => new[] { ("カラフル", new[] { "accent1", "accent2", "accent3", "accent4", "accent5", "accent6" }), ("カラフル 2", new[] { "accent1", "accent3", "accent5", "accent2", "accent4", "accent6" }) }.Concat(Enumerable.Range(1, 6).Select(i => ("モノクロ アクセント " + i, new[] { "accent" + i }))).Select(x => (object)Ui.Item(x.Item1, () => Ed("色の変更", r => Charts.SetColors(r, x.Item2)))).ToArray());
        ribbon.Group("アクセシビリティ"); ribbon.Big("accessibility", "代替 テキスト", AltText);
        ArrangeGroup(); SizeGroup();
    }

    void EditChartData() { if (E.ChartOf(E.One) is not Part p) return; var d = Charts.Read(p.Root); if (Dialogs.Chart("グラフのデータ", d)) E.Do("グラフのデータ", () => Charts.Update(E.Deck, p, d)); }

    static void AxisScale(XElement a, Action<string, Action<XElement>> ed)
    {
        var s = a.Element(N.C + "scaling"); TextBox B(string v) => new() { Text = v ?? "", Height = 26, Width = 110, HorizontalAlignment = HorizontalAlignment.Left };
        TextBox mn = B(s.El(N.C + "min").Str("val")), mx = B(s.El(N.C + "max").Str("val")), un = B(a.Element(N.C + "majorUnit").Str("val"));
        static double? P(TextBox t) => double.TryParse(t.Text, NumberStyles.Float, X.Inv, out var v) ? v : null;
        if (Dialogs.Form("目盛の範囲", Ui.Col(Ui.Text("空欄は自動です。", 11, Ui.Muted), Ui.Field("最小値", mn), Ui.Field("最大値", mx), Ui.Field("目盛間隔", un)))) ed("目盛の範囲", _ => Charts.SetScale(a, P(mn), P(mx), P(un)));
    }

    void DiagramTab(Ribbon.Tab t)
    {
        Func<bool> own = () => E.One != null && Diagram.Source(E.One) != null;
        ribbon.Group("内容"); ribbon.Big("edit", "テキストの 編集", EditDiagram, null, own);
        ribbon.Group("レイアウト"); ribbon.DropUi("diagram", "レイアウトの 変更", at => Gallery(at, 5, 100, Diagram.Kinds.Select(k => (k.Group, k.Label, (Func<UIElement>)(() => DiagramFace(k.Id)), (Action)(() => E.ChangeDiagram(k.Id, null))))), own);
        ribbon.Group("スタイル"); ribbon.DropDown("color", "色の変更", () => new[] { ("colorful", "カラフル") }.Concat(Enumerable.Range(1, 6).Select(i => ("accent" + i, "アクセント " + i))).Select(x => (object)Ui.Item(x.Item2, () => E.ChangeDiagram(null, null, x.Item1))).ToArray(), own);
        ribbon.Group("変換"); ribbon.Big("ungroup", "図形に 変換", E.Ungroup); ribbon.Big("textbox", "テキストに 変換", () => { if (Diagram.Source(E.One) is not { } s) return; var b = Shp.GetBox(E.One, E.Ctx); var old = E.One; E.Do("テキストに変換", () => { var n = Shp.NewTextBox(b, "テキスト", false, "x"); var body = Shp.TxBody(n); body.Elements(N.A + "p").Remove(); foreach (var l in s.Text.Split('\n')) { var p = Txt.Para(l.Trim('\t')); int lv = l.TakeWhile(c => c == '\t').Count(); Txt.PPr(p).Set("lvl", lv > 0 ? X.S((long)lv) : null).Set("marL", X.S(X.ToEmu(24 * (lv + 1)))).Set("indent", X.S(X.ToEmu(-24))).Add(Editor.BuChar("•")); body.Add(p); } Shp.SetNv(n, "id", Shp.Id(old)); old.ReplaceWith(n); E.Sel.Clear(); E.Sel.Add(n); }); }, null, own);
        ArrangeGroup(); SizeGroup();
    }
    void EditDiagram() { if (Diagram.Source(E.One) is { } s && Dialogs.DiagramText(s.Text) is string n) E.ChangeDiagram(null, n.Replace("\r\n", "\n")); }

    // ---- media --------------------------------------------------------------------------------------------------------------

    void MediaTab(Ribbon.Tab t)
    {
        Anims.MediaOptions Get() => E.One != null && Shp.Media(E.One) != null && !E.IsMasterView ? Anims.GetMedia(E.Part.Root, E.One) : new Anims.MediaOptions();
        void Set(string n, Action<Anims.MediaOptions> a) { var s = E.One; E.Do(n, () => { var o = Anims.GetMedia(E.Part.Root, s); a(o); Anims.SetMedia(E.Part.Root, s, o); }); }
        ribbon.Group("プレビュー"); ribbon.Big("play", "再生", PlayMedia);
        ribbon.Group("編集"); ribbon.Big("cut", "トリミング", TrimMedia); ribbon.Big("picture", "表紙画像", () => { if (Dialogs.OpenFile(Dialogs.ImageFilter) is string f) { var b = File.ReadAllBytes(f); var s = E.One; E.Do("表紙画像", () => s.Descendants(N.A + "blip").First().SetAttributeValue(N.R + "embed", E.Deck.Pkg.Relate(E.Part, E.Deck.Pkg.AddMedia(b, System.IO.Path.GetExtension(f)), "image"))); } });
        ribbon.Group("オプション");
        ribbon.Stack(ribbon.SmallDrop("play", "開始", () => new[] { ("sequence", "一連のクリック動作"), ("auto", "自動"), ("click", "クリック時") }.Select(x => (object)Ui.Item(x.Item2, () => Set("開始", o => o.Start = x.Item1), null, null, true, Get().Start == x.Item1)).ToArray()), ribbon.Num("音量", 0, 100, 10, "%", () => Get().Volume * 100, v => Set("音量", o => o.Volume = v / 100)), ribbon.Check("ミュート", () => Get().Mute, v => Set("ミュート", o => o.Mute = v)));
        ribbon.Stack(ribbon.Check("停止するまで繰り返す", () => Get().Loop, v => Set("繰り返し", o => o.Loop = v)), ribbon.Check("再生が終了したら巻き戻す", () => Get().Rewind, v => Set("巻き戻し", o => o.Rewind = v)), ribbon.Check("再生中のみ表示する", () => Get().HideWhenStopped, v => Set("再生中のみ表示", o => o.HideWhenStopped = v)));
        ribbon.Stack(ribbon.Check("スライド切り替え後も再生", () => Get().AcrossSlides, v => Set("スライド切り替え後も再生", o => o.AcrossSlides = v)), ribbon.Small("save", "メディアを保存", SaveMedia), ribbon.Small("accessibility", "代替テキスト", AltText));
        ribbon.Group("スタイル"); ribbon.Stack(ribbon.SmallUi("outline", "枠線", LineMenu), ribbon.SmallDrop("effects", "効果", EffectItems), ribbon.SmallUi("shapes", "形", at => Shapes(at, E.ChangeShape)));
        ArrangeGroup(); SizeGroup();
    }

    void SaveMedia() { if (E.One != null && SlidePlayer.Extract(E.Deck, E.Part, E.One, out _, out _) is string f && Dialogs.SaveFile("メディア|*" + System.IO.Path.GetExtension(f), Clean(Shp.Name(E.One))) is string to) File.Copy(f, to, true); }

    void PlayMedia()
    {
        Ai.Refuse("音声・動画の再生は画面で確かめる操作のため");
        if (E.One == null || SlidePlayer.Extract(E.Deck, E.Part, E.One, out var from, out _) is not string f) return;
        var m = new MediaElement { Source = new Uri(f), LoadedBehavior = MediaState.Manual, Width = 640, Height = Shp.Media(E.One).Name.LocalName == "videoFile" ? 360 : 60 };
        var w = Dialogs.Win("再生", m); m.Position = TimeSpan.FromSeconds(from); m.Loaded += (_, _) => m.Play(); m.MediaEnded += (_, _) => w.Close(); w.Closed += (_, _) => m.Close(); w.ShowDialog();
    }

    void TrimMedia()
    {
        var s = E.One; if (s == null || SlidePlayer.Extract(E.Deck, E.Part, s, out var from, out var cut) is not string f) return;
        double len = 0; var mp = new MediaPlayer { Volume = 0 }; bool ok = false, bad = false; mp.MediaOpened += (_, _) => ok = true; mp.MediaFailed += (_, _) => bad = true; mp.Open(new Uri(f)); Imaging.Pump(() => ok || bad, 4000);
        if (ok && mp.NaturalDuration.HasTimeSpan) len = mp.NaturalDuration.TimeSpan.TotalSeconds; mp.Close();
        if (len <= 0) { Dialogs.Message("トリミング", "このメディアの長さを読み取れませんでした。"); return; }
        double end = len - cut;
        if (!Dialogs.Form("トリミング", Ui.Col(Ui.Text($"全体の長さ: {len:0.0} 秒"), Ui.Field("開始時間", new NumBox(from, 0, len, .5, "秒", v => from = v)), Ui.Field("終了時間", new NumBox(end, 0, len, .5, "秒", v => end = v))))) return;
        if (end <= from) { Dialogs.Message("トリミング", "終了時間は開始時間より後にしてください。"); return; }
        E.Do("トリミング", () => { var m = Shp.AppPr(s)?.Descendants(N.P14 + "media").FirstOrDefault(); if (m == null) return; m.Element(N.P14 + "trim")?.Remove(); if (from > 0 || end < len) m.AddFirst(new XElement(N.P14 + "trim", new XAttribute("st", (long)(from * 1000)), new XAttribute("end", (long)((len - end) * 1000)))); });
    }

    // ---- menus and clicks on the canvas ------------------------------------------------------------------------------------------

    ContextMenu ShapeMenu()
    {
        if (view.EditingPoints) return Ui.Menu(Ui.Item("頂点を滑らかにする", () => view.NodeKind(true)), Ui.Item("頂点を角にする", () => view.NodeKind(false)), Ui.Item("頂点の編集を終了", view.StartPoints));
        if (E.Sel.Count == 0 && !E.Editing) return Ui.Menu(Ui.Item("貼り付け", () => E.Paste(), "paste", "Ctrl+V"), new Separator(), Ui.Item("新しいスライド", () => E.NewSlide(), "slide+", "Ctrl+M", slide()), Ui.Item("スライドのリセット", E.ResetSlides, "reset", null, slide()), new Separator(), Ui.Item("グリッド線", () => Flag("grid"), null, "Shift+F9", true, view.ShowGrid), Ui.Item("ガイド", () => Flag("guides"), null, "Alt+F9", true, view.ShowGuides), Ui.Item("ルーラー", () => ShowRuler(!rulerH.IsVisible), null, null, true, rulerH.IsVisible), new Separator(), Ui.Item("背景…", () => BackgroundMenu(view), "bg"));
        var l = new List<object> { Ui.Item("切り取り", () => E.Copy(true), "cut", "Ctrl+X"), Ui.Item("コピー", () => E.Copy(), "copy", "Ctrl+C"), Ui.Item("貼り付け", () => E.Paste(), "paste", "Ctrl+V"), Ui.Item("形式を選択して貼り付け…", PasteSpecial), new Separator() };
        if (E.Editing)
        {
            l.Add(Ui.Item("フォント…", FontDialog, "font", "Ctrl+T")); l.Add(Ui.Item("段落…", ParagraphDialog, "spacing"));
            if (E.EquationAt() != null) l.Add(Ui.Item("数式の編集…", InsertEquation, "equation"));
        }
        if (E.Tbl != null) { l.Add(Ui.Sub("挿入", new object[] { Ui.Item("上に行", () => E.InsertRow(false), "rowA"), Ui.Item("下に行", () => E.InsertRow(true), "rowB"), Ui.Item("左に列", () => E.InsertCol(false), "colL"), Ui.Item("右に列", () => E.InsertCol(true), "colR") })); l.Add(Ui.Sub("削除", new object[] { Ui.Item("行", E.DeleteRow), Ui.Item("列", E.DeleteCol) })); l.Add(Ui.Item("セルの結合", E.MergeCells, "cells")); }
        if (!E.Editing)
        {
            if (E.One != null && Shp.Kind(E.One) == "sp") { l.Add(Ui.Item("テキストの編集", () => E.BeginText(E.One), "edit")); l.Add(Ui.Item("頂点の編集", view.StartPoints, "points")); }
            if (E.One != null && Shp.IsPicture(E.One)) l.Add(Ui.Item("トリミング", view.StartCrop, "crop"));
            if (E.ChartOf(E.One) != null) l.Add(Ui.Item("データの編集…", EditChartData, "table"));
            if (E.One != null && Diagram.Source(E.One) != null) l.Add(Ui.Item("テキストの編集…", EditDiagram, "edit"));
            l.Add(Ui.Sub("並べ替えと配置", ArrangeItems(), "arrange"));
            l.Add(Ui.Item(E.Sel.All(Editor.Locked) ? "ロック解除" : "ロック", () => E.SetLocked(!E.Sel.All(Editor.Locked)), "lock"));
            l.Add(Ui.Item("図として保存…", SavePicture, "save")); l.Add(Ui.Item("代替テキスト…", AltText, "accessibility"));
        }
        l.Add(Ui.Item("リンク…", () => Dialogs.Link(E, false), "link", "Ctrl+K")); if (slide()) l.Add(Ui.Item("コメントの追加", () => AddComment(null), "comment")); l.Add(new Separator()); l.Add(Ui.Item("書式設定…", () => Pane("format", true), "settings"));
        return Ui.Menu(l.ToArray());
    }

    ContextMenu SlideMenu(Section s)
    {
        if (E.IsMasterView) return Ui.Menu(Ui.Item("レイアウトの挿入", () => { Part n = null; E.Do("レイアウトの挿入", () => n = E.Deck.AddLayout(Master, "ユーザー設定レイアウト")); E.Go(n); }, "layout"), Ui.Item("削除", DeleteMasterPart, "delete"));
        if (s != null) { if (s.SlideIds.Select(E.Deck.SlideById).FirstOrDefault(p => p != null) is Part f) E.Go(f); return Ui.Menu(SectionItems()); }
        return Ui.Menu(Ui.Item("切り取り", () => E.CopySlides(true), "cut", "Ctrl+X"), Ui.Item("コピー", () => E.CopySlides(false), "copy", "Ctrl+C"), Ui.Item("貼り付け", () => E.Paste(), "paste", "Ctrl+V"), Ui.Item("元の書式を保持して貼り付け", () => E.Paste("keep")), new Separator(), Ui.Item("新しいスライド", () => E.NewSlide(), "slide+", "Ctrl+M"), Ui.Item("スライドの複製", E.DuplicateSlides, null, "Ctrl+D"), Ui.Item("スライドの削除", E.DeleteSlides, "delete", "Delete"), new Separator(), Ui.Sub("レイアウト", E.Deck.Masters.SelectMany(E.Deck.LayoutsOf).Select(y => (object)Ui.Item(Deck.LayoutName(y), () => E.SetLayout(y), null, null, true, E.Deck.LayoutOf(E.Part) == y)), "layout"), Ui.Item("スライドのリセット", E.ResetSlides, "reset"), Ui.Sub("セクション", SectionItems(), "section"), new Separator(), Ui.Item("非表示スライドに設定", E.HideSlides, "hide", null, true, Deck.IsHidden(E.Part)));
    }

    void FillPlaceholder(string icon, XElement s)
    {
        switch (icon)
        {
            case "picture": case "pic": InsertPictures(); break;
            case "table": case "tbl": TablePicker(view); break;
            case "chart": ChartPicker(view); break;
            case "diagram": case "dgm": DiagramPicker(view); break;
            case "video": case "media": if (Dialogs.OpenFile("メディア|" + string.Join(";", Editor.VideoExt.Concat(Editor.AudioExt).Select(x => "*" + x))) is string f) E.InsertFile(f); break;
            default: Icons(view); break;
        }
    }

    void OnDouble(XElement s)
    {
        if (s == null) return;
        if (E.ChartOf(s) != null) EditChartData();
        else if (Diagram.Source(s) != null) EditDiagram();
        else if (Shp.Media(s) != null) PlayMedia();
        else if (Shp.IsPicture(s)) ribbon.Show("picture");
        else if (IsSmartArt(s)) E.Say("「図形に変換」で編集できるようになります");
    }
}
