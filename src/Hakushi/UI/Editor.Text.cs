namespace Hakushi;

/// <summary>Text: typing, character and paragraph formats, links, find and replace.</summary>
sealed partial class Editor
{
    public struct Target { public XElement Shape, Body; public int Start, Len; }

    /// <summary>Text that a format command applies to. Start -1 means everything.</summary>
    public List<Target> Targets()
    {
        if (Editing) return new List<Target> { new() { Shape = TextShape, Body = Body, Start = Start, Len = Len } };
        var res = new List<Target>();
        foreach (var s in Sel.SelectMany(s => Shp.IsGroup(s) ? All(s) : new[] { s }))
        {
            if (Shp.Table(s) != null) foreach (var tc in s == One ? CellList() : Shp.Table(s).Descendants(N.A + "tc").ToList()) res.Add(new Target { Shape = s, Body = tc.Element(N.A + "txBody"), Start = -1 });
            else if (Shp.TxBody(s) is XElement b) res.Add(new Target { Shape = s, Body = b, Start = -1 });
        }
        return res.Where(t => t.Body != null).ToList();
    }

    public bool HasText => Editing || Sel.Any(s => Shp.Table(s) != null || Shp.TxBody(s) != null || Shp.IsGroup(s));

    /// <summary>Effective formats at the caret or of the first selected shape.</summary>
    public void Current(out RunProps run, out ParaProps para, out BodyProps body)
    {
        run = null; para = null; body = null;
        var t = Targets().FirstOrDefault();
        if (t.Body == null) return;
        var v = View?.Find(t.Shape);
        var cell = v?.Table?.Cells.FirstOrDefault(c => c.Tc == t.Body.Parent);
        var env = cell?.Env ?? v?.Env;
        if (env == null) return;
        body = cell?.Body ?? v.Body;
        int at = Math.Max(0, t.Start);
        var p = Txt.ParasIn(t.Body, at, 0).FirstOrDefault();
        para = env.Para(p);
        run = env.Run(para.Level, Pending ?? Txt.RPrAt(t.Body, t.Start < 0 || t.Len > 0 ? at + 1 : at));
        if (body.FontScale < 1) run.Size = Math.Round(run.Size * body.FontScale, 1);
    }

    public void Char(string name, Action<XElement> edit, string merge = null)
    {
        if (Editing && Len == 0)
        {
            var r = Pending ?? Txt.RPrAt(Body, Start);
            var n = new XElement(N.A + "rPr", r?.Attributes(), r?.Elements());
            edit(n);
            Pending = n;
            SelectionChanged?.Invoke();
            return;
        }
        var ts = Targets();
        if (ts.Count == 0) return;
        last = () => Char(name, edit);
        Do(name, () => { foreach (var t in ts) Txt.FormatRuns(t.Body, t.Start, t.Len, edit); After(ts); }, merge);
    }

    public void Para(string name, Action<XElement> edit, string merge = null)
    {
        var ts = Targets();
        if (ts.Count == 0) return;
        last = () => Para(name, edit);
        Do(name, () => { foreach (var t in ts) Txt.FormatParas(t.Body, t.Start < 0 ? 0 : t.Start, t.Start < 0 ? int.MaxValue / 2 : t.Len, edit); After(ts); }, merge);
    }

    public void BodyPr(string name, Action<XElement> edit, string merge = null)
    {
        var l = (Editing ? new List<XElement> { TextShape } : Sel.SelectMany(s => Shp.IsGroup(s) ? All(s) : new[] { s })).Where(s => Shp.TxBody(s) != null).ToList();
        if (l.Count == 0) return;
        Do(name, () => { foreach (var s in l) { edit(Shp.TxBody(s).Element(N.A + "bodyPr")); AfterText(s); } }, merge);
    }

    void After(List<Target> ts) { foreach (var s in ts.Select(t => t.Shape).Distinct()) AfterText(s); }

