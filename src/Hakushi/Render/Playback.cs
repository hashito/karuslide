namespace Hakushi;

/// <summary>What an animation does to one target at one moment.</summary>
sealed class AnimState
{
    public bool Visible = true;
    public double Opacity = 1, X, Y, SX = 1, SY = 1, Rot;
    public Geometry Clip;
    public Color? Fill, Line, Font;
    public string Media;
}

struct AnimKey : IEquatable<AnimKey>
{
    public int Shape, Para; public bool Bg;
    public bool Equals(AnimKey o) => o.Shape == Shape && o.Para == Para && o.Bg == Bg;
    public override bool Equals(object o) => o is AnimKey k && Equals(k);
    public override int GetHashCode() => Shape * 397 + Para * 2 + (Bg ? 1 : 0);
}

/// <summary>Evaluates the timing of a slide as a pure function of step and time.</summary>
sealed class Timeline
{
    sealed class Item { public Effect E; public AnimKey Key; public double Start; }
    sealed class Group { public List<Item> Items = new(); public double Length; public bool Auto; }

    readonly List<Group> main = new();
    readonly Dictionary<int, List<Group>> triggered = new();
    readonly Size slide;
    readonly Func<XElement, Color> color;
    readonly Func<AnimKey, Rect> bounds;
    readonly HashSet<AnimKey> hiddenAtStart = new();
    readonly HashSet<int> texty = new();

    /// <summary>Number of steps including step 0, the state before the first click.</summary>
    public int Steps => main.Count + 1;
    public IEnumerable<AnimKey> Keys { get; }
    public IEnumerable<int> Triggers => triggered.Keys;

    public Timeline(XElement root, Size slide, Func<AnimKey, Rect> bounds, Func<XElement, Color> color)
    {
        this.slide = slide; this.bounds = bounds; this.color = color;
        foreach (var sp in root.Descendants(N.P + "sp")) if (Shp.TxBody(sp) is XElement tb && Txt.Plain(tb).Trim().Length > 0) texty.Add(Shp.Id(sp));
        var list = Anims.Read(root);
        Split(list.Where(e => e.TriggerShape == 0), main);
        foreach (var t in list.Where(e => e.TriggerShape != 0).GroupBy(e => e.TriggerShape)) { var l = new List<Group>(); Split(t, l); triggered[t.Key] = l; }
        var all = main.Concat(triggered.Values.SelectMany(g => g)).SelectMany(g => g.Items).ToList();
        Keys = all.Select(i => i.Key).Distinct().ToList();
        foreach (var k in Keys)
            if (all.First(i => i.Key.Equals(k)) is Item f && all.Where(i => i.Key.Equals(k)).FirstOrDefault(i => i.E.Class is "entr" or "exit")?.E.Class == "entr") hiddenAtStart.Add(k);
    }

    static AnimKey KeyOf(Effect e) => new() { Shape = e.Shape, Para = e.Para, Bg = e.Background };

    static void Split(IEnumerable<Effect> fx, List<Group> to)
    {
        Group g = null;
        double start = 0, end = 0;
        foreach (var e in fx)
        {
            if (g == null || e.Trigger == Trigger.Click) { to.Add(g = new Group { Auto = e.Trigger != Trigger.Click }); start = end = 0; }
            else if (e.Trigger == Trigger.After) start = end;
            g.Items.Add(new Item { E = e, Key = KeyOf(e), Start = start + e.Delay });
            end = Math.Max(end, start + e.Delay + e.Total);
            g.Length = Math.Max(g.Length, end);
        }
    }

    /// <summary>The first group starts by itself when its first effect is "with" or "after previous".</summary>
    public bool StartsByItself => main.Count > 0 && main[0].Auto;
    public double Length(int step) => step <= 0 || step > main.Count ? 0 : main[step - 1].Length;
    public int TriggerSteps(int shape) => triggered.TryGetValue(shape, out var l) ? l.Count : 0;
    public double TriggerLength(int shape, int n) => triggered[shape][n].Length;

