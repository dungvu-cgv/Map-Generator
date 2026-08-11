using System.Collections.Generic;
using System.IO;
using UnityEngine;

public class BallMapJsonSpawner : MonoBehaviour
{
    [Header("Input")]
    public TextAsset jsonFile;
    public GameObject ballPrefab;
    public Material ballMaterial;
    public float ballScale = 0.1f;
    public Vector3 spawnOffset = Vector3.zero;
    public bool clearExistingBalls = true;
    public bool groupByLayers = true;

    [Header("Runtime")]
    public bool spawnOnStart = true;

    private void Start()
    {
        if (spawnOnStart)
        {
            SpawnFromJson();
        }
    }

    public void SpawnFromJson()
    {
        if (jsonFile == null)
        {
            Debug.LogWarning("BallMapJsonSpawner: Please assign a JSON TextAsset.");
            return;
        }

        if (ballPrefab == null)
        {
            Debug.LogError("BallMapJsonSpawner: Please assign a ball prefab.");
            return;
        }

        if (clearExistingBalls)
        {
            ClearBalls();
        }

        var data = JsonUtility.FromJson<BallMapData>(jsonFile.text);
        if (data == null || data.balls == null || data.balls.Count == 0)
        {
            Debug.LogWarning("BallMapJsonSpawner: No balls found in the JSON file.");
            return;
        }

        var layerParents = groupByLayers ? CreateLayerParents(data) : null;
        for (int i = 0; i < data.balls.Count; i++)
        {
            var ballData = data.balls[i];
            var go = Instantiate(ballPrefab, GetParentForBall(ballData, data, layerParents));
            go.name = string.IsNullOrWhiteSpace(ballData.ballId) ? $"ball-{i + 1:000}" : ballData.ballId;
            go.transform.localPosition = new Vector3(ballData.x, ballData.y, ballData.z) + spawnOffset;
            go.transform.localScale = Vector3.one * ballScale;

            var renderer = go.GetComponentInChildren<Renderer>();
            if (renderer != null)
            {
                var material = ballMaterial != null ? new Material(ballMaterial) : new Material(Shader.Find("Standard"));
                material.color = ParseHexColor(ballData.hexColor);
                renderer.sharedMaterial = material;
            }
        }

        Debug.Log($"Spawned {data.balls.Count} balls from {jsonFile.name}.");
    }

    private Dictionary<string, Transform> CreateLayerParents(BallMapData data)
    {
        var parents = new Dictionary<string, Transform>();
        if (data.layers == null)
        {
            return parents;
        }

        for (int i = 0; i < data.layers.Count; i++)
        {
            var layer = data.layers[i];
            if (layer == null || string.IsNullOrWhiteSpace(layer.layerId))
            {
                continue;
            }

            var layerObject = new GameObject(layer.layerId);
            layerObject.transform.SetParent(transform, false);
            parents[layer.layerId] = layerObject.transform;
        }

        return parents;
    }

    private Transform GetParentForBall(BallData ball, BallMapData data, Dictionary<string, Transform> layerParents)
    {
        if (!groupByLayers || layerParents == null || data.layers == null || string.IsNullOrWhiteSpace(ball.ballId))
        {
            return transform;
        }

        for (int i = 0; i < data.layers.Count; i++)
        {
            var layer = data.layers[i];
            if (layer == null || layer.ballIds == null)
            {
                continue;
            }

            if (layer.ballIds.Contains(ball.ballId) && layerParents.TryGetValue(layer.layerId, out var parent))
            {
                return parent;
            }
        }

        return transform;
    }

    private void ClearBalls()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            DestroyImmediate(transform.GetChild(i).gameObject);
        }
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

        var value = System.Convert.ToInt32(normalized, 16);
        return new Color(
            ((value >> 16) & 0xFF) / 255f,
            ((value >> 8) & 0xFF) / 255f,
            (value & 0xFF) / 255f,
            1f);
    }

    [System.Serializable]
    private class BallMapData
    {
        public string mapName;
        public List<BallData> balls = new List<BallData>();
        public List<LayerData> layers = new List<LayerData>();
    }

    [System.Serializable]
    private class BallData
    {
        public string ballId;
        public float x;
        public float y;
        public float z;
        public string hexColor;
    }

    [System.Serializable]
    private class LayerData
    {
        public string layerId;
        public List<string> ballIds = new List<string>();
    }
}
