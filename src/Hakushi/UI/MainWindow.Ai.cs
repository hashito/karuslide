using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows.Threading;

namespace Hakushi;

/// <summary>
/// The AI protocol (かる AI 操作・プロトコル 1) of one window: the methods, and the named pipe \\.\pipe\karu.karuslide.&lt;pid&gt;
/// that takes one JSON request per line. Everything a person can do goes through <c>run</c> and the command registry.
/// </summary>
sealed partial class MainWindow
{
    /// <summary>Set for "ai --headless": the window stays off the screen and no pipe is opened.</summary>
    internal bool Headless;
    const double Pt = 72.0 / 96;

    /// <summary>Handles one request {id, method, params} and returns the reply {id, ok, result | error}.</summary>
    internal Dictionary<string, object> Reply(Dictionary<string, object> req)
    {
        var id = Ai.Get(req, "id");
        var method = Ai.Str(req, "method") ?? "";
        var p = Ai.Get(req, "params") as Dictionary<string, object> ?? new Dictionary<string, object>();
        try
        {
            var r = Call(method, p);
            return new Dictionary<string, object> { ["id"] = id, ["ok"] = true, ["result"] = r };
        }
        catch (Exception ex) when (ex is AiError or IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException or System.Xml.XmlException or System.Runtime.InteropServices.ExternalException or KeyNotFoundException or InvalidCastException or OverflowException or System.Reflection.TargetInvocationException or NullReferenceException)
        {
            if (ex is System.Reflection.TargetInvocationException { InnerException: Exception inner }) ex = inner;
            var e = ex as AiError ?? (ex is NullReferenceException or InvalidCastException ? new AiError("not_available", "今の状態では実行できません (選んでいるものや表示を確かめてください)。") : null);
            if (e != null && e != ex) { Log.Write(ex); ex = e; }
            var err = new Dictionary<string, object> { ["code"] = e?.Code ?? "failed", ["message"] = L.T(ex.Message) };
            if (e?.Need != null) { foreach (var n in e.Need) if (n.TryGetValue("message", out var m) && m is string ms) n["message"] = L.T(ms); err["need"] = e.Need; }
            if (Ai.Messages.Count > 0) err["messages"] = Ai.Messages.ToArray();
            if (e == null) Log.Write(ex);
            return new Dictionary<string, object> { ["id"] = id, ["ok"] = false, ["error"] = err };
        }
        finally { Later(); }
    }

    internal static readonly string[] Methods = { "hello", "help", "commands", "run", "state", "select", "read", "write", "open", "save", "saveAs", "export", "undo", "redo", "screenshot", "close" };

    object Call(string method, Dictionary<string, object> p)
    {
        Ai.Messages = new();
        switch (method)
        {
            case "hello": return new Dictionary<string, object> { ["app"] = "karuslide", ["name"] = App.Name, ["english"] = App.English, ["version"] = App.Version, ["protocol"] = 1, ["pid"] = System.Diagnostics.Process.GetCurrentProcess().Id, ["headless"] = Headless, ["methods"] = Methods };
            case "help": return AiHelp.Text;
            case "commands": return CommandList(Ai.Str(p, "query"), Ai.Str(p, "lang") is "ja" or "en" ? Ai.Str(p, "lang") : L.Lang);
            case "run": return RunForAi(p);
            case "state": return State();
            case "select": return SelectForAi(p);
            case "read": return Read(p);
            case "write": return Write(p);
            case "open":
                With(p, () => { Discard(p); OpenPath(Ai.OpenPath(Dialogs.DeckFilter, "開くプレゼンテーション")); });
                return State();
            case "save":
                With(p, () =>
                {
                    if (Ai.Str(p, "path") != null) { var f = Ai.SavePath("プレゼンテーション (*.pptx)|*.pptx", null); StoreNotes(); E.EndText(); E.Deck.SaveTo(f); Settings.AddRecent(f); DropRecovery(); }
                    else if (!Save()) throw new AiError("failed", "保存できませんでした。");
                });
                return State();
            case "saveAs":
                With(p, () => { if (!SaveAs()) throw new AiError("failed", "保存できませんでした。"); });
                return State();
            case "export": return Export(p);
            case "undo": E.Undo(); return State();
            case "redo": E.Redo(); return State();
            case "screenshot": return new Dictionary<string, object> { ["path"] = Screenshot(p) };
            case "close":
                With(p, () => Discard(p));
                DropChanges();
                Dispatcher.BeginInvoke((Action)Close, DispatcherPriority.Background);
                return new Dictionary<string, object> { ["closed"] = true };
            default: throw new AiError("not_found", $"メソッド「{method}」はありません。使えるもの: {string.Join(", ", Methods)}");
        }
    }

