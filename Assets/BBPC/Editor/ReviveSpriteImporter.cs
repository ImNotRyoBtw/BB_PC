using UnityEditor;
using UnityEngine;

namespace BBPC.Editor
{
    // Sprites exported from CDN death bundles (Resources/RecoveredSkins606/Revive/**/Sprite): single sprites, bilinear, no mipmaps,
    // no NPOT rescale and uncompressed, as the Image sprite-swap animation expects the original pixels.
    public sealed class ReviveSpriteImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 2;

        private void OnPreprocessTexture()
        {
            // Also the rival (CPU) note sprites exported from the APK: Resources/Recovered606/Rival/*.png
            if ((!assetPath.StartsWith("Assets/BBPC/Resources/RecoveredSkins606/Revive/") && !assetPath.StartsWith("Assets/BBPC/Resources/Recovered606/Rival/")) || !assetPath.EndsWith(".png")) return;
            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 100;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            var settings = new TextureImporterSettings(); importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect; settings.spriteAlignment = (int)SpriteAlignment.Center;
            importer.SetTextureSettings(settings);
        }
    }
}
