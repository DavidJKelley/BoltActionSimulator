namespace BoltAction.App.Sound;

/// <summary>The sounds of the game.</summary>
public enum Effect { Dice, Order, Whistle, Rifle, MachineGun, Cannon, Mortar, Explosion, Rocket, Flame, Engine, March, Clash, Plane, Hit, Victory, Defeat }

/// <summary>The sounds of the game. They are worked out by the program when it starts, so there are no sound files.</summary>
public static class SoundBank
{
    /// <summary>Samples per second.</summary>
    public const int Rate = 44100;
    private static readonly Lazy<float[][]> All = new(() => [.. Enum.GetValues<Effect>().AsParallel().AsOrdered().Select(Make)]);

    /// <summary>The samples of a sound.</summary>
    public static float[] Of(Effect e) => All.Value[(int)e];

    /// <summary>How each sound is made.</summary>
    private static float[] Make(Effect e)
    {
        var s = new Synth((int)e + 5);
        switch (e)
        {
            case Effect.Dice: for (var i = 0; i < 9; i++) s.Tap(0.02 + i * 0.045 + s.Any(0, 0.02), 1500 + s.Any(0, 1700), 0.022, 0.5 - i * 0.03); break;
            case Effect.Order: s.Tone(0, 0.09, 620, 620, 0.3, 2); s.Tone(0.08, 0.14, 930, 930, 0.3, 2); break;
            case Effect.Whistle:
                // An officer's whistle, with its pea
                s.Add(0, 0.62, t => 0.3 * Shape(t, 0.62, 0.02, 0.09) * Math.Sin(2 * Math.PI * 2350 * t + 5 * Math.Sin(2 * Math.PI * 34 * t)) * (0.72 + 0.28 * Math.Sin(2 * Math.PI * 34 * t)));
                s.Noise(0, 0.6, 2600, 900, 0.07, t => Shape(t, 0.6, 0.02, 0.09));
                break;
            case Effect.Rifle: s.Shot(0, 1, 0.16, 2600); s.Echo(0.11, 0.22, 0.17, 0.12); break;
            case Effect.MachineGun: for (var i = 0; i < 9; i++) s.Shot(i * 0.082 + s.Any(0, 0.006), 0.75, 0.075, 2000); s.Echo(0.12, 0.2); break;
            case Effect.Cannon: s.Shot(0, 1.2, 0.35, 900); s.Boom(0, 95, 38, 0.55, 1.1); s.Echo(0.19, 0.25, 0.31, 0.14); break;
            case Effect.Mortar: s.Boom(0, 210, 90, 0.16, 0.8); s.Noise(0, 0.2, 700, 500, 0.7, t => Math.Exp(-t * 26)); break;
            case Effect.Explosion:
                s.Boom(0, 70, 26, 1.1, 1.1);
                s.Noise(0, 1.9, 520, 420, 1.3, t => Math.Min(1, t * 220) * (Math.Exp(-t * 3.4) + 0.5 * Math.Exp(-t * 16)));
                s.Noise(0, 0.25, 2600, 1800, 0.55, t => Math.Exp(-t * 20));
                // Earth and stones that fall back
                for (var i = 0; i < 26; i++) s.Tap(0.35 + s.Any(0, 1.1), 700 + s.Any(0, 1500), 0.02, 0.09);
                break;
            case Effect.Rocket: s.Noise(0, 1.1, 1300, 700, 0.8, t => Shape(t, 1.1, 0.05, 0.7)); s.Tone(0, 1.1, 520, 260, 0.13, 6); break;
            case Effect.Flame: s.Noise(0, 1.3, 460, 420, 1.1, t => Shape(t, 1.3, 0.12, 0.6) * (0.75 + 0.25 * Math.Sin(t * 71) * Math.Sin(t * 43))); break;
            case Effect.Engine:
                s.Add(0, 1.7, t =>
                {
                    double f = 30 + 9 * Math.Min(1, t * 1.6), p = 2 * Math.PI * f * t, v = Shape(t, 1.7, 0.25, 0.55);
                    return 0.24 * v * (Math.Sin(p) + 0.8 * Math.Sin(2 * p + 0.4) + 0.55 * Math.Sin(3 * p + 1) + 0.4 * Math.Sin(5 * p) + 0.2 * Math.Sin(8 * p));
                });
                s.Noise(0, 1.7, 300, 260, 0.5, t => Shape(t, 1.7, 0.25, 0.55) * (0.55 + 0.45 * Math.Sin(2 * Math.PI * 31 * t)));
                // Tracks
                for (var i = 0; i < 17; i++) s.Tap(0.1 + i * 0.088, 1900 + s.Any(0, 500), 0.012, 0.07);
                break;
            case Effect.March: for (var i = 0; i < 4; i++) for (var m = 0; m < 4; m++) { var t = i * 0.2 + s.Any(0, 0.05); s.Noise(t, 0.07, 420, 300, 0.35, x => Math.Exp(-x * 55)); s.Tap(t + 0.02, 300 + s.Any(0, 200), 0.02, 0.1); } break;
            case Effect.Clash:
                for (var i = 0; i < 7; i++) { var t = s.Any(0, 0.75); s.Tone(t, 0.16, 1700 + s.Any(0, 1600), 1600, 0.11, 22); s.Noise(t, 0.09, 500, 400, 0.45, x => Math.Exp(-x * 40)); }
                for (var i = 0; i < 3; i++) s.Shot(s.Any(0, 0.8), 0.5, 0.09, 1900);
                break;
            case Effect.Plane:
                s.Add(0, 2.4, t =>
                {
                    // Higher as it comes, lower as it goes
                    double x = (t - 1.05) / 0.45, near = 1 / (1 + x * x), f = 122 - 24 * Math.Tanh(x * 1.3), p = 2 * Math.PI * 122 * t - 2 * Math.PI * 24 * 0.45 / 1.3 * Math.Log(Math.Cosh(x * 1.3));
                    return 0.3 * near * (Math.Sin(p) + 0.7 * Math.Sin(2 * p) + 0.5 * Math.Sin(3 * p) + 0.3 * Math.Sin(5 * p)) * (f > 0 ? 1 : 0) * Shape(t, 2.4, 0.2, 0.5);
                });
                break;
            case Effect.Hit: s.Noise(0, 0.12, 900, 700, 0.6, t => Math.Exp(-t * 45)); s.Tone(0, 0.12, 380, 240, 0.12, 24); break;
            case Effect.Victory: Fanfare([392, 523, 659, 784, 659, 784], [0.16, 0.16, 0.16, 0.34, 0.14, 0.75]); break;
            default: Fanfare([392, 349, 311, 262], [0.32, 0.32, 0.32, 0.95]); break;
        }
        return s.Done();

        void Fanfare(double[] notes, double[] lengths)
        {
            var at = 0.0;
            for (var i = 0; i < notes.Length; at += lengths[i++])
                foreach (var (up, loud) in new[] { (1.0, 0.16), (0.5, 0.1), (1.26, i == notes.Length - 1 ? 0.07 : 0) })
                {
                    double f = notes[i] * up, l = lengths[i] * 1.05;
                    // Brass: the overtones swell after the note has begun
                    s.Add(at, l, t => { double v = Shape(t, l, 0.03, 0.12), b = Math.Min(1, t * 14), p = 2 * Math.PI * f * t; return loud * v * (Math.Sin(p) + b * (0.6 * Math.Sin(2 * p) + 0.4 * Math.Sin(3 * p) + 0.22 * Math.Sin(4 * p) + 0.12 * Math.Sin(5 * p))); });
                }
            s.Echo(0.13, 0.2, 0.21, 0.12);
        }
    }

