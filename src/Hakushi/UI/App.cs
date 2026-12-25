namespace Hakushi;

/// <summary>The name of the application and where it keeps its data.</summary>
static class App
{
    public const string Japanese = "かるスライド";
    public const string English = "Karu Slide";
    /// <summary>The name in the screen language.</summary>
    public static string Name => L.Ja ? Japanese : English;
    /// <summary>Folder name under %LOCALAPPDATA% and %TEMP%.</summary>
    public const string Folder = "KaruSlide";
    /// <summary>The folder used before the rename (白紙 / Hakushi).</summary>
    public const string OldFolder = "Hakushi";

    public static string Version => typeof(App).Assembly.GetName().Version is System.Version v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

    /// <summary>
    /// %LOCALAPPDATA%\KaruSlide. On the first run after the rename the settings and recovery files of
    /// %LOCALAPPDATA%\Hakushi are copied over; the old folder is left as it is.
    /// </summary>
    public static string DataFolder()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var dir = System.IO.Path.Combine(root, Folder);
        try { Migrate(System.IO.Path.Combine(root, OldFolder), dir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { System.Diagnostics.Debug.WriteLine(ex); }
        return dir;
    }

    /// <summary>Copies settings.txt and recovery\* from an old data folder when the new one has no settings yet.</summary>
    internal static bool Migrate(string from, string to)
    {
        var settings = System.IO.Path.Combine(to, "settings.txt");
        var old = System.IO.Path.Combine(from, "settings.txt");
        if (File.Exists(settings) || !Directory.Exists(from)) return false;
        Directory.CreateDirectory(to);
        if (File.Exists(old)) File.Copy(old, settings, false);
        var rec = System.IO.Path.Combine(from, "recovery");
        if (Directory.Exists(rec))
        {
            var dest = System.IO.Path.Combine(to, "recovery");
            Directory.CreateDirectory(dest);
            foreach (var f in Directory.GetFiles(rec)) { var t = System.IO.Path.Combine(dest, System.IO.Path.GetFileName(f)); if (!File.Exists(t)) File.Copy(f, t, false); }
        }
        if (!File.Exists(settings)) File.WriteAllText(settings, "");
        return true;
    }
}
