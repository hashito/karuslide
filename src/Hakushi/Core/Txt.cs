namespace Hakushi;

/// <summary>
/// Editing operations on a:txBody. Text is addressed by a flat index where a paragraph end
/// counts as one character ('\n') and a:br as one character (U+2028).
/// </summary>
static class Txt
{
    public const char Br = '\u2028';
    /// <summary>Stands for an inline equation.</summary>
    public const char Obj = '\uFFFC';

    static bool IsRun(XElement e) => e.Name == N.A + "r" || e.Name == N.A + "br" || e.Name == N.A + "fld" || IsMath(e);
    public static bool IsMath(XElement e) => e.Name == N.A14 + "m" || e.Name == N.MC + "AlternateContent";
    public static IEnumerable<XElement> Runs(XElement p) => p.Elements().Where(IsRun);
    public static string RunText(XElement r) => r.Name == N.A + "br" ? Br.ToString() : IsMath(r) ? Obj.ToString() : (string)r.Element(N.A + "t") ?? "";
    public static string ParaText(XElement p) => string.Concat(Runs(p).Select(RunText));
    public static string Plain(XElement body) => body == null ? "" : string.Join("\n", body.Elements(N.A + "p").Select(ParaText));

    public static XElement Para(string text) => text.Length == 0
        ? new XElement(N.A + "p", new XElement(N.A + "endParaRPr", new XAttribute("lang", "ja-JP")))
        : new XElement(N.A + "p", new XElement(N.A + "r", new XElement(N.A + "rPr", new XAttribute("lang", "ja-JP")), new XElement(N.A + "t", text)));

    /// <summary>Replaces all text, keeping the formatting of the first run.</summary>
    public static void SetPlain(XElement body, string text)
    {
        var first = body.Elements(N.A + "p").FirstOrDefault();
        var pPr = first.El(N.A + "pPr");
        var rPr = first?.Descendants().FirstOrDefault(d => d.Name.LocalName is "rPr" or "endParaRPr");
        body.Elements(N.A + "p").ToList().ForEach(p => p.Remove());
        foreach (var l in text.Replace("\r", "").Split('\n'))
        {
            var p = Para(l);
            if (rPr != null) p.Descendants().First(d => d.Name.LocalName is "rPr" or "endParaRPr").ReplaceWith(Rename(rPr, l.Length == 0 ? "endParaRPr" : "rPr"));
            if (pPr != null) p.AddFirst(new XElement(pPr));
            body.Add(p);
        }
    }

    static XElement Rename(XElement e, string name) => new(N.A + name, e.Attributes(), e.Elements());

    struct Pos { public XElement P; public int Index, Offset; }

    static Pos Locate(XElement body, int index)
    {
        XElement last = null;
        int i = 0;
        foreach (var p in body.Elements(N.A + "p"))
        {
            int len = ParaText(p).Length;
            if (index <= len) return new Pos { P = p, Index = i, Offset = Math.Max(0, index) };
            index -= len + 1; last = p; i++;
        }
        return new Pos { P = last, Index = i - 1, Offset = last == null ? 0 : ParaText(last).Length };
    }

    /// <summary>Makes sure a run starts at the offset; returns the run there or null at the end.</summary>
    static XElement SplitAt(XElement p, int offset)
    {
        int at = 0;
        foreach (var r in Runs(p).ToList())
        {
            int len = RunText(r).Length;
            if (offset == at) return r;
            if (offset < at + len)
            {
                var t = RunText(r);
                if (r.Name == N.A + "fld") { var plain = new XElement(N.A + "r", r.Element(N.A + "rPr"), new XElement(N.A + "t", t)); r.ReplaceWith(plain); return SplitRun(plain, offset - at); }
                return SplitRun(r, offset - at);
            }
            at += len;
        }
        return null;
    }

    static XElement SplitRun(XElement r, int k)
    {
        var t = RunText(r);
        var n = new XElement(r);
        r.Element(N.A + "t").Value = t.Substring(0, k);
        n.Element(N.A + "t").Value = t.Substring(k);
        r.AddAfterSelf(n);
        return n;
    }

    /// <summary>rPr that newly typed text at the index should get.</summary>
    static XElement InheritRPr(XElement p, int offset)
    {
        int at = 0;
        XElement best = null;
        foreach (var r in Runs(p))
        {
            if (IsMath(r)) { at++; continue; }
            if (best == null || at < offset) best = r;
            at += RunText(r).Length;
            if (at >= offset) break;
        }
        var src = best.El(N.A + "rPr") ?? (best == null ? p.Element(N.A + "endParaRPr") : null);
        if (src == null) return new XElement(N.A + "rPr", new XAttribute("lang", "ja-JP"));
        var c = Rename(src, "rPr");
        return c;
    }

