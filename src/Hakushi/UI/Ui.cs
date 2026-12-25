using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Path = System.Windows.Shapes.Path;

namespace Hakushi;

/// <summary>Small building blocks for a code-only user interface.</summary>
static class Ui
{
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly FontFamily Font = new("Yu Gothic UI, Segoe UI");

    public static T Res<T>(string key) => (T)Application.Current.FindResource(key);
    public static Brush Ink => Res<Brush>("Ink");
    public static Brush Muted => Res<Brush>("Muted");
    public static Brush Line => Res<Brush>("Line");
    public static Brush Accent => Res<Brush>("Accent");
    public static Brush Desk => Res<Brush>("Desk");

    // line icons on a 16 x 16 grid for things the icon font does not offer; a leading '*' fills the shape
    static readonly Dictionary<string, string> paths = new()
    {
        ["slide"] = "M1.5,3.5 H14.5 V12.5 H1.5Z",
        ["slide+"] = "M1.5,3.5 H14.5 V8 M8,12.5 H1.5 V3.5 M12,9.5 V15 M9.2,12.2 H14.8",
        ["layout"] = "M1.5,3.5 H14.5 V12.5 H1.5Z M3.5,5.7 H12.5 M3.5,8 H7.3 V10.8 H3.5Z M8.8,8 H12.5 V10.8 H8.8Z",
        ["reset"] = "M3,8 A5,5 0 1 1 5,12 M3,4.5 V8 H6.5",
        ["section"] = "M2,3 H14 M2,6 H14 V9 H2Z M2,12 H14",
        ["table"] = "M1.5,2.5 H14.5 V13.5 H1.5Z M1.5,6 H14.5 M1.5,9.7 H14.5 M6,2.5 V13.5 M10.2,2.5 V13.5",
        ["chart"] = "M2,2 V14 H14.5 M4.5,14 V9 H7 V14 M8,14 V5 H10.5 V14 M11.5,14 V7.5 H13.8 V14",
        ["diagram"] = "M5.5,2 H10.5 V5.5 H5.5Z M1.5,10.5 H6 V14 H1.5Z M10,10.5 H14.5 V14 H10Z M8,5.5 V8 M3.7,10.5 V8 H12.3 V10.5",
        ["shapes"] = "M1.5,6.5 H8.5 V13.5 H1.5Z M14.5,5.5 A4,4 0 1 1 6.5,5.5 A4,4 0 1 1 14.5,5.5Z",
        ["textbox"] = "M1.5,2.5 H14.5 V13.5 H1.5Z M5,5.5 H11 M8,5.5 V11",
        ["textboxv"] = "M2.5,1.5 H13.5 V14.5 H2.5Z M9.5,4 V12 M6.5,4 V9",
        ["wordart"] = "M2.5,13.5 L8,2 13.5,13.5 M4.5,9.5 H11.5",
        ["equation"] = "M13,3.5 V2.5 H3.5 L8.5,8 3.5,13.5 H13 V12.5",
        ["symbol"] = "M5,13.5 H2 V12.5 H4 C0,8 3,2.5 8,2.5 C13,2.5 16,8 12,12.5 H14 V13.5 H11",
        ["header"] = "M2.5,1.5 H13.5 V14.5 H2.5Z M2.5,4.5 H13.5 M2.5,11.5 H13.5",
        ["number"] = "M2.5,1.5 H13.5 V14.5 H2.5Z M8.6,12.5 H11.5 M11,9 V12.5",
        ["zoom"] = "M1.5,3.5 H10 V9 H1.5Z M7,7 H14.5 V12.5 H7Z",
        ["group"] = "M2,2 H9 V9 H2Z M7,7 H14 V14 H7Z",
        ["ungroup"] = "M1.5,1.5 H7.5 V7.5 H1.5Z M9,9 H14.5 V14.5 H9Z",
        ["alignL"] = "M2,1.5 V14.5 M4,4 H13 V7 H4Z M4,9 H9 V12 H4Z",
        ["alignC"] = "M8,1.5 V14.5 M3,4 H13 V7 H3Z M5,9 H11 V12 H5Z",
        ["alignR"] = "M14,1.5 V14.5 M3,4 H12 V7 H3Z M7,9 H12 V12 H7Z",
        ["alignT"] = "M1.5,2 H14.5 M4,4 V13 H7 V4Z M9,4 V9 H12 V4Z",
        ["alignM"] = "M1.5,8 H14.5 M4,3 V13 H7 V3Z M9,5 V11 H12 V5Z",
        ["alignB"] = "M1.5,14 H14.5 M4,3 V12 H7 V3Z M9,7 V12 H12 V7Z",
        ["distH"] = "M1.5,2 V14 M14.5,2 V14 M5.5,4.5 H10.5 V11.5 H5.5Z",
        ["distV"] = "M2,1.5 H14 M2,14.5 H14 M4.5,5.5 H11.5 V10.5 H4.5Z",
        ["front"] = "*M2,2 H10 V10 H2Z M11.5,6 H14 V14 H6 V11.5",
        ["back"] = "M2,2 H10 V6 M6,10 H2 V2 M6,6 H14 V14 H6Z",
        ["rotate"] = "M12.5,5 A5.5,5.5 0 1 0 13.5,9 M13,1.8 V5.2 H9.6",
        ["flipH"] = "M8,1.5 V14.5 M6,4 V12 H1.5Z M10,4 V12 H14.5Z",
        ["flipV"] = "M1.5,8 H14.5 M4,6 H12 V1.5Z M4,10 H12 V14.5Z",
        ["just"] = "M2,3.5 H14 M2,6.5 H14 M2,9.5 H14 M2,12.5 H14",
        ["dist"] = "M2,3.5 H14 M2,12.5 H14 M4.5,8 H11.5 M6.5,6 L4.5,8 6.5,10 M9.5,6 L11.5,8 9.5,10",
        ["indent+"] = "M2,3 H14 M7.5,6.3 H14 M7.5,9.7 H14 M2,13 H14 M2,5.8 L4.8,8 2,10.2",
        ["indent-"] = "M2,3 H14 M7.5,6.3 H14 M7.5,9.7 H14 M2,13 H14 M4.8,5.8 L2,8 4.8,10.2",
        ["spacing"] = "M7,3 H14 M7,8 H14 M7,13 H14 M3,2 V14 M1,4 L3,2 5,4 M1,12 L3,14 5,12",
        ["columns"] = "M2,3 H7 M2,6 H7 M2,9 H7 M2,12 H7 M9,3 H14 M9,6 H14 M9,9 H14 M9,12 H14",
        ["textdir"] = "M3,2 V14 M6.5,2 V10 M11.5,13.5 V3 M9.5,11 L11.5,13.5 13.5,11",
        ["vtop"] = "M2,2 H14 M8,14 V5 M5.5,7.5 L8,5 10.5,7.5",
        ["vmid"] = "M2,8 H14 M8,1 V6 M6,4 L8,6 10,4 M8,15 V10 M6,12 L8,10 10,12",
        ["vbot"] = "M2,14 H14 M8,2 V11 M5.5,8.5 L8,11 10.5,8.5",
        ["numbers"] = "M6,3.5 H14 M6,8 H14 M6,12.5 H14 M2,2 H3 V5 M2,7 H3.8 L2,9.5 H3.8 M2,11 H3.8 V14 H2",
        ["bullets"] = "M6,3.5 H14 M6,8 H14 M6,12.5 H14 M2,3.5 H3.4 M2,8 H3.4 M2,12.5 H3.4",
        ["sup"] = "M2,5 L9,13 M9,5 L2,13 M11.5,3 H14 M12.8,1.5 V6",
        ["strike"] = "M1.5,8 H14.5 M11.5,4.5 C10,2 5,2 5,5 C5,8 12,8 12,11 C12,14 6,14 4.5,11.5",
        ["fill"] = "M3,8 L8,3 13,8 8,13Z M14,10.5 C15,12.5 14.8,13.5 14,13.5 C13.2,13.5 13,12.5 14,10.5 M8,3 L6,1",
        ["outline"] = "M2,11 L10.5,2.5 13.5,5.5 5,14 H2Z",
        ["effects"] = "M3,3 H11 V11 H3Z M5,13 H13 V5",
        ["merge"] = "M1.5,4.5 H9 V12 H1.5Z M11,4 A3.8,3.8 0 1 1 10.9,4",
        ["points"] = "M3,13 C3,6 8,3 13,3 M1.5,11.5 H4.5 V14.5 H1.5Z M11.5,1.5 H14.5 V4.5 H11.5Z",
        ["change"] = "M1.5,7.5 H7 V13.5 H1.5Z M9,3 H13 M11.5,1.5 L13,3 11.5,4.5 M11,8 A3,3 0 1 1 10.9,8",
        ["bg"] = "M1.5,3.5 H14.5 V12.5 H1.5Z M1.5,9 L5,5.5 11,12.5 M9,10 L11.5,7.5 14.5,10.5",
        ["size"] = "M1.5,4.5 H14.5 V11.5 H1.5Z M4,8 H12 M5.5,6.5 L4,8 5.5,9.5 M10.5,6.5 L12,8 10.5,9.5",
        ["theme"] = "M1.5,3 H14.5 V13 H1.5Z M4,10 H5.5 M7,10 H8.5 M10,10 H11.5 M4,6 H10",
        ["wand"] = "M2,14 L10,6 M11,2 V5 M9.5,3.5 H12.5 M14,7 V9 M13,8 H15 M6,2 V4 M5,3 H7",
        ["star"] = "M8,1.5 L10,6 14.7,6.4 11.1,9.5 12.2,14.2 8,11.7 3.8,14.2 4.9,9.5 1.3,6.4 6,6Z",
        ["starexit"] = "M8,1.5 L10,6 14.7,6.4 11.1,9.5 12.2,14.2 8,11.7 3.8,14.2 4.9,9.5 1.3,6.4 6,6Z M1,15 L15,1",
        ["path"] = "M2,13 C2,5 14,11 14,3 M11.5,4.5 L14,2.5 15,5.5",
        ["painter"] = "M2,12 L9,5 M8,2 H13 V7 M5,15 C3,15 1.5,14 1.5,12 L4,10 6,12Z",
        ["list"] = "M2,3 H14 M2,8 H14 M2,13 H14",
        ["timer"] = "M8,4 A5.2,5.2 0 1 1 7.9,4 M8,6.5 V9.3 L10,10.5 M6.5,1.5 H9.5",
        ["master"] = "M1.5,2.5 H14.5 V8.5 H1.5Z M2,11 H6 V14 H2Z M9.5,11 H14 V14 H9.5Z",
        ["notes"] = "M2.5,1.5 H13.5 V14.5 H2.5Z M4.5,3.5 H11.5 V7.5 H4.5Z M4.5,10 H11.5 M4.5,12 H9.5",
        ["sorter"] = "M1.5,2.5 H7 V7 H1.5Z M9,2.5 H14.5 V7 H9Z M1.5,9 H7 V13.5 H1.5Z M9,9 H14.5 V13.5 H9Z",
        ["outlineview"] = "M2,3 H4 M6,3 H14 M4,7 H6 M8,7 H14 M4,11 H6 M8,11 H14",
        ["reading"] = "M2,3 C5,2 7,3 8,4 C9,3 11,2 14,3 V13 C11,12 9,13 8,14 C7,13 5,12 2,13Z M8,4 V14",
        ["normal"] = "M1.5,2.5 H14.5 V13.5 H1.5Z M5,2.5 V13.5 M5,10.5 H14.5",
        ["guides"] = "M8,1 V15 M1,8 H15",
        ["grid"] = "M2,2 H14 V14 H2Z M6,2 V14 M10,2 V14 M2,6 H14 M2,10 H14",
        ["ruler"] = "M1,5 H15 V11 H1Z M4,5 V7.5 M7,5 V8.5 M10,5 V7.5 M13,5 V8.5",
        ["rowA"] = "M2,8.5 H14 V14 H2Z M8,1 V6 M5.5,3.5 H10.5",
        ["rowB"] = "M2,2 H14 V7.5 H2Z M8,10 V15 M5.5,12.5 H10.5",
        ["colL"] = "M8.5,2 V14 H14 V2Z M1,8 H6 M3.5,5.5 V10.5",
        ["colR"] = "M2,2 V14 H7.5 V2Z M10,8 H15 M12.5,5.5 V10.5",
        ["cells"] = "M1.5,4 H14.5 V12 H1.5Z M4,8 H7 M9,8 H12",
        ["split"] = "M1.5,4 H14.5 V12 H1.5Z M8,4 V12",
        ["border"] = "M2,2 H14 V14 H2Z",
        ["shade"] = "*M2,2 H14 V14 H2Z",
        ["curve"] = "M2,13 C4,2 12,14 14,3",
        ["poly"] = "M2,13 L5,3 10,8 14,4",
        ["scribble"] = "M2,8 C4,2 6,14 8,8 C10,2 12,13 14,6",
        ["lasso"] = "M8,2.5 C13,2.5 15,5 14,7.5 C13,10.5 4,11 2.5,8 C1,5 4,2.5 8,2.5 M5,10 C4,12 6,13 5,15",
        ["morph"] = "M1.5,4 H6.5 V9 H1.5Z M14.5,10 A3,3 0 1 1 8.5,10 A3,3 0 1 1 14.5,10Z",
        ["pdf"] = "M3,1.5 H10 L13,4.5 V14.5 H3Z M10,1.5 V4.5 H13 M5.5,12 V7.5 H7.5 A1.4,1.4 0 1 1 7.5,10.3 H5.5",
        ["arrange"] = "M1.5,1.5 H8 V8 H1.5Z M8,5 H11 V11 H5 V8 M11,8 H14.5 V14.5 H8 V11",
        ["select"] = "M3,2 L12,8.5 8,9.3 10,13.8 8.2,14.5 6.3,10 3,12.7Z",
        ["crop"] = "M4,1 V12 H15 M1,4 H12 V15",
    };

