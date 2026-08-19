using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PearlGem.GradientDemo;

namespace PearlGem.MapBaker
{
public sealed class MeshPearlLevelBakerWindow : EditorWindow
{
    [Serializable]
    private struct SurfaceTriangle
    {
        public Vector3 a;
        public Vector3 b;
        public Vector3 c;
        public Vector3 normal;
        public Color color;
        public float cumulativeArea;
    }

    private GameObject sourceModel;
    private string levelName = "Level 01 - Egg";
    private string outputPath = "Assets/Levels/Level_001_Egg.asset";
    private string levelConfigPath =
        "Assets/Resources/Json/Gameplay/level-001-egg.json";
    private float targetHeight = 4.5f;
    private float pearlSpacing = 0.285f;
    private int layerCount = 3;
    private float layerSpacing = 0.27f;
    private int patchCount = 11;
    private int minimumPearlsPerRegion = 100;
    private int regionRandomSeed = 12345;
    private int paletteColorCount = 3;
    private bool fallbackToModelColors;
    private string[] palette = { "#45A9E8", "#F04491", "#F4D44D", "#F23B47", "#24C76B", "#9B5CFF" };
    private GradientPearlPalette gradientPalette;
    [SerializeField] private GradientPresetSelection gradientSelection = new GradientPresetSelection();

    [MenuItem("Tools/Pearl Gem/Map Baker Export/Mesh Level Baker")]
    private static void Open()
    {
        var window = GetWindow<MeshPearlLevelBakerWindow>("Pearl Level Baker");
        window.minSize = new Vector2(430f, 430f);
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("Mesh → Baked Pearl Level", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Model is only read in the Unity Editor. The generated asset stores pearl positions, " +
            "so the phone does not sample the mesh at runtime.",
            MessageType.Info);

        sourceModel = (GameObject)EditorGUILayout.ObjectField(
            "Source Model", sourceModel, typeof(GameObject), false);
        levelName = EditorGUILayout.TextField("Level Name", levelName);
        outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
        levelConfigPath = EditorGUILayout.TextField("Level Config JSON", levelConfigPath);
        targetHeight = EditorGUILayout.FloatField("Target Height", targetHeight);
        pearlSpacing = EditorGUILayout.FloatField("Pearl Spacing", pearlSpacing);
        layerCount = EditorGUILayout.IntSlider("Layers", layerCount, 1, 6);
        layerSpacing = EditorGUILayout.FloatField("Layer Spacing", layerSpacing);
        patchCount = EditorGUILayout.IntSlider("Patch Count", patchCount, 3, 24);
        minimumPearlsPerRegion = Mathf.Max(100, EditorGUILayout.IntField("Minimum Pearls Per Region", minimumPearlsPerRegion));
        regionRandomSeed = EditorGUILayout.IntField("Region Random Seed", regionRandomSeed);
        EditorGUILayout.HelpBox(
            "Auto-generated color regions are limited and merged so each region contains at least this many pearls whenever the layer itself is large enough.",
            MessageType.None);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
        gradientPalette = GradientBakerPaletteUtility.DrawPaletteField(gradientPalette, gradientSelection);
        fallbackToModelColors = EditorGUILayout.Toggle("Fallback To Model Colors", fallbackToModelColors);
        if (GUILayout.Button("Load Palette From Level Config JSON"))
        {
            ApplyPaletteFromLevelConfig();
        }

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(sourceModel == null))
        {
            if (GUILayout.Button("Bake And Assign To Open Scene", GUILayout.Height(42f)))
            {
                BakeAndAssign();
            }
        }
    }

    private void BakeAndAssign()
    {
        try
        {
            ValidateInputs();
            string sourcePath = AssetDatabase.GetAssetPath(sourceModel);
            EnsureReadable(sourceModel);
            sourceModel = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (sourceModel == null)
                throw new InvalidOperationException("Unity could not reload the model after import.");
            List<SurfaceTriangle> triangles = ReadTriangles(sourceModel, out Bounds bounds);
            List<BallLayoutEntry> layout = GenerateLayout(triangles, bounds);
            GradientBakerPaletteUtility.ApplyPresetIndices(layout, gradientPalette, gradientSelection);
            BakedPearlLevel asset = SaveAsset(layout, bounds);
            AssignToOpenSceneMap(asset, levelConfigPath);
            Debug.Log($"[Pearl Baker] Baked {layout.Count} pearls to {outputPath}");
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog(
                    "Pearl level baked",
                    $"Created {layout.Count} pearls.\nSaved: {outputPath}\n" +
                    "Assigned to a MapDefinition in the open scene when one exists.",
                    "OK");
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            if (!Application.isBatchMode)
            {
                EditorUtility.DisplayDialog("Bake failed", exception.Message, "OK");
            }
            else
            {
                throw;
            }
        }
    }

