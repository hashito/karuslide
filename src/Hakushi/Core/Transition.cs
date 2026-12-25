namespace Hakushi;

sealed class TransitionDef { public string Id, Label, Group; public (string Id, string Label)[] Options; public double Dur = 1; }

/// <summary>Slide transition settings as stored on a slide.</summary>
sealed class TransitionInfo
{
    public string Id, Option;
    public double Dur = 1;
    public bool OnClick = true, Loop;
    public double? After;
    public string Sound;
}

static partial class Transitions
{
    static readonly (string, string)[] Four = { ("l", "右から"), ("d", "上から"), ("r", "左から"), ("u", "下から") };
    static readonly (string, string)[] Eight = { ("l", "右から"), ("u", "下から"), ("r", "左から"), ("d", "上から"), ("ld", "右上から"), ("lu", "右下から"), ("rd", "左上から"), ("ru", "左下から") };
    static readonly (string, string)[] Hv = { ("vert", "縦"), ("horz", "横") };
    static readonly (string, string)[] Lr = { ("l", "右から"), ("r", "左から") };
    static readonly (string, string)[] InOut = { ("in", "イン"), ("out", "アウト") };

    static TransitionDef D(string id, string label, string group, (string, string)[] opt = null, double dur = 1) => new() { Id = id, Label = label, Group = group, Options = opt ?? Array.Empty<(string, string)>(), Dur = dur };

    const string G1 = "弱", G2 = "はなやか", G3 = "ダイナミック コンテンツ";

    public static readonly TransitionDef[] All =
    {
        D("none", "なし", G1),
        D("morph", "変形", G1, new[] { ("byObject", "オブジェクト"), ("byWord", "単語"), ("byChar", "文字") }, 2),
        D("fade", "フェード", G1, new[] { ("", "滑らかに"), ("black", "黒いスクリーンから") }, .7),
        D("push", "プッシュ", G1, Four),
        D("wipe", "ワイプ", G1, Four),
        D("split", "スプリット", G1, new[] { ("out-vert", "ワイプアウト (縦)"), ("in-vert", "ワイプイン (縦)"), ("in-horz", "ワイプイン (横)"), ("out-horz", "ワイプアウト (横)") }, 1.5),
        D("reveal", "表示", G1, Lr, 3.4),
        D("cut", "カット", G1, new[] { ("", "カット"), ("black", "黒いスクリーンから") }, .1),
        D("randomBar", "ランダム ストライプ", G1, Hv),
        D("shape", "図形", G1, new[] { ("circle", "円"), ("diamond", "ひし形"), ("plus", "プラス"), ("zoom-in", "イン"), ("zoom-out", "アウト") }),
        D("pull", "アンカバー", G1, Eight),
        D("cover", "カバー", G1, Eight),
        D("flash", "フラッシュ", G1),
        D("fallOver", "フォール オーバー", G2, Lr, 1.5), D("drape", "ドレープ", G2, Lr, 2), D("curtains", "カーテン", G2, null, 4), D("wind", "ウィンド", G2, Lr, 2),
        D("prestige", "プレステージ", G2, null, 2), D("fracture", "フラクチャー", G2, null, 2), D("crush", "クラッシュ", G2, null, 2), D("peelOff", "ピール オフ", G2, Lr, 1.25),
        D("pageCurlDouble", "ページ カール", G2, Lr, 1.25), D("airplane", "飛行機", G2, Lr, 1.25), D("origami", "折り紙", G2, Lr, 3.25), D("dissolve", "ディゾルブ", G2, null, 1.2),
        D("checker", "チェッカーボード", G2, Hv, 2.5), D("blinds", "ブラインド", G2, Hv, 1.6),
        D("clock", "時計", G2, new[] { ("wheel", "時計回り"), ("wheelReverse", "反時計回り"), ("wedge", "くさび形") }),
        D("ripple", "さざ波", G2, new[] { ("center", "中央から"), ("ld", "右上から"), ("lu", "右下から"), ("rd", "左上から"), ("ru", "左下から") }, 1.4),
        D("honeycomb", "ハニカム", G2, null, 4.4), D("glitter", "キラキラ", G2, Four, 3.9), D("vortex", "渦巻き", G2, Four, 4),
        D("shred", "切り裂き", G2, new[] { ("strip-in", "ストリップ イン"), ("strip-out", "ストリップ アウト"), ("rectangle-in", "四角形 イン"), ("rectangle-out", "四角形 アウト") }, 1.4),
        D("switch", "スイッチ", G2, Lr, 1.2), D("flip", "フリップ", G2, Lr, 1.2), D("gallery", "ギャラリー", G2, Lr, 1.6), D("prism", "キューブ", G2, Four, 1.2),
        D("doors", "ドア", G2, Hv, 1.4), D("box", "ボックス", G2, Four, 1.6), D("comb", "コーム", G2, Hv), D("warp", "ズーム", G2, InOut, 1.6), D("random", "ランダム", G2),
        D("pan", "パン", G3, Four), D("ferris", "観覧車", G3, Lr, 1.5), D("conveyor", "コンベア", G3, Lr, 1.6), D("rotate", "回転", G3, Four, 2),
        D("window", "ウィンドウ", G3, Hv, 2), D("orbit", "軌道", G3, Four, 1.6), D("flythrough", "フライ スルー", G3, InOut, .8),
    };

