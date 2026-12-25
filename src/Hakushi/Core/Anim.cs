namespace Hakushi;

enum Trigger { Click, With, After }

/// <summary>One entry of the animation pane.</summary>
sealed class Effect
{
    /// <summary>The p:par that holds the behaviours.</summary>
    public XElement Par;
    public Trigger Trigger;
    /// <summary>Shape whose click starts the effect, or 0 for the main sequence.</summary>
    public int TriggerShape;

    public XElement Ctn => Par.Element(N.P + "cTn");
    public string Class => Ctn.Str("presetClass") ?? "entr";
    public int Preset => Ctn.Int("presetID");
    public int Sub => Ctn.Int("presetSubtype");
    XElement Tgt => Par.Descendants(N.P + "spTgt").FirstOrDefault();
    public int Shape => Tgt.Int("spid");
    public int Para => Tgt.At(N.P + "txEl", N.P + "pRg") is XElement r ? r.Int("st") : -1;
    public bool Background => Tgt.El(N.P + "bg") != null;

    public double Delay
    {
        get => Ctn.At(N.P + "stCondLst", N.P + "cond") is XElement c && c.Str("delay") != "indefinite" ? c.Num("delay") / 1000 : 0;
        set
        {
            var l = Ctn.Element(N.P + "stCondLst");
            if (l == null) Ctn.AddFirst(l = new XElement(N.P + "stCondLst"));
            l.ReplaceNodes(new XElement(N.P + "cond", new XAttribute("delay", (long)(value * 1000))));
        }
    }

    public static double Dur(XElement ctn) => ctn.Str("dur") == "indefinite" ? 0 : ctn.Num("dur", 1) / 1000;
    static double DelayOf(XElement ctn) => ctn.At(N.P + "stCondLst", N.P + "cond").Num("delay") / 1000;
    public IEnumerable<XElement> Behaviors => Ctn.Element(N.P + "childTnLst")?.Elements() ?? Enumerable.Empty<XElement>();
    public static XElement BCtn(XElement b) => b.Element(N.P + "cBhvr").El(N.P + "cTn") ?? b.Descendants(N.P + "cTn").FirstOrDefault();

    /// <summary>Length of one pass in seconds.</summary>
    public double Duration
    {
        get => Behaviors.Select(b => BCtn(b)).Where(c => c != null).Select(c => DelayOf(c) + Dur(c) * (c.Bool("autoRev") ? 2 : 1)).DefaultIfEmpty(0).Max();
        set
        {
            double old = Duration;
            if (old <= .002 || value <= 0) return;
            foreach (var c in Behaviors.Select(BCtn).Where(c => c != null))
            {
                if (c.Str("dur") != "indefinite" && Dur(c) > .0015) c.Set("dur", (long)Math.Max(1, Math.Round(c.Num("dur") * value / old)));
                var d = c.At(N.P + "stCondLst", N.P + "cond");
                if (d != null && d.Num("delay") > 0) d.Set("delay", (long)Math.Max(0, Math.Min(value * 1000 - 1, Math.Round(d.Num("delay") * value / old))));
            }
        }
    }

    public double Repeat
    {
        get => Ctn.Str("repeatCount") is string s ? s == "indefinite" ? 1000 : Ctn.Num("repeatCount") / 1000 : 1;
        set => Ctn.Set("repeatCount", value >= 1000 ? "indefinite" : value <= 1 ? null : X.S((long)(value * 1000)));
    }

    public bool AutoReverse { get => Ctn.Bool("autoRev"); set => Ctn.Set("autoRev", value ? "1" : null); }
    public bool Rewind { get => Ctn.Str("fill") == "remove"; set => Ctn.Set("fill", value ? "remove" : "hold"); }
    public double Total => Duration * (AutoReverse ? 2 : 1) * Math.Min(Repeat, 100) + Spread;

    static readonly string[] CtnOrder = { "stCondLst", "endCondLst", "endSync", "iterate", "childTnLst", "subTnLst" };

    /// <summary>Share of one pass spent speeding up at the start and slowing down at the end (0..1).</summary>
    public double Accel { get => Ctn.Num("accel") / 1e5; set => Ctn.Set("accel", value <= 0 ? null : X.S((long)Math.Round(Math.Min(1, value) * 1e5))); }
    public double Decel { get => Ctn.Num("decel") / 1e5; set => Ctn.Set("decel", value <= 0 ? null : X.S((long)Math.Round(Math.Min(1, value) * 1e5))); }

    /// <summary>Text is animated all at once ("el"), by word ("wd") or by letter ("lt").</summary>
    public string Iterate
    {
        get => Ctn.Element(N.P + "iterate").Str("type") ?? "el";
        set
        {
            double d = IterDelay;
            Ctn.Element(N.P + "iterate")?.Remove();
            if (value is "wd" or "lt") X.InsertOrdered(Ctn, new XElement(N.P + "iterate", new XAttribute("type", value), new XElement(N.P + "tmPct", new XAttribute("val", (long)Math.Round(d * 1e5)))), CtnOrder);
        }
    }

    /// <summary>Delay between two letters or words, as a share of the effect's length.</summary>
    public double IterDelay
    {
        get => Ctn.At(N.P + "iterate", N.P + "tmPct") is XElement p ? p.Num("val") / 1e5 : .1;
        set => Ctn.At(N.P + "iterate", N.P + "tmPct")?.Set("val", (long)Math.Round(Math.Max(0, Math.Min(1, value)) * 1e5));
    }

    /// <summary>Number of letters or words the effect walks through; set when read from a slide.</summary>
    public int Units = 1;
    public double Spread => Iterate == "el" || Units <= 1 ? 0 : Duration * IterDelay * (Units - 1);