    public void Bold() { Current(out var r, out _, out _); if (r != null) { bool v = !r.Bold; Char("太字", e => e.Set("b", v ? "1" : "0")); } }
    public void Italic() { Current(out var r, out _, out _); if (r != null) { bool v = !r.Italic; Char("斜体", e => e.Set("i", v ? "1" : "0")); } }
    public void Underline(string kind = null) { Current(out var r, out _, out _); if (r != null) { var v = kind ?? (r.Underline == "none" ? "sng" : "none"); Char("下線", e => e.Set("u", v)); } }
    public void Strike(string kind = null) { Current(out var r, out _, out _); if (r != null) { var v = kind ?? (r.Strike == "noStrike" ? "sngStrike" : "noStrike"); Char("取り消し線", e => e.Set("strike", v)); } }
    public void Baseline(int v) { Current(out var r, out _, out _); if (r != null) { var b = Math.Sign(r.Baseline) == Math.Sign(v) ? "0" : X.S((long)v * 1000); Char(v > 0 ? "上付き" : "下付き", e => e.Set("baseline", b)); } }
    public void Spacing(double pt) => Char("文字の間隔", e => e.Set("spc", X.S((long)(pt * 100))));
    public void Shadow() { var on = Targets().Any(t => t.Body.Descendants(N.A + "effectLst").Any(x => x.HasElements)); Char("文字の影", e => { e.Element(N.A + "effectLst")?.Remove(); if (!on) X.InsertOrdered(e, Shp.Frag("<a:effectLst><a:outerShdw blurRad=\"38100\" dist=\"38100\" dir=\"2700000\" algn=\"tl\"><a:srgbClr val=\"000000\"><a:alpha val=\"43137\"/></a:srgbClr></a:outerShdw></a:effectLst>"), X.RPrOrder); }); }
    public void FontSize(double pt) => Char("フォント サイズ", e => e.Set("sz", X.S((long)Math.Round(Math.Max(1, Math.Min(4000, pt)) * 100))));

    static readonly double[] Steps = { 8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 40, 44, 48, 54, 60, 66, 72, 80, 88, 96 };

    /// <summary>Next larger or smaller size, keeping the difference between runs.</summary>
    public void Grow(int dir)
    {
        Current(out var r, out _, out _);
        if (r == null) return;
        double def = r.Size;
        Char(dir > 0 ? "フォント サイズの拡大" : "フォント サイズの縮小", e =>
        {
            double s = e.Attribute("sz") != null ? e.Num("sz") / 100 : def;
            double n = dir > 0 ? Steps.Where(x => x > s + .01).DefaultIfEmpty(s + 10).First() : Steps.Where(x => x < s - .01).DefaultIfEmpty(Math.Max(1, s > 96 ? s - 10 : s - 1)).Last();
            e.Set("sz", X.S((long)(n * 100)));
        });
    }

    public void Font(string face) => Char("フォント", e =>
    {
        foreach (var n in new[] { "latin", "ea", "cs" })
        {
            e.Element(N.A + n)?.Remove();
            string f = face switch { "+mj" => "+mj-" + (n == "latin" ? "lt" : n), "+mn" => "+mn-" + (n == "latin" ? "lt" : n), _ => face };
            X.InsertOrdered(e, new XElement(N.A + n, new XAttribute("typeface", f)), X.RPrOrder);
        }
    });

    public void TextFill(XElement fill) => Char("フォントの色", e => X.SetFill(e, fill == null ? null : new XElement(fill), X.RPrOrder));
    public void TextLine(XElement ln) => Char("文字の輪郭", e => { e.Element(N.A + "ln")?.Remove(); if (ln != null) X.InsertOrdered(e, new XElement(ln), X.RPrOrder); });
    public void TextEffect(XElement lst) => Char("文字の効果", e => { e.Element(N.A + "effectLst")?.Remove(); if (lst != null) X.InsertOrdered(e, new XElement(lst), X.RPrOrder); });
    public void Highlight(XElement clr) => Char("蛍光ペン", e => { e.Element(N.A + "highlight")?.Remove(); if (clr != null) X.InsertOrdered(e, new XElement(N.A + "highlight", new XElement(clr)), X.RPrOrder); });

