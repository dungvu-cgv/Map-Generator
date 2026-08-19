using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PearlGem.GradientDemo;

namespace PearlGem.MapBaker
{
    public sealed class PearlShapeLevelBakerWindow : EditorWindow
    {
        private enum ShapeMode { Cube, Cylinder, Cone, Ellipsoid, Torus }
        private enum ColorMode { Rows, Columns, Shells, DiagonalBands, RandomRegions }

        private ShapeMode shapeMode = ShapeMode.Cylinder;
        private ColorMode colorMode = ColorMode.DiagonalBands;
        private int colorThickness = 1;
        private int randomRegionCount = 8, minimumPearlsPerRegion = 100, regionRandomSeed = 12345;
        private string levelName = "Pearl Shape";
        private string outputPath = "Assets/Levels/PearlShape.asset";
        private float pearlSpacing = 0.28f;
        private int shellCount = 1;
        private float shellSpacing = 0.25f;
        private Vector3 size = new Vector3(4f, 4f, 4f);
        private float torusMajorRadius = 1.45f;
        private float torusMinorRadius = 0.65f;
        private bool capTop = true;
        private bool capBottom = true;
        private float rowOffset = 0.5f;
        private string[] palette = { "#45E8B8", "#4A2AC7", "#F4D44D", "#F04491" };
        private int paletteColorCount = 3;
        private GradientPearlPalette gradientPalette;
        [SerializeField] private GradientPresetSelection gradientSelection = new GradientPresetSelection();
        private PreviewStats lastStats;

        [MenuItem("Tools/Pearl Gem/Map Baker Export/Pearl Shape Baker")]
        private static void Open()
        {
            var window = GetWindow<PearlShapeLevelBakerWindow>("Pearl Shape Baker");
            window.minSize = new Vector2(430f, 500f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Baked 3D Pearl Shapes", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Generates clean staggered pearl lattices for non-sphere primitive shapes, saved as BakedPearlLevel assets.",
                MessageType.Info);

            shapeMode = (ShapeMode)EditorGUILayout.EnumPopup("Shape", shapeMode);
            colorMode = (ColorMode)EditorGUILayout.EnumPopup("Color Mode", colorMode);
            colorThickness = Mathf.Max(1, EditorGUILayout.IntField("Color Thickness", colorThickness));
            DrawRandomRegionSettings();
            levelName = EditorGUILayout.TextField("Level Name", levelName);
            outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
            pearlSpacing = Mathf.Max(0.03f, EditorGUILayout.FloatField("Pearl Spacing", pearlSpacing));
            shellCount = EditorGUILayout.IntSlider("Shells", shellCount, 1, 6);
            shellSpacing = Mathf.Max(0.01f, EditorGUILayout.FloatField("Shell Spacing", shellSpacing));
            rowOffset = EditorGUILayout.Slider("Row Offset", rowOffset, 0f, 1f);

            if (shapeMode == ShapeMode.Torus)
            {
                torusMajorRadius = Mathf.Max(0.05f, EditorGUILayout.FloatField("Major Radius", torusMajorRadius));
                torusMinorRadius = Mathf.Max(0.05f, EditorGUILayout.FloatField("Minor Radius", torusMinorRadius));
            }
            else
            {
                size = Vector3.Max(Vector3.one * 0.1f, EditorGUILayout.Vector3Field("Size", size));
            }

            if (shapeMode == ShapeMode.Cylinder || shapeMode == ShapeMode.Cone)
            {
                capTop = EditorGUILayout.Toggle("Cap Top", capTop);
                capBottom = EditorGUILayout.Toggle("Cap Bottom", capBottom);
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
            gradientPalette = GradientBakerPaletteUtility.DrawPaletteField(gradientPalette, gradientSelection);

            EditorGUILayout.Space();
            if (GUILayout.Button("Bake Shape Asset", GUILayout.Height(40f)))
            {
                Bake();
            }

            if (lastStats.generated)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Last Result", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Pearls", lastStats.pearlCount.ToString());
                EditorGUILayout.LabelField("Min Distance", lastStats.minDistance.ToString("0.000"));
                EditorGUILayout.HelpBox(lastStats.warningText, string.IsNullOrEmpty(lastStats.warningText) ? MessageType.Info : MessageType.Warning);
            }
        }

        private void Bake()
        {
            try
            {
                ValidateInputs();
                List<BallLayoutEntry> layout = BuildLayout();
                ApplyRandomRegions(layout);
                GradientBakerPaletteUtility.ApplyPresetIndices(layout, gradientPalette, gradientSelection);
                BakedPearlLevel asset = SaveAsset(layout);
                AssignToOpenSceneMap(asset);
                lastStats = CalculateStats(layout);
                Debug.Log($"[Pearl Shape Baker] Baked {layout.Count} pearls to {outputPath}");
                EditorUtility.DisplayDialog("Pearl shape baked", $"Created {layout.Count} pearls.\nSaved: {outputPath}", "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Bake failed", exception.Message, "OK");
            }
        }