    static readonly Dictionary<string, int> glyphs = new()
    {
        ["cut"] = 0xE8C6,
        ["copy"] = 0xE8C8,
        ["paste"] = 0xE77F,
        ["save"] = 0xE74E,
        ["undo"] = 0xE7A7,
        ["redo"] = 0xE7A6,
        ["open"] = 0xE8E5,
        ["new"] = 0xE8A5,
        ["add"] = 0xE710,
        ["print"] = 0xE749,
        ["delete"] = 0xE74D,
        ["search"] = 0xE721,
        ["replace"] = 0xE8AB,
        ["bold"] = 0xE8DD,
        ["italic"] = 0xE8DB,
        ["underline"] = 0xE8DC,
        ["font"] = 0xE8D2,
        ["fontcolor"] = 0xE8D3,
        ["font+"] = 0xE8E8,
        ["font-"] = 0xE8E7,
        ["left"] = 0xE8E4,
        ["center"] = 0xE8E3,
        ["right"] = 0xE8E2,
        ["highlight"] = 0xE7E6,
        ["picture"] = 0xE8B9,
        ["camera"] = 0xE722,
        ["video"] = 0xE714,
        ["audio"] = 0xE8D6,
        ["mic"] = 0xE720,
        ["link"] = 0xE71B,
        ["comment"] = 0xE90A,
        ["play"] = 0xE768,
        ["pause"] = 0xE769,
        ["stop"] = 0xE71A,
        ["next"] = 0xE893,
        ["prev"] = 0xE892,
        ["settings"] = 0xE713,
        ["more"] = 0xE712,
        ["up"] = 0xE74A,
        ["down"] = 0xE74B,
        ["check"] = 0xE73E,
        ["close"] = 0xE711,
        ["min"] = 0xE921,
        ["max"] = 0xE922,
        ["restore"] = 0xE923,
        ["tools"] = 0xE90F,
        ["show"] = 0xE786,
        ["edit"] = 0xE70F,
        ["color"] = 0xE790,
        ["eraser"] = 0xE75C,
        ["pen"] = 0xE76D,
        ["lock"] = 0xE72E,
        ["hide"] = 0xED1A,
        ["eye"] = 0xE7B3,
        ["emoji"] = 0xE76E,
        ["info"] = 0xE946,
        ["help"] = 0xE897,
        ["share"] = 0xE72D,
        ["calendar"] = 0xE787,
        ["fit"] = 0xE9A6,
        ["record"] = 0xE7C8,
        ["chevron"] = 0xE70D,
        ["clear"] = 0xE894,
        ["case"] = 0xE8D2,
        ["back"] = 0xE72B,
        ["full"] = 0xE740,
        ["monitor"] = 0xE7F4,
        ["accessibility"] = 0xE776,
        ["spell"] = 0xF87B,
        ["pin"] = 0xE718,
        ["export"] = 0xEDE1,
    };

