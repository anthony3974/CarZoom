using UnityEngine;

namespace CarGame.Sound
{
    /// <summary>
    /// Every sound in the game, made up in code: there are no sound files. The recipes come from
    /// the Short Drive game (an engine as a handful of harmonics, noise for tyres and wind), retuned
    /// for a car that does 250 km/h: a rougher, higher engine, a lot more wind and a few new sounds.
    ///
    /// A phone's speaker cannot play deep bass: asked to, it over-swings and crackles. So nothing
    /// here has anything below about 150 Hz, and the looping noises are high-passed on playback.
    /// </summary>
    public static class Synth
    {
        public const int Rate = 22050;
        /// <summary>The engine clips' note at pitch 1, Hz. A whole number, so one second loops cleanly.</summary>
        public const int EngineHz = 75;

        // How strong each harmonic of the engine's note is. The first is weak on purpose: a phone speaker
        // can't play it and only rattles trying. The ear still hears the note from the harmonics above it.
        static readonly float[] Off = { 0.3f, 0.8f, 1f, 0.7f, 0.45f, 0.25f, 0.12f, 0.06f };
        static readonly float[] On = { 0.25f, 0.6f, 1f, 1f, 0.9f, 0.8f, 0.65f, 0.5f, 0.4f, 0.3f, 0.2f, 0.12f };

        /// <summary>
        /// One second of the engine's hum, ending where it began so it loops without a click. Off the
        /// throttle it is smooth and mellow; on it, bright, rough and snarling. The game blends the two.
        /// </summary>
        public static AudioClip Engine(bool loaded)
        {
            var harmonics = loaded ? On : Off;
            var data = new float[Rate];
            var random = new System.Random(loaded ? 11 : 5);
            // A different small nudge on each firing, so it burbles instead of buzzing. It changes smoothly
            // from one firing to the next: a sudden step every firing is itself a click, 75 times a second.
            var rough = new float[EngineHz];
            for (var i = 0; i < rough.Length; i++) rough[i] = (float)random.NextDouble() * 2 - 1;
            var roughness = loaded ? 0.22f : 0.1f;
            var peak = 0f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / Rate;
                var sample = 0f;
                for (var h = 1; h <= harmonics.Length; h++)
                    sample += harmonics[h - 1] * Mathf.Sin(2 * Mathf.PI * EngineHz * h * t + h);
                var at = t * EngineHz;
                var firing = (int)at;
                var fraction = at - firing;
                var blend = Mathf.SmoothStep(0, 1, fraction);
                var nudge = Mathf.Lerp(rough[firing % rough.Length], rough[(firing + 1) % rough.Length], blend);
                sample *= 1 + roughness * nudge;
                // Each firing kicks: the growl of an engine under load.
                if (loaded) sample *= 1 + 0.4f * Mathf.Exp(-8 * fraction);
                data[i] = sample;
                peak = Mathf.Max(peak, Mathf.Abs(sample));
            }
            // Quiet enough that the whole mix stays well clear of clipping.
            for (var i = 0; i < data.Length; i++) data[i] *= 0.4f / peak;
            return Make(loaded ? "EngineOn" : "EngineOff", data);
        }

        /// <summary>Looping hiss. Played through filters, at several pitches, it is the tyres and the wind.</summary>
        public static AudioClip Noise(string name, int seed)
        {
            var data = RawNoise(seed, Rate * 2);
            for (var i = 0; i < data.Length; i++) data[i] *= 0.6f;
            return Make(name, Seam(data));
        }