    public static TransitionDef Find(string id) => All.FirstOrDefault(t => t.Id == id) ?? All[0];

    static readonly HashSet<string> P15 = new() { "fallOver", "drape", "curtains", "wind", "prestige", "fracture", "crush", "peelOff", "pageCurlDouble", "airplane", "origami" };
    static readonly HashSet<string> P14 = new() { "reveal", "ripple", "vortex", "switch", "flip", "gallery", "doors", "warp", "pan", "ferris", "conveyor", "window", "flythrough" };

    static XElement Element(XElement root)
    {
        if (root.Element(N.P + "transition") is XElement t) return t;
        foreach (var ac in root.Elements(N.MC + "AlternateContent")) if (ac.Descendants(N.P + "transition").FirstOrDefault() is XElement c) return c;
        return null;
    }

    public static TransitionInfo Read(XElement root)
    {
        var t = Element(root);
        var i = new TransitionInfo { Id = "none" };
        if (t == null) return i;
        i.OnClick = t.Bool("advClick", true);
        if (t.Attribute("advTm") != null) i.After = t.Num("advTm") / 1000;
        i.Dur = double.TryParse(t.Str(N.P14 + "dur"), NumberStyles.Float, X.Inv, out var ms) ? ms / 1000 : t.Str("spd") switch { "slow" => 1.5, "med" => .75, _ => .5 };
        i.Sound = t.Descendants(N.P + "snd").FirstOrDefault().Str(N.R + "embed");
        i.Loop = t.Descendants(N.P + "stSnd").FirstOrDefault().Bool("loop");
        var e = t.Elements().FirstOrDefault(x => x.Name.LocalName is not ("sndAc" or "extLst"));
        if (e == null) return i;
        string dir = e.Str("dir");
        i.Id = e.Name.LocalName; i.Option = dir;
        switch (e.Name.LocalName)
        {
            case "prstTrans": i.Id = e.Str("prst") == "pageCurlSingle" ? "peelOff" : e.Str("prst") ?? "fade"; i.Option = e.Bool("invX") ? "r" : "l"; break;
            case "circle": case "diamond": case "plus": i.Id = "shape"; i.Option = e.Name.LocalName; break;
            case "zoom": i.Id = "shape"; i.Option = dir == "in" ? "zoom-in" : "zoom-out"; break;
            case "wedge": case "wheel": case "wheelReverse": i.Id = "clock"; i.Option = e.Name.LocalName; break;
            case "fade": case "cut": i.Option = e.Bool("thruBlk") ? "black" : ""; return i;
            case "split": i.Option = (dir ?? "out") + "-" + (e.Str("orient") ?? "horz"); break;
            case "shred": i.Option = (e.Str("pattern") ?? "strip") + "-" + (dir ?? "in"); break;
            case "prism": i.Option = dir ?? "l"; i.Id = e.Bool("isContent") ? e.Bool("isInverted") ? "orbit" : "rotate" : e.Bool("isInverted") ? "box" : "prism"; break;
            case "newsflash": i.Id = "flash"; break;
            case "strips": i.Id = "cover"; break;
            case "morph": i.Option = e.Str("option") ?? "byObject"; break;
        }
        if (All.All(a => a.Id != i.Id)) i.Id = "fade";
        if (string.IsNullOrEmpty(i.Option)) i.Option = Find(i.Id).Options.FirstOrDefault().Id;
        return i;
    }

