namespace Hakushi;

/// <summary>Colours, fonts and decoration of a built-in design.</summary>
sealed class ThemeDef
{
    public string Name, Major, Minor, MajorEa, MinorEa, Decor;
    public string[] Colors; // dk1 lt1 dk2 lt2 accent1-6 hlink folHlink
    public bool Dark;
}

/// <summary>Builds the blank presentation and the built-in designs.</summary>
static class Template
{
    public const string NsDecl = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";
    public static readonly string[] ColorNames = { "dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink" };

    static ThemeDef T(string name, string colors, string decor = "", bool dark = false, string major = "游ゴシック Light", string minor = "游ゴシック", string majorEa = null, string minorEa = null)
        => new() { Name = name, Colors = colors.Split(' '), Decor = decor, Dark = dark, Major = major, Minor = minor, MajorEa = majorEa ?? major, MinorEa = minorEa ?? minor };

    public static readonly ThemeDef[] Themes =
    {
        T("標準", "000000 FFFFFF 44546A E7E6E6 4472C4 ED7D31 A5A5A5 FFC000 5B9BD5 70AD47 0563C1 954F72"),
        T("インク", "1F2328 FFFFFF 30363D F3F4F6 2F6FEB 1F9D8F E0A100 D4552D 7A5AF8 5E6875 2F6FEB 7A5AF8", "left"),
        T("若葉", "22301F FFFFFF 2F5D3A EEF5EA 4C9A52 8CBF3F D9B310 2E7D8C A65E2E 6B7B5E 2E7D8C 6B7B5E", "bottom"),
        T("夕焼け", "33211C FFFFFF 7A2E1D FBF0E9 D9532C F0912E F4C145 A63A50 6E4B7E 8C7B70 A63A50 6E4B7E", "top"),
        T("海", "10283A FFFFFF 0F4C6B E8F3F8 1476A6 22A7B8 6CC2A1 F2B33D E36B4F 5B7C93 1476A6 5B7C93", "band"),
        T("桜", "3A2730 FFFFFF 8A3B5B FCF1F5 D65F8E F09DB5 9CBF8B E8B15A 7F8FC9 9A8790 B23E6C 7F8FC9", "corner"),
        T("紺", "FFFFFF 14213D E5E9F2 22335C 5AA9E6 FCA311 7FC8A9 F26A6A B8A1E3 AAB4C8 8CC8F5 C9B8EE", "left", true),
        T("墨", "FFFFFF 1B1B1D E6E6E6 2C2C30 4FB0C6 E8A33D 8CC269 E2604D A88BD4 9A9AA2 7CC9DB BFA8E2", "", true),
        T("モノクロ", "000000 FFFFFF 262626 F2F2F2 404040 7F7F7F A6A6A6 595959 BFBFBF D0D0D0 262626 7F7F7F", "top"),
        T("ラベンダー", "2B2440 FFFFFF 4B3C7A F3F0FA 7B61C4 B08BE0 5C9BD6 E58FB1 E5B567 857D9B 5A43A6 B08BE0", "corner"),
        T("紙", "3B332B FBF8F1 5C4B3A EFE7D6 A0643C 6E8B5B C79A3B 8C4A4A 5B7C8D 9A8C7A 8C4A4A 5B7C8D", "line", false, "游明朝 Demibold", "游明朝"),
        T("メイリオ", "222222 FFFFFF 37474F ECEFF1 0097A7 FF7043 7CB342 FBC02D 5C6BC0 78909C 00838F 5C6BC0", "line", false, "Segoe UI Semibold", "Segoe UI", "メイリオ", "メイリオ"),
    };

    static string Esc(string s) => new XText(s).ToString().Replace("\"", "&quot;");

    static string ColorScheme(ThemeDef t)
    {
        var sb = new StringBuilder("<a:clrScheme name=\"" + Esc(t.Name) + "\">");
        for (int i = 0; i < 12; i++) sb.Append($"<a:{ColorNames[i]}><a:srgbClr val=\"{t.Colors[i]}\"/></a:{ColorNames[i]}>");
        return sb.Append("</a:clrScheme>").ToString();
    }

    static string FontScheme(ThemeDef t) =>
        $"<a:fontScheme name=\"{Esc(t.Name)}\"><a:majorFont><a:latin typeface=\"{t.Major}\"/><a:ea typeface=\"{t.MajorEa}\"/><a:cs typeface=\"\"/></a:majorFont><a:minorFont><a:latin typeface=\"{t.Minor}\"/><a:ea typeface=\"{t.MinorEa}\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>";

