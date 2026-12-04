// Run with: unity command script eval --file Tools/LaplaceArt.cs
// Draws Resources/DG/Laplace/Idle.png: Laplace, the dungeon's owner, in the character sprites' style
// (48 px frames, dark outline, lit from the top left). A gaunt gentleman in a top hat and a black cloak lined with red,
// ember eyes, a cane topped with the glowing stone, the contract in the other hand. 4 idle frames: breath, hem, glow.
const int S = 48, F = 4;
UnityEngine.Color C(float r, float g, float b, float a = 1f) => new UnityEngine.Color(r, g, b, a);
var outline = C(0.05f, 0.03f, 0.06f);
var cloak = C(0.13f, 0.09f, 0.17f); var cloakLit = C(0.24f, 0.17f, 0.31f); var cloakDark = C(0.08f, 0.05f, 0.1f);
var lining = C(0.5f, 0.07f, 0.09f); var liningDark = C(0.3f, 0.04f, 0.06f);
var skin = C(0.8f, 0.8f, 0.86f); var skinDark = C(0.56f, 0.55f, 0.66f);
var hat = C(0.1f, 0.08f, 0.12f); var hatLit = C(0.22f, 0.19f, 0.26f);
var paper = C(0.86f, 0.78f, 0.6f); var paperDark = C(0.64f, 0.54f, 0.38f);
var cane = C(0.3f, 0.2f, 0.14f); var gold = C(0.85f, 0.65f, 0.25f);

var tex = new UnityEngine.Texture2D(S * F, S, UnityEngine.TextureFormat.RGBA32, false);
var all = new UnityEngine.Color[S * F * S];
for (var f = 0; f < F; f++)
{
    var px = new UnityEngine.Color[S * S];
    void P(int x, int y, UnityEngine.Color c) { if (x >= 0 && y >= 0 && x < S && y < S) px[y * S + x] = c; }
    void R(int x0, int y0, int x1, int y1, UnityEngine.Color c) { for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++) P(x, y, c); }
    var bob = f == 1 || f == 2 ? 1 : 0;              // breathing: everything above the waist rises a pixel
    var sway = f < 2 ? 0 : 1;                        // the hem drifts
    var pulse = 0.75f + 0.25f * UnityEngine.Mathf.Sin(f * UnityEngine.Mathf.PI / 2f);

    // cloak: a long trapezoid from the floor to the shoulders, lit on the left, red lining in the parting
    for (var y = 1; y <= 29 + bob; y++)
    {
        var t = (y - 1) / 28f;
        var half = UnityEngine.Mathf.RoundToInt(UnityEngine.Mathf.Lerp(11f, 7f, t));
        var cx = 24 + (y < 6 ? sway : 0);
        for (var x = cx - half; x <= cx + half - 1; x++)
        {
            var c = x <= cx - half + 1 ? cloakLit : x >= cx + half - 2 ? cloakDark : cloak;
            if ((x + y) % 7 == 0 && y < 24 && x > cx - half + 2) c = cloakDark;           // folds
            P(x, y, c);
        }
        if (y <= 20) { var gap = y < 8 ? 2 : 1; R(cx - gap, y, cx + gap - 1, y, y < 4 ? liningDark : lining); }
    }
    // jagged hem
    for (var x = 13 + sway; x <= 34 + sway; x += 3) P(x, 1, C(0, 0, 0, 0));
    // shoulders and the high collar, red inside
    R(16, 28 + bob, 31, 30 + bob, cloak);
    R(16, 28 + bob, 17, 30 + bob, cloakLit);
    R(17, 31 + bob, 19, 36 + bob, cloakDark); R(18, 32 + bob, 19, 35 + bob, lining);
    R(28, 31 + bob, 30, 36 + bob, cloakDark); R(28, 32 + bob, 29, 35 + bob, liningDark);
    // gaunt pale face, shadowed on the right, ember eyes that flicker
    R(21, 31 + bob, 26, 39 + bob, skin);
    R(25, 31 + bob, 26, 39 + bob, skinDark);
    R(22, 31 + bob, 25, 31 + bob, skinDark);                                   // chin shadow
    P(21, 31 + bob, cloakDark); P(26, 31 + bob, cloakDark); P(21, 32 + bob, cloakDark); P(26, 32 + bob, cloakDark); // a narrow chin
    var eye = f == 3 ? C(1f, 0.85f, 0.4f) : C(1f, 0.45f, 0.08f);
    P(22, 36 + bob, eye); P(25, 36 + bob, eye);
    P(23, 33 + bob, skinDark); P(24, 33 + bob, skinDark);                      // a thin smile
    // top hat with a red band
    R(18, 40 + bob, 29, 41 + bob, hat);
    R(20, 42 + bob, 27, 47, hat);
    R(20, 42 + bob, 21, 47, hatLit);
    R(20, 42 + bob, 27, 43 + bob, lining);
    // right hand on the cane; the stone on top pulses
    for (var y = 1; y <= 27; y++) P(35, y, cane);
    P(34, 26 + bob, skin); P(35, 25 + bob, skin); P(34, 25 + bob, skinDark); P(33, 25 + bob, cloak);
    R(34, 28, 36, 28, gold);
    var stone = C(0.75f * pulse + 0.2f, 0.15f, 0.35f * pulse + 0.2f);
    var stoneHot = C(1f, 0.55f + 0.3f * pulse, 0.85f);
    R(34, 29, 36, 31, stone); P(35, 32, stone); P(34, 31, stoneHot); P(35, 30, stoneHot);
    // left hand holds the contract, a red seal on it
    R(10, 15 + bob, 14, 21 + bob, paper);
    R(10, 15 + bob, 10, 21 + bob, paperDark); R(10, 21 + bob, 14, 21 + bob, paperDark);
    for (var y = 17; y <= 19; y += 2) R(11, y + bob, 13, y + bob, paperDark);    // lines of the contract
    P(13, 16 + bob, lining); P(12, 16 + bob, lining);
    P(15, 19 + bob, skin); P(15, 18 + bob, skinDark);

    // the dark outline every character sprite has
    var o = (UnityEngine.Color[])px.Clone();
    for (var y = 0; y < S; y++)
        for (var x = 0; x < S; x++)
        {
            if (px[y * S + x].a > 0.5f) continue;
            var near = false;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < S && ny < S && px[ny * S + nx].a > 0.5f) near = true;
            }
            if (near) o[y * S + x] = outline;
        }
    for (var y = 0; y < S; y++)
        for (var x = 0; x < S; x++)
            all[y * S * F + f * S + x] = o[y * S + x];
}
tex.SetPixels(all);
tex.Apply();
var dir = System.IO.Path.Combine(UnityEngine.Application.dataPath, "Resources/DG/Laplace");
System.IO.Directory.CreateDirectory(dir);
System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "Idle.png"), UnityEngine.ImageConversion.EncodeToPNG(tex));
UnityEditor.AssetDatabase.Refresh();
return "Laplace drawn";