    /// <summary>Media commands between two times of a step.</summary>
    public IEnumerable<(int Shape, string Command)> Commands(int step, double from, double to) => step <= 0 || step > main.Count ? Enumerable.Empty<(int, string)>() : Cmds(main[step - 1], from, to);
    public IEnumerable<(int Shape, string Command)> TriggerCommands(int shape, int n, double from, double to) => Cmds(triggered[shape][n], from, to);
    /// <summary>Sounds of effects that start between two times of a step, as relationship ids.</summary>
    public IEnumerable<string> Sounds(int step, double from, double to) => step <= 0 || step > main.Count ? Enumerable.Empty<string>() : main[step - 1].Items.Where(i => i.Start >= from && i.Start < to && i.E.Sound != null).Select(i => i.E.Sound);
    public IEnumerable<string> TriggerSounds(int shape, int n) => triggered[shape][n].Items.Where(i => i.E.Sound != null).Select(i => i.E.Sound);
    static IEnumerable<(int, string)> Cmds(Group g, double from, double to) => g.Items.Where(i => i.E.Class == "mediacall" && i.Start >= from && i.Start < to).Select(i => (i.E.Shape, i.E.Par.Descendants(N.P + "cmd").FirstOrDefault().Str("cmd") ?? ""));

    /// <summary>State of all animated targets. Triggered groups that ran are given with their elapsed time.</summary>
    public Dictionary<AnimKey, AnimState> At(int step, double time, IEnumerable<(int Shape, int Index, double Time)> triggers = null)
    {
        var res = Keys.ToDictionary(k => k, k => new AnimState { Visible = !hiddenAtStart.Contains(k) });
        for (int s = 1; s <= Math.Min(step, main.Count); s++)
        {
            foreach (var i in main[s - 1].Items) Apply(i, s < step ? double.MaxValue : time - i.Start, res[i.Key]);
            foreach (var i in main[s - 1].Items) After(i, s < step, s < step ? double.MaxValue : time - i.Start, res[i.Key]);
        }
        if (triggers != null) foreach (var (sh, ix, t) in triggers) foreach (var i in triggered[sh][ix].Items) { Apply(i, t - i.Start, res[i.Key]); After(i, false, t - i.Start, res[i.Key]); }
        return res;
    }

    void Apply(Item it, double t, AnimState s)
    {
        if (t < 0) return;
        double one = it.E.Duration, total = it.E.Total, spread = it.E.Spread;
        bool done = t >= total;
        if (done && it.E.Rewind) return;
        // by-letter and by-word text: the effect is stretched over the walk and revealed in reading order
        if (spread > 0 && !done) t *= (total - spread) / total;
        double local;
        if (one <= 0) local = done ? double.MaxValue : t;
        else if (done) local = it.E.AutoReverse ? 0 : double.MaxValue;
        else
        {
            double pass = it.E.AutoReverse ? one * 2 : one;
            local = t % pass;
            if (it.E.AutoReverse && local > one) local = 2 * one - local;
            double acc = it.E.Accel, dec = it.E.Decel;
            if (acc + dec > 0) local = Ease(local / one, acc / Math.Max(1, acc + dec), dec / Math.Max(1, acc + dec)) * one;
        }
        foreach (var b in it.E.Behaviors) Behave(b, local, s, it.Key);
        if (spread > 0 && !done && it.E.Class is "entr" or "exit")
        {
            var rc = bounds(it.Key);
            double q = Math.Min(1, t / Math.Max(1e-6, total - spread));
            s.Clip = Reveal.For("wipe(left)", new Rect(rc.X - rc.Width * .02, rc.Y - rc.Height * .02, rc.Width * 1.04, rc.Height * 1.04), it.E.Class == "entr" ? q : 1 - q);
        }
    }