    /// <summary>Runs a with the parameters as AI arguments (dialogs read them, none is shown).</summary>
    void With(Dictionary<string, object> p, Action a) => Ai.Run(p, a);

    /// <summary>Ends text editing and forgets unsaved changes, so that closing asks nothing.</summary>
    internal void DropChanges() { if (E.Deck == null) return; E.EndText(); E.Deck.Pkg.MarkSaved(); }

    /// <summary>Unsaved changes are dropped only with discard: true.</summary>
    void Discard(Dictionary<string, object> p)
    {
        if (E.Deck?.Pkg.Dirty != true) return;
        if (!Ai.Bool(p, "discard")) throw Ai.Missing(Ai.Field("discard", "bool", true, false, null, "保存していない変更があります。捨てるなら discard: true (先に save してもよい)"));
        E.Deck.Pkg.MarkSaved();
    }

    // ---- commands ----------------------------------------------------------------------------------------------

    List<Dictionary<string, object>> CommandList(string query, string lang)
    {
        var q = Registry.Norm(query);
        var l = new List<Dictionary<string, object>>();
        foreach (var c in cmds.All)
        {
            if (q.Length > 0 && !(Matches(c, q) || c.Id.ToLowerInvariant().Contains(q))) continue;
            l.Add(Describe(c, q.Length > 0, lang));
        }
        return l;
    }

    Dictionary<string, object> Describe(Cmd c, bool menus, string lang)
    {
        var d = new Dictionary<string, object> { ["id"] = c.Id, ["name"] = L.In(lang, c.Name), ["group"] = L.In(lang, ChipOf(c)), ["tip"] = L.In(lang, c.Tip ?? ""), ["enabled"] = SafeEnabled(c) };
        if (c.Keys != null) d["keys"] = c.Keys;
        if (c.Checked != null) d["checked"] = Safe(c.Checked);
        var args = c.Args.Select(a => Ai.Field(a.Name, a.Type, a.Required, a.Default, a.Choices, a.Tip)).ToList();
        if (c.Menu != null)
        {
            List<string> names = null;
            if (menus) try { names = Ai.MenuChoices(c.Menu() ?? new object[0]).Select(x => x.Name).ToList(); } catch (Exception ex) when (ex is InvalidOperationException or NullReferenceException or ArgumentException) { names = null; }
            args.Add(Ai.Field("item", "choice", true, null, names?.Select(n => L.In(lang, n)), L.In(lang, names == null ? "メニューの項目 (query を付けて commands を呼ぶと一覧が出ます)" : "メニューの項目")));
        }
        d["args"] = args;
        foreach (var a in args) if (a.TryGetValue("message", out var m) && m is string ms) a["message"] = L.In(lang, ms);
        if (c.NoAi != null) d["notForAi"] = L.In(lang, c.NoAi);
        else if (c.Args.Count == 0 && c.Menu == null) d["note"] = L.In(lang, "引数なしで実行できます。ダイアログを使うコマンドは、足りない値を missing_args の need で返します");
        return d;
    }

    static bool SafeEnabled(Cmd c) { try { return c.Enabled(); } catch (Exception ex) when (ex is NullReferenceException or InvalidOperationException or ArgumentException) { return false; } }
    static bool Safe(Func<bool> f) { try { return f(); } catch (Exception ex) when (ex is NullReferenceException or InvalidOperationException or ArgumentException) { return false; } }

