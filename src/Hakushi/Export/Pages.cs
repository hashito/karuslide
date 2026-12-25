using System.Printing;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;

namespace Hakushi;

sealed class PageOptions { public string Layout = "slide", Color = "color"; public bool Frame, Hidden, Date = true, Number = true, Landscape; public List<int> Slides; public Size Paper = new(793.7, 1122.5); public string Header = ""; }

/// <summary>Builds pages for printing and PDF: slides, handouts, notes pages and the outline.</summary>
static class Pages
{
    public sealed class Page { public Size Size; public Visual Visual; public List<(string, Rect)> Texts = new(); public List<(Rect, string, int)> Links = new(); public string Title; }

    public static readonly (string Id, string Label)[] Layouts = { ("slide", "フル ページ サイズのスライド"), ("notes", "ノート"), ("outline", "アウトライン"), ("1", "配布資料 (1 枚/ページ)"), ("2", "配布資料 (2 枚/ページ)"), ("3", "配布資料 (3 枚/ページ、メモ欄付き)"), ("4", "配布資料 (4 枚/ページ)"), ("6", "配布資料 (6 枚/ページ)"), ("9", "配布資料 (9 枚/ページ)") };

    public static List<Part> Chosen(Deck d, PageOptions o) => d.Slides.Where((s, i) => (o.Slides == null || o.Slides.Contains(i)) && (o.Hidden || !Deck.IsHidden(s))).ToList();

    /// <summary>"1-3, 5" as zero based indices.</summary>
    public static List<int> Range(string t, int max)
    {
        var l = new SortedSet<int>();
        foreach (var p in (t ?? "").Normalize(NormalizationForm.FormKC).Split(new[] { ',', '、', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var q = p.Split('-');
            if (!int.TryParse(q[0], out var a)) continue;
            int b = q.Length > 1 && int.TryParse(q[1], out var e) ? e : q.Length > 1 ? max : a;
            for (int i = Math.Max(1, Math.Min(a, b)); i <= Math.Min(max, Math.Max(a, b)); i++) l.Add(i - 1);
        }
        return l.ToList();
    }

    public static IEnumerable<Page> Build(Deck d, PageOptions o, bool pdf = false)
    {
        var slides = Chosen(d, o);
        var paper = o.Landscape ? new Size(o.Paper.Height, o.Paper.Width) : o.Paper;
        const double m = 48;
        if (o.Layout == "slide")
        {
            foreach (var s in slides)
            {
                // a PDF page has the size of the slide; paper gets a margin
                var pg = new Page { Size = pdf ? d.Size : d.Size.Width >= d.Size.Height ? new Size(Math.Max(o.Paper.Width, o.Paper.Height), Math.Min(o.Paper.Width, o.Paper.Height)) : new Size(Math.Min(o.Paper.Width, o.Paper.Height), Math.Max(o.Paper.Width, o.Paper.Height)), Title = Deck.Title(s) };
                var root = new ContainerVisual(); pg.Visual = root;
                Slide(d, s, o, root, pg, pdf ? new Rect(d.Size) : Fit(d.Size, new Rect(24, 24, pg.Size.Width - 48, pg.Size.Height - 48)), slides);
                yield return pg;
            }
            yield break;
        }
        if (o.Layout == "notes")
        {
            foreach (var s in slides)
            {
                var root = new ContainerVisual(); var pg = new Page { Size = paper, Visual = root, Title = Deck.Title(s) };
                var r = Fit(d.Size, new Rect(m, m + 16, paper.Width - 2 * m, paper.Height * .42));
                Slide(d, s, o, root, pg, r, slides, true);
                Paragraph(pg, root, d.GetNotes(s), new Rect(m, r.Bottom + 28, paper.Width - 2 * m, paper.Height - r.Bottom - 28 - m), 13);
                Margins(pg, root, o, d.Slides.IndexOf(s) + 1);
                yield return pg;
            }
            yield break;
        }
        if (o.Layout == "outline")
        {
            var lines = new List<(string T, int L, bool Head)>();
            foreach (var s in slides)
            {
                lines.Add(($"{d.Slides.IndexOf(s) + 1}   {Deck.Title(s)}", 0, true));
                foreach (var e in Shp.Children(Shp.Tree(s)).Where(e => Ctx.Ph(e) != null && Ctx.PhType(e) is "body" or "obj" or "subTitle")) if (Shp.TxBody(e) is XElement b) foreach (var p in b.Elements(N.A + "p")) if (Txt.ParaText(p).Trim().Length > 0) lines.Add(("• " + Txt.ParaText(p).Replace('\u2028', ' '), p.Element(N.A + "pPr").Int("lvl") + 1, false));
            }
            int i = 0, no = 0;
            while (i < lines.Count)
            {
                var v = new DrawingVisual(); var pg = new Page { Size = paper, Visual = new ContainerVisual { Children = { v } } };
                using (var dc = v.RenderOpen())
                {
                    double y = m + 16;
                    while (i < lines.Count)
                    {
                        var (t, l, h) = lines[i];
                        var ft = Text(t, h ? 14 : 12, h); ft.MaxTextWidth = paper.Width - 2 * m - l * 22;
                        if (h) y += 8;
                        if (y + ft.Height > paper.Height - m - 10) break;
                        dc.DrawText(ft, new Point(m + l * 22, y)); pg.Texts.Add((t, new Rect(m + l * 22, y, Math.Max(1, ft.Width), ft.Height)));
                        y += ft.Height + 3; i++;
                    }
                }
                Margins(pg, (ContainerVisual)pg.Visual, o, ++no);
                yield return pg;
            }
            yield break;
        }
        int n = int.Parse(o.Layout, X.Inv), cols = n is 4 or 6 ? 2 : n == 9 ? 3 : n == 3 ? 2 : 1, rows = n switch { 1 => 1, 2 or 4 => 2, _ => 3 };
        for (int i = 0, no = 1; i < slides.Count; i += n, no++)
        {
            var root = new ContainerVisual(); var pg = new Page { Size = paper, Visual = root, Title = "配布資料 " + no };
            double cw = (paper.Width - 2 * m) / cols, ch = (paper.Height - 2 * m - 32) / rows;
            for (int k = 0; k < n && i + k < slides.Count; k++)
            {
                int c = n == 3 ? 0 : k % cols, r = n == 3 ? k : k / cols;
                Slide(d, slides[i + k], o, root, pg, Fit(d.Size, new Rect(m + c * cw + 8, m + 16 + r * ch + 8, cw - 16, ch - 24)), slides, true);
                if (n == 3) { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) for (int q = 1; q <= 7; q++) dc.DrawLine(new Pen(Brushes.Gray, .6), new Point(m + cw + 12, m + 16 + r * ch + q * ch / 8.5), new Point(paper.Width - m, m + 16 + r * ch + q * ch / 8.5)); root.Children.Add(v); }
            }
            Margins(pg, root, o, no);
            yield return pg;
        }
    }

    static Rect Fit(Size s, Rect r) { double k = Math.Min(r.Width / s.Width, r.Height / s.Height); return new Rect(r.X + (r.Width - s.Width * k) / 2, r.Y + (r.Height - s.Height * k) / 2, s.Width * k, s.Height * k); }
    static FormattedText Text(string t, double z, bool bold = false) => new(t ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), z, Brushes.Black, 1);

