using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Aralik.EditorTools
{
    /// <summary>Makes the Windows player.</summary>
    public static class Builder
    {
        const string MissingCloud = "Unity Cloud proje bağlantısı yok. Edit > Project Settings > Services içinde kendi organizasyonunuzu ve projenizi bağlayın. Yerel kod farklı evlerde çalışmaz.";

        static bool CloudBound() => CloudProjectSettings.projectBound &&
            System.Guid.TryParse(CloudProjectSettings.projectId, out var projectId) && projectId != System.Guid.Empty;

        [MenuItem("NO RETURN/Yayın/İnternet için Windows paketi")]
        public static void BuildRelayWindows()
        {
            if (!CloudBound())
            {
                EditorUtility.DisplayDialog("NO RETURN — Unity Relay", MissingCloud, "Tamam");
                return;
            }
            string destination = EditorUtility.OpenFolderPanel("NO RETURN — boş bir Windows çıktı klasörü seçin", "", "");
            if (string.IsNullOrEmpty(destination)) return;
            if (Directory.EnumerateFileSystemEntries(destination).Any())
            {
                EditorUtility.DisplayDialog("Çıktı klasörü boş olmalı", "Önceki sürümün üzerine yazmamak için boş bir klasör seçin.", "Tamam");
                return;
            }
            string result = Windows(destination, 1);
            Debug.Log("NO_RETURN_RELAY_BUILD: " + result);
            EditorUtility.DisplayDialog("NO RETURN — Derleme sonucu", result + "\nCloud bağlantısı canlı Relay erişimini kanıtlamaz. İnternet kodunu iki farklı ağda test edin.", "Tamam");
        }

        // Batch entry for CI. Never label a LAN-only player as Relay-enabled.
        public static void ReleaseRelayWindows()
        {
            if (!CloudBound()) throw new System.InvalidOperationException(MissingCloud);
            ReleaseWindows();
        }

        public static void CheckRelease()
        {
            string output = System.Environment.GetEnvironmentVariable("NO_RETURN_QA_DIR");
            if (string.IsNullOrWhiteSpace(output)) throw new System.InvalidOperationException("NO_RETURN_QA_DIR is required");
            Directory.CreateDirectory(output);
            var result = new StringBuilder();
            result.AppendLine("cloud_bound=" + CloudBound());
            result.AppendLine("product=" + PlayerSettings.productName + ", version=" + PlayerSettings.bundleVersion);
            if (!CloudBound())
            {
                bool blocked = false;
                try { ReleaseRelayWindows(); }
                catch (System.InvalidOperationException error) when (error.Message == MissingCloud) { blocked = true; }
                if (!blocked) throw new System.Exception("Unlinked online build was not blocked");
                result.AppendLine("unlinked_release_blocked=True");
            }
            bool failed = false;
            Generator.Lenient = false;
            for (int chapter = 0; chapter < 9; chapter++)
            {
                foreach (int players in new int[]{1, 8})
                {
                    int difficulty = players == 1 ? 1 : 3;
                    string run = Preview.Seeds(chapter, 1987, 8, difficulty, players);
                    failed |= !run.Contains(", 0 failed,");
                    result.AppendLine("players=" + players + ", difficulty=" + difficulty + ", " + run.Trim());
                    File.WriteAllText(Path.Combine(output, "blueprints.txt"), result.ToString(), new UTF8Encoding(false));
                }
            }
            Debug.Log("NO_RETURN_QA: " + (failed ? "FAILED" : "PASSED"));
            if (failed) throw new System.Exception("See blueprints.txt for the rejected seed");
        }

        public static void ReleaseWindows()
        {
            string folder = System.Environment.GetEnvironmentVariable("NO_RETURN_BUILD_DIR");
            if (string.IsNullOrWhiteSpace(folder)) throw new System.InvalidOperationException("NO_RETURN_BUILD_DIR is required");
            string result = Windows(folder, 1);
            Debug.Log("NO_RETURN_BUILD: " + result);
            if (!result.StartsWith("Succeeded", System.StringComparison.Ordinal)) throw new System.Exception(result);
        }

        public static string Windows(string folder, int final)
        {
            Directory.CreateDirectory(folder);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Boot.unity", "Assets/Scenes/Level.unity" },
                locationPathName = Path.Combine(folder, PlayerSettings.productName + ".exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = final > 0 ? BuildOptions.CompressWithLz4HC : final < 0 ? BuildOptions.BuildScriptsOnly | BuildOptions.CompressWithLz4 : BuildOptions.CompressWithLz4,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            var text = new StringBuilder();
            text.AppendLine($"{summary.result} {summary.totalSize / 1048576f:0} MB {summary.totalTime.TotalSeconds:0} s, errors {summary.totalErrors}, warnings {summary.totalWarnings}");
            foreach (BuildStep step in report.steps)
            {
                foreach (BuildStepMessage message in step.messages.Where(m => m.type == LogType.Error || m.type == LogType.Exception).Take(12))
                {
                    text.AppendLine(message.content);
                }
            }
            return text.ToString();
        }

        /// <summary>What takes the space in the last build.</summary>
        public static string Sizes()
        {
            BuildReport report = BuildReport.GetLatestReport();
            if (report == null)
            {
                return "no report";
            }
            var text = new StringBuilder();
            var assets = report.packedAssets.SelectMany(p => p.contents).ToArray();
            foreach (var group in assets.GroupBy(a => a.type.Name).OrderByDescending(g => g.Sum(a => (long)a.packedSize)).Take(10))
            {
                text.AppendLine($"{group.Key} {group.Sum(a => (long)a.packedSize) / 1048576f:0.0} MB ({group.Count()})");
            }
            foreach (var asset in assets.OrderByDescending(a => a.packedSize).Take(14))
            {
                text.AppendLine($"{asset.packedSize / 1048576f:0.0} MB {asset.sourceAssetPath}");
            }
            return text.ToString();
        }
    }
}
