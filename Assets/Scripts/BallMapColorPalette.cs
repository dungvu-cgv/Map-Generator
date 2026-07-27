using UnityEngine;

public static class BallMapColorPalette
{
    public static readonly string[] Palette =
    {
        "#F23B47", "#2E73F2", "#24C76B", "#F2D926", "#A855F7",
        "#FF8A00", "#00C2FF", "#FF5C8A", "#7C4DFF", "#20C997",
        "#FF6B6B", "#4ECDC4", "#45B7D1", "#96CEB4", "#F7DC6F",
        "#BB8FCE", "#82E0AA", "#F1948A", "#85C1E9", "#F5B041",
        "#7DCEA0", "#AED6F1", "#D7BDE2", "#F9E79F", "#F5CBA7",
        "#76D7C4", "#D2B4DE", "#A3E4D7", "#F8C471", "#E8DAEF",
        "#C39BD3", "#A9DFBF", "#F1948A", "#7FB3D5", "#F7DC6F",
        "#D98880", "#85C1E9", "#73C6B6", "#F8C471", "#D5DBDB",
        "#E59866", "#AED6F1", "#A3E4D7", "#F5B7B1", "#CCD1D1",
        "#AF7AC5", "#58D68D"
    };

    public static Color ParseHexColor(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return Color.white;
        }

        var normalized = hex.Trim().TrimStart('#');
        if (normalized.Length == 3)
        {
            normalized = string.Concat(normalized[0], normalized[0], normalized[1], normalized[1], normalized[2], normalized[2]);
        }

        if (normalized.Length != 6)
        {
            return Color.white;
        }

        var value = System.Convert.ToInt32(normalized, 16);
        return new Color(
            ((value >> 16) & 0xFF) / 255f,
            ((value >> 8) & 0xFF) / 255f,
            (value & 0xFF) / 255f,
            1f);
    }
}
