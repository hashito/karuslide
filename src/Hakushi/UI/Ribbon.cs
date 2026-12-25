using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Hakushi;

/// <summary>Tabs with groups of commands. A tab is built when it is first shown.</summary>
sealed class Ribbon : DockPanel
{
    public sealed class Tab { public string Id, Label; public Func<bool> Visible; public Action<Tab> Build; public ToggleButton Head; public StackPanel Body; public bool Context; }
    /// <summary>Runs a command of the toolbox: set by the window so that every button goes through its registry.</summary>
    public Action<Cmd, IDictionary<string, object>> Invoke = (c, a) => Ui.Guard(c.Run);

    readonly StackPanel heads = new() { Orientation = Orientation.Horizontal };
    readonly ScrollViewer host = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Height = 92, Focusable = false };
    readonly List<(Tab Tab, Action Sync)> syncs = new();
    public readonly List<Tab> Tabs = new();
    public readonly List<Cmd> Commands = new();
    public readonly DockPanel Bar = new() { LastChildFill = true, Height = 36 };
    Tab current, building;
    StackPanel group;
    string groupName;
    public bool Collapsed { get; private set; }

    public Ribbon()
    {
        Background = Brushes.White;
        SetDock(Bar, Dock.Top);
        Children.Add(Bar);
        Bar.Children.Add(heads);
        Children.Add(host);
        host.PreviewMouseWheel += (_, e) => { host.ScrollToHorizontalOffset(host.HorizontalOffset - e.Delta); e.Handled = true; };
    }

    public Tab Add(string id, string label, Action<Tab> build, Func<bool> visible = null)
    {
        var t = new Tab { Id = id, Label = label, Build = build, Visible = visible, Context = visible != null };
        t.Head = new Flag { Content = label, Style = Ui.Res<Style>("Flat"), Padding = new Thickness(11, 5, 11, 5), Margin = new Thickness(1, 4, 1, 3), FontSize = 12.5 };
        if (t.Context) t.Head.Foreground = Ui.Accent;
        ((Flag)t.Head).Run = () => { if (current == t && !Collapsed) { t.Head.IsChecked = true; return; } if (Collapsed) Collapse(false); Show(t); };
        t.Head.MouseDoubleClick += (_, _) => Collapse(!Collapsed);
        heads.Children.Add(t.Head);
        Tabs.Add(t);
        return t;
    }

    public void Collapse(bool v) { Collapsed = v; host.Visibility = v ? Visibility.Collapsed : Visibility.Visible; foreach (var t in Tabs) t.Head.IsChecked = !v && t == current; }

    public void Show(string id) { var t = Tabs.FirstOrDefault(x => x.Id == id); if (t != null) Show(t); }
    public string Current => current?.Id;

    /// <summary>Puts the named tabs first, in the given order.</summary>
    public void Order(string[] ids)
    {
        var first = ids.Select(i => Tabs.FirstOrDefault(t => t.Id == i)).Where(t => t != null).ToList();
        var rest = Tabs.Except(first).ToList();
        Tabs.Clear(); Tabs.AddRange(first); Tabs.AddRange(rest);
        heads.Children.Clear(); foreach (var t in Tabs) heads.Children.Add(t.Head);
    }

    void Show(Tab t)
    {
        current = t;
        foreach (var x in Tabs) x.Head.IsChecked = x == t;
        Ensure(t);
        host.Content = t.Body;
        Sync();
    }

    void Ensure(Tab t)
    {
        if (t.Body != null) return;
        t.Body = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0) };
        building = t; t.Build(t); building = null;
        L.Apply(t.Body);
    }

    /// <summary>Builds every tab so that the command search knows all commands.</summary>
    public void BuildAll() { foreach (var t in Tabs) Ensure(t); }

    public void Sync()
    {
        foreach (var t in Tabs.Where(t => t.Context))
        {
            bool v = t.Visible();
            t.Head.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
            if (!v && current == t) { Show(Tabs.First(x => x.Id == "home")); return; }
        }
        foreach (var s in syncs) if (s.Tab == current) s.Sync();
    }

    public void OnSync(Action a) => syncs.Add((building, a));

    public void Group(string label)
    {
        groupName = label;
        if (building.Body.Children.Count > 0) building.Body.Children.Add(new Border { Width = 1, Background = Ui.Line, Margin = new Thickness(7, 8, 7, 8) });
        group = new StackPanel { Orientation = Orientation.Horizontal, Height = 66, VerticalAlignment = VerticalAlignment.Top };
        var g = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        g.RowDefinitions.Add(new RowDefinition()); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
        var t = Ui.Text(label, 10.5, Ui.Muted); t.HorizontalAlignment = HorizontalAlignment.Center; t.TextWrapping = TextWrapping.NoWrap;
        Grid.SetRow(t, 1);
        g.Children.Add(group); g.Children.Add(t);
        building.Body.Children.Add(g);
    }

    public void Put(UIElement e) => group.Children.Add(e);

    ButtonBase Setup(ButtonBase b, string label, string icon, Action run, string keys, Func<bool> enabled, Func<bool> check)
    {
        b.Style = Ui.Res<Style>("Flat");
        b.ToolTip = label + (keys == null ? "" : $"  ({keys})");
        ToolTipService.SetShowOnDisabled(b, true);
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        var cmd = new Cmd { Name = label, Group = groupName, Tab = building?.Id, Icon = icon, Run = run, Keys = keys, Tip = (groupName ?? "") + (keys == null ? "" : "  " + keys), Checked = check };
        if (enabled != null) cmd.Enabled = enabled;
        if (b is Flag f) f.Run = () => { Invoke(cmd, null); f.IsChecked = check(); }; else b.Click += (_, _) => Invoke(cmd, null);
        Commands.Add(cmd);
        if (enabled != null || check != null) OnSync(() => { if (enabled != null) b.IsEnabled = enabled(); if (check != null) ((ToggleButton)b).IsChecked = check(); });
        return b;
    }

    static string Wrap(string s) => s.Length > 6 && !s.Contains("\n") && !s.Contains(" ") ? s : s.Replace(" ", "\n");

    public ButtonBase Big(string icon, string label, Action run, string keys = null, Func<bool> enabled = null, Func<bool> check = null)
    {
        var b = Make(check);
        b.Content = Ui.Col(Ui.Icon(icon, 20), Ui.Text(Wrap(label), 11).With(t => { t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 5, 0, 0); t.MaxWidth = 84; t.LineHeight = 14; t.HorizontalAlignment = HorizontalAlignment.Center; }));
        b.MinWidth = 46; b.Height = 64; b.VerticalContentAlignment = VerticalAlignment.Top; b.Padding = new Thickness(6, 6, 6, 0);
        Setup(b, label.Replace("\n", "").Replace(" ", ""), icon, run, keys, enabled, check);
        Put(b);
        return b;
    }

    static ButtonBase Make(Func<bool> check) => check == null ? new Button() : new Flag();

    /// <summary>A large button that opens a menu or popup below itself.</summary>
    public void DropDown(string icon, string label, Func<object[]> menu, Func<bool> enabled = null)
    {
        ButtonBase b = null;
        b = Big(icon, label, () => Ui.Menu(menu()).Open(b), null, enabled);
        Commands[Commands.Count - 1].Menu = menu;
        ((StackPanel)b.Content).Children.Add(Arrow());
    }

    public void DropUi(string icon, string label, Action<UIElement> open, Func<bool> enabled = null)
    {
        ButtonBase b = null;
        b = Big(icon, label, () => open(b), null, enabled);
        ((StackPanel)b.Content).Children.Add(Arrow());
    }

    static UIElement Arrow() => new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L3,3 6,0"), Stroke = Ui.Muted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };

    public ButtonBase Small(string icon, string label, Action run, bool text = true, string keys = null, Func<bool> enabled = null, Func<bool> check = null, bool arrow = false)
    {
        var b = Make(check);
        var r = Ui.Row(Ui.Icon(icon, 14));
        if (text) r.Children.Add(Ui.Text(label, 11.5).With(t => { t.Margin = new Thickness(6, 0, 0, 0); t.TextWrapping = TextWrapping.NoWrap; }));
        if (arrow) r.Children.Add(Arrow().With(a => { ((FrameworkElement)a).Margin = new Thickness(4, 1, 0, 0); ((FrameworkElement)a).VerticalAlignment = VerticalAlignment.Center; }));
        b.Content = r; b.Height = 21; b.Padding = new Thickness(5, 0, 5, 0); b.HorizontalContentAlignment = HorizontalAlignment.Left;
        Setup(b, label, icon, run, keys, enabled, check);
        return b;
    }

    public ButtonBase SmallDrop(string icon, string label, Func<object[]> menu, bool text = true, Func<bool> enabled = null) { ButtonBase b = null; b = Small(icon, label, () => Ui.Menu(menu()).Open(b), text, null, enabled, null, true); Commands[Commands.Count - 1].Menu = menu; return b; }
    public ButtonBase SmallUi(string icon, string label, Action<UIElement> open, bool text = true, Func<bool> enabled = null) { ButtonBase b = null; b = Small(icon, label, () => open(b), text, null, enabled, null, true); return b; }

    /// <summary>Up to three controls above each other.</summary>
    public void Stack(params UIElement[] e) { var p = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(1, 0, 1, 0) }; foreach (var x in e) if (x != null) p.Children.Add(x); Put(p); }
    public static StackPanel Line(params UIElement[] e) { var p = Ui.Row(e); p.Height = 31; foreach (FrameworkElement x in p.Children) x.VerticalAlignment = VerticalAlignment.Center; return p; }

    /// <summary>A check box. It is also a command: without arguments it switches, with {"value": true|false} it sets.</summary>
    public CheckBox Check(string label, Func<bool> get, Action<bool> set)
    {
        var c = new Tick { Content = label, Focusable = false, Height = 21, FontSize = 11.5 };
        var cmd = new Cmd { Name = label, Group = groupName, Tab = building?.Id, Icon = "check", Run = () => set(!get()), Checked = get, Tip = (groupName ?? "") + "  オン/オフ", Direct = a => set(Ai.Bool(a, "value")) };
        cmd.Args.Add(new ArgSpec("value", "bool", false, null, null, "省略すると切り替える"));
        Commands.Add(cmd);
        c.Done = () => Invoke(cmd, new Dictionary<string, object> { ["value"] = c.IsChecked == true });
        OnSync(() => c.IsChecked = get());
        return c;
    }

    /// <summary>A number field. It is also a command that takes {"value": number}; from the search it asks for the value.</summary>
    public FrameworkElement Num(string label, double min, double max, double step, string unit, Func<double> get, Action<double> set, double lw = 46)
    {
        Cmd cmd = null;
        cmd = new Cmd
        {
            Name = label,
            Group = groupName,
            Tab = building?.Id,
            Icon = "edit",
            Tip = (groupName ?? "") + (unit.Length > 0 ? $"  ({unit})" : ""),
            Run = () => { var v = get(); if (double.IsNaN(v)) v = min; if (Dialogs.Form(label, Ui.Field("値", new NumBox(v, min, max, step, unit, x => v = x).Named("value")))) set(v); },
            Direct = a => set(Math.Max(min, Math.Min(max, Ai.Num(a, "value")))),
        };
        cmd.Args.Add(new ArgSpec("value", "number", true, null, null, $"{min.ToString(X.Inv)}〜{max.ToString(X.Inv)} {unit}".Trim()));
        Commands.Add(cmd);
        var n = new NumBox(min, min, max, step, unit, v => Invoke(cmd, new Dictionary<string, object> { ["value"] = v }), 84) { Height = 21 };
        OnSync(() => n.Value = get());
        return Ui.Row(Ui.Text(label, 11.5).With(t => { t.Width = lw; t.TextWrapping = TextWrapping.NoWrap; }), n).With(r => r.Height = 21);
    }
}

