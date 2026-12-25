namespace Hakushi;

/// <summary>A comment with its replies. Old and new file formats are both read; new comments use the old one, which every version opens.</summary>
sealed class Comment
{
    public string Author, Text;
    public DateTime Time;
    public Point Pos;
    public XElement El;
    public bool Modern, Resolved;
    public List<Comment> Replies = new();
}

static class Comments
{
    const string AuthorsType = N.Pml + "commentAuthors+xml", ListType = N.Pml + "comments+xml";

    static Part ListPart(Deck d, Part slide) => d.Pkg.Rels(slide).Where(r => Package.IsType(r, "comments")).Select(r => d.Pkg.Target(slide, r.Str("Id"))).FirstOrDefault(p => p?.Root.Name == N.P + "cmLst");
    static Part ModernPart(Deck d, Part slide) => d.Pkg.Rels(slide).Where(r => Package.IsType(r, "comments")).Select(r => d.Pkg.Target(slide, r.Str("Id"))).FirstOrDefault(p => p?.Root.Name == N.P188 + "cmLst");
    static Part AuthorPart(Deck d) => d.Pkg.TargetOfType(d.Pres, "commentAuthors");

    static DateTime Dt(string s) => DateTime.TryParse(s, X.Inv, DateTimeStyles.AssumeLocal, out var t) ? t : DateTime.MinValue;

    public static List<Comment> Read(Deck d, Part slide)
    {
        var res = new List<Comment>();
        if (ListPart(d, slide) is Part p)
        {
            var names = AuthorPart(d)?.Root.Elements().ToDictionary(a => a.Str("id"), a => a.Str("name")) ?? new Dictionary<string, string>();
            var byKey = new Dictionary<string, Comment>();
            foreach (var c in p.Root.Elements(N.P + "cm"))
            {
                var pos = c.Element(N.P + "pos");
                var m = new Comment { El = c, Author = names.TryGetValue(c.Str("authorId") ?? "", out var n) ? n : "", Text = (string)c.Element(N.P + "text") ?? "", Time = Dt(c.Str("dt")), Pos = new Point(pos.Num("x") / 6, pos.Num("y") / 6) };
                byKey[c.Str("authorId") + "/" + c.Str("idx")] = m;
                var par = c.Descendants(N.P15 + "parentCm").FirstOrDefault();
                if (par != null && byKey.TryGetValue(par.Str("authorId") + "/" + par.Str("idx"), out var top)) top.Replies.Add(m); else res.Add(m);
            }
        }
        if (ModernPart(d, slide) is Part q)
        {
            var names = d.Pkg.TargetOfType(d.Pres, "authors")?.Root.Elements().ToDictionary(a => a.Str("id"), a => a.Str("name")) ?? new Dictionary<string, string>();
            Comment One(XElement c) => new() { El = c, Modern = true, Author = names.TryGetValue(c.Str("authorId") ?? "", out var n) ? n : "", Text = Txt.Plain(c.Element(N.P188 + "txBody")), Time = Dt(c.Str("created")), Resolved = c.Str("status") is "resolved" or "closed" };
            foreach (var c in q.Root.Elements(N.P188 + "cm")) { var m = One(c); m.Replies.AddRange(c.Element(N.P188 + "replyLst")?.Elements().Select(One) ?? Enumerable.Empty<Comment>()); res.Add(m); }
        }
        return res;
    }

