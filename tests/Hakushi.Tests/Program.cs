using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace Hakushi.Tests;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "sample") { Sample.Build().SaveTo(args[1]); return 0; }
        if (args.Length == 3 && args[0] == "film")
        {
            Hakushi.Program.LoadTheme(new System.Windows.Application());
            var e = Make.Editor(3); Make.Shape(e, text: "x"); if (args[2] != "plain") e.Transition("t", i => { i.Id = "push"; i.Option = Transitions.Find("push").Options[0].Id; i.Dur = .5; }, true); e.Do("n", () => e.AddNarration(e.Slides[0], Make.Wav(1.5)));
            var f = new Film(e.Deck, e.Slides, new System.Windows.Size(320, 180), 1, false);
            var mix = f.Mix(); Console.WriteLine($"length {f.Length} mix {mix.Length} max {System.Linq.Enumerable.Max(mix, x => Math.Abs((int)x))}");
            if (args[2] == "gif") f.SaveGif(args[1] + ".gif", 5, _ => true);
            f.SaveMp4(args[1], 15, _ => true); return 0;
        }
        if (args.Length == 3 && args[0] == "mp4")
        {
            var pcm = new short[44100 * 2 * 2]; for (int i = 0; i < pcm.Length / 2; i++) pcm[2 * i] = pcm[2 * i + 1] = (short)(Math.Sin(i * 2 * Math.PI * 440 / 44100) * 12000);
            using (var m = new Mp4Writer(args[1], 320, 180, 15, true)) { if (args[2] == "first") m.Sound(pcm); var buf = new byte[320 * 180 * 4]; for (int i = 0; i < 30; i++) m.Frame(buf); if (args[2] != "first") m.Sound(pcm); m.Finish(); }
            return 0;
        }
        if (args.Length == 2 && args[0] == "stress") { Hakushi.Program.LoadTheme(new System.Windows.Application()); Log.Folder = Make.File("data"); Sample.Stress().SaveTo(args[1]); return 0; }
        if (args.Length >= 3 && args[0] == "render") { Render(args[1], args[2], args.Length > 3 ? double.Parse(args[3], X.Inv) : 960); return 0; }
        if (args.Length == 2 && args[0] == "bench") { Bench(args[1]); return 0; }
        if (args.Length == 3 && args[0] == "ui") return UiDriver.Run(args[1], args[2]);
        return Runner.RunAll(args.Length > 0 ? args[0] : "");
    }

    static void Bench(string path)
    {
        if (Environment.GetEnvironmentVariable("SOFT") == "1") System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var w = System.Diagnostics.Stopwatch.StartNew();
        long T() { var t = w.ElapsedMilliseconds; w.Restart(); return t; }
        var d = Deck.Open(path);
        Console.WriteLine($"open {T()} ms");
        int i = 0;
        for (int pass = 0; pass < 2; pass++)
            foreach (var s in d.Slides)
            {
                var v = new Renderer(d, s).Slide();
                var a = T();
                Renderer.ToBitmap(v, d.Size, 1);
                Console.WriteLine($"{++i}: build {a} ms, bitmap {T()} ms");
            }
        Console.WriteLine($"cpu {System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds} ms");
    }

    static void Render(string path, string dir, double width)
    {
        Directory.CreateDirectory(dir);
        var d = Deck.Open(path);
        int i = 0;
        foreach (var s in d.Slides)
        {
            var e = new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(Renderer.SlideBitmap(d, s, width)));
            using var f = File.Create(Path.Combine(dir, $"s{++i:00}.png"));
            e.Save(f);
        }
    }
}
