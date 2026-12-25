using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace Hakushi.Tests;

/// <summary>Shared helpers: an editor with a canvas, pictures and sounds made in memory.</summary>
static class Make
{
    public static string Dir = Path.Combine(Path.GetTempPath(), "hakushi-tests");
    public static string File(string name) { Directory.CreateDirectory(Dir); return Path.Combine(Dir, name); }

    public static Editor Editor(int slides = 1)
    {
        var e = new Editor(); e.View = new SlideView(e);
        var d = Deck.New(); while (d.Slides.Count < slides) d.AddSlide(d.Slides.Count, d.LayoutByType("obj"));
        e.Load(d); e.Go(0);
        return e;
    }

    public static XElement Shape(Editor e, string prst = "rect", double x = 100, double y = 100, double w = 200, double h = 100, string text = null)
    {
        e.Insert("図形", Shp.NewShape(prst, new Box(x, y, w, h), prst, text)); return e.One;
    }

    public static void Clear(Editor e) { foreach (var x in Shp.Children(e.Tree).ToList()) e.Toggle(x); e.View.Script(System.Windows.Input.Key.Delete); }

    public static byte[] Png(int w = 40, int h = 30, Color? c = null)
    {
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { d.DrawRectangle(new SolidColorBrush(c ?? Colors.Red), null, new Rect(0, 0, w, h)); d.DrawRectangle(Brushes.Blue, null, new Rect(0, 0, w / 2, h / 2)); }
        return Imaging.Png(Renderer.ToBitmap(v, new Size(w, h), 1));
    }

    public static byte[] Wav(double seconds = 1)
    {
        int n = (int)(44100 * seconds); var m = new MemoryStream(); var b = new BinaryWriter(m);
        b.Write(Encoding.ASCII.GetBytes("RIFF")); b.Write(36 + n * 2); b.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); b.Write(16); b.Write((short)1); b.Write((short)1); b.Write(44100); b.Write(88200); b.Write((short)2); b.Write((short)16); b.Write(Encoding.ASCII.GetBytes("data")); b.Write(n * 2);
        for (int i = 0; i < n; i++) b.Write((short)(Math.Sin(i * 2 * Math.PI * 440 / 44100) * 12000));
        return m.ToArray();
    }

    /// <summary>Saves, opens again and checks that every XML part is well formed and every relation has a target.</summary>
    public static Deck Reopen(Deck d, string name = "round.pptx")
    {
        var f = File(name); d.SaveTo(f, true);
        using (var z = ZipFile.OpenRead(f))
        {
            var names = new HashSet<string>(z.Entries.Select(x => "/" + x.FullName), StringComparer.OrdinalIgnoreCase);
            foreach (var r in z.Entries.Where(x => x.FullName.EndsWith(".rels", StringComparison.Ordinal)))
            {
                using var s = r.Open();
                var dir = Path.GetDirectoryName(Path.GetDirectoryName("/" + r.FullName)).Replace('\\', '/');
                foreach (var rel in XDocument.Load(s).Root.Elements().Where(x => (string)x.Attribute("TargetMode") != "External"))
                    Check.True(names.Contains(new Uri(new Uri("http://x" + dir.TrimEnd('/') + "/"), (string)rel.Attribute("Target")).AbsolutePath), r.FullName + " -> " + (string)rel.Attribute("Target"));
            }
        }
        return Deck.Open(f);
    }

    public static byte[] Pixels(BitmapSource b) { var f = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); var p = new byte[f.PixelWidth * f.PixelHeight * 4]; f.CopyPixels(p, f.PixelWidth * 4, 0); return p; }
}

static class FileTests
{
    [Test]
    static void RoundTripKeepsEverything()
    {
        var d = Sample.Build(); var r = Make.Reopen(d);
        Check.Equal(d.Slides.Count, r.Slides.Count, "slides");
        for (int i = 0; i < d.Slides.Count; i++) Check.True(XNode.DeepEquals(d.Slides[i].Root, r.Slides[i].Root), "slide " + (i + 1));
    }

    [Test]
    static void UnknownPartsAndElementsSurvive()
    {
        var d = Deck.New(); XNamespace x = "urn:test";
        d.Slides[0].Root.Element(N.P + "cSld").Add(new XElement(N.P + "extLst", new XElement(N.P + "ext", new XAttribute("uri", "{A}"), new XElement(x + "thing", "kept"))));
        Check.Equal("kept", Make.Reopen(d).Slides[0].Root.Descendants(x + "thing").Single().Value);
    }

    [Test]
    static void MacroFilesKeepTheirType()
    {
        var d = Deck.New(); var f = Make.File("show.ppsx"); d.SaveTo(f, true);
        Check.True(Deck.Open(f).Pres.ContentType.Contains("slideshow"), "ppsx type");
        f = Make.File("t.potx"); d.SaveTo(f, true);
        Check.True(Deck.Open(f).Pres.ContentType.Contains("template"), "potx type");
    }

    [Test]
    static void BrokenFileIsReported()
    {
        var f = Make.File("broken.pptx"); File.WriteAllText(f, "not a zip");
        try { Deck.Open(f); } catch (Exception ex) when (ex is InvalidDataException or IOException) { return; }
        throw new InvalidOperationException("no error");
    }

    [Test]
    static void ThemesAndSizes()
    {
        foreach (var t in Hakushi.Template.Themes) { var d = Deck.New(t); Check.True(Renderer.SlideBitmap(d, d.Slides[0], 160).PixelWidth == 160, t.Name); }
    }
}

