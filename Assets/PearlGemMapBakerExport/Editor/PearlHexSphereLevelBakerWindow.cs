using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PearlGem.GradientDemo;

namespace PearlGem.MapBaker
{
    public sealed class PearlHexSphereLevelBakerWindow : EditorWindow
    {
        private enum ColorMode
        {
            HeightBands,
            DiagonalBands,
            RadialBands,
            RandomRegions,
            SpiralBands
        }

        private string levelName = "Pearl Hex Sphere";
        private string outputPath = "Assets/Levels/PearlHexSphere.asset";
        private float radius = 3f;
        private float pearlSpacing = 0.25f;
        private float density = 1f;
        private float spiralTurnOffset = 0f;
        private float diagonalSlope = 0.72f;
        private int diagonalBandWidth = 3;
        private int heightBandCount = 4;
        private int radialBandCount = 4;
        private ColorMode colorMode = ColorMode.DiagonalBands;
        private int colorThickness = 1;
        private int randomRegionCount = 8, minimumPearlsPerRegion = 100, regionRandomSeed = 12345;
        private string[] palette = { "#45E8B8", "#4A2AC7", "#F4D44D" };
        private int paletteColorCount = 2;
        private GradientPearlPalette gradientPalette;
        [SerializeField] private GradientPresetSelection gradientSelection = new GradientPresetSelection();
        private PreviewStats lastStats;

