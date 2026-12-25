using System.Windows.Media.TextFormatting;

namespace Hakushi;

/// <summary>Effective a:bodyPr values.</summary>
sealed class BodyProps
{
    public double L = 9.6, T = 4.8, R = 9.6, B = 4.8, FontScale = 1, LnReduce, ColSpace, Rot;
    public string Anchor = "t", Vert = "horz", Wrap = "square", Fit = "none";
    public bool AnchorCtr;
    public int Cols = 1;
    public XElement Warp;

    public bool Vertical => Vert != "horz";
    public bool Upright => Vert is "eaVert" or "mongolianVert" or "wordArtVert" or "wordArtVertRtl";

    public static BodyProps From(IEnumerable<XElement> weakestFirst)
    {
        var p = new BodyProps();
        foreach (var e in weakestFirst)
        {
            if (e == null) continue;
            p.L = e.Px("lIns", p.L); p.T = e.Px("tIns", p.T); p.R = e.Px("rIns", p.R); p.B = e.Px("bIns", p.B);
            p.Anchor = e.Str("anchor") ?? p.Anchor; p.Vert = e.Str("vert") ?? p.Vert; p.Wrap = e.Str("wrap") ?? p.Wrap;
            p.AnchorCtr = e.Bool("anchorCtr", p.AnchorCtr); p.Cols = Math.Max(1, e.Int("numCol", p.Cols)); p.ColSpace = e.Px("spcCol", p.ColSpace);
            if (e.Attribute("rot") != null) p.Rot = e.Num("rot") / 60000;
            if (e.Element(N.A + "noAutofit") != null) { p.Fit = "none"; p.FontScale = 1; p.LnReduce = 0; }
            if (e.Element(N.A + "spAutoFit") != null) { p.Fit = "shape"; p.FontScale = 1; p.LnReduce = 0; }
            if (e.Element(N.A + "normAutofit") is XElement n) { p.Fit = "text"; p.FontScale = n.Num("fontScale", 1e5) / 1e5; p.LnReduce = n.Num("lnSpcReduction") / 1e5; }
            if (e.Element(N.A + "prstTxWarp") is XElement w) p.Warp = w.Str("prst") == "textNoShape" ? null : w;
        }
        return p;
    }
}

/// <summary>Something drawn inside a line as a single character.</summary>
abstract class InlineBox
{
    public double Width, Ascent, Descent;
    public abstract void Draw(DrawingContext dc, Point baseline);
}

static class Fonts2
{
    static readonly Dictionary<string, Typeface> faces = new();
    static readonly Dictionary<string, FontFamily> families = new();

    public static FontFamily Family(string name)
    {
        if (string.IsNullOrEmpty(name)) name = "Yu Gothic UI";
        if (!families.TryGetValue(name, out var f)) families[name] = f = new FontFamily(name.Replace(",", " ") + ", Yu Gothic UI, Segoe UI, Segoe UI Symbol, Segoe UI Emoji");
        return f;
    }

    public static Typeface Face(string name, bool bold, bool italic)
    {
        var k = name + (bold ? "|b" : "|") + (italic ? "i" : "");
        if (!faces.TryGetValue(k, out var t)) faces[k] = t = new Typeface(Family(name), italic ? FontStyles.Italic : FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        return t;
    }

    public static bool IsEa(char c) => c >= '⺀' && c < 'ﬀ' && !(c >= '\uD800' && c < '') || c >= '︰' && c < '﹐' || c >= '＀' && c < '￰' || c >= '①' && c < '─' || c is '…' or '‥' or '※' or '→' or '←' or '↑' or '↓' or '■' or '□' or '●' or '○' or '◎' or '◆' or '◇' or '★' or '☆' or '▲' or '△' or '▼' or '▽' or '〒' or '×' or '÷' or '±' or '°';
}

sealed class RProps : TextRunProperties
{
    public Typeface Face; public double Size; public Brush Fore, Back; public TextDecorationCollection Deco; public BaselineAlignment Align = BaselineAlignment.Baseline;
    public override Typeface Typeface => Face;
    public override double FontRenderingEmSize => Size;
    public override double FontHintingEmSize => Size;
    public override TextDecorationCollection TextDecorations => Deco;
    public override Brush ForegroundBrush => Fore;
    public override Brush BackgroundBrush => Back;
    public override CultureInfo CultureInfo => CultureInfo.CurrentUICulture;
    public override TextEffectCollection TextEffects => null;
    public override BaselineAlignment BaselineAlignment => Align;
}

sealed class PProps : TextParagraphProperties
{
    public RProps Def; public bool Just, RtlFlow, Nowrap; public double Tab; public IList<TextTabProperties> TabList;
    public override FlowDirection FlowDirection => RtlFlow ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    public override TextAlignment TextAlignment => Just ? TextAlignment.Justify : TextAlignment.Left;
    public override double LineHeight => 0;
    public override bool FirstLineInParagraph => false;
    public override TextRunProperties DefaultTextRunProperties => Def;
    public override TextWrapping TextWrapping => Nowrap ? TextWrapping.NoWrap : TextWrapping.Wrap;
    public override TextMarkerProperties TextMarkerProperties => null;
    public override double Indent => 0;
    public override double DefaultIncrementalTab => Tab > 1 ? Tab : 96;
    public override IList<TextTabProperties> Tabs => TabList;
}

sealed class BoxRun : TextEmbeddedObject
{
    readonly InlineBox box; readonly RProps props; readonly bool restrain;
    readonly CharacterBufferReference buf = new("\uFFFC", 0);
    public BoxRun(InlineBox b, RProps p, bool restrain) { box = b; props = p; this.restrain = restrain; }
    public override LineBreakCondition BreakBefore => restrain ? LineBreakCondition.BreakRestrained : LineBreakCondition.BreakPossible;
    public override LineBreakCondition BreakAfter => restrain ? LineBreakCondition.BreakRestrained : LineBreakCondition.BreakPossible;
    public override bool HasFixedSize => true;
    public override TextEmbeddedObjectMetrics Format(double remaining) => new(Math.Max(0, box.Width), box.Ascent + box.Descent, box.Ascent);
    public override Rect ComputeBoundingBox(bool rightToLeft, bool sideways) => new(0, -box.Ascent, Math.Max(0, box.Width), box.Ascent + box.Descent);
    public override void Draw(DrawingContext dc, Point origin, bool rightToLeft, bool sideways) => box.Draw(dc, origin);
    public override CharacterBufferReference CharacterBufferReference => buf;
    public override int Length => 1;
    public override TextRunProperties Properties => props;
}

/// <summary>One character drawn on its own: used for letter spacing and upright vertical text.</summary>
sealed class CharBox : InlineBox
{
    readonly string s; readonly RProps p; readonly int turn; readonly FormattedText ft;