    object RunForAi(Dictionary<string, object> p)
    {
        var id = Ai.Str(p, "id") ?? throw Ai.Missing(Ai.Field("id", "string", true, null, null, "コマンドの id (commands で一覧)"));
        var c = cmds.Find(id) ?? throw new AiError("not_found", $"コマンド「{id}」はありません。commands で探してください。");
        if (c.NoAi != null) throw new AiError("not_supported", c.NoAi);
        if (!SafeEnabled(c)) throw new AiError("not_available", $"「{c.Name}」は今は使えません (選んでいるものやスライドを確かめてください)。");
        var args = Ai.Get(p, "args") as Dictionary<string, object> ?? new Dictionary<string, object>();
        string tool = null;
        Ai.Run(args, () =>
        {
            if (c.Direct != null && args.Count > 0 && c.Args.Any(a => args.ContainsKey(a.Name))) c.Direct(args);
            else c.Run();
        }, () =>
        {
            // a placing tool (shape, text box, pen...) chosen by the command or its menu is finished here with rect / points
            if (view.Tool != null) { tool = view.Tool; view.Script(args); }
        });
        var s = State();
        if (Ai.Messages.Count > 0) s["messages"] = Ai.Messages.ToArray();
        s["ran"] = c.Id;
        if (tool != null) s["placed"] = tool;
        return s;
    }

    // ---- state, select, read, write --------------------------------------------------------------------------

    Dictionary<string, object> State() => new()
    {
        ["file"] = E.Deck?.Path,
        ["title"] = Title,
        ["dirty"] = E.Deck?.Pkg.Dirty == true,
        ["slide"] = E.Index + 1,
        ["slides"] = E.Slides.Count,
        ["selection"] = E.Sel.Select(s => (object)Shp.Id(s)).ToArray(),
        ["editingText"] = E.Editing,
        ["view"] = mode,
        ["zoom"] = Math.Round(view.Zoom * 100),
        ["canUndo"] = E.Deck?.Pkg.CanUndo == true,
        ["canRedo"] = E.Deck?.Pkg.CanRedo == true,
        ["undo"] = E.Deck?.Pkg.UndoName,
        ["presenting"] = SlideShow.Current != null,
        ["presentingSlide"] = SlideShow.Current == null ? null : (object)(E.Slides.IndexOf(SlideShow.Current.Player.Current) + 1),
    };

    Part SlideArg(Dictionary<string, object> p, bool required = false)
    {
        if (Ai.Get(p, "slide") == null) { if (required) throw Ai.Missing(Ai.Field("slide", "number", true, null, null, "スライド番号 (1 から)")); return E.Part; }
        int i = (int)Ai.Num(p, "slide") - 1;
        if (i < 0 || i >= E.Slides.Count) throw new AiError("not_found", $"スライド {i + 1} はありません (全 {E.Slides.Count} 枚)。");
        return E.Slides[i];
    }

    /// <summary>A shape by id, name, or placeholder type ("title", "body", "subTitle"...).</summary>
    XElement ShapeArg(Part slide, object v)
    {
        var s = Convert.ToString(v, X.Inv);
        var all = Shp.Children(Shp.Tree(slide)).ToList();
        var hit = all.FirstOrDefault(x => Shp.Id(x).ToString(X.Inv) == s) ?? all.FirstOrDefault(x => Shp.Name(x) == s)
            ?? all.FirstOrDefault(x => Ctx.PhType(x) == s || s == "title" && Ctx.PhType(x) == "ctrTitle" || s == "body" && Ctx.PhType(x) is "obj" or null && Shp.AppPr(x)?.Element(N.P + "ph") != null && Ctx.PhType(x) != "title");
        return hit ?? throw new AiError("not_found", $"図形「{s}」はありません。read {{\"slide\": {E.Slides.IndexOf(slide) + 1}}} で ID を確かめてください。");
    }

    Dictionary<string, object> SelectForAi(Dictionary<string, object> p)
    {
        var slide = SlideArg(p);
        if (slide != E.Part) E.Go(slide);
        var want = Ai.Get(p, "shapes") is System.Collections.IEnumerable e and not string ? e.Cast<object>().ToList() : Ai.Get(p, "shape") is object one ? new List<object> { one } : null;
        if (Ai.Bool(p, "none")) E.Select(Enumerable.Empty<XElement>());
        else if (Ai.Bool(p, "all")) E.SelectAll();
        else if (want != null) E.Select(want.Select(x => ShapeArg(slide, x)).ToList());
        return State();
    }

