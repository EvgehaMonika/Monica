// Run with: unity command script eval --file Tools/TrapArt.cs
// Redraws Resources/DG/Trap/*.png in the style of the character sprites: 36 px frames, dark outline,
// three-tone shading lit from the top left, 4 animation frames per trap.
const int S = 36, F = 4;
UnityEngine.Color C(float r, float g, float b, float a = 1f) => new UnityEngine.Color(r, g, b, a);
var outline = C(0.07f, 0.05f, 0.06f);

void Draw(string id, System.Action<UnityEngine.Color[], int> paint)
{
    var tex = new UnityEngine.Texture2D(S * F, S, UnityEngine.TextureFormat.RGBA32, false);
    var all = new UnityEngine.Color[S * F * S];
    for (var f = 0; f < F; f++)
    {
        var px = new UnityEngine.Color[S * S];
        paint(px, f);
        // the dark outline every character sprite has: around anything that is drawn
        var o = (UnityEngine.Color[])px.Clone();
        for (var y = 0; y < S; y++)
            for (var x = 0; x < S; x++)
            {
                if (px[y * S + x].a > 0.5f) continue;
                var near = false;
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < S && ny < S && px[ny * S + nx].a > 0.5f && px[ny * S + nx] != C(0, 0, 0, 0.99f)) near = true;
                }
                if (near) o[y * S + x] = outline;
            }
        for (var y = 0; y < S; y++)
            for (var x = 0; x < S; x++)
                all[y * S * F + f * S + x] = o[y * S + x];
    }
    tex.SetPixels(all);
    tex.Apply();
    System.IO.File.WriteAllBytes(System.IO.Path.Combine(UnityEngine.Application.dataPath, $"Resources/DG/Trap/{id}.png"), tex.EncodeToPNG());
}

void Px(UnityEngine.Color[] p, int x, int y, UnityEngine.Color c) { if (x >= 0 && y >= 0 && x < S && y < S) p[y * S + x] = c; }

// A floor plate seen at an angle: an ellipse with a lit rim at the back and a dark front edge.
void Plate(UnityEngine.Color[] p, UnityEngine.Color baseC, float rx = 15.5f, float ry = 6.5f, float cy = 6.5f)
{
    for (var y = 0; y < S; y++)
        for (var x = 0; x < S; x++)
        {
            var dx = (x - 17.5f) / rx; var dy = (y - cy) / ry;
            var d = dx * dx + dy * dy;
            if (d > 1f) continue;
            var c = baseC;
            if (y < cy - ry + 2.2f) c = baseC * 0.55f;                         // front edge in shadow
            else if (d > 0.72f && y > cy) c = baseC * 1.35f;                   // lit back rim
            else if (d > 0.72f) c = baseC * 0.8f;
            if ((x + y) % 7 == 0 && d < 0.6f) c *= 0.88f;                      // a little texture
            c.a = 1;
            Px(p, x, y, c);
        }
}

// One spike: a steel cone with a lit left side.
void Spike(UnityEngine.Color[] p, int cx, int baseY, int h, UnityEngine.Color tip)
{
    for (var k = 0; k < h; k++)
    {
        var half = (int)UnityEngine.Mathf.Round(2f * (1f - k / (float)h));
        for (var dx = -half; dx <= half; dx++)
        {
            var c = dx < 0 ? C(0.88f, 0.9f, 0.95f) : dx == 0 ? C(0.66f, 0.68f, 0.74f) : C(0.42f, 0.43f, 0.5f);
            if (k >= h - 2 && tip.a > 0) c = tip;
            Px(p, cx + dx, baseY + k, c);
        }
    }
}

var iron = C(0.34f, 0.33f, 0.36f);
var stone = C(0.42f, 0.38f, 0.34f);

