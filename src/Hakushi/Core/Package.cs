using System.IO.Compression;
using System.Xml;

namespace Hakushi;

/// <summary>One part of an OPC package. XML is parsed only when it is first needed.</summary>
sealed class Part
{
    public readonly string Name;
    public string ContentType;
    internal readonly Package Pkg;
    byte[] bytes;
    XDocument doc;

    /// <summary>Increases on every XML change; used as a cache key.</summary>
    public int Version { get; private set; }

    /// <summary>Root as it was before the first change of the open transaction.</summary>
    internal XElement Before;

    internal Part(Package pkg, string name, string contentType, byte[] data)
    {
        Pkg = pkg; Name = name; ContentType = contentType; bytes = data;
    }

    internal Part(Package pkg, string name, string contentType, XElement root)
    {
        Pkg = pkg; Name = name; ContentType = contentType; doc = new XDocument(root); Hook();
    }

    public XElement Root => Doc.Root;
    public bool IsXml => doc != null || Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || Name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);

    public byte[] Bytes
    {
        get
        {
            if (doc == null) return bytes;
            using var ms = new MemoryStream();
            WriteTo(ms);
            return ms.ToArray();
        }
        set { bytes = value; doc = null; Version++; }
    }

    XDocument Doc
    {
        get
        {
            if (doc == null) { doc = Parse(bytes); bytes = null; Hook(); }
            return doc;
        }
    }

    void Hook()
    {
        doc.Changing += (_, _) => { if (!Pkg.Suspended && Before == null) { Before = new XElement(doc.Root); Pkg.Touch(this); } };
        doc.Changed += (_, _) => Version++;
    }

    /// <summary>Puts another root in place and returns the detached previous one.</summary>
    internal XElement Swap(XElement root)
    {
        var old = Doc.Root;
        Pkg.Suspended = true;
        try { old.Remove(); doc.Add(root); }
        finally { Pkg.Suspended = false; }
        return old;
    }

    internal void WriteTo(Stream s)
    {
        if (doc == null) { s.Write(bytes, 0, bytes.Length); return; }
        using var w = XmlWriter.Create(s, new XmlWriterSettings { Encoding = new UTF8Encoding(false), CloseOutput = false });
        w.WriteStartDocument(true);
        WrapMath(doc.Root).WriteTo(w);
    }

    /// <summary>Equations are an extension: in the file their shape needs a plain alternative for older readers.</summary>
    static XElement WrapMath(XElement root)
    {
        var m = N.A14 + "m";
        static bool Bare(XElement s) => !s.Ancestors(N.MC + "AlternateContent").Any();
        if (!root.Descendants(m).Any(e => e.Ancestors().FirstOrDefault(a => a.Name.LocalName is "sp" or "graphicFrame") is XElement s && Bare(s))) return root;
        root = new XElement(root);
        foreach (var s in root.Descendants(m).Select(e => e.Ancestors().FirstOrDefault(a => a.Name.LocalName is "sp" or "graphicFrame")).Where(s => s != null && Bare(s)).Distinct().ToList())
        {
            var plain = new XElement(s);
            foreach (var e in plain.Descendants(m).ToList()) e.ReplaceWith(new XElement(N.A + "r", new XElement(N.A + "rPr", new XAttribute("lang", "ja-JP")), new XElement(N.A + "t", string.Concat(e.Descendants(N.M + "t").Select(t => t.Value)))));
            s.ReplaceWith(new XElement(N.MC + "AlternateContent", new XAttribute(XNamespace.Xmlns + "mc", N.MC.NamespaceName), new XElement(N.MC + "Choice", new XAttribute(XNamespace.Xmlns + "a14", N.A14.NamespaceName), new XAttribute("Requires", "a14"), new XElement(s)), new XElement(N.MC + "Fallback", plain)));
        }
        return root;
    }

    static XDocument UnwrapMath(XDocument d)
    {
        foreach (var ac in d.Descendants(N.MC + "AlternateContent").Where(a => a.Element(N.MC + "Choice").Str("Requires") == "a14" && a.Descendants(N.A14 + "m").Any()).ToList())
            if (ac.Element(N.MC + "Choice").Elements().FirstOrDefault() is XElement s && s.Name.LocalName is "sp" or "graphicFrame") ac.ReplaceWith(new XElement(ac.Element(N.MC + "Choice").Elements().First()));
        return d;
    }

    static XDocument Parse(byte[] data)
    {
        Stream src = new MemoryStream(data, false);
        // ISO "strict" files only differ in their namespace URIs.
        int head = Math.Min(data.Length, 4096);
        if (Encoding.UTF8.GetString(data, 0, head).Contains("purl.oclc.org/ooxml"))
        {
            var t = Encoding.UTF8.GetString(data)
                .Replace("http://purl.oclc.org/ooxml/officeDocument/relationships", "http://schemas.openxmlformats.org/officeDocument/2006/relationships")
                .Replace("http://purl.oclc.org/ooxml/officeDocument/math", N.M.NamespaceName)
                .Replace("http://purl.oclc.org/ooxml/drawingml/main", N.A.NamespaceName)
                .Replace("http://purl.oclc.org/ooxml/drawingml/chart", N.C.NamespaceName)
                .Replace("http://purl.oclc.org/ooxml/drawingml/diagram", N.DGM.NamespaceName)
                .Replace("http://purl.oclc.org/ooxml/presentationml/main", N.P.NamespaceName);
            src = new MemoryStream(Encoding.UTF8.GetBytes(t.TrimStart('﻿')));
        }
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var r = XmlReader.Create(src, settings);
        return UnwrapMath(XDocument.Load(r, LoadOptions.PreserveWhitespace));
    }
}