    XElement SubList(bool make)
    {
        var s = Ctn.Element(N.P + "subTnLst");
        if (s == null && make) { s = new XElement(N.P + "subTnLst"); X.InsertOrdered(Ctn, s, CtnOrder); }
        return s;
    }
    void DropEmptySub() { if (SubList(false) is XElement s && !s.HasElements) s.Remove(); }

    /// <summary>Relationship id of the sound played when the effect starts (kept in p:subTnLst, as PowerPoint does).</summary>
    public string Sound
    {
        get => SubList(false)?.Elements(N.P + "audio").Descendants(N.P + "sndTgt").FirstOrDefault().Str(N.R + "embed");
        set
        {
            SubList(false)?.Elements(N.P + "audio").Remove();
            if (value != null) SubList(true).Add(Shp.Frag($"<p:audio><p:cMediaNode><p:cTn display=\"0\" masterRel=\"sameClick\"><p:stCondLst><p:cond evt=\"begin\" delay=\"0\"><p:tn val=\"0\"/></p:cond></p:stCondLst><p:endCondLst><p:cond evt=\"onStopAudio\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:endCondLst></p:cTn><p:tgtEl><p:sndTgt r:embed=\"{value}\" name=\"sound.wav\"/></p:tgtEl></p:cMediaNode></p:audio>"));
            DropEmptySub();
        }
    }

    /// <summary>Behaviours run after the effect (dim or hide), marked afterEffect in p:subTnLst.</summary>
    public IEnumerable<XElement> AfterBehaviors => SubList(false)?.Elements().Where(b => BCtn(b).Bool("afterEffect")) ?? Enumerable.Empty<XElement>();
    /// <summary>True when the after-effect waits for the next click.</summary>
    public static bool OnNextClick(XElement b) => BCtn(b).Str("masterRel") == "nextClick";

    /// <summary>"none", "hide" (right away), "hideNext" (on the next click) or a dim colour RRGGBB (on the next click).</summary>
    public string AfterKind
    {
        get
        {
            var b = AfterBehaviors.FirstOrDefault();
            if (b == null) return "none";
            if (b.Name.LocalName == "animClr") return b.Element(N.P + "to")?.Descendants(N.A + "srgbClr").FirstOrDefault().Str("val") ?? "7F7F7F";
            return OnNextClick(b) ? "hideNext" : "hide";
        }
        set
        {
            AfterBehaviors.ToList().ForEach(b => b.Remove());
            if (value is not (null or "none"))
            {
                string tgt = Tgt == null ? "" : new XElement(N.P + "tgtEl", new XElement(Tgt)).ToString(SaveOptions.DisableFormatting);
                string next = "display=\"0\" masterRel=\"nextClick\" afterEffect=\"1\"";
                SubList(true).Add(Shp.Frag(value switch
                {
                    "hide" => $"<p:set><p:cBhvr override=\"childStyle\"><p:cTn dur=\"1\" fill=\"hold\" display=\"0\" masterRel=\"sameClick\" afterEffect=\"1\"><p:stCondLst><p:cond evt=\"end\" delay=\"0\"><p:tn val=\"0\"/></p:cond></p:stCondLst></p:cTn>{tgt}<p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"hidden\"/></p:to></p:set>",
                    "hideNext" => $"<p:set><p:cBhvr override=\"childStyle\"><p:cTn dur=\"1\" fill=\"hold\" {next}/>{tgt}<p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"hidden\"/></p:to></p:set>",
                    _ => $"<p:animClr clrSpc=\"rgb\" dir=\"cw\"><p:cBhvr override=\"childStyle\"><p:cTn dur=\"1\" fill=\"hold\" {next}/>{tgt}<p:attrNameLst><p:attrName>ppt_c</p:attrName></p:attrNameLst></p:cBhvr><p:to><a:srgbClr val=\"{value}\"/></p:to></p:animClr>",
                }));
            }
            DropEmptySub();
        }
    }

    /// <summary>Copies the timing extras (easing, text order, sound, after-effect) to another effect.</summary>
    public void CopyExtrasTo(Effect n)
    {
        n.Accel = Accel; n.Decel = Decel; n.Units = Units;
        if (Iterate != "el") { n.Iterate = Iterate; n.IterDelay = IterDelay; }
        n.Sound = Sound;
        n.AfterKind = AfterKind;
    }
    public AnimDef Def => Anims.Find(Class, Preset);
    public string Label => Def?.Label ?? Class switch { "entr" => "開始", "exit" => "終了", "emph" => "強調", "path" => "軌跡", "mediacall" => "メディア", _ => "アニメーション" };
}

sealed class AnimDef
{
    public string Class, Label;
    public int Id, DefaultSub;
    public double Dur = .5;
    public (int Sub, string Label)[] Dirs = Array.Empty<(int, string)>();
    /// <summary>Builds the behaviours from subtype, duration in ms and the target element.</summary>
    public Func<int, int, string, string> Xml;
}

/// <summary>Reads, creates and writes p:timing.</summary>
static class Anims
{
    public static readonly List<AnimDef> All = new();
    public static AnimDef Find(string cls, int id) => All.FirstOrDefault(a => a.Class == cls && a.Id == id);

