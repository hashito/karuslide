namespace Hakushi;

static partial class Transitions
{
    /// <summary>Draws the frame at progress p between two slide pictures.</summary>
    public static void Draw(DrawingContext dc, TransitionInfo t, ImageSource old, ImageSource now, Size size, double p) => new Painter(dc, t, old, now, size, p).Run();

    sealed class Painter
    {
        readonly DrawingContext dc;
        readonly TransitionInfo t;
        readonly ImageSource old, now;
        readonly double w, h, p, e, dx, dy;
        readonly Rect full;
        readonly Point ct;
        readonly string o;

        public Painter(DrawingContext dc, TransitionInfo t, ImageSource old, ImageSource now, Size size, double p)
        {
            this.dc = dc; this.t = t; this.old = old; this.now = now; this.p = p;
            w = size.Width; h = size.Height; full = new Rect(size); ct = new Point(w / 2, h / 2); o = t.Option ?? ""; e = Smooth(p);
            if (o is "l" or "ld" or "lu") dx = -1; else if (o is "r" or "rd" or "ru") dx = 1;
            if (o is "u" or "lu" or "ru") dy = -1; else if (o is "d" or "ld" or "rd") dy = 1;
            if (dx == 0 && dy == 0) dx = -1;
        }

        static double Smooth(double p) => p * p * (3 - 2 * p);

        static Matrix Around(double sx, double sy, double rot, Point c, double mx = 0, double my = 0, double skew = 0)
        {
            var m = Matrix.Identity;
            m.Translate(-c.X, -c.Y); m.Scale(Math.Max(1e-4, sx), Math.Max(1e-4, sy));
            if (skew != 0) m.Skew(0, skew);
            m.Rotate(rot); m.Translate(c.X + mx, c.Y + my);
            return m;
        }