// spikes: the plate's holes, spikes shoot up and sink back
Draw("spikes", (p, f) =>
{
    Plate(p, iron);
    int[] h = { 3, 9, 14, 8 };
    foreach (var cx in new[] { 8, 13, 18, 23, 28 }) { Px(p, cx, 7, C(0.08f, 0.08f, 0.1f)); Spike(p, cx, 7 + (cx % 2), h[f] + (cx == 18 ? 2 : 0), C(0, 0, 0, 0)); }
});
// spikes II: longer barbed spikes with bloody tips, two rows
Draw("spikes2", (p, f) =>
{
    Plate(p, C(0.28f, 0.25f, 0.27f));
    int[] h = { 4, 12, 19, 11 };
    foreach (var cx in new[] { 7, 12, 17, 22, 27 }) Spike(p, cx + 1, 9, h[f] - 3, C(0.6f, 0.08f, 0.08f));
    foreach (var cx in new[] { 9, 15, 21, 27 }) Spike(p, cx, 5, h[f], C(0.7f, 0.1f, 0.1f));
});
// poison gas: an iron grate, green clouds rise and fade
Draw("gas", (p, f) =>
{
    Plate(p, iron);
    for (var x = 6; x < 30; x += 3) for (var y = 3; y < 10; y++) if (((x - 17.5f) / 15.5f) * ((x - 17.5f) / 15.5f) + ((y - 6.5f) / 6.5f) * ((y - 6.5f) / 6.5f) < 0.7f) Px(p, x, y, C(0.05f, 0.12f, 0.04f));
    foreach (var (bx, by, r) in new[] { (12, 12, 4f), (21, 15, 5f), (16, 21, 3.5f) })
    {
        var yy = by + f * 2; var rr = r - (f == 3 ? 1 : 0);
        for (var y = 0; y < S; y++) for (var x = 0; x < S; x++)
        {
            var d = UnityEngine.Mathf.Sqrt((x - bx) * (x - bx) + (y - yy) * (y - yy));
            if (d > rr) continue;
            Px(p, x, y, d < rr * 0.45f && x < bx ? C(0.75f, 1f, 0.5f) : d < rr * 0.8f ? C(0.42f, 0.85f, 0.28f) : C(0.25f, 0.55f, 0.18f));
        }
    }
});
// fire rune: a stone slab with a glowing glyph and flames licking up
Draw("fire", (p, f) =>
{
    Plate(p, stone);
    var glow = f % 2 == 0 ? C(1f, 0.55f, 0.1f) : C(1f, 0.75f, 0.25f);
    for (var x = 9; x <= 26; x++) Px(p, x, 6, glow);
    for (var y = 4; y <= 9; y++) { Px(p, 17, y, glow); Px(p, 18, y, glow); }
    Px(p, 11, 5, glow); Px(p, 24, 8, glow); Px(p, 11, 8, glow); Px(p, 24, 5, glow);
    foreach (var (fx, fh) in new[] { (11, 6), (17, 10), (23, 7) })
    {
        var hgt = fh + (f + fx) % 3 - 1;
        for (var k = 0; k < hgt; k++)
        {
            var half = (int)(2.4f * (1f - k / (float)hgt) + 0.3f);
            var sway = (f + k / 3) % 2 == 0 ? 0 : 1;
            for (var dx = -half; dx <= half; dx++)
                Px(p, fx + dx + sway, 9 + k, k > hgt * 0.65f ? C(0.95f, 0.3f, 0.08f) : UnityEngine.Mathf.Abs(dx) < half ? C(1f, 0.92f, 0.5f) : C(1f, 0.55f, 0.12f));
        }
    }
});
// terror rune: a cracked slab with a violet skull glyph that pulses, wisps rising
Draw("terror", (p, f) =>
{
    Plate(p, C(0.3f, 0.27f, 0.32f));
    var glow = f == 1 || f == 2 ? C(0.85f, 0.45f, 1f) : C(0.6f, 0.25f, 0.8f);
    string[] skull = { ".####.", "######", "#.##.#", "######", ".#..#.", ".####." };
    for (var r = 0; r < skull.Length; r++) for (var c = 0; c < 6; c++) if (skull[r][c] == '#') Px(p, 15 + c, 10 - r, glow);
    for (var k = 0; k < 3; k++) { Px(p, 10 + k * 7, 13 + f + k, C(0.7f, 0.4f, 0.9f)); Px(p, 10 + k * 7, 14 + f + k, C(0.55f, 0.3f, 0.75f)); }
});
// reversal rune: blue circle with two arrows chasing each other, turning
Draw("turn", (p, f) =>
{
    Plate(p, C(0.3f, 0.32f, 0.38f));
    var glow = C(0.45f, 0.75f, 1f);
    for (var a = 0; a < 360; a += 6)
    {
        var rad = (a + f * 22) * UnityEngine.Mathf.Deg2Rad;
        if (a % 180 > 140) continue;                                            // two gaps where the arrow heads are
        Px(p, 17 + (int)UnityEngine.Mathf.Round(UnityEngine.Mathf.Cos(rad) * 9f), 7 + (int)UnityEngine.Mathf.Round(UnityEngine.Mathf.Sin(rad) * 3.6f), glow);
    }
    foreach (var a0 in new[] { 140, 320 })
    {
        var rad = (a0 + f * 22) * UnityEngine.Mathf.Deg2Rad;
        int hx = 17 + (int)UnityEngine.Mathf.Round(UnityEngine.Mathf.Cos(rad) * 9f), hy = 7 + (int)UnityEngine.Mathf.Round(UnityEngine.Mathf.Sin(rad) * 3.6f);
        for (var dx = -1; dx <= 1; dx++) for (var dy = -1; dy <= 1; dy++) Px(p, hx + dx, hy + dy, C(0.8f, 0.95f, 1f));
    }
});
// hunting net: a rope net piled on the floor, pegged at the corners, a weight swinging
Draw("net", (p, f) =>
{
    var rope = C(0.72f, 0.56f, 0.32f);
    var dark = C(0.48f, 0.35f, 0.18f);
    for (var y = 2; y <= 12; y++)
        for (var x = 3; x <= 32; x++)
        {
            var dx = (x - 17.5f) / 14.5f; var dy = (y - 7f) / 5.5f;
            if (dx * dx + dy * dy > 1f) continue;
            if ((x + y) % 4 == 0) Px(p, x, y, rope);
            else if ((x - y + 40) % 4 == 0) Px(p, x, y, dark);
        }
    foreach (var (x, y) in new[] { (4, 6), (31, 6), (12, 2), (23, 12) }) for (var k = 0; k < 4; k++) Px(p, x, y + k, C(0.4f, 0.28f, 0.15f));
    var sw = new[] { 0, 1, 0, -1 }[f];
    for (var k = 0; k < 4; k++) Px(p, 17 + (k * sw) / 3, 13 + k, rope);
    for (var dx = -1; dx <= 1; dx++) for (var dy = 0; dy <= 1; dy++) Px(p, 17 + sw + dx, 17 + dy, C(0.4f, 0.4f, 0.45f));
});

UnityEditor.AssetDatabase.Refresh();
return "traps redrawn";

