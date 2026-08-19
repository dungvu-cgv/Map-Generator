using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PearlGem.GradientDemo;

namespace PearlGem.MapBaker
{
    public sealed class VoxelSdfPearlLevelBakerWindow : EditorWindow
    {
        private enum FillMode { SurfaceBand, SolidFill }
        private enum ColorMode { HeightBands, DiagonalBands, ShellDepth, RandomRegions }

        private GameObject sourceModel;
        private string levelName = "Voxel SDF Level";
        private string outputPath = "Assets/Levels/VoxelSdfLevel.asset";
        private float targetHeight = 4.5f;
        private float pearlSpacing = 0.28f;
        private float surfaceBand = 0.16f;
        private int maxPearls = 5000;
        private FillMode fillMode = FillMode.SurfaceBand;
        private ColorMode colorMode = ColorMode.DiagonalBands;
        private int colorThickness = 1;
        private int randomRegionCount = 8, minimumPearlsPerRegion = 100, regionRandomSeed = 12345;
        private bool requireInsideForSurface = false;
        private string[] palette = { "#45E8B8", "#4A2AC7", "#F4D44D", "#F04491" };
        private int paletteColorCount = 3;
        private GradientPearlPalette gradientPalette;
        [SerializeField] private GradientPresetSelection gradientSelection = new GradientPresetSelection();
        private PreviewStats lastStats;

        [MenuItem("Tools/Pearl Gem/Map Baker Export/Voxel SDF Mesh Baker")]
        private static void Open()
        {
            var window = GetWindow<VoxelSdfPearlLevelBakerWindow>("Voxel SDF Baker");
            window.minSize = new Vector2(450f, 520f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Voxel/SDF Concave Mesh Baker", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Samples a stable 3D hex lattice, classifies points against the mesh, then keeps surface or solid pearls. " +
                "This is better for concave models than radial/ring bakers.",
                MessageType.Info);

            sourceModel = (GameObject)EditorGUILayout.ObjectField("Source Model", sourceModel, typeof(GameObject), false);
            levelName = EditorGUILayout.TextField("Level Name", levelName);
            outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
            targetHeight = Mathf.Max(0.1f, EditorGUILayout.FloatField("Target Height", targetHeight));
            pearlSpacing = Mathf.Max(0.03f, EditorGUILayout.FloatField("Pearl Spacing", pearlSpacing));
            fillMode = (FillMode)EditorGUILayout.EnumPopup("Fill Mode", fillMode);
            surfaceBand = Mathf.Max(0.01f, EditorGUILayout.FloatField("Surface Band", surfaceBand));
            requireInsideForSurface = EditorGUILayout.Toggle("Surface Requires Inside", requireInsideForSurface);
            colorMode = (ColorMode)EditorGUILayout.EnumPopup("Color Mode", colorMode);
            colorThickness = Mathf.Max(1, EditorGUILayout.IntField("Color Thickness", colorThickness));
            DrawRandomRegionSettings();
            maxPearls = EditorGUILayout.IntSlider("Max Pearls", maxPearls, 100, 30000);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
            gradientPalette = GradientBakerPaletteUtility.DrawPaletteField(gradientPalette, gradientSelection);

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(sourceModel == null))
            {
                if (GUILayout.Button("Bake Voxel SDF Asset", GUILayout.Height(42f)))
                {
                    Bake();
                }
            }

