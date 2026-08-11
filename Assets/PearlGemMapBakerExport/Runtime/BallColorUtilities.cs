using UnityEngine;

namespace PearlGem.MapBaker
{
    public static class BallColorUtilities
    {
        public static Color FromHex(string hexColor)
        {
            if (!string.IsNullOrWhiteSpace(hexColor) &&
                ColorUtility.TryParseHtmlString(hexColor, out var color))
            {
                return color;
            }

            return new Color(0.95f, 0.23f, 0.28f, 1f);
        }

        public static string NormalizeHex(string hexColor)
        {
            return "#" + ColorUtility.ToHtmlStringRGB(FromHex(hexColor));
        }
    }
}
