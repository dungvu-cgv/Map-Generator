using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PearlGem.GradientDemo;

namespace PearlGem.MapBaker
{
    public sealed class PearlCubeFrameLevelBakerWindow : EditorWindow
    {
        private enum ColorMode
        {
            Single,
            FromEdgeCenters,
            MainAndIndirect,
            FromCorners,
            RandomRegions,
            AlongEdges,
            ByEdgeAxis,
            EightCorners,
            Checker3D,
            PrismaticLines
        }

        private string levelName = "Pearl Cube Frame";
        private string outputPath = "Assets/Levels/PearlCubeFrame.asset";
        private Vector3Int gridSize = new Vector3Int(12, 12, 12);
        private float pearlSpacing = 0.28f;
        private int edgeThickness = 2;
        private bool addIndirectLayer = true;
        private ColorMode colorMode = ColorMode.MainAndIndirect;
        private int colorThickness = 1;
        private int colorOffset;
        private bool reversePalette;
        private int indirectColorOffset;
        private int edgeCenterRepeats = 1;
        private int cornerRepeats = 1;
        private float cornerFalloff = 1f;
        private int alongEdgeRepeats = 1;
        private int checkerCellSize = 2;
        [SerializeField] private int[] prismaticLineThickness = { 1, 1, 1, 1 };
        private int randomRegionCount = 8, minimumPearlsPerRegion = 100, regionRandomSeed = 12345;
        private string[] palette = { "#45E8B8", "#4A2AC7", "#F4D44D", "#F04491" };
        private int paletteColorCount = 2;
        private GradientPearlPalette gradientPalette;
        [SerializeField] private GradientPresetSelection gradientSelection = new GradientPresetSelection();
        private PreviewStats lastStats;

