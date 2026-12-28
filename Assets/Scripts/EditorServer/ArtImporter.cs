using System.IO;
using UnityEditor;
using UnityEngine;

namespace Aralik.EditorServer
{
    /// <summary>Import settings for everything under Assets/Art and Assets/Resources.</summary>
    public sealed class ArtImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 4;

        void OnPreprocessTexture()
        {
            string path = assetPath;
            if (!path.StartsWith("Assets/Art/") && !path.StartsWith("Assets/Resources/"))
            {
                return;
            }
            var importer = (TextureImporter)assetImporter;
            string file = Path.GetFileNameWithoutExtension(path);
            string kind = file.Length > 2 && file[file.Length - 2] == '_' ? file.Substring(file.Length - 1) : "";
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = false;
            importer.mipmapEnabled = true;
            importer.streamingMipmaps = path.StartsWith("Assets/Art/");
            importer.anisoLevel = 1;
            importer.textureCompression = TextureImporterCompression.Compressed;
            importer.crunchedCompression = false;

            if (path.StartsWith("Assets/Resources/UI/"))
            {
                importer.mipmapEnabled = false;
                importer.streamingMipmaps = false;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.alphaIsTransparency = true;
                return;
            }
            if (path.StartsWith("Assets/Resources/Signs/"))
            {
                importer.maxTextureSize = 1024;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.anisoLevel = 4;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            if (path.StartsWith("Assets/Resources/Global/"))
            {
                Global(importer, file);
                return;
            }
            bool surface = path.StartsWith("Assets/Art/Surfaces/");
            bool character = path.StartsWith("Assets/Art/Characters/");
            importer.maxTextureSize = 2048;
            importer.anisoLevel = surface ? 8 : 2;
            importer.wrapMode = surface ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            switch (kind)
            {
                case "N":
                    importer.textureType = TextureImporterType.NormalMap;
                    importer.sRGBTexture = false;
                    break;
                case "M":
                    importer.sRGBTexture = false;
                    importer.alphaSource = TextureImporterAlphaSource.None;
                    break;
                case "E":
                    importer.sRGBTexture = true;
                    importer.alphaSource = TextureImporterAlphaSource.None;
                    break;
                default:
                    importer.sRGBTexture = true;
                    if (surface || character)
                    {
                        importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    }
                    break;
            }
        }

        static void Global(TextureImporter importer, string file)
        {
            importer.streamingMipmaps = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.sRGBTexture = false;
            switch (file)
            {
                case "stains":
                    importer.sRGBTexture = true;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.anisoLevel = 4;
                    break;
                case "water_n":
                    importer.textureType = TextureImporterType.NormalMap;
                    break;
                case "cookie":
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    break;
                case "smoke":
                case "dot":
                    importer.sRGBTexture = true;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.alphaIsTransparency = true;
                    break;
            }
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Art/"))
            {
                return;
            }
            var importer = (ModelImporter)assetImporter;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.isReadable = false;
            importer.addCollider = false;
            importer.generateSecondaryUV = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Resources/Audio/"))
            {
                return;
            }
            var importer = (AudioImporter)assetImporter;
            string file = System.IO.Path.GetFileName(assetPath);
            bool wide = file.StartsWith("amb_") || file.StartsWith("music_");
            bool longClip = wide || assetPath.Contains("/Voice/") || new System.IO.FileInfo(assetPath).Length > 600000;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.CompressedInMemory;
            settings.compressionFormat = longClip ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
            settings.quality = wide ? 0.6f : 0.5f;
            settings.preloadAudioData = true;
            importer.defaultSampleSettings = settings;
            importer.loadInBackground = longClip;
            importer.forceToMono = !wide;
        }
    }
}
