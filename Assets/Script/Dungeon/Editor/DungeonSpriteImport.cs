using UnityEditor;
using UnityEngine;

// Pixel art in Resources/DG: crisp (no filtering), uncompressed, no mipmaps, full size.
public class DungeonSpriteImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/DG/")) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.filterMode = FilterMode.Point;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.mipmapEnabled = false;
        ti.maxTextureSize = 4096;
        ti.npotScale = TextureImporterNPOTScale.None;
    }
}
