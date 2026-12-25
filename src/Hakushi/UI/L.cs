using System.Text.RegularExpressions;

namespace Hakushi;

/// <summary>
/// Screen language. Texts live in one table per language (i18n/ja.txt, i18n/en.txt, built into the program); the key is
/// the Japanese source text with {0}, {1}… for values. Adding a language is adding a file. The UI helpers (Ui.Text,
/// Ui.Btn, Ui.Item, Dialogs, the toolbox, the search) pass their texts through <see cref="T"/>, so most code keeps
/// writing the Japanese text. Texts built from pieces are matched against the {0} patterns, then piece by piece.
/// </summary>
static class L
{
    public static readonly string[] Languages = { "ja", "en" };
    static readonly Dictionary<string, Table> tables = new();
    static string lang;

    /// <summary>"auto" (follow Windows), "ja" or "en".</summary>
    public static string Choice => Settings.Get("lang", "auto");

    /// <summary>The language of the screen now: the setting, or the Windows display language (Japanese → ja, otherwise en).</summary>
    public static string Lang
    {
        get => lang ??= Pick(Environment.GetEnvironmentVariable("KARUSLIDE_LANG") ?? Choice);
        set => lang = Languages.Contains(value) ? value : Pick(value);
    }

    public static bool Ja => Lang == "ja";

    static string Pick(string c) => Languages.Contains(c) ? c : System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja" ? "ja" : "en";

    sealed class Table
    {
        public readonly Dictionary<string, string> Map = new(StringComparer.Ordinal);
        /// <summary>The same keys without spaces and line breaks ("新しい\nスライド" = "新しい スライド" = "新しいスライド").</summary>
        public readonly Dictionary<string, string> Loose = new(StringComparer.Ordinal);
        public readonly List<(Regex Re, string Value)> Patterns = new();
    }

    static Table Get(string l)
    {
        lock (tables)
        {
            if (tables.TryGetValue(l, out var t)) return t;
            t = new Table();
            using (var s = typeof(L).Assembly.GetManifestResourceStream("i18n." + l + ".txt"))
                if (s != null)
                {
                    using var r = new StreamReader(s, Encoding.UTF8);
                    string line;
                    while ((line = r.ReadLine()) != null)
                    {
                        if (line.Length == 0 || line[0] == '#') continue;
                        int i = line.IndexOf('\t');
                        if (i <= 0) continue;
                        var k = Unescape(line.Substring(0, i)); var v = Unescape(line.Substring(i + 1));
                        t.Map[k] = v;
                        var lk = Squeeze(k); if (!t.Loose.ContainsKey(lk)) t.Loose[lk] = v.Replace("\n", " ");
                        if (k.Contains("{0}")) t.Patterns.Add((new Regex("^" + Regex.Replace(Regex.Escape(k), @"\\\{(\d+)}", m => $"(?<v{m.Groups[1].Value}>.+?)") + "$", RegexOptions.Singleline), v));
                    }
                }
            // longer patterns first, so that the most specific one wins
            t.Patterns.Sort((a, b) => b.Re.ToString().Length.CompareTo(a.Re.ToString().Length));
            tables[l] = t;
            return t;
        }
    }

    static string Squeeze(string s) => s.Replace(" ", "").Replace("\n", "").Replace("　", "");

    static string Unescape(string s) => s.IndexOf('\\') < 0 ? s : Regex.Replace(s, @"\\(.)", m => m.Groups[1].Value switch { "n" => "\n", "t" => "\t", var x => x });

    /// <summary>The keys of one language's table (for tests: all languages have the same keys).</summary>
    public static IReadOnlyCollection<string> Keys(string l) => Get(l).Map.Keys;

    /// <summary>A text in the screen language.</summary>
    public static string T(string s) => In(Lang, s);

    /// <summary>A text in English: also the source of the English identifiers of dialog fields for AI.</summary>
    public static string En(string s) => In("en", s);

    /// <summary>A text with values: the key has {0}, {1}…</summary>
    public static string F(string key, params object[] a) => string.Format(X.Inv, T(key), a);

    public static bool HasJapanese(string s) => s != null && s.Any(c => c is >= '\u3040' and <= '\u30FF' or >= '\u4E00' and <= '\u9FFF' or >= '\uFF66' and <= '\uFF9F');

    static readonly char[] cut = { '\n' };

    public static string In(string l, string s)
    {
        if (string.IsNullOrEmpty(s) || !HasJapanese(s)) return s;
        var t = Get(l);
        if (t.Map.Count == 0) return s;
        return Find(t, s, l, 0) ?? s;
    }