    static string Kind(TransitionInfo i, string o)
    {
        string dir = o.Length > 0 ? $" dir=\"{o}\"" : "";
        switch (i.Id)
        {
            case "none": return "";
            case "fade": case "cut": return $"<p:{i.Id}{(o == "black" ? " thruBlk=\"1\"" : "")}/>";
            case "split": return $"<p:split orient=\"{o.Split('-').Last()}\" dir=\"{o.Split('-')[0]}\"/>";
            case "shape": return o.StartsWith("zoom", StringComparison.Ordinal) ? $"<p:zoom dir=\"{o.Substring(5)}\"/>" : $"<p:{o}/>";
            case "clock": return o == "wheelReverse" ? "<p14:wheelReverse spokes=\"1\"/>" : o == "wedge" ? "<p:wedge/>" : "<p:wheel spokes=\"1\"/>";
            case "shred": return $"<p14:shred pattern=\"{o.Split('-')[0]}\" dir=\"{o.Split('-').Last()}\"/>";
            case "prism": return $"<p14:prism{dir}/>";
            case "box": return $"<p14:prism{dir} isInverted=\"1\"/>";
            case "rotate": return $"<p14:prism{dir} isContent=\"1\"/>";
            case "orbit": return $"<p14:prism{dir} isContent=\"1\" isInverted=\"1\"/>";
            case "flash": case "honeycomb": return $"<p14:{i.Id}/>";
            case "glitter": return $"<p14:glitter{dir} pattern=\"hexagon\"/>";
            case "ripple": return o == "center" ? "<p14:ripple/>" : $"<p14:ripple{dir}/>";
            case "random": case "dissolve": return $"<p:{i.Id}/>";
            case "morph": return $"<p159:morph option=\"{o}\"/>";
        }
        return P15.Contains(i.Id) ? $"<p15:prstTrans prst=\"{i.Id}\"{(o == "r" ? " invX=\"1\"" : "")}/>" : P14.Contains(i.Id) ? $"<p14:{i.Id}{dir}/>" : $"<p:{i.Id}{dir}/>";
    }

    public static void Write(XElement root, TransitionInfo i)
    {
        if (Element(root) is XElement old) (old.Ancestors(N.MC + "AlternateContent").FirstOrDefault() ?? old).Remove();
        if (i.Id == "none" && i.OnClick && i.After == null && i.Sound == null) return;
        string kind = Kind(i, i.Option ?? Find(i.Id).Options.FirstOrDefault().Id ?? "");
        string adv = (i.OnClick ? "" : " advClick=\"0\"") + (i.After is double a ? $" advTm=\"{(long)(a * 1000)}\"" : "");
        string snd = i.Sound == null ? "" : $"<p:sndAc><p:stSnd{(i.Loop ? " loop=\"1\"" : "")}><p:snd r:embed=\"{i.Sound}\" name=\"sound.wav\"/></p:stSnd></p:sndAc>";
        string spd = i.Dur > 1 ? " spd=\"slow\"" : i.Dur > .6 ? " spd=\"med\"" : "";
        string req = i.Id == "morph" ? "p159" : P15.Contains(i.Id) ? "p15" : "p14";
        string plain = kind.StartsWith("<p:", StringComparison.Ordinal) || kind.Length == 0 ? kind : "<p:fade/>";
        // the exact duration is an extension attribute, so both variants are always written
        string ns = $"xmlns:p14=\"{N.P14}\"" + (req == "p15" ? $" xmlns:p15=\"{N.P15}\"" : req == "p159" ? $" xmlns:p159=\"{N.P159}\"" : "");
        var ac = XElement.Parse($"<mc:AlternateContent xmlns:mc=\"{N.MC}\" {Template.NsDecl}><mc:Choice {ns} Requires=\"{req}\"><p:transition{spd} p14:dur=\"{(long)(i.Dur * 1000)}\"{adv}>{kind}{snd}</p:transition></mc:Choice><mc:Fallback><p:transition{spd}{adv}>{plain}{snd}</p:transition></mc:Fallback></mc:AlternateContent>");
        ac.Attributes().Where(q => q.IsNamespaceDeclaration && q.Name.LocalName is "a" or "r" or "p").Remove();
        X.InsertOrdered(root, ac, X.SldOrder);
    }

    /// <summary>Resolves "random" to one concrete kind.</summary>
    public static TransitionInfo Resolve(TransitionInfo t, int seed)
    {
        if (t.Id != "random") return t;
        var l = All.Where(a => a.Id is not ("none" or "random" or "morph" or "cut")).ToArray();
        var d = l[Math.Abs(seed * 7919) % l.Length];
        return new TransitionInfo { Id = d.Id, Option = d.Options.FirstOrDefault().Id, Dur = d.Dur, OnClick = t.OnClick, After = t.After, Sound = t.Sound };
    }
}
