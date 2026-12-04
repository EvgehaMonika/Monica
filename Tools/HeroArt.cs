// Run with: unity command script eval --file Tools/HeroArt.cs
// Draws Resources/DG/Hero/{Idle,Walk,Hurt}.png: the player's manager, redrawn from the team's 32 px sketch
// in the character sprites' style (48 px frames, dark outline, three tones lit from the top left).
// Green hood with gold trim, purple fringe, red eyes, green tunic with the grey emblem, ochre trousers.
const int S = 48;
UnityEngine.Color C(float r, float g, float b) => new UnityEngine.Color(r, g, b, 1f);
var pal = new System.Collections.Generic.Dictionary<char, UnityEngine.Color>
{
    ['G'] = C(0.17f, 0.47f, 0.24f), ['g'] = C(0.08f, 0.27f, 0.15f), ['L'] = C(0.33f, 0.66f, 0.34f),
    ['Y'] = C(0.98f, 0.83f, 0.4f), ['y'] = C(0.66f, 0.52f, 0.25f),
    ['F'] = C(0.93f, 0.89f, 0.68f), ['f'] = C(0.72f, 0.66f, 0.48f),
    ['H'] = C(0.18f, 0.09f, 0.36f), ['h'] = C(0.33f, 0.2f, 0.56f),
    ['R'] = C(0.95f, 0.12f, 0.1f), ['M'] = C(0.2f, 0.06f, 0.06f),
    ['S'] = C(0.3f, 0.31f, 0.35f), ['W'] = C(0.93f, 0.93f, 0.93f),
    ['T'] = C(0.74f, 0.62f, 0.33f), ['t'] = C(0.5f, 0.4f, 0.2f), ['B'] = C(0.22f, 0.16f, 0.12f),
};
var outline = C(0.06f, 0.04f, 0.05f);

// parts, top row first; '.' is empty
var head = new[]
{
    "....yYYYYy....",
    "...YGGLLGGY...",
    "..YGLLGGGGGy..",
    "..GGHhHHhHGGy.",
    ".gGHhHHHHHHGG.",
    ".gGFFFFFFFfGg.",
    ".gGFRFFFRffGg.",
    ".gGFFFFFFffGg.",
    ".gGfFFMMFffGg.",
    "gGGyfFFFFfyGG.",
    "gg....ff....g.",
};
var blink = "..GFffFFffffg.".Replace('.', '.'); // eyes shut: the eye row without red
var torso = new[]
{
    "..yGGGGGGGGy..",
    ".YGLGGGGGGGgY.",
    "YGLGSSSSSGGgGY",
    "GGLGSWWWSGGgGG",
    "GGGGSWSSSGGgGG",
    "yGGGSWWWSGGgGy",
    ".GGGSSSSSGGgG.",
    "..GGGGGGGGgg..",
    "..yYYYYYYYYy..",
};
var hands = "F............F"; // under the sleeves
string[] Legs(int step) => step switch
{
    1 => new[] { "..TTTt.TTTt...", "..TTt...TTt...", ".TTt.....TTt..", ".BBB.....BBB..", },   // stride
    2 => new[] { "...TTTtTTTt...", "...TTt.TTt....", "...TTt.TTt....", "...BBB.BBB....", },   // passing
    3 => new[] { "..TTTt.TTTt...", "...TTt.TTt....", "..TTt...TTt...", "..BBB....BBB..", },   // other stride
    _ => new[] { "...TTTt.TTTt..", "...TTTt.TTTt..", "...TTt...TTt..", "...BBB...BBB..", },   // standing
};

UnityEngine.Color[] Frame(int bob, int legs, bool shut, int swing, bool hurt, int lean)
{
    var px = new UnityEngine.Color[S * S];
    void Blit(string[] rows, int left, int top)
    {
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
            {
                var ch = rows[r][c];
                if (ch == '.') continue;
                int x = left + c, y = top - r;
                if (x >= 0 && y >= 0 && x < S && y < S) px[y * S + x] = pal[ch];
            }
    }
    const int left = 17;
    var l = Legs(legs);
    Blit(l, left, 3);                                           // legs: rows 3..0
    var torsoTop = 3 + torso.Length + bob;
    Blit(torso, left + lean, torsoTop);
    // sleeves end in hands that swing against the stride
    Blit(new[] { "F" }, left + lean, torsoTop - torso.Length + 2 + swing);
    Blit(new[] { "F" }, left + lean + 13, torsoTop - torso.Length + 2 - swing);
    var headTop = torsoTop + head.Length;
    var h = (string[])head.Clone();
    if (shut) h[6] = ".gGFffFFfffGg.";
    Blit(h, left + lean, headTop);
    if (hurt)
        for (var i = 0; i < px.Length; i++)
            if (px[i].a > 0) px[i] = UnityEngine.Color.Lerp(px[i], C(1f, 0.35f, 0.3f), 0.45f);
    // the dark outline every character sprite has
    var o = (UnityEngine.Color[])px.Clone();
    for (var y = 0; y < S; y++)
        for (var x = 0; x < S; x++)
        {
            if (px[y * S + x].a > 0.5f) continue;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < S && ny < S && px[ny * S + nx].a > 0.5f) { o[y * S + x] = outline; break; }
            }
        }
    return o;
}

var dir = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Resources/DG/Hero");
System.IO.Directory.CreateDirectory(dir);
void Save(string name, UnityEngine.Color[][] frames)
{
    var tex = new UnityEngine.Texture2D(S * frames.Length, S, UnityEngine.TextureFormat.RGBA32, false);
    var all = new UnityEngine.Color[S * frames.Length * S];
    for (var f = 0; f < frames.Length; f++)
        for (var y = 0; y < S; y++)
            for (var x = 0; x < S; x++)
                all[y * S * frames.Length + f * S + x] = frames[f][y * S + x];
    tex.SetPixels(all);
    tex.Apply();
    System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), UnityEngine.ImageConversion.EncodeToPNG(tex));
}
// idle: breathes, blinks on the last frame
Save("Idle", new[] { Frame(0, 0, false, 0, false, 0), Frame(1, 0, false, 0, false, 0), Frame(1, 0, false, 0, false, 0), Frame(0, 0, true, 0, false, 0) });
// walk: stride, pass, other stride, pass; hands swing, body bobs on the passing frames
Save("Walk", new[] { Frame(0, 1, false, 1, false, 0), Frame(1, 2, false, 0, false, 0), Frame(0, 3, false, -1, false, 0), Frame(1, 2, false, 0, false, 0) });
// hurt: flinches back, flushed red
Save("Hurt", new[] { Frame(0, 0, true, 0, true, -1), Frame(0, 0, true, 0, false, -1) });
UnityEditor.AssetDatabase.Refresh();
return "hero drawn";