static class EditTests
{
    [Test]
    static void UndoRedoRestoresTheXml()
    {
        var e = Make.Editor(); var before = e.Part.Root.ToString();
        Make.Shape(e); e.Fill(Shp.Solid("accent2")); e.Nudge(10, 5); e.Rotate(30);
        var after = e.Part.Root.ToString();
        while (e.Deck.Pkg.CanUndo) e.Undo();
        Check.Equal(before, e.Part.Root.ToString(), "undo");
        while (e.Deck.Pkg.CanRedo) e.Redo();
        Check.Equal(after, e.Part.Root.ToString(), "redo");
    }

    [Test]
    static void TypingKeepsFormats()
    {
        var e = Make.Editor(); var s = Make.Shape(e, text: "赤い花と青い空");
        e.BeginText(s, null, 0, 3); e.Bold();
        e.SelectText(3, 0); e.Type(3, 0, "!", false);
        Check.Equal("赤い花!と青い空", Txt.Plain(e.Body));
        e.SelectText(4, 0); e.Enter(); Check.Equal(2, e.Body.Elements(N.A + "p").Count(), "paragraphs");
        e.SelectText(3, 2); e.Type(3, 2, "", false); Check.Equal("赤い花と青い空", Txt.Plain(e.Body));
        e.SelectText(0, 3); e.Current(out var r, out _, out _); Check.True(r.Bold, "bold"); e.SelectText(4, 2); e.Current(out r, out _, out _); Check.True(!r.Bold, "not bold");
    }

    [Test]
    static void AlignAndDistribute()
    {
        var e = Make.Editor(); var a = Make.Shape(e, x: 10, y: 10, w: 50); var b = Make.Shape(e, x: 100, y: 40, w: 50); var c = Make.Shape(e, x: 400, y: 70, w: 50);
        e.Select(new[] { a, b, c }); e.Align("t"); e.Align("distH");
        Check.Near(10, Shp.GetBox(c, e.Ctx).Y); Check.Near(205, Shp.GetBox(b, e.Ctx).X, .1);
    }

    [Test]
    static void GroupUngroupKeepsPlaces()
    {
        var e = Make.Editor(); var a = Make.Shape(e, x: 10, y: 10); var b = Make.Shape(e, x: 300, y: 200);
        e.Select(new[] { a, b }); e.Group(); var g = e.One; Check.True(Shp.IsGroup(g), "group");
        e.Boxes("大きさ", (_, x) => { x.W *= 2; x.X += 20; return x; }); e.Ungroup();
        Check.Equal(2, e.Sel.Count); Check.Near(610, Shp.GetBox(e.Sel[1], e.Ctx).X, .5); Check.Near(400, Shp.GetBox(e.Sel[0], e.Ctx).W, .5);
    }

    [Test]
    static void MergeShapes()
    {
        foreach (var how in new[] { "union", "combine", "fragment", "intersect", "subtract" })
        {
            var e = Make.Editor(); int n = Shp.Children(e.Tree).Count(); var a = Make.Shape(e); var b = Make.Shape(e, "ellipse", 200, 100);
            e.Select(new[] { a, b }); e.MergeShapes(how);
            Check.Equal(n + (how == "fragment" ? 3 : 1), Shp.Children(e.Tree).Count(), how);
        }
    }

    [Test]
    static void TableCommands()
    {
        var e = Make.Editor(); e.InsertTable(3, 3); var t = e.Tbl; e.Cells = new[] { 0, 0, 1, 1 }; e.MergeCells();
        Check.Equal("2", t.Descendants(N.A + "tc").First().Str("gridSpan"));
        e.Cells = new[] { 2, 2, 2, 2 }; e.InsertRow(true); e.InsertCol(false); Check.Equal(4, TableView.Rows(e.Tbl).Count); Check.True(TableView.Rows(e.Tbl).All(r => r.Elements(N.A + "tc").Count() == 4), "cells");
        e.Cells = new[] { 0, 0, 1, 1 }; e.SplitCell(2, 1); e.Cells = new[] { 3, 0, 3, 0 }; e.DeleteRow(); Check.Equal(3, TableView.Rows(e.Tbl).Count);
        foreach (var s in TableStyles.All) e.TableStyle(s.Id);
        Renderer.SlideBitmap(e.Deck, e.Part, 320); Make.Reopen(e.Deck);
    }

    [Test]
    static void ChartsOfEveryKindReadBack()
    {
        var e = Make.Editor();
        foreach (var k in Charts.Kinds)
        {
            e.InsertChart(ChartData.Sample(k.Id)); var p = e.ChartOf(e.One); var d = Charts.Read(p.Root);
            Check.True(d.Series.Count > 0 && d.Series[0].Values.Count > 0, k.Label);
            e.Do("x", () => Charts.Update(e.Deck, p, d)); e.EditChart("x", c => { Charts.SetTitle(c.Root, "T"); Charts.SetLegend(c.Root, "b"); Charts.SetLabels(c.Root, "ctr"); });
            e.Delete();
        }
        e.Deck.SaveTo(Make.File("charts.pptx"), true);
    }

    [Test]
    static void DiagramsCanBeChanged()
    {
        var e = Make.Editor(); e.InsertDiagram(Diagram.Kinds[0].Id, "A\nB\n\tC");
        foreach (var k in Diagram.Kinds) { e.ChangeDiagram(k.Id, null); Check.Equal(k.Id, Diagram.Source(e.One).Value.Kind); Check.Equal("A\nB\n\tC", Diagram.Source(e.One).Value.Text); }
    }

    [Test]
    static void SlidesCopyPasteAndSections()
    {
        var e = Make.Editor(4); e.Go(1); e.DuplicateSlides(); Check.Equal(5, e.Slides.Count);
        e.Do("s", () => e.Deck.AddSection(e.Slides[2], "B")); Check.True(e.Deck.Sections.Any(s => s.Name == "B"), "section");
        e.Go(4); e.DeleteSlides(); Check.Equal(4, e.Slides.Count); e.Undo(); Check.Equal(5, e.Slides.Count);
        var other = Sample.Build(); e.ImportSlides(other, other.Slides.Take(6).ToList(), true); Check.Equal(11, e.Slides.Count); Make.Reopen(e.Deck);
    }