        [MenuItem("Tools/Pearl Gem/Map Baker Export/Pearl Hex Sphere Baker")]
        private static void Open()
        {
            var window = GetWindow<PearlHexSphereLevelBakerWindow>("Pearl Hex Sphere Baker");
            window.minSize = new Vector2(430f, 500f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Baked Hex Pearl Sphere", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Generates a complete sphere using one continuous Fibonacci spiral distribution from top to bottom.",
                MessageType.Info);

            levelName = EditorGUILayout.TextField("Level Name", levelName);
            outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
            radius = Mathf.Max(0.1f, EditorGUILayout.FloatField("Radius", radius));
            pearlSpacing = Mathf.Max(0.03f, EditorGUILayout.FloatField("Pearl Spacing", pearlSpacing));
            density = EditorGUILayout.Slider("Density", density, 0.5f, 1.5f);
            spiralTurnOffset = EditorGUILayout.Slider("Spiral Turn Offset", spiralTurnOffset, -1f, 1f);
            diagonalSlope = EditorGUILayout.Slider("Diagonal Slope", diagonalSlope, -2f, 2f);
            diagonalBandWidth = EditorGUILayout.IntSlider("Diagonal Band Width", diagonalBandWidth, 1, 12);
            colorMode = (ColorMode)EditorGUILayout.EnumPopup("Color Mode", colorMode);
            colorThickness = Mathf.Max(1, EditorGUILayout.IntField("Color Thickness", colorThickness));
            DrawRandomRegionSettings();
            heightBandCount = EditorGUILayout.IntSlider("Height Band Count", heightBandCount, 1, 32);
            radialBandCount = EditorGUILayout.IntSlider("Radial Band Count", radialBandCount, 1, 32);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
            gradientPalette = GradientBakerPaletteUtility.DrawPaletteField(gradientPalette, gradientSelection);

            EditorGUILayout.Space();
            if (GUILayout.Button("Bake Hex Sphere Asset", GUILayout.Height(40f)))
            {
                Bake();
            }

            if (lastStats.generated)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Last Result", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Pearls", lastStats.pearlCount.ToString());
                EditorGUILayout.LabelField("Rows", lastStats.rowCount.ToString());
                EditorGUILayout.LabelField("Min Distance", lastStats.minDistance.ToString("0.000"));
                EditorGUILayout.HelpBox(lastStats.warningText, string.IsNullOrEmpty(lastStats.warningText) ? MessageType.Info : MessageType.Warning);
            }
        }

        private void Bake()
        {
            try
            {
                ValidateInputs();
                List<BallLayoutEntry> layout = BuildLayout(out int rowCount);
                ApplyRandomRegions(layout);
                GradientBakerPaletteUtility.ApplyPresetIndices(layout, gradientPalette, gradientSelection);
                BakedPearlLevel asset = SaveAsset(layout);
                AssignToOpenSceneMap(asset);
                lastStats = CalculateStats(layout, rowCount);
                Debug.Log($"[Pearl Hex Sphere Baker] Baked {layout.Count} pearls to {outputPath}");
                EditorUtility.DisplayDialog("Pearl hex sphere baked", $"Created {layout.Count} pearls.\nSaved: {outputPath}", "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Bake failed", exception.Message, "OK");
            }
        }

        private void DrawRandomRegionSettings()
        {
            if (colorMode != ColorMode.RandomRegions) return;
            randomRegionCount = EditorGUILayout.IntSlider("Random Region Count", randomRegionCount, 1, 64);
            minimumPearlsPerRegion = Mathf.Max(100, EditorGUILayout.IntField("Minimum Pearls Per Region", minimumPearlsPerRegion));
            regionRandomSeed = EditorGUILayout.IntField("Region Random Seed", regionRandomSeed);
        }

        private void ApplyRandomRegions(List<BallLayoutEntry> layout)
        {
            if (colorMode == ColorMode.RandomRegions) PearlRandomRegionColorizer.Apply(layout, GetActivePalette(), randomRegionCount, minimumPearlsPerRegion, regionRandomSeed);
        }

        private List<BallLayoutEntry> BuildLayout(out int rowCount)
        {
            var result = new List<BallLayoutEntry>();
            string[] activePalette = GetActivePalette();
            float pearlArea = Mathf.Sqrt(3f) * 0.5f * pearlSpacing * pearlSpacing;
            int pearlCount = Mathf.Max(12, Mathf.RoundToInt(4f * Mathf.PI * radius * radius / pearlArea * density));
            float goldenAngle = Mathf.PI * (3f - Mathf.Sqrt(5f));
            rowCount = Mathf.Max(4, Mathf.RoundToInt(Mathf.Sqrt(pearlCount)));

            for (int i = 0; i < pearlCount; i++)
            {
                float t = (i + 0.5f) / pearlCount;
                float y = (1f - 2f * t) * radius;
                float ring = Mathf.Sqrt(Mathf.Max(0f, radius * radius - y * y));
                float angle = i * goldenAngle + spiralTurnOffset * Mathf.PI * 2f;
                float x = Mathf.Cos(angle) * ring;
                float z = Mathf.Sin(angle) * ring;
                var position = new Vector3(x, y, z);

                int row = Mathf.FloorToInt(t * rowCount);
                int column = i;
                AddPearl(result, activePalette, position, row, column, x / radius, y / radius, angle, 0);
            }

            if (result.Count == 0)
            {
                throw new InvalidOperationException("Hex sphere layout produced no pearls.");
            }

            return result;
        }

        private void AddPearl(List<BallLayoutEntry> result, string[] activePalette, Vector3 position, int row, int column, float normalizedX, float normalizedY, float angle, int shell)
        {
            int patchId = shell * 100000 + row * 1000 + column;
            result.Add(new BallLayoutEntry
            {
                localPosition = Round3(position),
                hexColor = PickColor(activePalette, row, column, normalizedX, normalizedY, angle),
                shellIndex = shell,
                patchId = patchId
            });
        }

        private string PickColor(string[] activePalette, int row, int column, float normalizedX, float normalizedY, float angle)
        {
            if (activePalette.Length == 0)
            {
                return "#FFFFFF";
            }

            if (colorMode == ColorMode.HeightBands)
            {
                float height01 = Mathf.InverseLerp(1f, -1f, normalizedY);
                int band = Mathf.FloorToInt(Mathf.Clamp01(height01) * heightBandCount);
                return activePalette[Mathf.Abs(band) / colorThickness % activePalette.Length];
            }

            if (colorMode == ColorMode.RadialBands)
            {
                float radius01 = Mathf.Clamp01(Mathf.Sqrt(normalizedX * normalizedX + normalizedY * normalizedY));
                int band = Mathf.FloorToInt(radius01 * radialBandCount);
                return activePalette[Mathf.Abs(band) / colorThickness % activePalette.Length];
            }

            if (colorMode == ColorMode.SpiralBands)
            {
                float longitude = Mathf.Repeat(angle / (Mathf.PI * 2f), 1f);
                float mirroredLatitude = Mathf.Abs(normalizedY);
                float direction = normalizedY >= 0f ? 1f : -1f;
                float spiralPhase = Mathf.Repeat(longitude + direction * mirroredLatitude * diagonalSlope, 1f);
                int spiralRegionCount = Mathf.Max(
                    activePalette.Length * colorThickness,
                    activePalette.Length * diagonalBandWidth * colorThickness);
                int spiralRegion = Mathf.Min(
                    spiralRegionCount - 1,
                    Mathf.FloorToInt(spiralPhase * spiralRegionCount));
                return activePalette[spiralRegion / colorThickness % activePalette.Length];
            }

            float extent = 1f + Mathf.Abs(diagonalSlope);
            float projected01 = Mathf.Clamp01((normalizedX + normalizedY * diagonalSlope + extent) / (extent * 2f));
            int regionCount = Mathf.Max(activePalette.Length, activePalette.Length * diagonalBandWidth);
            int diagonal = Mathf.Min(regionCount - 1, Mathf.FloorToInt(projected01 * regionCount));
            return activePalette[diagonal / colorThickness % activePalette.Length];
        }

        private BakedPearlLevel SaveAsset(List<BallLayoutEntry> layout)
        {
            string directory = Path.GetDirectoryName(outputPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(directory) && !AssetDatabase.IsValidFolder(directory))
            {
                CreateFolders(directory);
            }

            var asset = AssetDatabase.LoadAssetAtPath<BakedPearlLevel>(outputPath);
            if (asset == null)
            {
                asset = CreateInstance<BakedPearlLevel>();
                AssetDatabase.CreateAsset(asset, outputPath);
            }

            asset.levelName = string.IsNullOrWhiteSpace(levelName) ? "Pearl Hex Sphere" : levelName;
            asset.sourceBoundsSize = Vector3.one * radius * 2f;
            asset.pearlSpacing = pearlSpacing;
            asset.layerCount = 1;
            asset.pearls = layout;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return asset;
        }

        private static void CreateFolders(string path)
        {
            string current = "Assets";
            foreach (string part in path.Split('/').Skip(1))
            {
                string next = current + "/" + part;
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, part);
                }

                current = next;
            }
        }

        private static void AssignToOpenSceneMap(BakedPearlLevel asset)
        {
            MapDefinition map = FindObjectOfType<MapDefinition>();
            if (map == null)
            {
                Debug.LogWarning("[Pearl Hex Sphere Baker] No MapDefinition exists in the active scene. The baked asset was still created.");
                return;
            }

            Undo.RecordObject(map, "Assign pearl hex sphere level");
            map.bakedLevel = asset;
            map.mapName = asset.levelName;
            EditorUtility.SetDirty(map);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            Selection.activeGameObject = map.gameObject;
        }

        private PreviewStats CalculateStats(List<BallLayoutEntry> layout, int rowCount)
        {
            float minDistance = float.MaxValue;
            int checks = Mathf.Min(layout.Count, 1200);
            for (int i = 0; i < checks; i++)
            {
                for (int j = i + 1; j < checks; j++)
                {
                    float distance = Vector3.Distance(layout[i].localPosition, layout[j].localPosition);
                    if (distance < minDistance)
                    {
                        minDistance = distance;
                    }
                }
            }

            string warning = minDistance < pearlSpacing * 0.78f ? "possible overlaps" : "No major warnings.";
            return new PreviewStats
            {
                generated = true,
                pearlCount = layout.Count,
                rowCount = rowCount,
                minDistance = minDistance == float.MaxValue ? 0f : minDistance,
                warningText = warning
            };
        }

        private void ValidateInputs()
        {
            if (!outputPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                !outputPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Output Asset must be an Assets/.../*.asset path.");
            }

            EnsurePaletteSize();
            GradientBakerPaletteUtility.Validate(gradientPalette, gradientSelection);
            GradientBakerPaletteUtility.SyncLegacyPalette(gradientPalette, gradientSelection, ref palette, ref paletteColorCount);
            for (int i = 0; i < paletteColorCount; i++)
            {
                if (!ColorUtility.TryParseHtmlString(palette[i], out _))
                {
                    throw new InvalidOperationException("Color " + (i + 1) + " is not a valid hex color.");
                }
            }
        }

        private void EnsurePaletteSize()
        {
            paletteColorCount = Mathf.Clamp(paletteColorCount, 1, 8);
            if (palette == null || palette.Length == 0)
            {
                palette = new[] { "#45E8B8", "#4A2AC7", "#F4D44D" };
            }

            if (palette.Length < paletteColorCount)
            {
                string[] defaults =
                {
                    "#45E8B8", "#4A2AC7", "#F4D44D", "#F04491",
                    "#24C76B", "#9B5CFF", "#FF8A2A", "#FFFFFF"
                };
                Array.Resize(ref palette, paletteColorCount);
                for (int i = 0; i < palette.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(palette[i]))
                    {
                        palette[i] = defaults[i % defaults.Length];
                    }
                }
            }
        }

        private string[] GetActivePalette()
        {
            if (gradientPalette != null) return GradientBakerPaletteUtility.GetMarkerColors(gradientPalette, gradientSelection);
            EnsurePaletteSize();
            return palette.Take(paletteColorCount).Select(BallColorUtilities.NormalizeHex).ToArray();
        }

        private static Vector3 Round3(Vector3 value)
        {
            return new Vector3(Round3(value.x), Round3(value.y), Round3(value.z));
        }

        private static float Round3(float value)
        {
            return Mathf.Round(value * 1000f) / 1000f;
        }

        private struct PreviewStats
        {
            public bool generated;
            public int pearlCount;
            public int rowCount;
            public float minDistance;
            public string warningText;
        }
    }
}
