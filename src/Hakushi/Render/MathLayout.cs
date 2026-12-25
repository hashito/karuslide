namespace Hakushi;

/// <summary>Lays out Office Math (m:oMath) as nested boxes.</summary>
sealed class MathLayout : InlineBox
{
    readonly List<(MathLayout Box, double X, double Y)> kids = new();
    readonly List<Action<DrawingContext, Point>> marks = new();

    public override void Draw(DrawingContext dc, Point o)
    {
        foreach (var m in marks) m(dc, o);
        foreach (var k in kids) k.Box.Draw(dc, new Point(o.X + k.X, o.Y + k.Y));
    }

    void Put(MathLayout b, double x, double y)
    {
        kids.Add((b, x, y));
        Width = Math.Max(Width, x + b.Width);
        Ascent = Math.Max(Ascent, b.Ascent - y);
        Descent = Math.Max(Descent, b.Descent + y);
    }

    public static MathLayout Build(XElement host, double size, Brush brush)
    {
        var m = host.DescendantsAndSelf(N.M + "oMath").FirstOrDefault();
        return m == null ? Text("□", size, brush, false) : Row(m, size, brush);
    }

    static MathLayout Text(string s, double size, Brush brush, bool italic, double stretch = 1)
    {
        var ft = new FormattedText(s, X.Inv, FlowDirection.LeftToRight, Fonts2.Face(s.Any(Fonts2.IsEa) ? "Yu Gothic" : "Cambria Math", false, italic), Math.Max(1, size), brush, 1);
        var b = new MathLayout { Width = ft.WidthIncludingTrailingWhitespace };
        double asc = size * .75, desc = size * .25;
        b.Ascent = asc; b.Descent = desc;
        if (stretch <= 1.05) b.marks.Add((dc, o) => dc.DrawText(ft, new Point(o.X, o.Y - ft.Baseline)));
        else
        {
            b.Ascent = asc * stretch; b.Descent = desc * stretch;
            b.marks.Add((dc, o) => { dc.PushTransform(new ScaleTransform(1, stretch, o.X, o.Y)); dc.DrawText(ft, new Point(o.X, o.Y - ft.Baseline)); dc.Pop(); });
        }
        return b;
    }

    static MathLayout Row(XElement e, double size, Brush br)
    {
        var row = new MathLayout { Ascent = size * .7, Descent = size * .2 };
        double x = 0;
        if (e != null)
            foreach (var c in e.Elements())
            {
                var b = Node(c, size, br);
                if (b == null) continue;
                row.Put(b, x, 0); x += b.Width;
            }
        row.Width = Math.Max(x, e == null || x == 0 ? size * .4 : 0);
        return row;
    }

    static string Chr(XElement pr, string name, string def) { var c = pr.El(N.M + name); return c == null ? def : c.Str(N.M + "val") ?? ""; }

