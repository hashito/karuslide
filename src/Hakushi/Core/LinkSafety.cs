namespace Hakushi;

/// <summary>
/// Decides what may happen to an address that comes from a file. A presentation is untrusted input:
/// a link must never start a program without the person seeing it, and a linked file must never reach out to another machine on its own.
/// </summary>
static class LinkSafety
{
    public enum Verdict { Open, Ask, Block }

    /// <summary>Extensions that run code when the shell opens them.</summary>
    static readonly HashSet<string> Runnable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta", ".scr", ".pif", ".cpl", ".msi", ".msp", ".msc",
        ".lnk", ".url", ".reg", ".jar", ".dll", ".application", ".appref-ms", ".gadget", ".inf", ".scf", ".settingcontent-ms", ".library-ms", ".diagcab", ".chm", ".xll", ".ppam", ".xlam",
    };

    /// <summary>Schemes that have been used to run code through a link.</summary>
    static readonly HashSet<string> BadSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "javascript", "vbscript", "ms-msdt", "search-ms", "search", "ms-officecmd", "ms-word", "ms-excel", "ms-powerpoint", "ms-cxh", "ms-cxh-full", "ms-appinstaller", "shell", "res", "mk", "its", "ms-its", "hcp", "ldap", "jar",
    };

    /// <summary>Media types that are written out for the player.</summary>
    static readonly HashSet<string> Media = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mpg", ".mpeg", ".mkv", ".webm", ".asf", ".3gp", ".mp3", ".m4a", ".aac", ".wav", ".wma", ".mid", ".midi", ".aif", ".aiff", ".flac", ".ogg",
    };

    public static Verdict Check(Uri u)
    {
        if (u == null || !u.IsAbsoluteUri) return Verdict.Block;
        if (BadSchemes.Contains(u.Scheme)) return Verdict.Block;
        if (u.Scheme is "http" or "https") return Runnable.Contains(Ext(u.AbsolutePath)) ? Verdict.Ask : Verdict.Open;
        if (u.Scheme == "mailto") return Verdict.Open;
        if (u.IsFile) return Runnable.Contains(Ext(u.LocalPath)) ? Verdict.Block : Verdict.Ask;
        return Verdict.Ask;
    }

    /// <summary>A linked media file that may be read without asking: local, not on another machine.</summary>
    public static bool LocalFile(Uri u) => u != null && u.IsAbsoluteUri && u.IsFile && !u.IsUnc && !u.LocalPath.StartsWith(@"\\", StringComparison.Ordinal);

    /// <summary>The extension to give an embedded media part on disk.</summary>
    public static string MediaExt(string partName) { var e = Ext(partName); return Media.Contains(e) ? e : ".bin"; }

    static string Ext(string path) { try { return System.IO.Path.GetExtension(path.TrimEnd('.', ' ')) ?? ""; } catch (ArgumentException) { return ""; } }
}