    object Read(Dictionary<string, object> p)
    {
        if (Ai.Get(p, "slide") == null)
            return new Dictionary<string, object>
            {
                ["size"] = new[] { Math.Round(E.Deck.Size.Width * Pt, 2), Math.Round(E.Deck.Size.Height * Pt, 2) },
                ["unit"] = "pt",
                ["slides"] = E.Slides.Select((s, i) => new Dictionary<string, object> { ["slide"] = i + 1, ["title"] = Deck.Title(s), ["layout"] = Deck.LayoutName(E.Deck.LayoutOf(s)), ["hidden"] = Deck.IsHidden(s), ["shapes"] = Shp.Children(Shp.Tree(s)).Count(), ["notes"] = E.Deck.GetNotes(s) }).ToArray(),
                ["layouts"] = E.Deck.Masters.SelectMany(E.Deck.LayoutsOf).Select(Deck.LayoutName).Distinct().ToArray(),
            };
        var slide = SlideArg(p);
        var ctx = new Ctx(E.Deck, slide);
        if (Ai.Get(p, "shape") is object sh) return ShapeInfo(ShapeArg(slide, sh), ctx, true);
        return new Dictionary<string, object>
        {
            ["slide"] = E.Slides.IndexOf(slide) + 1,
            ["layout"] = Deck.LayoutName(E.Deck.LayoutOf(slide)),
            ["hidden"] = Deck.IsHidden(slide),
            ["notes"] = E.Deck.GetNotes(slide),
            ["unit"] = "pt",
            ["shapes"] = Shp.Children(Shp.Tree(slide)).Select(x => ShapeInfo(x, ctx, false)).ToArray(),
        };
    }

    static Dictionary<string, object> ShapeInfo(XElement e, Ctx ctx, bool detail)
    {
        var b = Shp.GetBox(e, ctx);
        var d = new Dictionary<string, object>
        {
            ["id"] = Shp.Id(e),
            ["name"] = Shp.Name(e),
            ["kind"] = Shp.IsPicture(e) ? "picture" : Shp.Media(e) != null ? "media" : Shp.Table(e) != null ? "table" : Shp.ChartRel(e) != null ? "chart" : Shp.IsGroup(e) ? "group" : Shp.IsLine(e) ? "line" : Shp.TxBody(e) != null ? "text" : Shp.Kind(e),
            ["x"] = Math.Round(b.X * Pt, 2),
            ["y"] = Math.Round(b.Y * Pt, 2),
            ["w"] = Math.Round(b.W * Pt, 2),
            ["h"] = Math.Round(b.H * Pt, 2),
        };
        if (b.Rot != 0) d["rot"] = b.Rot;
        if (Ctx.PhType(e) is string ph) d["placeholder"] = ph;
        else if (Shp.AppPr(e)?.Element(N.P + "ph") != null) d["placeholder"] = "body";
        var body = Shp.TxBody(e);
        if (body != null) d["text"] = Txt.Plain(body);
        if (Shp.SpPr(e)?.Element(N.A + "prstGeom")?.Str("prst") is string g) d["geometry"] = g;
        if (detail && body != null)
            d["paragraphs"] = body.Elements(N.A + "p").Select(pp => new Dictionary<string, object>
            {
                ["text"] = Txt.ParaText(pp),
                ["level"] = pp.El(N.A + "pPr").Int("lvl"),
                ["align"] = pp.El(N.A + "pPr").Str("algn"),
                ["runs"] = pp.Elements(N.A + "r").Select(r => RunInfo(r)).ToArray(),
            }).ToArray();
        if (detail && Shp.Table(e) is XElement tbl)
            d["cells"] = tbl.Elements(N.A + "tr").Select(tr => tr.Elements(N.A + "tc").Select(tc => Txt.Plain(tc.Element(N.A + "txBody"))).ToArray()).ToArray();
        if (detail && Shp.SpPr(e)?.Element(N.A + "solidFill")?.Element(N.A + "srgbClr")?.Str("val") is string fill) d["fill"] = "#" + fill;
        return d;
    }

    static Dictionary<string, object> RunInfo(XElement r)
    {
        var pr = r.Element(N.A + "rPr");
        var d = new Dictionary<string, object> { ["text"] = r.Element(N.A + "t")?.Value ?? "" };
        if (pr == null) return d;
        if (pr.Attribute("b") != null) d["bold"] = pr.Bool("b");
        if (pr.Attribute("i") != null) d["italic"] = pr.Bool("i");
        if (pr.Str("u") is string u && u != "none") d["underline"] = u;
        if (pr.Attribute("sz") != null) d["size"] = pr.Num("sz") / 100;
        if (pr.Element(N.A + "solidFill")?.Element(N.A + "srgbClr")?.Str("val") is string c) d["color"] = "#" + c;
        if ((pr.Element(N.A + "ea") ?? pr.Element(N.A + "latin"))?.Str("typeface") is string f) d["font"] = f;
        return d;
    }

