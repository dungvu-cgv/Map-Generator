using System;
using System.Collections.Generic;
using PearlGem.MapBaker;
using UnityEditor;
using UnityEngine;

namespace PearlGem.GradientDemo
{
    [Serializable]
    internal sealed class GradientPresetSelection
    {
        [SerializeField] private List<int> presetIndices = new List<int>();
        public List<int> PresetIndices => presetIndices;
    }

    internal static class GradientBakerPaletteUtility
    {
        public static GradientPearlPalette DrawPaletteField(GradientPearlPalette palette, GradientPresetSelection selection)
        {
            if (palette == null)
                palette = AssetDatabase.LoadAssetAtPath<GradientPearlPalette>("Assets/GradientPearlDemo/Palettes/DemoGradientPalette.asset");
            palette = (GradientPearlPalette)EditorGUILayout.ObjectField("Gradient Palette", palette, typeof(GradientPearlPalette), false);
            DrawSelection(palette, selection);
            return palette;
        }

        private static void DrawSelection(GradientPearlPalette palette, GradientPresetSelection selection)
        {
            if (palette == null || palette.presets == null || palette.presets.Length == 0 || selection == null) return;
            EnsureSelection(palette, selection);
            List<int> indices = selection.PresetIndices;
            int count = EditorGUILayout.IntSlider("Gradient Count", indices.Count, 1, palette.presets.Length);
            ResizeSelection(indices, count, palette.presets.Length);
            string[] names = new string[palette.presets.Length];
            for (int i = 0; i < names.Length; i++) names[i] = string.IsNullOrWhiteSpace(palette.presets[i].name) ? "Gradient " + (i + 1) : palette.presets[i].name;

            EditorGUILayout.LabelField("Appearance Order", EditorStyles.miniBoldLabel);
            for (int slot = 0; slot < indices.Count; slot++)
            {
                EditorGUILayout.BeginHorizontal();
                int previous = indices[slot];
                int chosen = EditorGUILayout.Popup("Slot " + (slot + 1), previous, names);
                if (chosen != previous) SelectUnique(indices, slot, chosen);
                using (new EditorGUI.DisabledScope(slot == 0))
                    if (GUILayout.Button("▲", GUILayout.Width(28f))) Swap(indices, slot, slot - 1);
                using (new EditorGUI.DisabledScope(slot == indices.Count - 1))
                    if (GUILayout.Button("▼", GUILayout.Width(28f))) Swap(indices, slot, slot + 1);
                EditorGUILayout.EndHorizontal();
            }
        }

        public static string[] GetMarkerColors(GradientPearlPalette palette, GradientPresetSelection selection)
        {
            int[] sequence = GetSequence(palette, selection);
            if (sequence.Length == 0) return new[] { "#FFFFFF" };
            var colors = new string[sequence.Length];
            for (int i = 0; i < colors.Length; i++)
                colors[i] = "#" + ColorUtility.ToHtmlStringRGB(palette.presets[sequence[i]].gradient.Evaluate(0.5f));
            return colors;
        }

        public static void ApplyPresetIndices(List<BallLayoutEntry> layout, GradientPearlPalette palette, GradientPresetSelection selection)
        {
            if (layout == null) return;
            string[] markers = GetMarkerColors(palette, selection);
            int[] sequence = GetSequence(palette, selection);
            if (sequence.Length == 0) return;
            for (int i = 0; i < layout.Count; i++)
            {
                BallLayoutEntry pearl = layout[i];
                if (pearl == null) continue;
                int closest = 0;
                float closestDistance = float.MaxValue;
                Color source = BallColorUtilities.FromHex(pearl.hexColor);
                for (int slot = 0; slot < markers.Length; slot++)
                {
                    Color marker = BallColorUtilities.FromHex(markers[slot]);
                    float distance = (new Vector3(source.r, source.g, source.b) - new Vector3(marker.r, marker.g, marker.b)).sqrMagnitude;
                    if (distance >= closestDistance) continue;
                    closestDistance = distance;
                    closest = slot;
                }
                pearl.gradientPresetIndex = sequence[closest];
                pearl.hexColor = markers[closest];
            }
        }

        public static void Validate(GradientPearlPalette palette, GradientPresetSelection selection)
        {
            if (palette == null || palette.presets == null || palette.presets.Length == 0)
                throw new InvalidOperationException("Gradient Palette with at least one preset is required.");
            EnsureSelection(palette, selection);
            if (selection == null || selection.PresetIndices.Count == 0)
                throw new InvalidOperationException("Select at least one gradient preset.");
        }

        public static void SyncLegacyPalette(GradientPearlPalette palette, GradientPresetSelection selection, ref string[] colors, ref int colorCount)
        {
            Validate(palette, selection);
            colors = GetMarkerColors(palette, selection);
            colorCount = colors.Length;
        }

        private static int[] GetSequence(GradientPearlPalette palette, GradientPresetSelection selection)
        {
            if (palette == null || palette.presets == null || palette.presets.Length == 0 || selection == null) return Array.Empty<int>();
            EnsureSelection(palette, selection);
            return selection.PresetIndices.ToArray();
        }

        private static void EnsureSelection(GradientPearlPalette palette, GradientPresetSelection selection)
        {
            if (selection == null || palette == null || palette.presets == null) return;
            List<int> indices = selection.PresetIndices;
            for (int i = indices.Count - 1; i >= 0; i--)
                if (indices[i] < 0 || indices[i] >= palette.presets.Length || indices.IndexOf(indices[i]) != i) indices.RemoveAt(i);
            if (indices.Count == 0 && palette.presets.Length > 0)
                for (int i = 0; i < palette.presets.Length; i++) indices.Add(i);
        }

        private static void ResizeSelection(List<int> indices, int count, int availableCount)
        {
            while (indices.Count > count) indices.RemoveAt(indices.Count - 1);
            while (indices.Count < count)
            {
                int next = 0;
                while (next < availableCount && indices.Contains(next)) next++;
                if (next >= availableCount) break;
                indices.Add(next);
            }
        }

        private static void SelectUnique(List<int> indices, int slot, int chosen)
        {
            int duplicate = indices.IndexOf(chosen);
            if (duplicate >= 0 && duplicate != slot) indices[duplicate] = indices[slot];
            indices[slot] = chosen;
        }

        private static void Swap(List<int> indices, int a, int b)
        {
            int value = indices[a];
            indices[a] = indices[b];
            indices[b] = value;
        }
    }
}
