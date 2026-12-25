using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Hakushi;

/// <summary>A failure returned to the AI caller. Code is missing_args, invalid_args, not_supported, not_found or failed.</summary>
sealed class AiError : Exception
{
    public readonly string Code;
    public readonly List<Dictionary<string, object>> Need;
    public AiError(string code, string message, IEnumerable<Dictionary<string, object>> need = null) : base(message) { Code = code; Need = need?.ToList(); }
}

/// <summary>
/// Running commands for AI (かる AI 操作・プロトコル 1). While <see cref="Active"/>, no dialog, message, menu, popup or file
/// chooser is shown: forms are filled from the arguments by the names of their fields, menus and popups pick the item
/// named by "item", file choosers take "path", and missing values come back as missing_args with what is needed.
/// </summary>
static class Ai
{
    public static Dictionary<string, object> Args;
    public static List<string> Messages = new();
    /// <summary>Clicks chosen in menus and popups, run after the command returns (their handlers may expect the popup to exist).</summary>
    public static List<Action> After = new();
    static int itemAt;
    public static bool Active => Args != null;
    public static readonly JavaScriptSerializer Json = new() { MaxJsonLength = int.MaxValue, RecursionLimit = 64 };

    public static void Begin(IDictionary<string, object> a) { Args = a == null ? new() : new Dictionary<string, object>(a); Messages = new(); After = new(); itemAt = 0; }
    public static void End() { Args = null; After = new(); }

    /// <summary>Runs a with arguments in AI mode, then the clicks it chose. Nested calls share the outer arguments.</summary>
    public static void Run(IDictionary<string, object> args, Action a, Action then = null)
    {
        bool outer = !Active;
        if (outer) Begin(args);
        try
        {
            a();
            for (int i = 0; i < After.Count && i < 64; i++) After[i]();
            then?.Invoke();
        }
        finally { if (outer) End(); }
    }

    // ---- reading arguments ------------------------------------------------------------------------------------------

    public static object Get(IDictionary<string, object> a, string name) => a != null && a.TryGetValue(name, out var v) ? v : null;
    public static bool Has(string k) => Args != null && Args.ContainsKey(k);
    public static object Get(string k) => Get(Args, k);
    public static string Str(string k) => Str(Args, k);

    public static bool Bool(IDictionary<string, object> a, string name, bool def = false) => Get(a, name) switch
    {
        bool b => b,
        string s => s is "1" or "true" or "on" or "はい" or "yes",
        null => def,
        object o => Convert.ToDouble(o, X.Inv) != 0,
    };

    public static double Num(IDictionary<string, object> a, string name, double def = double.NaN)
    {
        var v = Get(a, name);
        if (v == null) { if (double.IsNaN(def)) throw Missing(Field(name, "number", true)); return def; }
        if (v is string s) return double.TryParse(s.Normalize(NormalizationForm.FormKC).Trim(), NumberStyles.Float, X.Inv, out var d) ? d : throw new AiError("invalid_args", $"{name} は数値で指定してください。");
        return Convert.ToDouble(v, X.Inv);
    }

    public static string Str(IDictionary<string, object> a, string name, string def = null) => Get(a, name) is object v ? Convert.ToString(v, X.Inv) : def;

    // ---- describing what is needed ------------------------------------------------------------------------------------

    public static Dictionary<string, object> Field(string name, string type, bool required, object def = null, IEnumerable<string> choices = null, string message = null)
    {
        var d = new Dictionary<string, object> { ["name"] = name, ["type"] = type, ["required"] = required };
        if (def != null && !(def is string s && s.Length == 0) && !(def is double x && double.IsNaN(x))) d["default"] = def;
        if (choices != null) d["choices"] = choices.Take(300).ToArray();
        if (message != null) d["message"] = message;
        return d;
    }

    public static AiError Missing(params Dictionary<string, object>[] need) => new("missing_args", "値が足りません: " + string.Join(L.Ja ? "、" : ", ", need.Select(n => n["name"])), need);
    public static AiError Missing(string where, IEnumerable<Dictionary<string, object>> need) { var l = need.ToList(); return new("missing_args", $"{where}: 値が足りません ({string.Join(L.Ja ? "、" : ", ", l.Select(n => n["name"]))})", l); }

    /// <summary>Stops an AI run of something that only a person at the screen can do.</summary>
    public static void Refuse(string why) { if (Active) throw new AiError("not_supported", why); }