    /// <summary>Dims or hides a target after its effect: on the next click, or as soon as the effect ends.</summary>
    void After(Item it, bool clicked, double t, AnimState s)
    {
        foreach (var b in it.E.AfterBehaviors)
            if (Effect.OnNextClick(b) ? clicked : t >= it.E.Total) Behave(b, double.MaxValue, s, it.Key);
    }

    static double Ease(double p, double acc, double dec)
    {
        if (acc + dec <= 0) return p;
        double v = 1 / (1 - acc / 2 - dec / 2);
        if (p < acc) return v * p * p / (2 * acc);
        if (p > 1 - dec) { double q = 1 - p; return 1 - v * q * q / (2 * dec); }
        return v * (p - acc / 2);
    }

    void Behave(XElement b, double t, AnimState s, AnimKey key)
    {
        var c = Effect.BCtn(b);
        if (c == null) return;
        double delay = c.At(N.P + "stCondLst", N.P + "cond").Num("delay") / 1000, dur = Effect.Dur(c);
        if (t < delay) return;
        bool rev = c.Bool("autoRev"), hold = c.Str("fill") is "hold" or "freeze" or "both";
        double p = dur <= 0 ? 1 : (t - delay) / dur;
        bool over = p >= (rev ? 2 : 1);
        if (over)
        {
            if (rev) p = 0;
            else p = 1;
            if (!hold && b.Name.LocalName is not ("animEffect" or "set")) return;
        }
        else if (rev && p > 1) p = 2 - p;
        p = Ease(p, c.Num("accel") / 1e5, c.Num("decel") / 1e5);
        var attrs = b.Descendants(N.P + "attrName").Select(a => a.Value).ToList();
        // PowerPoint's dim colour: the text of a shape with text, otherwise its fill
        if (attrs.Count > 0 && attrs[0] == "ppt_c") attrs[0] = texty.Contains(key.Shape) ? "style.color" : "fillcolor";
        var rc = bounds(key);
        double w = Math.Max(1e-6, rc.Width / slide.Width), h = Math.Max(1e-6, rc.Height / slide.Height), x = (rc.X + rc.Width / 2) / slide.Width, y = (rc.Y + rc.Height / 2) / slide.Height;
        switch (b.Name.LocalName)
        {
            case "set":
                {
                    var v = b.Element(N.P + "to")?.Elements().FirstOrDefault();
                    Assign(attrs.FirstOrDefault(), v.Str("val"), v, s, x, y, w, h, 1);
                    break;
                }
            case "animEffect":
                {
                    var f = b.Str("filter") ?? "fade";
                    bool @in = b.Str("transition") != "out";
                    if (f == "image") { if (b.Str("prLst") is string pl && pl.StartsWith("opacity:", StringComparison.Ordinal) && double.TryParse(pl.Substring(8), NumberStyles.Float, X.Inv, out var o)) s.Opacity = 1 + (o - 1) * p; break; }
                    if (c.Str("tmFilter") is string tf) { s.Opacity *= 1 - Filtered(tf, p); break; }
                    double v = @in ? p : 1 - p;
                    if (f == "fade") s.Opacity = v;
                    else s.Clip = over ? (@in ? null : s.Clip) : Reveal.For(f, new Rect(-rc.Width * .02 + rc.X, rc.Y - rc.Height * .02, rc.Width * 1.04, rc.Height * 1.04), v);
                    break;
                }
            case "anim":
                {
                    if (attrs.Count == 0) break;
                    var tavs = b.Element(N.P + "tavLst")?.Elements(N.P + "tav").ToList();
                    if (tavs == null || tavs.Count == 0)
                    {
                        double cur = Base(attrs[0], x, y, w, h);
                        double from = b.Str("from") is string fs ? Expr.Eval(fs, x, y, w, h, p) : cur, to = b.Str("to") is string ts ? Expr.Eval(ts, x, y, w, h, p) : b.Str("by") is string bs ? from + Expr.Eval(bs, x, y, w, h, p) : cur;
                        Assign(attrs[0], null, null, s, x, y, w, h, from + (to - from) * p);
                        break;
                    }
                    int i = tavs.FindLastIndex(v => v.Num("tm") / 1e5 <= p + 1e-9);
                    if (i < 0) i = 0;
                    var a = tavs[i].Element(N.P + "val")?.Elements().FirstOrDefault();
                    if (b.Str("calcmode") == "discrete" || a?.Name.LocalName is "boolVal") { Assign(attrs[0], a.Str("val"), a, s, x, y, w, h, double.NaN); break; }
                    if (a?.Name.LocalName == "clrVal") { SetColor(attrs[0], s, color(a.Elements().First())); break; }
                    double V(XElement tav) => Expr.Eval(tav.Element(N.P + "val")?.Elements().FirstOrDefault().Str("val") ?? "0", x, y, w, h, p);
                    double va = V(tavs[i]);
                    if (i + 1 < tavs.Count)
                    {
                        double t0 = tavs[i].Num("tm") / 1e5, t1 = tavs[i + 1].Num("tm") / 1e5, q = t1 > t0 ? (p - t0) / (t1 - t0) : 1;
                        if (tavs[i].Str("fmla") is string fm)
                        {
                            double lin = va + (V(tavs[i + 1]) - va) * q;
                            va = Expr.Eval(fm, x, y, w, h, lin);
                        }
                        else va += (V(tavs[i + 1]) - va) * q;
                    }
                    else if (i > 0 && tavs[i - 1].Str("fmla") is string fm2) va = Expr.Eval(fm2, x, y, w, h, va);
                    Assign(attrs[0], null, null, s, x, y, w, h, va);
                    break;
                }
            case "animScale":
                {
                    XElement by = b.Element(N.P + "by"), from = b.Element(N.P + "from"), to = b.Element(N.P + "to");
                    double fx = from.Num("x", 1e5) / 1e5, fy = from.Num("y", 1e5) / 1e5, tx = to != null ? to.Num("x") / 1e5 : fx * by.Num("x", 1e5) / 1e5, ty = to != null ? to.Num("y") / 1e5 : fy * by.Num("y", 1e5) / 1e5;
                    s.SX *= fx + (tx - fx) * p; s.SY *= fy + (ty - fy) * p;
                    break;
                }
            case "animRot":
                {
                    double from = b.Num("from") / 60000, to = b.Str("to") != null ? b.Num("to") / 60000 : from + b.Num("by") / 60000;
                    s.Rot += from + (to - from) * p;
                    break;
                }
            case "animMotion":
                {
                    var q = MotionPath.At(b.Str("path"), p);
                    s.X += q.X * slide.Width; s.Y += q.Y * slide.Height;
                    break;
                }
            case "animClr":
                {
                    var to = b.Element(N.P + "to")?.Elements().FirstOrDefault();
                    if (to == null || attrs.Count == 0) break;
                    var tc = color(to);
                    var from = b.Element(N.P + "from")?.Elements().FirstOrDefault();
                    var fc = from != null ? color(from) : attrs[0] switch { "style.color" => s.Font, "stroke.color" => s.Line, _ => s.Fill } ?? Color.FromArgb(0, tc.R, tc.G, tc.B);
                    SetColor(attrs[0], s, ColorMath.Mix(fc, tc, p));
                    break;
                }
            case "cmd": s.Media = b.Str("cmd"); break;
        }
    }