    /// <summary>Changes text, place, size and format of one shape (or a new text box) as one step of undo.</summary>
    object Write(Dictionary<string, object> p)
    {
        var slide = SlideArg(p);
        if (slide != E.Part) E.Go(slide);
        E.EndText();
        var fmt = Ai.Get(p, "format") as Dictionary<string, object> ?? new Dictionary<string, object>();
        foreach (var k in new[] { "bold", "italic", "underline", "size", "color", "font", "fill", "align", "line" }) if (p.ContainsKey(k) && !fmt.ContainsKey(k)) fmt[k] = p[k];
        var sh = Ai.Get(p, "shape");
        string notes = Ai.Str(p, "notes");
        if (sh == null && notes == null) throw Ai.Missing(Ai.Field("shape", "shape", true, null, null, "図形の ID・名前・\"title\" など。新しいテキスト ボックスは \"new\""), Ai.Field("notes", "string", false, null, null, "ノートだけ書くとき"));
        XElement e = null;
        E.Do("AI の書き込み", () =>
        {
            if (notes != null) E.Deck.SetNotes(slide, notes);
            if (sh == null) return;
            if (Convert.ToString(sh, X.Inv) == "new")
            {
                var sz = E.Deck.Size;
                e = Shp.NewTextBox(new Box(sz.Width * .1, sz.Height * .4, sz.Width * .8, 60), "テキスト ボックス", false);
                E.Put(e);
            }
            else e = ShapeArg(slide, sh);
            if (Ai.Str(p, "text") is string text)
            {
                var body = Shp.TxBody(e);
                if (body == null)
                {
                    if (Shp.Kind(e) != "sp") throw new AiError("invalid_args", "この図形には文字を入れられません。");
                    body = new XElement(N.P + "txBody", new XElement(N.A + "bodyPr"), new XElement(N.A + "lstStyle"), new XElement(N.A + "p"));
                    var spPr = Shp.SpPr(e); (spPr.ElementsAfterSelf().LastOrDefault(x => x.Name.LocalName == "style") ?? spPr).AddAfterSelf(body);
                }
                if (!body.Elements(N.A + "p").Any()) body.Add(new XElement(N.A + "p"));
                Txt.SetPlain(body, text);
            }
            double? N0(string k) => Ai.Get(p, k) == null ? null : Ai.Num(p, k) / Pt;
            if (new[] { "x", "y", "w", "h", "rot" }.Any(p.ContainsKey))
            {
                var b = Shp.GetBox(e, new Ctx(E.Deck, slide));
                b.X = N0("x") ?? b.X; b.Y = N0("y") ?? b.Y; b.W = Math.Max(1, N0("w") ?? b.W); b.H = Math.Max(1, N0("h") ?? b.H);
                if (Ai.Get(p, "rot") != null) b.Rot = Ai.Num(p, "rot");
                Shp.SetBox(e, b);
            }
            if (fmt.Count > 0) Format(e, fmt);
        });
        var res = State();
        if (e != null) res["shape"] = ShapeInfo(e, new Ctx(E.Deck, slide), true);
        return res;
    }