/// <summary>Colour popup with theme colours, standard colours, recent ones and an exact value.</summary>
static class ColorMenu
{
    static readonly (string Id, string Label)[] Theme = { ("bg1", "背景 1"), ("tx1", "テキスト 1"), ("bg2", "背景 2"), ("tx2", "テキスト 2"), ("accent1", "アクセント 1"), ("accent2", "アクセント 2"), ("accent3", "アクセント 3"), ("accent4", "アクセント 4"), ("accent5", "アクセント 5"), ("accent6", "アクセント 6") };
    static readonly string[] Standard = { "C00000", "FF0000", "FFC000", "FFFF00", "92D050", "00B050", "00B0F0", "0070C0", "002060", "7030A0" };
    static readonly List<string> recent = Settings.Get("colors").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();

    static string Tint(Color c, int row)
    {
        ColorMath.ToHsl(c, out _, out _, out var l);
        int[] mod = l > .9 ? new[] { 95, 85, 75, 65, 50 } : l < .1 ? new[] { -50, -35, -25, -15, -5 } : new[] { -20, -40, -60, 75, 50 };
        int v = mod[row - 1];
        return v > 0 ? $"<a:lumMod val=\"{v}000\"/>" : $"<a:lumMod val=\"{(l < .1 ? 100 + v : -v)}000\"/><a:lumOff val=\"{(l < .1 ? -v : 100 + v)}000\"/>";
    }

