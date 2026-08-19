using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PearlGem.MapBaker
{
    public sealed class BakedPearlLevelCombinerWindow : EditorWindow
    {
        private const int MinSources = 2;
        private const int MaxSources = 7;

        [SerializeField] private int sourceCount = MinSources;
        [SerializeField] private BakedPearlLevel[] sources = new BakedPearlLevel[MaxSources];
        [SerializeField] private string levelName = "Combined Pearl Level";
        [SerializeField] private string outputPath = "Assets/Levels/CombinedPearlLevel.asset";

        private CombineStats lastStats;

        [MenuItem("Tools/Pearl Gem/Map Baker Export/Combine Baked Pearl Levels")]
        private static void Open()
        {
            var window = GetWindow<BakedPearlLevelCombinerWindow>("Combine Pearl Levels");
            window.minSize = new Vector2(500f, 430f);
        }

        private void OnEnable()
        {
            EnsureSourceArray();
        }

        private void OnGUI()
        {
            EnsureSourceArray();
            EditorGUILayout.LabelField("Combine Baked Pearl Levels", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Sources are read strictly from top to bottom. Each source keeps its internal layer order, then receives the next contiguous global layer range. Every pearl receives a new unique Patch ID.",
                MessageType.Info);

            levelName = EditorGUILayout.TextField("Level Name", levelName);
            outputPath = EditorGUILayout.TextField("Output Asset", outputPath);
            sourceCount = EditorGUILayout.IntSlider("Source Count", sourceCount, MinSources, MaxSources);

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Source Order", EditorStyles.boldLabel);
            int previewLayerOffset = 0;
            int previewPearlCount = 0;
            for (int i = 0; i < sourceCount; i++)
            {
                sources[i] = (BakedPearlLevel)EditorGUILayout.ObjectField(
                    $"File {i + 1}", sources[i], typeof(BakedPearlLevel), false);

                if (sources[i] == null) continue;
                int localLayerCount = GetOrderedLocalLayers(sources[i]).Count;
                int firstLayer = previewLayerOffset + 1;
                int lastLayer = previewLayerOffset + localLayerCount;
                EditorGUILayout.LabelField(
                    "",
                    $"{sources[i].pearls?.Count ?? 0} pearls | output layers {firstLayer}–{lastLayer}",
                    EditorStyles.miniLabel);
                previewLayerOffset = lastLayer;
                previewPearlCount += sources[i].pearls?.Count ?? 0;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Total Layers", previewLayerOffset.ToString());
            EditorGUILayout.LabelField("Total Pearls", previewPearlCount.ToString());

            EditorGUILayout.Space();
            if (GUILayout.Button("Combine Into Map Asset", GUILayout.Height(42f))) Combine();

            if (lastStats.generated)
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(
                    $"Created {lastStats.pearlCount} pearls in {lastStats.layerCount} layers.\nSaved: {lastStats.outputPath}",
                    MessageType.Info);
            }
        }

        private void Combine()
        {
            try
            {
                ValidateInputs();
                List<BallLayoutEntry> combinedPearls = BuildCombinedLayout(out int combinedLayerCount);
                BakedPearlLevel output = SaveAsset(combinedPearls, combinedLayerCount);
                AssignToOpenSceneMap(output);
                lastStats = new CombineStats
                {
                    generated = true,
                    pearlCount = combinedPearls.Count,
                    layerCount = combinedLayerCount,
                    outputPath = outputPath
                };
                Debug.Log($"[Baked Pearl Level Combiner] Combined {sourceCount} assets into {combinedPearls.Count} pearls and {combinedLayerCount} layers at {outputPath}");
                EditorUtility.DisplayDialog(
                    "Levels combined",
                    $"Created {combinedPearls.Count} pearls in {combinedLayerCount} layers.\nSaved: {outputPath}",
                    "OK");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Combine failed", exception.Message, "OK");
            }
        }

        private List<BallLayoutEntry> BuildCombinedLayout(out int combinedLayerCount)
        {
            var result = new List<BallLayoutEntry>();
            int globalLayerOffset = 0;
            int nextPearlId = 0;

            for (int sourceIndex = 0; sourceIndex < sourceCount; sourceIndex++)
            {
                BakedPearlLevel source = sources[sourceIndex];
                List<int> localLayers = GetOrderedLocalLayers(source);
                var layerMap = new Dictionary<int, int>(localLayers.Count);
                for (int localOrder = 0; localOrder < localLayers.Count; localOrder++)
                {
                    layerMap[localLayers[localOrder]] = globalLayerOffset + localOrder;
                }

                if (source.pearls != null)
                {
                    for (int pearlIndex = 0; pearlIndex < source.pearls.Count; pearlIndex++)
                    {
                        BallLayoutEntry pearl = source.pearls[pearlIndex];
                        if (pearl == null) continue;
                        if (!layerMap.TryGetValue(pearl.shellIndex, out int globalLayer))
                            throw new InvalidOperationException($"File {sourceIndex + 1} contains an unreadable layer index {pearl.shellIndex}.");

                        result.Add(new BallLayoutEntry
                        {
                            localPosition = pearl.localPosition,
                            hexColor = BallColorUtilities.NormalizeHex(pearl.hexColor),
                            gradientPresetIndex = pearl.gradientPresetIndex,
                            shellIndex = globalLayer,
                            patchId = nextPearlId++
                        });
                    }
                }

                globalLayerOffset += localLayers.Count;
            }

            combinedLayerCount = globalLayerOffset;
            return result;
        }

        private static List<int> GetOrderedLocalLayers(BakedPearlLevel source)
        {
            int declaredLayerCount = Mathf.Max(1, source != null ? source.layerCount : 1);
            var layers = new List<int>(declaredLayerCount);
            var seen = new HashSet<int>();

            for (int layer = 0; layer < declaredLayerCount; layer++)
            {
                layers.Add(layer);
                seen.Add(layer);
            }

            if (source?.pearls == null) return layers;
            IEnumerable<int> extraLayers = source.pearls
                .Where(pearl => pearl != null && !seen.Contains(pearl.shellIndex))
                .Select(pearl => pearl.shellIndex)
                .Distinct()
                .OrderBy(layer => layer);
            layers.AddRange(extraLayers);
            return layers;
        }

        private BakedPearlLevel SaveAsset(List<BallLayoutEntry> pearls, int layerCount)
        {
            string directory = Path.GetDirectoryName(outputPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(directory) && !AssetDatabase.IsValidFolder(directory)) CreateFolders(directory);

            BakedPearlLevel output = AssetDatabase.LoadAssetAtPath<BakedPearlLevel>(outputPath);
            if (output == null)
            {
                output = CreateInstance<BakedPearlLevel>();
                AssetDatabase.CreateAsset(output, outputPath);
            }

            output.levelName = string.IsNullOrWhiteSpace(levelName) ? "Combined Pearl Level" : levelName;
            output.sourceBoundsSize = CalculateCombinedBoundsSize();
            output.pearlSpacing = CalculateCombinedSpacing();
            output.layerCount = layerCount;
            output.pearls = pearls;
            EditorUtility.SetDirty(output);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Selection.activeObject = output;
            return output;
        }

        private Vector3 CalculateCombinedBoundsSize()
        {
            Vector3 size = Vector3.zero;
            for (int i = 0; i < sourceCount; i++)
            {
                Vector3 sourceSize = sources[i].sourceBoundsSize;
                size = Vector3.Max(size, sourceSize);
            }
            return size;
        }

        private float CalculateCombinedSpacing()
        {
            float spacing = float.MaxValue;
            for (int i = 0; i < sourceCount; i++)
            {
                if (sources[i].pearlSpacing > 0f) spacing = Mathf.Min(spacing, sources[i].pearlSpacing);
            }
            return spacing == float.MaxValue ? 0f : spacing;
        }

        private void ValidateInputs()
        {
            EnsureSourceArray();
            if (!outputPath.StartsWith("Assets/", StringComparison.Ordinal) || !outputPath.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Output Asset must be an Assets/.../*.asset path.");

            BakedPearlLevel existingOutput = AssetDatabase.LoadAssetAtPath<BakedPearlLevel>(outputPath);
            for (int i = 0; i < sourceCount; i++)
            {
                if (sources[i] == null) throw new InvalidOperationException($"File {i + 1} is required.");
                if (sources[i].pearls == null) throw new InvalidOperationException($"File {i + 1} has no pearl list.");
                if (sources[i] == existingOutput)
                    throw new InvalidOperationException($"File {i + 1} is also the output asset. Choose a different output path.");
            }
        }

        private void EnsureSourceArray()
        {
            sourceCount = Mathf.Clamp(sourceCount, MinSources, MaxSources);
            if (sources == null) sources = new BakedPearlLevel[MaxSources];
            if (sources.Length == MaxSources) return;
            Array.Resize(ref sources, MaxSources);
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
            Undo.RecordObject(map, "Assign combined pearl level");
            map.bakedLevel = asset;
            map.mapName = asset.levelName;
            EditorUtility.SetDirty(map);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        private struct CombineStats
        {
            public bool generated;
            public int pearlCount;
            public int layerCount;
            public string outputPath;
        }
    }
}