/// <summary>Undoable step: the parts it touched with the roots to swap back in.</summary>
sealed class Step
{
    public string Name;
    public string MergeKey;
    public List<KeyValuePair<Part, XElement>> Items = new();
    public object ViewBefore, ViewAfter;
}

/// <summary>Open Packaging Conventions container with transparent undo tracking.</summary>
sealed class Package
{
    /// <summary>Largest total size of the unpacked parts. Larger files are refused before anything is read.</summary>
    internal const long MaxEntry = 512L * 1024 * 1024;
    const int MaxUndo = 200;

    readonly Dictionary<string, Part> parts = new(StringComparer.OrdinalIgnoreCase);
    readonly List<Part> touched = new();
    readonly List<Step> undo = new(), redo = new();
    internal bool Suspended;

    public IEnumerable<Part> Parts => parts.Values;

    /// <summary>A part outside any file, for previews.</summary>
    public static Part Loose(XElement root) => new(new Package(), "/loose.xml", "application/xml", root);
    public Part this[string name] => name != null && parts.TryGetValue(name, out var p) ? p : null;
    public bool Dirty { get; private set; }
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;
    public string UndoName => undo.Count > 0 ? undo[undo.Count - 1].Name : null;
    public string RedoName => redo.Count > 0 ? redo[redo.Count - 1].Name : null;
    public bool HasOpenChanges => touched.Count > 0;

    internal void Touch(Part p) => touched.Add(p);
    public void MarkSaved() => Dirty = false;
    public void MarkDirty() => Dirty = true;

    // ---- undo -------------------------------------------------------------

    /// <summary>Closes the running transaction. Returns the parts it changed.</summary>
    public List<Part> Commit(string name, object viewBefore = null, object viewAfter = null, string mergeKey = null)
    {
        if (touched.Count == 0) return new List<Part>();
        var list = touched.ToList();
        var last = undo.Count > 0 ? undo[undo.Count - 1] : null;
        if (mergeKey != null && redo.Count == 0 && last?.MergeKey == mergeKey && list.All(p => last.Items.Any(i => i.Key == p)))
        {
            last.ViewAfter = viewAfter; // keep the older roots: typing coalesces into one step
        }
        else
        {
            var s = new Step { Name = name, MergeKey = mergeKey, ViewBefore = viewBefore, ViewAfter = viewAfter };
            foreach (var p in list) s.Items.Add(new KeyValuePair<Part, XElement>(p, p.Before));
            undo.Add(s);
            if (undo.Count > MaxUndo) undo.RemoveAt(0);
            redo.Clear();
        }
        foreach (var p in list) p.Before = null;
        touched.Clear();
        Dirty = true;
        return list;
    }