        private List<BallLayoutEntry> BuildLayout()
        {
            var points = new List<ShapePoint>();
            for (int shell = 0; shell < shellCount; shell++)
            {
                if (shapeMode == ShapeMode.Cube) AddCube(points, shell);
                else if (shapeMode == ShapeMode.Cylinder) AddCylinder(points, shell);
                else if (shapeMode == ShapeMode.Cone) AddCone(points, shell);
                else if (shapeMode == ShapeMode.Ellipsoid) AddEllipsoid(points, shell);
                else AddTorus(points, shell);
            }

            points = RemoveDuplicates(points, pearlSpacing * 0.45f);
            string[] activePalette = GetActivePalette();
            var result = new List<BallLayoutEntry>(points.Count);
            for (int i = 0; i < points.Count; i++)
            {
                ShapePoint point = points[i];
                int patch = point.row * 1000 + point.column;
                result.Add(new BallLayoutEntry
                {
                    localPosition = Round3(point.position),
                    hexColor = PickColor(activePalette, point),
                    shellIndex = point.shell,
                    patchId = point.shell * 100000 + patch
                });
            }

            if (result.Count == 0) throw new InvalidOperationException("Shape layout produced no pearls.");
            return result;
        }

        private void AddCube(List<ShapePoint> points, int shell)
        {
            Vector3 half = Vector3.Max(Vector3.one * pearlSpacing, size * 0.5f - Vector3.one * shell * shellSpacing);
            int cx = Mathf.Max(1, Mathf.RoundToInt(half.x * 2f / pearlSpacing));
            int cy = Mathf.Max(1, Mathf.RoundToInt(half.y * 2f / pearlSpacing));
            int cz = Mathf.Max(1, Mathf.RoundToInt(half.z * 2f / pearlSpacing));
            AddCubeFace(points, half, shell, cx, cy, Vector3.forward);
            AddCubeFace(points, half, shell, cx, cy, Vector3.back);
            AddCubeFace(points, half, shell, cx, cz, Vector3.up);
            AddCubeFace(points, half, shell, cx, cz, Vector3.down);
            AddCubeFace(points, half, shell, cz, cy, Vector3.right);
            AddCubeFace(points, half, shell, cz, cy, Vector3.left);
        }

        private static void AddCubeFace(List<ShapePoint> points, Vector3 half, int shell, int columns, int rows, Vector3 normal)
        {
            for (int row = 0; row <= rows; row++)
            {
                float offset = row % 2 == 1 ? 0.5f : 0f;
                for (int col = 0; col <= columns; col++)
                {
                    float u = Mathf.Lerp(-1f, 1f, (col + offset) / columns);
                    float v = Mathf.Lerp(-1f, 1f, row / (float)rows);
                    if (u > 1f) continue;
                    Vector3 p;
                    if (Mathf.Abs(normal.z) > 0.5f) p = new Vector3(u * half.x, v * half.y, normal.z * half.z);
                    else if (Mathf.Abs(normal.y) > 0.5f) p = new Vector3(u * half.x, normal.y * half.y, v * half.z);
                    else p = new Vector3(normal.x * half.x, v * half.y, u * half.z);
                    points.Add(new ShapePoint(p, shell, row, col));
                }
            }
        }

        private void AddCylinder(List<ShapePoint> points, int shell)
        {
            float radius = Mathf.Max(pearlSpacing, Mathf.Min(size.x, size.z) * 0.5f - shell * shellSpacing);
            float height = Mathf.Max(pearlSpacing, size.y - shell * shellSpacing * 2f);
            int rows = Mathf.Max(1, Mathf.RoundToInt(height / (pearlSpacing * Mathf.Sqrt(3f) * 0.5f)));
            for (int row = 0; row <= rows; row++)
            {
                float y = Mathf.Lerp(-height * 0.5f, height * 0.5f, row / (float)rows);
                int columns = Mathf.Max(6, Mathf.RoundToInt(2f * Mathf.PI * radius / pearlSpacing));
                for (int col = 0; col < columns; col++)
                {
                    float angle = (col + row * rowOffset) / columns * Mathf.PI * 2f;
                    points.Add(new ShapePoint(new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius), shell, row, col));
                }
            }

