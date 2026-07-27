using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class BallMapMaterialColorGeneratorWindow : EditorWindow
{
    private GameObject sourceObject;
    private string mapName = "sample-map-material";
    private int layerCount = 3;
    private float meshScale = 1f;
    private float ballDiameter = 0.18f;
    private float layerSpacing = 0.18f;
    private int sampleCount = 100000;
    private bool unlimitedBalls = true;
    private string desiredBallCountText = "4444";
    private int maxBalls = 400;
    private string outputDirectory = "Assets/GeneratedMaps";

    [MenuItem("Tools/Ball Map Generator Material Color")]
    public static void ShowWindow()
    {
        GetWindow<BallMapMaterialColorGeneratorWindow>("Ball Map Material Color");
    }

    private void OnGUI()
    {
        GUILayout.Label("Generate ball map JSON from a mesh object and its materials", EditorStyles.boldLabel);
        EditorGUILayout.Space();

        sourceObject = (GameObject)EditorGUILayout.ObjectField("3D Object", sourceObject, typeof(GameObject), true);
        mapName = EditorGUILayout.TextField("Map Name", mapName);
        layerCount = EditorGUILayout.IntSlider("Layer Count", layerCount, 1, 6);
        meshScale = EditorGUILayout.FloatField("Model Scale", meshScale);
        meshScale = Mathf.Max(0.0001f, meshScale);
        ballDiameter = EditorGUILayout.Slider("Ball Diameter", ballDiameter, 0.05f, 0.4f);
        layerSpacing = EditorGUILayout.Slider("Layer Spacing", layerSpacing, ballDiameter, 0.4f);
        sampleCount = EditorGUILayout.IntSlider("Sample Count", sampleCount, 50, 100000);
        unlimitedBalls = EditorGUILayout.Toggle("Unlimited Balls", unlimitedBalls);
        if (unlimitedBalls)
        {
            desiredBallCountText = EditorGUILayout.TextField("Desired Ball Count", desiredBallCountText);
        }
        else
        {
            maxBalls = EditorGUILayout.IntSlider("Max Balls", maxBalls, 10, 100000);
        }
        outputDirectory = EditorGUILayout.TextField("Output Folder", outputDirectory);

        EditorGUILayout.HelpBox("Assign a GameObject with MeshFilter and Renderer. The tool scales the model first, then samples the scaled mesh. Model Scale changes the generated map size for different models; it does not change ball size.", MessageType.Info);

        if (GUILayout.Button("Generate Material Color JSON"))
        {
            GenerateMap();
        }
    }

    private void GenerateMap()
    {
        if (sourceObject == null)
        {
            EditorUtility.DisplayDialog("Invalid input", "Please assign a GameObject.", "OK");
            return;
        }

        var meshSources = GetMeshSources(sourceObject);
        if (meshSources.Count == 0)
        {
            EditorUtility.DisplayDialog("Invalid input", "The GameObject must have at least one MeshFilter with a mesh and a Renderer, either on itself or in its children.", "OK");
            return;
        }

        var mapData = BuildMapData(meshSources, out var candidateCount);
        if (mapData.balls.Count == 0)
        {
            EditorUtility.DisplayDialog("Generation failed", $"No valid ball positions were created from the selected object.\nMesh sources: {meshSources.Count}\nCandidates: {candidateCount}", "OK");
            return;
        }

        if (!Directory.Exists(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var safeName = SanitizeName(string.IsNullOrWhiteSpace(mapName) ? "sample-map-material" : mapName);
        var outputPath = Path.Combine(outputDirectory, safeName + ".json");
        File.WriteAllText(outputPath, JsonUtility.ToJson(mapData, true));
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Generation complete", $"Generated {mapData.balls.Count} balls.", "OK");
    }

    private BallMapData BuildMapData(List<MeshSource> meshSources, out int candidateCount)
    {
        var bounds = CalculateCombinedBounds(meshSources, meshScale);
        var targetBallCount = unlimitedBalls ? ParseBallCount(desiredBallCountText) : maxBalls;
        var candidates = new List<CandidatePoint>();
        for (int i = 0; i < meshSources.Count; i++)
        {
            candidates.AddRange(SampleMaterialGridPoints(meshSources[i], ballDiameter, meshScale));
        }

        if (candidates.Count == 0)
        {
            for (int i = 0; i < meshSources.Count; i++)
            {
                candidates.AddRange(SampleMaterialBarycentricPoints(meshSources[i], ballDiameter, meshScale));
            }
        }

        candidates = MergeNearbyPoints(candidates, ballDiameter * 0.25f)
            .OrderBy(p => (p.LocalPosition - bounds.center).sqrMagnitude)
            .Take(Mathf.Max(sampleCount, targetBallCount))
            .ToList();
        candidateCount = candidates.Count;

        var mapData = new BallMapData { mapName = string.IsNullOrWhiteSpace(mapName) ? "sample-map-material" : mapName };
        var placedPositions = new List<Vector3>();
        var minSpacingSquared = ballDiameter * ballDiameter * 0.81f;

        for (int layer = 0; layer < layerCount && mapData.balls.Count < targetBallCount; layer++)
        {
            for (int i = 0; i < candidates.Count && mapData.balls.Count < targetBallCount; i++)
            {
                var candidate = candidates[i];
                var inwardDirection = (bounds.center - candidate.LocalPosition).normalized;
                if (inwardDirection.sqrMagnitude < 0.0001f)
                {
                    inwardDirection = -candidate.Normal.normalized;
                }

                var localPosition = candidate.LocalPosition + inwardDirection * layer * layerSpacing;
                if (!IsPositionValid(localPosition, placedPositions, minSpacingSquared))
                {
                    continue;
                }

                placedPositions.Add(localPosition);
                mapData.balls.Add(new BallData
                {
                    x = localPosition.x,
                    y = localPosition.y,
                    z = localPosition.z,
                    hexColor = GetClosestPaletteColor(candidate.Color)
                });
            }
        }

        return mapData;
    }

    private static List<MeshSource> GetMeshSources(GameObject root)
    {
        var sources = new List<MeshSource>();
        var meshFilters = root.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < meshFilters.Length; i++)
        {
            var meshFilter = meshFilters[i];
            var renderer = meshFilter.GetComponent<Renderer>();
            if (meshFilter.sharedMesh == null || renderer == null)
            {
                continue;
            }

            sources.Add(new MeshSource(meshFilter.sharedMesh, renderer.sharedMaterials, meshFilter.transform.localToWorldMatrix, root.transform.worldToLocalMatrix));
        }

        return sources;
    }

    private static Bounds CalculateCombinedBounds(List<MeshSource> meshSources, float scale)
    {
        var hasBounds = false;
        var bounds = new Bounds(Vector3.zero, Vector3.zero);
        for (int i = 0; i < meshSources.Count; i++)
        {
            var mesh = meshSources[i].Mesh;
            var corners = GetBoundsCorners(mesh.bounds);
            for (int corner = 0; corner < corners.Length; corner++)
            {
                var localPoint = meshSources[i].RootWorldToLocal.MultiplyPoint3x4(meshSources[i].LocalToWorld.MultiplyPoint3x4(corners[corner])) * scale;
                if (!hasBounds)
                {
                    bounds = new Bounds(localPoint, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(localPoint);
                }
            }
        }

        return bounds;
    }

    private static Vector3[] GetBoundsCorners(Bounds bounds)
    {
        var min = bounds.min;
        var max = bounds.max;
        return new[]
        {
            new Vector3(min.x, min.y, min.z),
            new Vector3(max.x, min.y, min.z),
            new Vector3(min.x, max.y, min.z),
            new Vector3(max.x, max.y, min.z),
            new Vector3(min.x, min.y, max.z),
            new Vector3(max.x, min.y, max.z),
            new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, max.y, max.z)
        };
    }

    private static List<CandidatePoint> SampleMaterialGridPoints(MeshSource source, float spacing, float scale)
    {
        var points = new List<CandidatePoint>();
        var mesh = source.Mesh;
        var materials = source.Materials;
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var hasNormals = normals != null && normals.Length == vertices.Length;

        for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
        {
            var triangles = GetSubMeshTriangles(mesh, subMesh);
            var materialColor = GetMaterialColor(materials, subMesh);

            for (int i = 0; i < triangles.Length; i += 3)
            {
                var ia = triangles[i];
                var ib = triangles[i + 1];
                var ic = triangles[i + 2];
                var a = source.RootWorldToLocal.MultiplyPoint3x4(source.LocalToWorld.MultiplyPoint3x4(vertices[ia])) * scale;
                var b = source.RootWorldToLocal.MultiplyPoint3x4(source.LocalToWorld.MultiplyPoint3x4(vertices[ib])) * scale;
                var c = source.RootWorldToLocal.MultiplyPoint3x4(source.LocalToWorld.MultiplyPoint3x4(vertices[ic])) * scale;
                var edgeAB = b - a;
                var edgeAC = c - a;
                var normal = Vector3.Cross(edgeAB, edgeAC).normalized;
                if (hasNormals)
                {
                    var normalMatrix = source.RootWorldToLocal * source.LocalToWorld;
                    normal = (
                        normalMatrix.MultiplyVector(normals[ia]) +
                        normalMatrix.MultiplyVector(normals[ib]) +
                        normalMatrix.MultiplyVector(normals[ic])
                    ).normalized;
                }

                if (normal.sqrMagnitude < 0.0001f || edgeAB.sqrMagnitude < 0.0001f || edgeAC.sqrMagnitude < 0.0001f)
                {
                    continue;
                }

                var basisX = edgeAB.normalized;
                var basisY = Vector3.Cross(normal, basisX).normalized;
                if (basisY.sqrMagnitude < 0.0001f)
                {
                    continue;
                }

                var verts2D = new[]
                {
                    Vector2.zero,
                    new Vector2(Vector3.Dot(edgeAB, basisX), 0f),
                    new Vector2(Vector3.Dot(edgeAC, basisX), Vector3.Dot(edgeAC, basisY))
                };

                AddTriangleRows(points, a, b, c, normal, basisX, basisY, verts2D, spacing, materialColor);
            }
        }

        return MergeNearbyPoints(points, spacing * 0.25f);
    }

    private static List<CandidatePoint> SampleMaterialBarycentricPoints(MeshSource source, float spacing, float scale)
    {
        var points = new List<CandidatePoint>();
        var mesh = source.Mesh;
        var materials = source.Materials;
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var hasNormals = normals != null && normals.Length == vertices.Length;

        for (int subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
        {
            var triangles = GetSubMeshTriangles(mesh, subMesh);
            var materialColor = GetMaterialColor(materials, subMesh);

            for (int i = 0; i < triangles.Length; i += 3)
            {
                var ia = triangles[i];
                var ib = triangles[i + 1];
                var ic = triangles[i + 2];
                var a = source.RootWorldToLocal.MultiplyPoint3x4(source.LocalToWorld.MultiplyPoint3x4(vertices[ia])) * scale;
                var b = source.RootWorldToLocal.MultiplyPoint3x4(source.LocalToWorld.MultiplyPoint3x4(vertices[ib])) * scale;
                var c = source.RootWorldToLocal.MultiplyPoint3x4(source.LocalToWorld.MultiplyPoint3x4(vertices[ic])) * scale;
                var edgeAB = b - a;
                var edgeAC = c - a;
                var edgeBC = c - b;
                var normal = Vector3.Cross(edgeAB, edgeAC).normalized;
                if (hasNormals)
                {
                    var normalMatrix = source.RootWorldToLocal * source.LocalToWorld;
                    normal = (
                        normalMatrix.MultiplyVector(normals[ia]) +
                        normalMatrix.MultiplyVector(normals[ib]) +
                        normalMatrix.MultiplyVector(normals[ic])
                    ).normalized;
                }

                if (normal.sqrMagnitude < 0.0001f)
                {
                    continue;
                }

                var longestEdge = Mathf.Max(edgeAB.magnitude, edgeAC.magnitude, edgeBC.magnitude);
                var divisions = Mathf.Max(1, Mathf.CeilToInt(longestEdge / spacing));
                for (int u = 0; u <= divisions; u++)
                {
                    for (int v = 0; v <= divisions - u; v++)
                    {
                        var w = divisions - u - v;
                        var bary = new Vector3(u, v, w) / divisions;
                        var position = a * bary.x + b * bary.y + c * bary.z;
                        points.Add(new CandidatePoint(position, normal, materialColor));
                    }
                }
            }
        }

        return MergeNearbyPoints(points, spacing * 0.25f);
    }

    private static int[] GetSubMeshTriangles(Mesh mesh, int subMesh)
    {
        var triangles = mesh.GetTriangles(subMesh);
        if (triangles != null && triangles.Length >= 3)
        {
            return triangles;
        }

        return mesh.triangles ?? Array.Empty<int>();
    }

    private static void AddTriangleRows(List<CandidatePoint> points, Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector3 basisX, Vector3 basisY, Vector2[] verts2D, float spacing, Color color)
    {
        var minX = Mathf.Min(verts2D[0].x, verts2D[1].x, verts2D[2].x) - spacing;
        var maxX = Mathf.Max(verts2D[0].x, verts2D[1].x, verts2D[2].x) + spacing;
        var minY = Mathf.Min(verts2D[0].y, verts2D[1].y, verts2D[2].y) - spacing;
        var maxY = Mathf.Max(verts2D[0].y, verts2D[1].y, verts2D[2].y) + spacing;
        var rowHeight = spacing * Mathf.Sqrt(3f) * 0.5f;
        var row = 0;

        for (float y = minY; y <= maxY; y += rowHeight)
        {
            var offsetX = row % 2 == 1 ? spacing * 0.5f : 0f;
            for (float x = minX + offsetX; x <= maxX; x += spacing)
            {
                var p2 = new Vector2(x, y);
                if (!IsPointInTriangle(p2, verts2D[0], verts2D[1], verts2D[2]))
                {
                    continue;
                }

                points.Add(new CandidatePoint(a + basisX * x + basisY * y, normal, color));
            }

            row++;
        }
    }

    private static Color GetMaterialColor(Material[] materials, int subMesh)
    {
        if (materials == null || materials.Length == 0)
        {
            return Color.white;
        }

        var material = materials[Mathf.Clamp(subMesh, 0, materials.Length - 1)];
        if (material == null)
        {
            return Color.white;
        }

        if (material.HasProperty("_BaseColor"))
        {
            return material.GetColor("_BaseColor");
        }

        if (material.HasProperty("_Color"))
        {
            return material.GetColor("_Color");
        }

        return Color.white;
    }

    private static bool IsPositionValid(Vector3 candidate, List<Vector3> placedPositions, float minSpacingSquared)
    {
        for (int i = 0; i < placedPositions.Count; i++)
        {
            if ((candidate - placedPositions[i]).sqrMagnitude < minSpacingSquared)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsPointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        var v0 = c - a;
        var v1 = b - a;
        var v2 = p - a;
        var dot00 = Vector2.Dot(v0, v0);
        var dot01 = Vector2.Dot(v0, v1);
        var dot02 = Vector2.Dot(v0, v2);
        var dot11 = Vector2.Dot(v1, v1);
        var dot12 = Vector2.Dot(v1, v2);
        var denom = dot00 * dot11 - dot01 * dot01;
        if (Mathf.Abs(denom) < 0.000001f)
        {
            return false;
        }

        var invDenom = 1f / denom;
        var u = (dot11 * dot02 - dot01 * dot12) * invDenom;
        var v = (dot00 * dot12 - dot01 * dot02) * invDenom;
        return u >= -0.0001f && v >= -0.0001f && u + v <= 1.0001f;
    }

    private static List<CandidatePoint> MergeNearbyPoints(List<CandidatePoint> points, float epsilon)
    {
        var merged = new Dictionary<string, CandidatePoint>();
        var eps = Mathf.Max(1e-5f, epsilon);
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var key = Mathf.RoundToInt(p.LocalPosition.x / eps) + "_" + Mathf.RoundToInt(p.LocalPosition.y / eps) + "_" + Mathf.RoundToInt(p.LocalPosition.z / eps);
            if (!merged.ContainsKey(key))
            {
                merged[key] = p;
            }
        }

        return merged.Values.ToList();
    }

    private static string GetClosestPaletteColor(Color color)
    {
        var palette = BallMapColorPalette.Palette;
        var target = new Vector3(color.r, color.g, color.b);
        var bestHex = palette[0];
        var bestDistance = float.MaxValue;

        for (int i = 0; i < palette.Length; i++)
        {
            var candidateColor = BallMapColorPalette.ParseHexColor(palette[i]);
            var distance = (target - new Vector3(candidateColor.r, candidateColor.g, candidateColor.b)).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestHex = palette[i];
            }
        }

        return bestHex;
    }

    private static int ParseBallCount(string text)
    {
        return int.TryParse(text, out var parsed) ? Mathf.Max(1, parsed) : 120;
    }

    private static string SanitizeName(string input)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var result = string.Empty;
        for (int i = 0; i < input.Length; i++)
        {
            result += Array.IndexOf(invalidChars, input[i]) >= 0 ? '-' : input[i];
        }

        return string.IsNullOrWhiteSpace(result) ? "sample-map-material" : result.Trim().Replace(" ", "-");
    }

    private struct CandidatePoint
    {
        public CandidatePoint(Vector3 localPosition, Vector3 normal, Color color)
        {
            LocalPosition = localPosition;
            Normal = normal;
            Color = color;
        }

        public Vector3 LocalPosition { get; }
        public Vector3 Normal { get; }
        public Color Color { get; }
    }

    private struct MeshSource
    {
        public MeshSource(Mesh mesh, Material[] materials, Matrix4x4 localToWorld, Matrix4x4 rootWorldToLocal)
        {
            Mesh = mesh;
            Materials = materials;
            LocalToWorld = localToWorld;
            RootWorldToLocal = rootWorldToLocal;
        }

        public Mesh Mesh { get; }
        public Material[] Materials { get; }
        public Matrix4x4 LocalToWorld { get; }
        public Matrix4x4 RootWorldToLocal { get; }
    }

    [Serializable]
    private class BallMapData
    {
        public string mapName;
        public List<BallData> balls = new List<BallData>();
    }

    [Serializable]
    private class BallData
    {
        public float x;
        public float y;
        public float z;
        public string hexColor;
    }
}