    static void SetColor(string attr, AnimState s, Color c) { if (attr == "style.color") s.Font = c; else if (attr == "stroke.color") s.Line = c; else s.Fill = c; }

    static double Base(string a, double x, double y, double w, double h) => a switch { "ppt_x" => x, "ppt_y" => y, "ppt_w" => w, "ppt_h" => h, "style.opacity" => 1, _ => 0 };

    void Assign(string attr, string str, XElement v, AnimState s, double x, double y, double w, double h, double n)
    {
        if (str != null && v?.Name.LocalName != "clrVal" && attr is not "style.visibility") n = Expr.Eval(str, x, y, w, h, 1);
        switch (attr)
        {
            case "style.visibility": s.Visible = str != "hidden"; break;
            case "ppt_x": s.X = (n - x) * slide.Width; break;
            case "ppt_y": s.Y = (n - y) * slide.Height; break;
            case "ppt_w": s.SX = n / w; break;
            case "ppt_h": s.SY = n / h; break;
            case "r": case "style.rotation": case "ppt_r": s.Rot = n; break;
            case "style.opacity": s.Opacity = ColorMath.Clamp(n); break;
            case "fillcolor": case "style.color": case "stroke.color": if (v?.Name.LocalName == "clrVal" && v.Elements().FirstOrDefault() is XElement c) SetColor(attr, s, color(c)); break;
        }
    }

