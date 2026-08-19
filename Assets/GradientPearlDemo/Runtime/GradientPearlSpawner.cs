using System.Collections.Generic;
using PearlGem.MapBaker;
using UnityEngine;

namespace PearlGem.GradientDemo
{
    [ExecuteAlways]
    public sealed class GradientPearlSpawner : MonoBehaviour
    {
        public BakedPearlLevel bakedLevel;
        public GradientPearlPalette palette;
        public Material gradientMaterial;
        public float pearlScale = 0.2f;
        public Vector3 spawnOffset;
        public bool spawnOnStart = true;
        public bool showDemoRingWhenNoLevel = true;
        public bool groupByLayers = true;

        private readonly List<Material> runtimeMaterials = new List<Material>();
        private readonly List<Texture2D> runtimeTextures = new List<Texture2D>();

        private void OnEnable()
        {
            if (!Application.isPlaying) Spawn();
        }

        private void Start()
        {
            if (spawnOnStart) Spawn();
        }

        [ContextMenu("Spawn Gradient Pearls")]
        public void Spawn()
        {
            Clear();
            if (gradientMaterial == null || palette == null || palette.presets.Length == 0)
            {
                Debug.LogWarning("GradientPearlSpawner: Assign a gradient palette, material, and at least one gradient preset.");
                return;
            }

            BuildMaterials();
            Mesh sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            if (bakedLevel == null || bakedLevel.pearls == null || bakedLevel.pearls.Count == 0)
            {
                if (showDemoRingWhenNoLevel) SpawnDemoRing(sphere);
                return;
            }

            Dictionary<int, Transform> layerParents = groupByLayers
                ? CreateLayerParents(bakedLevel)
                : null;

            for (int i = 0; i < bakedLevel.pearls.Count; i++)
            {
                BallLayoutEntry entry = bakedLevel.pearls[i];
                var pearl = new GameObject("gradient-pearl-" + (i + 1).ToString("0000"));
                pearl.transform.SetParent(GetLayerParent(entry, layerParents), false);
                pearl.transform.localPosition = entry.localPosition + spawnOffset;
                pearl.transform.localScale = Vector3.one * pearlScale;
                pearl.AddComponent<MeshFilter>().sharedMesh = sphere;
                MeshRenderer renderer = pearl.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = true;
                renderer.sharedMaterial = runtimeMaterials[SelectPreset(entry)];
            }
        }

        private Dictionary<int, Transform> CreateLayerParents(BakedPearlLevel level)
        {
            var layerIndices = new SortedSet<int>();
            for (int layer = 0; layer < Mathf.Max(1, level.layerCount); layer++)
            {
                layerIndices.Add(layer);
            }

            for (int i = 0; i < level.pearls.Count; i++)
            {
                BallLayoutEntry entry = level.pearls[i];
                if (entry != null) layerIndices.Add(Mathf.Max(0, entry.shellIndex));
            }

            var parents = new Dictionary<int, Transform>();
            foreach (int layerIndex in layerIndices)
            {
                var layerObject = new GameObject("layer-" + (layerIndex + 1).ToString("000"));
                layerObject.transform.SetParent(transform, false);
                parents[layerIndex] = layerObject.transform;
            }

            return parents;
        }

        private Transform GetLayerParent(BallLayoutEntry entry, Dictionary<int, Transform> layerParents)
        {
            if (!groupByLayers || layerParents == null || entry == null)
            {
                return transform;
            }

            return layerParents.TryGetValue(Mathf.Max(0, entry.shellIndex), out Transform parent)
                ? parent
                : transform;
        }

        private void SpawnDemoRing(Mesh sphere)
        {
            const int count = 48;
            for (int i = 0; i < count; i++)
            {
                float angle = i / (float)count * Mathf.PI * 2f;
                var pearl = new GameObject("demo-gradient-pearl-" + (i + 1).ToString("00"));
                pearl.transform.SetParent(transform, false);
                pearl.transform.localPosition = new Vector3(Mathf.Cos(angle) * 3f, Mathf.Sin(angle * 3f) * 0.35f, Mathf.Sin(angle) * 3f);
                pearl.transform.localScale = Vector3.one * pearlScale * 2f;
                pearl.AddComponent<MeshFilter>().sharedMesh = sphere;
                MeshRenderer renderer = pearl.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = true;
                renderer.sharedMaterial = runtimeMaterials[i % runtimeMaterials.Count];
            }
        }

        [ContextMenu("Clear Gradient Pearls")]
        public void Clear()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                GameObject child = transform.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
            }
            for (int i = 0; i < runtimeMaterials.Count; i++) DestroyRuntimeObject(runtimeMaterials[i]);
            for (int i = 0; i < runtimeTextures.Count; i++) DestroyRuntimeObject(runtimeTextures[i]);
            runtimeMaterials.Clear();
            runtimeTextures.Clear();
        }

        private void BuildMaterials()
        {
            for (int i = 0; i < palette.presets.Length; i++)
            {
                Texture2D texture = palette.BakeTexture(i);
                var material = new Material(gradientMaterial) { name = palette.presets[i].name + " (Runtime)" };
                material.SetTexture("_GradientTex", texture);
                runtimeTextures.Add(texture);
                runtimeMaterials.Add(material);
            }
        }

        private int SelectPreset(BallLayoutEntry entry)
        {
            if (entry.gradientPresetIndex >= 0) return entry.gradientPresetIndex % palette.presets.Length;
            Color color = BallColorUtilities.FromHex(entry.hexColor);
            Color.RGBToHSV(color, out float hue, out _, out _);
            return Mathf.Min(palette.presets.Length - 1, Mathf.FloorToInt(hue * palette.presets.Length));
        }

        private void OnDestroy()
        {
            for (int i = 0; i < runtimeMaterials.Count; i++) DestroyRuntimeObject(runtimeMaterials[i]);
            for (int i = 0; i < runtimeTextures.Count; i++) DestroyRuntimeObject(runtimeTextures[i]);
        }

        private static void DestroyRuntimeObject(Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target); else DestroyImmediate(target);
        }
    }
}