    static string Names(string n) => "<p:attrNameLst>" + string.Concat(n.Split(',').Select(x => $"<p:attrName>{x}</p:attrName>")) + "</p:attrNameLst>";
    static string Cond(int d) => $"<p:stCondLst><p:cond delay=\"{d}\"/></p:stCondLst>";
    static string Set(string attr, string val, string tgt, int delay = 0) => $"<p:set><p:cBhvr><p:cTn id=\"0\" dur=\"1\" fill=\"hold\">{Cond(delay)}</p:cTn>{tgt}{Names(attr)}</p:cBhvr><p:to><p:strVal val=\"{val}\"/></p:to></p:set>";
    static string Filter(bool @in, string f, int dur, string tgt) => $"<p:animEffect transition=\"{(@in ? "in" : "out")}\" filter=\"{f}\"><p:cBhvr><p:cTn id=\"0\" dur=\"{dur}\"/>{tgt}</p:cBhvr></p:animEffect>";
    static string Anim(string attr, int dur, string tgt, string vals, int delay = 0, string extra = "")
        => $"<p:anim calcmode=\"lin\" valueType=\"num\"><p:cBhvr><p:cTn id=\"0\" dur=\"{dur}\" fill=\"hold\"{extra}>{(delay > 0 ? Cond(delay) : "")}</p:cTn>{tgt}{Names(attr)}</p:cBhvr><p:tavLst>" + string.Concat(vals.Split('|').Select((v, i, n) =>
        {
            var q = v.Split('@');
            var f = q[0].Split('~');
            int tm = q.Length > 1 ? int.Parse(q[1], X.Inv) * 1000 : i * 100000 / Math.Max(1, n - 1);
            return $"<p:tav tm=\"{tm}\"{(f.Length > 1 ? $" fmla=\"{f[1]}\"" : "")}><p:val>" + (double.TryParse(f[0], NumberStyles.Float, X.Inv, out _) ? $"<p:fltVal val=\"{f[0]}\"/>" : $"<p:strVal val=\"{f[0]}\"/>") + "</p:val></p:tav>";
        })) + "</p:tavLst></p:anim>";

    static IEnumerable<string> Select(this string[] s, Func<string, int, int, string> f) { for (int i = 0; i < s.Length; i++) yield return f(s[i], i, s.Length); }

    static string Scale(int dur, string tgt, int by, bool rev = false) => $"<p:animScale><p:cBhvr><p:cTn id=\"0\" dur=\"{dur}\" fill=\"hold\"{(rev ? " autoRev=\"1\"" : "")}/>{tgt}</p:cBhvr><p:by x=\"{by}\" y=\"{by}\"/></p:animScale>";
    static string Rot(int dur, string tgt, int by, int delay = 0, bool rev = false) => $"<p:animRot by=\"{by}\"><p:cBhvr><p:cTn id=\"0\" dur=\"{dur}\" fill=\"hold\"{(rev ? " autoRev=\"1\"" : "")}>{(delay > 0 ? Cond(delay) : "")}</p:cTn>{tgt}{Names("r")}</p:cBhvr></p:animRot>";
    static string Clr(string attr, int dur, string tgt, string clr, bool rev = false) => $"<p:animClr clrSpc=\"rgb\" dir=\"cw\"><p:cBhvr><p:cTn id=\"0\" dur=\"{dur}\" fill=\"hold\"{(rev ? " autoRev=\"1\"" : "")}/>{tgt}{Names(attr)}</p:cBhvr><p:to>{clr}</p:to></p:animClr>";
    static string Motion(int dur, string tgt, string path, bool ease = true) => $"<p:animMotion origin=\"layout\" path=\"{path}\" pathEditMode=\"relative\" rAng=\"0\" ptsTypes=\"\"><p:cBhvr><p:cTn id=\"0\" dur=\"{dur}\" fill=\"hold\"{(ease ? " accel=\"50000\" decel=\"50000\"" : "")}/>{tgt}{Names("ppt_x,ppt_y")}</p:cBhvr></p:animMotion>";

    static readonly (int, string)[] Eight = { (4, "下から"), (12, "左下から"), (8, "左から"), (9, "左上から"), (1, "上から"), (3, "右上から"), (2, "右から"), (6, "右下から") };
    static readonly (int, string)[] Four = { (4, "下から"), (8, "左から"), (2, "右から"), (1, "上から") };
    static readonly (int, string)[] HorVer = { (10, "横"), (5, "縦") };
    static readonly (int, string)[] InOut = { (16, "イン"), (32, "アウト") };
    static string Side(int s) => s switch { 8 => "left", 2 => "right", 1 => "up", _ => "down" };
    static string X0(int s) => (s & 8) != 0 ? "0-#ppt_w/2" : (s & 2) != 0 ? "1+#ppt_w/2" : "#ppt_x";
    static string Y0(int s) => (s & 1) != 0 ? "0-#ppt_h/2" : (s & 4) != 0 ? "1+#ppt_h/2" : "#ppt_y";

    /// <summary>Registers an entrance and the matching exit effect.</summary>
    static void Both(int id, string label, int sub, (int, string)[] dirs, double dur, Func<bool, int, int, string, string> f)
    {
        All.Add(new AnimDef { Class = "entr", Id = id, Label = label, DefaultSub = sub, Dirs = dirs ?? Array.Empty<(int, string)>(), Dur = dur, Xml = (s, d, t) => Set("style.visibility", "visible", t) + f(true, s, d, t) });
        All.Add(new AnimDef { Class = "exit", Id = id, Label = label, DefaultSub = sub, Dirs = dirs ?? Array.Empty<(int, string)>(), Dur = dur, Xml = (s, d, t) => f(false, s, d, t) + Set("style.visibility", "hidden", t, Math.Max(0, d - 1)) });
    }

    static string A(bool i, string attr, int d, string t, string vals) => Anim(attr, d, t, i ? vals : string.Join("|", vals.Split('|').Reverse()));
    static void F(int id, string label, int sub, (int, string)[] dirs, Func<int, string> filter, double dur = .5) => Both(id, label, sub, dirs, dur, (i, s, d, t) => Filter(i, filter(s), d, t));
    static void Emph(int id, string label, double dur, Func<int, int, string, string> f, int sub = 0, (int, string)[] dirs = null) => All.Add(new AnimDef { Class = "emph", Id = id, Label = label, Dur = dur, DefaultSub = sub, Dirs = dirs ?? Array.Empty<(int, string)>(), Xml = f });
    static void Path(int id, string label, string path) => All.Add(new AnimDef { Class = "path", Id = id, Label = label, Dur = 2, Xml = (s, d, t) => Motion(d, t, path) });

    static Anims()
    {
        Both(1, "アピール", 0, null, 0, (i, s, d, t) => "");
        F(10, "フェード", 0, null, _ => "fade");
        Both(2, "スライドイン", 4, Eight, .5, (i, s, d, t) => A(i, "ppt_x", d, t, X0(s) + "|#ppt_x") + A(i, "ppt_y", d, t, Y0(s) + "|#ppt_y"));
        Both(42, "フロートイン (上へ)", 0, null, 1, (i, s, d, t) => Filter(i, "fade", d, t) + A(i, "ppt_x", d, t, "#ppt_x|#ppt_x") + A(i, "ppt_y", d, t, "#ppt_y+.1|#ppt_y"));
        Both(47, "フロートイン (下へ)", 0, null, 1, (i, s, d, t) => Filter(i, "fade", d, t) + A(i, "ppt_x", d, t, "#ppt_x|#ppt_x") + A(i, "ppt_y", d, t, "#ppt_y-.1|#ppt_y"));
        F(16, "スプリット", 21, new[] { (21, "中央から (縦)"), (37, "中央へ (縦)"), (26, "中央へ (横)"), (42, "中央から (横)") }, s => "barn(" + (s switch { 21 => "inVertical", 37 => "outVertical", 26 => "inHorizontal", _ => "outHorizontal" }) + ")");
        F(22, "ワイプ", 4, Four, s => "wipe(" + Side(s) + ")");
        F(6, "図形 (円)", 16, InOut, s => s == 32 ? "circle(out)" : "circle(in)", 2);
        F(8, "図形 (ひし形)", 16, InOut, s => s == 32 ? "diamond(out)" : "diamond(in)", 2);
        F(4, "図形 (ボックス)", 16, InOut, s => s == 32 ? "box(out)" : "box(in)", .5);
        F(13, "図形 (プラス)", 16, InOut, s => s == 32 ? "plus(out)" : "plus(in)", 2);
        F(21, "ホイール", 1, new[] { (1, "1 スポーク"), (2, "2 スポーク"), (3, "3 スポーク"), (4, "4 スポーク"), (8, "8 スポーク") }, s => $"wheel({Math.Max(1, s)})", 2);
        F(14, "ランダムストライプ", 10, HorVer, s => s == 5 ? "randombar(vertical)" : "randombar(horizontal)");
        Both(31, "グローとターン", 0, null, 1, (i, s, d, t) => A(i, "ppt_w", d, t, "0|#ppt_w") + A(i, "ppt_h", d, t, "0|#ppt_h") + A(i, "style.rotation", d, t, "90|0") + Filter(i, "fade", d, t));
        Both(53, "ズーム", 16, InOut, .5, (i, s, d, t) => (s == 32 ? A(i, "ppt_w", d, t, "4*#ppt_w|#ppt_w") + A(i, "ppt_h", d, t, "4*#ppt_h|#ppt_h") : A(i, "ppt_w", d, t, "0|#ppt_w") + A(i, "ppt_h", d, t, "0|#ppt_h")) + Filter(i, "fade", d, t));
        Both(45, "ターン", 0, null, 2, (i, s, d, t) => Filter(i, "fade", d, t) + (i ? Anim("ppt_w", d, t, "0~#ppt_w*sin(2.5*pi*$)|1") : Anim("ppt_w", d, t, "0~#ppt_w*cos(2.5*pi*$)|1")) + A(i, "ppt_h", d, t, "#ppt_h|#ppt_h"));
        Both(26, "バウンド", 0, null, 2, (i, s, d, t) => i
            ? Filter(true, "wipe(down)", d * 29 / 100, t) + Anim("ppt_x", d * 91 / 100, t, "#ppt_x-0.25|#ppt_x") + Anim("ppt_y", d, t, "#ppt_y-.33|#ppt_y-.1@15|#ppt_y@33|#ppt_y-.11@50|#ppt_y@66|#ppt_y-.037@75|#ppt_y@83|#ppt_y-.012@90|#ppt_y@100")
            : Filter(false, "fade", d, t) + Anim("ppt_x", d, t, "#ppt_x|#ppt_x+0.25") + Anim("ppt_y", d, t, "#ppt_y|#ppt_y-.11@20|#ppt_y@40|#ppt_y-.2@65|#ppt_y+.4@100"));
        F(3, "ブラインド", 10, HorVer, s => s == 5 ? "blinds(vertical)" : "blinds(horizontal)");
        F(5, "チェッカーボード", 10, HorVer, s => s == 5 ? "checkerboard(down)" : "checkerboard(across)");
        F(9, "ディゾルブ", 0, null, _ => "dissolve");
        F(18, "ストリップ", 12, new[] { (12, "左下へ"), (6, "右下へ"), (9, "左上へ"), (3, "右上へ") }, s => "strips(" + (s switch { 6 => "downRight", 9 => "upLeft", 3 => "upRight", _ => "downLeft" }) + ")");
        F(20, "くさび形", 0, null, _ => "wedge", 2);
        Both(12, "ピークイン", 4, Four, .5, (i, s, d, t) => (s is 4 or 1 ? A(i, "ppt_y", d, t, (s == 4 ? "#ppt_y+#ppt_h*1.125000" : "#ppt_y-#ppt_h*1.125000") + "|#ppt_y") : A(i, "ppt_x", d, t, (s == 8 ? "#ppt_x-#ppt_w*1.125000" : "#ppt_x+#ppt_w*1.125000") + "|#ppt_x")) + Filter(i, "wipe(" + (s switch { 4 => "up", 1 => "down", 8 => "right", _ => "left" }) + ")", d, t));
        Both(55, "エキスパンド", 0, null, 1, (i, s, d, t) => A(i, "ppt_w", d, t, "#ppt_w*0.70|#ppt_w") + A(i, "ppt_h", d, t, "#ppt_h|#ppt_h") + Filter(i, "fade", d, t));
        Both(17, "ストレッチ", 10, new[] { (10, "横方向"), (4, "下から"), (8, "左から"), (2, "右から"), (1, "上から") }, .5, (i, s, d, t) => s == 10 ? A(i, "ppt_w", d, t, "0|#ppt_w") + A(i, "ppt_h", d, t, "#ppt_h|#ppt_h")
            : s is 4 or 1 ? A(i, "ppt_y", d, t, (s == 4 ? "#ppt_y+#ppt_h/2" : "#ppt_y-#ppt_h/2") + "|#ppt_y") + A(i, "ppt_h", d, t, "0|#ppt_h") : A(i, "ppt_x", d, t, (s == 8 ? "#ppt_x-#ppt_w/2" : "#ppt_x+#ppt_w/2") + "|#ppt_x") + A(i, "ppt_w", d, t, "0|#ppt_w"));
        Both(49, "スピナー", 0, null, .5, (i, s, d, t) => A(i, "ppt_w", d, t, "0|#ppt_w") + A(i, "ppt_h", d, t, "0|#ppt_h") + A(i, "style.rotation", d, t, "360|0") + Filter(i, "fade", d, t));
        Both(37, "ライズアップ", 0, null, 1, (i, s, d, t) => Filter(i, "fade", d, t) + (i ? Anim("ppt_y", d * 9 / 10, t, "#ppt_y+1|#ppt_y-.03") + Anim("ppt_y", d / 10, t, "#ppt_y-.03|#ppt_y", d * 9 / 10) : Anim("ppt_y", d, t, "#ppt_y|#ppt_y+1")));
        Both(28, "クレジットタイトル", 0, null, 15, (i, s, d, t) => i ? Anim("ppt_y", d, t, "#ppt_y+1|#ppt_y-1") : Anim("ppt_y", d, t, "#ppt_y|#ppt_y-1"));

        Emph(26, "パルス", .5, (s, d, t) => Filter(false, "fade", d, t).Replace("dur=\"" + d + "\"/>", $"dur=\"{d}\" tmFilter=\"0, 0; .2, .5; .8, .5; 1, 0\"/>") + Scale(d / 2, t, 105000, true));
        Emph(32, "シーソー", 1, (s, d, t) => Rot(d / 10, t, 120000) + Rot(d / 5, t, -240000, d / 5) + Rot(d / 5, t, 240000, d * 2 / 5) + Rot(d / 5, t, -240000, d * 3 / 5) + Rot(d / 5, t, 120000, d * 4 / 5));
        Emph(8, "スピン", 2, (s, d, t) => Rot(d, t, s switch { 1 => 5400000, 2 => 10800000, 3 => 43200000, 4 => -21600000, _ => 21600000 }), 0, new[] { (0, "360° 時計回り"), (1, "90° 時計回り"), (2, "180° 時計回り"), (3, "720° 時計回り"), (4, "360° 反時計回り") });
        Emph(6, "拡大/収縮", 2, (s, d, t) => Scale(d, t, s switch { 1 => 25000, 2 => 50000, 3 => 200000, 4 => 400000, _ => 150000 }), 0, new[] { (0, "大 (150%)"), (3, "特大 (200%)"), (4, "最大 (400%)"), (2, "小 (50%)"), (1, "最小 (25%)") });
        Emph(9, "透過性", .5, (s, d, t) => Set("style.opacity", s switch { 1 => "0.25", 2 => "0.75", _ => "0.5" }, t) + $"<p:animEffect filter=\"image\" prLst=\"opacity: {(s switch { 1 => "0.25", 2 => "0.75", _ => "0.5" })}\"><p:cBhvr rctx=\"IE\"><p:cTn id=\"0\" dur=\"{d}\"/>{t}</p:cBhvr></p:animEffect>", 0, new[] { (2, "25%"), (0, "50%"), (1, "75%") });
        Emph(1, "塗りつぶしの色", 2, (s, d, t) => Clr("fillcolor", d, t, Accent(s)) + Set("fill.type", "solid", t) + Set("fill.on", "true", t), 2, Accents);
        Emph(3, "フォントの色", 2, (s, d, t) => Clr("style.color", d, t, Accent(s)), 2, Accents);
        Emph(7, "線の色", 2, (s, d, t) => Clr("stroke.color", d, t, Accent(s)) + Set("stroke.on", "true", t), 2, Accents);
        Emph(27, "カラー パルス", .5, (s, d, t) => Clr("fillcolor", d / 2, t, Accent(s), true), 2, Accents);
        Emph(35, "点滅", 1, (s, d, t) => Anim("style.visibility", d, t, "hidden|visible@50").Replace("calcmode=\"lin\" valueType=\"num\"", "calcmode=\"discrete\" valueType=\"str\"").Replace(" fill=\"hold\"", ""));

        Path(42, "直線 (下)", "M 0 0 L 0 0.25 E"); Path(35, "直線 (左)", "M 0 0 L -0.25 0 E"); Path(63, "直線 (右)", "M 0 0 L 0.25 0 E"); Path(64, "直線 (上)", "M 0 0 L 0 -0.25 E");
        Path(37, "アーク (下)", "M 0 0 C 0 0.069 0.056 0.125 0.125 0.125 C 0.194 0.125 0.25 0.069 0.25 0 E"); Path(44, "アーク (上)", "M 0 0 C 0 -0.069 0.056 -0.125 0.125 -0.125 C 0.194 -0.125 0.25 -0.069 0.25 0 E");
        Path(50, "ターン", "M 0 0 L 0.125 0 C 0.181 0 0.25 0.069 0.25 0.125 L 0.25 0.25 E");
        Path(1, "図形 (円)", "M 0 0 C 0.069 0 0.125 0.056 0.125 0.125 C 0.125 0.194 0.069 0.25 0 0.25 C -0.069 0.25 -0.125 0.194 -0.125 0.125 C -0.125 0.056 -0.069 0 0 0 Z"); Path(3, "図形 (ひし形)", "M 0 0 L 0.125 0.125 L 0 0.25 L -0.125 0.125 L 0 0 Z"); Path(7, "図形 (四角形)", "M 0 0 L 0.25 0 L 0.25 0.25 L 0 0.25 L 0 0 Z"); Path(5, "星", "M 0 0 L 0.028 0.087 L 0.119 0.087 L 0.046 0.141 L 0.074 0.228 L 0 0.174 L -0.074 0.228 L -0.046 0.141 L -0.119 0.087 L -0.028 0.087 Z");
        Path(26, "8 の字", "M 0 0 C 0.05 0.06 0.1 0.12 0 0.16 C -0.1 0.12 -0.05 0.06 0 0 C 0.05 -0.06 0.1 -0.12 0 -0.16 C -0.1 -0.12 -0.05 -0.06 0 0 Z");
        All.Add(new AnimDef { Class = "path", Id = 0, Label = "ユーザー設定パス", Dur = 2, Xml = (s, d, t) => Motion(d, t, "M 0 0 L 0.2 0.2 E") });

        static string Cmd(string c, int d, string t) => $"<p:cmd type=\"call\" cmd=\"{c}\"><p:cBhvr><p:cTn id=\"0\" dur=\"{d}\" fill=\"hold\"/>{t}</p:cBhvr></p:cmd>";
        All.Add(new AnimDef { Class = "mediacall", Id = 1, Label = "再生", Dur = 0, Xml = (s, d, t) => Cmd("playFrom(0.0)", Math.Max(1, d), t) });
        All.Add(new AnimDef { Class = "mediacall", Id = 2, Label = "一時停止", Dur = 0, Xml = (s, d, t) => Cmd("togglePause", 1, t) });
        All.Add(new AnimDef { Class = "mediacall", Id = 3, Label = "停止", Dur = 0, Xml = (s, d, t) => Cmd("stop", 1, t) });
    }

    static readonly (int, string)[] Accents = { (1, "アクセント 1"), (2, "アクセント 2"), (3, "アクセント 3"), (4, "アクセント 4"), (5, "アクセント 5"), (6, "アクセント 6") };
    static string Accent(int s) => $"<a:schemeClr val=\"accent{Math.Max(1, Math.Min(6, s == 0 ? 2 : s))}\"/>";

    // ---- creating ------------------------------------------------------------------

    static string Target(int shape, int para, bool bg) => $"<p:tgtEl><p:spTgt spid=\"{shape}\"" + (para >= 0 ? $"><p:txEl><p:pRg st=\"{para}\" end=\"{para}\"/></p:txEl></p:spTgt>" : bg ? "><p:bg/></p:spTgt>" : "/>") + "</p:tgtEl>";

    public static Effect Create(AnimDef def, int shape, int para = -1, Trigger trig = Trigger.Click, int sub = -1, double dur = -1, bool bg = false)
    {
        if (sub < 0) sub = def.DefaultSub;
        if (dur <= 0) dur = def.Dur;
        var par = Shp.Frag($"<p:par><p:cTn id=\"0\" presetID=\"{def.Id}\" presetClass=\"{def.Class}\" presetSubtype=\"{sub}\" fill=\"hold\" grpId=\"0\" nodeType=\"clickEffect\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>{def.Xml(sub, (int)(dur * 1000), Target(shape, para, bg))}</p:childTnLst></p:cTn></p:par>");
        if (def.Class == "mediacall") par.Element(N.P + "cTn").Set("grpId", null);
        return new Effect { Par = par, Trigger = trig };
    }

    /// <summary>Replaces the kind or direction of an effect but keeps its timing.</summary>
    public static Effect Change(Effect e, AnimDef def, int sub)
    {
        var n = Create(def, e.Shape, e.Para, e.Trigger, sub, def == e.Def ? e.Duration : -1, e.Background);
        n.Delay = e.Delay; n.Repeat = e.Repeat; n.AutoReverse = e.AutoReverse; n.TriggerShape = e.TriggerShape;
        e.CopyExtrasTo(n);
        return n;
    }

    /// <summary>Letters (or words) in the effect's target, for by-letter and by-word text.</summary>
    static int UnitsOf(XElement root, Effect e)
    {
        var sp = root.Descendants(N.P + "sp").FirstOrDefault(s => Shp.Id(s) == e.Shape);
        var body = sp == null ? null : Shp.TxBody(sp);
        if (body == null) return 1;
        var paras = body.Elements(N.A + "p").ToList();
        var text = string.Join(" ", (e.Para >= 0 && e.Para < paras.Count ? new List<XElement> { paras[e.Para] } : paras).Select(Txt.ParaText));
        int n = e.Iterate == "wd" ? text.Split(new[] { ' ', '\t', '　', '、', '。' }, StringSplitOptions.RemoveEmptyEntries).Length : text.Count(c => !char.IsWhiteSpace(c));
        return Math.Max(1, n);
    }

    public static string PathOf(Effect e) => e.Par.Descendants(N.P + "animMotion").FirstOrDefault().Str("path");
    public static void SetPath(Effect e, string path) => e.Par.Descendants(N.P + "animMotion").FirstOrDefault()?.Set("path", path);

    // ---- reading -------------------------------------------------------------------------

    static bool IsEffect(XElement par) => par.Name == N.P + "par" && par.Element(N.P + "cTn")?.Attribute("presetClass") != null;

    public static List<Effect> Read(XElement root)
    {
        var res = new List<Effect>();
        var top = root.At(N.P + "timing", N.P + "tnLst", N.P + "par", N.P + "cTn", N.P + "childTnLst");
        if (top == null) return res;
        foreach (var seq in top.Elements(N.P + "seq"))
        {
            var ctn = seq.Element(N.P + "cTn");
            int trig = ctn.Str("nodeType") == "interactiveSeq" ? ctn.Descendants(N.P + "cond").Where(c => c.Str("evt") == "onClick").Select(c => c.Descendants(N.P + "spTgt").FirstOrDefault().Int("spid")).FirstOrDefault() : 0;
            foreach (var p in seq.Descendants(N.P + "par").Where(IsEffect))
            {
                var e = new Effect { Par = new XElement(p), TriggerShape = trig, Trigger = p.Element(N.P + "cTn").Str("nodeType") switch { "withEffect" => Trigger.With, "afterEffect" => Trigger.After, _ => Trigger.Click } };
                if (e.Iterate != "el") e.Units = UnitsOf(root, e);
                res.Add(e);
            }
        }
        return res;
    }

    /// <summary>Media nodes: playback settings of videos and sounds.</summary>
    static List<XElement> MediaNodes(XElement root) => root.At(N.P + "timing", N.P + "tnLst", N.P + "par", N.P + "cTn", N.P + "childTnLst")?.Elements().Where(e => e.Name.LocalName is "video" or "audio").Select(e => new XElement(e)).ToList() ?? new List<XElement>();

    /// <summary>Rebuilds the whole timing tree from the list.</summary>
    public static void Write(XElement root, List<Effect> list, List<XElement> media = null)
    {
        var ids = new HashSet<int>(root.Descendants().Where(d => d.Name.LocalName == "cNvPr").Select(d => d.Int("id")));
        media ??= MediaNodes(root);
        list = list.Where(e => ids.Contains(e.Shape)).ToList();
        media = media.Where(m => ids.Contains(m.Descendants(N.P + "spTgt").FirstOrDefault().Int("spid"))).ToList();
        root.Element(N.P + "timing")?.Remove();
        if (list.Count == 0 && media.Count == 0) return;
        XElement E(string n, params object[] c) => new(N.P + n, c);
        XAttribute At(string n, object v) => new(n, v);
        XElement Conds(string delay) => E("stCondLst", E("cond", At("delay", delay)));

        XElement Groups(List<Effect> fx, bool interactive)
        {
            var host = E("childTnLst");
            XElement inner = null;
            double start = 0, end = 0;
            XElement click = null;
            foreach (var f in fx)
            {
                if (click == null || f.Trigger == Trigger.Click)
                {
                    bool auto = !interactive && click == null && f.Trigger != Trigger.Click;
                    click = E("childTnLst");
                    var g = E("par", E("cTn", At("id", 0), At("fill", "hold"), E("stCondLst", E("cond", At("delay", interactive ? "0" : "indefinite")), auto ? E("cond", At("evt", "onBegin"), At("delay", "0"), E("tn", At("val", "2"))) : null), click));
                    host.Add(g);
                    inner = null; start = end = 0;
                }
                if (inner == null || f.Trigger == Trigger.After)
                {
                    if (inner != null) start = end;
                    inner = E("childTnLst");
                    click.Add(E("par", E("cTn", At("id", 0), At("fill", "hold"), Conds(X.S((long)(start * 1000))), inner)));
                }
                var c = new XElement(f.Par);
                c.Element(N.P + "cTn").Set("nodeType", f.Trigger switch { Trigger.With => "withEffect", Trigger.After => "afterEffect", _ => "clickEffect" });
                inner.Add(c);
                end = Math.Max(end, start + f.Delay + f.Total);
            }
            return host;
        }

        var top = E("childTnLst");
        var main = list.Where(e => e.TriggerShape == 0 || !ids.Contains(e.TriggerShape)).ToList();
        if (main.Count > 0)
            top.Add(E("seq", At("concurrent", 1), At("nextAc", "seek"), E("cTn", At("id", 0), At("dur", "indefinite"), At("nodeType", "mainSeq"), Groups(main, false)),
                E("prevCondLst", E("cond", At("evt", "onPrev"), At("delay", 0), E("tgtEl", E("sldTgt")))), E("nextCondLst", E("cond", At("evt", "onNext"), At("delay", 0), E("tgtEl", E("sldTgt"))))));
        foreach (var t in list.Except(main).GroupBy(e => e.TriggerShape))
        {
            XElement Click() => E("cond", At("evt", "onClick"), At("delay", 0), E("tgtEl", E("spTgt", At("spid", t.Key))));
            top.Add(E("seq", At("concurrent", 1), At("nextAc", "seek"), E("cTn", At("id", 0), At("restart", "whenNotActive"), At("fill", "hold"), At("evtFilter", "cancelBubble"), At("nodeType", "interactiveSeq"), E("stCondLst", Click()), E("endSync", At("evt", "end"), At("delay", 0), E("rtn", At("val", "all"))), Groups(t.ToList(), true)), E("nextCondLst", Click())));
        }
        top.Add(media);
        var timing = E("timing", E("tnLst", E("par", E("cTn", At("id", 0), At("dur", "indefinite"), At("restart", "never"), At("nodeType", "tmRoot"), top))));
        int id = 1;
        foreach (var c in timing.Descendants(N.P + "cTn")) c.Set("id", (long)id++);
        // sounds and "hide when done" refer to the time node of their effect
        foreach (var c in timing.Descendants(N.P + "cTn").Where(c => c.Attribute("presetClass") != null))
            foreach (var tn in c.Element(N.P + "subTnLst")?.Descendants(N.P + "tn") ?? Enumerable.Empty<XElement>()) tn.Set("val", c.Str("id"));
        // text builds are announced separately
        var bld = E("bldLst");
        foreach (var g in list.Where(e => e.Ctn.Attribute("grpId") != null).GroupBy(e => (e.Shape, Grp: e.Ctn.Int("grpId"))))
        {
            var sp = root.Descendants(N.P + "sp").FirstOrDefault(s => Shp.Id(s) == g.Key.Shape);
            if (sp == null || Shp.TxBody(sp) == null) { foreach (var c in timing.Descendants(N.P + "cTn").Where(c => c.Attribute("grpId") != null && c.Descendants(N.P + "spTgt").FirstOrDefault().Int("spid") == g.Key.Shape)) c.Set("grpId", null); continue; }
            bool build = g.Any(e => e.Para >= 0);
            bld.Add(E("bldP", At("spid", g.Key.Shape), At("grpId", g.Key.Grp), build ? At("build", "p") : null, g.Any(e => e.Background) || !build && Ctx.Ph(sp) == null && !Shp.Inner(sp).Descendants(N.P + "cNvSpPr").First().Bool("txBox") ? At("animBg", 1) : null));
        }
        if (bld.HasElements) timing.Add(bld);
        X.InsertOrdered(root, timing, X.SldOrder);
    }

    // ---- media ------------------------------------------------------------------------------

    public sealed class MediaOptions { public string Start = "click"; public bool Loop, Rewind, HideWhenStopped, FullScreen, AcrossSlides; public double Volume = .8; public bool Mute; }

    public static MediaOptions GetMedia(XElement root, XElement shape)
    {
        int id = Shp.Id(shape);
        var o = new MediaOptions();
        var n = MediaNodes(root).FirstOrDefault(m => m.Descendants(N.P + "spTgt").First().Int("spid") == id);
        if (n != null)
        {
            var c = n.Element(N.P + "cMediaNode");
            o.Volume = c.Num("vol", 80000) / 1e5; o.Mute = c.Bool("mute"); o.HideWhenStopped = !c.Bool("showWhenStopped", true); o.FullScreen = n.Bool("fullScrn"); o.AcrossSlides = c.Int("numSld", 1) > 1;
            o.Loop = c.Element(N.P + "cTn").Str("repeatCount") == "indefinite"; o.Rewind = c.Element(N.P + "cTn").Str("fill") == "remove";
        }
        var play = Read(root).FirstOrDefault(e => e.Class == "mediacall" && e.Shape == id && e.Preset == 1);
        o.Start = play == null || play.TriggerShape != 0 ? "click" : play.Trigger == Trigger.Click ? "sequence" : "auto";
        return o;
    }

    public static void SetMedia(XElement root, XElement shape, MediaOptions o)
    {
        int id = Shp.Id(shape);
        var fx = Read(root);
        var nodes = MediaNodes(root);
        nodes.RemoveAll(m => m.Descendants(N.P + "spTgt").First().Int("spid") == id);
        bool audio = Shp.Media(shape)?.Name.LocalName is "audioFile" or "wavAudioFile";
        var n = Shp.Frag($"<p:{(audio ? "audio" : "video")}><p:cMediaNode vol=\"{(int)(o.Volume * 1e5)}\"><p:cTn id=\"0\" fill=\"{(o.Rewind ? "remove" : "hold")}\" display=\"0\"><p:stCondLst><p:cond delay=\"indefinite\"/></p:stCondLst></p:cTn><p:tgtEl><p:spTgt spid=\"{id}\"/></p:tgtEl></p:cMediaNode></p:{(audio ? "audio" : "video")}>");
        var c = n.Element(N.P + "cMediaNode");
        if (o.Mute) c.Set("mute", 1);
        if (o.AcrossSlides) c.Set("numSld", 999);
        if (o.HideWhenStopped) c.Set("showWhenStopped", 0);
        if (o.Loop) c.Element(N.P + "cTn").Set("repeatCount", "indefinite");
        if (o.FullScreen && !audio) n.Set("fullScrn", 1);
        nodes.Add(n);
        fx.RemoveAll(e => e.Class == "mediacall" && e.Shape == id && e.Preset == 1);
        var def = Find("mediacall", 1);
        if (o.Start == "auto") fx.Insert(0, Create(def, id, trig: Trigger.After));
        else if (o.Start == "sequence") fx.Add(Create(def, id));
        else { var e = Create(Find("mediacall", 2), id); e.TriggerShape = id; fx.RemoveAll(x => x.Class == "mediacall" && x.Shape == id && x.TriggerShape == id); fx.Add(e); }
        Write(root, fx, nodes);
    }
}