    const string FmtScheme = "<a:fmtScheme name=\"Standard\"><a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"phClr\"><a:lumMod val=\"110000\"/><a:satMod val=\"105000\"/><a:tint val=\"67000\"/></a:schemeClr></a:gs><a:gs pos=\"100000\"><a:schemeClr val=\"phClr\"><a:lumMod val=\"105000\"/><a:satMod val=\"109000\"/><a:tint val=\"81000\"/></a:schemeClr></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill><a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"phClr\"><a:satMod val=\"103000\"/><a:lumMod val=\"102000\"/><a:tint val=\"94000\"/></a:schemeClr></a:gs><a:gs pos=\"100000\"><a:schemeClr val=\"phClr\"><a:lumMod val=\"99000\"/><a:satMod val=\"120000\"/><a:shade val=\"78000\"/></a:schemeClr></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill></a:fillStyleLst>"
        + "<a:lnStyleLst><a:ln w=\"6350\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/><a:miter lim=\"800000\"/></a:ln><a:ln w=\"12700\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/><a:miter lim=\"800000\"/></a:ln><a:ln w=\"19050\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/><a:miter lim=\"800000\"/></a:ln></a:lnStyleLst>"
        + "<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst><a:outerShdw blurRad=\"57150\" dist=\"19050\" dir=\"5400000\" algn=\"ctr\" rotWithShape=\"0\"><a:srgbClr val=\"000000\"><a:alpha val=\"63000\"/></a:srgbClr></a:outerShdw></a:effectLst></a:effectStyle></a:effectStyleLst>"
        + "<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"><a:tint val=\"95000\"/><a:satMod val=\"170000\"/></a:schemeClr></a:solidFill><a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"phClr\"><a:tint val=\"93000\"/><a:satMod val=\"150000\"/><a:shade val=\"98000\"/><a:lumMod val=\"102000\"/></a:schemeClr></a:gs><a:gs pos=\"100000\"><a:schemeClr val=\"phClr\"><a:shade val=\"63000\"/><a:satMod val=\"120000\"/></a:schemeClr></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill></a:bgFillStyleLst></a:fmtScheme>";

    public static XElement Theme(ThemeDef t) => XElement.Parse($"<a:theme xmlns:a=\"{N.A}\" name=\"{Esc(t.Name)}\"><a:themeElements>{ColorScheme(t)}{FontScheme(t)}{FmtScheme}</a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>");

    public static XElement Colors(ThemeDef t) => XElement.Parse(ColorScheme(t).Replace("<a:clrScheme ", $"<a:clrScheme xmlns:a=\"{N.A}\" "));
    public static XElement Fonts(ThemeDef t) => XElement.Parse(FontScheme(t).Replace("<a:fontScheme ", $"<a:fontScheme xmlns:a=\"{N.A}\" "));

    // ---- names of new parts ----------------------------------------------------