    public CharBox(string s, RProps p, double spacing, bool upright)
    {
        this.s = s; this.p = p;
        ft = new FormattedText(s, X.Inv, FlowDirection.LeftToRight, p.Face, p.Size, p.Fore ?? Brushes.Transparent, 1);
        if (p.Deco != null) ft.SetTextDecorations(p.Deco);
        double lineH = ft.Height;
        Ascent = ft.Baseline; Descent = lineH - ft.Baseline;
        char c = s[0];
        bool rotate = "ー〜～…‥（）「」『』【】〔〕［］｛｝〈〉《》＝－―｜：；".IndexOf(c) >= 0;
        turn = !upright || !Fonts2.IsEa(c) || rotate ? 0 : "、。，．".IndexOf(c) >= 0 ? 2 : 1;
        Width = (turn > 0 ? p.Size : ft.WidthIncludingTrailingWhitespace) + spacing;
    }

    public override void Draw(DrawingContext dc, Point o)
    {
        if (p.Back != null) dc.DrawRectangle(p.Back, null, new Rect(o.X, o.Y - Ascent, Width, Ascent + Descent));
        if (turn == 0) { dc.DrawText(ft, new Point(o.X, o.Y - ft.Baseline)); return; }
        // the whole line is turned clockwise, so the glyph is turned back around its cell centre
        double cx = o.X + p.Size / 2, cy = o.Y - p.Size * .38;
        dc.PushTransform(new RotateTransform(-90, cx, cy));
        double dx = turn == 2 ? p.Size * .6 : 0, dy = turn == 2 ? -p.Size * .6 : 0;
        dc.DrawText(ft, new Point(cx - ft.WidthIncludingTrailingWhitespace / 2 + dx, cy + p.Size * .38 - ft.Baseline + dy));
        dc.Pop();
    }
}

/// <summary>Formats a text body into lines. All public coordinates are in shape space.</summary>
sealed class TextLayout : IDisposable
{
    [ThreadStatic] static TextFormatter formatter;
    static TextFormatter Formatter => formatter ??= TextFormatter.Create(TextFormattingMode.Ideal);

    sealed class Span { public int Start, Len; public string Text; public RProps Props; public RunProps Run; public InlineBox Box; public bool Break; public XElement El; public double Spacing; public bool Single; }

    sealed class Para
    {
        public XElement El; public int Start, Len; public ParaProps P; public List<Span> Spans = new(); public RunProps First; public double FirstSize;
        public FormattedText Bullet; public ImageSource BulletImg; public double BulletSize, BulletX;
    }

    sealed class Line { public TextLine T; public Para Para; public int Start, Len; public double X, Y, Base, H, Width; public bool First; public int Col; }

    readonly TextEnv env;
    readonly BodyProps body;
    readonly List<Para> paras = new();
    readonly List<Line> lines = new();
    readonly Dictionary<Brush, Pen> outlines = new();
    readonly double scale, reduce;
    readonly int slideNo;
    readonly Func<XElement, Brush> brushOf;
    readonly Func<XElement, ImageSource> imageOf;
    Matrix map = Matrix.Identity, inv = Matrix.Identity;
    double areaW, areaH;

    /// <summary>Height and width the text needs, in layout direction.</summary>
    public double ContentHeight { get; private set; }
    public double ContentWidth { get; private set; }
    public int Length { get; private set; }
    public int ParaCount => paras.Count;
    public bool Overflows => ContentHeight > areaH + .5;

    public TextLayout(TextEnv env, XElement txBody, BodyProps body, Rect frame, int slideNo, Func<XElement, Brush> brushOf, Func<XElement, ImageSource> imageOf, double extraScale = 1, double extraReduce = 0)
    {
        this.env = env; this.body = body; this.slideNo = slideNo; this.brushOf = brushOf; this.imageOf = imageOf;
        scale = body.FontScale * extraScale; reduce = body.LnReduce + extraReduce;
        double l = body.L, t = body.T, r = body.R, b = body.B;
        if (l + r > frame.Width) { l = r = 0; }
        if (t + b > frame.Height) { t = b = Math.Max(0, (frame.Height - 1) / 2); }
        var inner = new Rect(frame.X + l, frame.Y + t, Math.Max(1, frame.Width - l - r), Math.Max(0, frame.Height - t - b));
        areaW = body.Vertical ? Math.Max(1, inner.Height) : inner.Width;
        areaH = body.Vertical ? inner.Width : inner.Height;
        Parse(txBody);
        Break();
        Place(inner);
    }

    // ---- reading -------------------------------------------------------------

    Brush ForeOf(RunProps r)
    {
        if (r.Link != null && r.Link.Str(N.R + "id") != null && !(r.Link.Str("action") ?? "").Contains("noaction")) return new SolidColorBrush(env.Ctx.Scheme("hlink"));
        if (r.Fill == null) return new SolidColorBrush(env.Ctx.Scheme("tx1"));
        return brushOf(r.Fill) ?? new SolidColorBrush(Colors.Transparent);
    }

