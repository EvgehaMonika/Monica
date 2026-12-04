using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace Dungeon
{
    // UI text in the game's own pixel font (Resources/Fonts/DungeonPixel.ttf, made by Tools/pixelfont.py).
    // A font pixel is a tenth of the font size, so sizes are kept to multiples of ten: then every pixel is whole.
    public class PixelText : Text
    {
        static Font pixelFont;

        public static Font Font
        {
            get
            {
                if (pixelFont) return pixelFont;
                pixelFont = Resources.Load<Font>("Fonts/DungeonPixel");
                if (!pixelFont) return pixelFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                Font.textureRebuilt += f => { if (f == pixelFont) Crisp(); };
                Crisp();
                return pixelFont;
            }
        }

        // The glyph atlas is rebuilt whenever new characters or sizes appear; keep it unsmoothed every time.
        static void Crisp()
        {
            if (pixelFont.material && pixelFont.material.mainTexture) pixelFont.material.mainTexture.filterMode = FilterMode.Point;
        }

        // Sizes the UI was laid out with, mapped to whole-pixel sizes a little larger than before.
        public static int Px(int size) => size <= 12 ? 10 : size <= 25 ? 20 : size <= 35 ? 30 : Mathf.RoundToInt(size * 1.15f / 10f) * 10;

        static readonly Regex SizeTag = new(@"<size=(\d+)>");

        public override string text
        {
            get => base.text;
            set => base.text = value == null ? null : SizeTag.Replace(value, m => $"<size={Px(int.Parse(m.Groups[1].Value))}>");
        }
    }
}
