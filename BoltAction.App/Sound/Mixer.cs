using System.Runtime.InteropServices;

namespace BoltAction.App.Sound;

/// <summary>Adds sounds up: 16 bit stereo. Used for the loudspeakers and for the sound of a saved film.</summary>
public sealed class Mixer
{
    /// <summary>A sound that is being played, and how far it is.</summary>
    private sealed class Voice { public required float[] Data; public double At; public double Step; public float Left, Right; }
    private const int Most = 28;
    private readonly List<Voice> _voices = [];
    private float[] _sum = [];

    /// <summary>Nothing is being played.</summary>
    public bool Silent { get { lock (_voices) return _voices.Count == 0; } }
    /// <summary>Stops everything.</summary>
    public void Clear() { lock (_voices) _voices.Clear(); }

    /// <param name="loud">0 to 1.</param>
    /// <param name="side">-1 is left and 1 is right.</param>
    /// <param name="wait">Seconds until it starts.</param>
    public void Add(Effect e, double loud, double side = 0, double wait = 0, double pitch = 1)
    {
        if (loud <= 0.001) return;
        var angle = (Math.Clamp(side, -1, 1) * 0.7 + 1) * Math.PI / 4;
        lock (_voices)
        {
            // In a big battle the oldest sound makes room
            if (_voices.Count >= Most) _voices.RemoveAt(0);
            _voices.Add(new() { Data = SoundBank.Of(e), At = -wait * SoundBank.Rate * pitch, Step = pitch, Left = (float)(loud * Math.Cos(angle)), Right = (float)(loud * Math.Sin(angle)) });
        }
    }

    /// <summary>Fills a buffer with left and right in turn.</summary>
    public void Mix(Span<short> to)
    {
        if (_sum.Length < to.Length) _sum = new float[to.Length];
        Array.Clear(_sum, 0, to.Length);
        lock (_voices)
        {
            foreach (var v in _voices)
                for (var i = 0; i < to.Length; i += 2, v.At += v.Step)
                {
                    if (v.At < 0) continue;
                    var k = (int)v.At;
                    if (k + 1 >= v.Data.Length) break;
                    var x = v.Data[k] + (v.Data[k + 1] - v.Data[k]) * (float)(v.At - k);
                    _sum[i] += x * v.Left;
                    _sum[i + 1] += x * v.Right;
                }
            _voices.RemoveAll(v => v.At + 1 >= v.Data.Length);
        }
        // Loud moments are pressed together softly
        for (var i = 0; i < to.Length; i++) to[i] = (short)(32000 * MathF.Tanh(_sum[i]));
    }
}

/// <summary>Plays the sounds of the game, if the player wants them.</summary>
public static unsafe class Speaker
{
    /// <summary>The format of the samples, as Windows wants it.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Format { public short Tag, Channels; public int Rate, BytesPerSecond; public short Block, Bits, Extra; }
    /// <summary>A piece of sound that is handed to Windows.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Header { public nint Data; public int Length, Recorded; public nint User; public int Flags, Loops; public nint Next, Reserved; }

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out nint device, int id, in Format format, nint callback, nint user, int flags);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(nint device, Header* header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(nint device, Header* header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(nint device, Header* header, int size);
    [DllImport("winmm.dll")] private static extern int waveOutReset(nint device);
    [DllImport("winmm.dll")] private static extern int waveOutClose(nint device);

    private const int Buffers = 4, Frames = 1024;
    private static readonly Mixer Mixer = new();
    private static readonly AutoResetEvent Wake = new(false);
    private static readonly long[] Last = new long[Enum.GetValues<Effect>().Length];
    private static Thread? _thread;

    /// <summary>For tests: told of every sound that is played.</summary>
    public static Action<Effect, double>? Heard { get; set; }

    /// <summary>Works the sounds out while the splash screen shows.</summary>
    public static void Prepare() => SoundBank.Of(Effect.Dice);

    /// <summary>Stops all sounds.</summary>
    public static void Stop() => Mixer.Clear();

    /// <summary>Plays a sound: how loud, how far to the left or right, and after how many seconds.</summary>
    public static void Play(Effect e, double loud = 1, double side = 0, double wait = 0)
    {
        var s = AppSettings.Current;
        if (!s.Sound || s.Volume <= 0) return;
        // The same sound twice at once is only louder
        var now = Environment.TickCount64 + (long)(wait * 1000);
        if (Math.Abs(now - Last[(int)e]) < 45) return;
        Last[(int)e] = now;
        Heard?.Invoke(e, loud);
        // The ear hears loudness in steps
        Mixer.Add(e, loud * Math.Pow(s.Volume / 100, 1.7), side, wait, 0.94 + Random.Shared.NextDouble() * 0.12);
        if (_thread is null)
        {
            _thread = new(Run) { IsBackground = true, Name = "Sound", Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }
        Wake.Set();
    }

    private static void Run()
    {
        while (true)
        {
            Wake.WaitOne();
            // A computer without loudspeakers stays silent, and is asked again at the next sound
            if (!Sound()) Mixer.Clear();
        }
    }

    /// <summary>Plays until everything has been silent for a while.</summary>
    private static bool Sound()
    {
        using var ready = new AutoResetEvent(false);
        var format = new Format { Tag = 1, Channels = 2, Rate = SoundBank.Rate, BytesPerSecond = SoundBank.Rate * 4, Block = 4, Bits = 16 };
        if (waveOutOpen(out var device, -1, format, ready.SafeWaitHandle.DangerousGetHandle(), 0, 0x50000) != 0) return false;
        var data = (short*)NativeMemory.AllocZeroed(Buffers * Frames * 4);
        var heads = (Header*)NativeMemory.AllocZeroed((nuint)(Buffers * sizeof(Header)));
        try
        {
            for (var i = 0; i < Buffers; i++)
            {
                heads[i] = new() { Data = (nint)(data + i * Frames * 2), Length = Frames * 4 };
                if (waveOutPrepareHeader(device, heads + i, sizeof(Header)) != 0) return false;
                heads[i].Flags |= 1; // done, so free to fill
            }
            for (int next = 0, quiet = 0; quiet < 90; next = (next + 1) % Buffers)
            {
                while ((Volatile.Read(ref heads[next].Flags) & 1) == 0)
                    if (!ready.WaitOne(1000)) return false; // the device was taken away
                quiet = Mixer.Silent ? quiet + 1 : 0;
                Mixer.Mix(new(data + next * Frames * 2, Frames * 2));
                heads[next].Flags &= ~1;
                if (waveOutWrite(device, heads + next, sizeof(Header)) != 0) return false;
            }
            return true;
        }
        finally
        {
            waveOutReset(device);
            for (var i = 0; i < Buffers; i++) waveOutUnprepareHeader(device, heads + i, sizeof(Header));
            waveOutClose(device);
            NativeMemory.Free(heads);
            NativeMemory.Free(data);
        }
    }
}