    static MathLayout Node(XElement e, double size, Brush br)
    {
        if (e.Name.Namespace != N.M) return null;
        XElement P(string n) => e.Element(N.M + n);
        double sm = Math.Max(size * .7, 6);
        switch (e.Name.LocalName)
        {
            case "r":
                {
                    var t = string.Concat(e.Elements(N.M + "t").Select(v => v.Value));
                    bool plain = e.Element(N.M + "rPr")?.Element(N.M + "sty").Str(N.M + "val") is "p" or "b" || e.Element(N.M + "rPr")?.Element(N.M + "nor") != null;
                    var row = new MathLayout { Ascent = size * .7, Descent = size * .2 };
                    double x = 0;
                    foreach (var ch in t)
                    {
                        bool op = "+-−=<>≤≥≠≈×÷±∓·→⇒∈∉⊂⊃∪∩∧∨".IndexOf(ch) >= 0;
                        var b = Text(ch == '-' ? "−" : ch.ToString(), size, br, !plain && (char.IsLetter(ch) && ch < 0x2000));
                        if (op) x += size * .2;
                        row.Put(b, x, 0); x += b.Width + (op ? size * .2 : 0);
                    }
                    row.Width = x;
                    return row;
                }
            case "f":
                {
                    MathLayout n = Row(P("num"), size * .9, br), d = Row(P("den"), size * .9, br), b = new();
                    double w = Math.Max(n.Width, d.Width) + size * .25, axis = -size * .27, th = Math.Max(.8, size / 22);
                    bool bar = P("fPr").El(N.M + "type").Str(N.M + "val") != "noBar";
                    b.Put(n, (w - n.Width) / 2, axis - n.Descent - size * .1); b.Put(d, (w - d.Width) / 2, axis + d.Ascent + size * .1);
                    if (bar) b.marks.Add((dc, o) => dc.DrawRectangle(br, null, new Rect(o.X, o.Y + axis - th / 2, w, th)));
                    b.Width = w + size * .08;
                    return b;
                }
            case "sSup":
            case "sSub":
            case "sSubSup":
            case "sPre":
                {
                    MathLayout main = Row(P("e"), size, br), b = new();
                    XElement su = P("sup"), sb = P("sub");
                    bool pre = e.Name.LocalName == "sPre";
                    MathLayout us = su == null ? null : Row(su, sm, br), ls = sb == null ? null : Row(sb, sm, br);
                    double sw = Math.Max(us?.Width ?? 0, ls?.Width ?? 0), x = pre ? 0 : main.Width + size * .03;
                    b.Put(main, pre ? sw : 0, 0);
                    if (us != null) b.Put(us, x, -Math.Max(size * .38, main.Ascent - us.Ascent * .55));
                    if (ls != null) b.Put(ls, x, Math.Max(size * .18, main.Descent + ls.Ascent * .25));
                    return b;
                }
            case "rad":
                {
                    MathLayout main = Row(P("e"), size, br), b = new();
                    bool hide = P("radPr").El(N.M + "degHide") is XElement dh && dh.Str(N.M + "val") is null or "1" or "on" or "true";
                    var deg = hide || P("deg") == null || !P("deg").HasElements ? null : Row(P("deg"), size * .5, br);
                    double lead = size * .55 + Math.Max(0, (deg?.Width ?? 0) - size * .3), top = -main.Ascent - size * .12, bot = main.Descent;
                    b.Put(main, lead + size * .05, 0);
                    if (deg != null) b.Put(deg, 0, top * .45);
                    var pen = new Pen(br, Math.Max(.8, size / 20)) { LineJoin = PenLineJoin.Miter };
                    double w = main.Width + size * .1;
                    b.marks.Add((dc, o) =>
                    {
                        double x0 = o.X + lead - size * .5, y = o.Y;
                        var g = new StreamGeometry();
                        using (var c = g.Open()) { c.BeginFigure(new Point(x0, y - size * .12), false, false); c.PolyLineTo(new[] { new Point(x0 + size * .13, y - size * .2), new Point(x0 + size * .3, y + bot), new Point(x0 + size * .5, y + top), new Point(x0 + size * .5 + w, y + top) }, true, false); }
                        dc.DrawGeometry(null, pen, g);
                    });
                    b.Width = lead + w; b.Ascent = -top + size * .05;
                    return b;
                }
            case "nary":
                {
                    var pr = P("naryPr");
                    var ch = Chr(pr, "chr", "∫");
                    MathLayout sym = Text(ch, size * 1.5, br, false), main = Row(P("e"), size, br), b = new();
                    MathLayout us = P("sup")?.HasElements == true ? Row(P("sup"), sm, br) : null, ls = P("sub")?.HasElements == true ? Row(P("sub"), sm, br) : null;
                    bool side = (pr.El(N.M + "limLoc").Str(N.M + "val") ?? (ch[0] is '∫' or '∮' ? "subSup" : "undOvr")) == "subSup";
                    double x;
                    if (side)
                    {
                        b.Put(sym, 0, size * .15); x = sym.Width;
                        if (us != null) { b.Put(us, sym.Width, -size * .75); x = Math.Max(x, sym.Width + us.Width); }
                        if (ls != null) { b.Put(ls, sym.Width * .8, size * .55); x = Math.Max(x, sym.Width * .8 + ls.Width); }
                    }
                    else
                    {
                        x = Math.Max(sym.Width, Math.Max(us?.Width ?? 0, ls?.Width ?? 0));
                        b.Put(sym, (x - sym.Width) / 2, size * .15);
                        if (us != null) b.Put(us, (x - us.Width) / 2, -size * 1.02 - us.Descent);
                        if (ls != null) b.Put(ls, (x - ls.Width) / 2, size * .52 + ls.Ascent);
                    }
                    b.Put(main, x + size * .12, 0);
                    return b;
                }
            case "d":
                {
                    var pr = P("dPr");
                    string beg = Chr(pr, "begChr", "("), end = Chr(pr, "endChr", ")"), sep = Chr(pr, "sepChr", "|");
                    var items = e.Elements(N.M + "e").Select(v => Row(v, size, br)).ToList();
                    double h = items.Max(i => Math.Max(i.Ascent - size * .25, i.Descent + size * .25)) * 2 / size, x = 0;
                    var b = new MathLayout();
                    void Add(MathLayout m, double y) { b.Put(m, x, y); x += m.Width; }
                    if (beg.Length > 0) Add(Text(beg, size, br, false, h), size * .25 * (h > 1.05 ? h - 1 : 0));
                    for (int i = 0; i < items.Count; i++) { if (i > 0 && sep.Length > 0) Add(Text(sep, size, br, false, h), 0); Add(items[i], 0); }
                    if (end.Length > 0) Add(Text(end, size, br, false, h), size * .25 * (h > 1.05 ? h - 1 : 0));
                    return b;
                }
            case "func":
                {
                    MathLayout f = Row(P("fName"), size, br), a = Row(P("e"), size, br), b = new();
                    b.Put(f, 0, 0); b.Put(a, f.Width + size * .15, 0);
                    return b;
                }
            case "limLow":
            case "limUpp":
                {
                    MathLayout a = Row(P("e"), size, br), l = Row(P("lim"), sm, br), b = new();
                    double w = Math.Max(a.Width, l.Width);
                    b.Put(a, (w - a.Width) / 2, 0);
                    b.Put(l, (w - l.Width) / 2, e.Name.LocalName == "limLow" ? a.Descent + l.Ascent : -a.Ascent - l.Descent);
                    return b;
                }
            case "acc":
            case "bar":
            case "groupChr":
                {
                    MathLayout a = Row(P("e"), size, br), b = new();
                    b.Put(a, 0, 0);
                    bool low = P("barPr").El(N.M + "pos").Str(N.M + "val") == "bot";
                    var ch = e.Name.LocalName == "bar" ? "̅" : Chr(P("accPr") ?? P("groupChrPr"), "chr", "̂");
                    double y = low ? a.Descent : -a.Ascent;
                    var pen = new Pen(br, Math.Max(.8, size / 20));
                    if (ch is "̅" or "¯") b.marks.Add((dc, o) => dc.DrawLine(pen, new Point(o.X, o.Y + y), new Point(o.X + a.Width, o.Y + y)));
                    else if (ch == "⃗") b.marks.Add((dc, o) => { double r = o.X + a.Width, t = o.Y + y; dc.DrawLine(pen, new Point(o.X, t), new Point(r, t)); dc.DrawLine(pen, new Point(r, t), new Point(r - size * .15, t - size * .1)); dc.DrawLine(pen, new Point(r, t), new Point(r - size * .15, t + size * .1)); });
                    else { var s = Text(ch switch { "̂" => "^", "̃" => "~", "̇" => "˙", "̈" => "¨", _ => ch }, size, br, false); b.Put(s, (a.Width - s.Width) / 2, -Math.Max(0, a.Ascent - size * .55)); }
                    b.Ascent += size * .1;
                    return b;
                }
            case "m":
            case "eqArr":
                {
                    var rows = e.Name.LocalName == "m" ? e.Elements(N.M + "mr").Select(r => r.Elements(N.M + "e").Select(c => Row(c, size, br)).ToList()).ToList() : e.Elements(N.M + "e").Select(c => new List<MathLayout> { Row(c, size, br) }).ToList();
                    var b = new MathLayout();
                    int cols = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
                    var cw = Enumerable.Range(0, cols).Select(i => rows.Max(r => i < r.Count ? r[i].Width : 0)).ToArray();
                    double gap = size * .25, total = rows.Sum(r => r.Max(c => c.Ascent) + r.Max(c => c.Descent)) + gap * (rows.Count - 1), y = -total / 2 - size * .25;
                    foreach (var r in rows)
                    {
                        double asc = r.Max(c => c.Ascent), x = 0;
                        for (int i = 0; i < r.Count; i++) { b.Put(r[i], cols == 1 ? 0 : x + (cw[i] - r[i].Width) / 2, y + asc); x += cw[i] + size * .6; }
                        y += asc + r.Max(c => c.Descent) + gap;
                    }
                    return b;
                }
            case "box": case "borderBox": case "phant": return Row(P("e"), size, br);
            default: return null;
        }
    }
}

