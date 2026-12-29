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
