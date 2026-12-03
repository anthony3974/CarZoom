using System.Collections.Generic;
using CarGame.Core;
using CarGame.Rendering;
using CarGame.UI;
using CarGame.Vehicle;
using UnityEngine;

namespace CarGame.Sound
{
    /// <summary>
    /// What the drive sounds like. The engine follows the pretend gearbox: its revs climb through
    /// six gears, with a dip at each change, and it growls when the pedal is down. Wind and tyres grow
    /// with speed, and at 250 km/h the wind is most of what is heard. Passing a car whooshes, a bump
    /// crashes, the barrier scrapes, a hard brake or turn squeals, and the modes add a countdown and
    /// chimes. Everything is read from the drive each frame; nothing in the driving knows about sound.
    /// </summary>
    public class CarAudio : MonoBehaviour
    {
        public DrivingGame game;
        public float masterVolume = 0.8f;

        /// <summary>The engine's note at idle and at the top of the revs, as playback pitch.</summary>
        const float IdlePitch = 0.95f, RedlinePitch = 2.9f;
        /// <summary>Closing speed that gives a pass its full whoosh, m/s; the sideways reach of a pass, m.</summary>
        const float FullWhoosh = 45, WhooshReach = 8;
        const float Dip = 0.12f;
        static readonly int[] Scale = { 0, 2, 4, 7, 9 };

        AudioSource engineOff, engineOn, tyres, hiss, wind, squeal, scrape;
        AudioLowPassFilter engineOffFilter, engineOnFilter, windFilter;
        readonly List<AudioSource> voices = new List<AudioSource>();
        readonly List<double> busyUntil = new List<double>();
        AudioClip whoosh, crash, lost, tick, countBeep, goBeep;
        readonly Dictionary<int, AudioClip> chimes = new Dictionary<int, AudioClip>();

        DriveWorld seen;
        Run run;
        float[] along;
        int hits, gear, countdown, calls, breaks;
        float gate, load, dipLeft, dip = 1, tyreVolume, hissVolume, squealVolume, scrapeVolume;

        // What has been played, for the checks.
        public int Whooshes { get; private set; }
        public int Crashes { get; private set; }
        public int Chimes { get; private set; }
        public float EnginePitch => engineOn ? engineOn.pitch : 0;
        public float EngineVolume => engineOn && engineOff ? engineOn.volume + engineOff.volume : 0;
        public float WindVolume => wind ? wind.volume : 0;
        public float TyreVolume => tyres ? tyres.volume : 0;

        /// <summary>Every clip the sounds are made from, for the checks.</summary>
        public IEnumerable<(AudioClip clip, bool loops)> Clips()
        {
            yield return (engineOff.clip, true);
            yield return (engineOn.clip, true);
            yield return (tyres.clip, true);
            yield return (hiss.clip, true);
            yield return (squeal.clip, true);
            yield return (scrape.clip, true);
            foreach (var clip in new[] { whoosh, crash, lost, tick, countBeep, goBeep }) yield return (clip, false);
            foreach (var chime in chimes.Values) yield return (chime, false);
        }