    public static UIElement Icon(string name, double size = 16, Brush color = null)
    {
        if (name == null) return null;
        if (!paths.TryGetValue(name, out var d) && glyphs.TryGetValue(name, out var g))
            return new TextBlock { Text = char.ConvertFromUtf32(g), FontFamily = IconFont, FontSize = size, Foreground = color ?? Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        bool fill = d?.StartsWith("*", StringComparison.Ordinal) == true;
        var b = color ?? Ink;
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 16, Height = 16, Children = { new Path { Data = Geometry.Parse((d ?? "M2,2 H14 V14 H2Z").TrimStart('*')), Stroke = b, StrokeThickness = 1.1, Fill = fill ? new SolidColorBrush(Color.FromArgb(60, 0x4F, 0x5B, 0xD5)) : null, StrokeLineJoin = PenLineJoin.Round } } } };
    }

    public static TextBlock Text(string s, double size = 12, Brush b = null, bool bold = false) => new() { Text = s, FontSize = size, Foreground = b ?? Ink, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

    public static T With<T>(this T e, Action<T> a) { a(e); return e; }
    /// <summary>Gives a control the name used by screen readers and by AI arguments.</summary>
    public static T Named<T>(this T e, string name) where T : UIElement { System.Windows.Automation.AutomationProperties.SetName(e, name); return e; }
    public static T Margin<T>(this T e, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }

    public static StackPanel Row(params UIElement[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal }; foreach (var x in c) if (x != null) p.Children.Add(x); return p; }
    public static StackPanel Col(params UIElement[] c) { var p = new StackPanel(); foreach (var x in c) if (x != null) p.Children.Add(x); return p; }

    public static Button Btn(object content, Action click, string tip = null, bool flat = true)
    {
        var b = new Button { Content = content, ToolTip = tip };
        if (flat) b.Style = Res<Style>("Flat");
        if (tip != null) System.Windows.Automation.AutomationProperties.SetName(b, tip.Split('\n')[0]);
        b.Click += (_, _) => Guard(click);
        return b;
    }

    /// <summary>Runs a command and reports problems instead of ending the program.</summary>
    public static void Guard(Action a)
    {
        try { a(); }
        catch (Exception ex) when (!Ai.Active && ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or System.Runtime.InteropServices.ExternalException or InvalidOperationException or ArgumentException or FormatException or System.Xml.XmlException)
        {
            Log.Write(ex);
            Dialogs.Message("実行できませんでした", ex.Message);
        }
    }

    public static Button IconBtn(string icon, string tip, Action click, double size = 16) => Btn(Icon(icon, size), click, tip).With(b => { b.Width = b.Height = size + 12; b.Padding = new Thickness(0); });

    public static Popup Pop(UIElement target, UIElement content, PlacementMode mode = PlacementMode.Bottom)
    {
        var p = new Popup { PlacementTarget = target, Placement = mode, StaysOpen = false, AllowsTransparency = true, Child = new Border { Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0xDA, 0xDD, 0xE2)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(8), Child = content } };
        TextElementFont(p.Child as Border);
        L.Apply(p.Child);
        if (Ai.Active) { Ai.Pop(content); return p; }
        p.IsOpen = true;
        return p;
    }

    static void TextElementFont(Border b) { System.Windows.Documents.TextElement.SetFontFamily(b, Font); System.Windows.Documents.TextElement.SetFontSize(b, 12); b.UseLayoutRounding = true; }

    public static ContextMenu Menu(params object[] items)
    {
        var m = new ContextMenu { FontFamily = Font, FontSize = 12, UseLayoutRounding = true };
        foreach (var i in items) if (i != null) m.Items.Add(i);
        return m;
    }

    public static MenuItem Item(string header, Action click, string icon = null, string keys = null, bool enabled = true, bool? check = null)
    {
        var i = new MenuItem { Header = new TextBlock { Text = header }, InputGestureText = keys ?? "", IsEnabled = enabled, Icon = icon == null || check == true ? null : Icon(icon, 14), IsChecked = check == true };
        if (click != null) i.Click += (_, e) => { e.Handled = true; Guard(click); };
        return i;
    }

    public static MenuItem Sub(string header, IEnumerable<object> items, string icon = null) { var m = Item(header, null, icon); foreach (var i in items) if (i != null) m.Items.Add(i); return m; }

    public static void Open(this ContextMenu m, UIElement at, PlacementMode mode = PlacementMode.Bottom) { if (Ai.Active) { Ai.Menu(m); return; } m.PlacementTarget = at; m.Placement = mode; m.IsOpen = true; }

    public static ComboBox Combo(IEnumerable<string> items, string value, Action<string> changed, double width = 150)
    {
        var c = new ComboBox { Width = width, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var i in items) c.Items.Add(i);
        c.SelectedItem = value;
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is string s && !Equals(c.Tag, true)) Guard(() => changed(s)); };
        return c;
    }

    public static ComboBox Combo((string Id, string Label)[] items, string id, Action<string> changed, double width = 150) => Combo(items.Select(i => i.Label), items.FirstOrDefault(i => i.Id == id).Label, l => changed(items.First(i => i.Label == l).Id), width);

    public static CheckBox Check(string label, bool v, Action<bool> changed)
    {
        var c = new Tick { Content = label, IsChecked = v, Margin = new Thickness(0, 4, 0, 4) };
        c.Done = () => Guard(() => changed(c.IsChecked == true));
        return c;
    }

    public static FrameworkElement Field(string label, UIElement e, double w = 96)
    {
        var d = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        var t = Text(label, 12, Muted); t.Width = w; t.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(t, Dock.Left);
        d.Children.Add(t); d.Children.Add(e);
        return d;
    }

    public static UIElement Head(string s) => Text(s, 12, Ink, true).Margin(0, 12, 0, 5);
}