    RProps Make(RunProps r, bool ea, double size)
    {
        var face = env.Ctx.ThemeFont(ea ? r.Ea ?? r.Latin : r.Latin ?? r.Ea);
        if (string.IsNullOrEmpty(face)) face = env.Ctx.ThemeFont(ea ? "+mn-ea" : "+mn-lt");
        var fore = ForeOf(r);
        if (fore.IsFrozen) fore = fore.Clone(); // identity of the brush connects glyphs to their outline
        var p = new RProps { Face = Fonts2.Face(face, r.Bold, r.Italic), Size = Math.Max(1, size), Fore = fore };
        if (r.Highlight != null && env.Ctx.ClrIn(r.Highlight) is Color hc) p.Back = new SolidColorBrush(hc);
        if (r.Baseline != 0) { p.Align = r.Baseline > 0 ? BaselineAlignment.Superscript : BaselineAlignment.Subscript; p.Size *= .667; }
        bool link = r.Link != null && r.Link.Str(N.R + "id") != null;
        if (r.Underline != "none" || r.Strike != "noStrike" || link)
        {
            p.Deco = new TextDecorationCollection();
            if (r.Underline != "none" || link)
            {
                var b = r.UFill?.Elements().FirstOrDefault() is XElement uf ? brushOf(uf) ?? fore : fore;
                var u = link && r.Underline == "none" ? "sng" : r.Underline;
                double w = Math.Max(1, p.Size / 18) * (u.Contains("eavy") ? 2 : 1);
                var pen = new Pen(b, w);
                if (u.StartsWith("dotDotDash", StringComparison.Ordinal)) pen.DashStyle = DashStyles.DashDotDot;
                else if (u.StartsWith("dotDash", StringComparison.Ordinal)) pen.DashStyle = DashStyles.DashDot;
                else if (u.StartsWith("dash", StringComparison.Ordinal)) pen.DashStyle = u.Contains("Long") ? new DashStyle(new double[] { 6, 3 }, 0) : DashStyles.Dash;
                else if (u.StartsWith("dott", StringComparison.Ordinal)) pen.DashStyle = DashStyles.Dot;
                else if (u.StartsWith("wav", StringComparison.Ordinal)) pen.DashStyle = new DashStyle(new double[] { 2, 1 }, 0);
                p.Deco.Add(new TextDecoration(TextDecorationLocation.Underline, pen, 0, TextDecorationUnit.FontRecommended, TextDecorationUnit.Pixel));
                if (u is "dbl" or "wavyDbl") p.Deco.Add(new TextDecoration(TextDecorationLocation.Underline, pen, w * 2, TextDecorationUnit.Pixel, TextDecorationUnit.Pixel));
            }
            if (r.Strike != "noStrike")
            {
                var pen = new Pen(fore, Math.Max(1, p.Size / 18));
                p.Deco.Add(new TextDecoration(TextDecorationLocation.Strikethrough, pen, r.Strike == "dblStrike" ? -pen.Thickness : 0, TextDecorationUnit.Pixel, TextDecorationUnit.Pixel));
                if (r.Strike == "dblStrike") p.Deco.Add(new TextDecoration(TextDecorationLocation.Strikethrough, pen, pen.Thickness, TextDecorationUnit.Pixel, TextDecorationUnit.Pixel));
            }
        }
        if (r.Line != null && r.Line.Element(N.A + "noFill") == null && X.FillOf(r.Line) is XElement lf && brushOf(lf) is Brush lb)
            outlines[fore] = new Pen(lb, Math.Max(.25, r.Line.Px("w", 1))) { LineJoin = PenLineJoin.Round };
        return p;
    }

    void Parse(XElement txBody)
    {
        int at = 0;
        var counters = new int[9];
        var kinds = new string[9];
        foreach (var pe in txBody.Elements(N.A + "p"))
        {
            var p = new Para { El = pe, Start = at, P = env.Para(pe) };
            var baseRun = env.Base(p.P.Level);
            int off = 0;
            foreach (var r in Txt.Runs(pe))
            {
                var rp = baseRun.Clone().Apply(r.Element(N.A + "rPr"));
                p.First ??= rp;
                double size = rp.Size * scale * 96 / 72;
                if (r.Name == N.A + "br") { p.Spans.Add(new Span { Start = off++, Len = 1, Break = true, Run = rp, Props = Make(rp, false, size), El = r }); continue; }
                if (Txt.IsMath(r))
                {
                    var props = Make(rp, false, size);
                    p.Spans.Add(new Span { Start = off++, Len = 1, Run = rp, Props = props, El = r, Box = MathLayout.Build(r, size, props.Fore) });
                    continue;
                }
                var text = r.Name == N.A + "fld" ? Txt.FieldText(r, slideNo) : Txt.RunText(r);
                int docLen = Txt.RunText(r).Length;
                if (text.Length == 0 || docLen == 0) continue;
                if (text.Length != docLen)
                {
                    // a field occupies its stored length; show the live value through a single box per character slot
                    text = text.Length > docLen ? text : text.PadRight(docLen, '\u200B');
                    if (text.Length > docLen)
                    {
                        var fp = Make(rp, text.Any(Fonts2.IsEa), size);
                        p.Spans.Add(new Span { Start = off, Len = 1, Run = rp, Props = fp, El = r, Box = new CharBox(text, fp, 0, false) });
                        for (int k = 1; k < docLen; k++) p.Spans.Add(new Span { Start = off + k, Len = 1, Run = rp, Props = fp, El = r, Text = "\u200B" });
                        off += docLen;
                        continue;
                    }
                }
                if (rp.Cap is "all" or "small") text = CapText(p, rp, text, size, ref off, r);
                else Segments(p, rp, text, size, ref off, r);
            }
            p.Len = off;
            var end = pe.Element(N.A + "endParaRPr");
            p.First ??= baseRun.Clone().Apply(end);
            p.FirstSize = p.First.Size * scale * 96 / 72;
            Number(p, counters, kinds);
            paras.Add(p);
            at += off + 1;
        }
        Length = Math.Max(0, at - 1);
    }