/// <summary>Converts a LaTeX like notation to Office Math and back.</summary>
sealed class MathParser
{
    readonly string s;
    int i;
    MathParser(string s) { this.s = s; }

    static readonly Dictionary<string, string> Symbols = new()
    {
        ["alpha"] = "α",
        ["beta"] = "β",
        ["gamma"] = "γ",
        ["delta"] = "δ",
        ["epsilon"] = "ε",
        ["zeta"] = "ζ",
        ["eta"] = "η",
        ["theta"] = "θ",
        ["iota"] = "ι",
        ["kappa"] = "κ",
        ["lambda"] = "λ",
        ["mu"] = "μ",
        ["nu"] = "ν",
        ["xi"] = "ξ",
        ["pi"] = "π",
        ["rho"] = "ρ",
        ["sigma"] = "σ",
        ["tau"] = "τ",
        ["phi"] = "φ",
        ["chi"] = "χ",
        ["psi"] = "ψ",
        ["omega"] = "ω",
        ["Gamma"] = "Γ",
        ["Delta"] = "Δ",
        ["Theta"] = "Θ",
        ["Lambda"] = "Λ",
        ["Xi"] = "Ξ",
        ["Pi"] = "Π",
        ["Sigma"] = "Σ",
        ["Phi"] = "Φ",
        ["Psi"] = "Ψ",
        ["Omega"] = "Ω",
        ["times"] = "×",
        ["div"] = "÷",
        ["pm"] = "±",
        ["mp"] = "∓",
        ["cdot"] = "·",
        ["le"] = "≤",
        ["leq"] = "≤",
        ["ge"] = "≥",
        ["geq"] = "≥",
        ["ne"] = "≠",
        ["neq"] = "≠",
        ["approx"] = "≈",
        ["equiv"] = "≡",
        ["sim"] = "∼",
        ["propto"] = "∝",
        ["infty"] = "∞",
        ["partial"] = "∂",
        ["nabla"] = "∇",
        ["to"] = "→",
        ["rightarrow"] = "→",
        ["leftarrow"] = "←",
        ["Rightarrow"] = "⇒",
        ["Leftrightarrow"] = "⇔",
        ["in"] = "∈",
        ["notin"] = "∉",
        ["subset"] = "⊂",
        ["supset"] = "⊃",
        ["cup"] = "∪",
        ["cap"] = "∩",
        ["emptyset"] = "∅",
        ["forall"] = "∀",
        ["exists"] = "∃",
        ["wedge"] = "∧",
        ["vee"] = "∨",
        ["neg"] = "¬",
        ["ldots"] = "…",
        ["cdots"] = "⋯",
        ["angle"] = "∠",
        ["perp"] = "⊥",
        ["parallel"] = "∥",
        ["deg"] = "°",
        ["hbar"] = "ℏ",
        ["quad"] = "  ",
        ["{"] = "{",
        ["}"] = "}",
        [","] = " ",
        ["%"] = "%",
    };

