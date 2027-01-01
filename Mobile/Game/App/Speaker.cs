using System.Runtime.InteropServices;
using BoltAction.Mobile;

namespace BoltAction.App.Sound;

/// <summary>Plays the sounds of the game, if the player wants them. The page has the loudspeaker; every sound is sent to it once.</summary>
public static class Speaker
{
    private static readonly long[] Last = new long[Enum.GetValues<Effect>().Length];
    private static readonly int[] Sent = new int[Last.Length];

    /// <summary>Works the sounds out while the game loads.</summary>
    public static void Prepare() => SoundBank.Of(Effect.Dice);

    /// <summary>Stops all sounds.</summary>
    public static void Stop() => Bridge.Send("[\"hush\"]");

    /// <summary>Plays a sound: how loud, how far to the left or right, and after how many seconds.</summary>
    public static void Play(Effect e, double loud = 1, double side = 0, double wait = 0)
    {
        var s = AppSettings.Current;
        if (!s.Sound || s.Volume <= 0) return;
        // The same sound twice at once is only louder
        var now = Environment.TickCount64 + (long)(wait * 1000);
        if (Math.Abs(now - Last[(int)e]) < 45) return;
        Last[(int)e] = now;
        if (Sent[(int)e] != Page.Epoch)
        {
            Sent[(int)e] = Page.Epoch;
            // Half the rate is enough for a phone, and half as much to send
            var full = SoundBank.Of(e);
            var half = new short[full.Length / 2];
            for (var i = 0; i < half.Length; i++) half[i] = (short)(32000 * Math.Tanh((full[2 * i] + full[2 * i + 1]) / 2));
            Bridge.Send($"[\"snd\",{(int)e},{SoundBank.Rate / 2},\"{Convert.ToBase64String(MemoryMarshal.AsBytes<short>(half))}\"]");
        }
        // The ear hears loudness in steps
        Bridge.Send(FormattableString.Invariant($"[\"play\",{(int)e},{loud * Math.Pow(s.Volume / 100, 1.7):0.###},{Math.Clamp(side, -1, 1) * 0.7:0.##},{wait:0.###},{0.94 + Random.Shared.NextDouble() * 0.12:0.###}]"));
    }
}