    /// <summary>Loudness that rises at the start and falls away at the end.</summary>
    private static double Shape(double t, double length, double rise, double fall) => Math.Clamp(t / rise, 0, 1) * Math.Clamp((length - t) / fall, 0, 1);

    /// <summary>Makes a sound out of noise and tones.</summary>
    private sealed class Synth(int seed)
    {
        private readonly Random _random = new(seed);
        private float[] _data = new float[Rate / 4];

        /// <summary>A random number between two others.</summary>
        public double Any(double a, double b) => a + _random.NextDouble() * (b - a);

        /// <summary>Adds a wave to what is there.</summary>
        public void Add(double start, double length, Func<double, double> wave)
        {
            int from = (int)(start * Rate), n = (int)(length * Rate);
            if (_data.Length < from + n) Array.Resize(ref _data, from + n);
            for (var i = 0; i < n; i++) _data[from + i] += (float)wave(i / (double)Rate);
        }

        /// <summary>Noise around one pitch: a two-pole band filter.</summary>
        public void Noise(double start, double length, double pitch, double width, double loud, Func<double, double> shape)
        {
            double r = Math.Exp(-Math.PI * width / Rate), a = 2 * r * Math.Cos(2 * Math.PI * pitch / Rate), b = -r * r, gain = (1 - r) * 3.2, y1 = 0, y2 = 0;
            Add(start, length, t =>
            {
                var y = gain * (_random.NextDouble() * 2 - 1) + a * y1 + b * y2;
                (y2, y1) = (y1, y);
                return y * loud * shape(t);
            });
        }