    static void Format(XElement e, Dictionary<string, object> f)
    {
        var body = Shp.TxBody(e);
        if (body != null)
        {
            var runs = body.Descendants(N.A + "r").Select(r => r.Element(N.A + "rPr") ?? AddFirst(r, new XElement(N.A + "rPr", new XAttribute("lang", "ja-JP"))))
                .Concat(body.Descendants(N.A + "endParaRPr")).ToList();
            foreach (var pr in runs)
            {
                if (Ai.Get(f, "bold") != null) pr.SetAttributeValue("b", Ai.Bool(f, "bold") ? "1" : "0");
                if (Ai.Get(f, "italic") != null) pr.SetAttributeValue("i", Ai.Bool(f, "italic") ? "1" : "0");
                if (Ai.Get(f, "underline") != null) pr.SetAttributeValue("u", Ai.Get(f, "underline") is string us && us != "true" && us != "false" ? us : Ai.Bool(f, "underline") ? "sng" : "none");
                if (Ai.Get(f, "size") != null) pr.SetAttributeValue("sz", ((long)Math.Round(Math.Max(1, Math.Min(4000, Ai.Num(f, "size"))) * 100)).ToString(X.Inv));
                if (Ai.Str(f, "color") is string c) X.SetFill(pr, new XElement(N.A + "solidFill", Rgb(c)), X.RPrOrder);
                if (Ai.Str(f, "font") is string font)
                {
                    foreach (var n in new[] { "latin", "ea" }) { pr.Element(N.A + n)?.Remove(); X.InsertOrdered(pr, new XElement(N.A + n, new XAttribute("typeface", font)), X.RPrOrder); }
                }
            }
            if (Ai.Str(f, "align") is string al)
            {
                var v = al switch { "left" or "l" => "l", "center" or "ctr" => "ctr", "right" or "r" => "r", "justify" or "just" => "just", _ => throw new AiError("invalid_args", "align は left / center / right / justify") };
                foreach (var pp in body.Elements(N.A + "p")) { var pPr = pp.Element(N.A + "pPr") ?? AddFirst(pp, new XElement(N.A + "pPr")); pPr.SetAttributeValue("algn", v); }
            }
        }
        if (Ai.Str(f, "fill") is string fill)
        {
            var spPr = Shp.SpPr(e) ?? throw new AiError("invalid_args", "この図形は塗りつぶせません。");
            X.SetFill(spPr, fill is "none" or "なし" ? new XElement(N.A + "noFill") : new XElement(N.A + "solidFill", Rgb(fill)), X.SpPrOrder);
        }
        if (Ai.Str(f, "line") is string line)
        {
            var spPr = Shp.SpPr(e) ?? throw new AiError("invalid_args", "この図形には枠線がありません。");
            var ln = spPr.Element(N.A + "ln") ?? new XElement(N.A + "ln");
            if (ln.Parent == null) X.InsertOrdered(spPr, ln, X.SpPrOrder);
            ln.Elements().Where(x => x.Name.LocalName is "noFill" or "solidFill" or "gradFill" or "pattFill").Remove();
            ln.AddFirst(line is "none" or "なし" ? new XElement(N.A + "noFill") : new XElement(N.A + "solidFill", Rgb(line)));
        }
    }

    static XElement AddFirst(XElement parent, XElement child) { parent.AddFirst(child); return child; }