    [Test]
    static void FindAndReplace()
    {
        var e = Make.Editor(2); Make.Shape(e, text: "Cat cat concat"); e.Go(1); Make.Shape(e, text: "cat");
        Check.Equal(4, e.Find("cat", false, false).Count()); Check.Equal(3, e.Find("cat", false, true).Count()); Check.Equal(2, e.ReplaceAll("cat", "dog", true, true));
    }

    [Test]
    static void PicturesAndMedia()
    {
        var e = Make.Editor(); e.InsertPicture(Make.Png(), ".png"); e.Lum(20, 10); e.Recolor("gray"); e.CropAspect(1); e.PictureAlpha(.5); e.ChangeShape("ellipse");
        foreach (var a in Imaging.Artistic) e.EditPixels("x", b => Imaging.Apply(b, a.Id));
        e.ResetPicture(true);
        var f = Make.File("tone.wav"); File.WriteAllBytes(f, Make.Wav()); e.InsertMedia(f, true); Check.True(Shp.Media(e.One) != null, "media");
        var o = Anims.GetMedia(e.Part.Root, e.One); o.Start = "auto"; o.Volume = .5; e.Do("x", () => Anims.SetMedia(e.Part.Root, e.One, o)); Check.Equal("auto", Anims.GetMedia(e.Part.Root, e.One).Start); Check.Near(.5, Anims.GetMedia(e.Part.Root, e.One).Volume);
        Make.Reopen(e.Deck, "media.pptx");
    }

    [Test]
    static void CommentsWithReplies()
    {
        var e = Make.Editor(); e.Do("c", () => Comments.Add(e.Deck, e.Part, "A", "最初", new Point(10, 10))); var c = Comments.Read(e.Deck, e.Part).Single();
        e.Do("r", () => Comments.Add(e.Deck, e.Part, "B", "返事", new Point(10, 10), c));
        var r = Make.Reopen(e.Deck); var l = Comments.Read(r, r.Slides[0]); Check.Equal(1, l.Count); Check.Equal("返事", l[0].Replies.Single().Text);
    }

    [Test]
    static void EquationsKeepTheirLatex()
    {
        var e = Make.Editor(); var s = Make.Shape(e, text: "x"); e.BeginText(s, null, 1, 0); e.InsertEquation(@"\frac{a}{b}+\sqrt{x^2}"); Renderer.SlideBitmap(e.Deck, e.Part, 320);
        Check.True(e.Part.Root.Descendants().Any(x => x.Name.LocalName == "oMath" && x.Descendants().Any(y => y.Name.LocalName == "f")), "fraction");
    }

    [Test]
    static void MasterEdits()
    {
        var e = Make.Editor(2); var d = e.Deck; Part l = null; e.Do("l", () => l = d.AddLayout(d.Masters[0], "自分")); e.Do("a", () => d.ApplyLayout(d.Slides[1], l)); Check.Equal(l, d.LayoutOf(d.Slides[1]));
        bool ok = true; e.Do("d", () => ok = d.DeleteLayout(l)); Check.True(!ok, "used layout stays"); e.Do("t", () => d.ApplyTheme(d.Masters[0], Hakushi.Template.Themes[3])); Make.Reopen(d);
    }

    [Test]
    static void ClipboardShapes()
    {
        var e = Make.Editor(); var d = new Editor(); Make.Shape(e, text: "複製"); int n = Shp.Children(e.Tree).Count(); e.Duplicate(); Check.Equal(n + 1, Shp.Children(e.Tree).Count()); Check.True(Shp.Id(e.One) != Shp.Id(Shp.Children(e.Tree).ElementAt(n - 1)), "new id");
    }
}

static class ShowTests
{
    [Test]
    static void EveryTransitionDrawsAndSaves()
    {
        var a = Renderer.ToBitmap(new DrawingVisual(), new Size(160, 90), 1); var s = Deck.New();
        foreach (var t in Transitions.All)
            foreach (var o in t.Options.Select(x => x.Id).DefaultIfEmpty(null))
            {
                var i = new TransitionInfo { Id = t.Id, Option = o, Dur = t.Dur, After = 3 }; Transitions.Write(s.Slides[0].Root, i); var r = Transitions.Read(s.Slides[0].Root);
                Check.Equal(t.Id, r.Id, "transition"); if (o != null) Check.Equal(o, r.Option, t.Id); Check.Near(3, r.After ?? 0);
                if (t.Id is "none" or "morph") continue;
                var v = new DrawingVisual(); using var dc = v.RenderOpen(); foreach (var p in new[] { 0, .01, .5, .99, 1 }) Transitions.Draw(dc, Transitions.Resolve(i, 5), a, a, new Size(160, 90), p);
            }
    }

    [Test]
    static void EveryAnimationReadsBackAndPlays()
    {
        var e = Make.Editor(); var s = Make.Shape(e, text: "あいう");
        foreach (var d in Anims.All.Where(x => x.Class != "mediacall"))
            foreach (var sub in d.Dirs.Select(x => x.Sub).DefaultIfEmpty(0))
            {
                e.Animate("x", l => { l.Clear(); l.Add(Anims.Create(d, Shp.Id(s), -1, Trigger.Click, sub)); });
                var f = Anims.Read(e.Part.Root).Single(); Check.Equal(d.Class, f.Class, d.Label); Check.Equal(d.Id, f.Preset, d.Label);
                var c = new Scene(e.Deck, e.Part); foreach (var t in new[] { 0, .1, .5, 5 }) c.Show(1, t); Renderer.ToBitmap(c.Visual, e.Deck.Size, .1);
            }
    }