    public void ClearFormat()
    {
        Char("書式のクリア", e => { var k = e.Element(N.A + "hlinkClick"); var l = e.Str("lang"); e.RemoveAttributes(); e.RemoveNodes(); e.Set("lang", l); if (k != null) e.Add(k); });
        if (Editing && Len == 0 && Pending != null) { Pending.RemoveAttributes(); Pending.RemoveNodes(); }
    }

    public void Align2(string a) => Para("段落の配置", e => e.Set("algn", a));
    public void LineSpacing(double v, bool points = false) => Para("行間", e => { e.Element(N.A + "lnSpc")?.Remove(); X.InsertOrdered(e, new XElement(N.A + "lnSpc", points ? new XElement(N.A + "spcPts", new XAttribute("val", (int)(v * 100))) : new XElement(N.A + "spcPct", new XAttribute("val", (int)(v * 1e5)))), X.PPrOrder); });
    public void SpaceAround(bool before, double pt) => Para("段落の間隔", e => { var n = N.A + (before ? "spcBef" : "spcAft"); e.Element(n)?.Remove(); X.InsertOrdered(e, new XElement(n, new XElement(N.A + "spcPts", new XAttribute("val", (int)(pt * 100)))), X.PPrOrder); });
    public void Indents(double left, double first) => Para("インデント", e => e.Set("marL", X.S(X.ToEmu(Math.Max(0, left)))).Set("indent", X.S(X.ToEmu(first))));

    public void Bullets(XElement bullet, string font = null)
    {
        Para(bullet == null ? "箇条書きの解除" : "箇条書き", e =>
        {
            Txt.SetBullet(e, bullet == null ? new XElement(N.A + "buNone") : new XElement(bullet), font);
        });
    }

    public static XElement BuChar(string c) => new(N.A + "buChar", new XAttribute("char", c));
    public static XElement BuNum(string type, int start = 1) => new(N.A + "buAutoNum", new XAttribute("type", type), start == 1 ? null : new XAttribute("startAt", start));

    public void ToggleBullets(bool number)
    {
        Current(out _, out var p, out _);
        if (p == null) return;
        if (p.Bullet == (number ? Bullet.Auto : Bullet.Char)) Bullets(null); else if (number) Bullets(BuNum("arabicPeriod"), "+mj-lt"); else Bullets(BuChar("•"), "Arial");
    }

    public void PictureBullet(byte[] data, string ext) { var part = Part; string id = null; Para("図の行頭文字", e => { id ??= Deck.Pkg.Relate(part, Deck.Pkg.AddMedia(data, ext), "image"); Txt.SetBullet(e, new XElement(N.A + "buBlip", new XElement(N.A + "blip", new XAttribute(N.R + "embed", id)))); e.Set("marL", "342900").Set("indent", "-342900"); }); }

    public void Level(int d)
    {
        var ts = Targets();
        Do(d > 0 ? "レベルを下げる" : "レベルを上げる", () => { foreach (var t in ts) foreach (var p in Txt.ParasIn(t.Body, Math.Max(0, t.Start), t.Start < 0 ? int.MaxValue / 2 : t.Len)) Txt.ChangeLevel(p, d); After(ts); });
    }

    public void MoveParas(bool up) { if (Editing) { Do("段落の移動", () => Start += Txt.MoveParas(Body, Start, Len, up)); View.SyncText(); } }
    public void Case(string mode) { var ts = Targets(); Do("文字種の変換", () => { foreach (var t in ts) { int n = Txt.Plain(t.Body).Length; if (t.Start >= 0 && t.Len == 0) Txt.ChangeCase(t.Body, WordStart(t.Body, t.Start), WordEnd(t.Body, t.Start) - WordStart(t.Body, t.Start), mode); else Txt.ChangeCase(t.Body, Math.Max(0, t.Start), t.Start < 0 ? n : t.Len, mode); } After(ts); }); View.SyncText(); }

