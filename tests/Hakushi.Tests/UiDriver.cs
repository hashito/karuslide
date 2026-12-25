using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Hakushi.Tests;

/// <summary>
/// Drives the real window off screen from a script and takes pictures of it. One command per line:
/// open FILE | click NAME | shot NAME | go N | sel N,N | edit N | type TEXT | pane ID | size W,H | wait MS | save FILE | tool ID | drag X,Y,X,Y
/// </summary>
static class UiDriver
{
    public static int Run(string script, string dir)
    {
        Directory.CreateDirectory(dir);
        Log.Folder = Path.Combine(dir, "data");
        L.Lang = Environment.GetEnvironmentVariable("KARUSLIDE_LANG") ?? "ja";
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Hakushi.Program.LoadTheme(app);
        L.Hook();
        int bad = 0;
        app.DispatcherUnhandledException += (_, e) => { bad++; Console.WriteLine("ERROR " + e.Exception); e.Handled = true; };
        var w = new MainWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -9000, Top = -9000, ShowActivated = false, ShowInTaskbar = false };
        w.Open(Deck.New());
        w.Show();
        app.Dispatcher.BeginInvoke((Action)(async () =>
        {
            foreach (var l in File.ReadAllLines(script).Where(l => l.Trim().Length > 0 && l[0] != '#'))
            {
                var p = l.Split(new[] { ' ' }, 2);
                _ = app.Dispatcher.BeginInvoke((Action)(() => { try { Do(w, p[0], p.Length > 1 ? p[1] : "", dir); } catch (Exception ex) { bad++; Console.WriteLine($"FAIL {l}: {ex}"); } }));
                await Task.Delay(p[0] == "wait" ? int.Parse(p[1], X.Inv) : 60);
                await Task.WhenAny(app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle).Task, Task.Delay(3000));
            }
            Console.WriteLine($"{bad} errors");
            Environment.Exit(bad == 0 ? 0 : 1);
        }), DispatcherPriority.ContextIdle);
        var main = System.Threading.Thread.CurrentThread;
        // a stuck window prints where the UI thread is instead of waiting for the outer timeout
        if ((Environment.GetEnvironmentVariable("WATCHDOG") ?? "100000") is string wd)
            new System.Threading.Thread(() =>
            {
                System.Threading.Thread.Sleep(int.Parse(wd, X.Inv));
#pragma warning disable CS0618
                main.Suspend(); try { Console.WriteLine("STUCK " + new System.Diagnostics.StackTrace(main, false)); } finally { main.Resume(); }
#pragma warning restore CS0618
                Environment.Exit(3);
            })
            { IsBackground = true }.Start();
        app.Run();
        return bad;
    }

    static readonly int start = Environment.TickCount;

    static void Do(MainWindow w, string cmd, string a, string dir)
    {
        var e = w.Ed; double[] Nums() => a.Split(',').Select(x => double.Parse(x, X.Inv)).ToArray();
        switch (cmd)
        {
            case "open": w.OpenPath(a); break;
            case "save": e.Deck.SaveTo(a); break;
            case "click": Click(a); break;
            case "shot": Shot(w, Path.Combine(dir, a + ".png")); break;
            case "go": e.Go(int.Parse(a, X.Inv) - 1); break;
            case "sel": e.EndText(); e.Select((System.Xml.Linq.XElement)null); foreach (var n in Nums()) e.Toggle(Shp.Children(e.Tree).ElementAt((int)n)); break;
            case "edit": e.BeginText(Shp.Children(e.Tree).ElementAt(int.Parse(a, X.Inv))); break;
            case "type": e.Type(e.Start, e.Len, a, false); w.Canvas.SyncText(); break;
            case "pane": w.Pane(a, true); break;
            case "size": w.Width = Nums()[0]; w.Height = Nums()[1]; break;
            case "tool": w.Canvas.Tool = a; break;
            case "time": Console.WriteLine($"{a}: {Environment.TickCount - start} ms, cpu {System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds:0} ms"); break;
            case "esc": foreach (var s in Sources().ToList()) if (s.RootVisual is FrameworkElement r && r.Parent is Popup p) p.IsOpen = false; break;
            case "kind": e.EndText(); for (int si = 0; si < e.Slides.Count && !Editor.All(e.Tree).Any(Pick); si++) e.Go(si); e.Select(Editor.All(e.Tree).First(Pick)); bool Pick(System.Xml.Linq.XElement s) => (a == "media" ? Shp.Media(s) != null : a == "chart" ? Shp.ChartRel(s) != null : a == "table" ? Shp.Table(s) != null : a == "diagram" ? Diagram.Source(s) != null : Shp.Kind(s) == a); break;
            case "show": SlideShow.Park = new Point(-9000, -9000); SlideShow.Run(e, int.Parse(a, X.Inv) - 1); break;
            case "present": SlideShow.Park = new Point(-9000, -9000); SlideShow.Run(e, int.Parse(a, X.Inv) - 1, presenter: true); break;
            case "rehearse": SlideShow.Park = new Point(-9000, -9000); SlideShow.Run(e, 0, rehearse: true); break;
            case "next": SlideShow.Current.Player.Next(); break;
            case "prev": SlideShow.Current.Player.Prev(); break;
            case "end": SlideShow.Current.Close(); break;
            case "wins": int k = 0; foreach (Window x in Application.Current.Windows) if (x.IsVisible && x != w) { var b = new RenderTargetBitmap((int)x.ActualWidth, (int)x.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(x); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(Path.Combine(dir, a + k++ + ".png")); enc.Save(f); } break;
            case "drag": case "cdrag": case "sdrag": w.Canvas.Script(new Point(Nums()[0], Nums()[1]), new Point(Nums()[2], Nums()[3]), cmd[0] == 'c' ? System.Windows.Input.ModifierKeys.Control : cmd[0] == 's' ? System.Windows.Input.ModifierKeys.Shift : 0); break;
            case "at": case "dbl": w.Canvas.Script(new Point(Nums()[0], Nums()[1]), null, 0, cmd == "dbl" ? 2 : 1); break;
            case "key": var q = a.Split('+'); w.Canvas.Script((System.Windows.Input.Key)Enum.Parse(typeof(System.Windows.Input.Key), q[q.Length - 1]), q.Contains("ctrl"), q.Contains("shift")); break;
            case "print": Console.WriteLine(a + ": " + string.Join(" | ", Shp.Children(e.Tree).Select(x => { var b = Shp.GetBox(x, e.Ctx); return (e.Sel.Contains(x) ? "*" : "") + FormattableString.Invariant($"{x.Name.LocalName} {b.X:0},{b.Y:0} {b.W:0}x{b.H:0} r{b.Rot:0} '{Txt.Plain(Shp.TxBody(x) ?? new System.Xml.Linq.XElement("x"))}'"); }))); break;
            case "dump": File.AppendAllLines(Path.Combine(dir, "dump.txt"), new[] { "## " + a }.Concat(Sources().SelectMany(x => Walk(x.RootVisual)).OfType<FrameworkElement>().Where(b => b.IsVisible && (b is ButtonBase or MenuItem or ComboBox or TextBox)).Select(b => { var n = AutomationProperties.GetName(b); var t = TextOf(b).Replace("\n", " "); var tip = b.ToolTip as string; return string.Join(" / ", new[] { n, t, tip }.Where(z => !string.IsNullOrWhiteSpace(z)).Distinct()); }).Where(z => z.Length > 0).Distinct())); break;
            case "undo": e.Undo(); break;
            case "ask": w.Ask(a); break;
            case "drawer": w.Toolbox(a); break;
            case "wait": break;
            default: throw new ArgumentException(cmd);
        }
    }

    static IEnumerable<HwndSource> Sources() => PresentationSource.CurrentSources.OfType<HwndSource>().Where(s => s.RootVisual is UIElement { IsVisible: true });

    static IEnumerable<DependencyObject> Walk(DependencyObject o)
    {
        yield return o;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) foreach (var x in Walk(VisualTreeHelper.GetChild(o, i))) yield return x;
    }

    static string TextOf(DependencyObject o) => string.Concat(Walk(o).OfType<TextBlock>().Select(t => t.Text));

    static void Click(string name)
    {
        // the newest window first, so that popups and dialogs win
        foreach (var s in Sources().Reverse())
            foreach (var b in Walk(s.RootVisual).OfType<FrameworkElement>().Where(b => b is ButtonBase or MenuItem && b.IsVisible))
            {
                var n = AutomationProperties.GetName(b); var t = TextOf(b).Replace("\n", " ");
                if (n != name && t != name && (b.ToolTip as string)?.Split('(')[0].Trim() != name) continue;
                if (!b.IsEnabled) throw new InvalidOperationException(name + " is disabled");
                var peer = UIElementAutomationPeer.CreatePeerForElement(b);
                if (peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider i) i.Invoke();
                else if (peer.GetPattern(PatternInterface.Toggle) is IToggleProvider g) g.Toggle();
                else if (peer.GetPattern(PatternInterface.ExpandCollapse) is IExpandCollapseProvider x) x.Expand();
                return;
            }
        throw new InvalidOperationException("not found: " + name);
    }

    static void Shot(Window w, string file)
    {
        var l = Sources().Select(s => { s.CompositionTarget.ToString(); var r = (FrameworkElement)s.RootVisual; var m = s.CompositionTarget.TransformToDevice; var at = r.PointToScreen(new Point()); return (Root: r, At: new Point(at.X / m.M11, at.Y / m.M22)); }).ToList();
        var main = (FrameworkElement)w.Content; var o = l.First(x => x.Root == w).At;
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle(Brushes.White, null, new Rect(0, 0, w.ActualWidth, w.ActualHeight));
            foreach (var x in l.OrderBy(x => x.Root == w ? 0 : 1))
            {
                if (x.Root.ActualWidth < 1) continue;
                var b = new RenderTargetBitmap((int)Math.Ceiling(x.Root.ActualWidth), (int)Math.Ceiling(x.Root.ActualHeight), 96, 96, PixelFormats.Pbgra32); b.Render(x.Root);
                var r = new Rect(x.At.X - o.X, x.At.Y - o.Y, b.Width, b.Height);
                if (r.X > w.ActualWidth - 20 || r.Y > w.ActualHeight - 20 || r.Right < 20 || r.Bottom < 20) r.Location = new Point(Math.Max(0, w.ActualWidth / 2 - r.Width / 2), 128);
                if (x.Root != w) d.DrawRectangle(null, new Pen(Brushes.Silver, 1), r);
                d.DrawImage(b, r);
            }
        }
        var res = new RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, PixelFormats.Pbgra32); res.Render(v);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(res));
        using var f = File.Create(file); e.Save(f);
    }
}
