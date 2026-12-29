using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Aralik
{
    [Serializable]
    public sealed class SaveData
    {
        public int version = 1;
        public int unlocked = 1;                                // highest campaign level reached
        public List<string> documents = new List<string>();
        public List<string> achievements = new List<string>();
        public List<int> tapes = new List<int>();
        public List<int> anchors = new List<int>();
        public List<int> endings = new List<int>();
        public int bestDepth;                                   // endless mode
        public int bestDepthPlayers = 1;
        public float playTime;
        public int deaths;
        public int revives;
        public int escapes;
        // campaign in progress (host only)
        public bool hasRun;
        public int runLevel;
        public long runSeed;
        public int runDifficulty;
        public int runTapes;
        public int runAnchors;
        public int runFlags;
        public RunKit runKit = new RunKit();
    }

    /// <summary>What the player had with him at the start of the saved level.</summary>
    [Serializable]
    public sealed class RunKit
    {
        public byte[] bag = Array.Empty<byte>();
        public float battery = 100f;
        public float sanity = 100f;
    }

    /// <summary>Progress that outlives a session. Written atomically so a crash cannot eat it.</summary>
    public static class Save
    {
        public static SaveData Data { get; private set; } = new SaveData();
        public static event Action<string> Unlocked;

        static string FilePath => Path.Combine(Application.persistentDataPath, "progress.json");

        public static bool ReadOnly;

        public static void Load()
        {
            foreach (string path in new[] { FilePath, FilePath + ".bak" })
            {
                try
                {
                    if (File.Exists(path))
                    {
                        Data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path)) ?? new SaveData();
                        return;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("progress could not be read: " + e.Message);
                }
            }
            Data = new SaveData();
        }

        public static void Write()
        {
            if (ReadOnly)
            {
                return;
            }
            try
            {
                string temporary = FilePath + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(Data, true));
                if (File.Exists(FilePath)) File.Replace(temporary, FilePath, FilePath + ".bak");
                else File.Move(temporary, FilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning("progress could not be written: " + e.Message);
            }
        }

        public static bool AddDocument(string key)
        {
            if (Data.documents.Contains(key))
            {
                return false;
            }
            Data.documents.Add(key);
            int notes = 0;
            for (int i = 1; i <= 8; i++)
            {
                notes += Data.documents.Contains("l" + i + ".team8") ? 1 : 0;
            }
            if (notes == 8)
            {
                Achieve("team8");
            }
            if (Data.documents.Count >= 12)
            {
                Achieve("archivist");
            }
            Write();
            return true;
        }

        public static void Achieve(string key)
        {
            if (Data.achievements.Contains(key))
            {
                return;
            }
            Data.achievements.Add(key);
            Write();
            Unlocked?.Invoke(key);
        }

        public static void AddOnce(List<int> list, int value)
        {
            if (!list.Contains(value))
            {
                list.Add(value);
                Write();
            }
        }

        public static readonly string[] Achievements =
        {
            "first_escape", "stairs", "archivist", "all_tapes", "all_anchors", "ending_open", "ending_home", "ending_closed",
            "silent", "unseen", "medic", "deep5", "deep10", "deep20", "secret_room", "no_torch", "team8", "exact_change", "last_train",
            "good_neighbour", "wrong_door",
        };

        public static int IndexOf(string achievement) => Array.IndexOf(Achievements, achievement);
    }
}
