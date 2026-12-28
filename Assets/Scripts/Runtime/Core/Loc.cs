using System.Collections.Generic;
using UnityEngine;

namespace Aralik
{
    /// <summary>Turkish and English texts. Files hold "key = value" lines, longer documents start with "# key".</summary>
    public static class Loc
    {
        static readonly Dictionary<string, string> texts = new Dictionary<string, string>();
        static readonly Dictionary<string, string> fallback = new Dictionary<string, string>();
        static bool loaded;

        public static string Language { get; private set; } = "tr";
        public static event System.Action Changed;

        public static void Set(string language)
        {
            Language = language == "en" ? "en" : "tr";
            texts.Clear();
            fallback.Clear();
            Read("Text/" + Language, texts);
            Read("Text/docs_" + Language, texts);
            Read("Text/en", fallback);
            Read("Text/docs_en", fallback);
            if (!Online.Linked)
            {
                // a build without Unity services must not send anybody to the internet code
                WithoutRelay(texts);
                WithoutRelay(fallback);
            }
            loaded = true;
            Changed?.Invoke();
        }

        /// <summary>Texts called "key@local" replace "key".</summary>
        static void WithoutRelay(Dictionary<string, string> into)
        {
            foreach (string key in new List<string>(into.Keys))
            {
                if (key.EndsWith("@local"))
                {
                    into[key.Substring(0, key.Length - 6)] = into[key];
                }
            }
        }

        static void Read(string path, Dictionary<string, string> into)
        {
            TextAsset asset = Resources.Load<TextAsset>(path);
            if (asset == null)
            {
                return;
            }
            string current = null;
            var block = new System.Text.StringBuilder();
            void Flush()
            {
                if (current != null)
                {
                    into[current] = block.ToString().Trim('\n', '\r', ' ');
                }
                current = null;
                block.Clear();
            }
            foreach (string raw in asset.text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.StartsWith("# "))
                {
                    Flush();
                    current = line.Substring(2).Trim();
                    continue;
                }
                if (current != null)
                {
                    block.Append(line).Append('\n');
                    continue;
                }
                int at = line.IndexOf('=');
                if (at > 0 && !line.StartsWith("//"))
                {
                    into[line.Substring(0, at).Trim()] = line.Substring(at + 1).Trim().Replace("\\n", "\n");
                }
            }
            Flush();
            Resources.UnloadAsset(asset);
        }

        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key))
            {
                return "";
            }
            if (!loaded)
            {
                Set(Language);
            }
            if (texts.TryGetValue(key, out string value) || fallback.TryGetValue(key, out value))
            {
                return value;
            }
            return key;
        }

        /// <summary>Text of a reason: a key, followed by its arguments after '|'.</summary>
        public static string Reason(string reason)
        {
            string[] parts = (reason ?? "").Split('|');
            string text = T(parts[0]);
            try
            {
                var values = new object[4];
                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = i + 1 < parts.Length ? parts[i + 1] : "?";
                }
                return string.Format(text, values);
            }
            catch (System.FormatException)
            {
                return text;
            }
        }

        public static bool Has(string key) => texts.ContainsKey(key) || fallback.ContainsKey(key);

        public static string T(string key, object a) => string.Format(T(key), a);
        public static string T(string key, object a, object b) => string.Format(T(key), a, b);
        public static string T(string key, object a, object b, object c) => string.Format(T(key), a, b, c);

        static readonly Dictionary<string, bool> translated = new Dictionary<string, bool>();

        /// <summary>Signs exist once per language when they carry words.</summary>
        public static string Image(string name)
        {
            string local = name + "_" + Language;
            if (!translated.TryGetValue(local, out bool exists))
            {
                exists = Bank.Texture("Signs/" + local) != null;
                translated[local] = exists;
            }
            return exists ? local : name;
        }
    }
}
