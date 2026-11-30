using System;

namespace CarGame.Core
{
    /// <summary>
    /// A way to play, as offered on the mode screen. A new mode is added to <see cref="All"/>; a
    /// scored one brings its own kind of <see cref="Run"/> and a <see cref="Record"/> of the best.
    /// </summary>
    public sealed class GameMode
    {
        /// <summary>The peaceful drive: no score, no crash, no end.</summary>
        public static readonly GameMode Arcade = new GameMode("ARCADE", "No score, no end. Bump and keep going.");

        /// <summary>A set distance against the clock. See <see cref="Core.TimeAttack"/>.</summary>
        public static readonly GameMode TimeAttack = new GameMode("TIME ATTACK", "3 km as fast as you can.",
            () => new Core.TimeAttack(), new Record("timeattack.best.3000", true, Core.TimeAttack.Format));

        /// <summary>Distance until the first touch. See <see cref="Core.NoCollisions"/>.</summary>
        public static readonly GameMode NoCollisions = new GameMode("NO COLLISIONS", "One touch ends it.",
            () => new Core.NoCollisions(), new Record("nocollisions.best", false, metres => Run.Km(metres)));

        /// <summary>Distance until the third hit. See <see cref="Core.Survival"/>.</summary>
        public static readonly GameMode Survival = new GameMode("SURVIVAL", "Three hits. The pace rises.",
            () => new Core.Survival(), new Record("survival.best", false, metres => Run.Km(metres)));

        /// <summary>Points for close passes against the clock. See <see cref="Core.CloseCalls"/>.</summary>
        public static readonly GameMode CloseCalls = new GameMode("CLOSE CALLS", "Close passes, 2 minutes.",
            () => new Core.CloseCalls(), new Record("closecalls.best", false, Core.CloseCalls.Format));

        /// <summary>Every mode that can be played, in the order shown.</summary>
        public static readonly GameMode[] All = { Arcade, TimeAttack, NoCollisions, Survival, CloseCalls };

        public readonly string name, summary;
        /// <summary>The best score, in modes that have one.</summary>
        public readonly Record record;
        readonly Func<Run> start;

        GameMode(string name, string summary, Func<Run> start = null, Record record = null)
        {
            this.name = name;
            this.summary = summary;
            this.start = start;
            this.record = record;
        }

        /// <summary>A new scored run, or none in a mode that just goes on.</summary>
        public Run Start() => start?.Invoke();
    }
}