            if (lastStats.generated)
            {
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Last Result", EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Pearls", lastStats.pearlCount.ToString());
                EditorGUILayout.LabelField("Candidate Samples", lastStats.candidateCount.ToString());
                EditorGUILayout.LabelField("Min Distance", lastStats.minDistance.ToString("0.000"));
                EditorGUILayout.HelpBox(lastStats.warningText, string.IsNullOrEmpty(lastStats.warningText) ? MessageType.Info : MessageType.Warning);
            }
        }

        private void Bake()
        {
            try
            {
                ValidateInputs();
                string sourcePath = AssetDatabase.GetAssetPath(sourceModel);
                EnsureReadable(sourceModel);
                sourceModel = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
                List<Triangle> triangles = ReadTriangles(sourceModel, out Bounds bounds);
                List<BallLayoutEntry> layout = BuildLayout(triangles, bounds, out int candidateCount);
                ApplyRandomRegions(layout);
                GradientBakerPaletteUtility.ApplyPresetIndices(layout, gradientPalette, gradientSelection);
                BakedPearlLevel asset = SaveAsset(layout, bounds);
                AssignToOpenSceneMap(asset);
                lastStats = CalculateStats(layout, candidateCount);
                Debug.Log($"[Voxel SDF Baker] Baked {layout.Count} pearls to {outputPath}");
                EditorUtility.DisplayDialog("Voxel SDF baked", $"Created {layout.Count} pearls.\nSaved: {outputPath}", "OK");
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

        private List<BallLayoutEntry> BuildLayout(List<Triangle> sourceTriangles, Bounds sourceBounds, out int candidateCount)
        {
            float scale = targetHeight / Mathf.Max(0.0001f, sourceBounds.size.y);
            Vector3 center = sourceBounds.center;
            var triangles = sourceTriangles.Select(t => new Triangle(
                (t.a - center) * scale,
                (t.b - center) * scale,
                (t.c - center) * scale)).ToList();

            Bounds bounds = BuildBounds(triangles);
            bounds.Expand(pearlSpacing * 2f);
            float rowHeight = pearlSpacing * Mathf.Sqrt(3f) * 0.5f;
            float layerDepth = pearlSpacing * Mathf.Sqrt(2f / 3f);
            string[] activePalette = GetActivePalette();
            var kept = new List<LatticePoint>();
            candidateCount = 0;

            int layer = 0;
            for (float z = bounds.min.z; z <= bounds.max.z; z += layerDepth, layer++)
            {
                int row = 0;
                for (float y = bounds.min.y; y <= bounds.max.y; y += rowHeight, row++)
                {
                    float xOffset = ((row + layer) % 2) * pearlSpacing * 0.5f;
                    float zOffset = (layer % 2) * pearlSpacing * 0.5f;
                    for (float x = bounds.min.x + xOffset; x <= bounds.max.x; x += pearlSpacing)
                    {
                        var point = new Vector3(x, y, z + zOffset);
                        candidateCount++;
                        float distance = DistanceToMesh(point, triangles);
                        bool inside = IsInsideMesh(point, triangles, bounds.size.magnitude + pearlSpacing);
                        bool keep = fillMode == FillMode.SolidFill
                            ? inside
                            : distance <= surfaceBand && (!requireInsideForSurface || inside);
                        if (!keep)
                        {
                            continue;
                        }

                        kept.Add(new LatticePoint(point, row, layer, distance, inside));
                        if (kept.Count >= maxPearls)
                        {
                            z = bounds.max.z + layerDepth;
                            y = bounds.max.y + rowHeight;
                            break;
                        }
                    }
                }
            }

            kept = kept
                .OrderBy(p => p.shell)
                .ThenBy(p => p.row)
                .ThenBy(p => p.position.x)
                .ToList();

            var result = new List<BallLayoutEntry>(kept.Count);
            for (int i = 0; i < kept.Count; i++)
            {
                LatticePoint point = kept[i];
                result.Add(new BallLayoutEntry
                {
                    localPosition = Round3(point.position),
                    hexColor = PickColor(activePalette, point),
                    shellIndex = Mathf.Max(0, Mathf.RoundToInt(point.distance / Mathf.Max(0.001f, surfaceBand))),
                    patchId = point.shell * 1000 + point.row
                });
            }

            if (result.Count == 0)
            {
                throw new InvalidOperationException("No pearls were generated. Try increasing Surface Band or using Solid Fill.");
            }

            return result;
        }

        private static float DistanceToMesh(Vector3 point, List<Triangle> triangles)
        {
            float best = float.MaxValue;
            for (int i = 0; i < triangles.Count; i++)
            {
                float distance = DistancePointTriangleSqr(point, triangles[i]);
                if (distance < best)
                {
                    best = distance;
                }
            }

            return Mathf.Sqrt(best);
        }

        private static bool IsInsideMesh(Vector3 point, List<Triangle> triangles, float rayLength)
        {
            var direction = new Vector3(1f, 0.137f, 0.071f).normalized;
            int hits = 0;
            for (int i = 0; i < triangles.Count; i++)
            {
                if (RayIntersectsTriangle(point, direction, triangles[i], rayLength))
                {
                    hits++;
                }
            }

            return hits % 2 == 1;
        }

        private static bool RayIntersectsTriangle(Vector3 origin, Vector3 direction, Triangle triangle, float maxDistance)
        {
            const float epsilon = 0.000001f;
            Vector3 edge1 = triangle.b - triangle.a;
            Vector3 edge2 = triangle.c - triangle.a;
            Vector3 h = Vector3.Cross(direction, edge2);
            float det = Vector3.Dot(edge1, h);
            if (det > -epsilon && det < epsilon) return false;
            float invDet = 1f / det;
            Vector3 s = origin - triangle.a;
            float u = invDet * Vector3.Dot(s, h);
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, edge1);
            float v = invDet * Vector3.Dot(direction, q);
            if (v < 0f || u + v > 1f) return false;
            float t = invDet * Vector3.Dot(edge2, q);
            return t > epsilon && t < maxDistance;
        }

        private static float DistancePointTriangleSqr(Vector3 point, Triangle triangle)
        {
            Vector3 ab = triangle.b - triangle.a;
            Vector3 ac = triangle.c - triangle.a;
            Vector3 ap = point - triangle.a;
            float d1 = Vector3.Dot(ab, ap);
            float d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return (point - triangle.a).sqrMagnitude;

            Vector3 bp = point - triangle.b;
            float d3 = Vector3.Dot(ab, bp);
            float d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return (point - triangle.b).sqrMagnitude;

            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f)
            {
                float v = d1 / (d1 - d3);
                return (point - (triangle.a + ab * v)).sqrMagnitude;
            }

            Vector3 cp = point - triangle.c;
            float d5 = Vector3.Dot(ab, cp);
            float d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return (point - triangle.c).sqrMagnitude;

            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f)
            {
                float w = d2 / (d2 - d6);
                return (point - (triangle.a + ac * w)).sqrMagnitude;
            }

            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            {
                float w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                return (point - (triangle.b + (triangle.c - triangle.b) * w)).sqrMagnitude;
            }

            Vector3 normal = Vector3.Cross(ab, ac).normalized;
            float distance = Vector3.Dot(point - triangle.a, normal);
            return distance * distance;
        }

        private static List<Triangle> ReadTriangles(GameObject model, out Bounds bounds)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            if (instance == null) instance = Instantiate(model);
            instance.hideFlags = HideFlags.HideAndDontSave;
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var result = new List<Triangle>();
            bounds = new Bounds(Vector3.zero, Vector3.zero);
            bool hasBounds = false;

            try
            {
                foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>(true))
                {
                    Mesh mesh = filter.sharedMesh;
                    if (mesh == null) continue;
                    Vector3[] vertices = mesh.vertices;
                    int[] indices = mesh.triangles;
                    Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                    for (int i = 0; i + 2 < indices.Length; i += 3)
                    {
                        Vector3 a = matrix.MultiplyPoint3x4(vertices[indices[i]]);
                        Vector3 b = matrix.MultiplyPoint3x4(vertices[indices[i + 1]]);
                        Vector3 c = matrix.MultiplyPoint3x4(vertices[indices[i + 2]]);
                        if (Vector3.Cross(b - a, c - a).sqrMagnitude < 0.00000001f) continue;
                        result.Add(new Triangle(a, b, c));
                        if (!hasBounds)
                        {
                            bounds = new Bounds(a, Vector3.zero);
                            hasBounds = true;
                        }

                        bounds.Encapsulate(a);
                        bounds.Encapsulate(b);
                        bounds.Encapsulate(c);
                    }
                }
            }
            finally
            {
                DestroyImmediate(instance);
            }

            if (result.Count == 0)
            {
                throw new InvalidOperationException("The model contains no readable mesh triangles.");
            }

            return result;
        }

        private static Bounds BuildBounds(List<Triangle> triangles)
        {
            var bounds = new Bounds(triangles[0].a, Vector3.zero);
            for (int i = 0; i < triangles.Count; i++)
            {
                bounds.Encapsulate(triangles[i].a);
                bounds.Encapsulate(triangles[i].b);
                bounds.Encapsulate(triangles[i].c);
            }

            return bounds;
        }

        private static void EnsureReadable(GameObject model)
        {
            string path = AssetDatabase.GetAssetPath(model);
            if (AssetImporter.GetAtPath(path) is ModelImporter importer && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
        }

        private BakedPearlLevel SaveAsset(List<BallLayoutEntry> layout, Bounds sourceBounds)
        {
            string directory = Path.GetDirectoryName(outputPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(directory) && !AssetDatabase.IsValidFolder(directory)) CreateFolders(directory);
            var asset = AssetDatabase.LoadAssetAtPath<BakedPearlLevel>(outputPath);
            if (asset == null)
            {
                asset = CreateInstance<BakedPearlLevel>();
                AssetDatabase.CreateAsset(asset, outputPath);
            }

            asset.levelName = string.IsNullOrWhiteSpace(levelName) ? "Voxel SDF Level" : levelName;
            asset.sourceBoundsSize = sourceBounds.size * (targetHeight / Mathf.Max(0.0001f, sourceBounds.size.y));
            asset.pearlSpacing = pearlSpacing;
            asset.layerCount = fillMode == FillMode.SolidFill ? Mathf.Max(1, Mathf.CeilToInt(asset.sourceBoundsSize.magnitude / pearlSpacing)) : 1;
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
                Debug.LogWarning("[Voxel SDF Baker] No MapDefinition exists in the active scene. The baked asset was still created.");
                return;
            }

            Undo.RecordObject(map, "Assign voxel sdf pearl level");
            map.bakedLevel = asset;
            map.mapName = asset.levelName;
            EditorUtility.SetDirty(map);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            Selection.activeGameObject = map.gameObject;
        }

        private string PickColor(string[] activePalette, LatticePoint point)
        {
            if (activePalette.Length == 0) return "#FFFFFF";
            if (colorMode == ColorMode.HeightBands) return activePalette[Mathf.Abs(point.row) / colorThickness % activePalette.Length];
            if (colorMode == ColorMode.ShellDepth) return activePalette[Mathf.RoundToInt(point.distance / Mathf.Max(0.001f, surfaceBand)) / colorThickness % activePalette.Length];
            return activePalette[Mathf.Abs(point.row - point.shell) / colorThickness % activePalette.Length];
        }

        private PreviewStats CalculateStats(List<BallLayoutEntry> layout, int candidateCount)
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
            return new PreviewStats
            {
                generated = true,
                pearlCount = layout.Count,
                candidateCount = candidateCount,
                minDistance = minDistance == float.MaxValue ? 0f : minDistance,
                warningText = warning
            };
        }

        private void ValidateInputs()
        {
            if (sourceModel == null) throw new InvalidOperationException("Choose a Source Model.");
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

        private readonly struct Triangle
        {
            public readonly Vector3 a;
            public readonly Vector3 b;
            public readonly Vector3 c;

            public Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                this.a = a;
                this.b = b;
                this.c = c;
            }
        }

        private readonly struct LatticePoint
        {
            public readonly Vector3 position;
            public readonly int row;
            public readonly int shell;
            public readonly float distance;
            public readonly bool inside;

            public LatticePoint(Vector3 position, int row, int shell, float distance, bool inside)
            {
                this.position = position;
                this.row = row;
                this.shell = shell;
                this.distance = distance;
                this.inside = inside;
            }
        }

        private struct PreviewStats
        {
            public bool generated;
            public int pearlCount;
            public int candidateCount;
            public float minDistance;
            public string warningText;
        }
    }
}