    public static XElement RPrAt(XElement body, int index)
    {
        var l = Locate(body, index);
        return l.P == null ? null : InheritRPr(l.P, l.Offset);
    }

    public static void Delete(XElement body, int start, int length)
    {
        if (length <= 0) return;
        Pos a = Locate(body, start), b = Locate(body, start + length);
        if (a.P == b.P) DeleteIn(a.P, a.Offset, b.Offset);
        else
        {
            DeleteIn(a.P, a.Offset, ParaText(a.P).Length);
            foreach (var m in body.Elements(N.A + "p").Skip(a.Index + 1).Take(b.Index - a.Index - 1).ToList()) m.Remove();
            DeleteIn(b.P, 0, b.Offset);
            var end = a.P.Element(N.A + "endParaRPr");
            foreach (var r in Runs(b.P).ToList()) { r.Remove(); if (end != null) end.AddBeforeSelf(r); else a.P.Add(r); }
            if (ParaText(a.P).Length == ParaText(b.P).Length && a.Offset == 0 && b.P.Element(N.A + "pPr") is XElement pp && a.P.Element(N.A + "pPr") == null) a.P.AddFirst(new XElement(pp));
            b.P.Remove();
        }
        Normalize(a.P);
    }

    static void DeleteIn(XElement p, int from, int to)
    {
        if (to <= from) return;
        var keep = InheritRPr(p, from + 1);
        var e = SplitAt(p, to);
        var s = SplitAt(p, from);
        while (s != null && s != e) { var n = s.ElementsAfterSelf().FirstOrDefault(IsRun); s.Remove(); s = n; }
        if (!Runs(p).Any()) { p.Element(N.A + "endParaRPr")?.Remove(); p.Add(Rename(keep, "endParaRPr")); }
    }