    string CapText(Para p, RunProps rp, string text, double size, ref int off, XElement r)
    {
        var up = text.ToUpperInvariant();
        if (rp.Cap == "all" || up.Length != text.Length) { Segments(p, rp, up.Length == text.Length ? up : text, size, ref off, r); return text; }
        int i = 0;
        while (i < text.Length)
        {
            bool low = char.IsLower(text[i]);
            int j = i;
            while (j < text.Length && char.IsLower(text[j]) == low) j++;
            Segments(p, rp, up.Substring(i, j - i), low ? size * .8 : size, ref off, r);
            i = j;
        }
        return text;
    }

    void Segments(Para p, RunProps rp, string text, double size, ref int off, XElement r)
    {
        RProps la = null, ea = null;
        double spacing = rp.Spacing * scale * 96 / 72;
        bool single = body.Upright || Math.Abs(spacing) > .01;
        int i = 0;
        while (i < text.Length)
        {
            bool e = Fonts2.IsEa(text[i]);
            int j = i + 1;
            while (j < text.Length && (Fonts2.IsEa(text[j]) == e || text[j] == ' ')) j++;
            var props = e ? ea ??= Make(rp, true, size) : la ??= Make(rp, false, size);
            p.Spans.Add(new Span { Start = off, Len = j - i, Text = text.Substring(i, j - i), Props = props, Run = rp, El = r, Spacing = spacing, Single = single && (e || Math.Abs(spacing) > .01) });
            off += j - i;
            i = j;
        }
    }

    void Number(Para p, int[] counters, string[] kinds)
    {
        int lv = p.P.Level;
        for (int i = lv + 1; i < 9; i++) { counters[i] = 0; kinds[i] = null; }
        if (p.P.Bullet != Bullet.Auto) { if (p.Len > 0 || p.P.Bullet != Bullet.None) { counters[lv] = 0; kinds[lv] = null; } }
        if (p.P.Bullet == Bullet.None || p.Len == 0) return;
        var clr = p.P.BulletClr != null && env.Ctx.ClrIn(p.P.BulletClr) is Color c ? new SolidColorBrush(c) : ForeOf(p.First);
        double size = Math.Max(1, p.P.BuPts > 0 ? p.P.BuPts * scale * 96 / 72 : p.FirstSize * p.P.BuPct);
        if (p.P.Bullet == Bullet.Picture) { p.BulletImg = imageOf(p.P.BulletBlip); p.BulletSize = size; return; }
        string s;
        string font = env.Ctx.ThemeFont(p.P.BulletFont);
        if (p.P.Bullet == Bullet.Auto)
        {
            var key = p.P.AutoType + p.P.AutoStart.ToString(X.Inv);
            if (kinds[lv] != key) { counters[lv] = p.P.AutoStart - 1; kinds[lv] = key; }
            s = AutoNumber(p.P.AutoType, ++counters[lv]);
        }
        else s = string.IsNullOrEmpty(p.P.BulletChar) ? "•" : p.P.BulletChar;
        if (string.IsNullOrEmpty(font)) font = env.Ctx.ThemeFont(p.First.Latin ?? "+mn-lt");
        bool sym = font is "Wingdings" or "Wingdings 2" or "Wingdings 3" or "Symbol" or "Webdings";
        if (sym) s = new string(s.Select(ch => ch < 0x100 ? (char)(0xF000 + ch) : ch).ToArray());
        p.Bullet = new FormattedText(s, X.Inv, FlowDirection.LeftToRight, Fonts2.Face(font, !sym && p.First.Bold, false), size, clr, 1);
    }

    static string Alpha(int n) { var s = ""; while (n > 0) { n--; s = (char)('a' + n % 26) + s; n /= 26; } return s; }

    static string Roman(int n)
    {
        int[] v = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
        string[] r = { "m", "cm", "d", "cd", "c", "xc", "l", "xl", "x", "ix", "v", "iv", "i" };
        var sb = new StringBuilder();
        for (int i = 0; i < v.Length; i++) while (n >= v[i]) { sb.Append(r[i]); n -= v[i]; }
        return sb.ToString();
    }

    static string Kanji(int n)
    {
        const string d = "〇一二三四五六七八九";
        if (n < 10) return d[n].ToString();
        if (n < 100) return (n / 10 > 1 ? d[n / 10].ToString() : "") + "十" + (n % 10 > 0 ? d[n % 10].ToString() : "");
        return string.Concat(n.ToString(X.Inv).Select(c => d[c - '0']));
    }

    public static string AutoNumber(string type, int n)
    {
        type ??= "arabicPeriod";
        if (type.StartsWith("circleNum", StringComparison.Ordinal)) return n is > 0 and <= 20 ? ((char)(0x2460 + n - 1)).ToString() : n.ToString(X.Inv);
        string s = type.StartsWith("alphaLc", StringComparison.Ordinal) ? Alpha(n) : type.StartsWith("alphaUc", StringComparison.Ordinal) ? Alpha(n).ToUpperInvariant()
            : type.StartsWith("romanLc", StringComparison.Ordinal) ? Roman(n) : type.StartsWith("romanUc", StringComparison.Ordinal) ? Roman(n).ToUpperInvariant()
            : type.StartsWith("ea1", StringComparison.Ordinal) ? Kanji(n) : n.ToString(X.Inv);
        if (type.StartsWith("arabicDb", StringComparison.Ordinal)) s = new string(s.Select(c => (char)(c + 0xFEE0)).ToArray());
        return type.EndsWith("ParenBoth", StringComparison.Ordinal) ? "(" + s + ")" : type.EndsWith("ParenR", StringComparison.Ordinal) ? s + ")" : type.EndsWith("Plain", StringComparison.Ordinal) ? s : s + (type is "arabicDbPeriod" or "ea1JpnChsDbPeriod" ? "．" : ".");
    }