        void Img(ImageSource i, double op = 1) { if (op < 1) dc.PushOpacity(Math.Max(0, op)); dc.DrawImage(i, full); if (op < 1) dc.Pop(); }
        void Mx(ImageSource i, Matrix m, double op = 1) { dc.PushTransform(new MatrixTransform(m)); Img(i, op); dc.Pop(); }
        void At(ImageSource i, double x, double y, double op = 1) => Mx(i, new Matrix(1, 0, 0, 1, x, y), op);
        void Clip(ImageSource i, Geometry g) { if (g == null) { Img(i); return; } dc.PushClip(g); Img(i); dc.Pop(); }
        void Dark(Rect r, double op) => dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(ColorMath.B(op), 0, 0, 0)), null, r);
        void Light(double op) => dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(ColorMath.B(op), 255, 255, 255)), null, full);
        Geometry F(string f) => Reveal.For(f, full, p);

        void Piece(ImageSource i, Rect r, Matrix m, double op = 1)
        {
            if (op <= 0) return;
            dc.PushTransform(new MatrixTransform(m));
            if (op < 1) dc.PushOpacity(op);
            dc.PushClip(new RectangleGeometry(r)); dc.DrawImage(i, full); dc.Pop();
            if (op < 1) dc.Pop();
            dc.Pop();
        }

        void Tiles(int nx, int ny, Action<int, int, Rect, Point, double> f)
        {
            var r = Reveal.Noise(nx * ny);
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    var q = new Rect(w * x / nx - .3, h * y / ny - .3, w / nx + .6, h / ny + .6);
                    f(x, y, q, new Point(q.X + q.Width / 2, q.Y + q.Height / 2), r[y * nx + x]);
                }
        }

        /// <summary>A card seen at an angle. Thin strips imitate the perspective; a0 and a1 are the edge heights.</summary>
        void Face(ImageSource i, double a0, double a1, double x0, double x1, double dark)
        {
            const int S = 24;
            if (x1 - x0 < .5) return;
            double sx = (x1 - x0) / w;
            for (int k = 0; k < S; k++)
            {
                double sy = a0 + (a1 - a0) * (k + .5) / S;
                Piece(i, new Rect(w * k / S - .3, 0, w / S + .9, h), new Matrix(sx, 0, 0, sy, x0, h / 2 * (1 - sy)));
            }
            if (dark > 0) dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(ColorMath.B(dark), 0, 0, 0)), null, Reveal.Poly(new Point(x0, h / 2 * (1 - a0)), new Point(x1, h / 2 * (1 - a1)), new Point(x1, h / 2 * (1 + a1)), new Point(x0, h / 2 * (1 + a0))));
        }

        void Cube(bool inverted)
        {
            Dark(full, 1);
            if (dy != 0)
            {
                bool up = dy < 0;
                Mx(old, Around(1, 1 - e, 0, new Point(w / 2, up ? 0 : h)), 1 - .4 * e);
                Mx(now, Around(1, e, 0, new Point(w / 2, up ? h : 0)), .6 + .4 * e);
                return;
            }
            bool left = dx < 0;
            double k = left ? e : 1 - e, edge = w * (1 - Math.Sin(k * Math.PI / 2)), bulge = Math.Sin(e * Math.PI);
            double mid = inverted ? 1 - .25 * bulge : 1, outer = inverted ? 1 : .8;
            double l = 1 - (1 - outer) * k, r = 1 - (1 - outer) * (1 - k);
            Face(left ? old : now, l, mid, 0, edge, .4 * k);
            Face(left ? now : old, mid, r, edge, w, .4 * (1 - k));
        }

        void Flip()
        {
            Dark(full, 1);
            bool first = e < .5;
            double a = first ? e * 2 : 2 - e * 2, s = Math.Cos(a * Math.PI / 2), near = 1 + .05 * a, far = 1 - .2 * a;
            bool tall = dx < 0 == first;
            Face(first ? old : now, tall ? near : far, tall ? far : near, w / 2 * (1 - s), w / 2 * (1 + s), .3 * a);
        }

        void Curl()
        {
            Img(now);
            bool left = dx < 0;
            double fold = left ? w * (1 - e) : w * e, turned = left ? w - fold : fold, rest = w - turned, back = Math.Min(rest, turned) * (t.Id == "peelOff" ? .35 : 1);
            Clip(old, new RectangleGeometry(left ? new Rect(0, 0, rest, h) : new Rect(fold, 0, rest, h)));
            var sheet = left ? new Rect(fold - back, 0, back, h) : new Rect(fold, 0, back, h);
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(252, 252, 252), Color.FromRgb(205, 205, 205), left ? 0 : 180), null, sheet);
            double sh = Math.Min(40, turned);
            dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(80, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), left ? 0 : 180), null, left ? new Rect(fold, 0, sh, h) : new Rect(fold - sh, 0, sh, h));
        }

        void Wipe()
        {
            Img(old);
            var b = new LinearGradientBrush { StartPoint = new Point(dx < 0 ? 1 : 0, dy < 0 ? 1 : 0), EndPoint = new Point(dx > 0 ? 1 : 0, dy > 0 ? 1 : 0) };
            b.GradientStops.Add(new GradientStop(Colors.Black, p * 1.2 - .2)); b.GradientStops.Add(new GradientStop(Colors.Transparent, p * 1.2));
            dc.PushOpacityMask(b); Img(now); dc.Pop();
        }

        void Turning()
        {
            bool blinds = t.Id == "blinds", hz = o == "horz";
            if (blinds) Dark(full, 1); else Img(old);
            int nx = blinds ? hz ? 1 : 8 : 8, ny = blinds ? hz ? 6 : 1 : 6;
            Tiles(nx, ny, (x, y, r, c, _) =>
            {
                double wait = blinds ? 0 : .5 * (hz ? (double)x / nx + y % 2 * .06 : (double)y / ny + x % 2 * .06), q = ColorMath.Clamp((p - wait) / (blinds ? 1 : .46)), s = Math.Abs(Math.Cos(q * Math.PI));
                if (q <= 0 && !blinds) return;
                if (!blinds) Dark(r, 1);
                bool flat = blinds && hz;
                Piece(q < .5 ? old : now, r, Around(flat ? 1 : s, flat ? s : 1, 0, c));
            });
        }

        void Shards()
        {
            bool flips = t.Id is "honeycomb" or "glitter";
            Img(flips && p < .5 ? old : now);
            int nx = t.Id == "fracture" ? 8 : t.Id == "crush" ? 6 : 24, ny = t.Id == "fracture" ? 6 : t.Id == "crush" ? 4 : 14;
            Tiles(nx, ny, (x, y, r, c, n) =>
            {
                var v = c - ct;
                switch (t.Id)
                {
                    case "fracture": { double q = ColorMath.Clamp(p * 1.3 - n * .3); Piece(old, r, Around(1 + q * .6, 1 + q * .6, (n - .5) * 240 * q, c, v.X * q * 1.5, v.Y * q * 1.5 + h * q * q), 1 - q); break; }
                    case "crush": Piece(old, r, Around(1 - e, 1 - e, (n - .5) * 120 * e, c, -v.X * e, -v.Y * e), 1 - p * p); break;
                    case "vortex":
                        {
                            double q = ColorMath.Clamp(p * 2 - n), rad = v.Length * (1 - q), th = Math.Atan2(v.Y, v.X) + q * 4;
                            Piece(old, r, Around(1 - q * .6, 1 - q * .6, q * 360 * (n - .5), c, ct.X + rad * Math.Cos(th) - c.X, ct.Y + rad * Math.Sin(th) - c.Y), 1 - q);
                            break;
                        }
                    default:
                        {
                            double pos = t.Id == "honeycomb" ? Math.Min(1, v.Length / (w * .6)) : dy != 0 ? dy < 0 ? 1 - c.Y / h : c.Y / h : dx < 0 ? 1 - c.X / w : c.X / w;
                            double q = ColorMath.Clamp((p * 1.2 - pos * .5 - n * .1) / .6), s = Math.Abs(Math.Cos(q * Math.PI));
                            Piece(q < .5 ? old : now, r, Around(s, t.Id == "honeycomb" ? s : 1, t.Id == "honeycomb" ? q * 120 : 0, c));
                            break;
                        }
                }
            });
        }

        void Shred()
        {
            Dark(full, 1);
            bool strips = o.StartsWith("strip", StringComparison.Ordinal), outw = o.EndsWith("out", StringComparison.Ordinal), first = p < .5;
            double q = first ? Smooth(p * 2) : 1 - Smooth(p * 2 - 1);
            Tiles(strips ? 24 : 12, strips ? 1 : 8, (x, y, r, c, n) =>
            {
                double z = outw == first ? 1 + q * (.5 + n) : 1 - q * (.5 + n / 2);
                Piece(first ? old : now, r, Around(z, z, (n - .5) * 120 * q, c, (c.X - ct.X) * q * (n - .3), (n - .5) * h * q), 1 - q);
            });
        }

        void Cloth()
        {
            Img(now);
            for (int i = 0; i < 20; i++)
            {
                int k = dx < 0 ? i : 19 - i;
                double q = ColorMath.Clamp(p * 1.8 - k * .04), wave = Math.Sin(p * 12 + k * .5) * h * .03 * Math.Min(1, p * 3);
                var r = new Rect(w * i / 20, 0, w / 20 + .6, h);
                Piece(old, r, t.Id == "wind" ? new Matrix(1, 0, 0, 1, dx * w * 1.2 * q * q, wave) : new Matrix(1, 0, 0, Math.Max(.001, 1 - q * q), 0, wave * (1 - q)));
            }
        }

        void Curtains()
        {
            Img(now);
            for (int i = 0; i < 20; i++)
            {
                double sq = Math.Max(.001, 1 - e), ox = i < 10 ? 0 : w;
                var r = new Rect(w / 20 * i, 0, w / 20 + .5, h);
                Piece(old, r, new Matrix(sq, 0, 0, 1, ox * (1 - sq), 0));
                Dark(new Rect(ox * (1 - sq) + r.X * sq, 0, r.Width * sq, h), i % 2 == 0 ? .35 * Math.Min(1, p * 4) : .05);
            }
        }

        void Doors()
        {
            Dark(full, 1);
            double z = .6 + .4 * e, f = 1 - e * .5;
            Mx(now, Around(z, z, 0, ct), e);
            if (o == "horz") { Piece(old, new Rect(0, 0, w, h / 2), Around(1, 1 - e, 0, new Point(w / 2, 0)), f); Piece(old, new Rect(0, h / 2, w, h / 2), Around(1, 1 - e, 0, new Point(w / 2, h)), f); }
            else { Piece(old, new Rect(0, 0, w / 2, h), Around(1 - e, 1, 0, new Point(0, h / 2)), f); Piece(old, new Rect(w / 2, 0, w / 2, h), Around(1 - e, 1, 0, new Point(w, h / 2)), f); }
        }

        void Switch()
        {
            Dark(full, 1);
            double a = Math.Sin(p * Math.PI), s = 1 - .35 * a;
            void Old() => Mx(old, Around(s * (1 - .15 * e), s * (1 - .15 * e), 0, ct, dx * w * .45 * a), p < .5 ? 1 : 2 - 2 * p);
            void New() => Mx(now, Around(s * (.85 + .15 * e), s * (.85 + .15 * e), 0, ct, -dx * w * .45 * a));
            if (p < .5) { New(); Old(); } else { Old(); New(); }
        }

        void Plane()
        {
            Img(now);
            double q = Smooth(ColorMath.Clamp(p / .45)), f = ColorMath.Clamp((p - .45) / .55);
            dc.PushTransform(new MatrixTransform(Around(1 - .7 * q, 1 - .82 * q, dx * -14 * f, ct, dx * w * 1.2 * f * f, -h * .9 * f * f, -10 * q)));
            dc.PushClip(Reveal.Poly(new Point(0, h * .5 * q), new Point(w, 0), new Point(w * (1 - .15 * q), h), new Point(w * .1 * q, h * (1 - .35 * q))));
            Img(old); Dark(full, .12 * q);
            dc.Pop(); dc.Pop();
        }

        void Ripple()
        {
            Img(old);
            var c = o switch { "ld" => new Point(w, 0), "lu" => new Point(w, h), "rd" => new Point(0, 0), "ru" => new Point(0, h), _ => ct };
            double r = Math.Sqrt(w * w + h * h) * p * 1.15;
            for (int k = 5; k >= 0; k--)
            {
                double z = 1 + .03 * Math.Sin(k * 1.3) * (1 - p), q = r + k * 18 * (1 - p);
                dc.PushClip(new EllipseGeometry(c, q, q)); Mx(now, Around(z, z, 0, c), k == 0 ? 1 : .25); dc.Pop();
            }
        }

        void Prestige()
        {
            Img(old);
            for (int k = 0; k < 12; k++)
            {
                double q = ColorMath.Clamp(p * 1.6 - k * .05), a = Math.Sin(k * 1.7), z = 1 + .4 * (1 - q);
                if (q > 0) Mx(now, Around(z, z, a * 25 * (1 - q), ct, a * w * .5 * (1 - q), Math.Cos(k * 2.3) * h * .5 * (1 - q)), q * .5);
            }
            Img(now, ColorMath.Clamp(p * 3 - 2));
        }

        void Comb()
        {
            Img(old);
            for (int i = 0; i < 12; i++)
            {
                double s = i % 2 == 0 ? 1 : -1;
                bool hz = o == "horz";
                var r = hz ? new Rect(0, h * i / 12, w, h / 12 + .5) : new Rect(w * i / 12, 0, w / 12 + .5, h);
                Piece(old, r, new Matrix(1, 0, 0, 1, hz ? s * w * e : 0, hz ? 0 : s * h * e));
                Piece(now, r, new Matrix(1, 0, 0, 1, hz ? s * w * (e - 1) : 0, hz ? 0 : s * h * (e - 1)));
            }
        }

        void Carousel()
        {
            Dark(full, 1);
            bool wheel = t.Id == "ferris";
            double z = 1 - .25 * Math.Sin(p * Math.PI), lift = wheel ? h * .5 : 0;
            Mx(old, Around(z, z, wheel ? dx * 30 * e : 0, ct, dx * w * 1.06 * e, lift * e * e));
            Mx(now, Around(z, z, wheel ? -dx * 30 * (1 - e) : 0, ct, dx * w * 1.06 * (e - 1), lift * (1 - e) * (1 - e)));
        }

        public void Run()
        {
            if (p <= 0) { Img(old); return; }
            if (p >= 1 || t.Id == "none") { Img(now); return; }
            switch (t.Id)
            {
                case "cut": if (o == "black" && p < .5) Dark(full, 1); else Img(p < .3 ? old : now); break;
                case "fade" when o == "black": Dark(full, 1); if (p < .5) Img(old, 1 - 2 * p); else Img(now, 2 * p - 1); break;
                case "push": case "pan": At(old, dx * w * e - dx * .75, dy * h * e - dy * .75); At(now, dx * w * (e - 1), dy * h * (e - 1)); break;
                case "cover": Img(old); At(now, dx * w * (e - 1), dy * h * (e - 1)); break;
                case "pull": Img(now); At(old, dx * w * e, dy * h * e); break;
                case "wipe": Wipe(); break;
                case "split":
                    Img(old);
                    Clip(now, F(o switch { "in-vert" => "barn(outVertical)", "in-horz" => "barn(inHorizontal)", "out-horz" => "barn(outHorizontal)", _ => "barn(inVertical)" }));
                    break;
                case "reveal": Dark(full, 1); if (p < .5) At(old, dx * w * .12 * p, 0, 1 - p * 2); else At(now, -dx * w * .12 * (1 - p), 0, p * 2 - 1); break;
                case "randomBar": Img(old); Clip(now, F(o == "horz" ? "randombar(horizontal)" : "randombar(vertical)")); break;
                case "shape": if (o == "zoom-in") { Img(now); Clip(old, Reveal.For("box(out)", full, 1 - p)); } else { Img(old); Clip(now, F(o == "zoom-out" ? "box(out)" : o + "(out)")); } break;
                case "flash": Img(p < .25 ? old : now); Light(p < .25 ? p * 4 : 1 - (p - .25) / .75); break;
                case "dissolve": Img(old); Clip(now, F("dissolve")); break;
                case "checker": case "blinds": Turning(); break;
                case "clock":
                    Img(old);
                    var g = F(o == "wedge" ? "wedge" : "wheel(1)");
                    if (o == "wheelReverse") { g = g.Clone(); g.Transform = new ScaleTransform(-1, 1, w / 2, 0); }
                    Clip(now, g);
                    break;
                case "comb": Comb(); break;
                case "warp":
                case "flythrough":
                    {
                        bool zin = o != "out";
                        double a = zin ? 1 + e * .6 : 1 - e * .4, b = zin ? .6 + .4 * e : 1.6 - .6 * e;
                        Dark(full, 1); Mx(now, Around(b, b, 0, ct), e); Mx(old, Around(a, a, 0, ct), 1 - e);
                        break;
                    }
                case "prism": case "rotate": Cube(false); break;
                case "box": case "orbit": Cube(true); break;
                case "flip": Flip(); break;
                case "switch": Switch(); break;
                case "gallery": case "conveyor": case "ferris": Carousel(); break;
                case "doors": case "window": Doors(); break;
                case "curtains": Curtains(); break;
                case "fallOver": Img(now); Mx(old, Around(1, 1, dx * 90 * p * p, new Point(dx < 0 ? 0 : w, h))); break;
                case "drape": case "wind": Cloth(); break;
                case "prestige": Prestige(); break;
                case "fracture": case "crush": case "glitter": case "honeycomb": case "vortex": Shards(); break;
                case "shred": Shred(); break;
                case "ripple": Ripple(); break;
                case "peelOff": case "pageCurlDouble": Curl(); break;
                case "airplane": case "origami": Plane(); break;
                default: Img(old); Img(now, t.Id == "morph" ? e : p); break;
            }
        }
    }
}
