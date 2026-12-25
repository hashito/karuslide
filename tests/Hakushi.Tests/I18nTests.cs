using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Hakushi.Tests;

/// <summary>Screen languages: the tables agree, and the English screen shows no Japanese.</summary>
static class I18nTests
{
    [Test]
    static void EveryLanguageHasTheSameKeys()
    {
        var ja = new HashSet<string>(L.Keys("ja"));
        foreach (var l in L.Languages)
        {
            var k = new HashSet<string>(L.Keys(l));
            Check.True(k.Count > 1500, l + " keys " + k.Count);
            var missing = ja.Except(k).Take(10).ToList(); var extra = k.Except(ja).Take(10).ToList();
            Check.True(missing.Count == 0 && extra.Count == 0, $"{l}: missing [{string.Join(" | ", missing)}] extra [{string.Join(" | ", extra)}]");
        }
        // the English values are English (font names and samples of Japanese text may stay)
        var left = L.Keys("en").Where(k => L.HasJapanese(L.In("en", k)) && L.In("en", k) != k).Take(10).ToList();
        Check.True(left.Count == 0, "half translated: " + string.Join(" | ", left));
    }

    [Test]
    static void TextsBuiltFromPiecesAreTranslated()
    {
        Check.Equal("Slide 3 / 12", L.In("en", "スライド 3 / 12"), "pattern");
        Check.Equal("fontSize", L.Id("フォント サイズ"), "id");
        Check.Equal("width", L.Id("幅"), "id");
        Check.Equal("Karu Slide", L.In("en", "かるスライド"), "name");
    }

    /// <summary>Visible texts under an element, translated as the screen shows them.</summary>
    static IEnumerable<string> Texts(DependencyObject root)
    {
        var seen = new HashSet<DependencyObject>();
        var l = new List<string>();
        void Walk(object o)
        {
            if (o is string s) { l.Add(s); return; }
            if (o is not DependencyObject d || !seen.Add(d)) return;
            if (d is FrameworkElement fe && fe.Visibility == Visibility.Collapsed) return;
            if (d is TextBox) return;
            if (d is TextBlock tb) { l.Add(tb.Text); return; }
            if (d is FrameworkElement f && f.ToolTip is string tip) l.Add(L.T(tip));
            if (d is HeaderedItemsControl hi) Walk(hi.Header);
            if (d is ContentControl cc) Walk(cc.Content);
            if (d is ItemsControl ic) foreach (var x in ic.Items) Walk(x is string xs && ic.ItemTemplate != null ? L.T(xs) : x);
            foreach (var c in LogicalTreeHelper.GetChildren(d)) Walk(c);
        }
        Walk(root);
        return l;
    }

    [Test]
    static void EnglishScreenHasNoJapanese()
    {
        var was = L.Lang;
        L.Lang = "en";
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = -9000, Width = 1280, Height = 800, ShowActivated = false, ShowInTaskbar = false, Headless = true };
        try
        {
            w.Open(Deck.New());
            w.Show();
            var left = new SortedSet<string>();
            void Take(IEnumerable<string> l, string where) { foreach (var s in l) if (L.HasJapanese(s)) left.Add(where + ": " + s); }
            Take(Texts(w), "window");
            Take(new[] { w.Title }, "title");
            // every chapter of the toolbox
            foreach (var t in new[] { "home", "insert", "draw", "design", "trans", "anim", "show", "review", "view" }) { w.Toolbox(t); Take(Texts(w), "toolbox " + t); }
            w.Toolbox("-");
            // the search: names, tips and chips of every command, and the categories
            foreach (var c in w.Commands.All.Where(c => c.Palette)) Take(new[] { L.T(c.Name), L.T(c.Tip ?? "") }, "command " + c.Id);
            w.Ask(""); Take(w.Answers, "search");
            // AI descriptions in English
            var list = (System.Collections.IEnumerable)(w.Reply(new Dictionary<string, object> { ["id"] = 1, ["method"] = "commands", ["params"] = new Dictionary<string, object> { ["lang"] = "en" } })["result"]);
            foreach (Dictionary<string, object> d in list) Take(new[] { (string)d["name"], (string)d["tip"] }, "ai " + d["id"]);
            w.Ask("-");
            Check.True(left.Count == 0, left.Count + " Japanese texts on the English screen:\n    " + string.Join("\n    ", left.Take(80)));
        }
        finally { w.DropChanges(); w.Close(); L.Lang = was; }
    }
}
