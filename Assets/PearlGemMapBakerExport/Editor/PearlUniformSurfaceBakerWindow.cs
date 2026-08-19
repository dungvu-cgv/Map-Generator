using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PearlGem.GradientDemo;

namespace PearlGem.MapBaker
{
    public sealed class PearlUniformSurfaceBakerWindow : EditorWindow
    {
        private enum SourceMode { Cube, Cylinder, Mesh }
        private enum ColorMode { Patch, HeightBands, SurfaceOrder, RandomRegions }

        private SourceMode sourceMode = SourceMode.Cylinder;
        private ColorMode colorMode = ColorMode.Patch;
        private int colorThickness = 1;
        private int randomRegionCount = 8, minimumPearlsPerRegion = 100, regionRandomSeed = 12345;
        private string levelName = "Pearl Uniform Surface";
        private string outputPath = "Assets/Levels/PearlUniformSurface.asset";
        private Mesh sourceMesh;
        private Vector3 size = new Vector3(4f, 4f, 4f);
        private float cylinderRadius = 2f;
        private float cylinderHeight = 4f;
        private float pearlSpacing = 0.28f;
        private float minDistanceScale = 0.86f;
        private int shellCount = 1;
        private float shellSpacing = 0.25f;
        private int heightBandCount = 4;
        private string[] palette = { "#45E8B8", "#4A2AC7", "#F4D44D", "#F04491" };
        private int paletteColorCount = 3;
        private GradientPearlPalette gradientPalette;
        [SerializeField] private GradientPresetSelection gradientSelection = new GradientPresetSelection();
        private PreviewStats lastStats;

        [MenuItem("Tools/Pearl Gem/Map Baker Export/Pearl Uniform Surface Baker")]
        private static void Open()
        {
            var window = GetWindow<PearlUniformSurfaceBakerWindow>("Pearl Uniform Surface Baker");
            window.minSize = new Vector2(460f, 540f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Baked Uniform Surface", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Uses a square grid for cube faces, a wrapped staggered grid for cylinders, and triangle sampling for arbitrary meshes. " +
                "All surface candidates are merged before one global 3D distance filter is applied.",
                MessageType.Info);

            sourceMode = (SourceMode)EditorGUILayout.EnumPopup("Source", sourceMode);
            colorMode = (ColorMode)EditorGUILayout.EnumPopup("Color Mode", colorMode);
            colorThickness = Mathf.Max(1, EditorGUILayout.IntField("Color Thickness", colorThickness));
            DrawRandomRegionSettings();
            levelName = EditorGUILayout.TextField("Level Name", levelName);
            outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
            pearlSpacing = Mathf.Max(0.03f, EditorGUILayout.FloatField("Pearl Spacing", pearlSpacing));
            minDistanceScale = EditorGUILayout.Slider("Min Distance Scale", minDistanceScale, 0.55f, 1.1f);
            shellCount = EditorGUILayout.IntSlider("Shells", shellCount, 1, 6);
            shellSpacing = Mathf.Max(0.01f, EditorGUILayout.FloatField("Shell Spacing", shellSpacing));
            heightBandCount = EditorGUILayout.IntSlider("Height Band Count", heightBandCount, 1, 32);

            if (sourceMode == SourceMode.Mesh)
            {
                sourceMesh = (Mesh)EditorGUILayout.ObjectField("Source Mesh", sourceMesh, typeof(Mesh), false);
            }
            else if (sourceMode == SourceMode.Cube)
            {
                size = Vector3.Max(Vector3.one * 0.1f, EditorGUILayout.Vector3Field("Size", size));
            }
            else
            {
                cylinderRadius = Mathf.Max(0.05f, EditorGUILayout.FloatField("Cylinder Radius", cylinderRadius));
                cylinderHeight = Mathf.Max(0.05f, EditorGUILayout.FloatField("Cylinder Height", cylinderHeight));
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
            gradientPalette = GradientBakerPaletteUtility.DrawPaletteField(gradientPalette, gradientSelection);

            EditorGUILayout.Space();
            if (GUILayout.Button("Bake Uniform Surface Asset", GUILayout.Height(40f))) Bake();

            if (lastStats.generated)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Last Result", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Candidates", lastStats.candidateCount.ToString());
                EditorGUILayout.LabelField("Pearls", lastStats.pearlCount.ToString());
                EditorGUILayout.LabelField("Min Distance", lastStats.minDistance.ToString("0.000"));
                EditorGUILayout.HelpBox(lastStats.warningText, lastStats.warningText == "No major warnings." ? MessageType.Info : MessageType.Warning);
            }
        }