    static XElement Rgb(string c)
    {
        var h = c.Trim().TrimStart('#');
        if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, X.Inv, out _)) throw new AiError("invalid_args", $"色「{c}」は #RRGGBB で指定してください。");
        return new XElement(N.A + "srgbClr", new XAttribute("val", h.ToUpperInvariant()));
    }

    // ---- export, screenshot ---------------------------------------------------------------------------------

    object Export(Dictionary<string, object> p)
    {
        var path = Ai.Str(p, "path") ?? throw Ai.Missing(Ai.Field("path", "path", true, null, null, "書き出し先 (.pptx / .pdf / .png / .jpg / .mp4 / .gif)"));
        var fmt = (Ai.Str(p, "format") ?? System.IO.Path.GetExtension(path).TrimStart('.')).ToLowerInvariant();
        var args = new Dictionary<string, object>(p) { ["ok"] = true };
        With(args, () =>
        {
            switch (fmt)
            {
                case "pptx" or "ppsx" or "potx": { var f = Ai.SavePath($"{fmt}|*.{fmt}", null); StoreNotes(); E.EndText(); E.Deck.SaveTo(f, true); break; }
                case "pdf": ExportPdf(); break;
                case "png" or "jpg" or "jpeg" or "tif" or "bmp":
                    if (!Ai.Has("形式")) Ai.Args["形式"] = fmt == "jpeg" ? "JPEG" : fmt.ToUpperInvariant() == "JPG" ? "JPEG" : fmt.ToUpperInvariant() == "TIF" ? "TIFF" : fmt.ToUpperInvariant();
                    ExportImages(); break;
                case "mp4": ExportFilm(false); break;
                case "gif": ExportFilm(true); break;
                default: throw new AiError("invalid_args", "format は pptx / pdf / png / jpg / mp4 / gif のどれかです。");
            }
        });
        var r = new Dictionary<string, object> { ["path"] = System.IO.Path.GetFullPath(path), ["format"] = fmt };
        if (Ai.Messages.Count > 0) r["messages"] = Ai.Messages.ToArray();
        return r;
    }

    int shots;
    /// <summary>The window (or the slide alone with target: "slide") as PNG.</summary>
    string Screenshot(Dictionary<string, object> p)
    {
        var path = Ai.Str(p, "path") is string s ? System.IO.Path.GetFullPath(s) : System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"karuslide-{System.Diagnostics.Process.GetCurrentProcess().Id}-{++shots}.png");
        System.Windows.Media.Imaging.BitmapSource img;
        if (Ai.Str(p, "target") == "slide") img = Renderer.SlideBitmap(E.Deck, SlideArg(p), Ai.Get(p, "width") == null ? 1280 : Ai.Num(p, "width"));
        else
        {
            UpdateLayout();
            Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
            var root = (FrameworkElement)Content;
            if (root.ActualWidth < 1 || root.ActualHeight < 1) { var sz = new Size(Math.Max(800, ActualWidth), Math.Max(600, ActualHeight)); root.Measure(sz); root.Arrange(new Rect(sz)); root.UpdateLayout(); }
            var dpi = VisualTreeHelper.GetDpi(this);
            var rt = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY), 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
            var host = new DrawingVisual();
            using (var dc = host.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); }
            rt.Render(host);
            img = rt;
        }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        File.WriteAllBytes(path, Imaging.Png(img));
        return path;
    }

    // ---- the pipe -----------------------------------------------------------------------------------------------

    System.Threading.Thread pipeThread;
    volatile bool pipeStop;
    NamedPipeServerStream pipeNow;

    internal static string PipeName(int pid) => "karu.karuslide." + pid.ToString(X.Inv);

    /// <summary>Opens or closes the pipe as the setting says ("AI からの操作を受け付ける", on by default).</summary>
    internal void SyncPipe()
    {
        bool want = !Headless && Settings.Get("aipipe", true);
        if (want && pipeThread == null)
        {
            pipeStop = false;
            pipeThread = new System.Threading.Thread(Serve) { IsBackground = true, Name = "karu ai pipe" };
            pipeThread.Start();
        }
        else if (!want && pipeThread != null) StopPipe();
    }

    void StopPipe()
    {
        pipeStop = true;
        try { pipeNow?.Dispose(); } catch (ObjectDisposedException) { }
        pipeThread = null;
    }

    /// <summary>Only the signed-in user may connect; nothing over the network.</summary>
    static PipeSecurity Security()
    {
        var ps = new PipeSecurity();
        ps.SetAccessRuleProtection(true, false);
        ps.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
        ps.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return ps;
    }

    void Serve()
    {
        var name = PipeName(System.Diagnostics.Process.GetCurrentProcess().Id);
        while (!pipeStop)
        {
            try
            {
                using var s = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.None, 1 << 16, 1 << 16, Security());
                pipeNow = s;
                s.WaitForConnection();
                if (pipeStop) return;
                var utf8 = new UTF8Encoding(false);
                using var r = new StreamReader(s, utf8, false, 1 << 16, true);
                using var w = new StreamWriter(s, utf8, 1 << 16, true) { AutoFlush = true, NewLine = "\n" };
                string line;
                while (!pipeStop && (line = r.ReadLine()) != null)
                {
                    if (line.Trim().Length == 0) continue;
                    string reply;
                    try
                    {
                        var req = Ai.Json.DeserializeObject(line) as Dictionary<string, object> ?? throw new ArgumentException("JSON のオブジェクトを 1 行で送ってください。");
                        reply = Dispatcher.Invoke(() => Ai.Json.Serialize(Reply(req)));
                    }
                    catch (ArgumentException ex) { reply = Ai.Json.Serialize(new Dictionary<string, object> { ["id"] = null, ["ok"] = false, ["error"] = new Dictionary<string, object> { ["code"] = "bad_request", ["message"] = ex.Message } }); }
                    catch (InvalidOperationException ex) { reply = Ai.Json.Serialize(new Dictionary<string, object> { ["id"] = null, ["ok"] = false, ["error"] = new Dictionary<string, object> { ["code"] = "bad_request", ["message"] = ex.Message } }); }
                    w.WriteLine(reply);
                }
            }
            catch (IOException ex) { Log.Write(ex); System.Threading.Thread.Sleep(200); }
            catch (ObjectDisposedException) { return; }
            catch (UnauthorizedAccessException ex) { Log.Write(ex); return; }

        }
    }
}
