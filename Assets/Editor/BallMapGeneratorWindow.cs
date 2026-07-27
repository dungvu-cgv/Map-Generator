using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class BallMapGeneratorWindow : EditorWindow
{
    private MeshFilter sourceModel;
    private string mapName = "sample-map";
    private int layerCount = 4;
    private float meshScale = 1f;
    private float ballDiameter = 0.18f;
    private float minBallSpacing = 0.18f;
    private float layerSpacing = 0.18f;
    private int sampleCount = 400;
    private int maxBalls = 120;
    private bool unlimitedBalls = true;
    private string desiredBallCountText = "120";
    private string outputDirectory = "Assets/GeneratedMaps";

    [MenuItem("Tools/Ball Map Generator")]
    public static void ShowWindow()
    {
        GetWindow<BallMapGeneratorWindow>("Ball Map Generator");
    }

    private void OnGUI()
    {
        GUILayout.Label("Generate ball map JSON from a 3D model", EditorStyles.boldLabel);
        EditorGUILayout.Space();

        sourceModel = (MeshFilter)EditorGUILayout.ObjectField("3D Model", sourceModel, typeof(MeshFilter), true);
        mapName = EditorGUILayout.TextField("Map Name", mapName);
        layerCount = EditorGUILayout.IntSlider("Layer Count", layerCount, 1, 6);
        meshScale = EditorGUILayout.FloatField("Model Scale", meshScale);
        meshScale = Mathf.Max(0.0001f, meshScale);
        ballDiameter = EditorGUILayout.Slider("Ball Diameter", ballDiameter, 0.05f, 0.4f);
        minBallSpacing = ballDiameter;
        layerSpacing = EditorGUILayout.Slider("Layer Spacing", layerSpacing, ballDiameter, 0.4f);
        sampleCount = EditorGUILayout.IntSlider("Sample Count", sampleCount, 50, 100000);
        EditorGUILayout.BeginHorizontal();
        unlimitedBalls = EditorGUILayout.Toggle("Unlimited Balls", unlimitedBalls);
        EditorGUILayout.EndHorizontal();
        if (unlimitedBalls)
        {
            desiredBallCountText = EditorGUILayout.TextField("Desired Ball Count", desiredBallCountText);
        }
        else
        {
            maxBalls = EditorGUILayout.IntSlider("Max Balls", maxBalls, 10, 400);
        }
        outputDirectory = EditorGUILayout.TextField("Output Folder", outputDirectory);

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox("The generator scales the model first, then builds an equilateral-triangle surface grid on the scaled mesh. Model Scale changes the generated map size for different models; it does not change ball size.", MessageType.Info);

        EditorGUILayout.Space();
        if (GUILayout.Button("Generate JSON"))
        {
            GenerateMap();
        }

        if (GUILayout.Button("Open Output Folder"))
        {
            OpenOutputFolder();
        }
    }

    private void GenerateMap()
    {
        if (sourceModel == null || sourceModel.sharedMesh == null)
        {
            EditorUtility.DisplayDialog("Invalid input", "Please assign a MeshFilter that contains a valid mesh.", "OK");
            return;
        }

        var mesh = sourceModel.sharedMesh;
        var mapData = BuildMapData(mesh);

        if (mapData.balls.Count == 0)
        {
            EditorUtility.DisplayDialog("Generation failed", "No valid ball positions were created from the selected model.", "OK");
            return;
        }

        if (!Directory.Exists(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var safeName = SanitizeName(string.IsNullOrWhiteSpace(mapName) ? "sample-map" : mapName);
        var outputPath = Path.Combine(outputDirectory, safeName + ".json");
        var json = JsonUtility.ToJson(mapData, true);
        File.WriteAllText(outputPath, json);

        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("Generation complete", "The map JSON has been written successfully.", "OK");
        OpenPathInExplorer(outputPath);
    }

    private BallMapData BuildMapData(Mesh mesh)
    {
        var mapData = new BallMapData { mapName = string.IsNullOrWhiteSpace(mapName) ? "sample-map" : mapName };
        var bounds = ScaleBounds(mesh.bounds, meshScale);
        var candidatePoints = SampleTriangleGridPoints(mesh, ballDiameter, meshScale);
        if (candidatePoints.Count == 0)
        {
            candidatePoints = SampleTriangleBarycentricPoints(mesh, ballDiameter, meshScale);
        }

        if (candidatePoints.Count == 0)
        {
            return mapData;
        }

        var targetBallCount = unlimitedBalls ? ParseBallCount(desiredBallCountText) : maxBalls;
        var effectiveSampleCount = unlimitedBalls ? Mathf.Max(sampleCount, targetBallCount) : sampleCount;
        if (candidatePoints.Count > effectiveSampleCount)
        {
            candidatePoints = candidatePoints.Take(effectiveSampleCount).ToList();
        }

        var seed = candidatePoints.OrderBy(p => (p.LocalPosition - bounds.center).sqrMagnitude).First();
        var orderedCandidates = candidatePoints
            .OrderBy(p => (p.LocalPosition - seed.LocalPosition).sqrMagnitude)
            .ToList();

        var placedPositions = new List<Vector3>();
        var minSpacingSquared = ballDiameter * ballDiameter * 0.81f;
        for (int layer = 0; layer < layerCount && mapData.balls.Count < targetBallCount; layer++)
        {
            for (int index = 0; index < orderedCandidates.Count && mapData.balls.Count < targetBallCount; index++)
            {
                var candidate = orderedCandidates[index];
                var inwardDirection = (bounds.center - candidate.LocalPosition).normalized;
                if (inwardDirection.sqrMagnitude < 0.0001f)
                {
                    inwardDirection = -candidate.Normal.normalized;
                }

                var localPosition = candidate.LocalPosition + inwardDirection * layer * layerSpacing;

                if (!IsPositionValid(localPosition, placedPositions, minSpacingSquared))
                    continue;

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

    private static Color GetApproximateColor(Vector3 localPoint, Bounds bounds)
    {
        var normalizedY = Mathf.InverseLerp(bounds.min.y, bounds.max.y, localPoint.y);
        var hue = Mathf.Repeat((localPoint.x / (bounds.size.x + 0.0001f)) * 0.6f + normalizedY * 0.25f, 1f);
        var saturation = 0.55f + normalizedY * 0.2f;
        var value = 0.7f + (Mathf.Abs(localPoint.z) / (bounds.size.z + 0.0001f)) * 0.2f;
        return Color.HSVToRGB(hue, saturation, Mathf.Clamp01(value));
    }

    private static float[] GetLayerOffsets(int layerCount, float spacing)
    {
        var offsets = new float[layerCount];
        var mid = (layerCount - 1) / 2f;
        for (int i = 0; i < layerCount; i++)
        {
            offsets[i] = (i - mid) * spacing;
        }

        return offsets;
    }

    private static Vector3[] GetLayerDirections(Vector3 normal, int layerCount)
    {
        var directions = new Vector3[layerCount];
        var baseDirection = new Vector3(normal.x, 0f, normal.z);
        if (baseDirection.sqrMagnitude < 0.0001f)
        {
            baseDirection = new Vector3(1f, 0f, 0f);
        }
        else
        {
            baseDirection.Normalize();
        }

        for (int i = 0; i < layerCount; i++)
        {
            var angle = i * Mathf.PI * 2f / layerCount;
            var rotated = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, Vector3.up) * baseDirection;
            directions[i] = rotated.normalized;
        }

        return directions;
    }

    private string GetClosestPaletteColor(Color color)
    {
        var palette = BallMapColorPalette.Palette;
        if (palette == null || palette.Length == 0)
        {
            return "#FFFFFF";
        }

        string bestHex = palette[0];
        float bestDistance = float.MaxValue;
        var target = new Vector3(color.r, color.g, color.b);

        for (int i = 0; i < palette.Length; i++)
        {
            var candidateColor = ParseHexColor(palette[i]);
            var candidateVector = new Vector3(candidateColor.r, candidateColor.g, candidateColor.b);
            var distance = (target - candidateVector).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestHex = palette[i];
            }
        }

        return bestHex;
    }

    private static Color ParseHexColor(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return Color.white;
        }

        var normalized = hex.Trim().TrimStart('#');
        if (normalized.Length == 3)
        {
            normalized = string.Concat(normalized[0], normalized[0], normalized[1], normalized[1], normalized[2], normalized[2]);
        }

        if (normalized.Length != 6)
        {
            return Color.white;
        }

        var value = Convert.ToInt32(normalized, 16);
        return new Color(
            ((value >> 16) & 0xFF) / 255f,
            ((value >> 8) & 0xFF) / 255f,
            (value & 0xFF) / 255f,
            1f);
    }

    private static int ParseBallCount(string text)
    {
        if (int.TryParse(text, out var parsed))
        {
            return Mathf.Max(1, parsed);
        }

        return 120;
    }

    private static List<CandidatePoint> SampleTriangleGridPoints(Mesh mesh, float spacing, float scale)
    {
        var points = new List<CandidatePoint>();
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var colors = mesh.colors;
        var hasVertexColors = colors != null && colors.Length == vertices.Length;
        var hasNormals = normals != null && normals.Length == vertices.Length;

        var triangles = mesh.triangles;
        var triCount = triangles.Length / 3;

        for (int i = 0; i < triCount; i++)
        {
            var i3 = i * 3;
            var a = vertices[triangles[i3]] * scale;
            var b = vertices[triangles[i3 + 1]] * scale;
            var c = vertices[triangles[i3 + 2]] * scale;

            var edgeAB = b - a;
            var edgeAC = c - a;
            var triangleNormal = hasNormals
                ? normals[triangles[i3]] * 0.3333f + normals[triangles[i3 + 1]] * 0.3333f + normals[triangles[i3 + 2]] * 0.3333f
                : Vector3.Cross(edgeAB, edgeAC).normalized;
            triangleNormal.Normalize();

            var basisX = edgeAB.normalized;
            var basisY = Vector3.Cross(triangleNormal, basisX).normalized;
            if (basisY.sqrMagnitude < 0.0001f)
            {
                basisY = edgeAC.normalized;
            }

            var verts2D = new Vector2[3]
            {
                new Vector2(0f, 0f),
                new Vector2(Vector3.Dot(edgeAB, basisX), 0f),
                new Vector2(Vector3.Dot(edgeAC, basisX), Vector3.Dot(edgeAC, basisY))
            };

            var minX = Mathf.Min(verts2D[0].x, verts2D[1].x, verts2D[2].x) - spacing;
            var maxX = Mathf.Max(verts2D[0].x, verts2D[1].x, verts2D[2].x) + spacing;
            var minY = Mathf.Min(verts2D[0].y, verts2D[1].y, verts2D[2].y) - spacing;
            var maxY = Mathf.Max(verts2D[0].y, verts2D[1].y, verts2D[2].y) + spacing;
            var rowHeight = spacing * Mathf.Sqrt(3f) * 0.5f;
            var row = 0;

            if (rowHeight <= 0.00001f)
            {
                continue;
            }

            for (float y = minY; y <= maxY; y += rowHeight)
            {
                var offsetX = (row % 2 == 0) ? 0f : spacing * 0.5f;
                for (float x = minX + offsetX; x <= maxX; x += spacing)
                {
                    var point2D = new Vector2(x, y);
                    if (IsPointInTriangle(point2D, verts2D[0], verts2D[1], verts2D[2]))
                    {
                        var localPosition = a + basisX * x + basisY * y;
                        var color = Color.white;
                        if (hasVertexColors)
                        {
                            var bary = BarycentricCoordinates(localPosition, a, b, c);
                            var colorA = colors[triangles[i3]];
                            var colorB = colors[triangles[i3 + 1]];
                            var colorC = colors[triangles[i3 + 2]];
                            color = colorA * bary.x + colorB * bary.y + colorC * bary.z;
                        }
                        else
                        {
                            color = GetApproximateColor(localPosition, ScaleBounds(mesh.bounds, scale));
                        }

                        points.Add(new CandidatePoint(localPosition, triangleNormal, color));
                    }
                }

                row++;
            }
        }

        // Merge points from neighboring mesh triangles so shared edges do not create duplicate balls.
        return MergeNearbyPoints(points, spacing * 0.25f);
    }

    private static List<CandidatePoint> SampleTriangleBarycentricPoints(Mesh mesh, float spacing, float scale)
    {
        var points = new List<CandidatePoint>();
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var colors = mesh.colors;
        var hasVertexColors = colors != null && colors.Length == vertices.Length;
        var hasNormals = normals != null && normals.Length == vertices.Length;
        var triangles = mesh.triangles;
        var triCount = triangles.Length / 3;

        for (int i = 0; i < triCount; i++)
        {
            var i3 = i * 3;
            var ia = triangles[i3];
            var ib = triangles[i3 + 1];
            var ic = triangles[i3 + 2];
            var a = vertices[ia] * scale;
            var b = vertices[ib] * scale;
            var c = vertices[ic] * scale;

            var edgeAB = b - a;
            var edgeAC = c - a;
            var edgeBC = c - b;
            var normal = hasNormals
                ? (normals[ia] + normals[ib] + normals[ic]).normalized
                : Vector3.Cross(edgeAB, edgeAC).normalized;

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
                    var localPosition = a * bary.x + b * bary.y + c * bary.z;
                    var color = Color.white;

                    if (hasVertexColors)
                    {
                        color = colors[ia] * bary.x + colors[ib] * bary.y + colors[ic] * bary.z;
                    }
                    else
                    {
                        color = GetApproximateColor(localPosition, ScaleBounds(mesh.bounds, scale));
                    }

                    points.Add(new CandidatePoint(localPosition, normal, color));
                }
            }
        }

        return MergeNearbyPoints(points, spacing * 0.25f);
    }

    private static List<CandidatePoint> MergeNearbyPoints(List<CandidatePoint> points, float epsilon)
    {
        var merged = new Dictionary<string, CandidatePoint>();
        var eps = Mathf.Max(1e-5f, epsilon);
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var qx = Mathf.RoundToInt(p.LocalPosition.x / eps);
            var qy = Mathf.RoundToInt(p.LocalPosition.y / eps);
            var qz = Mathf.RoundToInt(p.LocalPosition.z / eps);
            var key = qx + "_" + qy + "_" + qz;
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

    private static Vector3 RandomBarycentric(System.Random random)
    {
        var r1 = Mathf.Sqrt((float)random.NextDouble());
        var r2 = (float)random.NextDouble();
        return new Vector3(1f - r1, r1 * (1f - r2), r1 * r2);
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

        const float tolerance = 0.0001f;
        return (u >= -tolerance) && (v >= -tolerance) && (u + v <= 1f + tolerance);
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

    private static string SanitizeName(string input)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var result = string.Empty;

        for (int i = 0; i < input.Length; i++)
        {
            var ch = input[i];
            result += Array.IndexOf(invalidChars, ch) >= 0 ? '-' : ch;
        }

        return result.Trim().Replace(" ", "-");
    }

    private void OpenOutputFolder()
    {
        if (!Directory.Exists(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        OpenPathInExplorer(Path.GetFullPath(outputDirectory));
    }

    private static void OpenPathInExplorer(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return;
        }

        try
        {
            if (Directory.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true });
            }
            else if (File.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = Path.GetDirectoryName(path), UseShellExecute = true });
            }
        }
        catch (Exception)
        {
            // Ignore explorer launch failures so the tool can still work in editor environments without shell access.
        }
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