    private void ValidateInputs()
    {
        if (sourceModel == null) throw new InvalidOperationException("Choose a Source Model.");
        if (targetHeight <= 0f) throw new InvalidOperationException("Target Height must be positive.");
        if (pearlSpacing <= 0.02f) throw new InvalidOperationException("Pearl Spacing is too small.");
        if (layerSpacing <= 0f) throw new InvalidOperationException("Layer Spacing must be positive.");
        EnsurePaletteSize();
        GradientBakerPaletteUtility.Validate(gradientPalette, gradientSelection);
        GradientBakerPaletteUtility.SyncLegacyPalette(gradientPalette, gradientSelection, ref palette, ref paletteColorCount);
        for (int i = 0; i < paletteColorCount; i++)
        {
            if (!ColorUtility.TryParseHtmlString(palette[i], out _))
            {
                throw new InvalidOperationException("Palette Color " + (i + 1) + " is not a valid hex color.");
            }
        }
        if (!outputPath.StartsWith("Assets/", StringComparison.Ordinal) ||
            !outputPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Output Asset must be an Assets/.../*.asset path.");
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

    private static List<SurfaceTriangle> ReadTriangles(GameObject model, out Bounds bounds)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
        if (instance == null) instance = Instantiate(model);
        instance.hideFlags = HideFlags.HideAndDontSave;
        instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        var result = new List<SurfaceTriangle>();
        bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool hasBounds = false;
        float cumulativeArea = 0f;

        try
        {
            foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;
                Vector3[] vertices = mesh.vertices;
                Vector2[] uvs = mesh.uv;
                Color[] vertexColors = mesh.colors;
                Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                var renderer = filter.GetComponent<Renderer>();
                Material[] materials = renderer != null ? renderer.sharedMaterials : Array.Empty<Material>();

                int subMeshCount = Mathf.Max(1, mesh.subMeshCount);
                for (int subMesh = 0; subMesh < subMeshCount; subMesh++)
                {
                    int[] indices = mesh.GetTriangles(subMesh);
                    Material material = subMesh < materials.Length ? materials[subMesh] : null;
                    for (int i = 0; i + 2 < indices.Length; i += 3)
                    {
                        int indexA = indices[i];
                        int indexB = indices[i + 1];
                        int indexC = indices[i + 2];
                        Vector3 a = matrix.MultiplyPoint3x4(vertices[indexA]);
                        Vector3 b = matrix.MultiplyPoint3x4(vertices[indexB]);
                        Vector3 c = matrix.MultiplyPoint3x4(vertices[indexC]);
                        Vector3 cross = Vector3.Cross(b - a, c - a);
                        float area = cross.magnitude * 0.5f;
                        if (area < 0.000001f) continue;
                        cumulativeArea += area;
                        result.Add(new SurfaceTriangle
                        {
                            a = a, b = b, c = c,
                            normal = cross.normalized,
                            color = SampleModelColor(material, uvs, vertexColors, indexA, indexB, indexC),
                            cumulativeArea = cumulativeArea
                        });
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
        }
        finally
        {
            DestroyImmediate(instance);
        }

        if (result.Count == 0 || bounds.size.y <= 0.0001f)
            throw new InvalidOperationException("The model contains no readable mesh triangles.");
        return result;
    }

    private static Color SampleModelColor(
        Material material,
        Vector2[] uvs,
        Color[] vertexColors,
        int indexA,
        int indexB,
        int indexC)
    {
        Color baseColor = Color.white;
        if (material != null)
        {
            if (material.HasProperty("_BaseColor"))
            {
                baseColor = material.GetColor("_BaseColor");
            }
            else if (material.HasProperty("_Color"))
            {
                baseColor = material.color;
            }

            Texture mainTexture = material.mainTexture;
            if (mainTexture is Texture2D texture &&
                uvs != null &&
                uvs.Length > indexA &&
                uvs.Length > indexB &&
                uvs.Length > indexC)
            {
                Vector2 uv = (uvs[indexA] + uvs[indexB] + uvs[indexC]) / 3f;
                try
                {
                    Color textureColor = texture.GetPixelBilinear(
                        Mathf.Repeat(uv.x, 1f),
                        Mathf.Repeat(uv.y, 1f));
                    baseColor *= textureColor;
                }
                catch (UnityException)
                {
                    // Non-readable textures still keep the material color path useful.
                }
            }
        }

        if (vertexColors != null &&
            vertexColors.Length > indexA &&
            vertexColors.Length > indexB &&
            vertexColors.Length > indexC)
        {
            baseColor *= (vertexColors[indexA] + vertexColors[indexB] + vertexColors[indexC]) / 3f;
        }

        baseColor.a = 1f;
        return baseColor;
    }

    private List<BallLayoutEntry> GenerateLayout(
        List<SurfaceTriangle> sourceTriangles, Bounds sourceBounds)
    {
        float scale = targetHeight / sourceBounds.size.y;
        Vector3 sourceCenter = sourceBounds.center;
        var triangles = new List<SurfaceTriangle>(sourceTriangles.Count);
        float totalArea = 0f;
        foreach (SurfaceTriangle source in sourceTriangles)
        {
            Vector3 a = (source.a - sourceCenter) * scale;
            Vector3 b = (source.b - sourceCenter) * scale;
            Vector3 c = (source.c - sourceCenter) * scale;
            float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            Vector3 triangleCenter = (a + b + c) / 3f;
            // Imported 3DS files frequently contain reversed triangle winding.
            // All normals must point away from the shape centre, otherwise an
            // "inner" layer is pushed outside and creates visible spikes.
            if (Vector3.Dot(normal, triangleCenter) < 0f)
            {
                normal = -normal;
            }
            totalArea += area;
            triangles.Add(new SurfaceTriangle
            {
                a = a, b = b, c = c,
                normal = normal,
                color = source.color,
                cumulativeArea = totalArea
            });
        }

        return GenerateRingPackedLayout(triangles, sourceBounds.size * scale);
    }

    private List<BallLayoutEntry> GenerateRingPackedLayout(
        List<SurfaceTriangle> triangles, Vector3 normalizedBoundsSize)
    {
        const int profileResolution = 640;
        float minY = -normalizedBoundsSize.y * 0.5f;
        float maxY = normalizedBoundsSize.y * 0.5f;
        float profileStep = (maxY - minY) / (profileResolution - 1);
        var radii = new float[profileResolution];

        for (int sample = 0; sample < profileResolution; sample++)
        {
            float y = minY + sample * profileStep;
            radii[sample] = RadiusAtHeight(triangles, y);
        }

        SmoothProfile(radii, 4);
        float packingDistance = pearlSpacing * 0.94f;
        var ringSamples = new List<int> { 0 };
        float travelled = 0f;
        for (int sample = 1; sample < profileResolution; sample++)
        {
            float dr = radii[sample] - radii[sample - 1];
            travelled += Mathf.Sqrt(profileStep * profileStep + dr * dr);
            if (travelled >= packingDistance)
            {
                ringSamples.Add(sample);
                travelled = 0f;
            }
        }
        if (ringSamples[ringSamples.Count - 1] != profileResolution - 1)
            ringSamples.Add(profileResolution - 1);

        var result = new List<BallLayoutEntry>();
        for (int layer = 0; layer < layerCount; layer++)
        {
            var layerPoints = new List<Vector3>();
            var layerNormals = new List<Vector3>();

            for (int ring = 0; ring < ringSamples.Count; ring++)
            {
                int sample = ringSamples[ring];
                float y = minY + sample * profileStep;
                float radius = radii[sample];
                float previousRadius = radii[Mathf.Max(0, sample - 1)];
                float nextRadius = radii[Mathf.Min(profileResolution - 1, sample + 1)];
                float slope = (nextRadius - previousRadius) /
                              Mathf.Max(profileStep, (Mathf.Min(profileResolution - 1, sample + 1) -
                                                     Mathf.Max(0, sample - 1)) * profileStep);

                // For r = f(y), the outward profile normal is (1, -dr/dy).
                Vector2 profileNormal = new Vector2(1f, -slope).normalized;
                float innerRadius = Mathf.Max(0f, radius - profileNormal.x * layerSpacing * layer);
                float innerY = y - profileNormal.y * layerSpacing * layer;
                float circumference = 2f * Mathf.PI * innerRadius;
                int pearlCount = innerRadius < packingDistance * 0.38f
                    ? 1
                    : Mathf.Max(3, Mathf.CeilToInt(circumference / packingDistance));

                // Alternating half steps create hex-like packing. A small
                // per-layer phase prevents radial columns between shells.
                float phase = (ring % 2) * (Mathf.PI / pearlCount) +
                              layer * 0.6180339f * (2f * Mathf.PI / pearlCount);
                for (int pearl = 0; pearl < pearlCount; pearl++)
                {
                    float angle = phase + pearl * (2f * Mathf.PI / pearlCount);
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    layerPoints.Add(new Vector3(cos * innerRadius, innerY, sin * innerRadius));
                    layerNormals.Add(new Vector3(
                        cos * profileNormal.x,
                        profileNormal.y,
                        sin * profileNormal.x).normalized);
                }
            }

            AppendPackedLayer(result, layerPoints, layer, triangles);
        }

        if (result.Count == 0)
            throw new InvalidOperationException("Ring packing produced no pearls.");
        return result;
    }

    private void AppendPackedLayer(
        List<BallLayoutEntry> result, List<Vector3> points, int layer, List<SurfaceTriangle> triangles)
    {
        int actualPatchCount = GetAllowedPatchCount(points.Count);
        int[] seeds = ChoosePatchSeeds(points, actualPatchCount, regionRandomSeed + layer * 7919);
        int[] pointPatches = AssignPatches(points, seeds);
        pointPatches = MergeSmallPatches(points, pointPatches, minimumPearlsPerRegion, out actualPatchCount);
        int[] patchColors = ColorPatchNeighbours(points, pointPatches, actualPatchCount, paletteColorCount);
        string[] activePalette = GetActivePalette();

        for (int i = 0; i < points.Count; i++)
        {
            int patch = pointPatches[i];
            string hexColor = fallbackToModelColors
                ? ClosestPaletteHex(ClosestModelColor(points[i], triangles), activePalette)
                : activePalette[patchColors[patch] % activePalette.Length];
            result.Add(new BallLayoutEntry
            {
                localPosition = points[i],
                hexColor = BallColorUtilities.NormalizeHex(hexColor),
                shellIndex = layer,
                patchId = layer * 1000 + patch
            });
        }
    }

    private int GetAllowedPatchCount(int pearlCount)
    {
        if (pearlCount <= 0) return 0;
        int maximumFullRegions = Mathf.Max(1, pearlCount / Mathf.Max(1, minimumPearlsPerRegion));
        return Mathf.Clamp(patchCount, 1, Mathf.Min(pearlCount, maximumFullRegions));
    }

    private static int[] MergeSmallPatches(
        List<Vector3> points, int[] patches, int minimumSize, out int finalPatchCount)
    {
        minimumSize = Mathf.Max(1, minimumSize);
        int patchCount = patches.Length == 0 ? 0 : patches.Max() + 1;
        if (patchCount <= 1)
        {
            finalPatchCount = patchCount;
            return patches;
        }

        while (patchCount > 1)
        {
            int[] amounts = new int[patchCount];
            var centers = new Vector3[patchCount];
            for (int i = 0; i < points.Count; i++)
            {
                amounts[patches[i]]++;
                centers[patches[i]] += points[i];
            }

            for (int patch = 0; patch < patchCount; patch++)
                if (amounts[patch] > 0) centers[patch] /= amounts[patch];

            int smallPatch = -1;
            for (int patch = 0; patch < patchCount; patch++)
            {
                if (amounts[patch] >= minimumSize) continue;
                if (smallPatch < 0 || amounts[patch] < amounts[smallPatch]) smallPatch = patch;
            }

            if (smallPatch < 0) break;

            int nearestPatch = Enumerable.Range(0, patchCount)
                .Where(patch => patch != smallPatch && amounts[patch] > 0)
                .OrderBy(patch => (centers[smallPatch] - centers[patch]).sqrMagnitude)
                .First();
            for (int i = 0; i < patches.Length; i++)
            {
                if (patches[i] == smallPatch) patches[i] = nearestPatch;
                else if (patches[i] > smallPatch) patches[i]--;
            }
            patchCount--;
        }

        finalPatchCount = patchCount;
        return patches;
    }

    private static float RadiusAtHeight(List<SurfaceTriangle> triangles, float y)
    {
        float radius = 0f;
        foreach (SurfaceTriangle triangle in triangles)
        {
            float triangleMin = Mathf.Min(triangle.a.y, Mathf.Min(triangle.b.y, triangle.c.y));
            float triangleMax = Mathf.Max(triangle.a.y, Mathf.Max(triangle.b.y, triangle.c.y));
            if (y < triangleMin || y > triangleMax) continue;
            radius = Mathf.Max(radius, EdgeRadiusAtHeight(triangle.a, triangle.b, y));
            radius = Mathf.Max(radius, EdgeRadiusAtHeight(triangle.b, triangle.c, y));
            radius = Mathf.Max(radius, EdgeRadiusAtHeight(triangle.c, triangle.a, y));
        }
        return radius;
    }

    private static float EdgeRadiusAtHeight(Vector3 a, Vector3 b, float y)
    {
        float height = b.y - a.y;
        if (Mathf.Abs(height) < 0.000001f)
        {
            if (Mathf.Abs(y - a.y) > 0.0001f) return 0f;
            return Mathf.Max(new Vector2(a.x, a.z).magnitude, new Vector2(b.x, b.z).magnitude);
        }
        float t = (y - a.y) / height;
        if (t < 0f || t > 1f) return 0f;
        Vector3 point = Vector3.LerpUnclamped(a, b, t);
        return new Vector2(point.x, point.z).magnitude;
    }

    private static void SmoothProfile(float[] values, int passes)
    {
        var buffer = new float[values.Length];
        for (int pass = 0; pass < passes; pass++)
        {
            buffer[0] = values[0];
            buffer[values.Length - 1] = values[values.Length - 1];
            for (int i = 1; i < values.Length - 1; i++)
                buffer[i] = (values[i - 1] + values[i] * 2f + values[i + 1]) * 0.25f;
            Array.Copy(buffer, values, values.Length);
        }
    }

    private static int[] ChoosePatchSeeds(List<Vector3> points, int count, int randomSeed)
    {
        var seeds = new int[count];
        seeds[0] = new System.Random(randomSeed).Next(points.Count);
        for (int seed = 1; seed < count; seed++)
        {
            float bestDistance = -1f;
            int bestIndex = 0;
            for (int point = 0; point < points.Count; point++)
            {
                float nearest = float.MaxValue;
                for (int existing = 0; existing < seed; existing++)
                    nearest = Mathf.Min(nearest,
                        (points[point] - points[seeds[existing]]).sqrMagnitude);
                if (nearest > bestDistance)
                {
                    bestDistance = nearest;
                    bestIndex = point;
                }
            }
            seeds[seed] = bestIndex;
        }
        return seeds;
    }

    private static int[] AssignPatches(List<Vector3> points, int[] seeds)
    {
        var patches = new int[points.Count];
        for (int point = 0; point < points.Count; point++)
        {
            float nearest = float.MaxValue;
            for (int seed = 0; seed < seeds.Length; seed++)
            {
                float distance = (points[point] - points[seeds[seed]]).sqrMagnitude;
                if (distance < nearest)
                {
                    nearest = distance;
                    patches[point] = seed;
                }
            }
        }
        return patches;
    }

    private static int[] ColorPatchNeighbours(
        List<Vector3> points, int[] patches, int count, int colorCount)
    {
        int effectiveColorCount = Mathf.Clamp(colorCount, 1, Mathf.Max(1, count));
        var centers = new Vector3[count];
        var amounts = new int[count];
        for (int i = 0; i < points.Count; i++)
        {
            centers[patches[i]] += points[i];
            amounts[patches[i]]++;
        }
        for (int i = 0; i < count; i++) centers[i] /= Mathf.Max(1, amounts[i]);

        var colors = new int[count];
        var usage = new int[effectiveColorCount];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = -1;
        }

        for (int patch = 0; patch < count; patch++)
        {
            var nearest = Enumerable.Range(0, count)
                .Where(other => other != patch)
                .OrderBy(other => (centers[patch] - centers[other]).sqrMagnitude)
                .Take(3);
            var blocked = new HashSet<int>(nearest
                .Where(n => colors[n] >= 0)
                .Select(n => colors[n]));

            int color = patch < effectiveColorCount
                ? patch
                : Enumerable.Range(0, effectiveColorCount)
                    .OrderBy(c => blocked.Contains(c) ? 1 : 0)
                    .ThenBy(c => usage[c])
                    .ThenBy(c => (c - patch % effectiveColorCount + effectiveColorCount) %
                                 effectiveColorCount)
                    .First();
            colors[patch] = color;
            usage[color]++;
        }
        return colors;
    }

    private void EnsurePaletteSize()
    {
        if (palette == null || palette.Length == 0)
        {
            palette = new[] { "#45A9E8", "#F04491", "#F4D44D" };
        }

        paletteColorCount = Mathf.Clamp(paletteColorCount, 1, 8);
        if (palette.Length < paletteColorCount)
        {
            string[] defaults =
            {
                "#45A9E8", "#F04491", "#F4D44D", "#F23B47",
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
        for (int i = 0; i < palette.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(palette[i]))
            {
                palette[i] = "#FFFFFF";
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

    private void ApplyPaletteFromLevelConfig()
    {
        if (string.IsNullOrWhiteSpace(levelConfigPath) || !File.Exists(levelConfigPath))
        {
            return;
        }

        string json = File.ReadAllText(levelConfigPath);
        if (string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        var config = JsonUtility.FromJson<LevelConfigJson>(json);
        if (config?.shotSequenceHex == null || config.shotSequenceHex.Length == 0)
        {
            return;
        }

        string[] validColors = config.shotSequenceHex
            .Where(hex => !string.IsNullOrWhiteSpace(hex))
            .Select(BallColorUtilities.NormalizeHex)
            .Where(hex => ColorUtility.TryParseHtmlString(hex, out _))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToArray();
        if (validColors.Length == 0)
        {
            return;
        }

        paletteColorCount = validColors.Length;
        palette = validColors;
        EnsurePaletteSize();
    }

    private static Color ClosestModelColor(Vector3 point, List<SurfaceTriangle> triangles)
    {
        if (triangles == null || triangles.Count == 0)
        {
            return Color.white;
        }

        SurfaceTriangle closest = triangles[0];
        float closestDistance = DistanceToTriangleCenterSqr(point, closest);
        for (int i = 1; i < triangles.Count; i++)
        {
            float distance = DistanceToTriangleCenterSqr(point, triangles[i]);
            if (distance < closestDistance)
            {
                closest = triangles[i];
                closestDistance = distance;
            }
        }

        return closest.color;
    }

    private static float DistanceToTriangleCenterSqr(Vector3 point, SurfaceTriangle triangle)
    {
        Vector3 center = (triangle.a + triangle.b + triangle.c) / 3f;
        return (point - center).sqrMagnitude;
    }

    private static string ClosestPaletteHex(Color sourceColor, string[] activePalette)
    {
        if (activePalette == null || activePalette.Length == 0)
        {
            return "#FFFFFF";
        }

        string closestHex = activePalette[0];
        float closestDistance = ColorDistanceSqr(sourceColor, BallColorUtilities.FromHex(closestHex));
        for (int i = 1; i < activePalette.Length; i++)
        {
            Color paletteColor = BallColorUtilities.FromHex(activePalette[i]);
            float distance = ColorDistanceSqr(sourceColor, paletteColor);
            if (distance < closestDistance)
            {
                closestHex = activePalette[i];
                closestDistance = distance;
            }
        }

        return closestHex;
    }

    private static float ColorDistanceSqr(Color left, Color right)
    {
        float dr = left.r - right.r;
        float dg = left.g - right.g;
        float db = left.b - right.b;
        return dr * dr + dg * dg + db * db;
    }

    private BakedPearlLevel SaveAsset(List<BallLayoutEntry> layout, Bounds sourceBounds)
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
        asset.levelName = levelName;
        asset.sourceBoundsSize = sourceBounds.size;
        asset.pearlSpacing = pearlSpacing;
        asset.layerCount = layerCount;
        asset.pearls = layout;
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        return asset;
    }

    private static void CreateFolders(string path)
    {
        string current = "Assets";
        foreach (string part in path.Split('/').Skip(1))
        {
            string next = current + "/" + part;
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, part);
            current = next;
        }
    }

    private static void AssignToOpenSceneMap(BakedPearlLevel asset, string configPath)
    {
        MapDefinition map = FindObjectOfType<MapDefinition>();
        if (map == null)
        {
            Debug.LogWarning("[Pearl Baker] No MapDefinition exists in the active scene. The baked asset was still created.");
            return;
        }
        Undo.RecordObject(map, "Assign baked pearl level");
        map.bakedLevel = asset;
        map.levelConfigJson = AssetDatabase.LoadAssetAtPath<TextAsset>(configPath);
        if (map.levelConfigJson == null)
        {
            Debug.LogWarning("[Pearl Baker] No level config JSON found at " + configPath);
        }
        map.mapName = asset.levelName;
        EditorUtility.SetDirty(map);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        Selection.activeGameObject = map.gameObject;
    }
}

}
