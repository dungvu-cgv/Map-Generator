using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PearlGem.MapBaker
{
    public sealed class PearlTorusLevelBakerWindow : EditorWindow
    {
        private enum ColorMode { TubeRows, AroundRing, DiagonalBands }

        private string levelName = "Pearl Torus";
        private string outputPath = "Assets/Levels/PearlTorus.asset";
        private float majorRadius = 1.45f;
        private float minorRadius = 0.65f;
        private float pearlSpacing = 0.28f;
        private int shellCount = 1;
        private float shellSpacing = 0.25f;
        private float rowOffset = 0.5f;
        private ColorMode colorMode = ColorMode.DiagonalBands;
        private string[] palette = { "#45E8B8", "#4A2AC7", "#F4D44D" };
        private int paletteColorCount = 2;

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
            colorMode = (ColorMode)EditorGUILayout.EnumPopup("Color Mode", colorMode);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Palette", EditorStyles.boldLabel);
            paletteColorCount = EditorGUILayout.IntSlider("Color Count", paletteColorCount, 1, 8);
            EnsurePaletteSize();
            for (int i = 0; i < paletteColorCount; i++) palette[i] = EditorGUILayout.TextField("Color " + (i + 1), palette[i]);

            EditorGUILayout.Space();
            if (GUILayout.Button("Bake Torus Asset", GUILayout.Height(40f))) Bake();
        }

        private void Bake()
        {
            try
            {
                ValidateInputs();
                var layout = BuildLayout();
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
                int majorSteps = Mathf.Max(8, Mathf.RoundToInt(2f * Mathf.PI * major / pearlSpacing));
                int minorSteps = Mathf.Max(4, Mathf.RoundToInt(2f * Mathf.PI * minor / pearlSpacing));
                for (int row = 0; row < minorSteps; row++)
                {
                    float tube = row / (float)minorSteps * Mathf.PI * 2f;
                    for (int col = 0; col < majorSteps; col++)
                    {
                        float ring = (col + row * rowOffset) / majorSteps * Mathf.PI * 2f;
                        float radial = major + Mathf.Cos(tube) * minor;
                        var position = new Vector3(Mathf.Cos(ring) * radial, Mathf.Sin(tube) * minor, Mathf.Sin(ring) * radial);
                        int patch = row * 1000 + col;
                        result.Add(new BallLayoutEntry
                        {
                            localPosition = Round3(position),
                            hexColor = PickColor(activePalette, row, col),
                            shellIndex = shell,
                            patchId = shell * 100000 + patch
                        });
                    }
                }
            }

            if (result.Count == 0) throw new InvalidOperationException("Torus layout produced no pearls.");
            return result;
        }

        private string PickColor(string[] activePalette, int row, int col)
        {
            if (activePalette.Length == 0) return "#FFFFFF";
            if (colorMode == ColorMode.TubeRows) return activePalette[Mathf.Abs(row) % activePalette.Length];
            if (colorMode == ColorMode.AroundRing) return activePalette[Mathf.Abs(col) % activePalette.Length];
            return activePalette[Mathf.Abs(col - row) % activePalette.Length];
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
            asset.sourceBoundsSize = new Vector3((majorRadius + minorRadius) * 2f, minorRadius * 2f, (majorRadius + minorRadius) * 2f);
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
            EnsurePaletteSize();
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
            EnsurePaletteSize();
            return palette.Take(paletteColorCount).Select(BallColorUtilities.NormalizeHex).ToArray();
        }

        private static Vector3 Round3(Vector3 value) => new Vector3(Round3(value.x), Round3(value.y), Round3(value.z));
        private static float Round3(float value) => Mathf.Round(value * 1000f) / 1000f;
    }
}