        /// <summary>A short knock with a clear pitch.</summary>
        public void Tap(double start, double pitch, double length, double loud) => Add(start, length * 5, t => loud * Math.Exp(-t / length) * Math.Sin(2 * Math.PI * pitch * t));
        /// <summary>A tone that glides from one pitch to another.</summary>
        public void Tone(double start, double length, double from, double to, double loud, double decay)
        {
            var p = 0.0;
            Add(start, length, t => { p += 2 * Math.PI * (from + (to - from) * t / length) / Rate; return loud * Math.Sin(p) * Math.Exp(-t * decay) * Shape(t, length, 0.004, 0.02); });
        }
        /// <summary>A deep thump whose pitch falls.</summary>
        public void Boom(double start, double from, double to, double length, double loud)
        {
            var p = 0.0;
            Add(start, length * 2, t => { p += 2 * Math.PI * (to + (from - to) * Math.Exp(-t * 9 / length * 0.6)) / Rate; return loud * Math.Sin(p) * Math.Exp(-t * 2.6 / length) * Math.Min(1, t * 400); });
        }
        /// <summary>A crack and the hiss after it.</summary>
        public void Shot(double start, double loud, double length, double pitch)
        {
            Noise(start, length * 2, pitch, pitch * 0.9, loud * 1.1, t => Math.Exp(-t * 3 / length));
            Noise(start, 0.03, 4200, 3600, loud * 0.9, t => Math.Exp(-t * 170));
            Boom(start, 190, 80, 0.09, loud * 0.5);
        }

        /// <summary>Adds echoes, given as pairs of delay and loudness.</summary>
        public void Echo(params double[] pairs)
        {
            var dry = (float[])_data.Clone();
            for (var i = 0; i < pairs.Length; i += 2)
            {
                var (from, loud) = ((int)(pairs[i] * Rate), (float)pairs[i + 1]);
                if (_data.Length < dry.Length + from) Array.Resize(ref _data, dry.Length + from);
                // Far walls swallow the high notes
                var low = 0f;
                for (var k = 0; k < dry.Length; k++) { low += (dry[k] - low) * 0.25f; _data[from + k] += low * loud; }
            }
        }

        /// <summary>The finished samples, at the same loudness as the other sounds.</summary>
        public float[] Done()
        {
            // No click where the sound ends
            for (var i = 0; i < Math.Min(400, _data.Length); i++) _data[^(i + 1)] *= i / 400f;
            // As loud as each other where they are loudest, with the sharpest peaks rounded off
            double loudest = 1e-9;
            const int piece = Rate / 8;
            for (var from = 0; from < _data.Length; from += piece / 2)
            {
                var n = Math.Min(piece, _data.Length - from);
                var sum = 0.0;
                for (var i = from; i < from + n; i++) sum += _data[i] * (double)_data[i];
                loudest = Math.Max(loudest, Math.Sqrt(sum / piece));
            }
            for (var i = 0; i < _data.Length; i++) _data[i] = (float)(0.9 * Math.Tanh(_data[i] * 0.3 / loudest));
            return _data;
        }
    }
}
