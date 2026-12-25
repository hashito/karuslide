using System.Linq;
using System.Xml.Linq;

namespace Hakushi.Tests;

/// <summary>A deck that touches every kind of content.</summary>
static class Sample
{
    static void Put(Part s, XElement e) { var t = Shp.Tree(s); Shp.Renumber(new[] { e }, Shp.NextId(t)); t.Add(e); }
    static void Fill(Part s, int ph, string text) => Txt.SetPlain(Shp.TxBody(Shp.Children(Shp.Tree(s)).ElementAt(ph)), text);

    public static Deck Build()
    {
        var d = Deck.New();
        if (d.Slides.Count == 0) d.AddSlide(0, d.LayoutByType("title"));
        Fill(d.Slides[0], 0, "Hakushi サンプル"); Fill(d.Slides[0], 1, "軽量プレゼンテーション Lightweight deck");
        var s = d.AddSlide(1, d.LayoutByType("obj"));
        Fill(s, 0, "箇条書きと文字");
        Fill(s, 1, "最初の項目です。日本語の長い文章がきちんと折り返されるかどうかを確認するために、少し長めの文を入れておきます。\nSecond item with Latin text\nレベル 2\nレベル 3\n最後の項目");
        var ps = Shp.TxBody(Shp.Children(Shp.Tree(s)).ElementAt(1)).Elements(N.A + "p").ToList();
        Txt.ChangeLevel(ps[2], 1); Txt.ChangeLevel(ps[3], 2);

        // shapes: every preset in the gallery
        var defs = Presets.All.Where(p => p.Label != null).ToList();
        for (int i = 0; i < defs.Count; i += 60)
        {
            var g = d.AddSlide(d.Slides.Count, d.LayoutByType("blank"));
            int k = 0;
            foreach (var p in defs.Skip(i).Take(60))
            {
                var b = new Box(20 + k % 10 * 125, 20 + k / 10 * 115, 100, 80); k++;
                Put(g, Shp.IsLinePreset(p.Id) ? Shp.NewConnector(p.Id, b, p.Id) : Shp.NewShape(p.Id, b, p.Id, p.Label.Substring(0, 1)));
            }
        }
        foreach (var kinds in Charts.Kinds.Select((c, i) => (c, i)).GroupBy(x => x.i / 6))
        {
            var g = d.AddSlide(d.Slides.Count, d.LayoutByType("blank"));
            int k = 0;
            foreach (var (c, _) in kinds)
            {
                var part = Charts.Create(d, ChartData.Sample(c.Id));
                if (k == 0) Charts.SetTitle(part.Root, c.Label);
                if (k == 1) Charts.SetLabels(part.Root, "");
                Put(g, Shp.NewChart(d.Pkg.Relate(g, part, "chart"), new Box(20 + k % 3 * 415, 20 + k / 3 * 345, 400, 330), c.Label)); k++;
            }
        }
        foreach (var kinds in Diagram.Kinds.Select((c, i) => (c, i)).GroupBy(x => x.i / 6))
        {
            var g = d.AddSlide(d.Slides.Count, d.LayoutByType("blank"));
            int k = 0;
            foreach (var (c, _) in kinds) { Put(g, Diagram.Build(c.Id, Diagram.SampleText, new Box(20 + k % 3 * 415, 20 + k / 3 * 345, 400, 330), k % 2 == 0 ? "colorful" : "accent1")); k++; }
        }
        var t = d.AddSlide(d.Slides.Count, d.LayoutByType("blank"));
        for (int i = 0; i < 6; i++)
        {
            var st = TableStyles.All[new[] { 1, 3, 9, 11, 18, 25 }[i]].Id;
            TableStyles.Ensure(d, st);
            var tb = Shp.NewTable(4, 3, new Box(20 + i % 3 * 415, 30 + i / 3 * 345, 390, 180), "表 " + i, st);
            int n = 0;
            foreach (var tc in tb.Descendants(N.A + "tc")) Txt.SetPlain(tc.Element(N.A + "txBody"), "セル " + ++n);
            if (i == 0) TableView.Merge(Shp.Table(tb), 1, 0, 2, 1);
            Put(t, tb);
        }
        d.SetNotes(d.Slides[0], "ノートのテキスト");
        d.AddSection(d.Slides[0], "はじめに");
        d.Pkg.Commit("sample");
        return d;
    }

