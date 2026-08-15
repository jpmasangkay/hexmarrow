using UnityEngine;
using UnityEditor;
using System.IO;
using System.Text.RegularExpressions;

public static class ProcessFloorSprites
{
    [MenuItem("Tools/Process Floor Sprites Slicing (16x16 Seamless)")]
    public static void ProcessFloorSlicing()
    {
        string metaPath = "Assets/Assets/Dungeon Tale/Assets/Sprites/Atlas.png.meta";
        string assetPath = "Assets/Assets/Dungeon Tale/Assets/Sprites/Atlas.png";

        if (!File.Exists(metaPath))
        {
            Debug.LogError($"[ProcessFloorSprites] Could not find meta file at {metaPath}");
            return;
        }

        string text = File.ReadAllText(metaPath);

        // Match sprite blocks for Floor_* and Carpet_* with 20px padding and convert to 16x16
        // Example block in meta:
        // name: Floor_Wood
        // rect:
        //   serializedVersion: 2
        //   x: 206
        //   y: 190
        //   width: 20
        //   height: 20
        int count = 0;

        string pattern = @"(name:\s*(?:Floor_\w+|Carpet_\w+)\r?\n\s*rect:\r?\n\s*serializedVersion:\s*2\r?\n\s*x:\s*)(\d+)(\r?\n\s*y:\s*)(\d+)(\r?\n\s*width:\s*)(\d+)(\r?\n\s*height:\s*)(\d+)";

        string updatedText = Regex.Replace(text, pattern, match =>
        {
            int x = int.Parse(match.Groups[2].Value);
            int y = int.Parse(match.Groups[4].Value);
            int width = int.Parse(match.Groups[6].Value);
            int height = int.Parse(match.Groups[8].Value);

            if (width == 20 && height == 20)
            {
                count++;
                return $"{match.Groups[1]}{x + 2}{match.Groups[3]}{y + 2}{match.Groups[5]}16{match.Groups[7]}16";
            }
            else if (width == 16 && height == 20)
            {
                count++;
                return $"{match.Groups[1]}{x}{match.Groups[3]}{y + 2}{match.Groups[5]}16{match.Groups[7]}16";
            }

            return match.Value;
        });

        if (count > 0)
        {
            File.WriteAllText(metaPath, updatedText);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            Debug.Log($"[ProcessFloorSprites] Successfully updated {count} floor tile sprite rects to 16x16 seamless slicing in {metaPath}");
        }
        else
        {
            Debug.Log("[ProcessFloorSprites] Floor sprites are already sliced to 16x16 seamless dimensions.");
        }
    }
}
