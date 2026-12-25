using System.IO.Compression;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>Writes visuals as vector PDF. Text becomes outlines with an invisible searchable layer.</summary>
sealed class PdfWriter
{
    readonly FileStream s;
    readonly List<long> offs = new() { 0 };
    readonly List<int> pages = new();
    readonly int pagesObj, fontObj;
    readonly Dictionary<BitmapSource, int> images = new();
    StringBuilder b;
    Dictionary<string, string> xobj, shades, states;
    readonly Dictionary<string, int> stateObjs = new();
    readonly List<(int Page, Rect R, string Url, int To)> links = new();
    readonly List<int> pageObjs = new();

    public PdfWriter(string path)
    {
        s = new FileStream(path, FileMode.Create, FileAccess.Write);
        Raw("%PDF-1.7\n%âãÏÓ\n");
        pagesObj = New();
        // a standard Japanese font that is not embedded; it only carries the invisible text
        int desc = Obj("<</Type/FontDescriptor/FontName/HeiseiKakuGo-W5/Flags 4/FontBBox[-92 -250 1010 922]/ItalicAngle 0/Ascent 752/Descent -221/CapHeight 737/StemV 114>>");
        int cid = Obj($"<</Type/Font/Subtype/CIDFontType0/BaseFont/HeiseiKakuGo-W5/CIDSystemInfo<</Registry(Adobe)/Ordering(Japan1)/Supplement 2>>/DW 1000/FontDescriptor {desc} 0 R>>");
        fontObj = Obj($"<</Type/Font/Subtype/Type0/BaseFont/HeiseiKakuGo-W5-UniJIS-UTF16-H/Encoding/UniJIS-UTF16-H/DescendantFonts[{cid} 0 R]>>");
    }

    void Raw(string t) { var d = Encoding.GetEncoding(28591).GetBytes(t); s.Write(d, 0, d.Length); }
    int New() { offs.Add(0); return offs.Count - 1; }
    void Put(int id, string body) { offs[id] = s.Position; Raw($"{id} 0 obj\n{body}\nendobj\n"); }
    int Obj(string body) { int i = New(); Put(i, body); return i; }
    int Stream(string dict, byte[] data, bool packed = false)
    {
        if (!packed) { data = Deflate(data); dict += "/Filter/FlateDecode"; }
        int i = New();
        offs[i] = s.Position;
        Raw($"{i} 0 obj\n<<{dict}/Length {data.Length}>>\nstream\n"); s.Write(data, 0, data.Length); Raw("\nendstream\nendobj\n");
        return i;
    }

    static byte[] Deflate(byte[] d)
    {
        using var m = new MemoryStream();
        m.WriteByte(0x78); m.WriteByte(0x9C);
        using (var z = new DeflateStream(m, CompressionLevel.Optimal, true)) z.Write(d, 0, d.Length);
        uint a = 1, c = 0; foreach (var x in d) { a = (a + x) % 65521; c = (c + a) % 65521; }
        m.Write(new[] { (byte)(c >> 8), (byte)c, (byte)(a >> 8), (byte)a }, 0, 4);
        return m.ToArray();
    }

    static string F(double v) => double.IsNaN(v) || double.IsInfinity(v) ? "0" : Math.Round(v, 3).ToString("0.###", X.Inv);

    // ---- pages -----------------------------------------------------------------------------------