    /// <summary>The sample plus every animation, transition, effect and insert command, for schema checks.</summary>
    public static Deck Stress()
    {
        var e = new Editor(); e.View = new SlideView(e); e.Load(Build());
        var d = e.Deck;
        void Page(string layout = "blank") { e.Go(d.Slides.Count - 1); e.NewSlide(d.LayoutByType(layout)); }
        foreach (var g in Anims.All.Where(a => a.Class != "mediacall").Select((a, i) => (a, i)).GroupBy(x => x.i / 12))
        {
            Page(); int k = 0;
            foreach (var (a, _) in g) { e.Insert("x", Shp.NewShape("rect", new Box(20 + k % 4 * 300, 20 + k / 4 * 200, 250, 150), a.Label, a.Label + "\n二行目")); int id = Shp.Id(e.One); var t = (Trigger)(k % 3); e.Animate("x", l => { foreach (var sub in a.Dirs.Select(x => x.Sub).DefaultIfEmpty(0)) l.Add(Anims.Create(a, id, -1, t, sub)); if (a.Class == "entr") l.Add(Anims.Create(a, id, 1)); }); k++; }
        }
        // chart styles, quick layouts and line-chart lines
        foreach (var batch in new[] { "style", "layout" })
        {
            Page(); int q = 0;
            foreach (var (id, _) in batch == "style" ? Charts.Styles : Charts.Layouts)
            {
                var part = Charts.Create(d, ChartData.Sample(q % 2 == 0 ? "col" : "lineMarker"));
                if (batch == "style") Charts.SetStyle(part.Root, id); else Charts.QuickLayout(part.Root, id);
                if (q == 1) foreach (var k in Charts.LineKinds) Charts.SetLines(part.Root, k.Id, true);
                e.Insert("x", Shp.NewChart(d.Pkg.Relate(e.Part, part, "chart"), new Box(20 + q % 4 * 310, 20 + q / 4 * 340, 300, 320), batch + " " + id)); q++;
            }
        }
        // animation details: easing, by letter / word, sound and dimming
        Page();
        {
            var snd = d.Pkg.AddMedia(Make.Wav(.3), ".wav");
            string[] after = { "7F7F7F", "hide", "hideNext", "none" };
            for (int i = 0; i < 4; i++)
            {
                e.Insert("x", Shp.NewShape("rect", new Box(40 + i * 300, 200, 260, 160), "詳細 " + i, "文字ごとに 出てくる テキスト")); int id = Shp.Id(e.One); int k = i;
                e.Animate("x", l =>
                {
                    var a = Anims.Create(Anims.Find("entr", 10), id); a.Accel = .3; a.Decel = .3;
                    if (k % 2 == 0) { a.Iterate = k == 0 ? "lt" : "wd"; a.IterDelay = .15; }
                    if (k == 0) a.Sound = d.Pkg.Relate(e.Part, snd, "audio");
                    a.AfterKind = after[k]; l.Add(a);
                });
            }
        }
        foreach (var t in Transitions.All)
            foreach (var o in t.Options.Select(x => x.Id).DefaultIfEmpty(null)) { Page(); e.Transition("x", i => { i.Id = t.Id; i.Option = o; i.Dur = t.Dur; i.After = 2; }); }
        Page(); int n = 0;
        XElement Next(string prst = "rect") { e.Insert("x", Shp.NewShape(prst, new Box(20 + n % 6 * 205, 20 + n / 6 * 130, 180, 100), prst, "文字 Text")); n++; return e.One; }
        for (int i = 0; i < 6; i++) { Next(); e.QuickStyle("accent" + (i + 1), i); }
        Next(); e.Effect("outerShdw", Shp.Frag("<a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\"><a:srgbClr val=\"000000\"><a:alpha val=\"40000\"/></a:srgbClr></a:outerShdw>")); e.Effect("glow", Shp.Frag("<a:glow rad=\"63500\"><a:schemeClr val=\"accent2\"/></a:glow>")); e.Effect("softEdge", Shp.Frag("<a:softEdge rad=\"12700\"/>")); e.Bevel("circle");
        Next(); e.LineWidth(3); e.LineDash("dash"); e.LineCap("rnd"); e.LineJoin("round"); e.LineCompound("dbl"); e.LineFill(Shp.Solid("accent3")); e.Arrow(true, "triangle"); e.Alt("説明", false); e.SetLocked(true);
        Next(); e.Bold(); e.Italic(); e.Underline(); e.Strike(); e.Font("Meiryo"); e.FontSize(20); e.Highlight(Shp.Frag("<a:srgbClr val=\"FFFF00\"/>")); e.TextFill(Shp.Solid("accent5")); e.TextLine(Shp.Frag("<a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a:ln>")); e.Shadow(); e.Spacing(2);
        Next(); e.Bullets(Editor.BuNum("arabicPeriod", 3)); e.LineSpacing(1.5); e.SpaceAround(true, 6); e.SpaceAround(false, 6); e.Indents(20, -10); e.Align2("dist"); e.Level(1);
        Next(); e.Bullets(Editor.BuChar("•"), "Arial"); e.Columns(2); e.Anchor("b"); e.Direction("eaVert"); e.Autofit("spAutoFit");
        foreach (var w in Warp.Kinds.Take(6)) { Next(); e.WarpText(w.Id); }
        Next(); e.PictureFill(Make.Png(), ".png"); Next(); e.PictureBullet(Make.Png(), ".png");
        var a1 = Next("ellipse"); var b1 = Next("diamond"); var c = Shp.NewConnector("bentConnector3", new Box(0, 0, 100, 100), "線", "triangle"); e.Insert("x", c); e.Do("x", () => { Editor.Connect(e.One, true, Shp.Id(a1), 1); Editor.Connect(e.One, false, Shp.Id(b1), 1); e.Reroute(new[] { a1 }); });
        Page(); e.InsertPicture(Make.Png(), ".png"); e.Lum(20, -10); e.Recolor("duo", "accent1"); e.PictureAlpha(.5); e.CropAspect(1);
        var f = Make.File("tone.wav"); System.IO.File.WriteAllBytes(f, Make.Wav()); e.InsertMedia(f, true);
        foreach (var start in new[] { "auto", "sequence", "click" }) { var o = Anims.GetMedia(e.Part.Root, e.One); o.Start = start; o.Loop = true; o.HideWhenStopped = true; e.Do("x", () => Anims.SetMedia(e.Part.Root, e.One, o)); }
        e.Do("x", () => e.AddNarration(d.Slides[0], Make.Wav()));
        e.InsertZoom(d.Slides.Take(3).ToList());
        e.Insert("x", Shp.NewTextBox(new Box(700, 100, 300, 100), "数式", false, "x")); e.BeginText(e.One, null, 1, 0); e.InsertEquation(@"\frac{-b\pm\sqrt{b^2-4ac}}{2a}=\sum_{i=1}^{n}x_i"); e.InsertField("slidenum", "1"); e.InsertField("datetime1", "2026/1/1"); e.EndText();
        e.SetLink(new Editor.LinkInfo { Slide = d.Slides[0] }); e.SetLink(new Editor.LinkInfo { Url = "https://example.com/" }, true);
        e.InsertTable(4, 4); e.Cells = new[] { 0, 0, 1, 1 }; e.MergeCells(); e.Cells = new[] { 3, 3, 3, 3 }; e.SplitCell(2, 2); e.Borders("all", Shp.Solid("accent1"), 2, "dash"); e.CellMargin(1, 2, 3, 4); e.Fill(Shp.Solid("accent2")); e.Cells = null;
        e.Background(Shp.Solid("accent1", "<a:lumMod val=\"20000\"/><a:lumOff val=\"80000\"/>"), false); e.Do("x", () => Comments.Add(d, e.Part, "試験", "コメント", new System.Windows.Point(10, 10))); e.Do("x", () => Comments.Add(d, e.Part, "試験", "返信", new System.Windows.Point(10, 10), Comments.Read(d, e.Part)[0]));
        e.Do("x", () => { d.AddSection(d.Slides[5], "後半"); d.AddMaster(Hakushi.Template.Themes[4]); d.AddLayout(d.Masters[0], "追加"); d.SetNotes(e.Part, "ノート\n二行"); });
        var svg = SvgImport.ToShapes(System.Text.Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'><rect width='5' height='5' fill='red'/><circle cx='7' cy='7' r='2'/></svg>"), new Box(900, 400, 100, 100)); e.Insert("svg", svg);
        return d;
    }
}
