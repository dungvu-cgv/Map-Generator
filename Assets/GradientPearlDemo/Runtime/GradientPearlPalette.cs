using System;
using UnityEngine;

namespace PearlGem.GradientDemo
{
    [CreateAssetMenu(fileName = "GradientPearlPalette", menuName = "Pearl Gem/Gradient Pearl Palette")]
    public sealed class GradientPearlPalette : ScriptableObject
    {
        [Serializable]
        public sealed class Preset
        {
            public string name = "Gradient";
            public Gradient gradient = new Gradient();
        }

        public Preset[] presets = Array.Empty<Preset>();
        [Range(16, 512)] public int textureResolution = 256;

        public Texture2D BakeTexture(int index)
        {
            int resolution = Mathf.Clamp(textureResolution, 16, 512);
            var texture = new Texture2D(resolution, 1, TextureFormat.RGBA32, false, false)
            {
                name = presets[index].name + " LUT",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };
            var pixels = new Color[resolution];
            for (int i = 0; i < resolution; i++) pixels[i] = presets[index].gradient.Evaluate(i / (resolution - 1f));
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

    }
}