    public void Page(Size size, Visual v, IEnumerable<(string Text, Rect Bounds)> texts = null, IEnumerable<(Rect R, string Url, int To)> jumps = null)
    {
        b = new StringBuilder(); xobj = new(); shades = new(); states = new();
        const double k = .75;
        b.Append($"{F(k)} 0 0 {F(-k)} 0 {F(size.Height * k)} cm\n");
        Walk(v, Matrix.Identity, 1);
        if (texts != null)
        {
            b.Append("BT 3 Tr\n");
            foreach (var (t, r) in texts)
            {
                var clean = new string(t.Where(c => c >= ' ' && c != '\uFFFC' && c != '\u2028').ToArray());
                if (clean.Trim().Length == 0 || r.Height <= 0) continue;
                double z = r.Height * .8, natural = clean.Length * z;
                b.Append($"/T {F(z)} Tf {F(100 * Math.Max(1, r.Width) / Math.Max(1, natural))} Tz 1 0 0 -1 {F(r.X)} {F(r.Y + r.Height * .8)} Tm <{BitConverter.ToString(Encoding.BigEndianUnicode.GetBytes(clean)).Replace("-", "")}> Tj\n");
            }
            b.Append("ET\n");
        }
        int content = Stream("", Encoding.GetEncoding(28591).GetBytes(b.ToString())), page = New();
        pageObjs.Add(page);
        foreach (var j in jumps ?? Enumerable.Empty<(Rect, string, int)>()) links.Add((pageObjs.Count - 1, new Rect(j.R.X * k, (size.Height - j.R.Bottom) * k, j.R.Width * k, j.R.Height * k), j.Url, j.To));
        string D(Dictionary<string, string> d) => "<<" + string.Concat(d.Select(e => $"/{e.Key} {e.Value}")) + ">>";
        pageBodies.Add($"<</Type/Page/Parent {pagesObj} 0 R/MediaBox[0 0 {F(size.Width * k)} {F(size.Height * k)}]/Contents {content} 0 R/Resources<</Font<</T {fontObj} 0 R>>/XObject{D(xobj)}/Shading{D(shades)}/ExtGState{D(states)}>>/Group<</S/Transparency/CS/DeviceRGB>>");
        pages.Add(page);
    }
    readonly List<string> pageBodies = new();

    static string Text(string t) => "<FEFF" + BitConverter.ToString(Encoding.BigEndianUnicode.GetBytes(t ?? "")).Replace("-", "") + ">";
    static string Esc(string t) => t.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    public void Finish(string title, string author, IList<string> outline = null)
    {
        for (int i = 0; i < pages.Count; i++)
        {
            var an = string.Concat(links.Where(l => l.Page == i && (l.Url != null || l.To >= 0 && l.To < pages.Count)).Select(l => $"<</Type/Annot/Subtype/Link/Border[0 0 0]/Rect[{F(l.R.X)} {F(l.R.Y)} {F(l.R.Right)} {F(l.R.Bottom)}]{(l.Url != null ? $"/A<</S/URI/URI({Esc(Uri.TryCreate(l.Url, UriKind.Absolute, out var u) ? u.AbsoluteUri : Uri.EscapeUriString(l.Url))})>>" : $"/Dest[{pages[l.To]} 0 R/Fit]")}>>"));
            Put(pages[i], pageBodies[i] + (an.Length > 0 ? $"/Annots[{an}]" : "") + ">>");
        }
        Put(pagesObj, $"<</Type/Pages/Count {pages.Count}/Kids[{string.Join(" ", pages.Select(p => p + " 0 R"))}]>>");
        string ol = "";
        if (outline?.Count > 0 && outline.Count == pages.Count)
        {
            int root = New(); var ids = outline.Select(_ => New()).ToList();
            for (int i = 0; i < ids.Count; i++) Put(ids[i], $"<</Title {Text(outline[i])}/Parent {root} 0 R/Dest[{pages[i]} 0 R/Fit]{(i > 0 ? $"/Prev {ids[i - 1]} 0 R" : "")}{(i + 1 < ids.Count ? $"/Next {ids[i + 1]} 0 R" : "")}>>");
            Put(root, $"<</Type/Outlines/First {ids[0]} 0 R/Last {ids[ids.Count - 1]} 0 R/Count {ids.Count}>>");
            ol = $"/Outlines {root} 0 R";
        }
        int cat = Obj($"<</Type/Catalog/Pages {pagesObj} 0 R{ol}/Lang(ja-JP)/ViewerPreferences<</DisplayDocTitle true>>>>"), info = Obj($"<</Title {Text(title)}/Author {Text(author)}/Producer(Hakushi)/CreationDate(D:{DateTime.UtcNow:yyyyMMddHHmmss}Z)>>");
        long x = s.Position;
        Raw($"xref\n0 {offs.Count}\n0000000000 65535 f \n" + string.Concat(offs.Skip(1).Select(o => $"{o:D10} 00000 n \n")) + $"trailer\n<</Size {offs.Count}/Root {cat} 0 R/Info {info} 0 R>>\nstartxref\n{x}\n%%EOF\n");
        s.Dispose();
    }

