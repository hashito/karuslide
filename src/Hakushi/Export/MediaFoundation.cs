using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace Hakushi;

/// <summary>The few Media Foundation calls needed to write and read video, made through the vtable.</summary>
static class MF
{
    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr t);
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IntPtr a, int n);
    [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int size, out IntPtr b);
    [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr s);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] public static extern int MFCreateSinkWriterFromURL(string url, IntPtr stream, IntPtr attr, out IntPtr w);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] public static extern int MFCreateSourceReaderFromURL(string url, IntPtr attr, out IntPtr r);

    delegate int D0(IntPtr o);
    delegate int DI(IntPtr o, int a);
    delegate int DP(IntPtr o, IntPtr a);
    delegate int DL(IntPtr o, long a);
    delegate int DIP(IntPtr o, int a, IntPtr b);
    delegate int DOP(IntPtr o, out IntPtr a);
    delegate int DGI(IntPtr o, ref Guid g, int v);
    delegate int DGL(IntPtr o, ref Guid g, long v);
    delegate int DGG(IntPtr o, ref Guid g, ref Guid v);
    delegate int DGOI(IntPtr o, ref Guid g, out int v);
    delegate int DGOL(IntPtr o, ref Guid g, out long v);
    delegate int DAdd(IntPtr o, IntPtr t, out int i);
    delegate int DInput(IntPtr o, int i, IntPtr t, IntPtr enc);
    delegate int DLock(IntPtr o, out IntPtr p, out int max, out int len);
    delegate int DType(IntPtr o, int i, out IntPtr t);
    delegate int DRead(IntPtr o, int stream, int flags, out int actual, out int outFlags, out long time, out IntPtr sample);
    delegate int DSel(IntPtr o, int i, bool on);

    static T F<T>(IntPtr o, int slot) => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size));
    public static void Ok(int hr) { if (hr < 0) throw new InvalidOperationException($"動画の処理に失敗しました (0x{hr:X8})。", Marshal.GetExceptionForHR(hr)); }

    static Guid Id(string s) => new(s);
    static Guid Fcc(uint v) => new(v, 0, 0x10, 0x80, 0, 0, 0xAA, 0, 0x38, 0x9B, 0x71);
    public static readonly Guid Major = Id("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = Id("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), Bitrate = Id("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Interlace = Id("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), FrameSize = Id("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = Id("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"), Par = Id("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Stride = Id("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
        Channels = Id("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Rate = Id("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Bits = Id("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), Align = Id("322de230-9eeb-43bd-ab7a-ff412251541d"), Bytes = Id("1aab75c8-cfef-451c-ab95-ac034b8e1731"), Processing = Id("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"), NoThrottle = Id("08b845d8-2b74-4afe-9d53-be16d2d5ae4f");
    public static readonly Guid Video = Fcc(0x73646976), Audio = Fcc(0x73647561), H264 = Fcc(0x34363248), Rgb32 = Fcc(22), Pcm = Fcc(1), Aac = Fcc(0x1610);

    static bool started;
    public static void Start() { if (!started) { Ok(MFStartup(0x20070, 0)); started = true; } }

    public static IntPtr Type(Guid major, Guid sub) { Ok(MFCreateMediaType(out var t)); Set(t, Major, major); Set(t, Sub, sub); return t; }
    public static IntPtr Attributes(Guid flag) { Ok(MFCreateAttributes(out var a, 2)); Set(a, flag, 1); return a; }
    public static void Set(IntPtr a, Guid k, int v) => Ok(F<DGI>(a, 21)(a, ref k, v));
    public static void Set(IntPtr a, Guid k, int hi, int lo) => Ok(F<DGL>(a, 22)(a, ref k, ((long)hi << 32) | (uint)lo));
    public static void Set(IntPtr a, Guid k, Guid v) => Ok(F<DGG>(a, 24)(a, ref k, ref v));
    public static int Get(IntPtr a, Guid k, int def) => F<DGOI>(a, 7)(a, ref k, out var v) >= 0 ? v : def;
    public static long GetLong(IntPtr a, Guid k) => F<DGOL>(a, 8)(a, ref k, out var v) >= 0 ? v : 0;
    public static void Release(IntPtr p) { if (p != IntPtr.Zero) Marshal.Release(p); }

    public static IntPtr Sample(byte[] data, int len, long time, long dur)
    {
        Ok(MFCreateMemoryBuffer(len, out var b));
        Ok(F<DLock>(b, 3)(b, out var p, out _, out _));
        Marshal.Copy(data, 0, p, len);
        Ok(F<D0>(b, 4)(b)); Ok(F<DI>(b, 6)(b, len));
        Ok(MFCreateSample(out var s));
        Ok(F<DP>(s, 42)(s, b)); Ok(F<DL>(s, 36)(s, time)); Ok(F<DL>(s, 38)(s, dur));
        Release(b);
        return s;
    }

    public static byte[] Data(IntPtr sample)
    {
        Ok(F<DOP>(sample, 41)(sample, out var b));
        Ok(F<DLock>(b, 3)(b, out var p, out _, out var len));
        var d = new byte[len]; Marshal.Copy(p, d, 0, len);
        F<D0>(b, 4)(b); Release(b);
        return d;
    }

    public static int AddStream(IntPtr w, IntPtr t) { Ok(F<DAdd>(w, 3)(w, t, out var i)); return i; }
    public static void SetInput(IntPtr w, int i, IntPtr t) => Ok(F<DInput>(w, 4)(w, i, t, IntPtr.Zero));
    public static void Begin(IntPtr w) => Ok(F<D0>(w, 5)(w));
    public static void Write(IntPtr w, int i, IntPtr s) { int hr = F<DIP>(w, 6)(w, i, s); Release(s); Ok(hr); }
    public static void End(IntPtr w) => Ok(F<D0>(w, 11)(w));

    public static int Select(IntPtr r, int i, bool on) => F<DSel>(r, 4)(r, i, on);
    public static IntPtr CurrentType(IntPtr r, int i) => F<DType>(r, 6)(r, i, out var t) >= 0 ? t : IntPtr.Zero;
    public static int SetCurrentType(IntPtr r, int i, IntPtr t) => F<DInput>(r, 7)(r, i, IntPtr.Zero, t);
    public static bool Read(IntPtr r, int i, out long time, out IntPtr sample) { Ok(F<DRead>(r, 9)(r, i, 0, out _, out var f, out time, out sample)); return (f & 3) == 0; }
}

/// <summary>Writes H.264 video with an optional sound track.</summary>
sealed class Mp4Writer : IDisposable
{
    readonly IntPtr w;
    readonly int video, audio = -1, width, height;
    readonly double fps;
    long frame;
    const int SampleRate = 44100;

    public Mp4Writer(string path, int width, int height, double fps, bool sound, int bitrate = 0)
    {
        this.width = width; this.height = height; this.fps = fps;
        MF.Start();
        var at = MF.Attributes(MF.NoThrottle);
        try { MF.Ok(MF.MFCreateSinkWriterFromURL(path, IntPtr.Zero, at, out w)); } finally { MF.Release(at); }
        void Common(IntPtr t) { MF.Set(t, MF.Interlace, 2); MF.Set(t, MF.FrameSize, width, height); MF.Set(t, MF.FrameRate, (int)Math.Round(fps * 1000), 1000); MF.Set(t, MF.Par, 1, 1); }
        var o = MF.Type(MF.Video, MF.H264); Common(o); MF.Set(o, MF.Bitrate, bitrate > 0 ? bitrate : (int)Math.Max(1.5e6, width * (double)height * fps * .09));
        var i = MF.Type(MF.Video, MF.Rgb32); Common(i); MF.Set(i, MF.Stride, width * 4);
        video = MF.AddStream(w, o); MF.SetInput(w, video, i); MF.Release(o); MF.Release(i);
        if (sound)
        {
            void Pcm(IntPtr t) { MF.Set(t, MF.Channels, 2); MF.Set(t, MF.Rate, SampleRate); MF.Set(t, MF.Bits, 16); }
            var ao = MF.Type(MF.Audio, MF.Aac); Pcm(ao); MF.Set(ao, MF.Bytes, 20000);
            var ai = MF.Type(MF.Audio, MF.Pcm); Pcm(ai); MF.Set(ai, MF.Align, 4); MF.Set(ai, MF.Bytes, SampleRate * 4);
            audio = MF.AddStream(w, ao); MF.SetInput(w, audio, ai); MF.Release(ao); MF.Release(ai);
        }
        MF.Begin(w);
    }

    public void Frame(byte[] bgra)
    {
        long t0 = (long)(frame * 1e7 / fps), t1 = (long)((frame + 1) * 1e7 / fps);
        frame++;
        MF.Write(w, video, MF.Sample(bgra, width * height * 4, t0, t1 - t0));
    }

    /// <summary>Interleaved stereo samples at 44.1 kHz for the whole film.</summary>
    public void Sound(short[] pcm)
    {
        if (audio < 0) return;
        int n = SampleRate / 2 * 2;
        var buf = new byte[n * 2];
        for (int i = 0; i < pcm.Length; i += n)
        {
            int c = Math.Min(n, pcm.Length - i);
            Buffer.BlockCopy(pcm, i * 2, buf, 0, c * 2);
            MF.Write(w, audio, MF.Sample(buf, c * 2, (long)(i / 2 * 1e7 / SampleRate), (long)(c / 2 * 1e7 / SampleRate)));
        }
    }

    public void Finish() => MF.End(w);
    public void Dispose() => MF.Release(w);
}

/// <summary>Decodes sound completely or pictures one after another.</summary>
sealed class MediaReader : IDisposable
{
    const int FirstVideo = unchecked((int)0xFFFFFFFC), FirstAudio = unchecked((int)0xFFFFFFFD), All = unchecked((int)0xFFFFFFFE);
    readonly IntPtr r;
    int w, h, stride;
    byte[] last; long lastTime = -1; bool end;

    public MediaReader(string file)
    {
        MF.Start();
        var a = MF.Attributes(MF.Processing);
        try { MF.Ok(MF.MFCreateSourceReaderFromURL(file, a, out r)); } finally { MF.Release(a); }
        MF.Select(r, All, false);
    }

    /// <summary>All sound as stereo at 44.1 kHz, or null when there is none.</summary>
    public short[] Sound()
    {
        if (MF.Select(r, FirstAudio, true) < 0) return null;
        var t = MF.Type(MF.Audio, MF.Pcm); MF.Set(t, MF.Bits, 16);
        int hr = MF.SetCurrentType(r, FirstAudio, t); MF.Release(t);
        if (hr < 0) return null;
        var c = MF.CurrentType(r, FirstAudio);
        int ch = MF.Get(c, MF.Channels, 2), rate = MF.Get(c, MF.Rate, 44100), bits = MF.Get(c, MF.Bits, 16);
        MF.Release(c);
        if (bits != 16) return null;
        using var ms = new MemoryStream();
        while (MF.Read(r, FirstAudio, out _, out var s)) if (s != IntPtr.Zero) { var d = MF.Data(s); ms.Write(d, 0, d.Length); MF.Release(s); }
        MF.Select(r, FirstAudio, false);
        var raw = ms.ToArray();
        int n = raw.Length / 2 / ch, m = (int)((long)n * 44100 / rate);
        short At(int i, int k) => BitConverter.ToInt16(raw, (Math.Min(i, n - 1) * ch + Math.Min(k, ch - 1)) * 2);
        var res = new short[m * 2];
        for (int i = 0; i < m; i++) { double x = (double)i * rate / 44100; int j = (int)x; double f = x - j; for (int k = 0; k < 2; k++) res[i * 2 + k] = (short)(At(j, k) * (1 - f) + At(j + 1, k) * f); }
        return res;
    }

    public bool OpenVideo()
    {
        if (MF.Select(r, FirstVideo, true) < 0) return false;
        var t = MF.Type(MF.Video, MF.Rgb32);
        int hr = MF.SetCurrentType(r, FirstVideo, t); MF.Release(t);
        if (hr < 0) return false;
        var c = MF.CurrentType(r, FirstVideo);
        long s = MF.GetLong(c, MF.FrameSize); w = (int)(s >> 32); h = (int)(s & 0xFFFFFFFF); stride = MF.Get(c, MF.Stride, w * 4);
        MF.Release(c);
        return w > 0 && h > 0;
    }

    /// <summary>The picture at a time. Times must not go backwards.</summary>
    public BitmapSource Picture(double seconds)
    {
        long want = (long)(seconds * 1e7);
        while (!end && lastTime < want)
        {
            if (!MF.Read(r, FirstVideo, out var t, out var s)) { end = true; break; }
            if (s == IntPtr.Zero) continue;
            last = MF.Data(s); lastTime = t; MF.Release(s);
        }
        if (last == null) return null;
        int st = Math.Abs(stride) >= w * 4 ? Math.Abs(stride) : w * 4;
        var d = last;
        if (stride < 0) { d = new byte[st * h]; for (int y = 0; y < h; y++) Buffer.BlockCopy(last, (h - 1 - y) * st, d, y * st, st); }
        var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, d, st);
        b.Freeze();
        return b;
    }

    public void Dispose() => MF.Release(r);
}

/// <summary>Plain PCM WAV files, read without Media Foundation, which now and then returned silence for them.</summary>
static class Wav
{
    /// <summary>Interleaved stereo at 44.1 kHz, or null when the file is not 8/16-bit PCM.</summary>
    public static short[] Read(string file)
    {
        if (!string.Equals(Path.GetExtension(file), ".wav", StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) return null;
        var b = File.ReadAllBytes(file);
        if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE") return null;
        int ch = 0, rate = 0, bits = 0, at = 12;
        while (at + 8 <= b.Length)
        {
            string id = Encoding.ASCII.GetString(b, at, 4);
            int len = BitConverter.ToInt32(b, at + 4), body = at + 8;
            if (len < 0 || body + len > b.Length) len = b.Length - body;
            if (id == "fmt ")
            {
                if (BitConverter.ToInt16(b, body) != 1) return null;
                ch = BitConverter.ToInt16(b, body + 2); rate = BitConverter.ToInt32(b, body + 4); bits = BitConverter.ToInt16(b, body + 14);
            }
            else if (id == "data")
            {
                if (ch < 1 || rate < 1 || bits is not (8 or 16)) return null;
                int bytes = bits / 8, frames = len / (bytes * ch);
                double Sample(int frame, int c) { int i = body + (frame * ch + Math.Min(c, ch - 1)) * bytes; return bits == 16 ? BitConverter.ToInt16(b, i) : (b[i] - 128) * 256; }
                int outFrames = (int)((long)frames * 44100 / rate);
                var res = new short[outFrames * 2];
                for (int o = 0; o < outFrames; o++)
                {
                    double pos = o * (double)rate / 44100; int k = (int)pos; double t = pos - k; int k2 = Math.Min(frames - 1, k + 1);
                    for (int c = 0; c < 2; c++) res[o * 2 + c] = (short)Math.Round(Sample(k, c) * (1 - t) + Sample(k2, c) * t);
                }
                return res;
            }
            at = body + len + (len & 1);
        }
        return null;
    }
}