        [MenuItem("Tools/Pearl Gem/Map Baker Export/Pearl Cube Frame Baker")]
        private static void Open()
        {
            var window = GetWindow<PearlCubeFrameLevelBakerWindow>("Pearl Cube Frame Baker");
            window.minSize = new Vector2(460f, 520f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Baked Square-grid Cube Frame", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Builds only the 12 cube edges on a square grid. Edge Thickness controls the square cross-section. " +
                "The optional indirect layer is offset by half a grid cell between the main pearls.",
                MessageType.Info);

            levelName = EditorGUILayout.TextField("Level Name", levelName);
            outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
            gridSize = EditorGUILayout.Vector3IntField("Grid Size (Pearls)", gridSize);
            pearlSpacing = Mathf.Max(0.03f, EditorGUILayout.FloatField("Pearl Spacing", pearlSpacing));
            edgeThickness = EditorGUILayout.IntField("Edge Thickness", edgeThickness);
            addIndirectLayer = EditorGUILayout.Toggle("Add Indirect Layer", addIndirectLayer);
            colorMode = (ColorMode)EditorGUILayout.EnumPopup("Color Mode", colorMode);
            colorThickness = Mathf.Max(1, EditorGUILayout.IntField("Color Thickness", colorThickness));
            DrawColorModeSettings();
            DrawRandomRegionSettings();
            if (colorMode == ColorMode.FromEdgeCenters || colorMode == ColorMode.FromCorners)
            {
                EditorGUILayout.HelpBox(
                    colorMode == ColorMode.FromEdgeCenters
                        ? "Every edge center starts with the first palette color. Colors spread proportionally toward a shared final color at all corners."
                        : "All corners start with the first palette color. Colors spread proportionally toward a shared final color at every edge center.",
                    MessageType.None);
            }

            int safeThickness = GetSafeThickness();
            if (safeThickness != edgeThickness)
            {
                EditorGUILayout.HelpBox(
                    $"Edge Thickness will be clamped to {safeThickness} for the selected grid size.",
                    MessageType.Warning);
            }

            Vector3 worldSize = GetBoundsSize();
            EditorGUILayout.LabelField("Result Size", $"{worldSize.x:0.###} × {worldSize.y:0.###} × {worldSize.z:0.###}");

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
            gradientPalette = GradientBakerPaletteUtility.DrawPaletteField(gradientPalette, gradientSelection);

            EditorGUILayout.Space();
            if (GUILayout.Button("Bake Cube Frame Asset", GUILayout.Height(40f))) Bake();

            if (lastStats.generated)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Last Result", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Main Pearls", lastStats.mainCount.ToString());
                EditorGUILayout.LabelField("Indirect Pearls", lastStats.indirectCount.ToString());
                EditorGUILayout.LabelField("Total Pearls", lastStats.totalCount.ToString());
                EditorGUILayout.LabelField("Min Distance", lastStats.minDistance.ToString("0.000"));
            }
        }

        private void DrawColorModeSettings()
        {
            if (colorMode == ColorMode.RandomRegions || colorMode == ColorMode.Single) return;

            colorOffset = EditorGUILayout.IntField("Palette Offset", colorOffset);
            reversePalette = EditorGUILayout.Toggle("Reverse Palette", reversePalette);
            indirectColorOffset = EditorGUILayout.IntField("Indirect Layer Offset", indirectColorOffset);

            if (colorMode == ColorMode.FromEdgeCenters)
                edgeCenterRepeats = EditorGUILayout.IntSlider("Center To Corner Repeats", edgeCenterRepeats, 1, 12);
            else if (colorMode == ColorMode.FromCorners)
            {
                cornerRepeats = EditorGUILayout.IntSlider("Corner To Center Repeats", cornerRepeats, 1, 12);
                cornerFalloff = EditorGUILayout.Slider("Corner Color Falloff", cornerFalloff, 0.2f, 4f);
            }
            else if (colorMode == ColorMode.AlongEdges)
                alongEdgeRepeats = EditorGUILayout.IntSlider("Repeats Per Edge", alongEdgeRepeats, 1, 12);
            else if (colorMode == ColorMode.Checker3D)
                checkerCellSize = EditorGUILayout.IntSlider("Checker Cell Size", checkerCellSize, 1, 12);
            else if (colorMode == ColorMode.PrismaticLines)
                DrawPrismaticLineSettings();
        }

        private void DrawPrismaticLineSettings()
        {
            int colorCount = Mathf.Max(1, GetActivePalette().Length);
            if (prismaticLineThickness == null) prismaticLineThickness = new int[colorCount];
            if (prismaticLineThickness.Length != colorCount)
            {
                int oldLength = prismaticLineThickness.Length;
                Array.Resize(ref prismaticLineThickness, colorCount);
                for (int i = oldLength; i < colorCount; i++) prismaticLineThickness[i] = 1;
            }

            EditorGUILayout.LabelField("Prismatic Line Thickness", EditorStyles.boldLabel);
            for (int i = 0; i < colorCount; i++)
            {
                prismaticLineThickness[i] = Mathf.Max(
                    1,
                    EditorGUILayout.IntField($"Color {i + 1} Thickness", prismaticLineThickness[i]));
            }

            EditorGUILayout.HelpBox(
                "Depth 0 is the outer cube frame. Each following depth moves one pearl inward. " +
                "The thickness list controls how many consecutive frame lines use each palette color.",
                MessageType.None);
        }

        private void Bake()
        {
            try
            {
                ValidateInputs();
                List<FramePoint> points = BuildPoints();
                List<BallLayoutEntry> layout = BuildLayout(points);
                ApplyRandomRegions(layout);
                GradientBakerPaletteUtility.ApplyPresetIndices(layout, gradientPalette, gradientSelection);
                BakedPearlLevel asset = SaveAsset(layout);
                AssignToOpenSceneMap(asset);
                lastStats = CalculateStats(points, layout);
                Debug.Log($"[Pearl Cube Frame Baker] Baked {layout.Count} pearls to {outputPath}");
                EditorUtility.DisplayDialog("Cube frame baked", $"Created {layout.Count} pearls.\nSaved: {outputPath}", "OK");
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

        private List<FramePoint> BuildPoints()
        {
            int thickness = GetSafeThickness();
            var points = new List<FramePoint>();
            Vector3 mainCenter = new Vector3((gridSize.x - 1) * 0.5f, (gridSize.y - 1) * 0.5f, (gridSize.z - 1) * 0.5f);

            for (int z = 0; z < gridSize.z; z++)
                for (int y = 0; y < gridSize.y; y++)
                    for (int x = 0; x < gridSize.x; x++)
                    {
                        int boundaryAxes = CountBoundaryAxes(x, y, z, gridSize.x, gridSize.y, gridSize.z, thickness);
                        if (boundaryAxes < 2) continue;
                        Vector3 position = (new Vector3(x, y, z) - mainCenter) * pearlSpacing;
                        int axis = GetEdgeAxis(x, y, z, gridSize, thickness);
                        float edgeProgress01 = GetEdgeProgress01(x, y, z, gridSize, thickness, axis);
                        int frameDepth = GetFrameDepth(x, y, z, gridSize);
                        points.Add(new FramePoint(position, false, axis, edgeProgress01, frameDepth));
                    }

            if (!addIndirectLayer) return points;

            Vector3Int cellSize = gridSize - Vector3Int.one;
            int cellThickness = Mathf.Max(1, thickness - 1);
            for (int z = 0; z < cellSize.z; z++)
                for (int y = 0; y < cellSize.y; y++)
                    for (int x = 0; x < cellSize.x; x++)
                    {
                        int boundaryAxes = CountBoundaryAxes(x, y, z, cellSize.x, cellSize.y, cellSize.z, cellThickness);
                        if (boundaryAxes < 2) continue;
                        Vector3 position = (new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) - mainCenter) * pearlSpacing;
                        int axis = GetEdgeAxis(x, y, z, cellSize, cellThickness);
                        float edgeProgress01 = GetEdgeProgress01(x, y, z, cellSize, cellThickness, axis);
                        int frameDepth = GetFrameDepth(x, y, z, cellSize);
                        points.Add(new FramePoint(position, true, axis, edgeProgress01, frameDepth));
                    }

            return points;
        }

        private static int CountBoundaryAxes(int x, int y, int z, int sx, int sy, int sz, int thickness)
        {
            int count = 0;
            if (IsNearBoundary(x, sx, thickness)) count++;
            if (IsNearBoundary(y, sy, thickness)) count++;
            if (IsNearBoundary(z, sz, thickness)) count++;
            return count;
        }

        private static bool IsNearBoundary(int coordinate, int size, int thickness)
        {
            return coordinate < thickness || coordinate >= size - thickness;
        }

        private static int GetFrameDepth(int x, int y, int z, Vector3Int size)
        {
            int dx = Mathf.Min(x, size.x - 1 - x);
            int dy = Mathf.Min(y, size.y - 1 - y);
            int dz = Mathf.Min(z, size.z - 1 - z);
            if (dx > dy) Swap(ref dx, ref dy);
            if (dy > dz) Swap(ref dy, ref dz);
            if (dx > dy) Swap(ref dx, ref dy);
            return Mathf.Max(0, dy);
        }

        private static void Swap(ref int a, ref int b)
        {
            int temporary = a;
            a = b;
            b = temporary;
        }

        private static int GetEdgeAxis(int x, int y, int z, Vector3Int size, int thickness)
        {
            if (!IsNearBoundary(x, size.x, thickness)) return 0;
            if (!IsNearBoundary(y, size.y, thickness)) return 1;
            if (!IsNearBoundary(z, size.z, thickness)) return 2;
            return 0;
        }

        private static float GetEdgeProgress01(int x, int y, int z, Vector3Int size, int thickness, int axis)
        {
            if (CountBoundaryAxes(x, y, z, size.x, size.y, size.z, thickness) >= 3) return 1f;

            int coordinate = axis == 0 ? x : axis == 1 ? y : z;
            int axisSize = axis == 0 ? size.x : axis == 1 ? size.y : size.z;
            float center = (axisSize - 1) * 0.5f;
            float halfLength = Mathf.Max(0.5f, center);
            return Mathf.Clamp01(Mathf.Abs(coordinate - center) / halfLength);
        }

        private List<BallLayoutEntry> BuildLayout(List<FramePoint> points)
        {
            string[] colors = GetActivePalette();
            var layout = new List<BallLayoutEntry>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                FramePoint point = points[i];
                int colorIndex = GetColorIndex(point, colors.Length);
                layout.Add(new BallLayoutEntry
                {
                    localPosition = Round3(point.position),
                    hexColor = colors[NormalizePaletteIndex(colorIndex, colors.Length)],
                    shellIndex = point.indirect ? 1 : 0,
                    patchId = point.axis
                });
            }

            if (layout.Count == 0) throw new InvalidOperationException("Cube frame produced no pearls.");
            return layout;
        }

        private int GetColorIndex(FramePoint point, int colorCount)
        {
            if (colorCount <= 1 || colorMode == ColorMode.Single || colorMode == ColorMode.RandomRegions) return 0;

            int rawIndex;
            switch (colorMode)
            {
                case ColorMode.FromEdgeCenters:
                    rawIndex = GetRepeatedProgressIndex(point.edgeProgress01, edgeCenterRepeats, colorCount);
                    break;
                case ColorMode.MainAndIndirect:
                    rawIndex = point.indirect ? 1 : 0;
                    break;
                case ColorMode.FromCorners:
                    float cornerDistance = Mathf.Pow(Mathf.Clamp01(1f - point.edgeProgress01), cornerFalloff);
                    rawIndex = GetRepeatedProgressIndex(cornerDistance, cornerRepeats, colorCount);
                    break;
                case ColorMode.AlongEdges:
                    rawIndex = GetRepeatedProgressIndex(GetDirectionalEdgeProgress(point), alongEdgeRepeats, colorCount);
                    break;
                case ColorMode.ByEdgeAxis:
                    rawIndex = point.axis;
                    break;
                case ColorMode.EightCorners:
                    rawIndex = GetNearestCornerIndex(point.position);
                    break;
                case ColorMode.Checker3D:
                    rawIndex = GetCheckerIndex(point.position);
                    break;
                case ColorMode.PrismaticLines:
                    rawIndex = GetPrismaticColorIndex(point.frameDepth, colorCount);
                    break;
                default:
                    rawIndex = 0;
                    break;
            }

            if (colorMode != ColorMode.PrismaticLines)
                rawIndex /= Mathf.Max(1, colorThickness);
            if (reversePalette) rawIndex = colorCount - 1 - rawIndex;
            rawIndex += colorOffset + (point.indirect ? indirectColorOffset : 0);
            return rawIndex;
        }

        private int GetPrismaticColorIndex(int depth, int colorCount)
        {
            int totalThickness = 0;
            for (int i = 0; i < colorCount; i++)
                totalThickness += GetPrismaticThickness(i);

            int depthInCycle = Mathf.Max(0, depth) % Mathf.Max(1, totalThickness);
            int accumulated = 0;
            for (int color = 0; color < colorCount; color++)
            {
                accumulated += GetPrismaticThickness(color);
                if (depthInCycle < accumulated) return color;
            }

            return 0;
        }

        private int GetPrismaticThickness(int colorIndex)
        {
            if (prismaticLineThickness == null || colorIndex < 0 || colorIndex >= prismaticLineThickness.Length)
                return 1;
            return Mathf.Max(1, prismaticLineThickness[colorIndex]);
        }

        private static int GetRepeatedProgressIndex(float progress01, int repeats, int colorCount)
        {
            float phase = Mathf.Clamp01(progress01) * Mathf.Max(1, repeats);
            int index = Mathf.FloorToInt(phase * colorCount);
            return Mathf.Min(Mathf.Max(1, repeats) * colorCount - 1, index);
        }

        private float GetDirectionalEdgeProgress(FramePoint point)
        {
            Vector3 size = GetBoundsSize();
            float coordinate = point.axis == 0 ? point.position.x : point.axis == 1 ? point.position.y : point.position.z;
            float length = point.axis == 0 ? size.x : point.axis == 1 ? size.y : size.z;
            return Mathf.InverseLerp(-length * 0.5f, length * 0.5f, coordinate);
        }

        private static int GetNearestCornerIndex(Vector3 position)
        {
            int x = position.x >= 0f ? 1 : 0;
            int y = position.y >= 0f ? 1 : 0;
            int z = position.z >= 0f ? 1 : 0;
            return x | y << 1 | z << 2;
        }

        private int GetCheckerIndex(Vector3 position)
        {
            float cell = pearlSpacing * Mathf.Max(1, checkerCellSize);
            int x = Mathf.FloorToInt(position.x / cell);
            int y = Mathf.FloorToInt(position.y / cell);
            int z = Mathf.FloorToInt(position.z / cell);
            return x + y + z;
        }

        private static int NormalizePaletteIndex(int index, int colorCount)
        {
            if (colorCount <= 0) return 0;
            return (index % colorCount + colorCount) % colorCount;
        }

        private static int GetProportionalColorIndex(float progress01, int colorCount)
        {
            if (colorCount <= 1) return 0;
            return Mathf.Min(colorCount - 1, Mathf.FloorToInt(Mathf.Clamp01(progress01) * colorCount));
        }

        private BakedPearlLevel SaveAsset(List<BallLayoutEntry> layout)
        {
            string directory = Path.GetDirectoryName(outputPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(directory) && !AssetDatabase.IsValidFolder(directory)) CreateFolders(directory);
            var asset = AssetDatabase.LoadAssetAtPath<BakedPearlLevel>(outputPath);
            if (asset == null)
            {
                asset = CreateInstance<BakedPearlLevel>();
                AssetDatabase.CreateAsset(asset, outputPath);
            }

            asset.levelName = string.IsNullOrWhiteSpace(levelName) ? "Pearl Cube Frame" : levelName;
            asset.sourceBoundsSize = GetBoundsSize();
            asset.pearlSpacing = pearlSpacing;
            asset.layerCount = addIndirectLayer ? 2 : 1;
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
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, part);
                current = next;
            }
        }

        private static void AssignToOpenSceneMap(BakedPearlLevel asset)
        {
            MapDefinition map = FindObjectOfType<MapDefinition>();
            if (map == null)
            {
                Debug.LogWarning("[Pearl Cube Frame Baker] No MapDefinition exists in the active scene. The baked asset was still created.");
                return;
            }

            Undo.RecordObject(map, "Assign pearl cube frame level");
            map.bakedLevel = asset;
            map.mapName = asset.levelName;
            EditorUtility.SetDirty(map);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            Selection.activeGameObject = map.gameObject;
        }

        private PreviewStats CalculateStats(List<FramePoint> points, List<BallLayoutEntry> layout)
        {
            float minDistance = float.MaxValue;
            int checks = Mathf.Min(layout.Count, 1500);
            for (int i = 0; i < checks; i++)
                for (int j = i + 1; j < checks; j++)
                    minDistance = Mathf.Min(minDistance, Vector3.Distance(layout[i].localPosition, layout[j].localPosition));

            return new PreviewStats
            {
                generated = true,
                mainCount = points.Count(p => !p.indirect),
                indirectCount = points.Count(p => p.indirect),
                totalCount = layout.Count,
                minDistance = minDistance == float.MaxValue ? 0f : minDistance
            };
        }

        private void ValidateInputs()
        {
            if (!outputPath.StartsWith("Assets/", StringComparison.Ordinal) || !outputPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Output Asset must be an Assets/.../*.asset path.");
            if (gridSize.x < 2 || gridSize.y < 2 || gridSize.z < 2)
                throw new InvalidOperationException("Every Grid Size axis must contain at least 2 pearls.");
            if (edgeThickness < 2)
                throw new InvalidOperationException("Edge Thickness must be 2 or greater.");
            EnsurePaletteSize();
            GradientBakerPaletteUtility.Validate(gradientPalette, gradientSelection);
            GradientBakerPaletteUtility.SyncLegacyPalette(gradientPalette, gradientSelection, ref palette, ref paletteColorCount);
            for (int i = 0; i < paletteColorCount; i++)
                if (!ColorUtility.TryParseHtmlString(palette[i], out _))
                    throw new InvalidOperationException("Color " + (i + 1) + " is not a valid hex color.");
        }

        private int GetSafeThickness()
        {
            int maximum = Mathf.Max(1, (Mathf.Min(gridSize.x, Mathf.Min(gridSize.y, gridSize.z)) - 1) / 2);
            return Mathf.Clamp(edgeThickness, 1, maximum);
        }

        private Vector3 GetBoundsSize()
        {
            return new Vector3(
                Mathf.Max(1, gridSize.x - 1) * pearlSpacing,
                Mathf.Max(1, gridSize.y - 1) * pearlSpacing,
                Mathf.Max(1, gridSize.z - 1) * pearlSpacing);
        }

        private void EnsurePaletteSize()
        {
            paletteColorCount = Mathf.Clamp(paletteColorCount, 1, 8);
            if (palette == null || palette.Length == 0) palette = new[] { "#45E8B8", "#4A2AC7" };
            if (palette.Length >= paletteColorCount) return;
            string[] defaults = { "#45E8B8", "#4A2AC7", "#F4D44D", "#F04491", "#24C76B", "#9B5CFF", "#FF8A2A", "#FFFFFF" };
            Array.Resize(ref palette, paletteColorCount);
            for (int i = 0; i < palette.Length; i++)
                if (string.IsNullOrWhiteSpace(palette[i])) palette[i] = defaults[i % defaults.Length];
        }

        private string[] GetActivePalette()
        {
            if (gradientPalette != null) return GradientBakerPaletteUtility.GetMarkerColors(gradientPalette, gradientSelection);
            EnsurePaletteSize();
            return palette.Take(paletteColorCount).Select(BallColorUtilities.NormalizeHex).ToArray();
        }

        private static Vector3 Round3(Vector3 value) => new Vector3(Round3(value.x), Round3(value.y), Round3(value.z));
        private static float Round3(float value) => Mathf.Round(value * 1000f) / 1000f;

        private struct FramePoint
        {
            public readonly Vector3 position;
            public readonly bool indirect;
            public readonly int axis;
            public readonly float edgeProgress01;
            public readonly int frameDepth;

            public FramePoint(Vector3 position, bool indirect, int axis, float edgeProgress01, int frameDepth)
            {
                this.position = position;
                this.indirect = indirect;
                this.axis = axis;
                this.edgeProgress01 = edgeProgress01;
                this.frameDepth = frameDepth;
            }
        }

        private struct PreviewStats
        {
            public bool generated;
            public int mainCount;
            public int indirectCount;
            public int totalCount;
            public float minDistance;
        }
    }
}