        void Awake()
        {
            // The scene's camera carries no listener of its own.
            if (!FindFirstObjectByType<AudioListener>())
            {
                var camera = Camera.main ? Camera.main.gameObject : gameObject;
                camera.AddComponent<AudioListener>();
            }

            engineOff = Loop("EngineOff", Synth.Engine(false));
            engineOn = Loop("EngineOn", Synth.Engine(true));
            tyres = Loop("Tyres", Synth.Noise("Tyres", 1));
            hiss = Loop("Hiss", Synth.Noise("Hiss", 3));
            wind = Loop("Wind", Synth.Noise("Wind", 2));
            squeal = Loop("Squeal", Synth.Squeal());
            scrape = Loop("Scrape", Synth.Scrape());

            // Cut the rumble a phone speaker can't play, and the top of the noises it would only hiss with.
            engineOffFilter = Filter(engineOff, 130, 3000);
            engineOnFilter = Filter(engineOn, 130, 3500);
            Filter(tyres, 200, 1400);
            Filter(hiss, 2500, 9000);
            windFilter = Filter(wind, 250, 900);
            Filter(squeal, 400, 6000);
            Filter(scrape, 500, 5000);

            whoosh = Synth.Whoosh();
            crash = Synth.Crash();
            lost = Synth.Lost();
            tick = Synth.Tick();
            countBeep = Synth.Beep("Beep", 880, 0.2f);
            goBeep = Synth.Beep("Go", 1760, 0.55f);
            // Two notes of a chime: each pitch in the scale, dull for a close call and bright for a very close one.
            foreach (var step in Scale)
            {
                var hz = 784 * Mathf.Pow(2, step / 12f);
                chimes[Key(step, false)] = Synth.Chime("Chime" + step, hz, false);
                chimes[Key(step, true)] = Synth.Chime("ChimeBright" + step, hz, true);
            }
            for (var i = 0; i < 10; i++)
            {
                var voice = new GameObject("Voice");
                voice.transform.SetParent(transform, false);
                var source = voice.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0;
                voices.Add(source);
                busyUntil.Add(0);
            }
        }

        static int Key(int step, bool bright) => step * 2 + (bright ? 1 : 0);

        AudioSource Loop(string name, AudioClip clip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.spatialBlend = 0;
            source.volume = 0;
            source.playOnAwake = false;
            source.Play();
            return source;
        }

        static AudioLowPassFilter Filter(AudioSource source, float high, float low)
        {
            source.gameObject.AddComponent<AudioHighPassFilter>().cutoffFrequency = high;
            var filter = source.gameObject.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = low;
            return filter;
        }

        /// <summary>Plays a clip once, on any voice that is free, or the one that has been going longest.</summary>
        void Play(AudioClip clip, float volume, float pitch = 1, float pan = 0, float delay = 0)
        {
            var now = AudioSettings.dspTime;
            var pick = 0;
            for (var i = 0; i < voices.Count; i++)
            {
                if (busyUntil[i] <= now) { pick = i; break; }
                if (busyUntil[i] < busyUntil[pick]) pick = i;
            }
            var source = voices[pick];
            source.Stop();
            source.clip = clip;
            source.volume = Mathf.Clamp01(volume * masterVolume);
            source.pitch = pitch;
            source.panStereo = pan;
            var start = now + delay;
            busyUntil[pick] = start + clip.length / pitch;
            if (delay > 0) source.PlayScheduled(start);
            else source.Play();
        }

        // Sounds the game asks for.

        /// <summary>A menu row was moved to.</summary>
        public void Moved() => Play(tick, 0.5f, 1);

        /// <summary>A menu row was chosen.</summary>
        public void Chosen() => Play(tick, 0.7f, 1.5f);

        /// <summary>A run ended: a rising run of notes for a new best, a soft falling pair for any other.</summary>
        public void Finished(bool best)
        {
            if (best)
                for (var i = 0; i < 4; i++) Note(Scale[i] + (i == 3 ? 5 : 0), false, 0.7f, 0.12f * i);
            else
            {
                Note(4, false, 0.6f, 0);
                Note(0, false, 0.6f, 0.22f);
            }
        }

        void Note(int semitones, bool bright, float volume, float delay)
        {
            // Pitches between the scale's steps are not worth a clip of their own: bend a neighbour.
            var nearest = Scale[0];
            foreach (var step in Scale)
                if (Mathf.Abs(step - semitones) < Mathf.Abs(nearest - semitones)) nearest = step;
            Play(chimes[Key(nearest, bright)], volume, Mathf.Pow(2, (semitones - nearest) / 12f), 0, delay);
            Chimes++;
        }