        private void Bake()
        {
            try
            {
                ValidateInputs();
                var candidates = BuildCandidates();
                var layout = FilterCandidates(candidates);
                ApplyRandomRegions(layout);
                GradientBakerPaletteUtility.ApplyPresetIndices(layout, gradientPalette, gradientSelection);
                var asset = SaveAsset(layout);
                AssignToOpenSceneMap(asset);
                lastStats = CalculateStats(candidates.Count, layout);
                Debug.Log($"[Pearl Uniform Surface Baker] Baked {layout.Count} pearls from {candidates.Count} candidates to {outputPath}");
                EditorUtility.DisplayDialog("Uniform surface baked", $"Created {layout.Count} pearls.\nSaved: {outputPath}", "OK");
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

        private List<Candidate> BuildCandidates()
        {
            var candidates = new List<Candidate>();
            for (int shell = 0; shell < shellCount; shell++)
            {
                if (sourceMode == SourceMode.Cube) AddCubeCandidates(candidates, shell);
                else if (sourceMode == SourceMode.Cylinder) AddCylinderCandidates(candidates, shell);
                else AddMeshCandidates(candidates, shell);
            }

            if (candidates.Count == 0) throw new InvalidOperationException("Surface sampling produced no candidates.");
            return candidates;
        }

        private void AddCubeCandidates(List<Candidate> candidates, int shell)
        {
            Vector3 half = Vector3.Max(Vector3.one * pearlSpacing, size * 0.5f - Vector3.one * shell * shellSpacing);
            AddCubeEdges(candidates, shell, half);
            AddSquarePlanePatch(candidates, shell, 0, Vector3.forward, half, half.x, half.y);
            AddSquarePlanePatch(candidates, shell, 1, Vector3.back, half, half.x, half.y);
            AddSquarePlanePatch(candidates, shell, 2, Vector3.up, half, half.x, half.z);
            AddSquarePlanePatch(candidates, shell, 3, Vector3.down, half, half.x, half.z);
            AddSquarePlanePatch(candidates, shell, 4, Vector3.right, half, half.z, half.y);
            AddSquarePlanePatch(candidates, shell, 5, Vector3.left, half, half.z, half.y);
        }

        private void AddCubeEdges(List<Candidate> candidates, int shell, Vector3 half)
        {
            int patch = -100;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    AddLineCandidates(candidates, shell, patch++, new Vector3(sx * half.x, sy * half.y, -half.z), new Vector3(sx * half.x, sy * half.y, half.z));

            for (int sx = -1; sx <= 1; sx += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    AddLineCandidates(candidates, shell, patch++, new Vector3(sx * half.x, -half.y, sz * half.z), new Vector3(sx * half.x, half.y, sz * half.z));

            for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                    AddLineCandidates(candidates, shell, patch++, new Vector3(-half.x, sy * half.y, sz * half.z), new Vector3(half.x, sy * half.y, sz * half.z));
        }

        private void AddLineCandidates(List<Candidate> candidates, int shell, int patch, Vector3 a, Vector3 b)
        {
            float length = Vector3.Distance(a, b);
            int count = Mathf.Max(1, Mathf.RoundToInt(length / pearlSpacing));
            Vector3 normal = ((a + b) * 0.5f).sqrMagnitude > 0.001f ? ((a + b) * 0.5f).normalized : Vector3.up;
            for (int i = 0; i <= count; i++)
            {
                candidates.Add(new Candidate(Vector3.Lerp(a, b, i / (float)count), normal, shell, patch, i, 0));
            }
        }

        private void AddSquarePlanePatch(List<Candidate> candidates, int shell, int patch, Vector3 normal, Vector3 half, float width, float height)
        {
            int rows = Mathf.Max(1, Mathf.FloorToInt(height * 2f / pearlSpacing));
            int cols = Mathf.Max(1, Mathf.FloorToInt(width * 2f / pearlSpacing));
            for (int row = 0; row <= rows; row++)
            {
                float v = (row - rows * 0.5f) * pearlSpacing;
                for (int col = 0; col <= cols; col++)
                {
                    float u = (col - cols * 0.5f) * pearlSpacing;
                    Vector3 p;
                    if (Mathf.Abs(normal.z) > 0.5f) p = new Vector3(u, v, normal.z * half.z);
                    else if (Mathf.Abs(normal.y) > 0.5f) p = new Vector3(u, normal.y * half.y, v);
                    else p = new Vector3(normal.x * half.x, v, u);
                    candidates.Add(new Candidate(p, normal, shell, patch, row, col));
                }
            }
        }

        private void AddCylinderCandidates(List<Candidate> candidates, int shell)
        {
            float radius = Mathf.Max(pearlSpacing, cylinderRadius - shell * shellSpacing);
            float height = Mathf.Max(pearlSpacing, cylinderHeight - shell * shellSpacing * 2f);
            int rows = Mathf.Max(1, Mathf.RoundToInt(height / (pearlSpacing * Mathf.Sqrt(3f) * 0.5f)));
            int columns = Mathf.Max(6, Mathf.RoundToInt(2f * Mathf.PI * radius / pearlSpacing));
            AddCylinderRimCandidates(candidates, shell, -10, radius, height * 0.5f, columns);
            AddCylinderRimCandidates(candidates, shell, -11, radius, -height * 0.5f, columns);
            for (int row = 0; row <= rows; row++)
            {
                float y = Mathf.Lerp(-height * 0.5f, height * 0.5f, row / (float)rows);
                for (int col = 0; col < columns; col++)
                {
                    float angle = (col + (row & 1) * 0.5f) / columns * Mathf.PI * 2f;
                    var normal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    candidates.Add(new Candidate(normal * radius + Vector3.up * y, normal, shell, 0, row, col));
                }
            }

            AddDiscCandidates(candidates, shell, 1, radius, height * 0.5f, Vector3.up);
            AddDiscCandidates(candidates, shell, 2, radius, -height * 0.5f, Vector3.down);
        }

        private void AddCylinderRimCandidates(List<Candidate> candidates, int shell, int patch, float radius, float y, int columns)
        {
            for (int col = 0; col < columns; col++)
            {
                float angle = col / (float)columns * Mathf.PI * 2f;
                var normal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                candidates.Add(new Candidate(normal * radius + Vector3.up * y, normal, shell, patch, 0, col));
            }
        }

        private void AddDiscCandidates(List<Candidate> candidates, int shell, int patch, float radius, float y, Vector3 normal)
        {
            float rowHeight = pearlSpacing * Mathf.Sqrt(3f) * 0.5f;
            int rows = Mathf.CeilToInt(radius / rowHeight);
            int cols = Mathf.CeilToInt(radius / pearlSpacing);
            for (int row = -rows; row <= rows; row++)
            {
                float z = row * rowHeight;
                float offset = (row & 1) == 0 ? 0f : pearlSpacing * 0.5f;
                for (int col = -cols; col <= cols; col++)
                {
                    float x = col * pearlSpacing + offset;
                    if (x * x + z * z <= radius * radius + 0.0001f)
                    {
                        candidates.Add(new Candidate(new Vector3(x, y, z), normal, shell, patch, row + rows, col + cols));
                    }
                }
            }
        }

        private void AddMeshCandidates(List<Candidate> candidates, int shell)
        {
            if (sourceMesh == null) throw new InvalidOperationException("Source Mesh is required.");
            Vector3[] vertices = sourceMesh.vertices;
            int[] triangles = sourceMesh.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]];
                Vector3 b = vertices[triangles[i + 1]];
                Vector3 c = vertices[triangles[i + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                if (normal.sqrMagnitude < 0.5f) continue;
                AddTriangleCandidates(candidates, shell, i / 3, a - normal * shell * shellSpacing, b - normal * shell * shellSpacing, c - normal * shell * shellSpacing, normal);
            }
        }

        private void AddTriangleCandidates(List<Candidate> candidates, int shell, int patch, Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            int count = Mathf.Max(1, Mathf.CeilToInt(area / (pearlSpacing * pearlSpacing * 0.65f)));
            for (int i = 0; i < count; i++)
            {
                float u = RadicalInverse(i + 1, 2);
                float v = RadicalInverse(i + 1, 3);
                if (u + v > 1f)
                {
                    u = 1f - u;
                    v = 1f - v;
                }

                candidates.Add(new Candidate(a + (b - a) * u + (c - a) * v, normal, shell, patch, i, 0));
            }
        }

        private List<BallLayoutEntry> FilterCandidates(List<Candidate> candidates)
        {
            string[] activePalette = GetActivePalette();
            float minDistance = pearlSpacing * minDistanceScale;
            float cellSize = Mathf.Max(0.001f, minDistance);
            var grid = new Dictionary<Vector3Int, List<Vector3>>();
            var result = new List<BallLayoutEntry>();
            candidates.Sort((a, b) => a.shell != b.shell ? a.shell.CompareTo(b.shell) : a.patch.CompareTo(b.patch));

            for (int i = 0; i < candidates.Count; i++)
            {
                Candidate candidate = candidates[i];
                Vector3Int cell = ToCell(candidate.position, cellSize);
                if (HasNearby(grid, cell, candidate.position, minDistance)) continue;
                if (!grid.TryGetValue(cell, out var bucket))
                {
                    bucket = new List<Vector3>();
                    grid[cell] = bucket;
                }

                bucket.Add(candidate.position);
                result.Add(new BallLayoutEntry
                {
                    localPosition = Round3(candidate.position),
                    hexColor = PickColor(activePalette, candidate),
                    shellIndex = candidate.shell,
                    patchId = candidate.shell * 100000 + (candidate.patch + 1000) * 1000 + candidate.row
                });
            }

            return result;
        }

        private string PickColor(string[] activePalette, Candidate candidate)
        {
            if (activePalette.Length == 0) return "#FFFFFF";
            if (colorMode == ColorMode.Patch) return activePalette[Mathf.Abs(candidate.patch) / colorThickness % activePalette.Length];
            if (colorMode == ColorMode.SurfaceOrder) return activePalette[Mathf.Abs(candidate.row + candidate.column) / colorThickness % activePalette.Length];
            Bounds bounds = GetSourceBounds();
            float minY = bounds.min.y;
            float maxY = bounds.max.y;
            float y01 = Mathf.InverseLerp(maxY, minY, candidate.position.y);
            int band = Mathf.FloorToInt(Mathf.Clamp01(y01) * heightBandCount);
            return activePalette[Mathf.Abs(band) / colorThickness % activePalette.Length];
        }

        private static Vector3Int ToCell(Vector3 p, float cellSize)
        {
            return new Vector3Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.y / cellSize), Mathf.FloorToInt(p.z / cellSize));
        }