    // ---- line breaking ---------------------------------------------------------

    sealed class Source : TextSource
    {
        readonly Para p; readonly bool upright;
        public Source(Para p, bool upright) { this.p = p; this.upright = upright; }

        public override TextRun GetTextRun(int i)
        {
            if (i >= p.Len) return new TextEndOfParagraph(1);
            foreach (var s in p.Spans)
            {
                if (i >= s.Start + s.Len) continue;
                if (s.Break) return new TextEndOfLine(1, s.Props);
                if (s.Box != null) return new BoxRun(s.Box, s.Props, false);
                int k = i - s.Start;
                if (s.Single && s.Text[k] != '\t' && s.Text[k] != ' ' || s.Single && s.Text[k] == ' ' && Math.Abs(s.Spacing) > .01)
                    return new BoxRun(new CharBox(s.Text[k].ToString(), s.Props, s.Spacing, upright), s.Props, !Fonts2.IsEa(s.Text[k]) && s.Text[k] != ' ');
                int len = s.Len - k;
                if (s.Single) { len = 0; while (k + len < s.Text.Length && s.Text[k + len] is ' ' or '\t') len++; }
                return new TextCharacters(s.Text, k, len, s.Props);
            }
            return new TextEndOfParagraph(1);
        }

        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int i) => new(0, new CultureSpecificCharacterBufferRange(CultureInfo.CurrentUICulture, CharacterBufferRange.Empty));
        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int i) => i;
    }

    void Break()
    {
        double colW = body.Cols > 1 ? Math.Max(10, (areaW - body.ColSpace * (body.Cols - 1)) / body.Cols) : areaW;
        bool nowrap = body.Wrap == "none";
        double y = 0, maxW = 0;
        int col = 0;
        for (int pi = 0; pi < paras.Count; pi++)
        {
            var p = paras[pi];
            var src = new Source(p, body.Upright);
            double left = p.P.MarL * scale, ind = p.P.Indent * scale, firstX = Math.Max(0, left + ind);
            double lineSz = p.FirstSize * 1.2;
            if (pi > 0) y += p.P.BefPts * scale * (1 - reduce) + p.P.BefPct * lineSz;
            if (p.Bullet != null || p.BulletImg != null)
            {
                p.BulletX = firstX;
                double bw = p.Bullet?.WidthIncludingTrailingWhitespace ?? p.BulletSize;
                firstX = Math.Max(firstX + bw + (ind < 0 ? 1 : p.FirstSize * .2), ind < 0 ? left : 0);
            }
            var endRun = Make(p.First, p.First.Lang == "ja-JP" && p.Len == 0, p.FirstSize);
            if (p.Len == 0 && !string.IsNullOrEmpty(p.First.Latin)) endRun = Make(p.First, false, p.FirstSize);
            int at = 0;
            bool first = true;
            TextLineBreak lb = null;
            do
            {
                double x = first ? firstX : left;
                var pp = new PProps { Def = endRun, Just = p.P.Align is "just" or "justLow" or "dist" or "thaiDist", RtlFlow = p.P.Rtl, Nowrap = nowrap, Tab = p.P.DefTab * scale };
                if (p.P.Tabs?.Count > 0)
                    pp.TabList = p.P.Tabs.Where(t => t.Key * scale > x + 1).Select(t => new TextTabProperties(t.Value switch { "ctr" => TextTabAlignment.Center, "r" => TextTabAlignment.Right, "dec" => TextTabAlignment.Character, _ => TextTabAlignment.Left }, t.Key * scale - x, 0, t.Value == "dec" ? '.' : 0)).ToList();
                double avail = nowrap ? 1e5 : Math.Max(p.FirstSize, colW - x - p.P.MarR);
                var t = Formatter.FormatLine(src, at, avail, pp, lb);
                lb = t.GetTextLineBreak();
                double nat = t.Height, lineBase = t.Baseline, adv = nat;
                if (p.P.LnPts > 0) { adv = p.P.LnPts * scale; lineBase += (adv - nat) * .8; }
                else
                {
                    double pct = Math.Max(.1, p.P.LnPct - reduce);
                    adv = nat * pct;
                    lineBase += adv - nat;
                }
                if (body.Cols > 1 && col < body.Cols - 1 && y + adv > areaH + .5 && y > 0) { col++; y = 0; }
                var line = new Line { T = t, Para = p, Start = p.Start + at, Len = Math.Min(t.Length, p.Len - at + 1), X = x, Y = y, Base = y + lineBase, H = adv, Width = t.Width, First = first, Col = col };
                lines.Add(line);
                maxW = Math.Max(maxW, x + t.WidthIncludingTrailingWhitespace);
                y += adv;
                ContentHeight = Math.Max(ContentHeight, y);
                at += t.Length;
                first = false;
            }
            while (at < p.Len || at == p.Len && p.Len > 0 && p.Spans[p.Spans.Count - 1].Break && lines[lines.Count - 1].Start + lines[lines.Count - 1].Len == p.Start + p.Len);
            if (pi < paras.Count - 1) y += p.P.AftPts * scale * (1 - reduce) + p.P.AftPct * lineSz;
        }
        ContentWidth = maxW;
        foreach (var l in lines)
        {
            double w = nowrap ? areaW : colW;
            double room = w - l.X - l.Para.P.MarR - l.Width;
            double dx = l.Para.P.Align switch { "ctr" => room / 2, "r" => room, _ => 0 };
            if (l.Para.P.Rtl) dx = l.Para.P.Align == "l" ? room : l.Para.P.Align == "r" ? 0 : dx;
            if (l.First) l.Para.BulletX += dx + l.Col * (colW + body.ColSpace);
            l.X += dx + l.Col * (colW + body.ColSpace);
        }
    }

    void Place(Rect inner)
    {
        double free = areaH - ContentHeight;
        double dy = body.Anchor switch { "ctr" => free / 2, "b" => free, _ => 0 };
        if (free < 0 && body.Anchor == "t") dy = 0;
        double dx = body.AnchorCtr && lines.Count > 0 ? lines.Min(l => l.X) is var mn ? (areaW - lines.Max(l => l.X + l.Width) - mn) / 2 : 0 : 0;
        var m = Matrix.Identity;
        m.Translate(dx, dy);
        switch (body.Vert)
        {
            case "horz": m.Translate(inner.X, inner.Y); break;
            case "vert270": m.Rotate(-90); m.Translate(inner.X, inner.Bottom); break;
            default: m.Rotate(90); m.Translate(inner.Right, inner.Y); break;
        }
        if (body.Rot != 0) m.RotateAt(body.Rot, inner.X + inner.Width / 2, inner.Y + inner.Height / 2);
        map = m;
        inv = m; if (inv.HasInverse) inv.Invert();
    }

    // ---- drawing ------------------------------------------------------------------

    public void Draw(DrawingContext dc, int onlyPara = -1)
    {
        dc.PushTransform(new MatrixTransform(map));
        foreach (var l in lines)
        {
            if (onlyPara >= 0 && l.Para != paras[onlyPara]) continue;
            if (l.First)
            {
                if (l.Para.Bullet != null) dc.DrawText(l.Para.Bullet, new Point(l.Para.BulletX, l.Base - l.Para.Bullet.Baseline));
                else if (l.Para.BulletImg != null) dc.DrawImage(l.Para.BulletImg, new Rect(l.Para.BulletX, l.Base - l.Para.BulletSize * .85, l.Para.BulletSize, l.Para.BulletSize));
            }
            var at = new Point(l.X, l.Base - l.T.Baseline);
            if (outlines.Count == 0) { l.T.Draw(dc, at, InvertAxes.None); continue; }
            var dg = new DrawingGroup();
            using (var d = dg.Open()) l.T.Draw(d, at, InvertAxes.None);
            dc.DrawDrawing(dg);
            Glyphs(dg, Matrix.Identity, (geo, brush) => { if (brush != null && outlines.TryGetValue(brush, out var pen)) dc.DrawGeometry(null, pen, geo); });
        }
        dc.Pop();
    }

    /// <summary>Walks glyph runs as geometry in the coordinates of the outermost drawing.</summary>
    static void Glyphs(Drawing d, Matrix m, Action<Geometry, Brush> use)
    {
        switch (d)
        {
            case DrawingGroup g:
                if (g.Transform != null) { var t = g.Transform.Value; t.Append(m); m = t; }
                foreach (var c in g.Children) Glyphs(c, m, use);
                break;
            case GlyphRunDrawing r:
                var geo = r.GlyphRun.BuildGeometry();
                if (geo.IsEmpty()) return;
                if (geo.IsFrozen) geo = geo.Clone();
                if (!m.IsIdentity) { var t = geo.Transform?.Value ?? Matrix.Identity; t.Append(m); geo.Transform = new MatrixTransform(t); }
                use(geo, r.ForegroundBrush);
                break;
        }
    }

    /// <summary>Draws the text bent along a WordArt shape.</summary>
    public void DrawWarped(DrawingContext dc, Rect frame)
    {
        double w = Math.Max(1, ContentWidth), top = 0, h = Math.Max(1, ContentHeight);
        var kind = body.Warp.Str("prst");
        double left = lines.Count == 0 ? 0 : lines.Min(l => l.X);
        w = lines.Count == 0 ? 1 : Math.Max(1, lines.Max(l => l.X + l.Width) - left);
        double adj = body.Warp.El(N.A + "avLst")?.Elements().FirstOrDefault() is XElement gd && double.TryParse((gd.Str("fmla") ?? "").Replace("val ", ""), NumberStyles.Float, X.Inv, out var av) ? av : double.NaN;
        foreach (var l in lines)
        {
            var dg = new DrawingGroup();
            using (var d = dg.Open()) l.T.Draw(d, new Point(l.X, l.Base - l.T.Baseline), InvertAxes.None);
            Glyphs(dg, Matrix.Identity, (geo, brush) =>
            {
                var flat = geo.GetFlattenedPathGeometry(.15, ToleranceType.Absolute);
                var res = new PathGeometry { FillRule = FillRule.Nonzero };
                foreach (var f in flat.Figures)
                {
                    var pts = new List<Point> { f.StartPoint };
                    foreach (var s in f.Segments) { if (s is PolyLineSegment ps) pts.AddRange(ps.Points); else if (s is LineSegment ls) pts.Add(ls.Point); }
                    var o = new List<Point>();
                    for (int i = 0; i < pts.Count; i++)
                    {
                        var a = pts[i]; var b = pts[(i + 1) % pts.Count];
                        int n = Math.Max(1, (int)((b - a).Length / (w / 60)));
                        for (int k = 0; k < n; k++) { var q = a + (b - a) * k / n; o.Add(Warp.Map(kind, adj, (q.X - left) / w, (q.Y - top) / h, frame)); }
                    }
                    res.Figures.Add(new PathFigure(o[0], new[] { new PolyLineSegment(o.Skip(1), true) }, true));
                }
                dc.DrawGeometry(brush, brush != null && outlines.TryGetValue(brush, out var pen) ? pen : null, res);
            });
        }
    }

    // ---- editing support ----------------------------------------------------------------

    Line LineAt(int index, bool preferEnd = false)
    {
        Line best = null;
        foreach (var l in lines)
        {
            if (index < l.Start) break;
            if (preferEnd && best != null && index == l.Start && l.Para == best.Para) break;
            best = l;
        }
        return best;
    }

    public Matrix ToShape => map;

    /// <summary>Caret as a line in layout space; map it with ToShape.</summary>
    public Rect Caret(int index, bool preferEnd = false)
    {
        var l = LineAt(Math.Max(0, Math.Min(Length, index)), preferEnd);
        if (l == null) return new Rect(0, 0, 0, 20);
        double x = l.X + l.T.GetDistanceFromCharacterHit(new CharacterHit(index - l.Para.Start, 0));
        double h = Math.Min(l.H, l.T.Height);
        return new Rect(x, l.Base - l.T.Baseline + (l.T.Height - h) / 2, 0, h);
    }

    public int Hit(Point shapePoint) => HitLayout(inv.Transform(shapePoint));

    int HitLayout(Point p)
    {
        Line best = null;
        double bd = double.MaxValue;
        foreach (var l in lines)
        {
            double d = p.Y < l.Y ? l.Y - p.Y : p.Y > l.Y + l.H ? p.Y - l.Y - l.H : 0;
            if (body.Cols > 1) d += p.X < l.X - 20 || p.X > l.X + areaW / body.Cols ? 1e4 : 0;
            if (d < bd) { bd = d; best = l; }
        }
        if (best == null) return 0;
        var h = best.T.GetCharacterHitFromDistance(p.X - best.X);
        int i = best.Para.Start + h.FirstCharacterIndex + h.TrailingLength;
        int end = best.Start + best.Len - 1;
        bool last = best.Start + best.Len > best.Para.Start + best.Para.Len;
        return Math.Max(best.Start, Math.Min(i, last ? best.Para.Start + best.Para.Len : end));
    }

    /// <summary>Index one visual line above or below.</summary>
    public int MoveLine(int index, int dir)
    {
        var l = LineAt(index);
        if (l == null) return index;
        int i = lines.IndexOf(l) + dir;
        if (i < 0) return 0;
        if (i >= lines.Count) return Length;
        var c = Caret(index);
        return HitLayout(new Point(c.X, lines[i].Y + lines[i].H / 2));
    }

    public int LineEdge(int index, bool end)
    {
        var l = LineAt(index);
        if (l == null) return index;
        if (!end) return l.Start;
        int e = l.Start + l.Len;
        return e > l.Para.Start + l.Para.Len ? l.Para.Start + l.Para.Len : e - 1;
    }

    /// <summary>Selection rectangles in layout space.</summary>
    public List<Rect> Selection(int start, int length)
    {
        var res = new List<Rect>();
        foreach (var l in lines)
        {
            int a = Math.Max(start, l.Start), b = Math.Min(start + length, l.Start + l.Len);
            if (b <= a) continue;
            int pEnd = l.Para.Start + l.Para.Len;
            double x0 = l.X + l.T.GetDistanceFromCharacterHit(new CharacterHit(a - l.Para.Start, 0));
            double x1 = b > pEnd ? l.X + l.T.GetDistanceFromCharacterHit(new CharacterHit(pEnd - l.Para.Start, 0)) + 6 : b == l.Start + l.Len ? l.X + l.T.WidthIncludingTrailingWhitespace : l.X + l.T.GetDistanceFromCharacterHit(new CharacterHit(b - l.Para.Start, 0));
            res.Add(new Rect(Math.Min(x0, x1), l.Base - l.T.Baseline, Math.Max(2, Math.Abs(x1 - x0)), l.T.Height));
        }
        return res;
    }

    /// <summary>Bounds of one paragraph in shape space.</summary>
    public Rect ParaBounds(int para)
    {
        var r = Rect.Empty;
        foreach (var l in lines.Where(l => l.Para == paras[para])) r.Union(new Rect(l.First && (l.Para.Bullet != null || l.Para.BulletImg != null) ? l.Para.BulletX : l.X, l.Y, Math.Max(1, l.Width), l.H));
        return r.IsEmpty ? r : Rect.Transform(r, map);
    }

    public Rect TextBounds()
    {
        var r = Rect.Empty;
        for (int i = 0; i < paras.Count; i++) r.Union(ParaBounds(i));
        return r;
    }

    /// <summary>The hyperlink under a point, if any.</summary>
    public XElement LinkAt(Point shapePoint)
    {
        var p = inv.Transform(shapePoint);
        foreach (var l in lines)
        {
            if (p.Y < l.Y || p.Y > l.Y + l.H || p.X < l.X || p.X > l.X + l.Width) continue;
            var h = l.T.GetCharacterHitFromDistance(p.X - l.X);
            return l.Para.Spans.FirstOrDefault(s => h.FirstCharacterIndex >= s.Start && h.FirstCharacterIndex < s.Start + s.Len)?.Run.Link;
        }
        return null;
    }

    /// <summary>Words with their position, used for the searchable layer of PDF files.</summary>
    public IEnumerable<(string Text, Rect Bounds)> LineTexts()
    {
        foreach (var l in lines)
        {
            var t = string.Concat(l.Para.Spans.Where(s => s.Text != null).Select(s => new { s, a = Math.Max(s.Start, l.Start - l.Para.Start), b = Math.Min(s.Start + s.Len, l.Start - l.Para.Start + l.Len) }).Where(v => v.b > v.a).Select(v => v.s.Text.Substring(v.a - v.s.Start, v.b - v.a)));
            if (t.Trim().Length > 0) yield return (t, Rect.Transform(new Rect(l.X, l.Base - l.T.Baseline, Math.Max(1, l.Width), l.T.Height), map));
        }
    }

    public void Dispose() { foreach (var l in lines) l.T.Dispose(); }
}

