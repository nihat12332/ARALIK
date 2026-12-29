using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Aralik
{
    /// <summary>Command line of the game. Used for automatic tests, benchmarks and quick starts.</summary>
    public static class Launch
    {
        static readonly Dictionary<string, string> options = new Dictionary<string, string>();
        public static bool NoBackdrop => Has("nobackdrop") || Application.isBatchMode;

        public static void Parse()
        {
            options.Clear();
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 1; i < args.Length; i++)
            {
                if (!args[i].StartsWith("-"))
                {
                    continue;
                }
                string key = args[i].TrimStart('-').ToLowerInvariant();
                string value = i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "1";
                options[key] = value;
            }
            if (Has("preset"))
            {
                Quality.Fill(Settings.Data, Mathf.Clamp(Int("preset", 2), 0, 4));
            }
            if (Has("lang"))
            {
                Settings.Data.language = Text("lang", "tr");
                Loc.Set(Settings.Data.language);
            }
            if (Testing)
            {
                Save.ReadOnly = true;
            }
            if (Has("name"))
            {
                Settings.Data.playerName = Text("name", "Test");
                Settings.Data.playerId = Settings.Data.playerName;
            }
        }

        static bool? testing;

        /// <summary>Started by an automatic test. Known before anything has been loaded.</summary>
        public static bool Testing => testing ??= Application.isBatchMode || Array.Exists(Environment.GetCommandLineArgs(),
            a => a == "-autotest" || a == "-benchmark" || a == "-soak" || a == "-parade" || a == "-shots" || a == "-uitour" || a == "-floors" || a == "-testrun" || a == "-host" || a == "-join" || a == "-joinfail");

        public static bool Has(string key) => options.ContainsKey(key);
        public static string Text(string key, string fallback) => options.TryGetValue(key, out string value) ? value : fallback;
        public static int Int(string key, int fallback) => options.TryGetValue(key, out string value)
            && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : fallback;
        public static float Float(string key, float fallback) => options.TryGetValue(key, out string value)
            && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) ? number : fallback;

        /// <summary>Starts what the command line asks for. False means the normal menu.</summary>
        public static bool Run(Game game)
        {
            if (Has("autotest") || Has("soak") || Has("parade") || Has("floors") || Has("benchmark") || Has("host") || Has("join") || Has("joinfail") || Has("shots") || Has("uitour"))
            {
                Save.ReadOnly = true;
                game.gameObject.AddComponent<TestDriver>();
                return true;
            }
            if (Has("level"))
            {
                game.StartAlone(NewRun((Biome)Mathf.Clamp(Int("level", 1) - 1, 0, 8), Int("difficulty", 1), false));
                return true;
            }
            return false;
        }

        public static RunInfo NewRun(Biome biome, int difficulty, bool endless) => new RunInfo
        {
            biome = biome, difficulty = Mathf.Clamp(difficulty, 0, 3), endless = endless,
            seed = Has("seed") ? (ulong)Int("seed", 1) : Game.NewSeed(), depth = endless ? 1 : (int)biome + 1,
        };

        /// <summary>Order of the endless mode: no floor type twice in a row.</summary>
        public static Biome EndlessBiome(RunInfo run)
        {
            var random = new System.Random((int)(run.seed & 0x7FFFFFFF) + run.depth * 31);
            for (int i = 0; i < 12; i++)
            {
                var pick = (Biome)random.Next(0, 8);
                if (pick != run.biome)
                {
                    return pick;
                }
            }
            return Biome.Office;
        }
    }
}
