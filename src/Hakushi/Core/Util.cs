global using System;
global using System.Collections.Generic;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Text;
global using System.Windows;
global using System.Windows.Media;
global using System.Xml.Linq;

namespace Hakushi;

/// <summary>XML namespaces used by PresentationML packages.</summary>
static class N
{
    public static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    public static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    public static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public static readonly XNamespace C = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    public static readonly XNamespace MC = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    public static readonly XNamespace M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    public static readonly XNamespace A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    public static readonly XNamespace P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    public static readonly XNamespace P15 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    public static readonly XNamespace P159 = "http://schemas.microsoft.com/office/powerpoint/2015/09/main";
    public static readonly XNamespace P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    public static readonly XNamespace DSP = "http://schemas.microsoft.com/office/drawing/2008/diagram";
    public static readonly XNamespace DGM = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    public static readonly XNamespace SVG = "http://schemas.microsoft.com/office/drawing/2016/SVG/main";
    public static readonly XNamespace PR = "http://schemas.openxmlformats.org/package/2006/relationships";
    public static readonly XNamespace CT = "http://schemas.openxmlformats.org/package/2006/content-types";
    public const string RT = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    public const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
}

static class X
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public const double Emu = 9525.0;

    public static string Str(this XElement e, string attr) => (string)e?.Attribute(attr);
    public static string Str(this XElement e, XName attr) => (string)e?.Attribute(attr);

    public static double Num(this XElement e, string attr, double def = 0)
    {
        var s = (string)e?.Attribute(attr);
        if (s == null) return def;
        if (s.EndsWith("%", StringComparison.Ordinal) && double.TryParse(s.TrimEnd('%'), NumberStyles.Float, Inv, out var p)) return p * 1000;
        return double.TryParse(s, NumberStyles.Float, Inv, out var v) ? v : def;
    }

    public static int Int(this XElement e, string attr, int def = 0) => (int)Num(e, attr, def);

    public static bool Bool(this XElement e, string attr, bool def = false)
    {
        var s = (string)e?.Attribute(attr);
        return s == null ? def : s == "1" || s == "true" || s == "on";
    }

    /// <summary>EMU attribute converted to device independent pixels.</summary>
    public static double Px(this XElement e, string attr, double defPx = 0) => e?.Attribute(attr) == null ? defPx : Num(e, attr) / Emu;

    public static long ToEmu(double px) => (long)Math.Round(px * Emu);
    public static string S(double v) => v.ToString("0.######", Inv);
    public static string S(long v) => v.ToString(Inv);

    public static XElement El(this XElement e, XName name) => e?.Element(name);

    /// <summary>Walks child elements by name and returns null when any is missing.</summary>
    public static XElement At(this XElement e, params XName[] path)
    {
        foreach (var n in path) { if (e == null) return null; e = e.Element(n); }
        return e;
    }

    public static XElement Set(this XElement e, string attr, object value)
    {
        if (value is double d) value = S(d);
        else if (value is bool b) value = b ? "1" : "0";
        e.SetAttributeValue(attr, value);
        return e;
    }

    /// <summary>Gets or creates a child, honouring the schema order supplied.</summary>
    public static XElement Child(this XElement parent, XName name, string[] order)
    {
        var c = parent.Element(name);
        if (c != null) return c;
        c = new XElement(name);
        InsertOrdered(parent, c, order);
        return c;
    }

    public static void InsertOrdered(XElement parent, XElement child, string[] order)
    {
        int idx = Array.IndexOf(order, child.Name.LocalName);
        if (idx < 0) { parent.Add(child); return; }
        foreach (var e in parent.Elements())
        {
            int i = Array.IndexOf(order, e.Name.LocalName);
            if (i > idx) { e.AddBeforeSelf(child); return; }
        }
        parent.Add(child);
    }

    public static readonly string[] SpPrOrder = { "xfrm", "custGeom", "prstGeom", "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill", "ln", "effectLst", "effectDag", "scene3d", "sp3d", "extLst" };
    public static readonly string[] RPrOrder = { "ln", "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill", "effectLst", "effectDag", "highlight", "uLnTx", "uLn", "uFillTx", "uFill", "latin", "ea", "cs", "sym", "hlinkClick", "hlinkMouseOver", "rtl", "extLst" };
    public static readonly string[] PPrOrder = { "lnSpc", "spcBef", "spcAft", "buClrTx", "buClr", "buSzTx", "buSzPct", "buSzPts", "buFontTx", "buFont", "buNone", "buAutoNum", "buChar", "buBlip", "tabLst", "defRPr", "extLst" };
    public static readonly string[] LnOrder = { "noFill", "solidFill", "gradFill", "pattFill", "prstDash", "custDash", "round", "bevel", "miter", "headEnd", "tailEnd", "extLst" };
    public static readonly string[] EffOrder = { "blur", "fillOverlay", "glow", "innerShdw", "outerShdw", "prstShdw", "reflection", "softEdge" };
    public static readonly string[] BodyPrOrder = { "prstTxWarp", "noAutofit", "normAutofit", "spAutoFit", "scene3d", "sp3d", "flatTx", "extLst" };
    public static readonly string[] SldOrder = { "cSld", "clrMap", "clrMapOvr", "sldLayoutIdLst", "AlternateContent", "transition", "timing", "hf", "txStyles", "extLst" };
    public static readonly string[] PresOrder = { "sldMasterIdLst", "notesMasterIdLst", "handoutMasterIdLst", "sldIdLst", "sldSz", "notesSz", "smartTags", "embeddedFontLst", "custShowLst", "photoAlbum", "custDataLst", "kinsoku", "defaultTextStyle", "modifyVerifier", "extLst" };
    public static readonly string[] Fills = { "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill" };

    public static XElement FillOf(XElement e) => e?.Elements().FirstOrDefault(x => Array.IndexOf(Fills, x.Name.LocalName) >= 0);

    public static void SetFill(XElement host, XElement fill, string[] order)
    {
        FillOf(host)?.Remove();
        if (fill != null) InsertOrdered(host, fill, order);
    }
}