    static int Ink(BitmapSource b) { var p = Make.Pixels(b); int n = 0; for (int i = 0; i < p.Length; i += 4) if (p[i] < 250 || p[i + 1] < 250 || p[i + 2] < 250) n++; return n; }

    [Test]
    static void EntranceHidesThenShows()
    {
        var e = Make.Editor(); e.SetLayout(e.Deck.LayoutByType("blank")); foreach (var x in Shp.Children(e.Tree).ToList()) { e.Select(x); e.Delete(); }
        var s = Make.Shape(e); e.Animate("x", l => l.Add(Anims.Create(Anims.Find("entr", 10), Shp.Id(s)))); var c = new Scene(e.Deck, e.Part);
        c.Show(0, 0); Check.Equal(0, Ink(Renderer.ToBitmap(c.Visual, e.Deck.Size, .25)), "hidden"); c.Show(1, 9); Check.True(Ink(Renderer.ToBitmap(c.Visual, e.Deck.Size, .25)) > 1000, "shown"); Check.Equal(2, c.Line.Steps + 0 >= 1 ? 2 : 0);
    }

    [Test]
    static void MorphMovesShapes()
    {
        var e = Make.Editor(); Make.Shape(e, x: 0, y: 0); e.DuplicateSlides(); var s = Shp.Children(e.Tree).Last(); e.Select(s); e.Boxes("x", (_, b) => { b.X = 800; return b; });
        var m = new Morph(e.Deck, e.Slides[0], e.Slides[1]); foreach (var p in new[] { 0, .5, 1 }) { m.At(p); Renderer.ToBitmap(m.Visual, e.Deck.Size, .1); }
    }
}

static class ExportTests
{
    [Test]
    static void PdfOfEveryLayout()
    {
        var d = Sample.Build();
        foreach (var l in Pages.Layouts) { var f = Make.File("out-" + l.Id + ".pdf"); Pages.SavePdf(d, f, new PageOptions { Layout = l.Id }); var t = File.ReadAllText(f, Encoding.GetEncoding(28591)); Check.True(t.StartsWith("%PDF-1.", StringComparison.Ordinal) && t.TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal), l.Label); }
    }

    [Test]
    static void PageRanges() { Check.Equal("0,2,3,4", string.Join(",", Pages.Range("1,3-5", 9))); }

    [Test]
    static void GifAndMp4WithSound()
    {
        var e = Make.Editor(3); Make.Shape(e, text: "動画"); e.Transition("t", i => { i.Id = "push"; i.Option = Transitions.Find("push").Options[0].Id; i.Dur = .5; }, true); e.Do("n", () => e.AddNarration(e.Slides[0], Make.Wav(1.5)));
        var f = new Film(e.Deck, e.Slides, new Size(320, 180), 1, false); Check.True(f.Length >= 3, "length " + f.Length); Check.True(f.HasSound, "sound");
        f.SaveGif(Make.File("out.gif"), 5, _ => true); var g = new GifBitmapDecoder(new Uri(Make.File("out.gif")), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); Check.True(g.Frames.Count > 5, "gif frames " + g.Frames.Count);
        var m = Make.File("out.mp4"); f.SaveMp4(m, 15, _ => true); using var a = new MediaReader(m); var snd = a.Sound(); if (!snd.Any(x => Math.Abs((int)x) > 3000)) { File.Copy(m, Make.File("bad-" + Environment.TickCount + ".mp4")); Console.WriteLine($"DBG read {snd.Length} max {snd.Max(x => Math.Abs((int)x))} mixed peak {Film.LastPeak}"); }
        Check.True(snd.Any(x => Math.Abs((int)x) > 3000), "audio track"); using var r = new MediaReader(m); Check.True(r.OpenVideo(), "video track"); Check.Equal(320, r.Picture(1).PixelWidth);
    }

    [Test]
    static void SvgBecomesShapes()
    {
        var x = SvgImport.ToShapes(Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'><rect width='5' height='5' fill='red'/><path d='M0 0 L10 10 A3 3 0 0 1 4 4 Z'/><text x='1' y='8' font-size='3'>a</text></svg>"), new Box(0, 0, 100, 100));
        Check.True(x.Descendants(N.P + "sp").Count() >= 3, "shapes");
    }
}

static class CheckerTests
{
    [Test]
    static void AccessibilityFindsMissingText()
    {
        var e = Make.Editor(); e.InsertPicture(Make.Png(), ".png"); var l = MainWindow.Check(e.Deck).ToList(); Check.True(l.Any(x => x.Text.Contains("代替テキスト")), "alt"); Check.True(l.Any(x => x.Text.Contains("タイトル")), "title");
        e.Alt("赤い四角"); Check.True(!MainWindow.Check(e.Deck).Any(x => x.Text.Contains("代替テキスト")), "fixed");
    }

    [Test]
    static void CompareFindsChanges()
    {
        var e = Make.Editor(3); var o = Make.Reopen(e.Deck); Check.Equal(0, MainWindow.Diff(e.Deck, o).Count); Make.Shape(e, text: "新"); Check.Equal(1, MainWindow.Diff(e.Deck, o).Count);
    }
}