/// <summary>WordArt transforms: unit text coordinates to the shape frame.</summary>
static class Warp
{
    public static readonly (string Id, string Label)[] Kinds =
    {
        ("textPlain", "四角"), ("textStop", "ストップ"), ("textTriangle", "三角形"), ("textTriangleInverted", "三角形 (逆)"), ("textChevron", "山形"), ("textChevronInverted", "山形 (逆)"),
        ("textArchUp", "アーチ"), ("textArchDown", "下アーチ"), ("textCircle", "円"), ("textButton", "ボタン"), ("textCurveUp", "カーブ (上)"), ("textCurveDown", "カーブ (下)"),
        ("textWave1", "波"), ("textWave2", "波 (逆)"), ("textDoubleWave1", "二重の波"), ("textInflate", "凸レンズ"), ("textDeflate", "凹レンズ"), ("textInflateBottom", "凸レンズ (下)"), ("textInflateTop", "凸レンズ (上)"), ("textDeflateBottom", "凹レンズ (下)"), ("textDeflateTop", "凹レンズ (上)"),
        ("textFadeRight", "右フェード"), ("textFadeLeft", "左フェード"), ("textFadeUp", "上フェード"), ("textFadeDown", "下フェード"), ("textSlantUp", "右上がり"), ("textSlantDown", "右下がり"), ("textCascadeUp", "段階 (上)"), ("textCascadeDown", "段階 (下)"), ("textCanUp", "円柱 (上)"), ("textCanDown", "円柱 (下)"),
    };