    /// <summary>Discards everything since the last commit.</summary>
    public List<Part> Rollback()
    {
        var list = touched.ToList();
        foreach (var p in list) { p.Swap(p.Before); p.Before = null; }
        touched.Clear();
        return list;
    }

    public void BreakMerge() { if (undo.Count > 0) undo[undo.Count - 1].MergeKey = null; }

    public List<Part> Undo(out object view) => Move(undo, redo, true, out view);
    public List<Part> Redo(out object view) => Move(redo, undo, false, out view);

    static List<Part> Move(List<Step> from, List<Step> to, bool back, out object view)
    {
        view = null;
        if (from.Count == 0) return new List<Part>();
        var s = from[from.Count - 1];
        from.RemoveAt(from.Count - 1);
        for (int i = 0; i < s.Items.Count; i++)
            s.Items[i] = new KeyValuePair<Part, XElement>(s.Items[i].Key, s.Items[i].Key.Swap(s.Items[i].Value));
        s.MergeKey = null;
        to.Add(s);
        s.Items[0].Key.Pkg.Dirty = true;
        view = back ? s.ViewBefore : s.ViewAfter;
        return s.Items.Select(i => i.Key).ToList();
    }

    public void ClearHistory()
    {
        foreach (var p in touched) p.Before = null;
        touched.Clear(); undo.Clear(); redo.Clear();
    }

    // ---- parts and relationships ------------------------------------------

    public Part Add(string name, string contentType, XElement root) => parts[name] = new Part(this, name, contentType, root);
    public Part Add(string name, string contentType, byte[] data) => parts[name] = new Part(this, name, contentType, data);

    public string NewName(string pattern)
    {
        for (int i = 1; ; i++) { var n = string.Format(X.Inv, pattern, i); if (!parts.ContainsKey(n)) return n; }
    }

    static string RelsName(string part)
    {
        if (part == "/") return "/_rels/.rels";
        int i = part.LastIndexOf('/');
        return part.Substring(0, i) + "/_rels/" + part.Substring(i + 1) + ".rels";
    }