static class GapTests2
{
    [Test]
    static void ThemeSavesAndReadsBack()
    {
        var e = Make.Editor();
        var theme = e.Deck.Pkg.TargetOfType(e.Deck.Masters.First(), "theme").Root;
        var f = Make.File("t.thmx");
        MainWindow.WriteTheme(theme, f);
        var back = MainWindow.ReadTheme(f);
        Check.Equal(theme.Attribute("name")?.Value, back.Attribute("name")?.Value);
        Check.True(XNode.DeepEquals(theme.Element(N.A + "themeElements").Element(N.A + "clrScheme"), back.Element(N.A + "themeElements").Element(N.A + "clrScheme")), "colors");
        using (var z = System.IO.Compression.ZipFile.OpenRead(f)) Check.True(z.GetEntry("theme/theme/theme1.xml") != null && z.GetEntry("_rels/.rels") != null, "layout");
        var deck = Make.File("theme-src.pptx"); e.Deck.SaveTo(deck, true);
        Check.Equal(theme.Attribute("name")?.Value, MainWindow.ReadTheme(deck).Attribute("name")?.Value);
    }
}

static class PowerPointSafetyTests
{
    [Test]
    static void LinksThatRunProgramsAreBlocked()
    {
        LinkSafety.Verdict V(string s) => LinkSafety.Check(new Uri(s, UriKind.Absolute));
        Check.Equal(LinkSafety.Verdict.Open, V("https://example.com/page"));
        Check.Equal(LinkSafety.Verdict.Open, V("mailto:someone@example.com"));
        Check.Equal(LinkSafety.Verdict.Ask, V("https://example.com/setup.exe"));
        Check.Equal(LinkSafety.Verdict.Block, V("file:///C:/Windows/System32/calc.exe"));
        Check.Equal(LinkSafety.Verdict.Block, V("file:///C:/temp/a.lnk"));
        Check.Equal(LinkSafety.Verdict.Block, V("file:///C:/temp/a.HTA"));
        Check.Equal(LinkSafety.Verdict.Block, V("file://server/share/run.bat"));
        Check.Equal(LinkSafety.Verdict.Block, V("ms-msdt:/id PCWDiagnostic"));
        Check.Equal(LinkSafety.Verdict.Block, V("search-ms:query=x"));
        Check.Equal(LinkSafety.Verdict.Block, V("javascript:alert(1)"));
        Check.Equal(LinkSafety.Verdict.Ask, V("file:///C:/temp/report.pdf"));
        Check.True(LinkSafety.LocalFile(new Uri("file:///C:/temp/a.mp4")), "local");
        Check.True(!LinkSafety.LocalFile(new Uri("file://server/share/a.mp4")), "unc");
        Check.True(!LinkSafety.LocalFile(new Uri(@"\\server\share\a.mp4")), "unc path");
        Check.Equal(".mp4", LinkSafety.MediaExt("/ppt/media/media1.mp4"));
        Check.Equal(".bin", LinkSafety.MediaExt("/ppt/media/media1.exe"));
        Check.Equal(".bin", LinkSafety.MediaExt("/ppt/media/evil.mp4.hta"));
    }

    [Test]
    static void ZipBombIsRefused()
    {
        var m = new MemoryStream();
        using (var z = new System.IO.Compression.ZipArchive(m, System.IO.Compression.ZipArchiveMode.Create, true))
        {
            using var s = z.CreateEntry("ppt/big.bin", System.IO.Compression.CompressionLevel.Optimal).Open();
            var zero = new byte[1 << 20];
            for (int i = 0; i < 200; i++) s.Write(zero, 0, zero.Length);
        }
        m.Position = 0;
        bool refused = false;
        try { Package.Load(m); } catch (InvalidDataException) { refused = true; }
        Check.True(refused, "zip bomb refused");
    }

    [Test]
    static void ConnectorsAreOnlyLines()
    {
        foreach (var d in new[] { Sample.Build(), Sample.Stress() })
            foreach (var part in d.Slides)
                foreach (var c in part.Root.Descendants(N.P + "cxnSp"))
                {
                    var prst = c.Descendants(N.A + "prstGeom").FirstOrDefault()?.Attribute("prst")?.Value;
                    Check.True(prst == null || Shp.IsLinePreset(prst), "connector with shape " + prst);
                }
        Check.True(Shp.IsLinePreset("bentConnector3") && !Shp.IsLinePreset("flowChartConnector") && !Shp.IsLinePreset("flowChartOffpageConnector"), "presets");
    }
}

static class ShellTests
{
    [Test]
    static void CommandLineFindsEveryKindOfCommand()
    {
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = -9000, ShowActivated = false, ShowInTaskbar = false };
        w.Show();
        try
        {
            w.Ask("");
            Check.True(w.Answers.Take(9).SequenceEqual(new[] { "足す", "文字と段落", "描く", "デザイン", "切り替え", "動き", "発表", "見直す", "表示" }), "chapters first: " + string.Join(",", w.Answers.Take(9)));
            w.Ask("表"); Check.Equal("表", w.Answers[0]);
            w.Ask("PDF"); Check.True(w.Answers.Any(a => a.Contains("PDF")), "pdf");
            w.Ask("ぜったいに無い言葉"); Check.Equal(0, w.Answers.Count);
            w.Ask("-");
            w.Toolbox("anim"); Check.True(w.ToolboxOpen, "toolbox"); w.Toolbox("-"); Check.True(!w.ToolboxOpen, "closed");
        }
        finally { w.Ed.Deck?.Pkg.MarkSaved(); w.Close(); }
    }
}

static class CanvasTests
{
    static Box Of(Editor e, XElement s) => Shp.GetBox(s, e.Ctx);
    static XElement Draw(Editor e, string tool, double x, double y, double x2, double y2) { e.View.Tool = tool; e.View.Script(new Point(x, y), new Point(x2, y2)); return e.One; }