    public static Point Map(string kind, double adj, double u, double v, Rect f)
    {
        double s = 4 * u * (1 - u), tri = 1 - Math.Abs(2 * u - 1), a = double.IsNaN(adj) ? -1 : adj / 1e5;
        double D(double def) => a < 0 ? def : a;
        double top = 0, bot = 1, x = u;
        switch (kind)
        {
            case "textArchUp":
            case "textCircle":
            case "textArchUpPour":
            case "textCirclePour":
                { double ang = (kind.StartsWith("textCircle", StringComparison.Ordinal) ? 190 + 340 * u : 180 + 180 * u) * Math.PI / 180, r = 1 + .28 * (1 - v); return new Point(f.X + f.Width / 2 * (1 + r * Math.Cos(ang)), f.Y + f.Height / 2 * (1 + r * Math.Sin(ang))); }
            case "textArchDown":
            case "textArchDownPour":
                { double ang = (180 - 180 * u) * Math.PI / 180, r = 1 + .28 * v; return new Point(f.X + f.Width / 2 * (1 + r * Math.Cos(ang)), f.Y + f.Height / 2 * (1 + r * Math.Sin(ang))); }
            case "textButton": case "textButtonPour": top = .5 - .5 * Math.Sqrt(Math.Max(0, s)); bot = 1 - top; break;
            case "textTriangle": top = D(.5) * (1 - tri); bot = 1; break;
            case "textTriangleInverted": bot = 1 - D(.5) * (1 - tri); break;
            case "textChevron": top = D(.25) * (1 - tri); bot = 1 - D(.25) * tri; break;
            case "textChevronInverted": top = D(.25) * tri; bot = 1 - D(.25) * (1 - tri); break;
            case "textStop": { double k = Math.Min(1, Math.Min(u, 1 - u) / .25); top = .2 * (1 - k); bot = 1 - top; break; }
            case "textCurveUp": top = .45 * (1 - Math.Sin(u * Math.PI / 2)); bot = top + .55 + .2 * s; break;
            case "textCurveDown": top = .45 * (1 - Math.Cos(u * Math.PI / 2)); bot = top + .55 + .2 * s; break;
            case "textWave1": top = .125 + .125 * Math.Sin(-2 * Math.PI * u); bot = top + .75; break;
            case "textWave2": top = .125 + .125 * Math.Sin(2 * Math.PI * u); bot = top + .75; break;
            case "textDoubleWave1": case "textWave4": top = .08 + .08 * Math.Sin(-4 * Math.PI * u); bot = top + .84; break;
            case "textInflate": top = .19 * (1 - s); bot = 1 - top; break;
            case "textDeflate": top = .19 * s; bot = 1 - top; break;
            case "textInflateBottom": bot = .6 + .4 * s; break;
            case "textInflateTop": top = .4 * (1 - s); break;
            case "textDeflateBottom": bot = 1 - .45 * s; break;
            case "textDeflateTop": top = .45 * s; break;
            case "textDeflateInflate": top = v < .5 ? 0 : 0; break;
            case "textFadeRight": top = .33 * u; bot = 1 - top; break;
            case "textFadeLeft": top = .33 * (1 - u); bot = 1 - top; break;
            case "textFadeUp": x = .5 + (u - .5) * (1 - .66 * (1 - v)); break;
            case "textFadeDown": x = .5 + (u - .5) * (1 - .66 * v); break;
            case "textSlantUp": top = D(.55) * (1 - u); bot = top + 1 - D(.55); break;
            case "textSlantDown": top = (1 - D(.45)) * u; bot = top + D(.45); break;
            case "textCascadeUp": top = .55 * (1 - u); bot = 1; break;
            case "textCascadeDown": top = .55 * u; bot = 1; break;
            case "textCanUp": top = .14 * (1 - s); bot = 1 - .14 * s; break;
            case "textCanDown": top = .14 * s; bot = 1 - .14 * (1 - s); break;
        }
        return new Point(f.X + f.Width * x, f.Y + f.Height * (top + (bot - top) * v));
    }
}