        /// <summary>
        /// A car going by: a swell of rushing air that falls in tone as it goes past, the way a
        /// passing sound drops.
        /// </summary>
        public static AudioClip Whoosh()
        {
            const float length = 0.8f;
            var data = RawNoise(21, (int)(Rate * length));
            var band = new Band();
            for (var i = 0; i < data.Length; i++)
            {
                var u = i / (data.Length - 1f);
                var cutoff = Mathf.Lerp(2600, 800, Mathf.Pow(u, 0.7f));
                // The sine ends a hair below zero, which a power of one and a half turns to nothing at all.
                var envelope = Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * Mathf.Pow(u, 0.55f))), 1.5f);
                data[i] = band.Run(data[i], cutoff, 0.9f) * envelope;
            }
            return Make("Whoosh", Normalised(data, 0.9f));
        }

        /// <summary>A crash: a thump, a crunch of crackles and the ring of bent metal.</summary>
        public static AudioClip Crash()
        {
            const float length = 1.1f;
            var data = RawNoise(33, (int)(Rate * length));
            var random = new System.Random(34);
            var band = new Band();
            var phase = 0f;
            // Crackles: sharp little ticks scattered over the first half second.
            var ticks = new float[24];
            for (var i = 0; i < ticks.Length; i++) ticks[i] = (float)random.NextDouble() * 0.45f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / Rate;
                // The thump: a tone that falls from 260 Hz to 150 Hz, driven hard.
                phase += 2 * Mathf.PI * Mathf.Lerp(260, 150, Mathf.Clamp01(t / 0.2f)) / Rate;
                var thump = (float)System.Math.Tanh(2.2 * Mathf.Sin(phase)) * Mathf.Exp(-14 * t) * 0.9f;
                var crunch = band.Run(data[i], 1800, 0.6f) * Mathf.Exp(-7 * t) * 0.9f;
                var crackle = 0f;
                foreach (var at in ticks)
                    if (t > at) crackle += Mathf.Sin(2 * Mathf.PI * 2100 * (t - at)) * Mathf.Exp(-450 * (t - at)) * 0.35f;
                // The clang: three inharmonic partials, ringing on after the rest.
                var ring = Ring(t - 0.01f, 640, 6) * 0.25f + Ring(t - 0.01f, 1010, 8) * 0.2f + Ring(t - 0.01f, 1570, 11) * 0.15f;
                data[i] = thump + crunch + crackle + ring;
            }
            return Make("Crash", Normalised(Soft(RemoveRumble(data)), 0.9f));
        }

        /// <summary>
        /// A tyre screaming: a high tone that wavers, so it never sounds like a test signal. Every wobble is
        /// a whole number of times a second, so one second loops cleanly.
        /// </summary>
        public static AudioClip Squeal()
        {
            var data = new float[Rate];
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / Rate;
                var wobble = 3 * Mathf.Sin(2 * Mathf.PI * 7 * t) + 2 * Mathf.Sin(2 * Mathf.PI * 11 * t + 1) +
                             1.5f * Mathf.Sin(2 * Mathf.PI * 29 * t + 2);
                var sample = Mathf.Sin(2 * Mathf.PI * 1000 * t + wobble) +
                             0.5f * Mathf.Sin(2 * Mathf.PI * 1500 * t + wobble * 1.5f) +
                             0.25f * Mathf.Sin(2 * Mathf.PI * 2500 * t + wobble * 2.5f);
                data[i] = sample * (0.75f + 0.25f * Mathf.Sin(2 * Mathf.PI * 13 * t));
            }
            return Make("Squeal", Normalised(data, 0.5f));
        }

        /// <summary>A barrier scraped along: rough noise with a rattle and a thin metal ring.</summary>
        public static AudioClip Scrape()
        {
            var data = RawNoise(41, Rate);
            var band = new Band();
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / Rate;
                var rattle = 0.55f + 0.3f * Mathf.Sin(2 * Mathf.PI * 23 * t) + 0.15f * Mathf.Sin(2 * Mathf.PI * 37 * t + 1);
                data[i] = band.Run(data[i], 2200, 0.8f) * rattle + 0.15f * Mathf.Sin(2 * Mathf.PI * 1480 * t) * rattle;
            }
            return Make("Scrape", Normalised(Seam(data), 0.5f));
        }

        /// <summary>A short clean beep, for the countdown.</summary>
        public static AudioClip Beep(string name, float hz, float length)
        {
            var data = new float[(int)(Rate * length)];
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / Rate;
                var edge = Mathf.Min(1, t / 0.006f) * Mathf.Clamp01((length - t) / 0.04f);
                data[i] = (Mathf.Sin(2 * Mathf.PI * hz * t) + 0.25f * Mathf.Sin(4 * Mathf.PI * hz * t)) * edge * 0.6f;
            }
            return Make(name, data);
        }

        /// <summary>A bell note. A brighter one rings with more of its upper partials.</summary>
        public static AudioClip Chime(string name, float hz, bool bright)
        {
            var data = new float[(int)(Rate * 0.8f)];
            float[] partial = { 1, 2, 3.01f, 4.2f }, decay = { 4, 6, 9, 13 };
            float[] level = bright ? new[] { 1f, 0.6f, 0.45f, 0.3f } : new[] { 1f, 0.35f, 0.15f, 0.05f };
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / Rate;
                var sample = 0f;
                for (var p = 0; p < partial.Length; p++)
                    sample += level[p] * Mathf.Sin(2 * Mathf.PI * hz * partial[p] * t) * Mathf.Exp(-decay[p] * t);
                data[i] = sample * Mathf.Min(1, t / 0.003f) * 0.45f;
            }
            return Make(name, data);
        }

        /// <summary>A low, short falling blip: the chain is lost.</summary>
        public static AudioClip Lost()
        {
            var data = new float[(int)(Rate * 0.3f)];
            var phase = 0f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / Rate;
                phase += 2 * Mathf.PI * Mathf.Lerp(520, 250, t / 0.3f) / Rate;
                data[i] = Mathf.Sin(phase) * Mathf.Min(1, t / 0.004f) * Mathf.Exp(-9 * t) * 0.6f;
            }
            return Make("Lost", data);
        }

        /// <summary>A small tick for moving through a menu.</summary>
        public static AudioClip Tick()
        {
            var data = new float[(int)(Rate * 0.05f)];
            for (var i = 0; i < data.Length; i++)
            {
                var t = (float)i / Rate;
                data[i] = Mathf.Sin(2 * Mathf.PI * 1400 * t) * Mathf.Exp(-90 * t) * 0.5f;
            }
            return Make("Tick", data);
        }

        // Helpers.

        static float Ring(float t, float hz, float decay) =>
            t <= 0 ? 0 : Mathf.Sin(2 * Mathf.PI * hz * t) * Mathf.Exp(-decay * t);

        static float[] RawNoise(int seed, int length)
        {
            var data = new float[length];
            var random = new System.Random(seed);
            for (var i = 0; i < data.Length; i++) data[i] = (float)random.NextDouble() * 2 - 1;
            return data;
        }

        /// <summary>Blends the end of a loop into its start, so it does not tick where it repeats.</summary>
        static float[] Seam(float[] data)
        {
            var fade = 800;
            for (var i = 0; i < fade; i++)
            {
                var k = (float)i / fade;
                data[i] = data[i] * k + data[data.Length - fade + i] * (1 - k);
            }
            return data;
        }

        static float[] Normalised(float[] data, float peak)
        {
            var loudest = 0f;
            foreach (var sample in data) loudest = Mathf.Max(loudest, Mathf.Abs(sample));
            if (loudest > 0)
                for (var i = 0; i < data.Length; i++) data[i] *= peak / loudest;
            return data;
        }

        static float[] Soft(float[] data)
        {
            for (var i = 0; i < data.Length; i++) data[i] = (float)System.Math.Tanh(data[i] * 1.4);
            return data;
        }

        /// <summary>Takes out what is below about 100 Hz, and any drift in the middle.</summary>
        static float[] RemoveRumble(float[] data)
        {
            float before = 0, after = 0;
            for (var i = 0; i < data.Length; i++)
            {
                var sample = data[i];
                after = sample - before + 0.97f * after;
                before = sample;
                data[i] = after;
            }
            return data;
        }

        static AudioClip Make(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// A band-pass filter that can sweep: the middle output of a state-variable filter in the form
        /// that stays steady however the cutoff and the sharpness are set.
        /// </summary>
        struct Band
        {
            float first, second;

            public float Run(float input, float hz, float q)
            {
                var g = Mathf.Tan(Mathf.PI * hz / Rate);
                var k = 1 / q;
                var a1 = 1 / (1 + g * (g + k));
                var a2 = g * a1;
                var a3 = g * a2;
                var v3 = input - second;
                var v1 = a1 * first + a2 * v3;
                var v2 = second + a2 * first + a3 * v3;
                first = 2 * v1 - first;
                second = 2 * v2 - second;
                return k * v1;
            }
        }
    }
}
