using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using PearlGem.GradientDemo;

namespace PearlGem.MapBaker
{
    public sealed class PearlTorusLevelBakerWindow : EditorWindow
    {
        private enum ColorMode { TubeRows, AroundRing, DiagonalBands, RandomRegions }
        private enum SegmentShape { TorusArc, Sphere }
        private enum WaveMode { Vertical, Radial, VerticalAndRadial }

        private string levelName = "Pearl Torus";
        private string outputPath = "Assets/Levels/PearlTorus.asset";
        private float majorRadius = 1.45f;
        private float minorRadius = 0.65f;
        private float pearlSpacing = 0.28f;
        private int shellCount = 1;
        private float shellSpacing = 0.25f;
        private float rowOffset = 0.5f;
        private bool segmentedRing;
        private int segmentCount = 4;
        private float gapAngle = 12f;
        private SegmentShape segmentShape = SegmentShape.TorusArc;
        private float segmentSphereRadius = 0.65f;
        private bool enableWave;
        private WaveMode waveMode = WaveMode.Vertical;
        private int waveCount = 6;
        private float verticalWaveAmplitude = 0.4f;
        private float radialWaveAmplitude = 0.25f;
        private float wavePhaseDegrees;
        private ColorMode colorMode = ColorMode.DiagonalBands;
        private int colorThickness = 1;
        private int randomRegionCount = 8, minimumPearlsPerRegion = 100, regionRandomSeed = 12345;
        private string[] palette = { "#45E8B8", "#4A2AC7", "#F4D44D" };
        private int paletteColorCount = 2;
        private GradientPearlPalette gradientPalette;
        [SerializeField] private GradientPresetSelection gradientSelection = new GradientPresetSelection();