    static readonly Dictionary<string, string> Nary = new() { ["sum"] = "∑", ["prod"] = "∏", ["int"] = "∫", ["iint"] = "∬", ["oint"] = "∮", ["bigcup"] = "⋃", ["bigcap"] = "⋂" };
    static readonly string[] Funcs = { "sin", "cos", "tan", "log", "ln", "exp", "max", "min", "sinh", "cosh", "tanh", "det", "arcsin", "arccos", "arctan" };
    static readonly Dictionary<string, string> Accents = new() { ["hat"] = "̂", ["tilde"] = "̃", ["vec"] = "⃗", ["dot"] = "̇", ["ddot"] = "̈" };

    static XElement E(string n, params object[] c) => new(N.M + n, c);
    static XElement Val(string n, string v) => new(N.M + n, new XAttribute(N.M + "val", v));
    static XElement Run(string t, bool plain = false) => E("r", plain ? E("rPr", Val("sty", "p")) : null, new XElement(N.A + "rPr", new XAttribute("lang", "en-US"), new XAttribute("i", plain ? "0" : "1"), new XElement(N.A + "latin", new XAttribute("typeface", "Cambria Math"))), E("t", t));

    public static XElement Parse(string latex)
    {
        var p = new MathParser(latex.Replace("\r", "").Replace('\n', ' '));
        return E("oMath", p.Seq(null).ToArray());
    }