    int caseStep;
    public void CycleCase() => Case(new[] { "upper", "lower", "title" }[caseStep++ % 3]);

    static bool WordChar(char c) => char.IsLetterOrDigit(c) || c == '_';
    public static int WordStart(XElement body, int i) { var s = Txt.Plain(body); i = Math.Min(i, s.Length); while (i > 0 && WordChar(s[i - 1])) i--; return i; }
    public static int WordEnd(XElement body, int i) { var s = Txt.Plain(body); while (i < s.Length && WordChar(s[i])) i++; return i; }

    public void Anchor(string a)
    {
        if (TextCell != null || One != null && Shp.Table(One) != null) { CellPr("文字の配置", p => p.Set("anchor", a)); return; }
        BodyPr("文字の配置", e => e.Set("anchor", a));
    }

    public void Direction(string v)
    {
        if (TextCell != null || One != null && Shp.Table(One) != null) { CellPr("文字列の方向", p => p.Set("vert", v == "horz" ? null : v)); return; }
        BodyPr("文字列の方向", e => e.Set("vert", v));
    }

    public void Columns(int n, double gap = 12) => BodyPr("段組み", e => e.Set("numCol", n > 1 ? X.S((long)n) : null).Set("spcCol", n > 1 ? X.S(X.ToEmu(gap)) : null));
    public void Autofit(string kind) => BodyPr("自動調整", e => Txt.SetChoice(e, new[] { "noAutofit", "normAutofit", "spAutoFit" }, new XElement(N.A + kind), X.BodyPrOrder));
    public void WarpText(string prst) => BodyPr("文字の変形", e => { e.Element(N.A + "prstTxWarp")?.Remove(); if (prst != null) X.InsertOrdered(e, new XElement(N.A + "prstTxWarp", new XAttribute("prst", prst), new XElement(N.A + "avLst")), X.BodyPrOrder); });

    // ---- fitting -----------------------------------------------------------------------------

    static readonly (double Scale, double Reduce)[] FitSteps = { (1, 0), (.925, .1), (.85, .2), (.775, .2), (.7, .2), (.625, .2), (.55, .2), (.475, .2), (.4, .2), (.325, .2), (.25, .2) };

    /// <summary>Keeps shape size or font scale in line with the text.</summary>
    public void AfterText(XElement shape)
    {
        if (shape?.Parent == null) return;
        ShapeVisual Measure() => new Renderer(Deck, Part, new RenderOptions { Edit = true, SkipText = shape }).Shape(shape);
        if (Shp.Table(shape) != null)
        {
            var t = Measure()?.Table;
            if (t == null) return;
            var b = Shp.GetBox(shape, Ctx);
            if (Math.Abs(b.H - t.Height) > .5 || Math.Abs(b.W - t.Width) > .5) { b.W = t.Width; b.H = t.Height; Inner(shape, b); }
            return;
        }
        if (Shp.TxBody(shape) == null) return;
        var v = Measure();
        if (v?.Text == null) return;
        var bp = Shp.TxBody(shape).Element(N.A + "bodyPr");
        if (v.Body.Fit == "shape")
        {
            var b = v.Box;
            var o = b;
            if (v.Body.Vertical) { double w = v.Text.ContentHeight + v.Body.L + v.Body.R + b.W - v.TextFrame.Width; b.X += b.W - w; b.W = w; }
            else
            {
                double h = v.Text.ContentHeight + v.Body.T + v.Body.B + b.H - v.TextFrame.Height;
                b.Y += v.Body.Anchor == "ctr" ? (b.H - h) / 2 : v.Body.Anchor == "b" ? b.H - h : 0;
                b.H = h;
                if (v.Body.Wrap == "none")
                {
                    double w = v.Text.ContentWidth + v.Body.L + v.Body.R + b.W - v.TextFrame.Width + 1;
                    var al = Shp.TxBody(shape).Element(N.A + "p").El(N.A + "pPr").Str("algn");
                    b.X += al == "ctr" ? (b.W - w) / 2 : al == "r" ? b.W - w : 0;
                    b.W = w;
                }
            }
            if (Math.Abs(o.W - b.W) > .3 || Math.Abs(o.H - b.H) > .3) Shp.SetBox(shape, b);
        }
        else if (v.Body.Fit == "text")
        {
            void Set(double s, double r) => Txt.SetChoice(bp, new[] { "noAutofit", "normAutofit", "spAutoFit" }, new XElement(N.A + "normAutofit", s < 1 ? new XAttribute("fontScale", (int)(s * 1e5)) : null, r > 0 ? new XAttribute("lnSpcReduction", (int)(r * 1e5)) : null), X.BodyPrOrder);
            if (v.Body.FontScale >= 1 && !v.Text.Overflows) return;
            foreach (var (s, r) in FitSteps) { Set(s, r); if (!Measure().Text.Overflows) break; }
        }
    }

