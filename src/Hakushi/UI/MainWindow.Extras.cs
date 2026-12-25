using System.IO.Compression;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Hakushi;

/// <summary>Smaller commands: windows, themes, notes and other extras.</summary>
sealed partial class MainWindow
{
    // ---- windows: switch and arrange ----------------------------------------------------------------------------

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowPos")] static extern bool MoveWin(IntPtr h, IntPtr after, int x, int y, int w, int hh, int flags);

    /// <summary>Every Hakushi window on this desktop, this one first.</summary>
    static List<(IntPtr Handle, string Title, bool Self)> HakushiWindows()
    {
        var self = System.Diagnostics.Process.GetCurrentProcess();
        var l = new List<(IntPtr, string, bool)>();
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(self.ProcessName))
            using (p)
                if (p.MainWindowHandle != IntPtr.Zero) l.Add((p.MainWindowHandle, p.MainWindowTitle, p.Id == self.Id));
        return l.OrderByDescending(x => x.Item3).ToList();
    }

    object[] SwitchMenu() => HakushiWindows().Select(w => (object)Ui.Item((w.Self ? "● " : "") + w.Title, () => { ShowWindow(w.Handle, 9); SetForegroundWindow(w.Handle); })).ToArray();

    /// <summary>Puts every Hakushi window side by side on the screen of this one.</summary>
    void ArrangeWindows()
    {
        var l = HakushiWindows();
        var area = SystemParameters.WorkArea;
        var dpi = VisualTreeHelper.GetDpi(this);
        int n = l.Count, cols = (int)Math.Ceiling(Math.Sqrt(n)), rows = (int)Math.Ceiling(n / (double)cols);
        double w = area.Width / cols, h = area.Height / rows;
        for (int i = 0; i < n; i++)
        {
            ShowWindow(l[i].Handle, 9);
            MoveWin(l[i].Handle, IntPtr.Zero, (int)((area.Left + i % cols * w) * dpi.DpiScaleX), (int)((area.Top + i / cols * h) * dpi.DpiScaleY), (int)(w * dpi.DpiScaleX), (int)(h * dpi.DpiScaleY), 0x0004 | 0x0040);
        }
    }

    // ---- reading order ----------------------------------------------------------------------------------------

    /// <summary>The order a screen reader follows is the order of the shapes in the slide: first is read first.</summary>
    FrameworkElement ReadingOrderPane()
    {
        var p = new StackPanel();
        p.Children.Add(Ui.Text("スクリーン リーダーは上から順に読み上げます。選んで ↑↓ で並べ替えます。", 11.5, Ui.Muted).With(t => { t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 8); }));
        var up = Ui.Btn(Ui.Row(Ui.Icon("up", 12), Ui.Text("前へ").Margin(6)), () => E.Order("backward"), "読む順を前へ");
        var down = Ui.Btn(Ui.Row(Ui.Icon("down", 12), Ui.Text("後へ").Margin(6)), () => E.Order("forward"), "読む順を後へ");
        up.IsEnabled = down.IsEnabled = E.Sel.Count > 0;
        p.Children.Add(Ui.Row(up, down).Margin(0, 0, 0, 8));
        int i = 0;
        foreach (var s in Shp.Children(E.Tree).Where(s => !Shp.Hidden(s)))
        {
            var e = s; bool on = E.Sel.Contains(e), deco = Editor.Decorative(e);
            var label = Shp.Name(e) + (string.IsNullOrWhiteSpace(Shp.Alt(e)) ? "" : "  — " + Shp.Alt(e));
            var b = Ui.Btn(Ui.Row(Ui.Text((++i).ToString(X.Inv), 11, Ui.Muted).With(t => t.Width = 22), Ui.Text(label + (deco ? "（装飾用・読まない）" : ""), 12, deco ? Ui.Muted : null).With(t => { t.MaxWidth = 230; t.TextTrimming = TextTrimming.CharacterEllipsis; })), () => E.Select(e));
            b.HorizontalContentAlignment = HorizontalAlignment.Left; if (on) b.Background = Ui.Res<Brush>("On");
            p.Children.Add(b);
        }
        return p;
    }

    /// <summary>A fix the checker can make in one click, or null.</summary>
    (string Label, Action Run)? QuickFix(Part s, XElement e, string text)
    {
        if (text.StartsWith("スライドのタイトルがありません", StringComparison.Ordinal))
            return ("タイトルを追加", () => { E.Go(s); if (e?.Parent != null) { E.Select(e); E.BeginText(e); } else E.Do("タイトルの追加", () => AddTitle(s)); });
        if (text.StartsWith("代替テキストがありません", StringComparison.Ordinal) && e != null)
            return ("装飾用にする", () => { E.Go(s); E.Select(e); E.Alt("", true); });
        if (text.StartsWith("表に見出し行がありません", StringComparison.Ordinal) && e != null)
            return ("見出し行にする", () => { E.Go(s); E.Select(e); E.Do("見出し行", () => Shp.Table(e).Element(N.A + "tblPr").Set("firstRow", "1")); });
        return null;
    }

    /// <summary>A title placeholder with the slide number as its text, pushed off the slide so the design does not change.</summary>
    void AddTitle(Part s)
    {
        var tree = Shp.Tree(s);
        int n = E.Slides.IndexOf(s) + 1;
        var t = Shp.Frag($"<p:sp><p:nvSpPr><p:cNvPr id=\"{Shp.NextId(tree)}\" name=\"タイトル {n}\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"-1000000\"/><a:ext cx=\"6000000\" cy=\"800000\"/></a:xfrm></p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"ja-JP\"/><a:t>スライド {n}</a:t></a:r></a:p></p:txBody></p:sp>");
        var head = tree.Element(N.P + "grpSpPr");
        head.AddAfterSelf(t);
    }

    // ---- themes: save as .thmx and read one -------------------------------------------------------------------------

    const string ThemeType = "application/vnd.openxmlformats-officedocument.theme+xml";
    const string ThemeRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme";

    void SaveTheme()
    {
        var part = E.Deck.Pkg.TargetOfType(Master, "theme");
        if (part == null || Dialogs.SaveFile("標準テーマ形式 (*.thmx)|*.thmx", "テーマ") is not string f) return;
        WriteTheme(part.Root, f);
        Toast("テーマを保存しました: " + System.IO.Path.GetFileName(f));
    }

    /// <summary>A theme package that PowerPoint can browse to. Pictures in the theme are left out, so the file stands on its own.</summary>
    internal static void WriteTheme(XElement theme, string path)
    {
        var t = new XElement(theme);
        foreach (var b in t.Descendants(N.A + "blipFill").ToList()) b.ReplaceWith(new XElement(N.A + "solidFill", new XElement(N.A + "schemeClr", new XAttribute("val", "phClr"))));
        using var fs = File.Create(path);
        using var z = new ZipArchive(fs, ZipArchiveMode.Create);
        void Put(string name, XElement x) { using var s = z.CreateEntry(name).Open(); using var w = System.Xml.XmlWriter.Create(s, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false) }); new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), x).WriteTo(w); }
        XNamespace ct = "http://schemas.openxmlformats.org/package/2006/content-types", rl = "http://schemas.openxmlformats.org/package/2006/relationships";
        // the package starts at a theme manager, which points to the theme: PowerPoint refuses a .thmx without it
        Put("[Content_Types].xml", new XElement(ct + "Types", new XElement(ct + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")), new XElement(ct + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
            new XElement(ct + "Override", new XAttribute("PartName", "/theme/theme/themeManager.xml"), new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.themeManager+xml")), new XElement(ct + "Override", new XAttribute("PartName", "/theme/theme/theme1.xml"), new XAttribute("ContentType", ThemeType))));
        Put("_rels/.rels", new XElement(rl + "Relationships", new XElement(rl + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"), new XAttribute("Target", "theme/theme/themeManager.xml"))));
        Put("theme/theme/themeManager.xml", new XElement(N.A + "themeManager", new XAttribute(XNamespace.Xmlns + "a", N.A.NamespaceName)));
        Put("theme/theme/_rels/themeManager.xml.rels", new XElement(rl + "Relationships", new XElement(rl + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", ThemeRel), new XAttribute("Target", "theme1.xml"))));
        Put("theme/theme/theme1.xml", t);
    }

    /// <summary>The theme in a .thmx, .pptx or .potx file. Only the theme part is read, with no DTDs and a size limit.</summary>
    internal static XElement ReadTheme(string path)
    {
        using var z = ZipFile.OpenRead(path);
        var e = z.Entries.Where(x => x.FullName.Replace('\\', '/').EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && x.FullName.Replace('\\', '/').Contains("theme/theme")).OrderBy(x => x.FullName.Length).FirstOrDefault()
            ?? z.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').StartsWith("ppt/theme/", StringComparison.OrdinalIgnoreCase));
        if (e == null || e.Length > 20 * 1024 * 1024) throw new InvalidDataException("テーマが見つかりません。");
        using var s = e.Open();
        using var r = System.Xml.XmlReader.Create(s, new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null });
        var root = XElement.Load(r);
        if (root.Name != N.A + "theme" || root.Element(N.A + "themeElements") == null) throw new InvalidDataException("テーマが見つかりません。");
        return root;
    }

    void BrowseTheme()
    {
        if (Dialogs.OpenFile("テーマとプレゼンテーション|*.thmx;*.pptx;*.potx|すべてのファイル|*.*", "テーマの参照") is not string f) return;
        var t = ReadTheme(f);
        foreach (var b in t.Descendants(N.A + "blipFill").ToList()) b.ReplaceWith(new XElement(N.A + "solidFill", new XElement(N.A + "schemeClr", new XAttribute("val", "phClr"))));
        E.EndText();
        E.Do("テーマの参照", () => { foreach (var m in E.Deck.Masters) { var part = E.Deck.Pkg.TargetOfType(m, "theme"); part?.Root.ReplaceAll(t.Attributes(), t.Nodes()); } });
    }

    // ---- background styles -------------------------------------------------------------------------------------

    /// <summary>The twelve styles of the theme: four colors of the theme, each with its three background fills.</summary>
    void BackgroundStyles(UIElement at)
    {
        var ctx = E.Ctx;
        IEnumerable<(string, string, Func<UIElement>, Action)> Items()
        {
            foreach (var idx in new[] { 1001, 1002, 1003 })
                foreach (var c in new[] { "bg1", "bg2", "tx2", "tx1" })
                {
                    string cc = c; int ii = idx; var col = ctx.Scheme(c);
                    Brush face = ii == 1001 ? new SolidColorBrush(col) : new LinearGradientBrush(Lighter(col, ii == 1002 ? .35 : .15), Darker(col, ii == 1002 ? .1 : .3), 90);
                    yield return ("", $"スタイル {(ii - 1001) * 4 + Array.IndexOf(new[] { "bg1", "bg2", "tx2", "tx1" }, c) + 1}", () => new Border { Width = 64, Height = 36, Background = face, BorderBrush = Ui.Line, BorderThickness = new Thickness(1) }, () => SetBackgroundStyle(ii, cc));
                }
        }
        Gallery(at, 4, 76, Items(), false);
    }

    static Color Lighter(Color c, double t) => Color.FromRgb((byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));
    static Color Darker(Color c, double t) => Color.FromRgb((byte)(c.R * (1 - t)), (byte)(c.G * (1 - t)), (byte)(c.B * (1 - t)));

    /// <summary>Applies to every master, and lets the slides follow by removing their own backgrounds.</summary>
    void SetBackgroundStyle(int idx, string color) => E.Do("背景のスタイル", () =>
    {
        foreach (var m in E.Deck.Masters)
        {
            var c = m.Root.Element(N.P + "cSld"); c.Element(N.P + "bg")?.Remove();
            c.AddFirst(Shp.Frag($"<p:bg><p:bgRef idx=\"{idx}\"><a:schemeClr val=\"{color}\"/></p:bgRef></p:bg>"));
        }
        foreach (var s in E.Slides) s.Root.At(N.P + "cSld", N.P + "bg")?.Remove();
    });

    // ---- picture corrections ------------------------------------------------------------------------------------

    void PictureCorrections(UIElement at)
    {
        var steps = new[] { -40, -20, 0, 20, 40 };
        IEnumerable<(string, string, Func<UIElement>, Action)> Items()
        {
            foreach (var c in steps)
                foreach (var b in steps)
                {
                    int bb = b, cc = c;
                    yield return ("明るさ / コントラスト", $"明るさ {bb:+0;-0;0}% コントラスト {cc:+0;-0;0}%", () => Face(bb, cc), () => E.Lum(bb, cc));
                }
        }
        Gallery(at, 5, 64, Items(), false, ("図の修整のオプション…", () => Pane("format", true)));

        static UIElement Face(int b, int c)
        {
            // a small gray ramp treated like the picture would be
            var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            foreach (var (v, o) in new[] { (40, 0.0), (128, .5), (215, 1.0) })
            {
                double x = v / 255.0; x = (x - .5) * (1 + c / 100.0) + .5 + b / 100.0;
                byte y = (byte)Math.Max(0, Math.Min(255, x * 255));
                g.GradientStops.Add(new GradientStop(Color.FromRgb(y, (byte)Math.Min(255, y + 10), (byte)Math.Min(255, y + 25)), o));
            }
            return new Border { Width = 52, Height = 40, Background = g, BorderBrush = Ui.Line, BorderThickness = new Thickness(1) };
        }
    }

    // ---- table cell margins ---------------------------------------------------------------------------------------

    void CellMarginDialog()
    {
        // the editor works in pixels (1/96 inch); the dialog shows points like PowerPoint
        double l = 9.6, t = 4.8, r = 9.6, b = 4.8;
        if (E.Sel.FirstOrDefault() is XElement s && Shp.Table(s)?.Descendants(N.A + "tcPr").FirstOrDefault() is XElement p)
        {
            l = p.Px("marL", l); t = p.Px("marT", t); r = p.Px("marR", r); b = p.Px("marB", b);
        }
        double L = l * .75, T = t * .75, Rr = r * .75, B = b * .75;
        if (!Dialogs.Form("セルの余白", Ui.Col(
            Ui.Field("左", new NumBox(L, 0, 150, .5, "pt", v => L = v)), Ui.Field("右", new NumBox(Rr, 0, 150, .5, "pt", v => Rr = v)),
            Ui.Field("上", new NumBox(T, 0, 150, .5, "pt", v => T = v)), Ui.Field("下", new NumBox(B, 0, 150, .5, "pt", v => B = v))))) return;
        E.CellMargin(L / .75, T / .75, Rr / .75, B / .75);
    }
}

sealed partial class MainWindow
{
    /// <summary>Name, version and where the settings are kept.</summary>
    void About() => Dialogs.Message(App.Name + " について", $"{App.Name} ({App.English})  バージョン {App.Version}\n\nWindows 用のプレゼンテーション作成アプリです。\n設定とエラーログ: {Log.Folder}\n\n" + LicenseText);

    /// <summary>What the program is made of. Kept true by the build: the project references no packages.</summary>
    internal const string LicenseText =
        "ライセンス\n" +
        "・サードパーティ製のランタイム ライブラリは含みません。.NET Framework と Windows に標準で入っている機能だけで動きます。\n" +
        "・スライドに入れるアイコンは、このアプリのために描いたものです。\n" +
        "・画面の記号は Windows 付属のフォントを名前で呼び出して表示するだけで、同梱も文書への書き込みもしません。";

    void Licenses() => Dialogs.Message("ライセンス", LicenseText);
}
