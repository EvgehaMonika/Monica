// Run with: unity command script eval --file Tools/FaceBoxes.cs
// Writes Resources/DG/faces.txt: for every character, the box its idle animation covers inside a frame
// ("folder;x;y;w;h", pixels from the bottom left). The game crops card and speech portraits to the head from it.
var root = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Resources/DG");
var lines = new System.Collections.Generic.List<string>();
foreach (var dir in System.IO.Directory.GetDirectories(root))
{
    var folder = System.IO.Path.GetFileName(dir);
    if (folder == "BG" || folder == "Chest" || folder == "Trap") continue;
    string file = null;
    foreach (var n in new[] { "Idle", "Idle_2", "Walk" })
        if (System.IO.File.Exists(System.IO.Path.Combine(dir, n + ".png"))) { file = System.IO.Path.Combine(dir, n + ".png"); break; }
    if (file == null) continue;
    var t = new UnityEngine.Texture2D(2, 2);
    t.LoadImage(System.IO.File.ReadAllBytes(file));
    int h = t.height, frames = UnityEngine.Mathf.Max(1, t.width / h);
    int x0 = h, y0 = h, x1 = -1, y1 = -1;
    var px = t.GetPixels32();
    for (var f = 0; f < frames; f++)
        for (var y = 0; y < h; y++)
            for (var x = 0; x < h; x++)
                if (px[y * t.width + f * h + x].a > 128)
                {
                    x0 = UnityEngine.Mathf.Min(x0, x); x1 = UnityEngine.Mathf.Max(x1, x);
                    y0 = UnityEngine.Mathf.Min(y0, y); y1 = UnityEngine.Mathf.Max(y1, y);
                }
    if (x1 >= 0) lines.Add($"{folder};{x0};{y0};{x1 - x0 + 1};{y1 - y0 + 1}");
    UnityEngine.Object.DestroyImmediate(t);
}
System.IO.File.WriteAllText(System.IO.Path.Combine(root, "faces.txt"), string.Join("\n", lines));
UnityEditor.AssetDatabase.Refresh();
return lines.Count + " faces: " + string.Join(" | ", lines.GetRange(0, 3));
