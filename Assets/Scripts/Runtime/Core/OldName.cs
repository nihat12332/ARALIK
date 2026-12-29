using System;
using System.IO;
using UnityEngine;

namespace Aralik
{
    /// <summary>The game was called ARALIK before. Windows keeps the files of a game under its name, so they have to move once.</summary>
    public static class OldName
    {
        static readonly string[] files = { "settings.json", "progress.json", "progress.json.bak" };

        public static void MoveFiles()
        {
            if (Launch.Testing)
            {
                return;
            }
            try
            {
                string now = Application.persistentDataPath;
                string before = Path.Combine(Path.GetDirectoryName(now) ?? "", "ARALIK");
                if (!Directory.Exists(before) || string.Equals(now, before, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
                foreach (string file in files)
                {
                    string from = Path.Combine(before, file);
                    string to = Path.Combine(now, file);
                    if (File.Exists(from) && !File.Exists(to))
                    {
                        File.Copy(from, to);        // the old file stays where it is, in case the old version is started again
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("old files could not be taken over: " + e.Message);
            }
        }
    }
}
