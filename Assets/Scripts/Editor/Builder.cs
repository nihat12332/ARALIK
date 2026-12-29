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

        // Uses the game's actual sight grid, nav grid, entity renderer and collider. No scene asset is saved.
        public static void CheckVisibility()
        {
            string output = System.Environment.GetEnvironmentVariable("NO_RETURN_QA_DIR");
            var record = new StringBuilder();
            void Expect(string name, bool ok)
            {
                record.AppendLine(name + "=" + ok);
                if (!ok) throw new System.Exception("Visibility check failed: " + name);
            }
            LevelRuntime runtime = null;
            try
            {
                var grid = new LevelBlueprint(10, 5, 3f);
                for (int x = 1; x <= 8; x++)
                {
                    grid.C(x, 2).open = true;
                    grid.C(x, 2).floor = 0f;
                    grid.C(x, 2).ceil = 3f;
                }
                grid.E(3, 2, 0) = new Edge(EdgeKind.Door);
                var visibility = new GridOcclusion(grid);
                Vector3 eye = grid.Center(2, 2) + Vector3.up * 1.5f;
                Vector3 target = grid.Center(7, 2) + Vector3.up * 1.5f;
                int far = grid.IndexOf(target);
                visibility.SetBlocked(3, 2, 0, true);
                visibility.Update(eye, 40f);
                int closed = visibility.VisibleCells;
                Expect("closed_hides_far_cell", !visibility.visible[far]);
                Expect("closed_blocks_line_of_sight", !visibility.Clear(eye, target));
                visibility.SetBlocked(3, 2, 0, false);
                visibility.Update(eye, 40f);
                Expect("opening_from_same_camera_reveals_target", visibility.visible[far] && visibility.Clear(eye, target));
                record.AppendLine($"visible_cells_closed={closed}; open={visibility.VisibleCells}");
                Expect("unchanged_camera_reuses_visibility", !visibility.Update(eye, 40f));
                visibility.SetBlocked(3, 2, 0, true);
                visibility.Update(eye, 40f);
                Expect("closing_again_invalidates_visibility", !visibility.visible[far]);
                visibility.Update(target, 40f);
                Expect("crossed_door_view_reverses", visibility.visible[far] && !visibility.visible[grid.IndexOf(eye)]);

                runtime = LevelRuntime.Create();
                runtime.level = grid;
                var padObject = new GameObject("QA keypad");
                padObject.transform.SetParent(runtime.transform, false);
                var pad = padObject.AddComponent<KeypadView>();
                pad.Init(new EntityDef{ id=1, kind=EntityKind.Keypad, prop="tus_takimi", pos=target-Vector3.up*0.4f },runtime);
                var renders = pad.GetComponentsInChildren<MeshRenderer>(true);
                var triggers = pad.GetComponentsInChildren<Collider>(true);
                int state = pad.state;
                pad.SetVisible(false);
                Expect("offscreen_renderer_disabled_only", renders.Length > 0 && renders.All(x => x.forceRenderingOff));
                Expect("offscreen_colliders_remain_active", triggers.Any(x=>x.enabled && x.gameObject.activeInHierarchy));
                Expect("offscreen_interaction_retains_state", pad.Usable && pad.state == state && pad.gameObject.activeInHierarchy);
                pad.Change(2, true);
                pad.SetVisible(true);
                Expect("updated_state_survives_reveal", pad.state == 2 && renders.All(x=>!x.forceRenderingOff));
                Expect("prefab_has_lod_group", pad.GetComponentsInChildren<LODGroup>(true).Length>0);

                PropTable.EnsureLoaded();
                var generated = Generator.Create(Biome.Office, 1987UL, 1, 2, false);
                var vis = new GridOcclusion(generated);
                Vector3 at = generated.start + Vector3.up*1.6f;
                vis.Update(at, 48f);
                int total = generated.cells.Count(x=>x.open);
                int visible = vis.VisibleCells;
                record.AppendLine($"office_seed1987_open_cells={total}; currently_visible={visible}");
                Expect("generated_office_culls_cells_not_world", visible>0 && visible<total && generated.entities.Count>0);
                record.AppendLine("RESULT PASSED");
                Debug.Log("NO_RETURN_VISIBILITY: PASSED");
            }
            finally
            {
                if (runtime!=null) Object.DestroyImmediate(runtime.gameObject);
                if (!string.IsNullOrEmpty(output))
                    File.WriteAllText(Path.Combine(output, "visibility.txt"), record.ToString(), new UTF8Encoding(false));
            }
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
