namespace Hakushi;

static class ColorMath
{
    public static Color Hex(string s)
    {
        s = (s ?? "000000").TrimStart('#');
        return uint.TryParse(s, NumberStyles.HexNumber, X.Inv, out var v) ? Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v) : Colors.Black;
    }

    public static string Hex(Color c) => c.R.ToString("X2", X.Inv) + c.G.ToString("X2", X.Inv) + c.B.ToString("X2", X.Inv);

    public static void ToHsl(Color c, out double h, out double s, out double l)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        l = (max + min) / 2;
        if (d < 1e-9) { h = s = 0; return; }
        s = l > .5 ? d / (2 - max - min) : d / (max + min);
        h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        h /= 6;
    }

    public static Color FromHsl(double h, double s, double l, byte a = 255)
    {
        s = Clamp(s); l = Clamp(l); h -= Math.Floor(h);
        double q = l < .5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        double F(double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            return t < 1 / 6.0 ? p + (q - p) * 6 * t : t < .5 ? q : t < 2 / 3.0 ? p + (q - p) * (2 / 3.0 - t) * 6 : p;
        }
        return Color.FromArgb(a, B(F(h + 1 / 3.0)), B(F(h)), B(F(h - 1 / 3.0)));
    }

    public static double Clamp(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
    public static byte B(double v) => (byte)Math.Round(Clamp(v) * 255);
    public static double ToLin(byte c) { double v = c / 255.0; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
    public static byte FromLin(double v) { v = Clamp(v); return B(v <= .0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - .055); }
    public static Color Map(Color c, Func<double, double> f) => Color.FromArgb(c.A, FromLin(f(ToLin(c.R))), FromLin(f(ToLin(c.G))), FromLin(f(ToLin(c.B))));
    public static double Luminance(Color c) => .2126 * ToLin(c.R) + .7152 * ToLin(c.G) + .0722 * ToLin(c.B);
    public static double Contrast(Color a, Color b) { double x = Luminance(a), y = Luminance(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }
    public static Color Mix(Color a, Color b, double t) => Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}

/// <summary>Resolves theme, colour map and placeholder inheritance for one slide, layout or master.</summary>
sealed class Ctx
{
    public readonly Deck Deck;
    public readonly Part Part, Layout, Master, Theme;
    readonly Dictionary<string, string> map = new();
    readonly Dictionary<string, XElement> scheme = new();

    public Ctx(Deck deck, Part part)
    {
        Deck = deck; Part = part;
        var k = deck.Pkg;
        switch (part.Root.Name.LocalName)
        {
            case "sld": Layout = k.TargetOfType(part, "slideLayout"); Master = k.TargetOfType(Layout, "slideMaster"); break;
            case "sldLayout": Master = k.TargetOfType(part, "slideMaster"); break;
            case "notes": Master = k.TargetOfType(part, "notesMaster"); break;
        }
        Theme = k.TargetOfType(Master ?? part, "theme") ?? k.TargetOfType(deck.Pres, "theme");
        var m = Master?.Root.Element(N.P + "clrMap") ?? part.Root.Element(N.P + "clrMap");
        if (m != null) foreach (var a in m.Attributes()) map[a.Name.LocalName] = a.Value;
        foreach (var p in new[] { Layout, part })
            if (p?.Root.At(N.P + "clrMapOvr", N.A + "overrideClrMapping") is XElement o)
                foreach (var a in o.Attributes()) map[a.Name.LocalName] = a.Value;
        var cs = Theme?.Root.At(N.A + "themeElements", N.A + "clrScheme");
        if (cs != null) foreach (var e in cs.Elements()) scheme[e.Name.LocalName] = e.Elements().FirstOrDefault();
    }

    public XElement ThemeElements => Theme?.Root.Element(N.A + "themeElements");

    public Color Scheme(string name, Color? ph = null)
    {
        if (name == "phClr") return ph ?? Colors.Black;
        if (map.TryGetValue(name, out var m)) name = m;
        else if (name == "tx1") name = "dk1"; else if (name == "bg1") name = "lt1"; else if (name == "tx2") name = "dk2"; else if (name == "bg2") name = "lt2";
        return scheme.TryGetValue(name, out var e) && e != null ? Clr(e) : Colors.Black;
    }

    static bool IsClr(XElement e) => e.Name.LocalName.EndsWith("Clr", StringComparison.Ordinal);

    /// <summary>First colour child of the element, resolved.</summary>
    public Color? ClrIn(XElement host, Color? ph = null)
    {
        var e = host?.Elements().FirstOrDefault(IsClr);
        return e == null ? null : Clr(e, ph);
    }

    public Color Clr(XElement e, Color? ph = null)
    {
        Color c;
        switch (e.Name.LocalName)
        {
            case "srgbClr": c = ColorMath.Hex(e.Str("val")); break;
            case "schemeClr": c = Scheme(e.Str("val"), ph); break;
            case "sysClr": c = ColorMath.Hex(e.Str("lastClr") ?? (e.Str("val") == "window" ? "FFFFFF" : "000000")); break;
            case "prstClr":
                var n = e.Str("val") ?? "black";
                n = n.StartsWith("dk", StringComparison.Ordinal) ? "dark" + n.Substring(2) : n.StartsWith("lt", StringComparison.Ordinal) ? "light" + n.Substring(2) : n.StartsWith("med", StringComparison.Ordinal) && !n.StartsWith("medium", StringComparison.Ordinal) ? "medium" + n.Substring(3) : n;
                try { c = (Color)ColorConverter.ConvertFromString(n.Replace("grey", "gray").Replace("Grey", "Gray")); } catch (FormatException) { c = Colors.Black; }
                break;
            case "scrgbClr": c = Color.FromRgb(ColorMath.FromLin(e.Num("r") / 1e5), ColorMath.FromLin(e.Num("g") / 1e5), ColorMath.FromLin(e.Num("b") / 1e5)); break;
            case "hslClr": c = ColorMath.FromHsl(e.Num("hue") / 21600000, e.Num("sat") / 1e5, e.Num("lum") / 1e5); break;
            default: c = Colors.Black; break;
        }
        foreach (var t in e.Elements())
        {
            double v = t.Num("val") / 1e5, h, s, l;
            switch (t.Name.LocalName)
            {
                case "alpha": c.A = ColorMath.B(v); break;
                case "alphaMod": c.A = ColorMath.B(c.A / 255.0 * v); break;
                case "alphaOff": c.A = ColorMath.B(c.A / 255.0 + v); break;
                case "shade": c = ColorMath.Map(c, x => x * v); break;
                case "tint": c = ColorMath.Map(c, x => x * v + 1 - v); break;
                case "lumMod":
                case "lumOff":
                case "lum":
                case "satMod":
                case "satOff":
                case "sat":
                case "hueMod":
                case "hueOff":
                case "hue":
                    ColorMath.ToHsl(c, out h, out s, out l);
                    switch (t.Name.LocalName)
                    {
                        case "lumMod": l *= v; break;
                        case "lumOff": l += v; break;
                        case "lum": l = v; break;
                        case "satMod": s *= v; break;
                        case "satOff": s += v; break;
                        case "sat": s = v; break;
                        case "hueMod": h *= v; break;
                        case "hueOff": h += t.Num("val") / 21600000; break;
                        case "hue": h = t.Num("val") / 21600000; break;
                    }
                    c = ColorMath.FromHsl(h, s, l, c.A); break;
                case "inv": c = ColorMath.Map(c, x => 1 - x); break;
                case "gray": var g = ColorMath.FromLin(ColorMath.Luminance(c)); c = Color.FromArgb(c.A, g, g, g); break;
                case "comp": ColorMath.ToHsl(c, out h, out s, out l); c = ColorMath.FromHsl(h + .5, s, l, c.A); break;
            }
        }
        return c;
    }

    public string ThemeFont(string face)
    {
        if (string.IsNullOrEmpty(face) || face[0] != '+') return face;
        var f = ThemeElements.At(N.A + "fontScheme", N.A + (face.StartsWith("+mj", StringComparison.Ordinal) ? "majorFont" : "minorFont"));
        var k = face.EndsWith("-ea", StringComparison.Ordinal) ? "ea" : face.EndsWith("-cs", StringComparison.Ordinal) ? "cs" : "latin";
        var t = f.El(N.A + k).Str("typeface");
        if (string.IsNullOrEmpty(t) && k == "ea") t = f?.Elements(N.A + "font").FirstOrDefault(x => x.Str("script") == "Jpan").Str("typeface");
        return t;
    }

    // ---- placeholders --------------------------------------------------------

    public static XElement Ph(XElement shape)
    {
        var nv = shape?.Elements().FirstOrDefault(e => e.Name.Namespace == N.P && e.Name.LocalName.StartsWith("nv", StringComparison.Ordinal));
        return nv.At(N.P + "nvPr", N.P + "ph");
    }

    public static string PhType(XElement shape) { var p = Ph(shape); return p == null ? null : p.Str("type") ?? "obj"; }

    static bool SameKind(string a, string b) => a == b || (a is "title" or "ctrTitle" && b is "title" or "ctrTitle");

    static string MasterKind(string t) => t switch { "title" or "ctrTitle" => "title", "dt" or "ftr" or "sldNum" or "hdr" or "sldImg" => t, _ => "body" };

    XElement InLayout(XElement ph)
    {
        if (Layout == null) return null;
        var list = Layout.Root.At(N.P + "cSld", N.P + "spTree").Elements().Where(e => Ph(e) != null).ToList();
        string idx = ph.Str("idx") ?? "0", type = ph.Str("type") ?? "obj";
        return (type is "title" or "ctrTitle" or "dt" or "ftr" or "sldNum" ? null : list.FirstOrDefault(e => (Ph(e).Str("idx") ?? "0") == idx && !(Ph(e).Str("type") is "title" or "ctrTitle" or "dt" or "ftr" or "sldNum")))
            ?? list.FirstOrDefault(e => SameKind(Ph(e).Str("type") ?? "obj", type));
    }

    XElement InMaster(string type)
    {
        var k = MasterKind(type);
        return Master?.Root.At(N.P + "cSld", N.P + "spTree").Elements().FirstOrDefault(e => Ph(e) is XElement p && MasterKind(p.Str("type") ?? "obj") == k);
    }

    /// <summary>The shape followed by the layout and master shapes it inherits from.</summary>
    public List<XElement> Chain(XElement shape)
    {
        var l = new List<XElement> { shape };
        var ph = Ph(shape);
        if (ph == null) return l;
        var inLay = InLayout(ph);
        if (inLay != null) l.Add(inLay);
        var m = InMaster(inLay != null && ph.Str("type") == null ? Ph(inLay).Str("type") ?? "obj" : ph.Str("type") ?? "obj");
        if (m != null && m != shape) l.Add(m);
        return l;
    }

    /// <summary>List style sources from weakest to strongest.</summary>
    public List<XElement> TextStyles(XElement shape, List<XElement> chain)
    {
        var l = new List<XElement> { Deck.Pres.Root.Element(N.P + "defaultTextStyle") };
        var type = PhType(shape);
        var tx = (Master ?? Part).Root.Element(N.P + "txStyles");
        if (Part.Root.Name.LocalName is "notes" or "notesMaster") l.Add((Master ?? Part).Root.Element(N.P + "notesStyle"));
        else if (type != null) l.Add(tx.El(N.P + (MasterKind(type) switch { "title" => "titleStyle", "body" => "bodyStyle", _ => "otherStyle" })));
        for (int i = chain.Count - 1; i >= 0; i--) l.Add(chain[i].At(N.P + "txBody", N.A + "lstStyle"));
        l.RemoveAll(e => e == null);
        return l;
    }
}

enum Bullet { None, Char, Auto, Picture }

/// <summary>Effective paragraph formatting.</summary>
sealed class ParaProps
{
    public string Align = "l", BulletChar, AutoType, BulletFont;
    public double MarL, Indent, MarR, LnPct = 1, LnPts, BefPts, BefPct, AftPts, AftPct, BuPct = 1, BuPts, DefTab = 96;
    public int AutoStart = 1, Level;
    public bool Rtl;
    public Bullet Bullet;
    public XElement BulletClr, BulletBlip;
    public List<KeyValuePair<double, string>> Tabs;

    public void Apply(XElement p)
    {
        if (p == null) return;
        Align = p.Str("algn") ?? Align;
        MarL = p.Px("marL", MarL); MarR = p.Px("marR", MarR); Indent = p.Px("indent", Indent); DefTab = p.Px("defTabSz", DefTab);
        Rtl = p.Bool("rtl", Rtl);
        foreach (var e in p.Elements())
            switch (e.Name.LocalName)
            {
                case "lnSpc": Spacing(e, ref LnPct, ref LnPts, 1); break;
                case "spcBef": Spacing(e, ref BefPct, ref BefPts, 0); break;
                case "spcAft": Spacing(e, ref AftPct, ref AftPts, 0); break;
                case "buNone": Bullet = Bullet.None; break;
                case "buChar": Bullet = Bullet.Char; BulletChar = e.Str("char"); break;
                case "buAutoNum": Bullet = Bullet.Auto; AutoType = e.Str("type"); AutoStart = e.Int("startAt", 1); break;
                case "buBlip": Bullet = Bullet.Picture; BulletBlip = e.Element(N.A + "blip"); break;
                case "buFont": BulletFont = e.Str("typeface"); break;
                case "buFontTx": BulletFont = null; break;
                case "buClr": BulletClr = e; break;
                case "buClrTx": BulletClr = null; break;
                case "buSzPct": BuPct = e.Num("val", 1e5) / 1e5; BuPts = 0; break;
                case "buSzPts": BuPts = e.Num("val") / 100; break;
                case "buSzTx": BuPct = 1; BuPts = 0; break;
                case "tabLst": Tabs = e.Elements().Select(t => new KeyValuePair<double, string>(t.Px("pos"), t.Str("algn") ?? "l")).OrderBy(t => t.Key).ToList(); break;
            }
    }

    static void Spacing(XElement e, ref double pct, ref double pts, double def)
    {
        var a = e.Element(N.A + "spcPct");
        if (a != null) { pct = a.Num("val", 1e5) / 1e5; pts = 0; return; }
        var b = e.Element(N.A + "spcPts");
        if (b != null) { pts = b.Num("val") / 100 * 96 / 72; pct = def; }
    }
}

/// <summary>Effective character formatting.</summary>
sealed class RunProps
{
    public double Size = 18, Baseline, Spacing;
    public bool Bold, Italic;
    public string Underline = "none", Strike = "noStrike", Cap = "none", Latin, Ea, Sym, Lang;
    public XElement Fill, Line, Highlight, Effects, Link, UFill;

    public RunProps Clone() => (RunProps)MemberwiseClone();

    public RunProps Apply(XElement r)
    {
        if (r == null) return this;
        if (r.Attribute("sz") != null) Size = r.Num("sz") / 100;
        Bold = r.Bool("b", Bold); Italic = r.Bool("i", Italic);
        Underline = r.Str("u") ?? Underline; Strike = r.Str("strike") ?? Strike; Cap = r.Str("cap") ?? Cap; Lang = r.Str("lang") ?? Lang;
        if (r.Attribute("baseline") != null) Baseline = r.Num("baseline") / 1e5;
        if (r.Attribute("spc") != null) Spacing = r.Num("spc") / 100;
        foreach (var e in r.Elements())
            switch (e.Name.LocalName)
            {
                case "solidFill": case "gradFill": case "noFill": case "blipFill": case "pattFill": Fill = e; break;
                case "ln": Line = e; break;
                case "highlight": Highlight = e; break;
                case "effectLst": Effects = e; break;
                case "latin": Latin = e.Str("typeface") ?? Latin; break;
                case "ea": Ea = e.Str("typeface") ?? Ea; break;
                case "sym": Sym = e.Str("typeface"); break;
                case "hlinkClick": Link = e; break;
                case "uFill": UFill = e; break;
            }
        return this;
    }
}

/// <summary>Text style sources of one text body; caches the result per level.</summary>
sealed class TextEnv
{
    public readonly Ctx Ctx;
    readonly List<XElement> sources;
    readonly XElement fontRef;
    readonly Action<RunProps> tweak;

    public TextEnv(Ctx ctx, List<XElement> sources, XElement fontRef = null, Action<RunProps> tweak = null) { Ctx = ctx; this.sources = sources; this.fontRef = fontRef; this.tweak = tweak; }

    static IEnumerable<XElement> LevelProps(XElement src, int lvl)
    {
        yield return src.Element(N.A + "defPPr");
        yield return src.Element(N.A + ("lvl" + (lvl + 1).ToString(X.Inv) + "pPr"));
    }

    public ParaProps Para(XElement p)
    {
        var pPr = p?.Element(N.A + "pPr");
        var r = new ParaProps { Level = Math.Min(8, pPr.Int("lvl")) };
        foreach (var s in sources) foreach (var l in LevelProps(s, r.Level)) r.Apply(l);
        r.Apply(pPr);
        return r;
    }

    /// <summary>Formatting of a level before the run's own properties.</summary>
    public RunProps Base(int level)
    {
        var r = new RunProps();
        bool styled = false;
        foreach (var s in sources)
        {
            if (!styled && fontRef != null && s.Parent?.Name == N.P + "txBody") { ApplyRef(r); styled = true; }
            foreach (var l in LevelProps(s, level)) r.Apply(l.El(N.A + "defRPr"));
        }
        if (!styled && fontRef != null) ApplyRef(r);
        tweak?.Invoke(r);
        return r;
    }

    void ApplyRef(RunProps r)
    {
        var idx = fontRef.Str("idx");
        if (idx is "major" or "minor") { var t = idx == "major" ? "+mj" : "+mn"; r.Latin = t + "-lt"; r.Ea = t + "-ea"; }
        if (fontRef.Elements().Any()) r.Fill = new XElement(N.A + "solidFill", fontRef.Elements().First());
    }

    public RunProps Run(int level, XElement rPr) => Base(level).Apply(rPr);
}
