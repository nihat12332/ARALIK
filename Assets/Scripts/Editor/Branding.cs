using System.IO;
using UnityEditor;
using UnityEngine;

namespace Aralik.EditorTools
{
    public static class Branding
    {
        public static string Apply()
        {
            const string path = "Assets/Art/AralikIcon.png";
            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (icon == null) return "FAILED: icon not imported";
            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new Texture2D[] { icon });
            int[] sizes = PlayerSettings.GetIconSizesForTargetGroup(BuildTargetGroup.Standalone);
            if (sizes.Length > 0)
            {
                var icons = new Texture2D[sizes.Length];
                for (int i = 0; i < icons.Length; i++) icons[i] = icon;
                PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Standalone, icons);
            }
            AssetDatabase.SaveAssets();
            return "Windows icon assigned to " + sizes.Length + " slots";
        }
    }
}