    /// <summary>Finds a name in a list: exact → ignoring width, case, spaces and "…" → only the last part of "a/b" → unique prefix → number (from 1).</summary>
    public static int Choose(string v, IList<string> names)
    {
        if (v == null) return -1;
        for (int i = 0; i < names.Count; i++) if (names[i] == v) return i;
        static string N(string s) => Registry.Norm((s ?? "").Replace("...", ""));
        var q = N(v);
        for (int i = 0; i < names.Count; i++) if (N(names[i]) == q) return i;
        var tail = Enumerable.Range(0, names.Count).Where(i => names[i].Contains('/') && N(names[i].Substring(names[i].LastIndexOf('/') + 1)) == q).ToList();
        if (tail.Count == 1) return tail[0];
        var pre = Enumerable.Range(0, names.Count).Where(i => q.Length > 0 && N(names[i]).StartsWith(q, StringComparison.Ordinal)).ToList();
        if (pre.Count == 1) return pre[0];
        var has = Enumerable.Range(0, names.Count).Where(i => q.Length > 1 && N(names[i]).Contains(q)).ToList();
        if (has.Count == 1) return has[0];
        return int.TryParse(v, out int k) && k >= 1 && k <= names.Count ? k - 1 : -1;
    }

    /// <summary>The next value of "item": a string, or the next element when it is an array (one per menu or popup in order).</summary>
    static string NextItem()
    {
        var v = Get("item") ?? Get("choice");
        if (v is string s) return itemAt++ == 0 ? s : null;
        if (v is System.Collections.IEnumerable e and not string) { var l = e.Cast<object>().ToList(); return itemAt < l.Count ? Convert.ToString(l[itemAt++], X.Inv) : null; }
        return v == null ? null : itemAt++ == 0 ? Convert.ToString(v, X.Inv) : null;
    }

    // ---- menus and popups ------------------------------------------------------------------------------------------

    /// <summary>The items of a menu that can be clicked, flattened to "parent/child" names.</summary>
    public static List<(string Name, MenuItem Item)> MenuChoices(IEnumerable<object> items, string pre = "")
    {
        var l = new List<(string, MenuItem)>();
        foreach (var o in items)
        {
            if (o is not MenuItem m || !m.IsEnabled || m.Visibility != Visibility.Visible) continue;
            var h = HeaderText(m.Header);
            if (m.Items.Count > 0) { l.AddRange(MenuChoices(m.Items.Cast<object>(), pre + h + "/")); continue; }
            l.Add((pre + h, m));
        }
        return l;
    }

    static string HeaderText(object h) => h switch { string s => s.Replace("_", ""), TextBlock t => t.Text, FrameworkElement f => TextOf(f), _ => Convert.ToString(h, X.Inv) ?? "" };