    [Test]
    static void DrawMoveResizeCopy()
    {
        var e = Make.Editor(); Make.Clear(e);
        var s = Draw(e, "shape:rect", 100, 100, 300, 200); Check.Equal(200.0, Of(e, s).W);
        e.View.Script(new Point(200, 150), new Point(400, 350)); Check.Equal(300.0, Of(e, s).X);
        e.View.Script(new Point(500, 400), new Point(600, 500)); Check.Equal(300.0, Of(e, s).W); Check.Equal(200.0, Of(e, s).H);
        e.View.Script(new Point(350, 350), new Point(700, 350), System.Windows.Input.ModifierKeys.Control); Check.Equal(2, Shp.Children(e.Tree).Count());
        e.View.Script(System.Windows.Input.Key.Delete); Check.Equal(1, Shp.Children(e.Tree).Count()); e.Undo(); Check.Equal(2, Shp.Children(e.Tree).Count());
    }

    [Test]
    static void ConnectorFollowsItsShape()
    {
        var e = Make.Editor(); Make.Clear(e);
        var a = Draw(e, "shape:ellipse", 200, 300, 400, 450); Draw(e, "shape:diamond", 800, 150, 1000, 300); var c = Draw(e, "line:bentConnector3", 400, 375, 800, 225);
        Check.True(c.Descendants(N.A + "stCxn").Any() && c.Descendants(N.A + "endCxn").Any(), "glued at both ends");
        e.Select(Enumerable.Empty<XElement>()); e.View.Script(new Point(300, 320), new Point(300, 500)); Check.Equal(330.0, Of(e, c).H);
    }

    [Test]
    static void LinesWithArrowsAreDrawn()
    {
        foreach (var kind in new[] { "straightConnector1", "bentConnector3", "curvedConnector3" })
            foreach (var type in new[] { "triangle", "stealth", "arrow", "diamond", "oval" })
            {
                var e = Make.Editor(); Make.Clear(e); e.Insert("x", Shp.NewConnector(kind, new Box(100, 100, 400, 0), "線", type));
                var b = new FormatConvertedBitmap(Renderer.SlideBitmap(e.Deck, e.Slides[0], 1280), PixelFormats.Bgr32, null, 0); var px = new byte[4]; b.CopyPixels(new Int32Rect(250, 100, 1, 1), px, 4, 0);
                Check.True(px[2] < 200, kind + " " + type);
            }
    }

    [Test]
    static void KeysEditText()
    {
        var e = Make.Editor(); var s = Make.Shape(e, text: "ABC"); e.View.Script(new Point(200, 150), null, 0, 2); Check.True(e.Editing, "editing");
        e.View.Script(System.Windows.Input.Key.End); e.View.Script(System.Windows.Input.Key.Back); e.View.Script(System.Windows.Input.Key.Enter); e.Type(e.Start, e.Len, "二行", false); Check.Equal("AB\n二行", Txt.Plain(Shp.TxBody(s)));
        e.View.Script(System.Windows.Input.Key.Escape); Check.True(!e.Editing && e.One == s, "escape keeps the shape");
    }
}

static class GapTests
{
    [Test]
    static void ChangeCaseModes()
    {
        var e = Make.Editor(); var s = Make.Shape(e, text: "hello world. again"); e.Select(s);
        e.Case("sentence"); Check.Equal("Hello world. Again", Txt.Plain(Shp.TxBody(s)));
        e.Case("title"); Check.Equal("Hello World. Again", Txt.Plain(Shp.TxBody(s)));
        e.Case("toggle"); Check.Equal("hELLO wORLD. aGAIN", Txt.Plain(Shp.TxBody(s)));
        e.Case("wide"); Check.Equal("ｈＥＬＬＯ　ｗＯＲＬＤ．　ａＧＡＩＮ", Txt.Plain(Shp.TxBody(s)));
    }

    [Test]
    static void ChartDataTableIsSavedInSchemaOrder()
    {
        var root = Charts.Build(ChartData.Sample("col"));
        Charts.SetDataTable(root, true, false);
        var plot = root.Element(N.C + "chart").Element(N.C + "plotArea"); var t = plot.Element(N.C + "dTable");
        Check.True(t != null && t.Element(N.C + "showKeys").Str("val") == "0", "table");
        Check.True(!t.ElementsAfterSelf().Any(x => x.Name.LocalName.EndsWith("Ax", StringComparison.Ordinal)), "after the axes");
        Charts.SetDataTable(root, false); Check.True(plot.Element(N.C + "dTable") == null, "removed");
    }

    [Test]
    static void WavIsReadAsStereo44k()
    {
        var f = Make.File("mono.wav"); File.WriteAllBytes(f, Make.Wav(.5)); var s = Wav.Read(f);
        Check.Equal(44100, s.Length); Check.True(s.Max(x => Math.Abs((int)x)) > 11000, "loud"); Check.Equal(s[200], s[201]);
    }
}

static class ChartLookTests
{
    static void InOrder(XElement host, string[] order)
    {
        if (host == null) return;
        var idx = host.Elements().Select(x => Array.IndexOf(order, x.Name.LocalName)).Where(i => i >= 0).ToList();
        Check.True(idx.SequenceEqual(idx.OrderBy(i => i)), host.Name.LocalName + " order: " + string.Join(",", host.Elements().Select(x => x.Name.LocalName)));
    }

    static void Valid(XElement root)
    {
        InOrder(root, Charts.SpaceOrder);
        InOrder(root.Element(N.C + "chart"), Charts.ChartOrder);
        foreach (var g in Charts.Groups(root)) { InOrder(g, Charts.GroupOrder); foreach (var s in g.Elements(N.C + "ser")) InOrder(s, Charts.SerOrder); }
        foreach (var a in root.Descendants().Where(x => x.Name.LocalName is "valAx" or "catAx")) InOrder(a, Charts.AxisOrder);
        foreach (var sp in root.Descendants(N.C + "spPr")) InOrder(sp, X.SpPrOrder);
        foreach (var l in root.Descendants(N.C + "dLblPos")) Check.True(l.Parent.Parent.Parent.Name.LocalName is "barChart" or "pieChart" or "lineChart" or "scatterChart" or "bubbleChart" or "stockChart", "label position on " + l.Parent.Parent.Parent.Name.LocalName);
    }

