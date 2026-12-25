namespace Hakushi;

/// <summary>One argument a command accepts (for AI and for the command list).</summary>
sealed record ArgSpec(string Name, string Type, bool Required = false, string[] Choices = null, object Default = null, string Tip = null);

/// <summary>
/// A command: everything a person can do from a button, a key, a menu or the search. Buttons, keys, the action bar
/// and the search all run commands through <see cref="Registry.Run"/>, and so does the AI protocol.
/// </summary>
sealed class Cmd
{
    public string Id, Name, Group, Tab, Icon, Keys, Tip, Reading;
    public Action Run;
    public Func<bool> Enabled = () => true;
    /// <summary>For toggles: whether it is on now.</summary>
    public Func<bool> Checked;
    /// <summary>Listed in the search.</summary>
    public bool Palette = true;
    /// <summary>Arguments known without running the command (menus, values, toggles).</summary>
    public List<ArgSpec> Args = new();
    /// <summary>Runs with arguments directly instead of through a dialog, when the caller gives them.</summary>
    public Action<IDictionary<string, object>> Direct;
    /// <summary>The menu the command opens (its items are the choices of the "item" argument).</summary>
    public Func<object[]> Menu;
    /// <summary>Why the command cannot be run by AI, or null.</summary>
    public string NoAi;
}

/// <summary>The command list of one window. Ids are stable: ASCII ids for the core commands, "tab/label" for the toolbox.</summary>
sealed class Registry
{
    readonly List<Cmd> list = new();
    readonly Dictionary<string, Cmd> byId = new(StringComparer.Ordinal);
    readonly Func<IEnumerable<Cmd>> late;
    bool lateDone;

    /// <summary>late supplies commands that exist only after the toolbox has been built.</summary>
    public Registry(Func<IEnumerable<Cmd>> late) => this.late = late;

    public IReadOnlyList<Cmd> All { get { Complete(); return list; } }

    void Complete()
    {
        if (lateDone) return;
        lateDone = true;
        foreach (var c in late()) Add(c);
    }

    /// <summary>Adds a command; a clash of ids gets a "#2" suffix.</summary>
    public Cmd Add(Cmd c)
    {
        c.Id ??= (c.Tab ?? "cmd") + "/" + c.Name;
        var id = c.Id; int n = 2;
        while (byId.ContainsKey(id)) id = c.Id + "#" + n++;
        c.Id = id;
        c.Reading ??= Reading(c.Name);
        list.Add(c); byId[id] = c;
        return c;
    }

    public Cmd Find(string id)
    {
        if (id == null) return null;
        if (byId.TryGetValue(id, out var c)) return c;
        Complete();
        if (byId.TryGetValue(id, out c)) return c;
        // by name, when it is unique
        var n = Norm(id);
        var l = list.Where(x => Norm(x.Name) == n).ToList();
        return l.Count == 1 ? l[0] : l.FirstOrDefault(x => x.Id.IndexOf('/') < 0);
    }

    /// <summary>Folds width, case and kana so that search matches what people type.</summary>
    public static string Norm(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var t = s.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var b = new StringBuilder(t.Length);
        foreach (var ch in t) { if (ch is ' ' or '　' or '…' or '\n') continue; b.Append(ch is >= 'ァ' and <= 'ヶ' ? (char)(ch - 0x60) : ch); }
        return b.ToString();
    }

    static readonly Dictionary<string, string> yomi = new()
    {
        ["表"] = "ひょう てーぶる",
        ["図形"] = "ずけい",
        ["画像"] = "がぞう しゃしん",
        ["グラフ"] = "ぐらふ ちゃーと",
        ["図表"] = "ずひょう だいあぐらむ",
        ["飾り文字"] = "かざりもじ ろご",
        ["太字"] = "ふとじ ぼーるど",
        ["斜体"] = "しゃたい いたりっく",
        ["下線"] = "かせん あんだーらいん",
        ["新しいスライド"] = "あたらしいすらいど ついか",
        ["発表"] = "はっぴょう すらいどしょー",
        ["上書き保存"] = "うわがきほぞん ほぞん",
        ["名前を付けて保存"] = "なまえをつけてほぞん ほぞん",
        ["開く"] = "ひらく",
        ["新規"] = "しんき",
        ["元に戻す"] = "もとにもどす",
        ["やり直し"] = "やりなおし",
        ["数式"] = "すうしき",
        ["記号"] = "きごう",
        ["印刷"] = "いんさつ",
        ["検索と置換"] = "けんさく ちかん",
        ["アイコン"] = "あいこん",
        ["背景"] = "はいけい",
        ["テーマ"] = "てーま でざいん",
    };

    /// <summary>Hiragana reading for search: a small table for common names, otherwise the name with katakana folded.</summary>
    public static string Reading(string name) => yomi.TryGetValue((name ?? "").Replace(" ", ""), out var y) ? y : Norm(name);
}
