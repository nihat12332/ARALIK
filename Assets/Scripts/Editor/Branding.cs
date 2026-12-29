using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Aralik.EditorTools
{
    public static class Branding
    {
        const string Large = "Assets/Art/Brand/NoReturnIcon.png";
        const string Small = "Assets/Art/Brand/NoReturnIconSmall.png";
        const string Logo = "Assets/Resources/UI/logo.png";

        static Texture2D Picture(string path)
        {
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.GUI;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.mipmapEnabled = path == Logo;      // the logo is shown much smaller than it is
                importer.alphaIsTransparency = true;
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Icon of the program and the logo of the menu. Small sizes show a closer look at the door.</summary>
        public static string Apply()
        {
            Texture2D large = Picture(Large);
            Texture2D small = Picture(Small);
            Texture2D logo = Picture(Logo);
            if (large == null || small == null || logo == null)
            {
                return "FAILED: pictures not imported";
            }
            PlayerSettings.productName = "NO RETURN";
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { large }, IconKind.Any);
            int[] sizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Any);
            var icons = new Texture2D[sizes.Length];
            for (int i = 0; i < sizes.Length; i++)
            {
                icons[i] = sizes[i] <= 64 ? small : large;
            }
            if (icons.Length > 0)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Standalone, icons, IconKind.Any);
            }
            AssetDatabase.SaveAssets();
            return $"icon assigned to {sizes.Length} sizes, logo {logo.width}x{logo.height}";
        }
    }
}