        private static bool HasNearby(Dictionary<Vector3Int, List<Vector3>> grid, Vector3Int cell, Vector3 position, float minDistance)
        {
            float minSqr = minDistance * minDistance;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        var key = new Vector3Int(cell.x + x, cell.y + y, cell.z + z);
                        if (!grid.TryGetValue(key, out var bucket)) continue;
                        for (int i = 0; i < bucket.Count; i++)
                            if ((bucket[i] - position).sqrMagnitude < minSqr) return true;
                    }

            return false;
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

            asset.levelName = string.IsNullOrWhiteSpace(levelName) ? "Pearl Uniform Surface" : levelName;
            asset.sourceBoundsSize = GetSourceBounds().size;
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
            if (map == null) return;
            Undo.RecordObject(map, "Assign pearl uniform surface level");
            map.bakedLevel = asset;
            map.mapName = asset.levelName;
            EditorUtility.SetDirty(map);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            Selection.activeGameObject = map.gameObject;
        }

        private PreviewStats CalculateStats(int candidateCount, List<BallLayoutEntry> layout)
        {
            float minDistance = float.MaxValue;
            int checks = Mathf.Min(layout.Count, 1200);
            for (int i = 0; i < checks; i++)
                for (int j = i + 1; j < checks; j++)
                {
                    float distance = Vector3.Distance(layout[i].localPosition, layout[j].localPosition);
                    if (distance < minDistance) minDistance = distance;
                }

            return new PreviewStats
            {
                generated = true,
                candidateCount = candidateCount,
                pearlCount = layout.Count,
                minDistance = minDistance == float.MaxValue ? 0f : minDistance,
                warningText = minDistance < pearlSpacing * minDistanceScale * 0.95f ? "possible close pearls" : "No major warnings."
            };
        }

        private void ValidateInputs()
        {
            if (!outputPath.StartsWith("Assets/", StringComparison.Ordinal) || !outputPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Output Asset must be an Assets/.../*.asset path.");
            if (sourceMode == SourceMode.Mesh && sourceMesh == null) throw new InvalidOperationException("Source Mesh is required.");
            EnsurePaletteSize();
            GradientBakerPaletteUtility.Validate(gradientPalette, gradientSelection);
            GradientBakerPaletteUtility.SyncLegacyPalette(gradientPalette, gradientSelection, ref palette, ref paletteColorCount);
            for (int i = 0; i < paletteColorCount; i++)
                if (!ColorUtility.TryParseHtmlString(palette[i], out _)) throw new InvalidOperationException("Color " + (i + 1) + " is not a valid hex color.");
        }

        private Bounds GetSourceBounds()
        {
            if (sourceMode == SourceMode.Cylinder)
            {
                return new Bounds(Vector3.zero, new Vector3(cylinderRadius * 2f, cylinderHeight, cylinderRadius * 2f));
            }

            if (sourceMode == SourceMode.Mesh && sourceMesh != null)
            {
                return sourceMesh.bounds;
            }

            return new Bounds(Vector3.zero, size);
        }

        private void EnsurePaletteSize()
        {
            paletteColorCount = Mathf.Clamp(paletteColorCount, 1, 8);
            if (palette == null || palette.Length == 0) palette = new[] { "#45E8B8", "#4A2AC7", "#F4D44D" };
            if (palette.Length < paletteColorCount)
            {
                string[] defaults = { "#45E8B8", "#4A2AC7", "#F4D44D", "#F04491", "#24C76B", "#9B5CFF", "#FF8A2A", "#FFFFFF" };
                Array.Resize(ref palette, paletteColorCount);
                for (int i = 0; i < palette.Length; i++) if (string.IsNullOrWhiteSpace(palette[i])) palette[i] = defaults[i % defaults.Length];
            }
        }

        private string[] GetActivePalette()
        {
            if (gradientPalette != null) return GradientBakerPaletteUtility.GetMarkerColors(gradientPalette, gradientSelection);
            EnsurePaletteSize();
            return palette.Take(paletteColorCount).Select(BallColorUtilities.NormalizeHex).ToArray();
        }

        private static float RadicalInverse(int value, int numberBase)
        {
            float inverse = 1f / numberBase;
            float result = 0f;
            while (value > 0)
            {
                int digit = value % numberBase;
                result += digit * inverse;
                value /= numberBase;
                inverse /= numberBase;
            }

            return result;
        }

        private static Vector3 Round3(Vector3 value) => new Vector3(Round3(value.x), Round3(value.y), Round3(value.z));
        private static float Round3(float value) => Mathf.Round(value * 1000f) / 1000f;

        private struct Candidate
        {
            public readonly Vector3 position;
            public readonly Vector3 normal;
            public readonly int shell;
            public readonly int patch;
            public readonly int row;
            public readonly int column;

            public Candidate(Vector3 position, Vector3 normal, int shell, int patch, int row, int column)
            {
                this.position = position;
                this.normal = normal;
                this.shell = shell;
                this.patch = patch;
                this.row = row;
                this.column = column;
            }
        }

        private struct PreviewStats
        {
            public bool generated;
            public int candidateCount;
            public int pearlCount;
            public float minDistance;
            public string warningText;
        }
    }
}