/// <summary>Number field with arrow buttons. Commits on Enter, focus loss, wheel and arrows.</summary>
sealed class NumBox : Grid
{
    readonly TextBox box = new() { VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(4, 0, 14, 0) };
    readonly double min, max, step;
    readonly string unit, format;
    readonly Action<double> changed;
    double value;
    string shown;

    public NumBox(double v, double min, double max, double step, string unit, Action<double> changed, double width = 84, string format = "0.##")
    {
        this.min = min; this.max = max; this.step = step; this.unit = unit; this.changed = changed; this.format = format;
        Width = width; Height = 26; HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(box);
        var up = new RepeatButton { Content = new Path { Data = Geometry.Parse("M0,3 L3,0 6,3"), Stroke = Ui.Muted }, Style = Ui.Res<Style>("Flat"), Padding = new Thickness(3, 0, 3, 0), Height = 12 };
        var dn = new RepeatButton { Content = new Path { Data = Geometry.Parse("M0,0 L3,3 6,0"), Stroke = Ui.Muted }, Style = Ui.Res<Style>("Flat"), Padding = new Thickness(3, 0, 3, 0), Height = 12 };
        up.Click += (_, _) => Step(1); dn.Click += (_, _) => Step(-1);
        Children.Add(new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 1, 0), Children = { up, dn } });
        box.LostKeyboardFocus += (_, _) => Take();
        box.GotKeyboardFocus += (_, _) => box.SelectAll();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Take(); box.SelectAll(); e.Handled = true; }
            else if (e.Key == Key.Up) { Step(1); e.Handled = true; }
            else if (e.Key == Key.Down) { Step(-1); e.Handled = true; }
        };
        Value = v;
    }

    public double Value
    {
        get => value;
        set { this.value = value; box.Text = shown = double.IsNaN(value) ? "" : value.ToString(format, X.Inv) + (unit.Length > 0 ? " " + unit : ""); }
    }

    public double Min => min;
    public double Max => max;
    /// <summary>Sets the value as if typed (for AI).</summary>
    internal void Put(double v) => Set(v);

    void Step(int d) => Set((double.IsNaN(value) ? 0 : Math.Round(value / step) * step) + d * step);

    void Set(double v)
    {
        v = Math.Max(min, Math.Min(max, Math.Round(v, 4)));
        if (v == value) { Value = v; return; }
        Value = v;
        Ui.Guard(() => changed(v));
    }

    void Take()
    {
        if (box.Text == shown) return;
        var m = System.Text.RegularExpressions.Regex.Match(box.Text.Normalize(NormalizationForm.FormKC), @"[-+]?\d*\.?\d+");
        if (m.Success && double.TryParse(m.Value, NumberStyles.Float, X.Inv, out var v)) Set(v); else Value = value;
    }
}

/// <summary>Shows a drawing scaled to a width without turning it into a bitmap first.</summary>
sealed class Host : FrameworkElement
{
    readonly ContainerVisual c = new();
    public Host(Visual v, Size size, double width) { double k = width / size.Width; c.Transform = new ScaleTransform(k, k); c.Children.Add(v); Width = width; Height = size.Height * k; ClipToBounds = true; IsHitTestVisible = false; AddVisualChild(c); }
    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => c;
}

/// <summary>A button that shows a state. It runs for a click and for screen readers alike and never toggles by itself.</summary>
sealed class Flag : ToggleButton { public Action Run; protected override void OnToggle() => Run?.Invoke(); }

/// <summary>A check box that reports every way of toggling it.</summary>
sealed class Tick : CheckBox { public Action Done; public Tick() => SetResourceReference(StyleProperty, typeof(CheckBox)); protected override void OnToggle() { base.OnToggle(); Done?.Invoke(); } }

static class Log
{
    public static string Folder = App.DataFolder();

    public static void Write(Exception ex)
    {
        try { Directory.CreateDirectory(Folder); File.AppendAllText(System.IO.Path.Combine(Folder, "error.log"), DateTime.Now.ToString("s", X.Inv) + " " + ex + Environment.NewLine); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