    /// <summary>Writes the frame of a table without scaling its rows.</summary>
    static void Inner(XElement frame, Box b) => Shp.Inner(frame).Element(N.P + "xfrm").Element(N.A + "ext").Set("cx", X.S(X.ToEmu(b.W))).Set("cy", X.S(X.ToEmu(b.H)));

    // ---- typing --------------------------------------------------------------------------------

    static readonly Dictionary<string, (string Char, string Font)> AutoBullets = new() { ["*"] = ("•", "Arial"), ["-"] = ("-", "+mj-lt"), [">"] = ("Ø", "Wingdings"), ["->"] = ("à", "Wingdings"), ["=>"] = ("è", "Wingdings"), ["<>"] = ("§", "Wingdings") };
    static readonly Dictionary<string, string> AutoText = new() { ["(c)"] = "©", ["(r)"] = "®", ["(tm)"] = "™", ["..."] = "…", ["-->"] = "→", ["<--"] = "←", ["==>"] = "⇒" };

    /// <summary>Replaces a range of the edited text.</summary>
    public void Type(int start, int del, string text, bool typed = true)
    {
        Do("入力", () =>
        {
            var rp = Pending ?? (del > 0 ? Txt.RPrAt(Body, start + 1) : null);
            if (rp != null) rp = new XElement(N.A + "rPr", rp.Attributes(), rp.Elements());
            if (del > 0) Txt.Delete(Body, start, del);
            if (text.Length > 0) Txt.Insert(Body, start, text, rp);
            Start = start + text.Length; Len = 0;
            if (text.Length > 0) Pending = null;
            AfterText(TextShape);
        }, typed && text != "\n" ? "type" + Shp.Id(TextShape) : null);
        if (!typed || text != " " || !Settings.AutoCorrect) return;
        // automatic lists and symbols are a step of their own, so undo brings the typed text back
        var all = Txt.Plain(Body);
        int ps = all.LastIndexOf('\n', Math.Max(0, Start - 1)) + 1;
        if (Start - ps < 2) return;
        var before = all.Substring(ps, Start - ps - 1);
        Current(out _, out var p, out _);
        if (p != null && p.Bullet == Bullet.None && Ctx.PhType(Shp.Inner(TextShape)) is not ("title" or "ctrTitle"))
        {
            XElement bu = null; string font = null;
            if (AutoBullets.TryGetValue(before, out var b)) { bu = BuChar(b.Char); font = b.Font; }
            else if (before is "1." or "1)" or "a." or "A." or "i." or "I.") { bu = BuNum(before switch { "1." => "arabicPeriod", "1)" => "arabicParenR", "a." => "alphaLcPeriod", "A." => "alphaUcPeriod", "i." => "romanLcPeriod", _ => "romanUcPeriod" }); font = "+mj-lt"; }
            if (bu != null)
            {
                Do("自動箇条書き", () => { Txt.Delete(Body, ps, Start - ps); Start = ps; });
                Bullets(bu, font);
                return;
            }
        }
        foreach (var k in AutoText)
            if (before.EndsWith(k.Key, StringComparison.OrdinalIgnoreCase))
            {
                int at = Start - 1 - k.Key.Length;
                Do("オートコレクト", () => { Txt.Delete(Body, at, k.Key.Length); Txt.Insert(Body, at, k.Value); Start = at + k.Value.Length + 1; });
                return;
            }
        var word = before.Substring(before.LastIndexOfAny(new[] { ' ', '　' }) + 1);
        if (System.Text.RegularExpressions.Regex.IsMatch(word, @"^(https?://|www\.)[^\s]+\.[^\s]+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            int at = Start - 1 - word.Length, keep = Start;
            Do("ハイパーリンク", () => { LinkRuns(Body, at, word.Length, word.StartsWith("www", StringComparison.OrdinalIgnoreCase) ? "https://" + word : word, null, null); Start = keep; });
        }
    }

    public void Enter()
    {
        Current(out _, out var p, out _);
        int s = Start;
        var para = Txt.ParasIn(Body, Start, 0).FirstOrDefault();
        // Enter in an empty list item ends the list
        if (Len == 0 && p != null && p.Bullet != Bullet.None && para != null && Txt.ParaText(para).Length == 0)
        {
            if (para.Element(N.A + "pPr").Int("lvl") > 0) Level(-1); else Bullets(null);
            return;
        }
        Type(s, Len, "\n");
    }

    public void InsertField(string type, string text)
    {
        if (!Editing) return;
        Do("フィールド", () =>
        {
            if (Len > 0) Txt.Delete(Body, Start, Len);
            var rp = Txt.RPrAt(Body, Start);
            Txt.InsertElement(Body, Start, new XElement(N.A + "fld", new XAttribute("id", Deck.NewGuid()), new XAttribute("type", type), new XElement(N.A + "rPr", rp?.Attributes(), rp?.Elements()), new XElement(N.A + "t", text)));
            Start += text.Length; Len = 0;
            AfterText(TextShape);
        });
        View.SyncText();
    }

    public void InsertEquation(string latex)
    {
        if (!Editing)
        {
            var b = new Box(Deck.Size.Width / 2 - 200, Deck.Size.Height / 2 - 30, 400, 60);
            InsertTextBox(b, false, true);
        }
        Do("数式", () =>
        {
            if (Len > 0) Txt.Delete(Body, Start, Len);
            Txt.InsertElement(Body, Start, MathParser.Inline(latex));
            Start++; Len = 0;
            AfterText(TextShape);
        });
        View.SyncText();
    }

    /// <summary>Equation next to the caret or in the selected text.</summary>
    public XElement EquationAt()
    {
        if (!Editing) return null;
        int i = 0;
        foreach (var p in Body.Elements(N.A + "p"))
        {
            foreach (var r in Txt.Runs(p)) { int n = Txt.RunText(r).Length; if (Txt.IsMath(r) && i >= Start - 1 && i <= Start + Len) return r; i += n; }
            i++;
        }
        return null;
    }

    // ---- links -----------------------------------------------------------------------------------

    public sealed class LinkInfo { public string Url, Action, Tip; public Part Slide; public string Text; }

    XElement LinkElement(string url, Part slide, string action, string tip, string name = "hlinkClick")
    {
        string id = url != null ? Deck.Pkg.RelateExternal(Part, "hyperlink", url) : slide != null ? Deck.Pkg.Relate(Part, slide, "slide") : "";
        return new XElement(N.A + name, new XAttribute(XNamespace.Xmlns + "r", N.R.NamespaceName), new XAttribute(N.R + "id", id), slide != null ? new XAttribute("action", "ppaction://hlinksldjump") : action != null ? new XAttribute("action", action) : null, string.IsNullOrEmpty(tip) ? null : new XAttribute("tooltip", tip));
    }

    void LinkRuns(XElement body, int start, int len, string url, Part slide, string action, string tip = null)
    {
        var l = LinkElement(url, slide, action, tip);
        Txt.FormatRuns(body, start, len, e => { e.Element(N.A + "hlinkClick")?.Remove(); X.InsertOrdered(e, new XElement(l), X.RPrOrder); });
    }

    public LinkInfo GetLink(bool hover = false)
    {
        XElement h = null;
        if (Editing && !hover) h = Txt.RPrAt(Body, Start + (Len > 0 ? 1 : 0)).El(N.A + "hlinkClick");
        else if (One != null) h = Shp.NvPr(One).El(N.A + (hover ? "hlinkHover" : "hlinkClick"));
        return ReadLink(Deck, Part, h);
    }

    public static LinkInfo ReadLink(Deck deck, Part part, XElement h)
    {
        if (h == null) return null;
        var r = deck.Pkg.Rel(part, h.Str(N.R + "id"));
        var i = new LinkInfo { Action = h.Str("action"), Tip = h.Str("tooltip") };
        if (r != null) { if (r.Str("TargetMode") == "External") i.Url = r.Str("Target"); else i.Slide = deck.Pkg.Target(part, h.Str(N.R + "id")); }
        return i;
    }

    public void SetLink(LinkInfo l, bool hover = false)
    {
        Do(l == null ? "リンクの削除" : "リンク", () =>
        {
            if (Editing && !hover)
            {
                int s = Start, n = Len;
                if (n == 0 && l != null && !string.IsNullOrEmpty(l.Text) && Txt.RPrAt(Body, s).El(N.A + "hlinkClick") == null) { Txt.Insert(Body, s, l.Text); n = l.Text.Length; Start = s + n; }
                else if (n == 0) { int e = WordEnd(Body, s); s = WordStart(Body, s); n = e - s; }
                if (n == 0) return;
                if (l == null) Txt.FormatRuns(Body, s, n, e => e.Element(N.A + "hlinkClick")?.Remove());
                else LinkRuns(Body, s, n, l.Url, l.Slide, l.Action, l.Tip);
                return;
            }
            foreach (var e in Sel)
            {
                var nv = Shp.NvPr(e);
                var name = hover ? "hlinkHover" : "hlinkClick";
                nv.Element(N.A + name)?.Remove();
                if (l == null) continue;
                X.InsertOrdered(nv, LinkElement(l.Url, l.Slide, l.Action, l.Tip, name), new[] { "hlinkClick", "hlinkHover", "extLst" });
            }
        });
        View.SyncText();
    }

    // ---- find and replace ---------------------------------------------------------------------------

    public sealed class Hit { public Part Slide; public XElement Shape, Cell, Body; public int Start, Len; }

    public static IEnumerable<(XElement Shape, XElement Cell, XElement Body)> Bodies(Part p)
    {
        foreach (var s in All(Shp.Tree(p)))
        {
            if (Shp.Table(s) is XElement t) foreach (var tc in t.Descendants(N.A + "tc")) { if (tc.Element(N.A + "txBody") is XElement b) yield return (s, tc, b); }
            else if (Shp.TxBody(s) is XElement b) yield return (s, null, b);
        }
    }

    public IEnumerable<Hit> Find(string what, bool matchCase, bool word)
    {
        if (string.IsNullOrEmpty(what)) yield break;
        foreach (var p in IsMasterView ? new List<Part> { Part } : Slides)
            foreach (var (s, c, b) in Bodies(p))
            {
                var t = Txt.Plain(b);
                for (int i = 0; (i = CultureInfo.CurrentCulture.CompareInfo.IndexOf(t, what, i, matchCase ? CompareOptions.None : CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth)) >= 0; i += Math.Max(1, what.Length))
                    if (!word || (i == 0 || !WordChar(t[i - 1])) && (i + what.Length >= t.Length || !WordChar(t[i + what.Length]))) yield return new Hit { Slide = p, Shape = s, Cell = c, Body = b, Start = i, Len = Math.Min(what.Length, t.Length - i) };
            }
    }

    public bool FindNext(string what, bool matchCase, bool word, bool back = false)
    {
        var l = Find(what, matchCase, word).ToList();
        if (l.Count == 0) return false;
        int cur = l.FindIndex(h => Editing && h.Body == Body && h.Start == Start && h.Len == Len), n;
        if (cur >= 0) n = (cur + (back ? -1 : 1) + l.Count) % l.Count;
        else { int si = Index; n = l.FindIndex(h => h.Slide == Part && (!Editing || h.Body == Body && h.Start >= Start) || Slides.IndexOf(h.Slide) > si); if (n < 0) n = 0; }
        Show(l[n]);
        return true;
    }

    public void Show(Hit h) { Go(h.Slide); BeginText(h.Shape, h.Cell, h.Start, h.Len); View.ScrollTo(h.Shape); }

    public void ReplaceOne(string what, string with, bool matchCase, bool word)
    {
        var h = Editing ? Find(what, matchCase, word).FirstOrDefault(x => x.Body == Body && x.Start == Start && x.Len == Len) : null;
        if (h != null) { Type(Start, Len, with, false); View.SyncText(); }
        FindNext(what, matchCase, word);
    }

    public int ReplaceAll(string what, string with, bool matchCase, bool word)
    {
        var l = Find(what, matchCase, word).ToList();
        if (l.Count == 0) return 0;
        EndText();
        Do("すべて置換", () =>
        {
            foreach (var g in l.GroupBy(h => h.Body))
                foreach (var h in g.OrderByDescending(h => h.Start))
                {
                    var rp = Txt.RPrAt(h.Body, h.Start + 1);
                    if (rp != null) rp = new XElement(N.A + "rPr", rp.Attributes(), rp.Elements());
                    Txt.Delete(h.Body, h.Start, h.Len);
                    if (with.Length > 0) Txt.Insert(h.Body, h.Start, with, rp);
                }
        });
        return l.Count;
    }

    public SortedSet<string> UsedFonts()
    {
        var s = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var p in Deck.Pkg.Parts.Where(p => p.Name.StartsWith("/ppt/slide", StringComparison.Ordinal) && p.Name.EndsWith(".xml", StringComparison.Ordinal)))
            foreach (var f in p.Root.Descendants().Where(d => d.Name.LocalName is "latin" or "ea")) if (f.Str("typeface") is string t && t.Length > 0 && t[0] != '+') s.Add(t);
        var fs = Ctx.ThemeElements.Element(N.A + "fontScheme");
        foreach (var f in fs.Descendants().Where(d => d.Name.LocalName is "latin" or "ea")) if (!string.IsNullOrEmpty(f.Str("typeface"))) s.Add(f.Str("typeface"));
        return s;
    }

    public void ReplaceFont(string from, string to) => Do("フォントの置換", () =>
    {
        foreach (var p in Deck.Slides.Concat(Deck.Masters).Concat(Deck.Masters.SelectMany(Deck.LayoutsOf)).Concat(Deck.Masters.Select(m => Deck.Pkg.TargetOfType(m, "theme"))).Where(p => p != null))
            foreach (var f in p.Root.Descendants().Where(d => d.Name.LocalName is "latin" or "ea" or "cs" && d.Str("typeface") == from).ToList()) f.Set("typeface", to);
    });
}
