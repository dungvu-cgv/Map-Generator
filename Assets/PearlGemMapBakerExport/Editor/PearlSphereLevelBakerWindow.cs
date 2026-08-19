using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PearlGem.GradientDemo;

namespace PearlGem.MapBaker
{
    public sealed class PearlSphereLevelBakerWindow : EditorWindow
    {
        private enum ColorMode
        {
            LatitudeBands,
            DiagonalBands,
            Shells,
            RandomRegions,
            SpiralBands
        }

        private string levelName = "Pearl Sphere";
        private string outputPath = "Assets/Levels/PearlSphere.asset";
        private float radius = 2f;
        private float pearlSpacing = 0.28f;
        private int shellCount = 1;
        private float shellSpacing = 0.25f;
        private float rowPhaseStep = 0.5f;
        private float diagonalTwist = 0.18f;
        private bool includePoles = true;
        private ColorMode colorMode = ColorMode.LatitudeBands;
        private int colorThickness = 1;
        private int randomRegionCount = 8, minimumPearlsPerRegion = 100, regionRandomSeed = 12345;
        private string[] palette = { "#45E8B8", "#4A2AC7", "#F4D44D" };
        private int paletteColorCount = 2;
        private GradientPearlPalette gradientPalette;
        [SerializeField] private GradientPresetSelection gradientSelection = new GradientPresetSelection();
        private PreviewStats lastStats;