    /// <summary>pick receives a colour element such as a:srgbClr, or null for "none".</summary>
    public static void Open(UIElement at, Editor e, Action<XElement> pick, string none = null, IEnumerable<(string Label, Action Run)> more = null, bool alpha = false)
    {
        if (Ai.Active && Ai.Str("color") is string want)
        {
            var h = want.Trim().TrimStart('#');
            if (h is "none" or "なし") { if (none == null) throw new AiError("invalid_args", "ここでは「なし」は選べません。"); pick(null); return; }
            if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, X.Inv, out _)) throw new AiError("invalid_args", "color は #RRGGBB で指定してください。");
            pick(new XElement(N.A + "srgbClr", new XAttribute("val", h.ToUpperInvariant())));
            return;
        }
        if (Ai.Active && !Ai.Has("item")) throw Ai.Missing(Ai.Field("color", "color", true, null, null, "#RRGGBB" + (none != null ? " または none" : "") + "。テーマの色や「その他」は item で選ぶ"));
        Popup pop = null;
        double op = 1;
        void Pick(XElement c)
        {
            pop.IsOpen = false;
            if (c != null && op < 1) c.Add(new XElement(N.A + "alpha", new XAttribute("val", (int)(op * 1e5))));
            Ui.Guard(() => pick(c));
        }
        UIElement Sw(Color c, string tip, Func<XElement> make, double m = 1)
        {
            var b = new Button { Style = Ui.Res<Style>("Flat"), Width = 18, Height = 18, Padding = new Thickness(0), Margin = new Thickness(m), ToolTip = tip, Content = new Border { Width = 16, Height = 16, Background = new SolidColorBrush(c), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2) } };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => Pick(make());
            return b;
        }
        XElement Rgb(string h) => new(N.A + "srgbClr", new XAttribute("val", h));
        var ctx = e.Ctx;
        var g = new UniformGrid { Columns = 10 };
        for (int r = 0; r < 6; r++)
            foreach (var t in Theme)
            {
                var baseC = ctx.Scheme(t.Id);
                var x = r == 0 ? new XElement(N.A + "schemeClr", new XAttribute("val", t.Id)) : Shp.Frag($"<a:schemeClr val=\"{t.Id}\">{Tint(baseC, r)}</a:schemeClr>");
                var c = r == 0 ? baseC : ctx.Clr(x);
                g.Children.Add(Sw(c, t.Label + (r == 0 ? "" : $" ({r})"), () => new XElement(x)));
            }
        var std = new UniformGrid { Columns = 10 };
        foreach (var h in Standard) std.Children.Add(Sw(ColorMath.Hex(h), "#" + h, () => Rgb(h)));
        var p = Ui.Col(Ui.Text("テーマの色", 11, Ui.Muted).Margin(2, 0, 0, 4), g, Ui.Text("標準の色", 11, Ui.Muted).Margin(2, 8, 0, 4), std);
        if (recent.Count > 0) { var rc = new UniformGrid { Columns = 10 }; foreach (var h in recent.Take(10)) rc.Children.Add(Sw(ColorMath.Hex(h), "#" + h, () => Rgb(h))); while (rc.Children.Count < 10) rc.Children.Add(new Border()); p.Children.Add(Ui.Text("最近使用した色", 11, Ui.Muted).Margin(2, 8, 0, 4)); p.Children.Add(rc); }
        Button Row(string icon, string label, Action a) { var b = Ui.Btn(Ui.Row(Ui.Icon(icon, 14), Ui.Text(label).Margin(8)), a); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Height = 28; return b; }
        p.Children.Add(new Border { Height = 1, Background = Ui.Line, Margin = new Thickness(0, 8, 0, 4) });
        if (none != null) p.Children.Add(Row("clear", none, () => Pick(null)));
        p.Children.Add(Row("color", "その他の色…", () => { pop.IsOpen = false; if (Custom(recent.FirstOrDefault() ?? "2B5FD9") is string h) { Remember(h); pick(Rgb(h)); } }));
        p.Children.Add(Row("pen", "スポイト", () => { pop.IsOpen = false; e.View.Picked = c => { var h = ColorMath.Hex(c); Remember(h); pick(Rgb(h)); }; var sel = e.Sel.ToList(); e.View.Tool = "pick"; if (sel.All(s => s.Parent != null)) e.Select(sel); }));
        foreach (var (l, a) in more ?? Enumerable.Empty<(string, Action)>()) p.Children.Add(Row("more", l, () => { pop.IsOpen = false; a(); }));
        if (alpha) p.Children.Add(Ui.Row(Ui.Text("透明度", 11, Ui.Muted).Margin(6, 0, 8), new NumBox(0, 0, 100, 5, "%", v => op = 1 - v / 100)));
        pop = Ui.Pop(at, p);
    }

    static void Remember(string h) { recent.Remove(h); recent.Insert(0, h); if (recent.Count > 10) recent.RemoveAt(10); Settings.Set("colors", string.Join(",", recent)); }

    /// <summary>Hue, saturation and lightness sliders with hex input.</summary>
    public static string Custom(string hex)
    {
        ColorMath.ToHsl(ColorMath.Hex(hex), out var h, out var s, out var l);
        var show = new Border { Height = 46, CornerRadius = new CornerRadius(4), BorderBrush = Ui.Line, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 10) };
        var text = new TextBox { Text = hex, Width = 90, Height = 26 };
        bool busy = false;
        // the scale of hue differs between colour models, so it is normalised here
        double hMax = 360; ColorMath.ToHsl(Colors.Blue, out var blue, out _, out _); if (blue <= 1) hMax = 1;
        Slider Sl(double v, double max, Action<double> set) { var x = new Slider { Minimum = 0, Maximum = max, Value = v, Width = 260 }; x.ValueChanged += (_, a) => { set(a.NewValue); if (!busy) Show(); }; return x; }
        Slider sh = null, ss = null, sl = null;
        void Show() { var c = ColorMath.FromHsl(h, s, l); show.Background = new SolidColorBrush(c); busy = true; text.Text = ColorMath.Hex(c); busy = false; }
        sh = Sl(h, hMax, v => h = v); ss = Sl(s, 1, v => s = v); sl = Sl(l, 1, v => l = v);
        text.TextChanged += (_, _) => { var t = text.Text.Trim().TrimStart('#'); if (busy || t.Length != 6 || !t.All(Uri.IsHexDigit)) return; busy = true; ColorMath.ToHsl(ColorMath.Hex(t), out var a, out var b, out var c); sh.Value = a; ss.Value = b; sl.Value = c; show.Background = new SolidColorBrush(ColorMath.Hex(t)); busy = false; };
        show.Background = new SolidColorBrush(ColorMath.Hex(hex));
        return Dialogs.Form("色の設定", Ui.Col(show, Ui.Field("色相", sh, 60), Ui.Field("鮮やかさ", ss, 60), Ui.Field("明るさ", sl, 60), Ui.Field("16 進数 #", text, 60)), width: 400) ? text.Text.Trim().TrimStart('#').ToUpperInvariant() is { Length: 6 } r && r.All(Uri.IsHexDigit) ? r : null : null;
    }

    /// <summary>Fill menu for shapes, backgrounds and text.</summary>
    public static void Fill(UIElement at, Editor e, Action<XElement> set, Action<byte[], string> picture = null, string none = "塗りつぶしなし")
    {
        var more = new List<(string, Action)> { ("グラデーション…", () => { if (Gradient(e) is XElement g) set(g); }), ("パターン…", () => { if (Pattern() is XElement g) set(g); }) };
        if (picture != null) more.Add(("図…", () => { if (Dialogs.OpenFile(Dialogs.ImageFilter) is string f) { var b = File.ReadAllBytes(f); var x = System.IO.Path.GetExtension(f).ToLowerInvariant(); if (x == ".svg") { b = SvgImport.ToPng(b); x = ".png"; } picture(b, x); } }));
        Open(at, e, c => set(c == null ? new XElement(N.A + "noFill") : new XElement(N.A + "solidFill", c)), none, more, true);
    }

    static XElement Pattern()
    {
        XElement res = null; Window w = null;
        string fg = "2B5FD9", bg = "FFFFFF";
        var p = new WrapPanel { Width = 330 };
        void Draw() { p.Children.Clear(); foreach (var k in Renderer.Patterns) p.Children.Add(Ui.Btn(new Border { Width = 32, Height = 24, Background = Renderer.PatternBrush(k, ColorMath.Hex(fg), ColorMath.Hex(bg)), BorderBrush = Ui.Line, BorderThickness = new Thickness(1) }, () => { res = Shp.Frag($"<a:pattFill prst=\"{k}\"><a:fgClr><a:srgbClr val=\"{fg}\"/></a:fgClr><a:bgClr><a:srgbClr val=\"{bg}\"/></a:bgClr></a:pattFill>"); w.Close(); }, k)); }
        Draw();
        w = Dialogs.Win("パターン", Ui.Col(Ui.Row(Ui.Btn("前景の色…", () => { if (Custom(fg) is string h) { fg = h; Draw(); } }, null, false), Ui.Btn("背景の色…", () => { if (Custom(bg) is string h) { bg = h; Draw(); } }, null, false).Margin(8)).Margin(0, 0, 0, 10), p).With(c => c.Margin = new Thickness(20)));
        Dialogs.Modal(w);
        return res;
    }

    static XElement Gradient(Editor e)
    {
        var acc = ColorMath.Hex(e.Ctx.Scheme("accent1"));
        var stops = new List<(double Pos, string Hex, double Alpha)> { (0, acc, 1), (1, ColorMath.Hex(ColorMath.Mix(ColorMath.Hex(acc), Colors.White, .7)), 1) };
        double angle = 90; string kind = "lin";
        var cur = e.Leaves().Select(s => Shp.SpPr(s).El(N.A + "gradFill")).FirstOrDefault(x => x != null);
        if (cur != null)
        {
            var l = cur.Element(N.A + "gsLst")?.Elements().Select(g => { var c = e.Ctx.ClrIn(g) ?? Colors.White; return (g.Num("pos") / 1e5, ColorMath.Hex(c), c.A / 255.0); }).OrderBy(x => x.Item1).ToList();
            if (l?.Count > 1) stops = l;
            if (cur.Element(N.A + "lin") is XElement q) angle = q.Num("ang") / 60000; else if (cur.Element(N.A + "path").Str("path") is string pk) kind = pk;
        }
        XElement Make() => Shp.Frag("<a:gradFill rotWithShape=\"1\"><a:gsLst>" + string.Concat(stops.OrderBy(s => s.Pos).Select(s => $"<a:gs pos=\"{(int)(s.Pos * 1e5)}\"><a:srgbClr val=\"{s.Hex}\">{(s.Alpha < 1 ? $"<a:alpha val=\"{(int)(s.Alpha * 1e5)}\"/>" : "")}</a:srgbClr></a:gs>")) + "</a:gsLst>" + (kind == "lin" ? $"<a:lin ang=\"{(long)(angle * 60000)}\" scaled=\"0\"/>" : $"<a:path path=\"{kind}\"><a:fillToRect l=\"50000\" t=\"50000\" r=\"50000\" b=\"50000\"/></a:path>") + "</a:gradFill>");
        var view = new Border { Height = 90, CornerRadius = new CornerRadius(4), BorderBrush = Ui.Line, BorderThickness = new Thickness(1) };
        var list = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        void Show() => view.Background = new Renderer(e.Deck, e.Part).Brush(Make(), 380, 90, null, e.Part);
        void Fill()
        {
            list.Children.Clear();
            for (int i = 0; i < stops.Count; i++)
            {
                int k = i;
                list.Children.Add(Ui.Row(Ui.Btn(new Border { Width = 40, Height = 20, Background = new SolidColorBrush(ColorMath.Hex(stops[i].Hex)), BorderBrush = Ui.Line, BorderThickness = new Thickness(1) }, () => { if (Custom(stops[k].Hex) is string h) { stops[k] = (stops[k].Pos, h, stops[k].Alpha); Fill(); } }, "色"),
                    Ui.Text("位置").Margin(8, 0, 4), new NumBox(stops[i].Pos * 100, 0, 100, 5, "%", v => { stops[k] = (v / 100, stops[k].Hex, stops[k].Alpha); Show(); }, 72), Ui.Text("透明度").Margin(8, 0, 4), new NumBox(100 - stops[i].Alpha * 100, 0, 100, 5, "%", v => { stops[k] = (stops[k].Pos, stops[k].Hex, 1 - v / 100); Show(); }, 72), Ui.IconBtn("delete", "削除", () => { if (stops.Count > 2) { stops.RemoveAt(k); Fill(); } }, 13)).Margin(0, 2, 0, 2));
            }
            Show();
        }
        Fill();
        var presets = new WrapPanel();
        foreach (var a in new[] { "accent1", "accent2", "accent3", "accent4", "accent5", "accent6" })
            foreach (var m in new[] { .75, -.35 })
            {
                var c = e.Ctx.Scheme(a); var d = ColorMath.Mix(c, m > 0 ? Colors.White : Colors.Black, Math.Abs(m));
                presets.Children.Add(Ui.Btn(new Border { Width = 24, Height = 20, Background = new LinearGradientBrush(c, d, 90) }, () => { stops = new() { (0, ColorMath.Hex(c), 1), (1, ColorMath.Hex(d), 1) }; Fill(); }, a));
            }
        var body = Ui.Col(view, presets.Margin(0, 8), list, Ui.Btn("分岐点を追加", () => { stops.Add((.5, stops[0].Hex, 1)); Fill(); }, null, false).Margin(0, 6).With(b => b.HorizontalAlignment = HorizontalAlignment.Left),
            Ui.Field("種類", Ui.Combo(new[] { ("lin", "線形"), ("circle", "放射"), ("rect", "四角"), ("shape", "パス") }, kind, v => { kind = v; Show(); })), Ui.Field("角度", new NumBox(angle, 0, 359.9, 15, "°", v => { angle = v; Show(); })));
        return Dialogs.Form("グラデーション", body, width: 440) ? Make() : null;
    }
}