        [MenuItem("Tools/Pearl Gem/Map Baker Export/Pearl Torus Baker")]
        private static void Open()
        {
            var window = GetWindow<PearlTorusLevelBakerWindow>("Pearl Torus Baker");
            window.minSize = new Vector2(430f, 460f);
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("Baked Pearl Torus", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Standalone torus baker using the existing torus-style pearl layout.", MessageType.Info);

            levelName = EditorGUILayout.TextField("Level Name", levelName);
            outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
            majorRadius = Mathf.Max(0.05f, EditorGUILayout.FloatField("Major Radius", majorRadius));
            minorRadius = Mathf.Max(0.05f, EditorGUILayout.FloatField("Minor Radius", minorRadius));
            pearlSpacing = Mathf.Max(0.03f, EditorGUILayout.FloatField("Pearl Spacing", pearlSpacing));
            shellCount = EditorGUILayout.IntSlider("Shells", shellCount, 1, 6);
            shellSpacing = Mathf.Max(0.01f, EditorGUILayout.FloatField("Shell Spacing", shellSpacing));
            rowOffset = EditorGUILayout.Slider("Row Offset", rowOffset, 0f, 1f);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Ring Segments", EditorStyles.boldLabel);
            segmentedRing = EditorGUILayout.Toggle("Segmented Ring", segmentedRing);
            if (segmentedRing)
            {
                segmentCount = EditorGUILayout.IntSlider("Segment Count", segmentCount, 2, 24);
                segmentShape = (SegmentShape)EditorGUILayout.EnumPopup("Segment Shape", segmentShape);
                if (segmentShape == SegmentShape.TorusArc)
                {
                    float maximumGap = 360f / segmentCount * 0.9f;
                    gapAngle = EditorGUILayout.Slider("Gap Angle", gapAngle, 0.1f, maximumGap);
                }
                else
                {
                    segmentSphereRadius = Mathf.Max(pearlSpacing * 0.5f, EditorGUILayout.FloatField("Segment Sphere Radius", segmentSphereRadius));
                    float maximumRadius = GetMaximumSegmentSphereRadius(majorRadius);
                    if (segmentSphereRadius > maximumRadius)
                        EditorGUILayout.HelpBox($"Sphere radius will be clamped to {maximumRadius:0.###} to prevent adjacent segments from overlapping.", MessageType.Warning);
                }
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Closed Wave", EditorStyles.boldLabel);
            enableWave = EditorGUILayout.Toggle("Enable Wave", enableWave);
            if (enableWave)
            {
                waveMode = (WaveMode)EditorGUILayout.EnumPopup("Wave Mode", waveMode);
                waveCount = EditorGUILayout.IntSlider("Wave Count", waveCount, 1, 32);
                if (waveMode != WaveMode.Radial)
                    verticalWaveAmplitude = Mathf.Max(0f, EditorGUILayout.FloatField("Vertical Amplitude", verticalWaveAmplitude));
                if (waveMode != WaveMode.Vertical)
                    radialWaveAmplitude = Mathf.Max(0f, EditorGUILayout.FloatField("Radial Amplitude", radialWaveAmplitude));
                wavePhaseDegrees = EditorGUILayout.Slider("Wave Phase", wavePhaseDegrees, -180f, 180f);
                EditorGUILayout.HelpBox("Wave Count is an integer, so the first and last samples always meet without a seam.", MessageType.None);
            }

            if (segmentedRing)
            {
                EditorGUILayout.HelpBox(
                    "Segment color is automatic: each complete segment uses one palette color, alternating in palette order.",
                    MessageType.Info);
            }
            else
            {
                colorMode = (ColorMode)EditorGUILayout.EnumPopup("Color Mode", colorMode);
                colorThickness = Mathf.Max(1, EditorGUILayout.IntField("Color Thickness", colorThickness));
                DrawRandomRegionSettings();
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
            gradientPalette = GradientBakerPaletteUtility.DrawPaletteField(gradientPalette, gradientSelection);

            EditorGUILayout.Space();
            if (GUILayout.Button("Bake Torus Asset", GUILayout.Height(40f))) Bake();
        }

        private void Bake()
        {
            try
            {
                ValidateInputs();
                var layout = BuildLayout();
                ApplyRandomRegions(layout);
                GradientBakerPaletteUtility.ApplyPresetIndices(layout, gradientPalette, gradientSelection);
                var asset = SaveAsset(layout);
                AssignToOpenSceneMap(asset);
                Debug.Log($"[Pearl Torus Baker] Baked {layout.Count} pearls to {outputPath}");
                EditorUtility.DisplayDialog("Pearl torus baked", $"Created {layout.Count} pearls.\nSaved: {outputPath}", "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Bake failed", exception.Message, "OK");
            }
        }

        private List<BallLayoutEntry> BuildLayout()
        {
            var result = new List<BallLayoutEntry>();
            string[] activePalette = GetActivePalette();
            for (int shell = 0; shell < shellCount; shell++)
            {
                float major = Mathf.Max(pearlSpacing, majorRadius - shell * shellSpacing);
                float minor = Mathf.Max(pearlSpacing * 0.5f, minorRadius - shell * shellSpacing);
                float waveSlope = enableWave
                    ? waveCount * Mathf.Sqrt(
                        (waveMode == WaveMode.Vertical ? 0f : radialWaveAmplitude * radialWaveAmplitude) +
                        (waveMode == WaveMode.Radial ? 0f : verticalWaveAmplitude * verticalWaveAmplitude))
                    : 0f;
                float effectivePathRadius = Mathf.Sqrt(major * major + waveSlope * waveSlope * 0.5f);
                int majorSteps = Mathf.Max(8, Mathf.RoundToInt(2f * Mathf.PI * effectivePathRadius / pearlSpacing));
                if (segmentedRing && segmentShape == SegmentShape.Sphere)
                {
                    AddSegmentSpheres(result, activePalette, shell, major);
                    continue;
                }
                int minorSteps = Mathf.Max(4, Mathf.RoundToInt(2f * Mathf.PI * minor / pearlSpacing));
                for (int row = 0; row < minorSteps; row++)
                {
                    float tube = row / (float)minorSteps * Mathf.PI * 2f;
                    for (int col = 0; col < majorSteps; col++)
                    {
                        float ring = (col + row * rowOffset) / majorSteps * Mathf.PI * 2f;
                        if (segmentedRing && !IsInsideSegment(ring)) continue;
                        GetWaveOffsets(ring, out float radialWave, out float verticalWave);
                        float radial = major + radialWave + Mathf.Cos(tube) * minor;
                        var position = new Vector3(Mathf.Cos(ring) * radial, verticalWave + Mathf.Sin(tube) * minor, Mathf.Sin(ring) * radial);
                        int patch = row * 1000 + col;
                        string color = segmentedRing
                            ? GetSegmentColor(activePalette, GetSegmentIndex(ring))
                            : PickColor(activePalette, row, col, minorSteps, majorSteps);
                        result.Add(new BallLayoutEntry
                        {
                            localPosition = Round3(position),
                            hexColor = color,
                            shellIndex = shell,
                            patchId = shell * 100000 + patch
                        });
                    }
                }

            }

            result = RemoveNearDuplicates(result, pearlSpacing * 0.35f);
            for (int i = 0; i < result.Count; i++) result[i].patchId = i;
            if (result.Count == 0) throw new InvalidOperationException("Torus layout produced no pearls.");
            return result;
        }

        private bool IsInsideSegment(float angle)
        {
            float period = Mathf.PI * 2f / Mathf.Max(2, segmentCount);
            float gap = gapAngle * Mathf.Deg2Rad;
            float phase = Mathf.Repeat(angle + period * 0.5f, period) - period * 0.5f;
            return Mathf.Abs(phase) <= (period - gap) * 0.5f;
        }

        private int GetSegmentIndex(float angle)
        {
            float period = Mathf.PI * 2f / Mathf.Max(2, segmentCount);
            return Mathf.FloorToInt(Mathf.Repeat(angle + period * 0.5f, Mathf.PI * 2f) / period) % segmentCount;
        }

        private static string GetSegmentColor(string[] palette, int segmentIndex)
        {
            if (palette == null || palette.Length == 0) return "#FFFFFF";
            return palette[Mathf.Abs(segmentIndex) % palette.Length];
        }

        private void GetWaveOffsets(float angle, out float radialOffset, out float verticalOffset)
        {
            radialOffset = 0f;
            verticalOffset = 0f;
            if (!enableWave) return;
            float wave = Mathf.Sin(angle * Mathf.Max(1, waveCount) + wavePhaseDegrees * Mathf.Deg2Rad);
            if (waveMode != WaveMode.Vertical) radialOffset = wave * radialWaveAmplitude;
            if (waveMode != WaveMode.Radial) verticalOffset = wave * verticalWaveAmplitude;
        }

        private void AddSegmentSpheres(List<BallLayoutEntry> result, string[] palette, int shell, float major)
        {
            float requestedRadius = Mathf.Max(pearlSpacing * 0.5f, segmentSphereRadius - shell * shellSpacing);
            float sphereRadius = Mathf.Min(requestedRadius, GetMaximumSegmentSphereRadius(major));
            float period = Mathf.PI * 2f / segmentCount;
            int sphereSamples = Mathf.Max(12, Mathf.RoundToInt(4f * Mathf.PI * sphereRadius * sphereRadius / (pearlSpacing * pearlSpacing * 0.86f)));
            float goldenAngle = Mathf.PI * (3f - Mathf.Sqrt(5f));

            for (int segment = 0; segment < segmentCount; segment++)
            {
                float angle = segment * period;
                Vector3 center = GetSegmentCenter(angle, major);
                string color = GetSegmentColor(palette, segment);
                for (int i = 0; i < sphereSamples; i++)
                {
                    float y = 1f - 2f * (i + 0.5f) / sphereSamples;
                    float radiusAtY = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                    float azimuth = i * goldenAngle;
                    Vector3 normal = new Vector3(Mathf.Cos(azimuth) * radiusAtY, y, Mathf.Sin(azimuth) * radiusAtY);
                    result.Add(new BallLayoutEntry { localPosition = Round3(center + normal * sphereRadius), hexColor = color, shellIndex = shell });
                }
            }
        }

        private float GetMaximumSegmentSphereRadius(float orbitRadius)
        {
            int count = Mathf.Max(2, segmentCount);
            float period = Mathf.PI * 2f / count;
            float minimumCenterDistance = float.MaxValue;
            Vector3 previous = GetSegmentCenter((count - 1) * period, orbitRadius);
            for (int segment = 0; segment < count; segment++)
            {
                Vector3 current = GetSegmentCenter(segment * period, orbitRadius);
                minimumCenterDistance = Mathf.Min(minimumCenterDistance, Vector3.Distance(previous, current));
                previous = current;
            }
            return Mathf.Max(pearlSpacing * 0.5f, minimumCenterDistance * 0.45f);
        }

        private Vector3 GetSegmentCenter(float angle, float orbitRadius)
        {
            GetWaveOffsets(angle, out float radialWave, out float verticalWave);
            float radial = orbitRadius + radialWave;
            return new Vector3(Mathf.Cos(angle) * radial, verticalWave, Mathf.Sin(angle) * radial);
        }

        private static List<BallLayoutEntry> RemoveNearDuplicates(List<BallLayoutEntry> source, float cellSize)
        {
            var result = new List<BallLayoutEntry>(source.Count);
            var occupied = new Dictionary<Vector3Int, List<Vector3>>();
            float minimumSqr = cellSize * cellSize;
            foreach (BallLayoutEntry entry in source)
            {
                Vector3 p = entry.localPosition;
                var cell = new Vector3Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.y / cellSize), Mathf.FloorToInt(p.z / cellSize));
                bool duplicate = false;
                for (int x = -1; x <= 1 && !duplicate; x++) for (int y = -1; y <= 1 && !duplicate; y++) for (int z = -1; z <= 1 && !duplicate; z++)
                    if (occupied.TryGetValue(cell + new Vector3Int(x, y, z), out var bucket))
                        for (int i = 0; i < bucket.Count; i++) if ((bucket[i] - p).sqrMagnitude < minimumSqr) { duplicate = true; break; }
                if (duplicate) continue;
                if (!occupied.TryGetValue(cell, out var ownBucket)) occupied[cell] = ownBucket = new List<Vector3>();
                ownBucket.Add(p);
                result.Add(entry);
            }
            return result;
        }

        private string PickColor(string[] activePalette, int row, int col, int minorSteps, int majorSteps)
        {
            if (activePalette.Length == 0) return "#FFFFFF";

            // Rows after the lower half mirror their matching row on the upper half.
            int mirroredTubeRow = Mathf.Min(row, minorSteps - row);

            // Use the actual angular position, including the stagger offset, so color
            // boundaries stay in the same world-space position on every tube row.
            float longitude01 = Mathf.Repeat((col + row * rowOffset) / Mathf.Max(1f, majorSteps), 1f);
            int cyclicRegionCount = GetCyclicRegionCount(majorSteps, activePalette.Length);
            int longitudeRegion = Mathf.Min(cyclicRegionCount - 1, Mathf.FloorToInt(longitude01 * cyclicRegionCount));

            if (colorMode == ColorMode.TubeRows) return ColorAt(activePalette, mirroredTubeRow);
            if (colorMode == ColorMode.AroundRing) return ColorAtRegion(activePalette, longitudeRegion);

            int tubeRegionOffset = Mathf.FloorToInt(mirroredTubeRow / (float)Mathf.Max(1, colorThickness));
            return ColorAtRegion(activePalette, longitudeRegion - tubeRegionOffset);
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
            if (!segmentedRing && colorMode == ColorMode.RandomRegions) PearlRandomRegionColorizer.Apply(layout, GetActivePalette(), randomRegionCount, minimumPearlsPerRegion, regionRandomSeed);
        }

        private int GetCyclicRegionCount(int stepCount, int colorCount)
        {
            int safeColorCount = Mathf.Max(1, colorCount);
            float desiredRegions = stepCount / (float)Mathf.Max(1, colorThickness);
            int cycles = Mathf.Max(1, Mathf.FloorToInt(desiredRegions / safeColorCount));
            return cycles * safeColorCount;
        }

        private string ColorAt(string[] activePalette, int regionIndex)
        {
            int groupedIndex = Mathf.FloorToInt(regionIndex / (float)Mathf.Max(1, colorThickness));
            int paletteIndex = ((groupedIndex % activePalette.Length) + activePalette.Length) % activePalette.Length;
            return activePalette[paletteIndex];
        }

        private static string ColorAtRegion(string[] activePalette, int regionIndex)
        {
            int paletteIndex = ((regionIndex % activePalette.Length) + activePalette.Length) % activePalette.Length;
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

            asset.levelName = string.IsNullOrWhiteSpace(levelName) ? "Pearl Torus" : levelName;
            float radialExtent = majorRadius + minorRadius + (enableWave && waveMode != WaveMode.Vertical ? radialWaveAmplitude : 0f);
            float verticalExtent = minorRadius + (enableWave && waveMode != WaveMode.Radial ? verticalWaveAmplitude : 0f);
            if (segmentedRing && segmentShape == SegmentShape.Sphere)
            {
                float effectiveSphereRadius = Mathf.Min(segmentSphereRadius, GetMaximumSegmentSphereRadius(majorRadius));
                radialExtent = Mathf.Max(radialExtent, majorRadius + effectiveSphereRadius + (enableWave && waveMode != WaveMode.Vertical ? radialWaveAmplitude : 0f));
                verticalExtent = Mathf.Max(verticalExtent, effectiveSphereRadius + (enableWave && waveMode != WaveMode.Radial ? verticalWaveAmplitude : 0f));
            }
            asset.sourceBoundsSize = new Vector3(radialExtent * 2f, verticalExtent * 2f, radialExtent * 2f);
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
            Undo.RecordObject(map, "Assign pearl torus level");
            map.bakedLevel = asset;
            map.mapName = asset.levelName;
            EditorUtility.SetDirty(map);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            Selection.activeGameObject = map.gameObject;
        }

        private void ValidateInputs()
        {
            if (!outputPath.StartsWith("Assets/", StringComparison.Ordinal) || !outputPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Output Asset must be an Assets/.../*.asset path.");
            if (segmentedRing)
            {
                segmentCount = Mathf.Clamp(segmentCount, 2, 24);
                if (segmentShape == SegmentShape.TorusArc)
                {
                    float maximumGap = 360f / segmentCount * 0.9f;
                    gapAngle = Mathf.Clamp(gapAngle, 0.1f, maximumGap);
                }
                else segmentSphereRadius = Mathf.Clamp(segmentSphereRadius, pearlSpacing * 0.5f, GetMaximumSegmentSphereRadius(majorRadius));
            }
            waveCount = Mathf.Max(1, waveCount);
            EnsurePaletteSize();
            GradientBakerPaletteUtility.Validate(gradientPalette, gradientSelection);
            GradientBakerPaletteUtility.SyncLegacyPalette(gradientPalette, gradientSelection, ref palette, ref paletteColorCount);
            for (int i = 0; i < paletteColorCount; i++)
                if (!ColorUtility.TryParseHtmlString(palette[i], out _)) throw new InvalidOperationException("Color " + (i + 1) + " is not a valid hex color.");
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

        private static Vector3 Round3(Vector3 value) => new Vector3(Round3(value.x), Round3(value.y), Round3(value.z));
        private static float Round3(float value) => Mathf.Round(value * 1000f) / 1000f;
    }
}