        [MenuItem("Tools/Pearl Gem/Map Baker Export/Pearl Sphere Baker")]
        private static void Open()
        {
            var window = GetWindow<PearlSphereLevelBakerWindow>("Pearl Sphere Baker");
            window.minSize = new Vector2(430f, 460f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Baked Pearl Sphere", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Generates latitude rows on a sphere with alternating row offsets. " +
                "This produces stable diagonal pearl lanes for Pearl Gem style levels.",
                MessageType.Info);

            levelName = EditorGUILayout.TextField("Level Name", levelName);
            outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
            radius = Mathf.Max(0.1f, EditorGUILayout.FloatField("Radius", radius));
            pearlSpacing = Mathf.Max(0.03f, EditorGUILayout.FloatField("Pearl Spacing", pearlSpacing));
            shellCount = EditorGUILayout.IntSlider("Shells", shellCount, 1, 6);
            shellSpacing = Mathf.Max(0.01f, EditorGUILayout.FloatField("Shell Spacing", shellSpacing));
            rowPhaseStep = EditorGUILayout.Slider("Row Offset", rowPhaseStep, 0f, 1f);
            diagonalTwist = EditorGUILayout.Slider("Diagonal Twist", diagonalTwist, -1f, 1f);
            includePoles = EditorGUILayout.Toggle("Include Poles", includePoles);
            colorMode = (ColorMode)EditorGUILayout.EnumPopup("Color Mode", colorMode);
            colorThickness = Mathf.Max(1, EditorGUILayout.IntField("Color Thickness", colorThickness));
            DrawRandomRegionSettings();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
            gradientPalette = GradientBakerPaletteUtility.DrawPaletteField(gradientPalette, gradientSelection);

            EditorGUILayout.Space();
            if (GUILayout.Button("Bake Sphere Asset", GUILayout.Height(40f)))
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
                List<BallLayoutEntry> layout = BuildSphereLayout(out int rowCount);
                ApplyRandomRegions(layout);
                GradientBakerPaletteUtility.ApplyPresetIndices(layout, gradientPalette, gradientSelection);
                BakedPearlLevel asset = SaveAsset(layout);
                AssignToOpenSceneMap(asset);
                lastStats = CalculateStats(layout, rowCount);
                Debug.Log($"[Pearl Sphere Baker] Baked {layout.Count} pearls to {outputPath}");
                EditorUtility.DisplayDialog("Pearl sphere baked", $"Created {layout.Count} pearls.\nSaved: {outputPath}", "OK");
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

        private void ValidateInputs()
        {
            if (!outputPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                !outputPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Output Asset must be an Assets/.../*.asset path.");
            }

            if (shellSpacing >= radius)
            {
                throw new InvalidOperationException("Shell Spacing must be smaller than Radius.");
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

        private List<BallLayoutEntry> BuildSphereLayout(out int totalRows)
        {
            var result = new List<BallLayoutEntry>();
            totalRows = 0;
            string[] activePalette = GetActivePalette();

            for (int shell = 0; shell < shellCount; shell++)
            {
                float shellRadius = radius - shell * shellSpacing;
                if (shellRadius <= pearlSpacing * 0.5f)
                {
                    continue;
                }

                int rowCount = Mathf.Max(3, Mathf.RoundToInt(Mathf.PI * shellRadius / (pearlSpacing * Mathf.Sqrt(3f) * 0.5f)));
                int firstRow = includePoles ? 0 : 1;
                int lastRow = includePoles ? rowCount : rowCount - 1;
                totalRows += lastRow - firstRow + 1;

                for (int row = firstRow; row <= lastRow; row++)
                {
                    float v = row / (float)rowCount;
                    float theta = v * Mathf.PI;
                    float y = Mathf.Cos(theta) * shellRadius;
                    float ringRadius = Mathf.Sin(theta) * shellRadius;
                    int columns = ringRadius < pearlSpacing * 0.35f
                        ? 1
                        : Mathf.Max(3, Mathf.RoundToInt((2f * Mathf.PI * ringRadius) / pearlSpacing));

                    float hemisphereSign = row <= rowCount * 0.5f ? 1f : -1f;
                    float rowOffset = (row & 1) * rowPhaseStep * 0.5f + hemisphereSign * diagonalTwist * Mathf.Abs(row - rowCount * 0.5f);
                    for (int column = 0; column < columns; column++)
                    {
                        float angle = (column + rowOffset) / columns * Mathf.PI * 2f;
                        var position = new Vector3(Mathf.Cos(angle) * ringRadius, y, Mathf.Sin(angle) * ringRadius);
                        int patchId = BuildPatchId(row, column, columns, rowCount);
                        result.Add(new BallLayoutEntry
                        {
                            localPosition = Round3(position),
                            hexColor = PickColor(activePalette, row, column, columns, rowCount, shell, patchId, position.x / shellRadius, angle),
                            shellIndex = shell,
                            patchId = shell * 100000 + patchId
                        });
                    }
                }
            }

            if (result.Count == 0)
            {
                throw new InvalidOperationException("Sphere layout produced no pearls.");
            }

            return result;
        }

        private static int BuildPatchId(int row, int column, int columns, int rowCount)
        {
            float v = row / Mathf.Max(1f, rowCount);
            float mirroredLatitude = v <= 0.5f ? v : 1f - v;
            float diagonalDirection = v <= 0.5f ? 1f : -1f;
            float normalizedColumn = column / Mathf.Max(1f, columns);
            int diagonal = Mathf.FloorToInt(Mathf.Repeat(normalizedColumn + diagonalDirection * mirroredLatitude * 2f, 1f) * 12f);
            return row * 1000 + diagonal;
        }

        private string PickColor(string[] activePalette, int row, int column, int columns, int rowCount, int shell, int patchId, float normalizedX, float angle)
        {
            if (activePalette.Length == 0)
            {
                return "#FFFFFF";
            }

            if (colorMode == ColorMode.Shells)
            {
                return activePalette[shell / colorThickness % activePalette.Length];
            }

            if (colorMode == ColorMode.DiagonalBands)
            {
                float normalizedY = 1f - 2f * row / Mathf.Max(1f, rowCount);
                const float slope = 0.72f;
                float extent = 1f + Mathf.Abs(slope);
                float projected01 = Mathf.Clamp01((normalizedX + normalizedY * slope + extent) / (extent * 2f));
                int regionCount = Mathf.Max(activePalette.Length, activePalette.Length * 3);
                int diagonalBand = Mathf.Min(regionCount - 1, Mathf.FloorToInt(projected01 * regionCount));
                return activePalette[diagonalBand / colorThickness % activePalette.Length];
            }

            if (colorMode == ColorMode.SpiralBands)
            {
                float normalizedY = 1f - 2f * row / Mathf.Max(1f, rowCount);
                float longitude = Mathf.Repeat(angle / (Mathf.PI * 2f), 1f);
                float direction = normalizedY >= 0f ? 1f : -1f;
                float spiralPhase = Mathf.Repeat(longitude + direction * Mathf.Abs(normalizedY) * 0.72f, 1f);
                int spiralRegionCount = activePalette.Length * Mathf.Max(1, colorThickness) * 3;
                int spiralRegion = Mathf.Min(
                    spiralRegionCount - 1,
                    Mathf.FloorToInt(spiralPhase * spiralRegionCount));
                return activePalette[spiralRegion / colorThickness % activePalette.Length];
            }

            int bandHeight = Mathf.Max(2, Mathf.RoundToInt(2.5f / Mathf.Max(0.1f, radius / Mathf.Max(pearlSpacing, 0.001f))));
            return activePalette[Mathf.Abs(row / bandHeight) / colorThickness % activePalette.Length];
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

            asset.levelName = string.IsNullOrWhiteSpace(levelName) ? "Pearl Sphere" : levelName;
            asset.sourceBoundsSize = Vector3.one * radius * 2f;
            asset.pearlSpacing = pearlSpacing;
            asset.layerCount = shellCount;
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
                Debug.LogWarning("[Pearl Sphere Baker] No MapDefinition exists in the active scene. The baked asset was still created.");
                return;
            }

            Undo.RecordObject(map, "Assign pearl sphere level");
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

            var warnings = new List<string>();
            if (minDistance < pearlSpacing * 0.78f)
            {
                warnings.Add("possible overlaps");
            }

            return new PreviewStats
            {
                generated = true,
                pearlCount = layout.Count,
                rowCount = rowCount,
                minDistance = minDistance == float.MaxValue ? 0f : minDistance,
                warningText = warnings.Count == 0 ? "No major warnings." : string.Join(", ", warnings)
            };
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
            return palette
                .Take(paletteColorCount)
                .Select(BallColorUtilities.NormalizeHex)
                .ToArray();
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
