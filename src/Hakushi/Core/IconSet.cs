namespace Hakushi;

/// <summary>
/// The icons that can be put on a slide. All of them were drawn for this application as simple paths on a 24 x 24 grid
/// (no icon font and no third-party icon set), so they may be saved into documents freely.
/// </summary>
static class IconSet
{
    /// <summary>Fill: the outline is filled with the accent colour. Otherwise the path is drawn as a line.</summary>
    public sealed record Icon(string Id, string Label, string Group, string Path, bool Fill);

    const string O = "M12,3 A9,9 0 1 1 11.99,3Z";

    public static readonly Icon[] All =
    {
        new("home", "家", "よく使うもの", "M3,11 L12,3 21,11 V21 H14 V15 H10 V21 H3Z", true),
        new("person", "人", "よく使うもの", "M12,3 A4,4 0 1 1 11.99,3Z M4,21 C4,15.5 7.6,13 12,13 C16.4,13 20,15.5 20,21Z", true),
        new("star", "星", "よく使うもの", "M12,2.5 L14.8,8.6 21.5,9.3 16.5,13.8 17.9,20.5 12,17.1 6.1,20.5 7.5,13.8 2.5,9.3 9.2,8.6Z", true),
        new("heart", "ハート", "よく使うもの", "M12,21 C5,15.2 2,11.3 2,7.6 C2,4.6 4.4,2.5 7,2.5 C9,2.5 11,3.8 12,5.8 C13,3.8 15,2.5 17,2.5 C19.6,2.5 22,4.6 22,7.6 C22,11.3 19,15.2 12,21Z", true),
        new("check", "チェック", "よく使うもの", "M4,12.5 L9.5,18 20,6", false),
        new("cross", "バツ", "よく使うもの", "M5,5 L19,19 M19,5 L5,19", false),
        new("plus", "プラス", "よく使うもの", "M12,4 V20 M4,12 H20", false),
        new("warn", "注意", "よく使うもの", "M12,3 L22,20.5 H2Z M12,9.5 V14 M12,17 V17.6", false),
        new("idea", "電球", "ビジネス", "M12,2 C8,2 5,5 5,9 C5,12 7,13.5 8,15.5 V18 H16 V15.5 C17,13.5 19,12 19,9 C19,5 16,2 12,2Z M9,19.5 H15 V21 C15,21.6 14.6,22 14,22 H10 C9.4,22 9,21.6 9,21Z", true),
        new("chart", "棒グラフ", "ビジネス", "M3,19.5 H21 V21 H3Z M5,18 V11 H8.5 V18Z M10.25,18 V5 H13.75 V18Z M15.5,18 V8 H19 V18Z", true),
        new("trend", "上がる線", "ビジネス", "M3,17 L9,11 13,15 21,7 M15,7 H21 V13", false),
        new("target", "的", "ビジネス", O + " M12,7.5 A4.5,4.5 0 1 1 11.99,7.5Z M12,11 A1,1 0 1 1 11.99,11Z", false),
        new("flag", "旗", "ビジネス", "M5,2 H6.5 V22 H5Z M6.5,3 H19 L16,7.5 19,12 H6.5Z", true),
        new("doc", "書類", "ビジネス", "M6,2 H14 L19,7 V22 H6Z M14,2 V7 H19 M9,12 H16 M9,16 H16", false),
        new("calendar", "予定表", "ビジネス", "M3,5 H21 V21 H3Z M3,10 H21 M8,3 V7 M16,3 V7", false),
        new("clock", "時計", "ビジネス", O + " M12,7 V12 L15.5,14", false),
        new("mail", "手紙", "つながり", "M3,6 H21 V18 H3Z M3,6 L12,13 21,6", false),
        new("phone", "電話", "つながり", "M6.5,3 H9.5 L11,7.5 9,9 C10,11.5 12.5,14 15,15 L16.5,13 21,14.5 V17.5 C21,19.5 19.5,21 17.5,21 C9.5,21 3,14.5 3,6.5 C3,4.5 4.5,3 6.5,3Z", true),
        new("talk", "吹き出し", "つながり", "M4,4 H20 C21.1,4 22,4.9 22,6 V15 C22,16.1 21.1,17 20,17 H10 L5,21 V17 H4 C2.9,17 2,16.1 2,15 V6 C2,4.9 2.9,4 4,4Z", true),
        new("globe", "地球", "つながり", O + " M3,12 H21 M12,3 C9,6 9,18 12,21 M12,3 C15,6 15,18 12,21", false),
        new("pin", "場所", "つながり", "M12,2 C8,2 5,5 5,9 C5,14 12,22 12,22 C12,22 19,14 19,9 C19,5 16,2 12,2Z", true),
        new("lock", "錠", "つながり", "M6,10 H18 V21 H6Z M8,10 V7 C8,4.5 9.8,3 12,3 C14.2,3 16,4.5 16,7 V10 H14.3 V7 C14.3,5.6 13.3,4.7 12,4.7 C10.7,4.7 9.7,5.6 9.7,7 V10Z", true),
        new("arrow", "矢印", "形と自然", "M3,10 H14 V5 L21,12 14,19 V14 H3Z", true),
        new("cloud", "雲", "形と自然", "M7,19 C4.2,19 2,16.8 2,14 C2,11.5 3.8,9.4 6.2,9.1 C7,6.1 9.7,4 13,4 C16.7,4 19.7,6.9 20,10.6 C21.8,11.3 23,13 23,15 C23,17.2 21.2,19 19,19Z", true),
        new("sun", "太陽", "形と自然", "M12,8 A4,4 0 1 1 11.99,8Z M12,2 V4.5 M12,19.5 V22 M2,12 H4.5 M19.5,12 H22 M4.9,4.9 L6.7,6.7 M17.3,17.3 L19.1,19.1 M4.9,19.1 L6.7,17.3 M17.3,6.7 L19.1,4.9", false),
        new("book", "本", "形と自然", "M3,5 C6,4 9,4 12,6 C15,4 18,4 21,5 V19 C18,18 15,18 12,20 C9,18 6,18 3,19Z M12,6 V20", false),
        new("cart", "かご", "形と自然", "M2,4 H5 L7.5,15 H18 L20.5,7 H6 M9,19.5 A1.5,1.5 0 1 1 8.99,19.5Z M17,19.5 A1.5,1.5 0 1 1 16.99,19.5Z", false),
        new("note", "音符", "形と自然", "M9,7.6 V17.2 C9,19.3 7.5,21 5.7,21 C4,21 2.8,19.9 2.8,18.5 C2.8,16.8 4.4,15.4 6.2,15.4 C6.6,15.4 7,15.5 7.4,15.6 V4 L20,2 V15.2 C20,17.3 18.5,19 16.7,19 C15,19 13.8,17.9 13.8,16.5 C13.8,14.8 15.4,13.4 17.2,13.4 C17.6,13.4 18,13.5 18.4,13.6 V6 Z", true),
    };

    public static Icon Find(string id) => All.FirstOrDefault(i => i.Id == id || i.Label == id);

    public static Geometry Geometry(Icon i) => System.Windows.Media.Geometry.Parse(i.Path);
}