    static double Filtered(string f, double p)
    {
        var pts = f.Split(';').Select(x => x.Split(',')).Where(x => x.Length == 2).Select(x => (T: double.Parse(x[0], X.Inv), V: double.Parse(x[1], X.Inv))).ToList();
        for (int i = 0; i + 1 < pts.Count; i++) if (p >= pts[i].T && p <= pts[i + 1].T) return pts[i + 1].T <= pts[i].T ? pts[i + 1].V : pts[i].V + (pts[i + 1].V - pts[i].V) * (p - pts[i].T) / (pts[i + 1].T - pts[i].T);
        return pts.Count > 0 ? pts[pts.Count - 1].V : p;
    }
}

/// <summary>Formulas such as "1+#ppt_h/2" or "#ppt_w*sin(2.5*pi*$)".</summary>
static class Expr
{
    public static double Eval(string s, double x, double y, double w, double h, double t)
    {
        int i = 0;
        void Sp() { while (i < s.Length && s[i] == ' ') i++; }
        double Sum() { double v = Mul(); for (; ; ) { Sp(); if (i < s.Length && s[i] == '+') { i++; v += Mul(); } else if (i < s.Length && s[i] == '-') { i++; v -= Mul(); } else return v; } }
        double Mul() { double v = Pow(); for (; ; ) { Sp(); if (i < s.Length && s[i] == '*') { i++; v *= Pow(); } else if (i < s.Length && s[i] == '/') { i++; double d = Pow(); v = d == 0 ? 0 : v / d; } else if (i < s.Length && s[i] == '%') { i++; double d = Pow(); v = d == 0 ? 0 : v % d; } else return v; } }
        double Pow() { double v = Un(); Sp(); if (i < s.Length && s[i] == '^') { i++; v = Math.Pow(v, Pow()); } return v; }
        double Un()
        {
            Sp();
            if (i >= s.Length) return 0;
            if (s[i] == '-') { i++; return -Un(); }
            if (s[i] == '+') { i++; return Un(); }
            if (s[i] == '(') { i++; double v = Sum(); Sp(); if (i < s.Length && s[i] == ')') i++; return v; }
            if (s[i] == '$') { i++; return t; }
            int st = i;
            if (char.IsDigit(s[i]) || s[i] == '.')
            {
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] is 'e' or 'E' && i + 1 < s.Length && (char.IsDigit(s[i + 1]) || s[i + 1] is '-' or '+') || s[i] is '-' or '+' && i > st && s[i - 1] is 'e' or 'E' && i > st)) i++;
                return double.TryParse(s.Substring(st, i - st), NumberStyles.Float, X.Inv, out var n) ? n : 0;
            }
            if (s[i] == '#') i++;
            while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
            if (i == st) { i++; return 0; }
            var id = s.Substring(st, i - st).TrimStart('#');
            Sp();
            if (i < s.Length && s[i] == '(')
            {
                i++;
                double a = Sum(), b = 0;
                Sp();
                if (i < s.Length && s[i] == ',') { i++; b = Sum(); Sp(); }
                if (i < s.Length && s[i] == ')') i++;
                return id switch { "sin" => Math.Sin(a), "cos" => Math.Cos(a), "tan" => Math.Tan(a), "abs" => Math.Abs(a), "sqrt" => Math.Sqrt(Math.Max(0, a)), "exp" => Math.Exp(a), "ln" => Math.Log(Math.Max(1e-9, a)), "min" => Math.Min(a, b), "max" => Math.Max(a, b), "floor" => Math.Floor(a), "ceil" => Math.Ceiling(a), "rand" => a / 2, _ => 0 };
            }
            return id switch { "ppt_x" => x, "ppt_y" => y, "ppt_w" => w, "ppt_h" => h, "pi" => Math.PI, "e" => Math.E, _ => 0 };
        }
        return Sum();
    }
}

