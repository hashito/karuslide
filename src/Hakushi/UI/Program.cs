using System.Runtime;
using System.Windows.Threading;

namespace Hakushi;

static class Program
{
    /// <summary>With KARUSLIDE_TRACE set, startup stages are written to the console with the time since the process began.</summary>
    static readonly string traceMode = Environment.GetEnvironmentVariable("KARUSLIDE_TRACE") ?? Environment.GetEnvironmentVariable("HAKUSHI_TRACE");
    static readonly bool trace = traceMode != null;
    internal static void Mark(string stage)
    {
        if (!trace) return;
        var p = System.Diagnostics.Process.GetCurrentProcess();
        Console.Error.WriteLine($"{stage,-14} {(DateTime.Now - p.StartTime).TotalMilliseconds,7:0} ms  cpu {p.TotalProcessorTime.TotalMilliseconds,6:0} ms");
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "ai") return AiCli.Main(args.Skip(1).ToArray());
        Mark("main");
        // Remembers which methods run at startup and compiles them on another core next time.
        try { Directory.CreateDirectory(Log.Folder); ProfileOptimization.SetProfileRoot(Log.Folder); ProfileOptimization.StartProfile("startup.prof"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Debug.WriteLine(ex); }
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        LoadTheme(app);
        L.Hook();
        Mark("theme");
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Write(e.Exception);
            e.Handled = true;
            Dialogs.Message("エラー", "操作を完了できませんでした。\n" + e.Exception.Message);
        };
        var w = new MainWindow();
        Mark("window");
        app.MainWindow = w;
        var file = args.FirstOrDefault(a => !a.StartsWith("/", StringComparison.Ordinal));
        bool show = args.Contains("/s") || file != null && System.IO.Path.GetExtension(file).StartsWith(".pps", StringComparison.OrdinalIgnoreCase);
        w.Open(Deck.New());
        Mark("deck");
        w.ContentRendered += (_, _) => { Mark("first paint"); if (trace) w.Dispatcher.BeginInvoke((Action)(() => { Mark("idle"); if (traceMode == "exit") w.Close(); }), DispatcherPriority.ApplicationIdle); };
        w.Show();
        Mark("show");
        w.Dispatcher.BeginInvoke((Action)(() =>
        {
            if (file != null) Ui.Guard(() => w.OpenPath(file));
            else if (args.Length == 0) Ui.Guard(() => w.Recover());
            if (show) w.StartShow();
        }), DispatcherPriority.ContextIdle);
        app.Run();
        return 0;
    }

    public static void LoadTheme(Application app) => app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/karuslide;component/UI/Theme.xaml") });
}