    public static string Resolve(string basePart, string target)
    {
        if (target.StartsWith("/", StringComparison.Ordinal)) return target;
        var segs = basePart.Substring(0, basePart.LastIndexOf('/')).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var s in target.Split('/'))
        {
            if (s == "..") { if (segs.Count > 0) segs.RemoveAt(segs.Count - 1); }
            else if (s != "." && s.Length > 0) segs.Add(s);
        }
        return "/" + string.Join("/", segs);
    }

    static string Relative(string from, string to)
    {
        var a = from.Split('/'); var b = to.Split('/');
        int i = 0;
        while (i < a.Length - 1 && i < b.Length - 1 && string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) i++;
        return string.Concat(Enumerable.Repeat("../", a.Length - 1 - i)) + string.Join("/", b.Skip(i));
    }

    public XElement RelsRoot(string part, bool create = false)
    {
        var rp = this[RelsName(part)];
        if (rp == null)
        {
            if (!create) return null;
            rp = Add(RelsName(part), "application/vnd.openxmlformats-package.relationships+xml", new XElement(N.PR + "Relationships"));
        }
        return rp.Root;
    }

    public IEnumerable<XElement> Rels(Part p) => RelsRoot(p?.Name ?? "/")?.Elements(N.PR + "Relationship") ?? Enumerable.Empty<XElement>();

    public XElement Rel(Part p, string id) => id == null ? null : Rels(p).FirstOrDefault(r => r.Str("Id") == id);

    public Part Target(Part p, string id)
    {
        var r = Rel(p, id);
        return r == null || r.Str("TargetMode") == "External" ? null : this[Resolve(p?.Name ?? "/", r.Str("Target"))];
    }

    public static bool IsType(XElement rel, string kind) => rel.Str("Type")?.EndsWith("/" + kind, StringComparison.Ordinal) == true;

    public Part TargetOfType(Part p, string kind)
    {
        var r = Rels(p).FirstOrDefault(x => IsType(x, kind));
        return r == null ? null : Target(p, r.Str("Id"));
    }

    public string Relate(Part from, Part to, string type)
    {
        var baseName = from?.Name ?? "/";
        foreach (var r in Rels(from))
            if (r.Str("TargetMode") != "External" && r.Str("Type") == FullType(type) && string.Equals(Resolve(baseName, r.Str("Target")), to.Name, StringComparison.OrdinalIgnoreCase))
                return r.Str("Id");
        return AddRel(from, type, from == null ? to.Name.TrimStart('/') : Relative(baseName, to.Name), false);
    }

    public string RelateExternal(Part from, string type, string uri) => AddRel(from, type, uri, true);

    static string FullType(string t) => t.Contains("://") ? t : N.RT + t;

    string AddRel(Part from, string type, string target, bool external)
    {
        var root = RelsRoot(from?.Name ?? "/", true);
        var used = new HashSet<string>(root.Elements().Select(e => e.Str("Id")));
        int i = used.Count + 1;
        while (used.Contains("rId" + i)) i++;
        var e = new XElement(N.PR + "Relationship", new XAttribute("Id", "rId" + i), new XAttribute("Type", FullType(type)), new XAttribute("Target", target));
        if (external) e.Add(new XAttribute("TargetMode", "External"));
        root.Add(e);
        return "rId" + i;
    }

    public void RemoveRel(Part p, string id) => Rel(p, id)?.Remove();

    static readonly Dictionary<string, string> MediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["png"] = "image/png",
        ["jpg"] = "image/jpeg",
        ["jpeg"] = "image/jpeg",
        ["gif"] = "image/gif",
        ["bmp"] = "image/bmp",
        ["tif"] = "image/tiff",
        ["tiff"] = "image/tiff",
        ["svg"] = "image/svg+xml",
        ["emf"] = "image/x-emf",
        ["wmf"] = "image/x-wmf",
        ["ico"] = "image/x-icon",
        ["mp4"] = "video/mp4",
        ["m4v"] = "video/mp4",
        ["mov"] = "video/quicktime",
        ["avi"] = "video/x-msvideo",
        ["wmv"] = "video/x-ms-wmv",
        ["mp3"] = "audio/mpeg",
        ["wav"] = "audio/x-wav",
        ["m4a"] = "audio/mp4",
        ["wma"] = "audio/x-ms-wma",
        ["xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ["vtt"] = "text/vtt",
    };

    public static string MediaType(string ext) => MediaTypes.TryGetValue(ext.TrimStart('.'), out var t) ? t : "application/octet-stream";

    /// <summary>Adds binary content, sharing an existing identical part.</summary>
    public Part AddMedia(byte[] data, string ext)
    {
        ext = ext.TrimStart('.').ToLowerInvariant();
        foreach (var p in parts.Values)
            if (p.Name.StartsWith("/ppt/media/", StringComparison.OrdinalIgnoreCase) && !p.IsXml && p.Bytes.Length == data.Length && p.Name.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase) && p.Bytes.AsSpanEqual(data))
                return p;
        return Add(NewName("/ppt/media/media{0}." + ext), MediaType(ext), data);
    }

    // ---- load / save ------------------------------------------------------

    public static Package Load(Stream stream)
    {
        var pkg = new Package();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        Dictionary<string, string> defaults = new(StringComparer.OrdinalIgnoreCase), overrides = new(StringComparer.OrdinalIgnoreCase);
        var raw = new List<KeyValuePair<string, byte[]>>();
        long total = 0;
        foreach (var e in zip.Entries)
        {
            if (e.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
            total += e.Length;
            if (total > MaxEntry) throw new InvalidDataException("ファイルが大きすぎます (展開後 512 MB まで)。");
            // a zip bomb: a tiny entry that unpacks to hundreds of megabytes
            if (e.Length > 64L * 1024 * 1024 && e.Length > e.CompressedLength * 1000L) throw new InvalidDataException("ファイルが壊れているか、不正な圧縮が含まれています。");
            var buf = new byte[e.Length];
            using (var s = e.Open())
            {
                int off = 0, n;
                while (off < buf.Length && (n = s.Read(buf, off, buf.Length - off)) > 0) off += n;
            }
            var name = "/" + Uri.UnescapeDataString(e.FullName.Replace('\\', '/').TrimStart('/'));
            if (name.Equals("/[Content_Types].xml", StringComparison.OrdinalIgnoreCase))
            {
                var root = new Part(pkg, name, "", buf).Root;
                foreach (var d in root.Elements(N.CT + "Default")) defaults[d.Str("Extension")] = d.Str("ContentType");
                foreach (var o in root.Elements(N.CT + "Override")) overrides[o.Str("PartName")] = o.Str("ContentType");
            }
            else raw.Add(new KeyValuePair<string, byte[]>(name, buf));
        }
        if (defaults.Count + overrides.Count == 0) throw new InvalidDataException("プレゼンテーションファイルではありません。");
        foreach (var r in raw)
        {
            var ext = Path.GetExtension(r.Key).TrimStart('.');
            var ct = overrides.TryGetValue(r.Key, out var o) ? o : defaults.TryGetValue(ext, out var d) ? d : "application/octet-stream";
            pkg.parts[r.Key] = new Part(pkg, r.Key, ct, r.Value);
        }
        return pkg;
    }

    HashSet<string> Reachable()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var q = new Queue<string>();
        q.Enqueue("/");
        while (q.Count > 0)
        {
            var name = q.Dequeue();
            var rels = RelsRoot(name);
            if (rels == null) continue;
            seen.Add(RelsName(name));
            foreach (var r in rels.Elements())
            {
                if (r.Str("TargetMode") == "External") continue;
                var t = Resolve(name, Uri.UnescapeDataString(r.Str("Target") ?? ""));
                int hash = t.IndexOf('#');
                if (hash >= 0) t = t.Substring(0, hash);
                if (parts.ContainsKey(t) && seen.Add(t)) q.Enqueue(t);
            }
        }
        return seen;
    }

    /// <summary>Writes every part that is still reachable from the package root.</summary>
    public void Save(Stream stream)
    {
        var live = Reachable();
        var list = parts.Values.Where(p => live.Contains(p.Name)).ToList();
        var types = new XElement(N.CT + "Types",
            new XElement(N.CT + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(N.CT + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")));
        var defs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in list.Where(p => !p.IsXml))
        {
            var ext = Path.GetExtension(p.Name).TrimStart('.');
            if (ext.Length > 0 && !defs.ContainsKey(ext))
            {
                defs[ext] = p.ContentType;
                types.Add(new XElement(N.CT + "Default", new XAttribute("Extension", ext), new XAttribute("ContentType", p.ContentType)));
            }
        }
        foreach (var p in list)
        {
            if (p.Name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) continue;
            var ext = Path.GetExtension(p.Name).TrimStart('.');
            if (!p.IsXml && defs.TryGetValue(ext, out var d) && d == p.ContentType) continue;
            types.Add(new XElement(N.CT + "Override", new XAttribute("PartName", p.Name), new XAttribute("ContentType", p.ContentType)));
        }
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, true);
        Write(zip, "[Content_Types].xml", new Part(this, "/x.xml", "", types), CompressionLevel.Optimal);
        foreach (var p in list)
        {
            var ct = p.ContentType;
            bool packed = ct.StartsWith("video/", StringComparison.Ordinal) || ct.StartsWith("audio/", StringComparison.Ordinal) || ct == "image/png" || ct == "image/jpeg" || ct == "image/gif";
            Write(zip, p.Name.TrimStart('/'), p, packed ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
        }
    }

    static void Write(ZipArchive zip, string name, Part p, CompressionLevel level)
    {
        using var s = zip.CreateEntry(name, level).Open();
        p.WriteTo(s);
    }

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        Save(ms);
        return ms.ToArray();
    }
}

static class BytesExt
{
    public static bool AsSpanEqual(this byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }
}
