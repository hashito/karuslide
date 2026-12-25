using System;
using System.Linq;
using System.Reflection;

namespace Hakushi.Tests;

[AttributeUsage(AttributeTargets.Method)]
sealed class TestAttribute : Attribute { }

/// <summary>Tiny test runner so that the repository needs no packages.</summary>
static class Runner
{
    public static int RunAll(string filter)
    {
        int ok = 0, bad = 0;
        Log.Folder = System.IO.Path.Combine(Make.Dir, "data");
        Hakushi.Program.LoadTheme(new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown });
        L.Lang = Environment.GetEnvironmentVariable("KARUSLIDE_LANG") ?? "ja";
        L.Hook();
        // every run starts from the default settings
        Settings.Restore(new System.Collections.Generic.Dictionary<string, string>());
        foreach (var m in typeof(Runner).Assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)).Where(m => m.GetCustomAttribute<TestAttribute>() != null))
        {
            var name = m.DeclaringType.Name + "." + m.Name;
            if (name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
            try { m.Invoke(null, null); ok++; }
            catch (TargetInvocationException ex) { bad++; Console.WriteLine("FAIL " + name + ": " + ex.InnerException); }
        }
        Console.WriteLine($"{ok} passed, {bad} failed");
        return bad == 0 ? 0 : 1;
    }
}

static class Check
{
    public static void Equal<T>(T expected, T actual, string what = "") { if (!Equals(expected, actual)) throw new InvalidOperationException($"{what}: expected <{expected}> but got <{actual}>"); }
    public static void True(bool v, string what = "condition") { if (!v) throw new InvalidOperationException(what + " is false"); }
    public static void Near(double expected, double actual, double tol = .01, string what = "") { if (Math.Abs(expected - actual) > tol) throw new InvalidOperationException($"{what}: expected {expected} but got {actual}"); }
}