    /// <summary>A menu opened while running for AI: the item named by "item" is clicked after the command returns.</summary>
    public static void Menu(ContextMenu m)
    {
        var l = MenuChoices(m.Items.Cast<object>());
        var names = l.Select(x => x.Name).ToList();
        var v = NextItem();
        if (v == null) throw Missing(Field("item", "choice", true, null, names, "メニューの項目"));
        int i = Choose(v, names);
        if (i < 0) throw new AiError("invalid_args", $"メニューに「{v}」がありません。", new[] { Field("item", "choice", true, null, names) });
        var mi = l[i].Item;
        After.Add(() => mi.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, mi)));
    }

    /// <summary>A popup opened while running for AI: fields are filled from the arguments, and the button named by "item" is clicked.</summary>
    public static void Pop(UIElement content)
    {
        var fields = Fields(content);
        bool filled = Fill(fields);
        var buttons = Buttons(content);
        var names = buttons.Select(b => b.Name).ToList();
        var v = NextItem();
        if (v == null)
        {
            if (filled) return;
            var need = new List<Dictionary<string, object>>();
            if (names.Count > 0) need.Add(Field("item", "choice", true, null, names, "選ぶ項目"));
            need.AddRange(fields.Select(f => f.Describe()));
            if (need.Count == 0) throw new AiError("not_supported", "この操作は画面でしか選べません。");
            throw Missing("選択肢", need);
        }
        int i = Choose(v, names);
        if (i < 0) throw new AiError("invalid_args", $"「{v}」が見つかりません。", new[] { Field("item", "choice", true, null, names) });
        var b = buttons[i].Button;
        After.Add(() => Click(b));
    }

    /// <summary>Clicks a button the way a person would (toggle buttons toggle; handlers run now).</summary>
    public static void Click(ButtonBase b) => typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(b, null);

    // ---- dialogs ---------------------------------------------------------------------------------------------------

    /// <summary>Form with OK and cancel: true for OK. Missing values: all fields come back as need.</summary>
    public static bool Form(string title, UIElement content, Func<bool> check)
    {
        if (Bool(Args, "cancel")) return false;
        var fields = Fields(content);
        bool filled = Fill(fields);
        Press(content);
        if (fields.Count > 0 && !filled && !Bool(Args, "ok") && !Has("press"))
            throw Missing(title, fields.Select(f => f.Describe()).Concat(new[] { Field("ok", "bool", false, false, null, "既定の値のままで OK するとき true") }));
        if (check != null && !check()) throw new AiError("invalid_args", $"{title}: 入力が正しくありません。", fields.Select(f => f.Describe()));
        return true;
    }

    /// <summary>A question with buttons: one button is just a message (recorded), two take "confirm", more take "answer".</summary>
    public static int Ask(string title, string text, string[] buttons)
    {
        if (buttons.Length <= 1) { Messages.Add(string.IsNullOrEmpty(title) ? text : title + ": " + text); return 0; }
        if (Str("answer") is string a)
        {
            int i = Choose(a, buttons);
            if (i < 0) throw new AiError("invalid_args", $"「{a}」は選べません。", new[] { Field("answer", "choice", true, null, buttons, text) });
            return i;
        }
        if (Has("confirm")) return Bool(Args, "confirm") ? 0 : buttons.Length - 1;
        throw Missing(buttons.Length == 2 ? Field("confirm", "bool", true, null, null, $"{title}: {text} (true で「{buttons[0]}」)") : Field("answer", "choice", true, null, buttons, $"{title}: {text}"));
    }

    /// <summary>A file to open.</summary>
    public static string OpenPath(string filter, string title)
    {
        var p = Str("path") ?? throw Missing(Field("path", "path", true, null, null, (title ?? "開くファイル") + " (" + Kinds(filter) + ")"));
        p = Full(p);
        if (!File.Exists(p)) throw new AiError("not_found", "ファイルがありません: " + p);
        return p;
    }

    public static string[] OpenPaths(string filter)
    {
        if (Get("paths") is System.Collections.IEnumerable e and not string) { var l = e.Cast<object>().Select(o => Full(Convert.ToString(o, X.Inv))).ToArray(); foreach (var f in l) if (!File.Exists(f)) throw new AiError("not_found", "ファイルがありません: " + f); return l; }
        if (Has("path")) return new[] { OpenPath(filter, null) };
        throw Missing(Field("paths", "path[]", true, null, null, "開くファイル (" + Kinds(filter) + ")"));
    }

    /// <summary>A file to write. An existing file needs overwrite: true.</summary>
    public static string SavePath(string filter, string name)
    {
        var p = Str("path") ?? throw Missing(Field("path", "path", true, name, null, "保存先 (" + Kinds(filter) + ")"));
        p = Full(p);
        if (System.IO.Path.GetExtension(p).Length == 0 && filter != null) { var ext = filter.Split('|').Skip(1).FirstOrDefault()?.Split(';')[0].TrimStart('*'); if (ext is { Length: > 1 } && ext != ".*") p += ext; }
        if (File.Exists(p) && !Bool(Args, "overwrite")) throw Missing(Field("overwrite", "bool", true, false, null, p + " は既にあります。上書きするなら overwrite: true"));
        var dir = System.IO.Path.GetDirectoryName(p);
        if (!Directory.Exists(dir)) throw new AiError("not_found", "フォルダーがありません: " + dir);
        return p;
    }

    static string Full(string p) => System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')));
    static string Kinds(string filter) => filter == null ? "" : string.Join(" / ", filter.Split('|').Where((_, i) => i % 2 == 0));

    /// <summary>A window shown as a modal dialog: fields from the arguments, then the button named by "button" (or "item").</summary>
    public static void Modal(Window w)
    {
        var content = (UIElement)w.Content;
        var fields = Fields(content);
        bool filled = Fill(fields);
        Press(content);
        var buttons = Buttons(content);
        var names = buttons.Select(b => b.Name).ToList();
        var v = Str("button") ?? NextItem();
        if (v == null)
        {
            if (Bool(Args, "cancel") || filled && names.Count == 0) return;
            throw Missing(w.Title, new[] { Field("button", "choice", true, null, names, "押すボタン") }.Concat(fields.Select(f => f.Describe())));
        }
        int i = Choose(v, names);
        if (i < 0) throw new AiError("invalid_args", $"{w.Title}: 「{v}」というボタンはありません。", new[] { Field("button", "choice", true, null, names) });
        Click(buttons[i].Button);
    }

    /// <summary>Buttons named in "press" (a string or an array) are clicked in order, before OK.</summary>
    static void Press(UIElement content)
    {
        var v = Get("press");
        if (v == null) return;
        var list = v is string s ? new[] { s } : ((System.Collections.IEnumerable)v).Cast<object>().Select(o => Convert.ToString(o, X.Inv)).ToArray();
        foreach (var p in list)
        {
            var b = Buttons(content);
            int i = Choose(p, b.Select(x => x.Name).ToList());
            if (i < 0) throw new AiError("invalid_args", $"「{p}」というボタンはありません。", new[] { Field("press", "choice[]", false, null, b.Select(x => x.Name)) });
            Click(b[i].Button);
        }
    }

    // ---- fields ------------------------------------------------------------------------------------------------------

    /// <summary>One input of a dialog, named by its label (Ui.Field), its accessible name, or its own text (check boxes).</summary>
    public sealed class Input
    {
        /// <summary>Name: the English identifier (stable across screen languages); Label: the Japanese source label.</summary>
        public string Name, Label; public FrameworkElement El;

        public string Type => El switch { NumBox or Slider => "number", CheckBox or RadioButton => "bool", ComboBox c when !c.IsEditable => "choice", ComboBox => "string", ListBox l => l.SelectionMode == SelectionMode.Single ? "choice" : "choice[]", _ => "string" };

        public IEnumerable<string> Choices => El switch { ComboBox c => c.Items.Cast<object>().Select(ItemText).ToList(), ListBox l => l.Items.Cast<object>().Select(ItemText).ToList(), _ => null };

        public object Value => El switch
        {
            TextBox t => t.Text,
            NumBox n => double.IsNaN(n.Value) ? null : n.Value,
            Slider s => s.Value,
            ToggleButton t => t.IsChecked == true,
            ComboBox c => c.SelectedItem == null ? c.Text : ItemText(c.SelectedItem),
            ListBox l => l.SelectionMode == SelectionMode.Single ? (l.SelectedItem == null ? null : ItemText(l.SelectedItem)) : l.SelectedItems.Cast<object>().Select(ItemText).ToArray(),
            _ => null,
        };

        public Dictionary<string, object> Describe()
        {
            var d = Field(Name, Type, false, Value, Choices);
            if (Label != null) d["label"] = L.T(Label);
            if (El is NumBox n) d["range"] = new[] { n.Min, n.Max };
            if (El is Slider s) d["range"] = new[] { s.Minimum, s.Maximum };
            return d;
        }

        public void Set(object v)
        {
            switch (El)
            {
                case TextBox t: t.Text = Convert.ToString(v, X.Inv) ?? ""; break;
                case NumBox n: n.Put(ToNum(v)); break;
                case Slider s: s.Value = Math.Max(s.Minimum, Math.Min(s.Maximum, ToNum(v))); break;
                case RadioButton r: if (ToBool(v)) Click(r); break;
                case Tick t: if (t.IsChecked != ToBool(v)) { t.IsChecked = ToBool(v); t.Done?.Invoke(); } break;
                case ToggleButton t: if ((t.IsChecked == true) != ToBool(v)) Click(t); break;
                case ComboBox c:
                    {
                        var names = c.Items.Cast<object>().Select(ItemText).ToList();
                        int i = Choose(Convert.ToString(v, X.Inv), names);
                        if (i >= 0) c.SelectedIndex = i;
                        else if (c.IsEditable) c.Text = Convert.ToString(v, X.Inv);
                        else throw new AiError("invalid_args", $"{Name}: 「{v}」は選べません。", new[] { Describe() });
                        break;
                    }
                case ListBox l:
                    {
                        var names = l.Items.Cast<object>().Select(ItemText).ToList();
                        var want = v is string or not System.Collections.IEnumerable ? new[] { v } : ((System.Collections.IEnumerable)v).Cast<object>().ToArray();
                        if (l.SelectionMode == SelectionMode.Single) l.SelectedItem = null; else l.SelectedItems.Clear();
                        foreach (var w in want)
                        {
                            int i = w is string ws ? Choose(ws, names) : (int)ToNum(w) - 1;
                            if (i < 0 || i >= names.Count) throw new AiError("invalid_args", $"{Name}: 「{w}」は選べません。", new[] { Describe() });
                            if (l.SelectionMode == SelectionMode.Single) l.SelectedIndex = i; else l.SelectedItems.Add(l.Items[i]);
                        }
                        break;
                    }
            }
        }
    }

    static double ToNum(object v) => v is string s ? double.Parse(s.Normalize(NormalizationForm.FormKC).Trim(), NumberStyles.Float, X.Inv) : Convert.ToDouble(v, X.Inv);
    static bool ToBool(object v) => v switch { bool b => b, string s => s is "1" or "true" or "on" or "はい" or "yes", null => false, _ => Convert.ToDouble(v, X.Inv) != 0 };

    static string ItemText(object o) => o switch
    {
        string s => s,
        ComboBoxItem c => c.Content is string s2 ? s2 : c.Content is FrameworkElement f ? TextOf(f) : Convert.ToString(c.Content, X.Inv),
        ListBoxItem l => l.Content is string s3 ? s3 : l.Content is FrameworkElement f2 ? TextOf(f2) : Convert.ToString(l.Content, X.Inv),
        FrameworkElement f3 => TextOf(f3),
        _ => Convert.ToString(o, X.Inv),
    };

    /// <summary>All text shown inside an element, joined.</summary>
    public static string TextOf(DependencyObject d)
    {
        var b = new StringBuilder();
        void Walk(object o)
        {
            if (o is TextBlock t) { if (b.Length > 0) b.Append(' '); b.Append(t.Text); return; }
            if (o is string s) { if (b.Length > 0) b.Append(' '); b.Append(s); return; }
            if (o is ContentControl cc && cc.Content != null) { Walk(cc.Content); return; }
            if (o is DependencyObject x) foreach (var c in LogicalTreeHelper.GetChildren(x)) Walk(c);
        }
        Walk(d);
        return b.ToString().Trim();
    }

    /// <summary>The inputs of a dialog or popup, in order.</summary>
    public static List<Input> Fields(UIElement root)
    {
        var l = new List<Input>();
        string label = null;
        void Walk(object o)
        {
            if (o is not FrameworkElement e || e.Visibility == Visibility.Collapsed) return;
            if (e is TextBlock tb) { var src = tb.Tag as string ?? tb.Text; if (src.Length > 0 && src.Length < 40) label = src.TrimEnd(':', '：', ' '); return; }
            bool input = e is TextBox or NumBox or Slider or ComboBox or ListBox or CheckBox or RadioButton;
            if (input)
            {
                var name = AutomationProperties.GetName(e);
                if (string.IsNullOrEmpty(name)) name = e is ToggleButton tg && tg.Content != null ? tg.Tag as string ?? HeaderText(tg.Content) : label;
                var id = string.IsNullOrEmpty(name) ? e.GetType().Name.ToLowerInvariant() : L.Id(name);
                var n = id; int k = 2;
                while (l.Any(x => x.Name == n)) n = id + k++;
                l.Add(new Input { Name = n, Label = name, El = e });
                label = null;
                return;
            }
            foreach (var c in LogicalTreeHelper.GetChildren(e)) Walk(c);
        }
        Walk(root);
        return l;
    }

    /// <summary>Fills the inputs named in the arguments; true when any was given.</summary>
    static bool Fill(List<Input> fields)
    {
        bool any = false;
        foreach (var f in fields)
        {
            var key = Args.Keys.FirstOrDefault(k => k == f.Name) ?? Args.Keys.FirstOrDefault(k => Registry.Norm(k) == Registry.Norm(f.Name))
                ?? (f.Label == null ? null : Args.Keys.FirstOrDefault(k => Registry.Norm(k) == Registry.Norm(f.Label) || Registry.Norm(k) == Registry.Norm(L.T(f.Label))));
            if (key == null) continue;
            f.Set(Args[key]); any = true;
        }
        return any;
    }

    /// <summary>The buttons of a dialog or popup with a name: tooltip, accessible name or their text.</summary>
    public static List<(string Name, ButtonBase Button)> Buttons(UIElement root)
    {
        var l = new List<(string, ButtonBase)>();
        void Walk(object o)
        {
            if (o is not FrameworkElement e || e.Visibility == Visibility.Collapsed || !e.IsEnabled) return;
            if (e is ButtonBase b and not CheckBox and not RadioButton)
            {
                var name = AutomationProperties.GetName(b);
                if (string.IsNullOrEmpty(name)) name = b.ToolTip as string;
                var text = b.Content == null ? "" : b.Content is string s ? s : b.Content is FrameworkElement fe ? TextOf(fe) : "";
                if (string.IsNullOrEmpty(name)) name = text;
                else if (text.Length > 0 && text != name && !name.Contains(text)) name = text + " (" + name.Split('\n')[0] + ")";
                if (!string.IsNullOrEmpty(name)) { var n = name.Split('\n')[0]; int k = 2; var u = n; while (l.Any(x => x.Item1 == u)) u = n + " " + k++; l.Add((u, b)); }
                return;
            }
            foreach (var c in LogicalTreeHelper.GetChildren(e)) Walk(c);
        }
        Walk(root);
        return l;
    }
}