    /// <summary>Wraps an equation so that it can sit among text runs. The source is kept for editing.</summary>
    public static XElement Inline(string latex) => new(N.A14 + "m", new XAttribute(XNamespace.Xmlns + "a14", N.A14.NamespaceName), new XAttribute(XNamespace.Xmlns + "m", N.M.NamespaceName), Parse(latex));

    List<XElement> Seq(string until)
    {
        var l = new List<XElement>();
        while (i < s.Length)
        {
            if (until != null && string.CompareOrdinal(s, i, until, 0, until.Length) == 0) return l;
            if (s[i] is '}' or '&' && until != null) return l;
            if (until != null && s[i] == '\\' && i + 1 < s.Length && (s[i + 1] == '\\' || string.CompareOrdinal(s, i, "\\end", 0, 4) == 0 || string.CompareOrdinal(s, i, "\\right", 0, 6) == 0 && !Letter(i + 6))) return l;
            var a = Atom();
            if (a == null) continue;
            l.Add(Scripts(a));
        }
        return l;
    }

    bool Letter(int k) => k < s.Length && char.IsLetter(s[k]);
    void Skip() { while (i < s.Length && s[i] == ' ') i++; }

    XElement Scripts(XElement a)
    {
        XElement sub = null, sup = null;
        while (true)
        {
            Skip();
            if (i < s.Length && s[i] == '_' && sub == null) { i++; sub = E("sub", Arg()); }
            else if (i < s.Length && s[i] == '^' && sup == null) { i++; sup = E("sup", Arg()); }
            else break;
        }
        if (a.Name == N.M + "nary") { a.Element(N.M + "sub").ReplaceWith(sub ?? E("sub")); a.Element(N.M + "sup").ReplaceWith(sup ?? E("sup")); var b = Atom(); if (b != null) a.Element(N.M + "e").Add(Scripts(b)); return a; }
        if (a.Name == N.M + "func") { if (sub != null || sup != null) { var f = a.Element(N.M + "fName"); var inner = f.Elements().ToArray(); f.ReplaceNodes(Wrap(inner, sub, sup)); } var b = Atom(); if (b != null) a.Element(N.M + "e").Add(Scripts(b)); return a; }
        return sub == null && sup == null ? a : Wrap(new[] { a }, sub, sup);
    }

    static XElement Wrap(XElement[] b, XElement sub, XElement sup) => sub != null && sup != null ? E("sSubSup", E("e", b), sub, sup) : sub != null ? E("sSub", E("e", b), sub) : E("sSup", E("e", b), sup);

    object[] Arg()
    {
        Skip();
        if (i >= s.Length) return Array.Empty<object>();
        if (s[i] == '{') { i++; var l = Seq("}"); if (i < s.Length && s[i] == '}') i++; return l.ToArray(); }
        var a = Atom();
        return a == null ? Array.Empty<object>() : new object[] { a };
    }

