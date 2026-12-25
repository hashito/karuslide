using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace Hakushi;

/// <summary>docs/ai.md, built into the program for "ai help".</summary>
static class AiHelp
{
    public static string Text
    {
        get
        {
            using var s = typeof(AiHelp).Assembly.GetManifestResourceStream("ai.md");
            if (s == null) return "docs/ai.md is missing.";
            using var r = new StreamReader(s, Encoding.UTF8);
            return r.ReadToEnd();
        }
    }
}

/// <summary>
/// karuslide.exe ai [--launch] [--pid N] [--headless --file X] [--script steps.json] &lt;method&gt; [json]
/// Sends to a running window over its pipe, or opens a hidden window itself with --headless.
/// </summary>
static class AiCli
{
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int n);

    static TextWriter outw;

    static void Console0()
    {
        // a windows program has no console; borrow the caller's when output is not redirected
        var h = GetStdHandle(-11);
        if (h == IntPtr.Zero || h == new IntPtr(-1)) AttachConsole(-1);
        outw = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
    }

    static void Print(string s) => outw.WriteLine(s);

    static int Fail(string code, string message, int exit = 1)
    {
        Print(Ai.Json.Serialize(new Dictionary<string, object> { ["id"] = 1, ["ok"] = false, ["error"] = new Dictionary<string, object> { ["code"] = code, ["message"] = message } }));
        return exit;
    }

    public static int Main(string[] args)
    {
        Console0();
        bool launch = false, headless = false; string file = null, script = null; int pid = 0;
        var rest = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--launch": launch = true; break;
                case "--headless": headless = true; break;
                case "--file" when i + 1 < args.Length: file = args[++i]; break;
                case "--script" when i + 1 < args.Length: script = args[++i]; break;
                case "--pid" when i + 1 < args.Length: int.TryParse(args[++i], out pid); break;
                default: rest.Add(args[i]); break;
            }
        }
        if (rest.Count == 0 && script == null || rest.FirstOrDefault() is "help" or "--help" or "-h") { Print(AiHelp.Text); return 0; }
        var steps = new List<Dictionary<string, object>>();
        try
        {
            if (script != null)
            {
                var o = Ai.Json.DeserializeObject(File.ReadAllText(script, Encoding.UTF8));
                var list = o is Dictionary<string, object> d && d.TryGetValue("steps", out var st) ? st : o;
                foreach (var x in (System.Collections.IEnumerable)list) steps.Add(x as Dictionary<string, object> ?? throw new ArgumentException("steps: each item is {method, params}."));
            }
            else
            {
                var json = rest.Count > 1 ? rest[1] : null;
                if (json == "-") json = Console.In.ReadToEnd();
                var p = string.IsNullOrWhiteSpace(json) ? new Dictionary<string, object>() : Ai.Json.DeserializeObject(json) as Dictionary<string, object> ?? throw new ArgumentException("params must be a JSON object.");
                steps.Add(new Dictionary<string, object> { ["method"] = rest[0], ["params"] = p });
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or InvalidCastException or UnauthorizedAccessException or NotSupportedException)
        {
            return Fail("bad_request", ex.Message);
        }
        for (int i = 0; i < steps.Count; i++) steps[i]["id"] = i + 1;
        return headless ? Headless(file, steps) : Remote(steps, launch, pid);
    }

    // ---- headless: a window of our own, off the screen ------------------------------------------------------------

    static int Headless(string file, List<Dictionary<string, object>> steps)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Program.LoadTheme(app);
        L.Hook();
        SlideShow.Park = new Point(-30000, -30000);
        int exit = 0;
        var w = new MainWindow { Headless = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowActivated = false, ShowInTaskbar = false, Width = 1280, Height = 800 };
        w.Open(Deck.New());
        w.Show();
        w.Dispatcher.BeginInvoke((Action)(() =>
        {
            try
            {
                if (file != null)
                {
                    var r = w.Reply(new Dictionary<string, object> { ["id"] = 0, ["method"] = "open", ["params"] = new Dictionary<string, object> { ["path"] = file } });
                    if (!(bool)r["ok"]) { Print(Ai.Json.Serialize(r)); exit = 1; return; }
                }
                foreach (var s in steps)
                {
                    var r = w.Reply(s);
                    Print(Ai.Json.Serialize(r));
                    if (!(bool)r["ok"]) { exit = 1; break; }
                    if (Ai.Str(s, "method") == "close") break;
                }
            }
            finally
            {
                w.DropChanges();
                w.Close();
                app.Shutdown(exit);
            }
        }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        app.Run();
        return exit;
    }

    // ---- remote: a running window over its pipe -------------------------------------------------------------------

    static int Remote(List<Dictionary<string, object>> steps, bool launch, int pid)
    {
        var me = System.Diagnostics.Process.GetCurrentProcess();
        NamedPipeClientStream Connect(int timeout)
        {
            var ids = pid != 0 ? new List<int> { pid } : System.Diagnostics.Process.GetProcessesByName(me.ProcessName).Where(p => p.Id != me.Id).OrderByDescending(p => { try { return p.StartTime; } catch (InvalidOperationException) { return DateTime.MinValue; } }).Select(p => p.Id).ToList();
            foreach (var id in ids)
            {
                var c = new NamedPipeClientStream(".", MainWindow.PipeName(id), PipeDirection.InOut, PipeOptions.None, System.Security.Principal.TokenImpersonationLevel.Identification);
                try { c.Connect(timeout); return c; }
                catch (TimeoutException) { c.Dispose(); }
                catch (IOException) { c.Dispose(); }
                catch (UnauthorizedAccessException) { c.Dispose(); }
            }
            return null;
        }
        var pipe = Connect(1500);
        if (pipe == null && launch)
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(me.MainModule.FileName, "/new") { UseShellExecute = true });
            pid = p.Id;
            var until = DateTime.Now.AddSeconds(30);
            while (pipe == null && DateTime.Now < until && !p.HasExited) pipe = Connect(500);
        }
        if (pipe == null) return Fail("not_running", L.T("かるスライドが起動していないか、「AI からの操作を受け付ける」がオフです。--launch で起動するか、--headless --file で画面なしで開いてください。"), 2);
        using (pipe)
        {
            var utf8 = new UTF8Encoding(false);
            using var r = new StreamReader(pipe, utf8, false, 1 << 16, true);
            using var w = new StreamWriter(pipe, utf8, 1 << 16, true) { AutoFlush = true, NewLine = "\n" };
            int exit = 0;
            foreach (var s in steps)
            {
                w.WriteLine(Ai.Json.Serialize(s));
                var line = r.ReadLine();
                if (line == null) return Fail("disconnected", L.T("かるスライドとの接続が切れました。"), 2);
                Print(line);
                if (line.Contains("\"ok\":false")) { exit = 1; break; }
            }
            return exit;
        }
    }
}
