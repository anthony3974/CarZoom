namespace CarGame.Core
{
    /// <summary>
    /// A way to play, as offered on the mode screen. A new mode is added to <see cref="All"/>; its
    /// rules belong in the game, picked by comparing <see cref="DrivingGame.Mode"/>.
    /// </summary>
    public sealed class GameMode
    {
        /// <summary>The peaceful drive: no score, no crash, no end.</summary>
        public static readonly GameMode Arcade = new GameMode("ARCADE", "No score, no end. Bump and keep going.");

        /// <summary>A set distance against the clock. See <see cref="Core.TimeAttack"/>.</summary>
        public static readonly GameMode TimeAttack = new GameMode("TIME ATTACK", "3 km as fast as you can.");

        /// <summary>Every mode that can be played, in the order shown.</summary>
        public static readonly GameMode[] All = { Arcade, TimeAttack };

        public readonly string name, summary;

        GameMode(string name, string summary)
        {
            this.name = name;
            this.summary = summary;
        }
    }
}