    string Word() { int b = i; while (i < s.Length && char.IsLetter(s[i])) i++; if (i == b && i < s.Length) i++; return s.Substring(b, i - b); }
    string Raw() { Skip(); if (i >= s.Length || s[i] != '{') return ""; int e = s.IndexOf('}', i); if (e < 0) e = s.Length; var t = s.Substring(i + 1, e - i - 1); i = Math.Min(s.Length, e + 1); return t; }
    string Delim() { Skip(); if (i >= s.Length) return ""; if (s[i] == '\\') { i++; return Word() switch { "{" => "{", "}" => "}", "langle" => "⟨", "rangle" => "⟩", "|" => "‖", _ => "" }; } var c = s[i++]; return c == '.' ? "" : c.ToString(); }

    XElement Atom()
    {
        Skip();
        if (i >= s.Length) return null;
        char c = s[i];
        if (c == '{') { var a = Arg(); return a.Length == 1 ? (XElement)a[0] : E("box", E("e", a)); }
        if (c is '}' or '&' or '_' or '^') { i++; return null; }
        if (c != '\\')
        {
            if (char.IsDigit(c)) { int b = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; return Run(s.Substring(b, i - b), true); }
            i++;
            return Run(c.ToString(), !char.IsLetter(c));
        }
        i++;
        var w = Word();
        switch (w)
        {
            case "\\": return null;
            case "frac": { var a = Arg(); return E("f", E("num", a), E("den", Arg())); }
            case "binom": { var a = Arg(); return E("d", E("e", E("f", E("fPr", Val("type", "noBar")), E("num", a), E("den", Arg())))); }
            case "sqrt":
                Skip();
                if (i < s.Length && s[i] == '[') { i++; var d = Seq("]"); i++; return E("rad", E("deg", d), E("e", Arg())); }
                return E("rad", E("radPr", Val("degHide", "1")), E("deg"), E("e", Arg()));
            case "text": case "mathrm": return Run(Raw(), true);
            case "overline": case "bar": return E("bar", E("barPr", Val("pos", "top")), E("e", Arg()));
            case "underline": return E("bar", E("barPr", Val("pos", "bot")), E("e", Arg()));
            case "lim": { Skip(); if (i < s.Length && s[i] == '_') { i++; return E("func", E("fName", E("limLow", E("e", Run("lim", true)), E("lim", Arg()))), E("e")); } return Run("lim", true); }
            case "left": { var b = Delim(); var l = Seq("\\right"); if (i < s.Length) i += 6; var e = Delim(); return E("d", E("dPr", Val("begChr", b), Val("endChr", e)), E("e", l)); }
            case "begin":
                {
                    var env = Raw();
                    var rows = new List<XElement>();
                    var row = E("mr");
                    while (i < s.Length && string.CompareOrdinal(s, i, "\\end", 0, 4) != 0)
                    {
                        row.Add(E("e", Seq("&")));
                        if (i < s.Length && s[i] == '&') { i++; continue; }
                        rows.Add(row); row = E("mr");
                        if (i + 1 < s.Length && s[i] == '\\' && s[i + 1] == '\\') i += 2; else if (i < s.Length && s[i] == '}') i++;
                    }
                    if (row.HasElements) rows.Add(row);
                    if (i < s.Length) { i += 4; Raw(); }
                    if (env == "cases") return E("d", E("dPr", Val("begChr", "{"), Val("endChr", "")), E("e", E("eqArr", rows.Select(r => E("e", r.Elements().SelectMany(x => x.Elements()))))));
                    int n = rows.Count == 0 ? 1 : rows.Max(r => r.Elements().Count());
                    var m = E("m", E("mPr", E("mcs", E("mc", E("mcPr", Val("count", n.ToString(X.Inv)), Val("mcJc", "center"))))), rows);
                    return env switch { "pmatrix" => E("d", E("e", m)), "bmatrix" => E("d", E("dPr", Val("begChr", "["), Val("endChr", "]")), E("e", m)), "vmatrix" => E("d", E("dPr", Val("begChr", "|"), Val("endChr", "|")), E("e", m)), _ => m };
                }
        }
        if (Nary.TryGetValue(w, out var n2)) return E("nary", E("naryPr", Val("chr", n2), Val("limLoc", w.EndsWith("int", StringComparison.Ordinal) ? "subSup" : "undOvr")), E("sub"), E("sup"), E("e"));
        if (Array.IndexOf(Funcs, w) >= 0) return E("func", E("fName", Run(w, true)), E("e"));
        if (Accents.TryGetValue(w, out var ac)) return E("acc", E("accPr", Val("chr", ac)), E("e", Arg()));
        return Run(Symbols.TryGetValue(w, out var sy) ? sy : w, !(sy?.Length == 1 && char.IsLetter(sy[0])));
    }

