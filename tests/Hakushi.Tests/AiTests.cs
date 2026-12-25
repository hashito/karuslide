using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Hakushi.Tests;

/// <summary>The AI protocol: every command is described or runs without arguments, nothing modal appears, files round-trip.</summary>
static class AiTests
{
    static MainWindow Window()
    {
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = -9000, Width = 1280, Height = 800, ShowActivated = false, ShowInTaskbar = false, Headless = true };
        w.Open(Deck.New());
        w.Show();
        return w;
    }

    static Dictionary<string, object> Call(MainWindow w, string method, object p = null)
    {
        var json = Ai.Json.Serialize(new Dictionary<string, object> { ["id"] = 1, ["method"] = method, ["params"] = p ?? new Dictionary<string, object>() });
        // through JSON both ways, as over the pipe
        var r = (Dictionary<string, object>)Ai.Json.DeserializeObject(Ai.Json.Serialize(w.Reply((Dictionary<string, object>)Ai.Json.DeserializeObject(json))));
        return r;
    }

    static List<object> List(object o) => ((System.Collections.IEnumerable)o).Cast<object>().ToList();

    static Dictionary<string, object> Ok(Dictionary<string, object> r, string what)
    {
        if (Application.Current == null) throw new InvalidOperationException("application ended before " + what);
        if (!(bool)r["ok"]) throw new InvalidOperationException(what + ": " + Ai.Json.Serialize(r["error"]));
        return r["result"] as Dictionary<string, object>;
    }

    // these open or arrange real windows of the process (they work for AI, but not inside this test)
    static readonly HashSet<string> skip = new() { "file.close", "file.newWindow", "view/新しい ウィンドウ", "view/整列", "view/ウィンドウの切り替え" };

    [Test]
    static void EveryCommandIsDescribedOrRunsWithoutArgsAndNothingModalAppears()
    {
        var settings = Settings.Copy();
        var sample = Make.File("ai-sample.pptx");
        Sample.Build().SaveTo(sample);
        SlideShow.Park = new Point(-9000, -9000);
        var w = Window();
        var modal = new List<string>();
        // anything that blocks shows up here: the timer still runs inside a modal loop
        var watch = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Normal, (_, _) =>
        {
            foreach (Window x in Application.Current.Windows)
                if (x != w && x.IsVisible && x is not SlideShow && x is not PresenterView) { modal.Add(x.Title); x.Close(); }
        }, w.Dispatcher);
        var counts = new Dictionary<string, int>();
        var bad = new List<string>();
        try
        {
            var all = w.Commands.All.Select(c => c.Id).ToList();
            Check.True(all.Count > 300, "commands: " + all.Count);
            foreach (var id in all)
            {
                if (skip.Contains(id)) continue;
                w.Open(Deck.Open(sample));
                w.Ed.Go(1);
                var first = Shp.Children(Shp.Tree(w.Ed.Part)).Skip(1).FirstOrDefault();
                if (first != null) w.Ed.Select(first);
                int before = modal.Count;
                if (Environment.GetEnvironmentVariable("KARUSLIDE_TRACE_AI") != null) Console.Error.WriteLine(id);
                var r = Call(w, "run", new Dictionary<string, object> { ["id"] = id });
                string code = (bool)r["ok"] ? "ok" : (string)((Dictionary<string, object>)r["error"])["code"];
                counts[code] = counts.TryGetValue(code, out var n) ? n + 1 : 1;
                if (code == "missing_args" && !(((Dictionary<string, object>)r["error"]).TryGetValue("need", out var need) && need is System.Collections.ICollection { Count: > 0 })) bad.Add(id + ": missing_args without need");
                if (code is "failed" or "bad_request") bad.Add(id + ": " + ((Dictionary<string, object>)r["error"])["message"]);
                if (modal.Count > before) bad.Add(id + ": showed a window " + modal.Last());
                SlideShow.Current?.Close();
                w.Ed.View.Tool = null;
                if (Application.Current == null || Application.Current.Dispatcher.HasShutdownStarted) { bad.Add(id + ": ended the application"); break; }
            }
        }
        finally { watch.Stop(); w.DropChanges(); w.Close(); Settings.Restore(settings); }
        Console.WriteLine("  ai run: " + string.Join(", ", counts.Select(kv => kv.Key + " " + kv.Value)));
        Check.True(bad.Count == 0, "commands:\n    " + string.Join("\n    ", bad.Take(60)));
    }

    [Test]
    static void NewDeckNamesFollowTheScreenLanguageAndLayoutsTakeBothNames()
    {
        var was = L.Lang;
        try
        {
            foreach (var lang in new[] { "ja", "en" })
            {
                L.Lang = lang;
                var d = Deck.New(Hakushi.Template.Themes.First(t => t.Decor.Length > 0));
                var parts = d.Masters.Concat(d.Masters.SelectMany(d.LayoutsOf)).ToList();
                var names = d.Masters.SelectMany(d.LayoutsOf).Select(Deck.LayoutName)
                    .Concat(parts.SelectMany(p => p.Root.Descendants(N.P + "cNvPr")).Select(e => (string)e.Attribute("name")))
                    .Concat(parts.SelectMany(p => p.Root.Descendants(N.A + "t")).Select(e => e.Value))
                    .Where(s => !string.IsNullOrEmpty(s)).ToList();
                if (lang == "en") foreach (var s in names) Check.True(!L.HasJapanese(s), "English new deck: " + s);
                else Check.True(names.Contains("タイトル スライド") && names.Contains("字幕") && names.Contains("マスター タイトルの書式設定"), "Japanese new deck keeps Japanese names");
                d.ApplyTheme(d.Masters[0], Hakushi.Template.Themes.Last(t => t.Decor.Length > 0));
                Check.Equal(1, Shp.Children(Shp.Tree(d.Masters[0])).Count(e => Shp.Name(e) is Hakushi.Template.DecorName or Hakushi.Template.EnDecorName), "old decoration replaced");

                var w = Window();
                try
                {
                    // slide.add finds a layout by its Japanese or English name, whichever language the file was made in
                    foreach (var n in new[] { "Title Only", "タイトルのみ", "title only", "Title and Content", "タイトルとコンテンツ" })
                        Ok(Call(w, "run", new Dictionary<string, object> { ["id"] = "slide.add", ["args"] = new Dictionary<string, object> { ["layout"] = n } }), $"add {lang} {n}");
                    var slides = List(Ok(Call(w, "read"), "read")["slides"]).Cast<Dictionary<string, object>>().ToList();
                    Check.Equal(6, slides.Count, "slides " + lang);
                    Check.Equal(lang == "en" ? "Title Only" : "タイトルのみ", (string)slides[1]["layout"], "layout name " + lang);
                    Check.Equal(lang == "en" ? "Title and Content" : "タイトルとコンテンツ", (string)slides[5]["layout"], "layout name 2 " + lang);
                    Check.True(!(bool)Call(w, "run", new Dictionary<string, object> { ["id"] = "slide.add", ["args"] = new Dictionary<string, object> { ["layout"] = "no such layout" } })["ok"], "unknown layout is an error");
                }
                finally { w.DropChanges(); w.Close(); }
            }
        }
        finally { L.Lang = was; }
    }

    [Test]
    static void AddSlideSetTitleReadSaveReopen()
    {
        var w = Window();
        try
        {
            Ok(Call(w, "hello"), "hello");
            var s = Ok(Call(w, "run", new Dictionary<string, object> { ["id"] = "slide.add", ["args"] = new Dictionary<string, object> { ["layout"] = "タイトルとコンテンツ" } }), "add");
            Check.Equal(2, Convert.ToInt32(s["slides"]), "slides");
            Ok(Call(w, "write", new Dictionary<string, object> { ["slide"] = 2, ["shape"] = "title", ["text"] = "AI の見出し", ["format"] = new Dictionary<string, object> { ["bold"] = true, ["color"] = "#4F5BD5" } }), "write");
            var shape = Ok(Call(w, "read", new Dictionary<string, object> { ["slide"] = 2, ["shape"] = "title" }), "read");
            Check.Equal("AI の見出し", (string)shape["text"], "title");
            // one write is one undo
            Ok(Call(w, "undo"), "undo");
            Check.Equal("", (string)Ok(Call(w, "read", new Dictionary<string, object> { ["slide"] = 2, ["shape"] = "title" }), "read")["text"] ?? "", "undone");
            Ok(Call(w, "redo"), "redo");
            var f = Make.File("ai-roundtrip.pptx");
            if (File.Exists(f)) File.Delete(f);
            Ok(Call(w, "save", new Dictionary<string, object> { ["path"] = f }), "save");
            var again = Call(w, "save", new Dictionary<string, object> { ["path"] = f });
            Check.Equal("missing_args", (string)((Dictionary<string, object>)again["error"])["code"], "overwrite needs consent");
            Ok(Call(w, "run", new Dictionary<string, object> { ["id"] = "slide.add" }), "dirty");
            Check.Equal("missing_args", (string)((Dictionary<string, object>)Call(w, "open", new Dictionary<string, object> { ["path"] = f })["error"])["code"], "discard needed");
            Ok(Call(w, "open", new Dictionary<string, object> { ["path"] = f, ["discard"] = true }), "open");
            var list = Ok(Call(w, "read"), "read all");
            var slides = List(list["slides"]);
            Check.Equal(2, slides.Count, "reopened slides");
            Check.Equal("AI の見出し", (string)((Dictionary<string, object>)slides[1])["title"], "reopened title");
            var png = Ok(Call(w, "screenshot", new Dictionary<string, object> { ["path"] = Make.File("ai-shot.png") }), "shot");
            Check.True(new FileInfo((string)png["path"]).Length > 1000, "screenshot");
        }
        finally { w.DropChanges(); w.Close(); }
    }

    [Test]
    static void DialogsTakeEnglishArgsAndAskForMissingOnes()
    {
        var w = Window();
        try
        {
            // a form: missing values come back with English names
            var r = Call(w, "run", new Dictionary<string, object> { ["id"] = "view.zoom" });
            Check.Equal(true, (bool)r["ok"] == false, "needs percent");
            Ok(Call(w, "run", new Dictionary<string, object> { ["id"] = "view.zoom", ["args"] = new Dictionary<string, object> { ["percent"] = 150 } }), "zoom");
            var img = Call(w, "run", new Dictionary<string, object> { ["id"] = "file.images" });
            var need = List(((Dictionary<string, object>)img["error"])["need"]);
            var names = need.Cast<Dictionary<string, object>>().Select(n => (string)n["name"]).ToList();
            Check.True(names.Contains("width") && names.Contains("format"), "english ids: " + string.Join(",", names));
            Check.True(names.All(n => !L.HasJapanese(n)), "no japanese ids: " + string.Join(",", names));
            // menus pick by item, popups too
            Ok(Call(w, "run", new Dictionary<string, object> { ["id"] = "slide.add" }), "add");
            var t = Ok(Call(w, "read", new Dictionary<string, object> { ["slide"] = 2 }), "read");
            Check.True(List(t["shapes"]).Count > 0, "shapes");
            // a placing tool finishes with rect
            int before = w.Ed.Slides[1].Root.Descendants().Count();
            var shapes = w.Commands.All.First(c => c.Menu == null && c.Name == "テキスト ボックス" || c.Id == "insert/テキスト ボックス");
            var placed = Call(w, "run", new Dictionary<string, object> { ["id"] = shapes.Id, ["args"] = new Dictionary<string, object> { ["item"] = "横書き", ["rect"] = new[] { 50, 50, 200, 40 } } });
            Ok(placed, "textbox");
            Check.True(w.Ed.Slides[1].Root.Descendants().Count() > before, "placed");
            // things only a person can do say so
            Check.Equal("not_supported", (string)((Dictionary<string, object>)Call(w, "run", new Dictionary<string, object> { ["id"] = "file.print" })["error"])["code"], "print");
        }
        finally { w.DropChanges(); w.Close(); }
    }

    [Test]
    static void PipeAnswersOnlyTheCurrentUser()
    {
        Settings.Set("aipipe", true);
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = -9000, ShowActivated = false, ShowInTaskbar = false };
        w.Open(Deck.New());
        w.Show();
        string reply = null; Exception fail = null; System.Security.AccessControl.AuthorizationRuleCollection rules = null;
        try
        {
            var t = new System.Threading.Thread(() =>
            {
                try
                {
                    using var c = new NamedPipeClientStream(".", MainWindow.PipeName(System.Diagnostics.Process.GetCurrentProcess().Id), PipeDirection.InOut);
                    c.Connect(5000);
                    rules = c.GetAccessControl().GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier));
                    var wr = new StreamWriter(c, new System.Text.UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
                    var rd = new StreamReader(c, System.Text.Encoding.UTF8);
                    wr.WriteLine("{\"id\":7,\"method\":\"hello\"}");
                    reply = rd.ReadLine();
                }
                catch (Exception ex) { fail = ex; }
            });
            t.Start();
            Imaging.Pump(() => !t.IsAlive, 10000);
            if (fail != null) throw new InvalidOperationException("pipe: " + fail);
            Check.True(reply != null && reply.Contains("\"karuslide\"") && reply.Contains("\"id\":7"), "reply: " + reply);
            var me = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            var allow = rules.Cast<System.IO.Pipes.PipeAccessRule>().Where(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Allow).Select(r => r.IdentityReference).ToList();
            Check.True(allow.Count == 1 && allow[0].Equals(me), "only the current user: " + string.Join(",", allow));
        }
        finally { w.DropChanges(); w.Close(); }
    }
}
