using System;
using UnityEngine;

namespace CarGame.Core
{
    /// <summary>The best score of one mode, saved on the device.</summary>
    public class Record
    {
        public readonly string key;
        readonly bool lowerIsBetter;
        /// <summary>A score as written on screen.</summary>
        public readonly Func<float, string> format;

        public Record(string key, bool lowerIsBetter, Func<float, string> format)
        {
            this.key = key;
            this.lowerIsBetter = lowerIsBetter;
            this.format = format;
        }

        /// <summary>The best score, or zero before the first.</summary>
        public float Best => PlayerPrefs.GetFloat(key, 0);

        /// <summary>Keeps a score if it is the best yet, and says whether it was.</summary>
        public bool Take(float score)
        {
            if (score <= 0 || Best > 0 && (lowerIsBetter ? score >= Best : score <= Best)) return false;
            PlayerPrefs.SetFloat(key, score);
            PlayerPrefs.Save();
            return true;
        }
    }
}
