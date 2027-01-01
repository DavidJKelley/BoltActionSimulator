using System.Runtime.InteropServices;

namespace BoltAction.App.Film;

/// <summary>
/// Writes pictures into an MP4 video (H.264) with Media Foundation, which is part of Windows. Editions of Windows without the media
/// features, such as N, cannot do it.
/// </summary>
public sealed unsafe class VideoFile : IDisposable
{
    [DllImport("mfplat.dll")] private static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] private static extern int MFShutdown();
    [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out nint type);
    [DllImport("mfplat.dll")] private static extern int MFCreateAttributes(out nint attributes, int size);
    [DllImport("mfplat.dll")] private static extern int MFCreateSample(out nint sample);
    [DllImport("mfplat.dll")] private static extern int MFCreateMemoryBuffer(int size, out nint buffer);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] private static extern int MFCreateSinkWriterFromURL(string url, nint stream, nint attributes, out nint writer);

    private static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), BitRate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e"),
        Interlace = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"), FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"), PixelShape = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"),
        Stride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"), Hardware = new("a634a91c-822b-41b9-a494-4de4643612b0"),
        Audio = new("73647561-0000-0010-8000-00aa00389b71"), Aac = new("00001610-0000-0010-8000-00aa00389b71"), Pcm = new("00000001-0000-0010-8000-00aa00389b71"),
        Channels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a"), Samples = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), Bits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"), Bytes = new("1aab75c8-cfef-451c-ab95-ac034b8e1731"), Block = new("322de230-9eeb-43bd-ab7a-ff412251541d"),
        Video = new("73646976-0000-0010-8000-00aa00389b71"), H264 = new("34363248-0000-0010-8000-00aa00389b71"), Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");

    private readonly int _width, _height, _rate, _soundRate;
    private nint _writer;
    private readonly int _stream, _sound = -1;
    private long _count, _heard;
    private bool _started;

    private static void* Method(nint o, int n) => (*(void***)o)[n];
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    private static void Release(ref nint o) { if (o != 0) ((delegate* unmanaged<nint, uint>)Method(o, 2))(o); o = 0; }
    private static void Set(nint a, in Guid key, int value) { fixed (Guid* k = &key) Check(((delegate* unmanaged<nint, Guid*, int, int>)Method(a, 21))(a, k, value)); }
    private static void Set(nint a, in Guid key, int high, int low) { fixed (Guid* k = &key) Check(((delegate* unmanaged<nint, Guid*, long, int>)Method(a, 22))(a, k, (long)high << 32 | (uint)low)); }
    private static void Set(nint a, in Guid key, in Guid value) { fixed (Guid* k = &key, v = &value) Check(((delegate* unmanaged<nint, Guid*, Guid*, int>)Method(a, 24))(a, k, v)); }

    /// <summary>Starts a file with a picture and a sound track.</summary>
    public VideoFile(string path, int width, int height, int rate, int bitsPerSecond, int soundRate)
    {
        (_width, _height, _rate, _soundRate) = (width, height, rate, soundRate);
        Check(MFStartup(0x20070, 1));
        _started = true;
        try
        {
            Check(MFCreateAttributes(out var how, 1));
            Set(how, Hardware, 1);
            var hr = MFCreateSinkWriterFromURL(path, 0, how, out _writer);
            Release(ref how);
            Check(hr);

            nint Type(in Guid format)
            {
                Check(MFCreateMediaType(out var type));
                Set(type, MajorType, Video);
                Set(type, Subtype, format);
                Set(type, Interlace, 2);
                Set(type, FrameSize, width, height);
                Set(type, FrameRate, rate, 1);
                Set(type, PixelShape, 1, 1);
                return type;
            }
            var target = Type(H264);
            Set(target, BitRate, bitsPerSecond);
            int stream;
            Check(((delegate* unmanaged<nint, nint, int*, int>)Method(_writer, 3))(_writer, target, &stream));
            _stream = stream;
            Release(ref target);
            var source = Type(Rgb32);
            Set(source, Stride, width * 4); // the top row comes first
            Check(((delegate* unmanaged<nint, int, nint, nint, int>)Method(_writer, 4))(_writer, stream, source, 0));
            Release(ref source);

            nint Heard(in Guid format, int bytes, int block)
            {
                Check(MFCreateMediaType(out var type));
                Set(type, MajorType, Audio);
                Set(type, Subtype, format);
                Set(type, Channels, 2);
                Set(type, Samples, soundRate);
                Set(type, Bits, 16);
                Set(type, Bytes, bytes);
                Set(type, Block, block);
                return type;
            }
            var packed = Heard(Aac, 20000, 1);
            Check(((delegate* unmanaged<nint, nint, int*, int>)Method(_writer, 3))(_writer, packed, &stream));
            _sound = stream;
            Release(ref packed);
            var plain = Heard(Pcm, soundRate * 4, 4);
            Check(((delegate* unmanaged<nint, int, nint, nint, int>)Method(_writer, 4))(_writer, stream, plain, 0));
            Release(ref plain);
            Check(((delegate* unmanaged<nint, int>)Method(_writer, 5))(_writer));
        }
        catch { Dispose(); throw; }
    }

    /// <summary>Adds the next picture: BGRA pixels without gaps between the rows.</summary>
    public void Add(byte* pixels)
    {
        Write(_stream, pixels, _width * _height * 4, _count * 10_000_000 / _rate, (_count + 1) * 10_000_000 / _rate);
        _count++;
    }

    /// <summary>Adds the next piece of sound: 16 bit, left and right in turn.</summary>
    public void AddSound(short* sound, int frames)
    {
        Write(_sound, (byte*)sound, frames * 4, _heard * 10_000_000 / _soundRate, (_heard + frames) * 10_000_000 / _soundRate);
        _heard += frames;
    }

    /// <summary>Hands a picture or a piece of sound to Windows.</summary>
    private void Write(int stream, byte* data, int size, long start, long end)
    {
        Check(MFCreateMemoryBuffer(size, out var buffer));
        nint sample = 0;
        try
        {
            byte* to;
            Check(((delegate* unmanaged<nint, byte**, int*, int*, int>)Method(buffer, 3))(buffer, &to, null, null));
            Buffer.MemoryCopy(data, to, size, size);
            Check(((delegate* unmanaged<nint, int>)Method(buffer, 4))(buffer));
            Check(((delegate* unmanaged<nint, int, int>)Method(buffer, 6))(buffer, size));
            Check(MFCreateSample(out sample));
            Check(((delegate* unmanaged<nint, nint, int>)Method(sample, 42))(sample, buffer));
            Check(((delegate* unmanaged<nint, long, int>)Method(sample, 36))(sample, start));
            Check(((delegate* unmanaged<nint, long, int>)Method(sample, 38))(sample, end - start));
            Check(((delegate* unmanaged<nint, int, nint, int>)Method(_writer, 6))(_writer, stream, sample));
        }
        finally { Release(ref sample); Release(ref buffer); }
    }

    /// <summary>Completes the file. Without it the video cannot be played.</summary>
    public void Finish() => Check(((delegate* unmanaged<nint, int>)Method(_writer, 11))(_writer));

    /// <summary>Closes the file.</summary>
    public void Dispose()
    {
        Release(ref _writer);
        if (_started) MFShutdown();
        _started = false;
    }
}