    public static void Add(Deck d, Part slide, string author, string text, Point pos, Comment parent = null)
    {
        if (parent?.Modern == true)
        {
            var l = parent.El.Element(N.P188 + "replyLst");
            if (l == null) { l = new XElement(N.P188 + "replyLst"); parent.El.Element(N.P188 + "txBody").AddBeforeSelf(l); }
            var ap2 = d.Pkg.TargetOfType(d.Pres, "authors");
            var au = ap2.Root.Elements().FirstOrDefault(a => a.Str("name") == author);
            if (au == null) { au = new XElement(N.P188 + "author", new XAttribute("id", Deck.NewGuid()), new XAttribute("name", author), new XAttribute("initials", Initials(author)), new XAttribute("userId", author), new XAttribute("providerId", "None")); ap2.Root.Add(au); }
            l.Add(new XElement(N.P188 + "reply", new XAttribute("id", Deck.NewGuid()), new XAttribute("authorId", au.Str("id")), new XAttribute("created", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fff", X.Inv)), new XElement(N.P188 + "txBody", new XElement(N.A + "bodyPr"), new XElement(N.A + "lstStyle"), text.Split('\n').Select(Txt.Para))));
            return;
        }
        var ap = AuthorPart(d);
        if (ap == null) { ap = d.Pkg.Add("/ppt/commentAuthors.xml", AuthorsType, XElement.Parse($"<p:cmAuthorLst {Template.NsDecl}/>")); d.Pkg.Relate(d.Pres, ap, "commentAuthors"); }
        var a = ap.Root.Elements().FirstOrDefault(x => x.Str("name") == author);
        if (a == null) { int id = ap.Root.Elements().Select(x => x.Int("id")).DefaultIfEmpty(-1).Max() + 1; a = new XElement(N.P + "cmAuthor", new XAttribute("id", id), new XAttribute("name", author), new XAttribute("initials", Initials(author)), new XAttribute("lastIdx", 0), new XAttribute("clrIdx", id)); ap.Root.Add(a); }
        int idx = a.Int("lastIdx") + 1;
        a.Set("lastIdx", X.S((long)idx));
        var p = ListPart(d, slide);
        if (p == null) { p = d.Pkg.Add(d.Pkg.NewName("/ppt/comments/comment{0}.xml"), ListType, XElement.Parse($"<p:cmLst {Template.NsDecl}/>")); d.Pkg.Relate(slide, p, "comments"); }
        var c = new XElement(N.P + "cm", new XAttribute("authorId", a.Str("id")), new XAttribute("dt", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fff", X.Inv)), new XAttribute("idx", idx),
            new XElement(N.P + "pos", new XAttribute("x", (int)(pos.X * 6)), new XAttribute("y", (int)(pos.Y * 6))), new XElement(N.P + "text", text));
        if (parent != null) c.Add(Shp.Frag($"<p:extLst><p:ext uri=\"{{C676402C-5697-4E1C-873F-D02D1690AC5C}}\"><p15:threadingInfo xmlns:p15=\"{N.P15}\" timeZoneBias=\"{-(int)TimeZoneInfo.Local.BaseUtcOffset.TotalMinutes}\"><p15:parentCm authorId=\"{parent.El.Str("authorId")}\" idx=\"{parent.El.Str("idx")}\"/></p15:threadingInfo></p:ext></p:extLst>"));
        p.Root.Add(c);
    }

    static string Initials(string s) => s.Length == 0 ? "?" : s.Substring(0, 1).ToUpperInvariant();

    public static void Edit(Comment c, string text)
    {
        if (c.Modern) Txt.SetPlain(c.El.Element(N.P188 + "txBody"), text); else c.El.Element(N.P + "text").Value = text;
    }

    public static void Resolve(Comment c, bool v) { if (c.Modern) c.El.Set("status", v ? "resolved" : null); }

    public static void Delete(Deck d, Part slide, Comment c)
    {
        foreach (var r in c.Replies) if (!r.Modern) r.El.Remove();
        var list = c.El.Parent;
        c.El.Remove();
        if (list.HasElements || list.Name.LocalName != "cmLst") return;
        foreach (var r in d.Pkg.Rels(slide).Where(r => Package.IsType(r, "comments") && d.Pkg.Target(slide, r.Str("Id"))?.Root == list).ToList()) r.Remove();
    }

    public static void DeleteAll(Deck d, Part slide) { foreach (var r in d.Pkg.Rels(slide).Where(r => Package.IsType(r, "comments")).ToList()) r.Remove(); }
}