/// <summary>Motion path strings (relative to the slide size).</summary>
static class MotionPath
{
    static readonly Dictionary<string, List<Point>> cache = new();

    public static List<Point> Points(string path)
    {
        path ??= "M 0 0";
        if (cache.TryGetValue(path, out var hit)) return hit;
        var pts = new List<Point>();
        var tok = System.Text.RegularExpressions.Regex.Matches(path, @"[A-Za-z]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value).ToList();
        int i = 0;
        char cmd = 'M';
        Point cur = default, start = default;
        double Nx() => i < tok.Count && double.TryParse(tok[i], NumberStyles.Float, X.Inv, out var v) ? Inc(v) : Inc(0);
        double Inc(double v) { i++; return v; }
        while (i < tok.Count)
        {
            if (char.IsLetter(tok[i][0])) cmd = tok[i++][0];
            bool rel = char.IsLower(cmd);
            Point P() { var p = new Point(Nx(), Nx()); return rel ? new Point(p.X + cur.X, p.Y + cur.Y) : p; }
            switch (char.ToUpperInvariant(cmd))
            {
                case 'M': cur = start = P(); pts.Add(cur); cmd = rel ? 'l' : 'L'; break;
                case 'L': cur = P(); pts.Add(cur); break;
                case 'C':
                    {
                        Point a = P(), b = P(), c = P(), s = cur;
                        for (int k = 1; k <= 20; k++) { double t = k / 20.0, u = 1 - t; pts.Add(new Point(u * u * u * s.X + 3 * u * u * t * a.X + 3 * u * t * t * b.X + t * t * t * c.X, u * u * u * s.Y + 3 * u * u * t * a.Y + 3 * u * t * t * b.Y + t * t * t * c.Y)); }
                        cur = c;
                        break;
                    }
                case 'Z': pts.Add(start); cur = start; i = Math.Max(i, i); if (i < tok.Count && !char.IsLetter(tok[i][0])) i = tok.Count; break;
                default: i = tok.Count; break;
            }
        }
        if (pts.Count == 0) pts.Add(default);
        if (cache.Count > 200) cache.Clear();
        return cache[path] = pts;
    }

    public static Point At(string path, double p)
    {
        var l = Points(path);
        double total = 0;
        for (int i = 1; i < l.Count; i++) total += (l[i] - l[i - 1]).Length;
        double want = total * ColorMath.Clamp(p);
        for (int i = 1; i < l.Count; i++)
        {
            double d = (l[i] - l[i - 1]).Length;
            if (want <= d && d > 0) return l[i - 1] + (l[i] - l[i - 1]) * (want / d);
            want -= d;
        }
        return l[l.Count - 1];
    }

    public static string From(IList<Point> slidePoints, Point origin, Size slide, bool curve = false)
    {
        string F(Point p) => X.S(Math.Round((p.X - origin.X) / slide.Width, 5)) + " " + X.S(Math.Round((p.Y - origin.Y) / slide.Height, 5));
        _ = curve;
        return "M " + F(slidePoints[0]) + string.Concat(slidePoints.Skip(1).Select(p => " L " + F(p))) + " E";
    }
}
