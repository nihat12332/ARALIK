using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace Aralik
{
    /// <summary>Everything that happens to a connection, one file per start of the game. Passwords and tokens are never written.</summary>
    public static class NetLog
    {
        const int Keep = 12;
        static readonly object gate = new object();
        static StreamWriter file;
        static bool broken;

        public static string Folder { get; private set; } = "";
        public static string FilePath { get; private set; } = "";

        /// <summary>Main thread, once. Later calls may come from any thread.</summary>
        public static void Open()
        {
            lock (gate)
            {
                if (file != null || broken)
                {
                    return;
                }
                try
                {
                    Folder = Path.Combine(Application.persistentDataPath, "baglanti-gunlukleri");
                    Directory.CreateDirectory(Folder);
                    string[] old = Directory.GetFiles(Folder, "baglanti_*.log");
                    Array.Sort(old, StringComparer.Ordinal);
                    for (int i = 0; i < old.Length - Keep + 1; i++)
                    {
                        try { File.Delete(old[i]); }
                        catch (IOException) { /* another game process is still using this file */ }
                    }
                    int process = System.Diagnostics.Process.GetCurrentProcess().Id;
                    FilePath = Path.Combine(Folder, $"baglanti_{DateTime.Now:yyyyMMdd_HHmmss}_{process}.log");
                    file = new StreamWriter(new FileStream(FilePath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false)) { AutoFlush = true };
                }
                catch (Exception e)
                {
                    broken = true;
                    Debug.LogWarning("connection log: " + e.Message);
                }
            }
            Write("oyun", $"NO RETURN {Application.version}, ağ sürümü {Session.Version}, {SystemInfo.operatingSystem}, Relay {(Online.Linked ? "bağlı" : "proje kimliği yok")}");
        }

        public static void Write(string area, string text)
        {
            lock (gate)
            {
                try
                {
                    file?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{area}] {text}");
                }
                catch (Exception)
                {
                    file = null;        // a full disk must not end the game
                }
            }
        }

        public static void Close()
        {
            lock (gate)
            {
                file?.Dispose();
                file = null;
            }
        }
    }

    /// <summary>A failure with a reason the player can act on. The reason is a localisation key, arguments follow after '|'.</summary>
    public sealed class NetFault : Exception
    {
        public readonly string Reason;
        /// <summary>Trying again in another way cannot help.</summary>
        public readonly bool Final;

        public NetFault(string reason, bool final, string detail = "") : base(detail.Length > 0 ? detail : reason)
        {
            Reason = reason;
            Final = final;
        }
    }
}