    static string Find(Table t, string s, string l, int depth)
    {
        if (t.Map.TryGetValue(s, out var v)) return v;
        if (!HasJapanese(s)) return s;
        if (t.Loose.TryGetValue(Squeeze(s), out v)) return v;
        if (depth > 3) return null;
        // the same text without a trailing "…", ":" or spaces
        var core = s.TrimEnd('…', ':', '：', ' ');
        if (core.Length < s.Length && core.Length > 0 && t.Map.TryGetValue(core, out v)) return v + s.Substring(core.Length).Replace('：', ':');
        foreach (var (re, val) in t.Patterns)
        {
            var m = re.Match(s);
            if (!m.Success) continue;
            var r = Regex.Replace(val, @"\{(\d+)}", x => { var g = m.Groups["v" + x.Groups[1].Value]; return g.Success ? Find(t, g.Value, l, depth + 1) ?? g.Value : x.Value; });
            // a value that stays untranslated means this pattern was the wrong one
            if (l != "ja" && HasJapanese(r) && !HasJapanese(val)) continue;
            return r;
        }
        // lines, then pieces around separators
        if (s.IndexOf('\n') >= 0) { var parts = s.Split(cut); var tr = parts.Select(p => Find(t, p, l, depth + 1)).ToList(); if (tr.All(x => x != null)) return string.Join("\n", tr); }
        foreach (var sep in new[] { ": ", "  ", " (", " - ", " / ", "、", "。", " ・ ", ", " })
        {
            int i = s.IndexOf(sep, StringComparison.Ordinal);
            if (i <= 0) continue;
            var a = Find(t, s.Substring(0, i), l, depth + 1);
            var b = Find(t, s.Substring(i + sep.Length), l, depth + 1) ?? (sep == " (" && s.EndsWith(")", StringComparison.Ordinal) ? Find(t, s.Substring(i + 2, s.Length - i - 3), l, depth + 1) is string inner ? inner + ")" : null : null);
            if (a != null && b != null) return a + (sep == "、" ? ", " : sep == "。" ? ". " : sep) + b;
        }
        return null;
    }

    /// <summary>
    /// Puts the visible texts under root into the screen language: text blocks, button and menu captions, headers,
    /// tooltips, window titles and the items of lists of words. The source text is kept in Tag (dialog field ids for AI).
    /// Text boxes are user data and are left alone.
    /// </summary>
    public static void Apply(DependencyObject root)
    {
        if (Ja || root == null) return;
        var seen = new HashSet<DependencyObject>();
        void Walk(object o)
        {
            if (o is not DependencyObject d || !seen.Add(d)) return;
            switch (d)
            {
                case System.Windows.Controls.TextBox or System.Windows.Controls.RichTextBox: return;
                case System.Windows.Controls.TextBlock tb:
                    if (HasJapanese(tb.Text) && !(tb.Tag is string)) { var src = tb.Text; var tr = T(src); if (tr != src) { tb.Tag = src; tb.Text = tr; } }
                    return;
                case Window w: if (HasJapanese(w.Title)) w.Title = T(w.Title); break;
            }
            if (d is FrameworkElement fe && fe.ToolTip is string tip && HasJapanese(tip)) fe.ToolTip = T(tip);
            if (d is System.Windows.Controls.HeaderedItemsControl hi && hi.Header is string h && HasJapanese(h)) hi.Header = T(h);
            if (d is System.Windows.Controls.HeaderedContentControl hc && hc.Header is string h2 && HasJapanese(h2)) hc.Header = T(h2);
            if (d is System.Windows.Controls.ContentControl cc)
            {
                if (cc.Content is string s && HasJapanese(s)) { if (cc.Tag == null) cc.Tag = s; cc.Content = T(s); }
                else Walk(cc.Content);
            }
            if (d is System.Windows.Controls.ItemsControl ic)
            {
                if (ic.ItemTemplate == null && ic.Items.Count > 0 && ic.Items.Cast<object>().Any(x => x is string xs && HasJapanese(xs)) && ic is not System.Windows.Controls.MenuItem && ic is not System.Windows.Controls.ContextMenu)
                    ic.ItemTemplate = Words;
                foreach (var x in ic.Items) Walk(x);
            }
            if (d is System.Windows.Controls.Primitives.Popup pp) Walk(pp.Child);
            foreach (var c in LogicalTreeHelper.GetChildren(d)) Walk(c);
        }
        Walk(root);
    }

    sealed class Conv : System.Windows.Data.IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => v is string s ? T(s) : v;
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => v;
    }

    /// <summary>Shows list items that are words (values kept as they are) in the screen language.</summary>
    static readonly DataTemplate Words = MakeWords();
    static DataTemplate MakeWords()
    {
        var f = new FrameworkElementFactory(typeof(System.Windows.Controls.TextBlock));
        f.SetBinding(System.Windows.Controls.TextBlock.TextProperty, new System.Windows.Data.Binding { Converter = new Conv() });
        var t = new DataTemplate { VisualTree = f };
        t.Seal();
        return t;
    }

    /// <summary>Translates every window, menu and tooltip as it appears (once at startup).</summary>
    public static void Hook()
    {
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => Apply((DependencyObject)s)));
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.ContextMenu), System.Windows.Controls.ContextMenu.OpenedEvent, new RoutedEventHandler((s, _) => Apply((DependencyObject)s)));
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.ToolTipOpeningEvent, new System.Windows.Controls.ToolTipEventHandler((s, _) => { if (s is FrameworkElement f && f.ToolTip is string t && HasJapanese(t)) f.ToolTip = T(t); }));
    }

    /// <summary>A camelCase English identifier for a field label (stable across screen languages): "フォント サイズ" → "fontSize".</summary>
    public static string Id(string label)
    {
        if (string.IsNullOrEmpty(label)) return label;
        var en = En(label);
        if (HasJapanese(en)) return label;
        var words = Regex.Matches(en, "[A-Za-z0-9]+").Cast<Match>().Select(m => m.Value).ToList();
        if (words.Count == 0) return label;
        return string.Concat(words.Select((w, i) => i == 0 ? w.ToLowerInvariant() : char.ToUpperInvariant(w[0]) + w.Substring(1).ToLowerInvariant()));
    }
}