    /// <summary>
    /// English for the names a new deck is built with: layout names, placeholder names and the prompts in the master.
    /// They are written into the file, so they follow the screen language when the part is made and are never changed
    /// afterwards (an opened file keeps its own names).
    /// </summary>
    static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        ["タイトル スライド"] = "Title Slide",
        ["タイトルとコンテンツ"] = "Title and Content",
        ["セクション見出し"] = "Section Header",
        ["2 つのコンテンツ"] = "Two Content",
        ["比較"] = "Comparison",
        ["タイトルのみ"] = "Title Only",
        ["白紙"] = "Blank",
        ["タイトル付きのコンテンツ"] = "Content with Caption",
        ["タイトル付きの図"] = "Picture with Caption",
        ["タイトルと縦書きテキスト"] = "Title and Vertical Text",
        ["縦書きタイトルと縦書きテキスト"] = "Vertical Title and Text",
        ["タイトル"] = "Title",
        ["字幕"] = "Subtitle",
        ["縦書きタイトル"] = "Vertical Title",
        ["タイトル プレースホルダー"] = "Title Placeholder",
        ["テキスト プレースホルダー"] = "Text Placeholder",
        ["テキスト プレースホルダー 1"] = "Text Placeholder 1",
        ["テキスト プレースホルダー 2"] = "Text Placeholder 2",
        ["コンテンツ プレースホルダー"] = "Content Placeholder",
        ["コンテンツ プレースホルダー 1"] = "Content Placeholder 1",
        ["コンテンツ プレースホルダー 2"] = "Content Placeholder 2",
        ["図プレースホルダー"] = "Picture Placeholder",
        ["縦書きテキスト プレースホルダー"] = "Vertical Text Placeholder",
        ["日付プレースホルダー"] = "Date Placeholder",
        ["フッター プレースホルダー"] = "Footer Placeholder",
        ["スライド番号プレースホルダー"] = "Slide Number Placeholder",
        ["スライド イメージ"] = "Slide Image",
        ["ノート"] = "Notes",
        [TitlePrompt] = "Edit master title style",
        ["マスター サブタイトルの書式設定"] = "Edit master subtitle style",
        ["マスター テキストの書式設定"] = "Edit master text styles",
        [FiveLevels] = "Edit master text styles|Second level|Third level|Fourth level|Fifth level",
        ["図を追加"] = "Add picture",
        ["ユーザー設定レイアウト"] = "Custom Layout",
    };

    /// <summary>The name or prompt for a new part in the screen language (Japanese stays as written).</summary>
    public static string Name(string ja) => ja != null && !L.Ja && En.TryGetValue(ja, out var e) ? e : ja;

    /// <summary>A layout name and its other-language spelling, so either finds the layout ("Title Only" = 「タイトルのみ」).</summary>
    public static IEnumerable<string> LayoutAliases(string name)
    {
        yield return name;
        foreach (var p in En)
        {
            if (string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)) yield return p.Value;
            else if (string.Equals(p.Value, name, StringComparison.OrdinalIgnoreCase)) yield return p.Key;
        }
    }

    // ---- master and layouts -------------------------------------------------

    static string Ph(int id, string name, string ph, double[] box, string text, string body = "", string lst = "", string fld = null)
    {
        name = Name(name); if (fld == null) text = Name(text);
        string xf = box == null ? "" : $"<a:xfrm><a:off x=\"{X.ToEmu(box[0])}\" y=\"{X.ToEmu(box[1])}\"/><a:ext cx=\"{X.ToEmu(box[2])}\" cy=\"{X.ToEmu(box[3])}\"/></a:xfrm>";
        string content = fld != null
            ? $"<a:p><a:fld id=\"{{{Guid.NewGuid().ToString().ToUpperInvariant()}}}\" type=\"{fld}\"><a:rPr lang=\"ja-JP\"/><a:t>{text}</a:t></a:fld><a:endParaRPr lang=\"ja-JP\"/></a:p>"
            : text == null ? "<a:p><a:endParaRPr lang=\"ja-JP\"/></a:p>"
            : string.Concat(text.Split('|').Select((s, i) => $"<a:p><a:pPr lvl=\"{i}\"/><a:r><a:rPr lang=\"ja-JP\"/><a:t>{s}</a:t></a:r></a:p>"));
        return $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{name}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph {ph}/></p:nvPr></p:nvSpPr><p:spPr>{xf}</p:spPr><p:txBody><a:bodyPr {body}/><a:lstStyle>{lst}</a:lstStyle>{content}</p:txBody></p:sp>";
    }

    const string TreeHead = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";
    const string FiveLevels = "マスター テキストの書式設定|第 2 レベル|第 3 レベル|第 4 レベル|第 5 レベル";
    const string TitlePrompt = "マスター タイトルの書式設定";

    static double[] B(double x, double y, double w, double h) => new[] { x, y, w, h };

    static string Footers(int id, bool withBox)
    {
        const string lst = "<a:lvl1pPr algn=\"{0}\"><a:defRPr sz=\"1200\"><a:solidFill><a:schemeClr val=\"tx1\"><a:tint val=\"75000\"/></a:schemeClr></a:solidFill></a:defRPr></a:lvl1pPr>";
        string L(string a) => withBox ? string.Format(X.Inv, lst, a) : "";
        string body = withBox ? "vert=\"horz\" lIns=\"91440\" tIns=\"45720\" rIns=\"91440\" bIns=\"45720\" rtlCol=\"0\" anchor=\"ctr\"" : "";
        return Ph(id, "日付プレースホルダー", "type=\"dt\" sz=\"half\" " + (withBox ? "idx=\"2\"" : "idx=\"10\""), withBox ? B(88, 667, 288, 38) : null, DateTime.Today.ToString("yyyy/M/d", X.Inv), body, L("l"), "datetimeFigureOut")
            + Ph(id + 1, "フッター プレースホルダー", "type=\"ftr\" sz=\"quarter\" " + (withBox ? "idx=\"3\"" : "idx=\"11\""), withBox ? B(424, 667, 432, 38) : null, null, body, L("ctr"))
            + Ph(id + 2, "スライド番号プレースホルダー", "type=\"sldNum\" sz=\"quarter\" " + (withBox ? "idx=\"4\"" : "idx=\"12\""), withBox ? B(904, 667, 288, 38) : null, "‹#›", body, L("r"), "slidenum");
    }

    static string Levels(string kind)
    {
        var sb = new StringBuilder();
        int[] sizes = kind == "body" ? new[] { 2800, 2400, 2000, 1800, 1800, 1800, 1800, 1800, 1800 } : Enumerable.Repeat(1800, 9).ToArray();
        for (int i = 0; i < 9; i++)
        {
            int mar = kind == "body" ? 228600 + 457200 * i : 457200 * i;
            string ind = kind == "body" ? "-228600" : "0";
            sb.Append($"<a:lvl{i + 1}pPr marL=\"{mar}\" indent=\"{ind}\" algn=\"l\" defTabSz=\"914400\" rtl=\"0\" eaLnBrk=\"1\" latinLnBrk=\"0\" hangingPunct=\"1\">");
            if (kind == "body") sb.Append($"<a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:spcBef><a:spcPts val=\"{(i == 0 ? 1000 : 500)}\"/></a:spcBef><a:buFont typeface=\"Arial\" panose=\"020B0604020202020204\" pitchFamily=\"34\" charset=\"0\"/><a:buChar char=\"•\"/>");
            sb.Append($"<a:defRPr kumimoji=\"1\" sz=\"{sizes[i]}\" kern=\"1200\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/><a:ea typeface=\"+mn-ea\"/><a:cs typeface=\"+mn-cs\"/></a:defRPr></a:lvl{i + 1}pPr>");
        }
        return sb.ToString();
    }

    public static XElement Master() => XElement.Parse(
        $"<p:sldMaster {NsDecl}><p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree>{TreeHead}"
        + Ph(2, "タイトル プレースホルダー", "type=\"title\"", B(88, 38, 1104, 139), TitlePrompt, "vert=\"horz\" lIns=\"91440\" tIns=\"45720\" rIns=\"91440\" bIns=\"45720\" rtlCol=\"0\" anchor=\"ctr\"").Replace("anchor=\"ctr\"/>", "anchor=\"ctr\"><a:normAutofit/></a:bodyPr>")
        + Ph(3, "テキスト プレースホルダー", "type=\"body\" idx=\"1\"", B(88, 192, 1104, 457), FiveLevels, "vert=\"horz\" lIns=\"91440\" tIns=\"45720\" rIns=\"91440\" bIns=\"45720\" rtlCol=\"0\" anchor=\"t\"").Replace("anchor=\"t\"/>", "anchor=\"t\"><a:normAutofit/></a:bodyPr>")
        + Footers(4, true)
        + "</p:spTree></p:cSld><p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/><p:sldLayoutIdLst/>"
        + "<p:txStyles><p:titleStyle><a:lvl1pPr algn=\"l\" defTabSz=\"914400\" rtl=\"0\" eaLnBrk=\"1\" latinLnBrk=\"0\" hangingPunct=\"1\"><a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:spcBef><a:spcPct val=\"0\"/></a:spcBef><a:buNone/><a:defRPr kumimoji=\"1\" sz=\"4400\" kern=\"1200\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mj-lt\"/><a:ea typeface=\"+mj-ea\"/><a:cs typeface=\"+mj-cs\"/></a:defRPr></a:lvl1pPr></p:titleStyle>"
        + $"<p:bodyStyle>{Levels("body")}</p:bodyStyle><p:otherStyle>{Levels("other")}</p:otherStyle></p:txStyles></p:sldMaster>");

    static string NoBullets(int first, string align, string color, bool bold = false)
    {
        int[] sz = { first, Math.Max(1600, first - 400), 1800, 1600, 1600 };
        if (first < 2000) sz = new[] { first, 1400, 1200, 1000, 1000 };
        return string.Concat(Enumerable.Range(0, 5).Select(i => $"<a:lvl{i + 1}pPr marL=\"{457200 * i}\" indent=\"0\" algn=\"{align}\"><a:buNone/><a:defRPr sz=\"{sz[i]}\"{(bold ? " b=\"1\"" : "")}>{color}</a:defRPr></a:lvl{i + 1}pPr>"));
    }

    static string Layout(string name, string type, string shapes) =>
        $"<p:sldLayout {NsDecl} {(type == null ? "" : $"type=\"{type}\" ")}preserve=\"1\"><p:cSld name=\"{Name(name)}\"><p:spTree>{TreeHead}{shapes}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>";

    public static IEnumerable<XElement> Layouts()
    {
        const string grey = "<a:solidFill><a:schemeClr val=\"tx1\"><a:tint val=\"75000\"/></a:schemeClr></a:solidFill>";
        string T(double[] b = null, string body = "", string lst = "") => Ph(2, "タイトル", "type=\"title\"", b, TitlePrompt, body, lst);
        string Sz(int s) => $"<a:lvl1pPr><a:defRPr sz=\"{s}\"/></a:lvl1pPr>";
        var list = new[]
        {
            Layout("タイトル スライド", "title", Ph(2, "タイトル", "type=\"ctrTitle\"", B(160, 118, 960, 251), TitlePrompt, "anchor=\"b\"", "<a:lvl1pPr algn=\"ctr\"><a:defRPr sz=\"6000\"/></a:lvl1pPr>") + Ph(3, "字幕", "type=\"subTitle\" idx=\"1\"", B(160, 378, 960, 174), "マスター サブタイトルの書式設定", "", NoBullets(2400, "ctr", "")) + Footers(4, false)),
            Layout("タイトルとコンテンツ", "obj", T() + Ph(3, "コンテンツ プレースホルダー", "idx=\"1\"", null, FiveLevels) + Footers(4, false)),
            Layout("セクション見出し", "secHead", T(B(87, 179, 1104, 300), "anchor=\"b\"", Sz(6000)) + Ph(3, "テキスト プレースホルダー", "type=\"body\" idx=\"1\"", B(87, 482, 1104, 157), "マスター テキストの書式設定", "", NoBullets(2400, "l", grey)) + Footers(4, false)),
            Layout("2 つのコンテンツ", "twoObj", T() + Ph(3, "コンテンツ プレースホルダー 1", "sz=\"half\" idx=\"1\"", B(88, 192, 544, 457), FiveLevels) + Ph(4, "コンテンツ プレースホルダー 2", "sz=\"half\" idx=\"2\"", B(648, 192, 544, 457), FiveLevels) + Footers(5, false)),
            Layout("比較", "twoTxTwoObj", T(B(90, 38, 1104, 139)) + Ph(3, "テキスト プレースホルダー 1", "type=\"body\" idx=\"1\"", B(90, 176, 541, 87), "マスター テキストの書式設定", "anchor=\"b\"", NoBullets(2400, "l", "", true)) + Ph(4, "コンテンツ プレースホルダー 1", "sz=\"half\" idx=\"2\"", B(90, 263, 541, 387), FiveLevels) + Ph(5, "テキスト プレースホルダー 2", "type=\"body\" sz=\"quarter\" idx=\"3\"", B(648, 176, 544, 87), "マスター テキストの書式設定", "anchor=\"b\"", NoBullets(2400, "l", "", true)) + Ph(6, "コンテンツ プレースホルダー 2", "sz=\"quarter\" idx=\"4\"", B(648, 263, 544, 387), FiveLevels) + Footers(7, false)),
            Layout("タイトルのみ", "titleOnly", T() + Footers(3, false)),
            Layout("白紙", "blank", Footers(2, false)),
            Layout("タイトル付きのコンテンツ", "objTx", T(B(90, 48, 413, 168), "anchor=\"b\"", Sz(3200)) + Ph(3, "コンテンツ プレースホルダー", "idx=\"1\"", B(544, 104, 648, 512), FiveLevels) + Ph(4, "テキスト プレースホルダー", "type=\"body\" sz=\"half\" idx=\"2\"", B(90, 216, 413, 400), "マスター テキストの書式設定", "", NoBullets(1600, "l", "")) + Footers(5, false)),
            Layout("タイトル付きの図", "picTx", T(B(90, 48, 413, 168), "anchor=\"b\"", Sz(3200)) + Ph(3, "図プレースホルダー", "type=\"pic\" idx=\"1\"", B(544, 104, 648, 512), "図を追加", "", NoBullets(3200, "l", "")) + Ph(4, "テキスト プレースホルダー", "type=\"body\" sz=\"half\" idx=\"2\"", B(90, 216, 413, 400), "マスター テキストの書式設定", "", NoBullets(1600, "l", "")) + Footers(5, false)),
            Layout("タイトルと縦書きテキスト", "vertTx", T() + Ph(3, "縦書きテキスト プレースホルダー", "type=\"body\" orient=\"vert\" idx=\"1\"", null, FiveLevels, "vert=\"eaVert\"") + Footers(4, false)),
            Layout("縦書きタイトルと縦書きテキスト", "vertTitleAndTx", Ph(2, "縦書きタイトル", "type=\"title\" orient=\"vert\"", B(916, 38, 276, 610), TitlePrompt, "vert=\"eaVert\"") + Ph(3, "縦書きテキスト プレースホルダー", "type=\"body\" orient=\"vert\" idx=\"1\"", B(88, 38, 812, 610), FiveLevels, "vert=\"eaVert\"") + Footers(4, false)),
        };
        return list.Select(XElement.Parse);
    }

    // ---- decoration ----------------------------------------------------------

    public const string DecorName = "かるスライド 飾り", EnDecorName = "Karu Slide decoration", OldDecorName = "Hakushi 飾り";

    static string Rect(double x, double y, double w, double h, string clr, string geom = "rect", string extra = "") =>
        $"<p:sp {NsDecl}><p:nvSpPr><p:cNvPr id=\"0\" name=\"{(L.Ja ? DecorName : EnDecorName)}\"/><p:cNvSpPr/><p:nvPr userDrawn=\"1\"/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{X.ToEmu(x)}\" y=\"{X.ToEmu(y)}\"/><a:ext cx=\"{X.ToEmu(w)}\" cy=\"{X.ToEmu(h)}\"/></a:xfrm><a:prstGeom prst=\"{geom}\"><a:avLst/></a:prstGeom><a:solidFill><a:schemeClr val=\"{clr}\">{extra}</a:schemeClr></a:solidFill><a:ln><a:noFill/></a:ln></p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"ja-JP\"/></a:p></p:txBody></p:sp>";

    public static IEnumerable<XElement> Decor(string kind, double w, double h)
    {
        var l = kind switch
        {
            "left" => new[] { Rect(0, 0, 18, h, "accent1"), Rect(18, 0, 5, h, "accent2") },
            "bottom" => new[] { Rect(0, h - 14, w * .7, 14, "accent1"), Rect(w * .7, h - 14, w * .2, 14, "accent2"), Rect(w * .9, h - 14, w * .1, 14, "accent3") },
            "top" => new[] { Rect(0, 0, w, 12, "accent1") },
            "band" => new[] { Rect(0, 0, w, 10, "accent1"), Rect(0, h - 22, w, 22, "tx2") },
            "corner" => new[] { Rect(w - 150, -90, 240, 240, "accent1", "ellipse", "<a:alpha val=\"22000\"/>"), Rect(w - 70, 60, 110, 110, "accent2", "ellipse", "<a:alpha val=\"30000\"/>") },
            "line" => new[] { Rect(88, 176, w - 176, 2, "accent1") },
            _ => Array.Empty<string>(),
        };
        return l.Select(XElement.Parse);
    }

    // ---- package -------------------------------------------------------------

    public static Package Blank(ThemeDef theme = null, double w = 1280, double h = 720)
    {
        var k = new Package { Suspended = true };
        var pres = k.Add("/ppt/presentation.xml", N.Pml + "presentation.main+xml", XElement.Parse(
            $"<p:presentation {NsDecl} saveSubsetFonts=\"1\"><p:sldMasterIdLst/><p:sldIdLst/><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/><p:defaultTextStyle><a:defPPr><a:defRPr lang=\"ja-JP\"/></a:defPPr>{Levels("other")}</p:defaultTextStyle></p:presentation>"));
        k.Relate(null, pres, "officeDocument");
        var master = k.Add("/ppt/slideMasters/slideMaster1.xml", N.Pml + "slideMaster+xml", Master());
        pres.Root.Element(N.P + "sldMasterIdLst").Add(new XElement(N.P + "sldMasterId", new XAttribute("id", "2147483648"), new XAttribute(N.R + "id", k.Relate(pres, master, "slideMaster"))));
        var th = k.Add("/ppt/theme/theme1.xml", "application/vnd.openxmlformats-officedocument.theme+xml", Theme(theme ?? Themes[0]));
        k.Relate(master, th, "theme");
        long id = 2147483649;
        foreach (var l in Layouts())
        {
            var lp = k.Add(k.NewName("/ppt/slideLayouts/slideLayout{0}.xml"), N.Pml + "slideLayout+xml", l);
            k.Relate(lp, master, "slideMaster");
            master.Root.Element(N.P + "sldLayoutIdLst").Add(new XElement(N.P + "sldLayoutId", new XAttribute("id", id++), new XAttribute(N.R + "id", k.Relate(master, lp, "slideLayout"))));
        }
        k.Relate(pres, k.Add("/ppt/presProps.xml", N.Pml + "presProps+xml", XElement.Parse($"<p:presentationPr {NsDecl}/>")), "presProps");
        k.Relate(pres, k.Add("/ppt/viewProps.xml", N.Pml + "viewProps+xml", XElement.Parse($"<p:viewPr {NsDecl}/>")), "viewProps");
        k.Relate(pres, th, "theme");
        k.Relate(pres, k.Add("/ppt/tableStyles.xml", N.Pml + "tableStyles+xml", XElement.Parse($"<a:tblStyleLst xmlns:a=\"{N.A}\" def=\"{{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}}\"/>")), "tableStyles");
        var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", X.Inv);
        k.Relate(null, k.Add("/docProps/core.xml", "application/vnd.openxmlformats-package.core-properties+xml", XElement.Parse(
            $"<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><dc:title></dc:title><dc:creator></dc:creator><dcterms:created xsi:type=\"dcterms:W3CDTF\">{now}</dcterms:created><dcterms:modified xsi:type=\"dcterms:W3CDTF\">{now}</dcterms:modified></cp:coreProperties>")),
            "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties");
        k.Relate(null, k.Add("/docProps/app.xml", "application/vnd.openxmlformats-officedocument.extended-properties+xml", XElement.Parse("<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Application>Hakushi</Application></Properties>")), "extended-properties");
        k.Suspended = false;
        return k;
    }

    public static XElement NotesMaster() => XElement.Parse(
        $"<p:notesMaster {NsDecl}><p:cSld><p:bg><p:bgRef idx=\"1001\"><a:schemeClr val=\"bg1\"/></p:bgRef></p:bg><p:spTree>{TreeHead}"
        + $"<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"{Name("スライド イメージ")}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\" noRot=\"1\" noChangeAspect=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"sldImg\" idx=\"2\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"685800\" y=\"1143000\"/><a:ext cx=\"5486400\" cy=\"3086100\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:noFill/><a:ln w=\"12700\"><a:solidFill><a:prstClr val=\"black\"/></a:solidFill></a:ln></p:spPr></p:sp>"
        + Ph(3, "ノート", "type=\"body\" sz=\"quarter\" idx=\"3\"", B(72, 462, 576, 378), FiveLevels)
        + "</p:spTree></p:cSld><p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
        + $"<p:notesStyle>{Levels("other").Replace("sz=\"1800\"", "sz=\"1200\"")}</p:notesStyle></p:notesMaster>");

    public static XElement NotesSlide(string text) => XElement.Parse(
        $"<p:notes {NsDecl}><p:cSld><p:spTree>{TreeHead}<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"{Name("スライド イメージ")}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\" noRot=\"1\" noChangeAspect=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"sldImg\"/></p:nvPr></p:nvSpPr><p:spPr/></p:sp>"
        + $"<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"{Name("ノート")}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"body\" idx=\"1\"/></p:nvPr></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/>"
        + string.Concat((text ?? "").Split('\n').Select(s => s.Length == 0 ? "<a:p><a:endParaRPr lang=\"ja-JP\"/></a:p>" : $"<a:p><a:r><a:rPr lang=\"ja-JP\"/><a:t>{Esc(s)}</a:t></a:r></a:p>"))
        + "</p:txBody></p:sp></p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:notes>");

    public static XElement EmptySlide() => XElement.Parse($"<p:sld {NsDecl}><p:cSld><p:spTree>{TreeHead}</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>");
    public static XElement EmptyLayout(string name) => XElement.Parse(Layout(Esc(name), null, Ph(2, "タイトル", "type=\"title\"", null, TitlePrompt) + Footers(3, false)));
}