        void Update()
        {
            var world = game ? game.World : null;
            var menu = game ? game.Menu : null;
            if (world == null || menu == null) return;
            var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (world != seen) Fresh(world);

            // A pause and the results hold the drive still; the start screen plays it quietly behind the menu.
            var wanted = game.Paused || menu.Current == GameMenu.Page.Results ? 0 : menu.OnStartScreen ? 0.55f : 1;
            gate = Mathf.MoveTowards(gate, wanted, 3 * dt);
            var player = world.player;
            var ratio = Mathf.Clamp01(player.v / PlayerCar.TopSpeed);
            var cockpit = game.cameraRig && game.cameraRig.mode == CameraMode.Cockpit;

            Engine(player, dt, cockpit);
            Road(world, player, ratio, dt, cockpit);
            if (wanted > 0) Events(world, player);
            Modes(menu);
        }

        /// <summary>A new world has replaced the old one: forget everything counted about it.</summary>
        void Fresh(DriveWorld world)
        {
            seen = world;
            hits = world.hits;
            along = null;
        }

        void Engine(PlayerCar player, float dt, bool cockpit)
        {
            var revs = Mathf.InverseLerp(0.15f, 0.88f, player.revs);
            var pitch = Mathf.Lerp(IdlePitch, RedlinePitch, revs);

            // Lifting off for a gear change cuts the engine for a moment.
            if (player.gear != gear)
            {
                gear = player.gear;
                dipLeft = Dip;
            }
            dipLeft -= dt;
            var cutting = dipLeft > 0;
            dip = Mathf.MoveTowards(dip, cutting ? 0.5f : 1, 12 * dt);

            // The pedal, or the car's own acceleration when a mode holds it to a speed.
            var pedal = player.pedal > 0.05f ? 0 : game.LastControls.throttle;
            if (player.v < player.least) pedal = 1;
            load = Mathf.MoveTowards(load, cutting ? 0 : pedal, (cutting ? 20 : 5) * dt);

            var loudness = (0.24f + 0.12f * revs + 0.2f * load) * dip * (cockpit ? 1 : 0.8f) * gate * masterVolume;
            // Equal-power blend between the smooth sound and the rough one.
            engineOff.volume = loudness * Mathf.Cos(load * Mathf.PI / 2);
            engineOn.volume = loudness * Mathf.Sin(load * Mathf.PI / 2);
            engineOff.pitch = engineOn.pitch = pitch;
            var bright = Mathf.Lerp(2400, 5000, revs * 0.6f + load * 0.4f) * (cockpit ? 1 : 0.8f);
            engineOffFilter.cutoffFrequency = engineOnFilter.cutoffFrequency = bright;
        }

        void Road(DriveWorld world, PlayerCar player, float ratio, float dt, bool cockpit)
        {
            // Eased everywhere, so nothing cuts in or out in one step, which would pop.
            tyreVolume = Mathf.MoveTowards(tyreVolume, Mathf.Clamp01(ratio * 1.4f) * 0.25f, 1.5f * dt);
            tyres.volume = tyreVolume * gate * masterVolume;
            tyres.pitch = 0.8f + ratio * 0.6f;
            // Wet road: a hiss that only gets going at speed.
            hissVolume = Mathf.MoveTowards(hissVolume, ratio * ratio * 0.14f, 1.5f * dt);
            hiss.volume = hissVolume * gate * masterVolume;
            hiss.pitch = 0.9f + ratio * 0.3f;
            // The wind is the sound of speed: faint in town, a roar at the top.
            wind.volume = (0.04f + 0.5f * Mathf.Pow(ratio, 1.8f)) * (cockpit ? 0.7f : 1) * gate * masterVolume;
            wind.pitch = 0.9f + ratio * 0.4f;
            windFilter.cutoffFrequency = Mathf.Lerp(800, 3200, ratio);

            // Tyres cry under hard braking at speed, and when swerved hard at speed.
            var braking = Mathf.Clamp01((player.pedal - 0.4f) / 0.6f) * Mathf.Clamp01((player.v - 20) / 30);
            var swerving = player.v > 35 ? Mathf.Clamp01((Mathf.Abs(player.vx) - 4.5f) / 1.8f) * 0.7f : 0;
            squealVolume = Mathf.MoveTowards(squealVolume, Mathf.Max(braking, swerving) * 0.22f, 2 * dt);
            squeal.volume = squealVolume * gate * masterVolume;
            squeal.pitch = 0.85f + ratio * 0.3f;

            // The barrier, scraped along: only while the car is pressed against it.
            var scraping = Mathf.Abs(player.x) >= RoadModel.Limit - 0.03f && player.v > 2;
            scrapeVolume = Mathf.MoveTowards(scrapeVolume, scraping ? Mathf.Clamp01(player.v / 30) * 0.5f : 0, 8 * dt);
            scrape.volume = scrapeVolume * gate * masterVolume;
            scrape.pitch = 0.8f + ratio * 0.5f;
        }