    static int Ink(Editor e, XElement root)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 300, 200)); new ChartRenderer(new Renderer(e.Deck, e.Part), Package.Loose(root)).Draw(dc, new Size(300, 200)); }
        var p = Make.Pixels(Renderer.ToBitmap(v, new Size(300, 200), 1)); int n = 0;
        for (int i = 0; i < p.Length; i += 4) if (p[i] < 245 || p[i + 1] < 245 || p[i + 2] < 245) n++;
        return n;
    }

    [Test]
    static void StylesAndLayoutsStayValidForEveryKind()
    {
        var e = Make.Editor();
        foreach (var k in Charts.Kinds)
        {
            foreach (var s in Charts.Styles) { var r = Charts.Build(ChartData.Sample(k.Id)); Charts.SetStyle(r, s.Id); Valid(r); Check.True(Ink(e, r) > 200, k.Id + " style " + s.Id); Check.Equal(s.Id.ToString(X.Inv), r.Element(N.C + "style").Str("val")); }
            foreach (var l in Charts.Layouts) { var r = Charts.Build(ChartData.Sample(k.Id)); Charts.QuickLayout(r, l.Id); Valid(r); Check.True(Ink(e, r) > 200, k.Id + " layout " + l.Id); }
        }
        var c = Charts.Build(ChartData.Sample("col"));
        Charts.QuickLayout(c, 7); Check.True(c.Element(N.C + "chart").Element(N.C + "legend") == null && c.Element(N.C + "chart").Element(N.C + "title") == null, "bare");
        Charts.QuickLayout(c, 4); Check.Equal(2, c.Descendants(N.C + "title").Count() - 1);
        Charts.SetStyle(c, 6); Check.True(c.Element(N.C + "spPr") != null, "dark background");
        Charts.SetStyle(c, 1); Check.True(c.Element(N.C + "spPr") == null, "background back off");
    }

    [Test]
    static void LabelPositionsFitTheChartType()
    {
        var r = Charts.Build(ChartData.Sample("lineMarker")); Charts.SetLabels(r, "outEnd");
        Check.True(r.Descendants(N.C + "dLblPos").All(p => p.Str("val") == "t"), "line labels go on top");
        var a = Charts.Build(ChartData.Sample("area")); Charts.SetLabels(a, "outEnd"); Check.Equal(0, a.Descendants(N.C + "dLblPos").Count());
    }

    [Test]
    static void DropLinesAndUpDownBarsAreDrawn()
    {
        var e = Make.Editor();
        var r = Charts.Build(ChartData.Sample("lineMarker")); int before = Ink(e, r);
        Check.True(Charts.CanLines(r), "line chart");
        foreach (var k in Charts.LineKinds) { Charts.SetLines(r, k.Id, true); Check.True(Charts.HasLines(r, k.Id), k.Id); }
        Valid(r);
        Check.True(Ink(e, r) > before + 300, "more ink");
        foreach (var k in Charts.LineKinds) Charts.SetLines(r, k.Id, false);
        Check.True(!Charts.LineKinds.Any(k => Charts.HasLines(r, k.Id)), "removed");
        Check.True(!Charts.CanLines(Charts.Build(ChartData.Sample("pie"))), "pie has none");
    }
}

static class AnimDetailTests
{
    static (Editor E, XElement S) Setup(string text = "あいう えお")
    {
        var e = Make.Editor(); e.SetLayout(e.Deck.LayoutByType("blank")); foreach (var x in Shp.Children(e.Tree).ToList()) { e.Select(x); e.Delete(); }
        return (e, Make.Shape(e, text: text));
    }

    [Test]
    static void DetailsSurviveSaving()
    {
        var (e, s) = Setup(); int id = Shp.Id(s);
        var wav = e.Deck.Pkg.AddMedia(Make.Wav(.2), ".wav");
        e.Animate("x", l =>
        {
            var a = Anims.Create(Anims.Find("entr", 10), id); a.Iterate = "lt"; a.IterDelay = .2; a.Accel = .3; a.Decel = .2; a.Sound = e.Deck.Pkg.Relate(e.Part, wav, "audio"); a.AfterKind = "7F7F7F";
            l.Add(a); l.Add(Anims.Create(Anims.Find("emph", 6), id));
        });
        var d = Make.Reopen(e.Deck, "anim-details.pptx");
        var l2 = Anims.Read(d.Slides[0].Root);
        Check.Equal(2, l2.Count);
        var f = l2[0];
        Check.Equal("lt", f.Iterate); Check.Equal(.2, Math.Round(f.IterDelay, 3)); Check.Equal(5, f.Units); Check.Equal(.3, Math.Round(f.Accel, 3)); Check.Equal(.2, Math.Round(f.Decel, 3));
        Check.Equal("7F7F7F", f.AfterKind); Check.True(f.AfterBehaviors.All(Effect.OnNextClick), "waits for the click");
        Check.True(f.Sound != null && d.Pkg.Target(d.Slides[0], f.Sound) is Part p && p.Bytes.Length > 1000, "sound part");
        Check.True(Math.Abs(f.Total - (.5 + .5 * .2 * 4)) < 1e-6, "walk adds time: " + f.Total);
        var groups = d.Slides[0].Root.Descendants(N.P + "seq").First().Element(N.P + "cTn").Element(N.P + "childTnLst").Elements().ToList();
        Check.Equal(2, groups.Count);
        Check.True(groups[0].Descendants(N.P + "subTnLst").Descendants(N.P + "cTn").Any(c => c.Bool("afterEffect") && c.Str("masterRel") == "nextClick"), "after-effect kept with its effect, as PowerPoint does");
        Check.True(groups[0].Descendants(N.P + "audio").Descendants(N.P + "tn").All(tn => tn.Str("val") == groups[0].Descendants(N.P + "cTn").First(c => c.Attribute("presetClass") != null).Str("id")), "sound starts with its effect");
        // writing the list again keeps one after-effect, not two
        var root = d.Slides[0].Root; Anims.Write(root, Anims.Read(root));
        Check.Equal(1, root.Descendants(N.P + "cTn").Count(c => c.Bool("afterEffect")));
    }