    /// <summary>Turns Office Math back into the notation understood by Parse.</summary>
    public static string ToLatex(XElement e)
    {
        if (e == null) return "";
        string In(string n) => ToLatex(e.Element(N.M + n));
        string All() => string.Concat(e.Elements().Where(x => x.Name.Namespace == N.M).Select(ToLatex));
        switch (e.Name.LocalName)
        {
            case "r": return string.Concat(e.Elements(N.M + "t").SelectMany(t => t.Value).Select(c => Symbols.FirstOrDefault(p => p.Value.Length == 1 && p.Value[0] == c && char.IsLetter(p.Key[0])).Key is string k ? "\\" + k + " " : c.ToString()));
            case "f": return "\\frac{" + In("num") + "}{" + In("den") + "}";
            case "sSup": return "{" + In("e") + "}^{" + In("sup") + "}";
            case "sSub": return "{" + In("e") + "}_{" + In("sub") + "}";
            case "sSubSup": return "{" + In("e") + "}_{" + In("sub") + "}^{" + In("sup") + "}";
            case "rad": return e.Element(N.M + "deg")?.HasElements == true ? "\\sqrt[" + In("deg") + "]{" + In("e") + "}" : "\\sqrt{" + In("e") + "}";
            case "nary": { var ch = Chr(e.Element(N.M + "naryPr"), "chr", "∫"); return "\\" + (Nary.FirstOrDefault(p => p.Value == ch).Key ?? "int") + "_{" + In("sub") + "}^{" + In("sup") + "}{" + In("e") + "}"; }
            case "d": { var pr = e.Element(N.M + "dPr"); string b = Chr(pr, "begChr", "("), c = Chr(pr, "endChr", ")"); string Q(string v) => v.Length == 0 ? "." : v is "{" or "}" ? "\\" + v : v; return "\\left" + Q(b) + string.Join("|", e.Elements(N.M + "e").Select(ToLatex)) + "\\right" + Q(c); }
            case "func": return In("fName") + "{" + In("e") + "}";
            case "fName": { var t = All(); return Array.IndexOf(Funcs, t) >= 0 ? "\\" + t + " " : t; }
            case "limLow": return "\\lim_{" + In("lim") + "}";
            case "bar": return "\\overline{" + In("e") + "}";
            case "acc": { var ch = Chr(e.Element(N.M + "accPr"), "chr", "̂"); return "\\" + (Accents.FirstOrDefault(p => p.Value == ch).Key ?? "hat") + "{" + In("e") + "}"; }
            case "m": return "\\begin{matrix}" + string.Join("\\\\", e.Elements(N.M + "mr").Select(r => string.Join("&", r.Elements(N.M + "e").Select(ToLatex)))) + "\\end{matrix}";
            case "eqArr": return "\\begin{matrix}" + string.Join("\\\\", e.Elements(N.M + "e").Select(ToLatex)) + "\\end{matrix}";
            default: return e.Name.LocalName.EndsWith("Pr", StringComparison.Ordinal) ? "" : All();
        }
    }

    static string Chr(XElement pr, string name, string def) { var c = pr.El(N.M + name); return c == null ? def : c.Str(N.M + "val") ?? ""; }
}