    // ---- drawing ---------------------------------------------------------------------------------------

    void Walk(Visual v, Matrix toPage, double op)
    {
        op *= VisualTreeHelper.GetOpacity(v);
        if (op <= .001) return;
        var t = VisualTreeHelper.GetTransform(v);
        var o = VisualTreeHelper.GetOffset(v);
        var m = t?.Value ?? Matrix.Identity; m.Translate(o.X, o.Y);
        var clip = VisualTreeHelper.GetClip(v);
        b.Append("q\n"); Cm(m); toPage = m * toPage;
        if (clip != null) { Path(clip); b.Append("W n\n"); }
        if (VisualTreeHelper.GetEffect(v) != null || VisualTreeHelper.GetOpacityMask(v) != null) Raster(v, toPage, op);
        else
        {
            if (VisualTreeHelper.GetDrawing(v) is DrawingGroup d) Draw(d, toPage, op);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(v); i++) if (VisualTreeHelper.GetChild(v, i) is Visual c) Walk(c, toPage, op);
        }
        b.Append("Q\n");
    }

    void Cm(Matrix m) { if (!m.IsIdentity) b.Append($"{F6(m.M11)} {F6(m.M12)} {F6(m.M21)} {F6(m.M22)} {F(m.OffsetX)} {F(m.OffsetY)} cm\n"); }
    static string F6(double v) => v.ToString("0.######", X.Inv);

    static double Scale(Matrix m) => Math.Sqrt(Math.Abs(m.Determinant));

    /// <summary>Effects have no counterpart in PDF and are stored as pictures.</summary>
    void Raster(Visual v, Matrix toPage, double op)
    {
        var r = VisualTreeHelper.GetDescendantBounds(v);
        if (r.IsEmpty) return;
        double pad = VisualTreeHelper.GetEffect(v) switch { BlurEffect e => e.Radius * 1.5, DropShadowEffect e => e.BlurRadius * 1.5 + e.ShadowDepth, _ => 2 };
        r.Inflate(pad, pad);
        var host = new ContainerVisual();
        var pic = new DrawingVisual { Effect = VisualTreeHelper.GetEffect(v), OpacityMask = VisualTreeHelper.GetOpacityMask(v) };
        Copy(v, pic);
        host.Children.Add(pic);
        Picture(host, r, toPage, op);
    }

    static void Copy(Visual v, DrawingVisual to)
    {
        using (var dc = to.RenderOpen()) if (VisualTreeHelper.GetDrawing(v) is DrawingGroup d) dc.DrawDrawing(d);
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(v); i++)
            if (VisualTreeHelper.GetChild(v, i) is Visual c)
            {
                var k = new DrawingVisual { Opacity = VisualTreeHelper.GetOpacity(c), Clip = VisualTreeHelper.GetClip(c), Effect = VisualTreeHelper.GetEffect(c), OpacityMask = VisualTreeHelper.GetOpacityMask(c), Transform = VisualTreeHelper.GetTransform(c), Offset = VisualTreeHelper.GetOffset(c) };
                Copy(c, k); to.Children.Add(k);
            }
    }

    void Picture(Visual v, Rect r, Matrix toPage, double op)
    {
        double z = Math.Max(.5, Math.Min(8, 2.2 * Scale(toPage)));
        z = Math.Min(z, 4000 / Math.Max(1, Math.Max(r.Width, r.Height)));
        var host = new ContainerVisual { Transform = new MatrixTransform(z, 0, 0, z, -r.X * z, -r.Y * z) };
        host.Children.Add(v);
        var bmp = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(r.Width * z)), Math.Max(1, (int)Math.Ceiling(r.Height * z)), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(host); bmp.Freeze();
        host.Children.Clear();
        Image(bmp, r, op);
    }

    void Draw(Drawing d, Matrix toPage, double op)
    {
        switch (d)
        {
            case DrawingGroup g:
                op *= g.Opacity;
                if (op <= .001) return;
                if (g.OpacityMask != null || g.BitmapEffect != null) { var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) dc.DrawDrawing(g); if (!g.Bounds.IsEmpty) Picture(dv, g.Bounds, toPage, op / Math.Max(.001, g.Opacity)); return; }
                b.Append("q\n");
                if (g.Transform != null) { Cm(g.Transform.Value); toPage = g.Transform.Value * toPage; }
                if (g.ClipGeometry != null) { Path(g.ClipGeometry); b.Append("W n\n"); }
                foreach (var c in g.Children) Draw(c, toPage, op);
                b.Append("Q\n");
                break;
            case GeometryDrawing g: Shape(g, toPage, op); break;
            case GlyphRunDrawing g: Shape(new GeometryDrawing(g.ForegroundBrush, null, g.GlyphRun.BuildGeometry()), toPage, op); break;
            case ImageDrawing g:
                if (g.ImageSource is BitmapSource i) Image(i, g.Rect, op);
                else if (g.ImageSource is DrawingImage di && di.Drawing != null && di.Width > 0) { b.Append("q\n"); var m = new Matrix(g.Rect.Width / di.Width, 0, 0, g.Rect.Height / di.Height, g.Rect.X, g.Rect.Y); m.TranslatePrepend(-di.Drawing.Bounds.X, -di.Drawing.Bounds.Y); Cm(m); Draw(di.Drawing, m * toPage, op); b.Append("Q\n"); }
                break;
        }
    }

    void Alpha(double fill, double line)
    {
        string k = $"G{(int)Math.Round(fill * 255)}_{(int)Math.Round(line * 255)}";
        if (!stateObjs.TryGetValue(k, out var id)) stateObjs[k] = id = Obj($"<</ca {F(fill)}/CA {F(line)}>>");
        states[k] = id + " 0 R";
        b.Append($"/{k} gs\n");
    }

    static string Rgb(Color c) => $"{F(c.R / 255.0)} {F(c.G / 255.0)} {F(c.B / 255.0)}";

    void Shape(GeometryDrawing g, Matrix toPage, double op)
    {
        if (g.Geometry == null || g.Geometry.IsEmpty()) return;
        var br = g.Brush; var pen = g.Pen;
        if (br != null && br.Opacity > 0) Fill(g.Geometry, br, toPage, op * br.Opacity);
        if (pen?.Brush == null || pen.Thickness <= 0) return;
        if (pen.Brush is not SolidColorBrush sc) { Fill(g.Geometry.GetWidenedPathGeometry(pen), pen.Brush, toPage, op * pen.Brush.Opacity); return; }
        if (sc.Color.A == 0) return;
        b.Append("q\n"); Alpha(1, op * sc.Opacity * sc.Color.A / 255);
        b.Append($"{Rgb(sc.Color)} RG {F(pen.Thickness)} w {(pen.StartLineCap switch { PenLineCap.Round => 1, PenLineCap.Square => 2, _ => 0 })} J {(pen.LineJoin switch { PenLineJoin.Round => 1, PenLineJoin.Bevel => 2, _ => 0 })} j {F(Math.Max(1, pen.MiterLimit))} M ");
        if (pen.DashStyle?.Dashes.Count > 0) b.Append($"[{string.Join(" ", pen.DashStyle.Dashes.Select(d => F(Math.Max(d * pen.Thickness, .01))))}] {F(pen.DashStyle.Offset * pen.Thickness)} d ");
        Path(g.Geometry); b.Append("S\nQ\n");
    }

    void Fill(Geometry geo, Brush br, Matrix toPage, double op)
    {
        switch (br)
        {
            case SolidColorBrush sc:
                if (sc.Color.A == 0) return;
                b.Append("q\n"); Alpha(op * sc.Color.A / 255, 1);
                b.Append(Rgb(sc.Color) + " rg "); b.Append(Path(geo) ? "f*\n" : "f\n"); b.Append("Q\n");
                return;
            case GradientBrush gb when gb.SpreadMethod == GradientSpreadMethod.Pad && gb.GradientStops.Count > 0 && gb.GradientStops.All(q => q.Color.A == 255) && (gb is LinearGradientBrush || gb is RadialGradientBrush rr && rr.GradientOrigin == rr.Center):
                {
                    var r = geo.Bounds;
                    if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) return;
                    var stops = gb.GradientStops.OrderBy(q => q.Offset).ToList();
                    bool rel = gb.MappingMode == BrushMappingMode.RelativeToBoundingBox;
                    var m = rel ? new Matrix(r.Width, 0, 0, r.Height, r.X, r.Y) : Matrix.Identity;
                    if (gb.RelativeTransform != null) m = gb.RelativeTransform.Value * m;
                    if (gb.Transform != null) m *= gb.Transform.Value;
                    string coords, kind;
                    if (gb is LinearGradientBrush l)
                    {
                        // gradient lines stay perpendicular only in page space, so the ends are mapped first
                        Point p0 = l.StartPoint, p1 = l.EndPoint;
                        coords = $"{F6(p0.X)} {F6(p0.Y)} {F6(p1.X)} {F6(p1.Y)}"; kind = "2";
                    }
                    else { var ra = (RadialGradientBrush)gb; m.TranslatePrepend(ra.Center.X, ra.Center.Y); m.ScalePrepend(Math.Max(1e-6, ra.RadiusX), Math.Max(1e-6, ra.RadiusY)); coords = "0 0 0 0 0 1"; kind = "3"; }
                    if (stops[0].Offset > 0) stops.Insert(0, new GradientStop(stops[0].Color, 0));
                    if (stops[stops.Count - 1].Offset < 1) stops.Add(new GradientStop(stops[stops.Count - 1].Color, 1));
                    var fn = new StringBuilder(); var bounds = new List<string>();
                    for (int i = 0; i + 1 < stops.Count; i++) { fn.Append($"<</FunctionType 2/Domain[0 1]/C0[{Rgb(stops[i].Color)}]/C1[{Rgb(stops[i + 1].Color)}]/N 1>>"); if (i > 0) bounds.Add(F6(stops[i].Offset)); }
                    int id = Obj($"<</ShadingType {kind}/ColorSpace/DeviceRGB/Coords[{coords}]/Extend[true true]/Function<</FunctionType 3/Domain[0 1]/Functions[{fn}]/Bounds[{string.Join(" ", bounds)}]/Encode[{string.Join(" ", Enumerable.Repeat("0 1", stops.Count - 1))}]>>>>");
                    shades["S" + id] = id + " 0 R";
                    b.Append("q\n"); Alpha(op, 1); b.Append(Path(geo) ? "W* n\n" : "W n\n"); Cm(m); b.Append($"/S{id} sh\nQ\n");
                    return;
                }
            case ImageBrush ib when ib.ImageSource is BitmapSource src && ib.TileMode == TileMode.None && ib.Viewport == new Rect(0, 0, 1, 1) && ib.ViewportUnits == BrushMappingMode.RelativeToBoundingBox && ib.Stretch == Stretch.Fill && ib.ViewboxUnits == BrushMappingMode.RelativeToBoundingBox && (ib.Transform == null || ib.Transform.Value.IsIdentity) && (ib.RelativeTransform == null || ib.RelativeTransform.Value.IsIdentity):
                {
                    var r = geo.Bounds; var vb = ib.Viewbox;
                    if (r.IsEmpty || vb.Width <= 0 || vb.Height <= 0) return;
                    b.Append("q\n"); b.Append(Path(geo) ? "W* n\n" : "W n\n");
                    Image(src, new Rect(r.X - vb.X / vb.Width * r.Width, r.Y - vb.Y / vb.Height * r.Height, r.Width / vb.Width, r.Height / vb.Height), op);
                    b.Append("Q\n");
                    return;
                }
        }
        var bd = geo.Bounds;
        if (bd.IsEmpty || bd.Width <= 0 || bd.Height <= 0) return;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawGeometry(br, null, geo);
        Picture(dv, bd, toPage, op / Math.Max(.001, br.Opacity));
    }

    void Image(BitmapSource src, Rect r, double op)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        if (!images.TryGetValue(src, out var id))
        {
            BitmapSource p = src;
            if (p.PixelWidth > 3000 || p.PixelHeight > 3000) { double z = 3000.0 / Math.Max(p.PixelWidth, p.PixelHeight); p = new TransformedBitmap(p, new ScaleTransform(z, z)); }
            p = new FormatConvertedBitmap(p, PixelFormats.Bgra32, null, 0);
            int w = p.PixelWidth, h = p.PixelHeight;
            var d = new byte[w * h * 4]; p.CopyPixels(d, w * 4, 0);
            bool alpha = false;
            for (int i = 3; i < d.Length; i += 4) if (d[i] != 255) { alpha = true; break; }
            string mask = "";
            if (alpha) { var a = new byte[w * h]; for (int i = 0; i < a.Length; i++) a[i] = d[i * 4 + 3]; mask = $"/SMask {Stream($"/Type/XObject/Subtype/Image/Width {w}/Height {h}/ColorSpace/DeviceGray/BitsPerComponent 8", a)} 0 R"; }
            string dict = $"/Type/XObject/Subtype/Image/Width {w}/Height {h}/ColorSpace/DeviceRGB/BitsPerComponent 8{mask}";
            if (w * h > 60000) id = Stream(dict + "/Filter/DCTDecode", Imaging.Jpeg(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, d, w * 4), 90), true);
            else { var c = new byte[w * h * 3]; for (int i = 0, j = 0; i < d.Length; i += 4) { c[j++] = d[i + 2]; c[j++] = d[i + 1]; c[j++] = d[i]; } id = Stream(dict, c); }
            images[src] = id;
        }
        xobj["I" + id] = id + " 0 R";
        b.Append("q\n"); Alpha(op, 1);
        b.Append($"{F(r.Width)} 0 0 {F(-r.Height)} {F(r.X)} {F(r.Bottom)} cm /I{id} Do\nQ\n");
    }

    /// <summary>Adds a path and returns true when it is filled by the even-odd rule.</summary>
    bool Path(Geometry g)
    {
        var p = g as PathGeometry ?? PathGeometry.CreateFromGeometry(g);
        bool t = p.Transform != null && !p.Transform.Value.IsIdentity;
        Point M(Point q) => t ? p.Transform.Value.Transform(q) : q;
        string S(Point q) { q = M(q); return F(q.X) + " " + F(q.Y); }
        bool any = false;
        foreach (var f in p.Figures)
        {
            any = true;
            var cur = f.StartPoint;
            b.Append(S(cur) + " m\n");
            void C(Point a, Point c, Point e) { b.Append($"{S(a)} {S(c)} {S(e)} c\n"); cur = e; }
            void Q(Point a, Point e) => C(cur + (a - cur) * (2.0 / 3), e + (a - e) * (2.0 / 3), e);
            foreach (var s in f.Segments)
                switch (s)
                {
                    case LineSegment l: b.Append(S(cur = l.Point) + " l\n"); break;
                    case PolyLineSegment l: foreach (var q in l.Points) b.Append(S(cur = q) + " l\n"); break;
                    case BezierSegment z: C(z.Point1, z.Point2, z.Point3); break;
                    case PolyBezierSegment z: for (int i = 0; i + 2 < z.Points.Count; i += 3) C(z.Points[i], z.Points[i + 1], z.Points[i + 2]); break;
                    case QuadraticBezierSegment z: Q(z.Point1, z.Point2); break;
                    case PolyQuadraticBezierSegment z: for (int i = 0; i + 1 < z.Points.Count; i += 2) Q(z.Points[i], z.Points[i + 1]); break;
                    case ArcSegment a:
                        // arcs are flattened finely by the framework
                        var one = new PathGeometry(new[] { new PathFigure(cur, new[] { a.Clone() }, false) }).GetFlattenedPathGeometry(.02, ToleranceType.Absolute);
                        foreach (var fs in one.Figures.SelectMany(x => x.Segments)) if (fs is PolyLineSegment pl) foreach (var q in pl.Points) b.Append(S(q) + " l\n"); else if (fs is LineSegment ls) b.Append(S(ls.Point) + " l\n");
                        cur = a.Point; b.Append(S(cur) + " l\n");
                        break;
                }
            if (f.IsClosed) b.Append("h\n");
        }
        if (!any) b.Append("0 0 m\n");
        return p.FillRule == FillRule.EvenOdd;
    }
}
