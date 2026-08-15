using UnityEngine;
using UnityEditor;
using System.IO;

public static class ProcessSpikeSprites
{
    [MenuItem("Tools/Process Spike Sprites Transparency")]
    public static void ProcessSpikesTexture()
    {
        string path = "Assets/Assets/Dungeon Tale/Assets/Sprites/Spikes.png";
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError($"[ProcessSpikeSprites] Could not find TextureImporter for {path}");
            return;
        }

        bool originalIsReadable = importer.isReadable;
        TextureImporterCompression originalCompression = importer.textureCompression;

        importer.isReadable = true;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
        importer.SaveAndReimport();

        byte[] fileData = File.ReadAllBytes(path);
        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        tex.LoadImage(fileData);

        Color32[] pixels = tex.GetPixels32();
        int width = tex.width;
        int height = tex.height;
        int modifiedCount = 0;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                Color32 c = pixels[i];
                if (c.a == 0) continue;

                int tileX = x % 16;
                int tileY = y % 16;

                // 1. Tan/beige baked floor background
                bool isTanFloor = (c.r >= 130 && c.r <= 245) && (c.g >= 100 && c.g <= 215) && (c.b >= 65 && c.b <= 180) && (c.r > c.g && c.g > c.b);

                // 2. Dark green moss stone tile background fill (#253626)
                bool isGreenStoneBackground = (c.g >= 15 && c.g <= 80) && (c.g >= c.r - 8) && (c.g >= c.b) && (c.r <= 80) && (c.b <= 75);

                // 3. Black outer border tile seam
                bool isOuterSeam = (tileX == 0 || tileX == 15 || tileY == 0 || tileY == 15) && (c.r <= 40 && c.g <= 40 && c.b <= 40);

                if (isTanFloor || isGreenStoneBackground || isOuterSeam)
                {
                    pixels[i] = new Color32(0, 0, 0, 0);
                    modifiedCount++;
                }
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();

        byte[] pngData = tex.EncodeToPNG();
        File.WriteAllBytes(path, pngData);
        Object.DestroyImmediate(tex);

        importer.isReadable = originalIsReadable;
        importer.textureCompression = originalCompression;
        importer.alphaIsTransparency = true;
        importer.SaveAndReimport();

        Debug.Log($"[ProcessSpikeSprites] Successfully processed {path} — cleared {modifiedCount} baked floor pixels.");
    }
}