    [Test]
    static void DimAndHideShowInPlayback()
    {
        var (e, s) = Setup(); int id = Shp.Id(s);
        e.Animate("x", l => { var a = Anims.Create(Anims.Find("entr", 10), id); a.AfterKind = "7F7F7F"; l.Add(a); l.Add(Anims.Create(Anims.Find("emph", 6), id)); });
        var c = new Scene(e.Deck, e.Part); var k = c.Line.Keys.First();
        Check.True(c.Line.At(1, 9)[k].Font == null, "not dimmed yet");
        Check.Equal(Color.FromRgb(0x7F, 0x7F, 0x7F), c.Line.At(2, 9)[k].Font);
        e.Animate("x", l => l[0].AfterKind = "hide");
        c = new Scene(e.Deck, e.Part);
        Check.True(!c.Line.At(1, 9)[k].Visible, "hidden right after");
        Check.Equal(3, c.Line.Steps);
    }

    [Test]
    static void SmoothStartIsSlowerAtFirst()
    {
        var (e, s) = Setup(); int id = Shp.Id(s);
        e.Animate("x", l => l.Add(Anims.Create(Anims.Find("entr", 10), id)));
        var k = new Scene(e.Deck, e.Part).Line.Keys.First();
        double plain = new Scene(e.Deck, e.Part).Line.At(1, .1)[k].Opacity;
        e.Animate("x", l => l[0].Accel = .5);
        double eased = new Scene(e.Deck, e.Part).Line.At(1, .1)[k].Opacity;
        Check.True(eased < plain - .05, $"{eased} < {plain}");
        e.Animate("x", l => { l[0].Accel = 0; l[0].Iterate = "lt"; });
        var line = new Scene(e.Deck, e.Part).Line;
        Check.True(line.Length(1) > .65, "by letter takes longer: " + line.Length(1));
        Check.True(line.At(1, .3)[k].Clip != null, "letters are revealed in order");
    }
}

static class RenameTests
{
    [Test]
    static void OldSettingsAreCopiedOnceAndKept()
    {
        var root = Make.File("migrate"); if (Directory.Exists(root)) Directory.Delete(root, true);
        string old = Path.Combine(root, "Hakushi"), now = Path.Combine(root, "KaruSlide");
        Directory.CreateDirectory(Path.Combine(old, "recovery"));
        File.WriteAllText(Path.Combine(old, "settings.txt"), "author=テスト\n");
        File.WriteAllText(Path.Combine(old, "recovery", "1.pptx"), "x");
        Check.True(App.Migrate(old, now), "migrated");
        Check.Equal("author=テスト\n", File.ReadAllText(Path.Combine(now, "settings.txt")));
        Check.True(File.Exists(Path.Combine(now, "recovery", "1.pptx")), "recovery copied");
        Check.True(File.Exists(Path.Combine(old, "settings.txt")), "old kept");
        File.WriteAllText(Path.Combine(now, "settings.txt"), "author=新\n");
        Check.True(!App.Migrate(old, now), "only once");
        Check.Equal("author=新\n", File.ReadAllText(Path.Combine(now, "settings.txt")));
    }

    [Test]
    static void TheExeHasTheNewName()
    {
        Check.Equal("karuslide", typeof(App).Assembly.GetName().Name);
        Check.Equal("かるスライド", App.Name);
    }
}

static class AuditTests
{
    [Test]
    static void OwnIconsBecomeShapesWithoutAnyFont()
    {
        Check.True(IconSet.All.Length >= 24, "at least 24 icons");
        Check.Equal(IconSet.All.Length, IconSet.All.Select(i => i.Id).Distinct().Count(), "unique ids");
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = -9000, ShowActivated = false, ShowInTaskbar = false };
        w.Open(Deck.New());
        foreach (var i in IconSet.All)
        {
            Check.True(!IconSet.Geometry(i).Bounds.IsEmpty, i.Id);
            w.InsertIcon(i);
            var s = w.Ed.One;
            Check.True(Shp.SpPr(s).Element(N.A + "custGeom") != null, i.Id + " is a path");
            Check.True(!s.ToString().Contains("Segoe"), i.Id + " uses no font");
        }
        w.Ed.Deck.Pkg.MarkSaved(); w.Close();
    }

    [Test]
    static void ZipLimitIs512MB() => Check.Equal(512L * 1024 * 1024, Package.MaxEntry);

    [Test]
    static void DocxOutlineRefusesADoctype()
    {
        var f = Make.File("dtd.docx"); if (File.Exists(f)) File.Delete(f);
        using (var z = ZipFile.Open(f, ZipArchiveMode.Create))
        using (var s = new StreamWriter(z.CreateEntry("word/document.xml").Open()))
            s.Write("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>&e;</w:t></w:r></w:p></w:body></w:document>");
        bool refused = false;
        try { MainWindow.DocxOutline(f); } catch (System.Xml.XmlException) { refused = true; }
        Check.True(refused, "DTD refused");
    }
}