    /// <summary>Inserts text that may contain '\n' and U+2028.</summary>
    public static void Insert(XElement body, int index, string text, XElement rPr = null)
    {
        if (text.Length == 0) return;
        var l = Locate(body, index);
        rPr ??= InheritRPr(l.P, l.Offset);
        var p = l.P;
        int off = l.Offset;
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                var n = new XElement(N.A + "p");
                if (p.Element(N.A + "pPr") is XElement pp) n.Add(new XElement(pp));
                var at = SplitAt(p, off);
                while (at != null) { var nx = at.ElementsAfterSelf().FirstOrDefault(IsRun); at.Remove(); n.Add(at); at = nx; }
                n.Add(p.Element(N.A + "endParaRPr") is XElement ep ? new XElement(ep) : Rename(rPr, "endParaRPr"));
                p.AddAfterSelf(n);
                Normalize(p);
                if (!Runs(p).Any() && p.Element(N.A + "endParaRPr") == null) p.Add(Rename(rPr, "endParaRPr"));
                p = n; off = 0;
            }
            var segs = lines[i].Split(Br);
            for (int s = 0; s < segs.Length; s++)
            {
                if (s > 0) { InsertRun(p, off, new XElement(N.A + "br", new XElement(rPr))); off++; }
                if (segs[s].Length > 0) { InsertRun(p, off, new XElement(N.A + "r", new XElement(rPr), new XElement(N.A + "t", Clean(segs[s])))); off += segs[s].Length; }
            }
            Normalize(p);
        }
    }

    static string Clean(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s) sb.Append(c < ' ' && c != '\t' || c == '￾' || c == '￿' ? ' ' : c);
        return sb.ToString();
    }

    static void InsertRun(XElement p, int offset, XElement run)
    {
        var at = SplitAt(p, offset);
        if (at != null) at.AddBeforeSelf(run);
        else if (p.Element(N.A + "endParaRPr") is XElement e) e.AddBeforeSelf(run);
        else p.Add(run);
    }

    /// <summary>Inserts a ready made element (field or equation) as one unit.</summary>
    public static void InsertElement(XElement body, int index, XElement run) { var l = Locate(body, index); InsertRun(l.P, l.Offset, run); }

    /// <summary>Joins neighbouring runs with the same properties and drops empty ones.</summary>
    public static void Normalize(XElement p)
    {
        XElement prev = null;
        foreach (var r in p.Elements().ToList())
        {
            if (r.Name != N.A + "r") { prev = null; continue; }
            if (RunText(r).Length == 0) { r.Remove(); continue; }
            if (prev != null && XNode.DeepEquals(prev.Element(N.A + "rPr"), r.Element(N.A + "rPr"))) { prev.Element(N.A + "t").Value += RunText(r); r.Remove(); continue; }
            prev = r;
        }
    }

    // ---- formatting ---------------------------------------------------------------

    static XElement EnsureRPr(XElement run)
    {
        var r = run.Element(N.A + "rPr");
        if (r == null) { r = new XElement(N.A + "rPr", new XAttribute("lang", "ja-JP")); run.AddFirst(r); }
        return r;
    }

    /// <summary>Applies an edit to the run properties of a range. A negative start means the whole body.</summary>
    public static void FormatRuns(XElement body, int start, int length, Action<XElement> edit)
    {
        int from = 0;
        bool all = start < 0;
        foreach (var p in body.Elements(N.A + "p").ToList())
        {
            int len = ParaText(p).Length, s = all ? 0 : Math.Max(0, start - from), e = all ? len : Math.Min(len, start + length - from);
            if (e > s)
            {
                var end = SplitAt(p, e);
                var r = SplitAt(p, s);
                while (r != null && r != end) { if (!IsMath(r)) edit(EnsureRPr(r)); r = r.ElementsAfterSelf().FirstOrDefault(IsRun); }
            }
            if (all || start <= from + len && start + length > from + len || len == 0 && start == from)
            {
                var ep = p.Element(N.A + "endParaRPr");
                if (ep == null) { ep = new XElement(N.A + "endParaRPr", new XAttribute("lang", "ja-JP")); p.Add(ep); }
                edit(ep);
            }
            Normalize(p);
            from += len + 1;
        }
    }

    public static List<XElement> ParasIn(XElement body, int start, int length)
    {
        var ps = body.Elements(N.A + "p").ToList();
        if (start < 0) return ps;
        int a = Locate(body, start).Index, b = Locate(body, start + length).Index;
        return ps.Skip(a).Take(b - a + 1).ToList();
    }

    public static XElement PPr(XElement p)
    {
        var e = p.Element(N.A + "pPr");
        if (e == null) { e = new XElement(N.A + "pPr"); p.AddFirst(e); }
        return e;
    }

    public static void FormatParas(XElement body, int start, int length, Action<XElement> edit) { foreach (var p in ParasIn(body, start, length)) edit(PPr(p)); }

    /// <summary>Replaces child elements of one choice group, e.g. all bullet kinds.</summary>
    public static void SetChoice(XElement host, string[] group, XElement value, string[] order)
    {
        host.Elements().Where(e => Array.IndexOf(group, e.Name.LocalName) >= 0).Remove();
        if (value != null) X.InsertOrdered(host, value, order);
    }

    static readonly string[] BulletKinds = { "buNone", "buChar", "buAutoNum", "buBlip" };

    public static void SetBullet(XElement pPr, XElement bullet, string font = null)
    {
        SetChoice(pPr, BulletKinds, bullet, X.PPrOrder);
        bool none = bullet == null || bullet.Name.LocalName == "buNone";
        if (none) { pPr.Set("marL", "0").Set("indent", "0"); return; }
        SetChoice(pPr, new[] { "buFont", "buFontTx" }, new XElement(N.A + "buFont", new XAttribute("typeface", font ?? (bullet.Name.LocalName == "buAutoNum" ? "+mj-lt" : "Arial"))), X.PPrOrder);
        int lvl = pPr.Int("lvl");
        bool num = bullet.Name.LocalName == "buAutoNum";
        pPr.Set("marL", (long)((num ? 457200 : 285750) + 457200 * lvl)).Set("indent", num ? "-457200" : "-285750");
    }

    public static void ChangeLevel(XElement p, int delta)
    {
        var pr = PPr(p);
        int old = pr.Int("lvl"), lvl = Math.Max(0, Math.Min(8, old + delta));
        if (lvl == old) return;
        pr.Set("lvl", lvl == 0 ? null : X.S((long)lvl));
        if (pr.Attribute("marL") != null) pr.Set("marL", (long)Math.Max(0, pr.Num("marL") + 457200 * (lvl - old)));
    }

    /// <summary>Moves the paragraphs of the range up or down; returns the index shift.</summary>
    public static int MoveParas(XElement body, int start, int length, bool up)
    {
        var l = ParasIn(body, start, length);
        if (l.Count == 0) return 0;
        var other = up ? l[0].ElementsBeforeSelf(N.A + "p").LastOrDefault() : l[l.Count - 1].ElementsAfterSelf(N.A + "p").FirstOrDefault();
        if (other == null) return 0;
        int shift = ParaText(other).Length + 1;
        other.Remove();
        if (up) l[l.Count - 1].AddAfterSelf(other); else l[0].AddBeforeSelf(other);
        return up ? -shift : shift;
    }

    public static void ChangeCase(XElement body, int start, int length, string mode)
    {
        int from = 0;
        bool begin = true;
        foreach (var p in body.Elements(N.A + "p"))
        {
            int len = ParaText(p).Length, s = start < 0 ? 0 : Math.Max(0, start - from), e = start < 0 ? len : Math.Min(len, start + length - from);
            if (e > s)
            {
                var end = SplitAt(p, e);
                var r = SplitAt(p, s);
                begin = true;
                for (; r != null && r != end; r = r.ElementsAfterSelf().FirstOrDefault(IsRun))
                {
                    if (r.Element(N.A + "t") is not XElement t) continue;
                    var sb = new StringBuilder();
                    foreach (var c in t.Value)
                    {
                        sb.Append(mode switch
                        {
                            "upper" => char.ToUpperInvariant(c),
                            "lower" => char.ToLowerInvariant(c),
                            "toggle" => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c),
                            "wide" => c == ' ' ? '　' : c > ' ' && c < '\u007F' ? (char)(c + 0xFEE0) : c,
                            "narrow" => c == '　' ? ' ' : c > '＀' && c < '｟' ? (char)(c - 0xFEE0) : c,
                            _ => begin ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c),
                        });
                        if (mode == "title") begin = !char.IsLetterOrDigit(c) && c != '\'';
                        else if (mode == "sentence") { if (c is '.' or '!' or '?') begin = true; else if (char.IsLetterOrDigit(c)) begin = false; }
                    }
                    t.Value = sb.ToString();
                }
            }
            Normalize(p);
            from += len + 1;
        }
    }

    /// <summary>Extracts a range as paragraphs so that it can be pasted with its formatting.</summary>
    public static List<XElement> Copy(XElement body, int start, int length)
    {
        var tmp = new XElement(body);
        int total = Plain(tmp).Length;
        Delete(tmp, start + length, total - start - length);
        Delete(tmp, 0, start);
        return tmp.Elements(N.A + "p").Select(p => { p.Element(N.A + "endParaRPr")?.Remove(); return new XElement(p); }).ToList();
    }

    public static int Paste(XElement body, int index, List<XElement> paras)
    {
        int at = index;
        for (int i = 0; i < paras.Count; i++)
        {
            if (i > 0)
            {
                Insert(body, at, "\n"); at++;
                var p = Locate(body, at).P;
                p.Element(N.A + "pPr")?.Remove();
                if (paras[i].Element(N.A + "pPr") is XElement pp) p.AddFirst(new XElement(pp));
            }
            foreach (var r in Runs(paras[i])) { InsertElement(body, at, new XElement(r)); at += RunText(r).Length; }
            Normalize(Locate(body, at).P);
        }
        return at;
    }

    // ---- field text -----------------------------------------------------------------

    public static string FieldText(XElement fld, int slideNumber)
    {
        var t = fld.Str("type") ?? "";
        if (t == "slidenum") return slideNumber > 0 ? slideNumber.ToString(X.Inv) : "‹#›";
        if (!t.StartsWith("datetime", StringComparison.Ordinal)) return (string)fld.Element(N.A + "t") ?? "";
        var ja = CultureInfo.GetCultureInfo("ja-JP");
        var n = DateTime.Now;
        return n.ToString(DateFormats.TryGetValue(t, out var f) ? f : "yyyy/M/d", ja);
    }

    public static readonly Dictionary<string, string> DateFormats = new()
    {
        ["datetime1"] = "yyyy/M/d",
        ["datetime2"] = "yyyy'年'M'月'd'日'dddd",
        ["datetime3"] = "yyyy'年'M'月'd'日'",
        ["datetime4"] = "yyyy'/'MM'/'dd",
        ["datetime5"] = "yy'/'M'/'d",
        ["datetime6"] = "yyyy'年'M'月'",
        ["datetime8"] = "yyyy/M/d H:mm",
        ["datetime9"] = "yyyy/M/d H:mm:ss",
        ["datetime10"] = "H:mm",
        ["datetime11"] = "H:mm:ss",
        ["datetime12"] = "tt h:mm",
    };
}
