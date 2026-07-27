using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class BallMapSquareCompareWindow : EditorWindow
{
    private MeshFilter sourceModel;
    private string mapName = "sample-map-square";
    private int layerCount = 3;
    private float meshScale = 1f;
    private float ballDiameter = 0.18f;
    private float layerSpacing = 0.18f;
    private int sampleCount = 100000;
    private bool unlimitedBalls = true;
    private string desiredBallCountText = "4444";
    private int maxBalls = 400;
    private string outputDirectory = "Assets/GeneratedMaps";

    [MenuItem("Tools/Ball Map Generator Square Compare")]
    public static void ShowWindow()
    {
        GetWindow<BallMapSquareCompareWindow>("Ball Map Square Compare");
    }

    private void OnGUI()
    {
        GUILayout.Label("Generate compare map JSON from triangle + square surface grids", EditorStyles.boldLabel);
        EditorGUILayout.Space();

        sourceModel = (MeshFilter)EditorGUILayout.ObjectField("3D Model", sourceModel, typeof(MeshFilter), true);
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

        EditorGUILayout.HelpBox("Compare tool: scales the model first, then samples it using both equilateral triangle rows and square rows. Model Scale changes the generated map size for different models; it does not change ball size.", MessageType.Info);

        if (GUILayout.Button("Generate Square Compare JSON"))
        {
            GenerateMap();
        }
    }

    private void GenerateMap()
    {
        if (sourceModel == null || sourceModel.sharedMesh == null)
        {
            EditorUtility.DisplayDialog("Invalid input", "Please assign a MeshFilter that contains a valid mesh.", "OK");
            return;
        }

        var data = BuildMapData(sourceModel.sharedMesh);
        if (data.balls.Count == 0)
        {
            EditorUtility.DisplayDialog("Generation failed", "No valid ball positions were created from the selected model.", "OK");
            return;
        }

        if (!Directory.Exists(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var outputPath = Path.Combine(outputDirectory, SanitizeName(mapName) + ".json");
        File.WriteAllText(outputPath, JsonUtility.ToJson(data, true));
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Generation complete", $"Generated {data.balls.Count} balls.", "OK");
    }

    private BallMapData BuildMapData(Mesh mesh)
    {
        var bounds = ScaleBounds(mesh.bounds, meshScale);
        var targetBallCount = unlimitedBalls ? ParseBallCount(desiredBallCountText) : maxBalls;
        var candidates = SampleCombinedGridPoints(mesh, ballDiameter, meshScale)
            .OrderBy(p => (p.LocalPosition - bounds.center).sqrMagnitude)
            .Take(Mathf.Max(sampleCount, targetBallCount))
            .ToList();

        var data = new BallMapData { mapName = string.IsNullOrWhiteSpace(mapName) ? "sample-map-square" : mapName };
        var placed = new List<Vector3>();
        var minDistanceSquared = ballDiameter * ballDiameter * 0.81f;

        for (int layer = 0; layer < layerCount && data.balls.Count < targetBallCount; layer++)
        {
            for (int i = 0; i < candidates.Count && data.balls.Count < targetBallCount; i++)
            {
                var candidate = candidates[i];
                var inwardDirection = (bounds.center - candidate.LocalPosition).normalized;
                if (inwardDirection.sqrMagnitude < 0.0001f)
                {
                    inwardDirection = -candidate.Normal.normalized;
                }

                var position = candidate.LocalPosition + inwardDirection * layer * layerSpacing;
                if (!IsPositionValid(position, placed, minDistanceSquared))
                {
                    continue;
                }

                placed.Add(position);
                data.balls.Add(new BallData
                {
                    x = position.x,
                    y = position.y,
                    z = position.z,
                    hexColor = GetClosestPaletteColor(candidate.Color)
                });
            }
        }

        return data;
    }

    private static List<CandidatePoint> SampleCombinedGridPoints(Mesh mesh, float spacing, float scale)
    {
        var points = new List<CandidatePoint>();
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var colors = mesh.colors;
        var triangles = mesh.triangles;
        var hasNormals = normals != null && normals.Length == vertices.Length;
        var hasColors = colors != null && colors.Length == vertices.Length;

        for (int i = 0; i < triangles.Length; i += 3)
        {
            var ia = triangles[i];
            var ib = triangles[i + 1];
            var ic = triangles[i + 2];
            var a = vertices[ia] * scale;
            var b = vertices[ib] * scale;
            var c = vertices[ic] * scale;
            var edgeAB = b - a;
            var edgeAC = c - a;
            var normal = hasNormals ? (normals[ia] + normals[ib] + normals[ic]).normalized : Vector3.Cross(edgeAB, edgeAC).normalized;
            if (normal.sqrMagnitude < 0.0001f || edgeAB.sqrMagnitude < 0.0001f || edgeAC.sqrMagnitude < 0.0001f)
            {
                continue;
            }

            var basisX = edgeAB.normalized;
            var basisY = Vector3.Cross(normal, basisX).normalized;
            var verts2D = new[]
            {
                Vector2.zero,
                new Vector2(Vector3.Dot(edgeAB, basisX), 0f),
                new Vector2(Vector3.Dot(edgeAC, basisX), Vector3.Dot(edgeAC, basisY))
            };

            var scaledBounds = ScaleBounds(mesh.bounds, scale);
            AddGrid(points, scaledBounds, a, b, c, normal, basisX, basisY, verts2D, spacing, true, hasColors, colors, ia, ib, ic);
            AddGrid(points, scaledBounds, a, b, c, normal, basisX, basisY, verts2D, spacing, false, hasColors, colors, ia, ib, ic);
        }

        return MergeNearbyPoints(points, spacing * 0.25f);
    }

    private static void AddGrid(List<CandidatePoint> points, Bounds bounds, Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector3 basisX, Vector3 basisY, Vector2[] verts2D, float spacing, bool triangleRows, bool hasColors, Color[] colors, int ia, int ib, int ic)
    {
        var minX = Mathf.Min(verts2D[0].x, verts2D[1].x, verts2D[2].x) - spacing;
        var maxX = Mathf.Max(verts2D[0].x, verts2D[1].x, verts2D[2].x) + spacing;
        var minY = Mathf.Min(verts2D[0].y, verts2D[1].y, verts2D[2].y) - spacing;
        var maxY = Mathf.Max(verts2D[0].y, verts2D[1].y, verts2D[2].y) + spacing;
        var rowHeight = triangleRows ? spacing * Mathf.Sqrt(3f) * 0.5f : spacing;
        var row = 0;

        for (float y = minY; y <= maxY; y += rowHeight)
        {
            var offsetX = triangleRows && row % 2 == 1 ? spacing * 0.5f : 0f;
            for (float x = minX + offsetX; x <= maxX; x += spacing)
            {
                var p2 = new Vector2(x, y);
                if (!IsPointInTriangle(p2, verts2D[0], verts2D[1], verts2D[2]))
                {
                    continue;
                }

                var position = a + basisX * x + basisY * y;
                var bary = BarycentricCoordinates(position, a, b, c);
                var color = hasColors ? colors[ia] * bary.x + colors[ib] * bary.y + colors[ic] * bary.z : GetApproximateColor(position, bounds);
                points.Add(new CandidatePoint(position, normal, color));
            }

            row++;
        }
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

    private static Vector3 BarycentricCoordinates(Vector3 point, Vector3 a, Vector3 b, Vector3 c)
    {
        var v0 = b - a;
        var v1 = c - a;
        var v2 = point - a;
        var d00 = Vector3.Dot(v0, v0);
        var d01 = Vector3.Dot(v0, v1);
        var d11 = Vector3.Dot(v1, v1);
        var d20 = Vector3.Dot(v2, v0);
        var d21 = Vector3.Dot(v2, v1);
        var denom = d00 * d11 - d01 * d01;
        var v = (d11 * d20 - d01 * d21) / denom;
        var w = (d00 * d21 - d01 * d20) / denom;
        var u = 1f - v - w;
        return new Vector3(u, v, w);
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

    private static Bounds ScaleBounds(Bounds bounds, float scale)
    {
        return new Bounds(bounds.center * scale, bounds.size * scale);
    }

    private static Color GetApproximateColor(Vector3 localPoint, Bounds bounds)
    {
        var normalizedY = Mathf.InverseLerp(bounds.min.y, bounds.max.y, localPoint.y);
        return Color.HSVToRGB(Mathf.Repeat(normalizedY * 0.8f, 1f), 0.7f, 0.9f);
    }

    private static string GetClosestPaletteColor(Color color)
    {
        var palette = BallMapColorPalette.Palette;
        var target = new Vector3(color.r, color.g, color.b);
        var best = palette[0];
        var bestDistance = float.MaxValue;
        for (int i = 0; i < palette.Length; i++)
        {
            var candidate = BallMapColorPalette.ParseHexColor(palette[i]);
            var distance = (target - new Vector3(candidate.r, candidate.g, candidate.b)).sqrMagnitude;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = palette[i];
            }
        }

        return best;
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

        return string.IsNullOrWhiteSpace(result) ? "sample-map-square" : result.Trim().Replace(" ", "-");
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