            if (capTop) AddDisc(points, radius, height * 0.5f, shell, rows + 1);
            if (capBottom) AddDisc(points, radius, -height * 0.5f, shell, rows + 2);
        }

        private void AddCone(List<ShapePoint> points, int shell)
        {
            float baseRadius = Mathf.Max(pearlSpacing, Mathf.Min(size.x, size.z) * 0.5f - shell * shellSpacing);
            float height = Mathf.Max(pearlSpacing, size.y - shell * shellSpacing * 2f);
            int rows = Mathf.Max(2, Mathf.RoundToInt(height / (pearlSpacing * Mathf.Sqrt(3f) * 0.5f)));
            for (int row = 0; row <= rows; row++)
            {
                float t = row / (float)rows;
                float y = Mathf.Lerp(-height * 0.5f, height * 0.5f, t);
                float radius = baseRadius * (1f - t);
                int columns = radius < pearlSpacing * 0.35f ? 1 : Mathf.Max(3, Mathf.RoundToInt(2f * Mathf.PI * radius / pearlSpacing));
                for (int col = 0; col < columns; col++)
                {
                    float angle = (col + row * rowOffset) / columns * Mathf.PI * 2f;
                    points.Add(new ShapePoint(new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius), shell, row, col));
                }
            }

            if (capBottom) AddDisc(points, baseRadius, -height * 0.5f, shell, rows + 1);
        }

        private void AddEllipsoid(List<ShapePoint> points, int shell)
        {
            Vector3 radii = Vector3.Max(Vector3.one * pearlSpacing, size * 0.5f - Vector3.one * shell * shellSpacing);
            float averageRadius = (radii.x + radii.y + radii.z) / 3f;
            int rows = Mathf.Max(3, Mathf.RoundToInt(Mathf.PI * averageRadius / (pearlSpacing * Mathf.Sqrt(3f) * 0.5f)));
            for (int row = 0; row <= rows; row++)
            {
                float theta = row / (float)rows * Mathf.PI;
                float y = Mathf.Cos(theta);
                float ring = Mathf.Sin(theta);
                int columns = ring < 0.05f ? 1 : Mathf.Max(3, Mathf.RoundToInt(2f * Mathf.PI * ring * Mathf.Max(radii.x, radii.z) / pearlSpacing));
                for (int col = 0; col < columns; col++)
                {
                    float angle = (col + row * rowOffset) / columns * Mathf.PI * 2f;
                    var p = new Vector3(Mathf.Cos(angle) * ring * radii.x, y * radii.y, Mathf.Sin(angle) * ring * radii.z);
                    points.Add(new ShapePoint(p, shell, row, col));
                }
            }
        }

        private void AddTorus(List<ShapePoint> points, int shell)
        {
            float major = Mathf.Max(pearlSpacing, torusMajorRadius - shell * shellSpacing);
            float minor = Mathf.Max(pearlSpacing * 0.5f, torusMinorRadius - shell * shellSpacing);
            int majorSteps = Mathf.Max(8, Mathf.RoundToInt(2f * Mathf.PI * major / pearlSpacing));
            int minorSteps = Mathf.Max(4, Mathf.RoundToInt(2f * Mathf.PI * minor / pearlSpacing));
            int safeColorCount = Mathf.Max(1, paletteColorCount);
            float desiredRegions = majorSteps / (float)Mathf.Max(1, colorThickness);
            int cyclicRegionCount = Mathf.Max(1, Mathf.FloorToInt(desiredRegions / safeColorCount)) * safeColorCount;
            for (int row = 0; row < minorSteps; row++)
            {
                float tube = row / (float)minorSteps * Mathf.PI * 2f;
                for (int col = 0; col < majorSteps; col++)
                {
                    float ring = (col + row * rowOffset) / majorSteps * Mathf.PI * 2f;
                    float radial = major + Mathf.Cos(tube) * minor;
                    var p = new Vector3(Mathf.Cos(ring) * radial, Mathf.Sin(tube) * minor, Mathf.Sin(ring) * radial);
                    int mirroredTubeRow = Mathf.Min(row, minorSteps - row);
                    float longitude01 = Mathf.Repeat((col + row * rowOffset) / Mathf.Max(1f, majorSteps), 1f);
                    int longitudeRegion = Mathf.Min(cyclicRegionCount - 1, Mathf.FloorToInt(longitude01 * cyclicRegionCount));
                    int longitudeColumn = longitudeRegion * Mathf.Max(1, colorThickness);
                    points.Add(new ShapePoint(p, shell, mirroredTubeRow, longitudeColumn));
                }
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

        private void AddDisc(List<ShapePoint> points, float radius, float y, int shell, int rowBase)
        {
            float rowHeight = pearlSpacing * Mathf.Sqrt(3f) * 0.5f;
            int rows = Mathf.CeilToInt(radius / rowHeight);
            int cols = Mathf.CeilToInt(radius / pearlSpacing);
            for (int row = -rows; row <= rows; row++)
            {
                float z = row * rowHeight;
                float offset = row % 2 == 0 ? 0f : pearlSpacing * 0.5f;
                for (int col = -cols; col <= cols; col++)
                {
                    float x = col * pearlSpacing + offset;
                    if (x * x + z * z <= radius * radius + 0.0001f)
                    {
                        points.Add(new ShapePoint(new Vector3(x, y, z), shell, rowBase + row + rows, col + cols));
                    }
                }
            }
        }

        private static List<ShapePoint> RemoveDuplicates(List<ShapePoint> points, float epsilon)
        {
            var result = new List<ShapePoint>();
            var seen = new HashSet<string>();
            float eps = Mathf.Max(0.0001f, epsilon);
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = points[i].position;
                string key = Mathf.RoundToInt(p.x / eps) + "_" + Mathf.RoundToInt(p.y / eps) + "_" + Mathf.RoundToInt(p.z / eps);
                if (seen.Add(key)) result.Add(points[i]);
            }

            return result;
        }

        private string PickColor(string[] activePalette, ShapePoint point)
        {
            if (activePalette.Length == 0) return "#FFFFFF";
            if (colorMode == ColorMode.Rows) return activePalette[Mathf.Abs(point.row) / colorThickness % activePalette.Length];
            if (colorMode == ColorMode.Columns) return activePalette[Mathf.Abs(point.column) / colorThickness % activePalette.Length];
            if (colorMode == ColorMode.Shells) return activePalette[point.shell / colorThickness % activePalette.Length];
            int diagonalRegion = Mathf.FloorToInt((point.column - point.row) / (float)Mathf.Max(1, colorThickness));
            int paletteIndex = ((diagonalRegion % activePalette.Length) + activePalette.Length) % activePalette.Length;
            return activePalette[paletteIndex];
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

            asset.levelName = string.IsNullOrWhiteSpace(levelName) ? "Pearl Shape" : levelName;
            asset.sourceBoundsSize = shapeMode == ShapeMode.Torus
                ? new Vector3((torusMajorRadius + torusMinorRadius) * 2f, torusMinorRadius * 2f, (torusMajorRadius + torusMinorRadius) * 2f)
                : size;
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
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, part);
                current = next;
            }
        }

        private static void AssignToOpenSceneMap(BakedPearlLevel asset)
        {
            MapDefinition map = FindObjectOfType<MapDefinition>();
            if (map == null)
            {
                Debug.LogWarning("[Pearl Shape Baker] No MapDefinition exists in the active scene. The baked asset was still created.");
                return;
            }

            Undo.RecordObject(map, "Assign pearl shape level");
            map.bakedLevel = asset;
            map.mapName = asset.levelName;
            EditorUtility.SetDirty(map);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            Selection.activeGameObject = map.gameObject;
        }

        private PreviewStats CalculateStats(List<BallLayoutEntry> layout)
        {
            float minDistance = float.MaxValue;
            int checks = Mathf.Min(layout.Count, 1200);
            for (int i = 0; i < checks; i++)
            {
                for (int j = i + 1; j < checks; j++)
                {
                    float distance = Vector3.Distance(layout[i].localPosition, layout[j].localPosition);
                    if (distance < minDistance) minDistance = distance;
                }
            }

            string warning = minDistance < pearlSpacing * 0.78f ? "possible overlaps" : "No major warnings.";
            return new PreviewStats { generated = true, pearlCount = layout.Count, minDistance = minDistance == float.MaxValue ? 0f : minDistance, warningText = warning };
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
            if (palette == null || palette.Length == 0) palette = new[] { "#45E8B8", "#4A2AC7", "#F4D44D" };
            if (palette.Length < paletteColorCount)
            {
                string[] defaults = { "#45E8B8", "#4A2AC7", "#F4D44D", "#F04491", "#24C76B", "#9B5CFF", "#FF8A2A", "#FFFFFF" };
                Array.Resize(ref palette, paletteColorCount);
                for (int i = 0; i < palette.Length; i++)
                {
                    if (string.IsNullOrWhiteSpace(palette[i])) palette[i] = defaults[i % defaults.Length];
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

        private struct ShapePoint
        {
            public Vector3 position;
            public int shell;
            public int row;
            public int column;

            public ShapePoint(Vector3 position, int shell, int row, int column)
            {
                this.position = position;
                this.shell = shell;
                this.row = row;
                this.column = column;
            }
        }

        private struct PreviewStats
        {
            public bool generated;
            public int pearlCount;
            public float minDistance;
            public string warningText;
        }
    }
}