        /// <summary>Bumps and cars passing, as they happen.</summary>
        void Events(DriveWorld world, PlayerCar player)
        {
            if (world.hits != hits)
            {
                hits = world.hits;
                var weight = Mathf.Clamp01(world.lastHit / 14);
                Play(crash, Mathf.Lerp(0.4f, 1, weight), Mathf.Lerp(1.15f, 0.9f, weight));
                Crashes++;
            }

            var traffic = world.traffic;
            if (along == null)
            {
                along = new float[traffic.Length];
                for (var i = 0; i < traffic.Length; i++) along[i] = (float)(traffic[i].s - player.s);
                return;
            }
            for (var i = 0; i < traffic.Length; i++)
            {
                var car = traffic[i];
                var now = (float)(car.s - player.s);
                var before = along[i];
                along[i] = now;
                // Level with the player, from either side; a car moved to the other end of the road is not a pass.
                if ((before > 0) == (now > 0) || Mathf.Abs(now - before) > 20) continue;
                var closing = Mathf.Abs(car.v - player.v);
                var apart = car.x - player.x;
                if (world.touched || closing < 6 || Mathf.Abs(apart) > WhooshReach) continue;
                var speed = Mathf.Clamp01(closing / FullWhoosh);
                // A car in the next lane is loud; one across the road, quieter.
                var near = Mathf.Lerp(1, 0.3f, Mathf.InverseLerp(1.8f, RoadModel.Wall, Mathf.Abs(apart)));
                Play(whoosh, 0.9f * Mathf.Pow(speed, 1.2f) * near, 0.75f + 0.5f * speed + 0.15f * near,
                    Mathf.Clamp(apart / WhooshReach, -0.8f, 0.8f));
                Whooshes++;
            }
        }

        /// <summary>The countdown and the Close calls chimes.</summary>
        void Modes(GameMenu menu)
        {
            if (game.Run != run)
            {
                run = game.Run;
                countdown = int.MaxValue;
                var fresh = run as CloseCalls;
                calls = fresh?.Calls ?? 0;
                breaks = fresh?.Breaks ?? 0;
            }
            if (run == null || menu.OnStartScreen) return;

            if (countdown > 0)
            {
                var whole = Mathf.CeilToInt(run.Waiting);
                if (whole < countdown)
                {
                    countdown = whole;
                    if (whole > 0) Play(countBeep, 0.7f);
                    else Play(goBeep, 0.8f);
                }
            }

            if (run is CloseCalls close)
            {
                if (close.Calls != calls)
                {
                    calls = close.Calls;
                    // Each call in a chain climbs a step of the scale.
                    var step = Scale[Mathf.Clamp(close.Chain - 1, 0, Scale.Length - 1)];
                    Note(step, close.LastVery, 0.8f, 0);
                    Note(step + 7, close.LastVery, 0.6f, 0.08f);
                    if (close.LastVery) Note(step + 12, true, 0.5f, 0.16f);
                }
                if (close.Breaks != breaks)
                {
                    breaks = close.Breaks;
                    Play(lost, 0.7f);
                }
            }
        }
    }
}
