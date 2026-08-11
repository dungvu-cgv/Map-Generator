using System.Collections.Generic;
using UnityEngine;

namespace PearlGem.MapBaker
{
    public sealed class BakedPearlLevelSpawner : MonoBehaviour
    {
        public MapDefinition mapDefinition;
        public BakedPearlLevel bakedLevel;
        public GameObject pearlPrefab;
        public Material pearlMaterial;
        public float pearlScale = 0.2f;
        public Vector3 spawnOffset = Vector3.zero;
        public bool clearExistingPearls = true;
        public bool groupByShells = true;
        public bool spawnOnStart = true;

        private readonly List<GameObject> spawnedPearls = new List<GameObject>();

        private void Start()
        {
            if (spawnOnStart)
            {
                Spawn();
            }
        }

        public void Spawn()
        {
            BakedPearlLevel source = ResolveLevel();
            if (source == null || source.pearls == null || source.pearls.Count == 0)
            {
                Debug.LogWarning("BakedPearlLevelSpawner: Please assign a BakedPearlLevel with pearls.");
                return;
            }

            if (pearlPrefab == null)
            {
                Debug.LogError("BakedPearlLevelSpawner: Please assign a pearl prefab.");
                return;
            }

            if (clearExistingPearls)
            {
                ClearPearls();
            }

            var shellParents = groupByShells ? CreateShellParents(source.layerCount) : null;
            for (int i = 0; i < source.pearls.Count; i++)
            {
                BallLayoutEntry entry = source.pearls[i];
                var pearl = Instantiate(pearlPrefab, GetParent(entry, shellParents));
                pearl.name = "pearl-" + (i + 1).ToString("0000");
                pearl.transform.localPosition = entry.localPosition + spawnOffset;
                pearl.transform.localScale = Vector3.one * pearlScale;
                ApplyColor(pearl, entry.hexColor);
                spawnedPearls.Add(pearl);
            }

            Debug.Log($"Spawned {source.pearls.Count} baked pearls from {source.name}.");
        }

        public void ClearPearls()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(transform.GetChild(i).gameObject);
            }

            spawnedPearls.Clear();
        }

        private BakedPearlLevel ResolveLevel()
        {
            if (bakedLevel != null)
            {
                return bakedLevel;
            }

            if (mapDefinition == null)
            {
                mapDefinition = GetComponent<MapDefinition>();
            }

            return mapDefinition != null ? mapDefinition.bakedLevel : null;
        }

        private Dictionary<int, Transform> CreateShellParents(int shellCount)
        {
            var parents = new Dictionary<int, Transform>();
            for (int shell = 0; shell < Mathf.Max(1, shellCount); shell++)
            {
                var shellObject = new GameObject("shell-" + (shell + 1).ToString("000"));
                shellObject.transform.SetParent(transform, false);
                parents[shell] = shellObject.transform;
            }

            return parents;
        }

        private Transform GetParent(BallLayoutEntry entry, Dictionary<int, Transform> shellParents)
        {
            if (!groupByShells || shellParents == null)
            {
                return transform;
            }

            return shellParents.TryGetValue(entry.shellIndex, out var parent) ? parent : transform;
        }

        private void ApplyColor(GameObject pearl, string hexColor)
        {
            var renderer = pearl.GetComponentInChildren<Renderer>();
            if (renderer == null)
            {
                return;
            }

            var material = pearlMaterial != null
                ? new Material(pearlMaterial)
                : new Material(Shader.Find("Standard"));
            material.color = BallColorUtilities.FromHex(hexColor);
            renderer.sharedMaterial = material;
        }
    }
}
