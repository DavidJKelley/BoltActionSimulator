using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BoltAction.Core;

namespace BoltAction.App;

/// <summary>
/// Reads words in pictures with the text recognition of Windows 10 and 11 (Windows.Media.Ocr). It works on this computer: nothing is sent anywhere.
/// The few calls it takes are made directly, which saves a package that only describes Windows to .NET.
/// </summary>
internal static unsafe class PictureReader
{
    private static readonly Guid Engines = new("5BFFA85A-3384-3540-9940-699120D428A8"), Bitmaps = new("DF0385DB-672F-4A9D-806E-C2442F343E86"),
        Buffers = new("320B7E22-3CB0-4CDF-8663-1D28910065EB"), AsyncInfo = new("00000036-0000-0000-C000-000000000046");
    private const int Gray8 = 62;

    [StructLayout(LayoutKind.Sequential)] private struct Box { public float X, Y, Width, Height; }

    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string text, int length, out nint made);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint text);
    [DllImport("combase.dll")] private static extern char* WindowsGetStringRawBuffer(nint text, out uint length);

    /// <summary>Method number n of a Windows object. The first six are the same for all.</summary>
    private static void* Method(nint o, int n) => (*(void***)o)[n];
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    private static nint Get(nint o, int n) { nint value; Check(((delegate* unmanaged<nint, nint*, int>)Method(o, n))(o, &value)); return value; }

    private static nint Factory(string name, in Guid iid)
    {
        Check(WindowsCreateString(name, name.Length, out var text));
        try { Check(RoGetActivationFactory(text, iid, out var factory)); return factory; }
        finally { WindowsDeleteString(text); }
    }

    private static string Text(nint o, int n)
    {
        var s = Get(o, n);
        try { return new string(WindowsGetStringRawBuffer(s, out var length), 0, (int)length); }
        finally { WindowsDeleteString(s); }
    }

    /// <summary>What a list of Windows objects holds, one after another.</summary>
    private static void Each(nint list, Action<nint> act)
    {
        uint count;
        Check(((delegate* unmanaged<nint, uint*, int>)Method(list, 7))(list, &count));
        for (var i = 0u; i < count; i++)
        {
            nint item;
            Check(((delegate* unmanaged<nint, uint, nint*, int>)Method(list, 6))(list, i, &item));
            try { act(item); }
            finally { Marshal.Release(item); }
        }
    }

    /// <summary>The words in a picture. To be called from a background thread.</summary>
    /// <exception cref="InvalidDataException">Windows cannot recognise text here.</exception>
    public static IReadOnlyList<PictureWord> Read(PdfPicture picture)
    {
        var (pixels, width, height) = Pixels(picture);
        var held = new Stack<nint>();
        nint Hold(nint o) { held.Push(o); return o; }
        try
        {
            var engines = Hold(Factory("Windows.Media.Ocr.OcrEngine", Engines));
            // The languages of the player first; the letters are the same in most
            var engine = Get(engines, 10);
            if (engine == 0) throw new InvalidDataException("The pages of this PDF are pictures, and Windows has no text recognition for your language. Add a language with it in the Windows settings under Time & language.");
            Hold(engine);
            nint buffer, bitmap, work;
            var buffers = Hold(Factory("Windows.Security.Cryptography.CryptographicBuffer", Buffers));
            fixed (byte* p = pixels) Check(((delegate* unmanaged<nint, uint, byte*, nint*, int>)Method(buffers, 9))(buffers, (uint)pixels.Length, p, &buffer));
            Hold(buffer);
            var bitmaps = Hold(Factory("Windows.Graphics.Imaging.SoftwareBitmap", Bitmaps));
            Check(((delegate* unmanaged<nint, nint, int, int, int, nint*, int>)Method(bitmaps, 9))(bitmaps, buffer, Gray8, width, height, &bitmap));
            Hold(bitmap);
            Check(((delegate* unmanaged<nint, nint, nint*, int>)Method(engine, 6))(engine, bitmap, &work));
            Hold(work);
            Check(Marshal.QueryInterface(work, AsyncInfo, out var info));
            Hold(info);
            for (var waited = 0; ; waited++)
            {
                int status;
                Check(((delegate* unmanaged<nint, int*, int>)Method(info, 7))(info, &status));
                if (status == 1) break;
                if (status > 1 || waited > 6000) throw new InvalidDataException("Windows could not read the pictures in this PDF.");
                Thread.Sleep(5);
            }
            var words = new List<PictureWord>();
            var line = 0;
            Each(Hold(Get(Hold(Get(work, 8)), 6)), l =>
            {
                var list = Get(l, 6);
                try
                {
                    Each(list, w =>
                    {
                        Box b;
                        Check(((delegate* unmanaged<nint, Box*, int>)Method(w, 6))(w, &b));
                        words.Add(new(line, b.X, b.Y, b.Width, b.Height, Text(w, 7)));
                    });
                }
                finally { Marshal.Release(list); }
                line++;
            });
            return words;
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidCastException or TypeLoadException)
        {
            throw new InvalidDataException("The pages of this PDF are pictures, and the text recognition of Windows is not available.", ex);
        }
        finally { while (held.TryPop(out var o)) if (o != 0) Marshal.Release(o); }
    }

    /// <summary>One byte of grey for each pixel.</summary>
    private static (byte[] Pixels, int Width, int Height) Pixels(PdfPicture p)
    {
        BitmapSource from;
        try
        {
            from = p.Jpeg ? BitmapFrame.Create(new MemoryStream(p.Data), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad)
                : p.Data.Length == p.Width * p.Height ? BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Gray8, null, p.Data, p.Width)
                : BitmapSource.Create(p.Width, p.Height, 96, 96, PixelFormats.Rgb24, null, p.Data, 3 * p.Width);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or OverflowException or COMException)
        {
            throw new InvalidDataException("A picture in this PDF is damaged.", ex);
        }
        var grey = new FormatConvertedBitmap(from, PixelFormats.Gray8, null, 0);
        var pixels = new byte[grey.PixelWidth * grey.PixelHeight];
        grey.CopyPixels(pixels, grey.PixelWidth, 0);
        return (pixels, grey.PixelWidth, grey.PixelHeight);
    }
}