    static void Paragraph(Page pg, ContainerVisual root, string t, Rect r, double size)
    {
        if (string.IsNullOrEmpty(t)) return;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            double y = r.Y;
            foreach (var line in t.Split('\n'))
            {
                var f = Text(line.Length == 0 ? " " : line, size); f.MaxTextWidth = r.Width;
                if (y + f.Height > r.Bottom) break;
                dc.DrawText(f, new Point(r.X, y)); pg.Texts.Add((line, new Rect(r.X, y, Math.Max(1, f.Width), f.Height)));
                y += f.Height + 2;
            }
        }
        root.Children.Add(v);
    }

    static void Margins(Page pg, ContainerVisual root, PageOptions o, int n)
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            if (o.Header.Length > 0) dc.DrawText(Text(o.Header, 10), new Point(48, 28));
            if (o.Date) { var t = Text(DateTime.Now.ToString("yyyy/M/d", X.Inv), 10); dc.DrawText(t, new Point(pg.Size.Width - 48 - t.Width, 28)); }
            if (o.Number) { var t = Text(n.ToString(X.Inv), 10); dc.DrawText(t, new Point(pg.Size.Width - 48 - t.Width, pg.Size.Height - 42)); }
        }
        root.Children.Add(v);
    }

    static void Slide(Deck d, Part s, PageOptions o, ContainerVisual root, Page pg, Rect r, List<Part> order, bool frame = false)
    {
        double k = r.Width / d.Size.Width;
        var ren = new Renderer(d, s);
        ContainerVisual v;
        if (o.Color != "color")
        {
            var b = Renderer.ToBitmap(ren.Slide(o.Color != "bw"), d.Size, 2);
            BitmapSource g = new FormatConvertedBitmap(Imaging.OnWhite(b), PixelFormats.Gray8, null, 0);
            if (o.Color == "bw") g = new FormatConvertedBitmap(g, PixelFormats.BlackWhite, null, 0);
            g.Freeze();
            var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) dc.DrawImage(g, new Rect(d.Size));
            v = dv;
        }
        else v = ren.Slide();
        v.Clip = new RectangleGeometry(new Rect(d.Size));
        var host = new ContainerVisual { Transform = new MatrixTransform(k, 0, 0, k, r.X, r.Y) };
        host.Children.Add(v);
        root.Children.Add(host);
        if (o.Frame || frame) { var f = new DrawingVisual(); using (var dc = f.RenderOpen()) dc.DrawRectangle(null, new Pen(Brushes.Gray, .75), r); root.Children.Add(f); }
        var m = new Matrix(k, 0, 0, k, r.X, r.Y);
        void Walk(ShapeVisual x, Matrix up)
        {
            if (x.Kids != null) { var g = ((x.Children[0] as ContainerVisual)?.Transform ?? Transform.Identity).Value * up; foreach (var c in x.Kids) Walk(c, g); return; }
            var t = x.Local * up;
            void Lines(TextLayout tl) { if (tl != null) foreach (var (tx, b) in tl.LineTexts()) if (!b.IsEmpty) pg.Texts.Add((tx, Rect.Transform(b, t))); }
            Lines(x.Text);
            if (x.Table != null) foreach (var c in x.Table.Cells) Lines(c.Text);
            void Link(XElement h, Rect b) { if (Editor.ReadLink(d, s, h) is { } l && (l.Url != null || l.Slide != null)) pg.Links.Add((Rect.Transform(b, t), l.Url, l.Slide == null ? -1 : order.IndexOf(l.Slide))); }
            if (Shp.NvPr(x.El).El(N.A + "hlinkClick") is XElement q) Link(q, new Rect(0, 0, x.Box.W, x.Box.H));
            if (x.Text != null && Shp.TxBody(x.El) is XElement body)
            {
                int at = 0;
                foreach (var p in body.Elements(N.A + "p")) { foreach (var run in Txt.Runs(p)) { int n = Txt.RunText(run).Length; if (run.Element(N.A + "rPr").El(N.A + "hlinkClick") is XElement h) foreach (var b in x.Text.Selection(at, n)) Link(h, Rect.Transform(b, x.Text.ToShape)); at += n; } at++; }
            }
        }
        foreach (var x in ren.Shapes().ToList()) Walk(x, m);
    }

    public static void SavePdf(Deck d, string path, PageOptions o, Func<double, bool> progress = null)
    {
        var tmp = path + ".tmp";
        bool ok = false;
        try
        {
            var w = new PdfWriter(tmp);
            var titles = new List<string>();
            int total = Math.Max(1, Chosen(d, o).Count), i = 0;
            foreach (var p in Build(d, o, true)) { w.Page(p.Size, p.Visual, p.Texts, p.Links); titles.Add(p.Title ?? ""); if (progress != null && !progress(Math.Min(1, ++i / (double)total))) { w.Finish("", ""); return; } }
            XNamespace dc = "http://purl.org/dc/elements/1.1/";
            w.Finish((string)d.CoreProps?.Element(dc + "title") is { Length: > 0 } t ? t : System.IO.Path.GetFileNameWithoutExtension(path), (string)d.CoreProps?.Element(dc + "creator") ?? "", o.Layout == "slide" ? titles : null);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path); ok = true;
        }
        finally { if (!ok && File.Exists(tmp)) try { File.Delete(tmp); } catch (IOException ex) { Log.Write(ex); } }
    }

    sealed class Paginator : DocumentPaginator
    {
        readonly List<Page> pages;
        public Paginator(List<Page> p) { pages = p; }
        public override DocumentPage GetPage(int n)
        {
            var p = pages[n];
            // landscape pages are turned when the printer paper is upright
            var host = new ContainerVisual(); var v = p.Visual;
            if (VisualTreeHelper.GetParent(v) is ContainerVisual old) old.Children.Remove(v);
            host.Children.Add(v);
            double k = Math.Min(PageSize.Width / p.Size.Width, PageSize.Height / p.Size.Height);
            host.Transform = new MatrixTransform(k, 0, 0, k, (PageSize.Width - p.Size.Width * k) / 2, (PageSize.Height - p.Size.Height * k) / 2);
            return new DocumentPage(host, PageSize, new Rect(PageSize), new Rect(PageSize));
        }
        public override bool IsPageCountValid => true;
        public override int PageCount => pages.Count;
        public override Size PageSize { get; set; }
        public override IDocumentPaginatorSource Source => null;
    }

    public static void Print(Deck d, PageOptions o, string title)
    {
        Ai.Refuse("Windows の印刷ダイアログでプリンターを選ぶため（PDF に書き出してください）");
        var dlg = new PrintDialog();
        var first = Build(d, o).FirstOrDefault();
        if (first == null) return;
        dlg.PrintTicket.PageOrientation = first.Size.Width > first.Size.Height ? PageOrientation.Landscape : PageOrientation.Portrait;
        if (dlg.ShowDialog() != true) return;
        var pages = Build(d, o).ToList();
        dlg.PrintDocument(new Paginator(pages) { PageSize = new Size(dlg.PrintableAreaWidth, dlg.PrintableAreaHeight) }, title);
    }
}
