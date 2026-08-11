using System.Collections.Generic;
using UnityEngine;

namespace PearlGem.MapBaker
{
    public class MapDefinition : MonoBehaviour
    {
        public string mapName = "Map";
        public Transform ballContainer;
        public List<GameObject> sceneBalls = new List<GameObject>();

        [Header("Editor-baked level")]
        public BakedPearlLevel bakedLevel;

        [Tooltip("JSON contains gameplay rules; BakedPearlLevel contains pearl geometry.")]
        public TextAsset levelConfigJson;

        [Tooltip("Resources path used when Level Config Json is not assigned in the Inspector.")]
        public string levelConfigResourcePath = "Json/Gameplay/level-001-egg";

        public bool ValidateForGameplay(out string error)
        {
            if (ballContainer == null)
            {
                error = "missing ballContainer";
                return false;
            }

            if (bakedLevel == null)
            {
                error = "missing BakedPearlLevel";
                return false;
            }

            if (bakedLevel.pearls == null || bakedLevel.pearls.Count == 0)
            {
                error = "BakedPearlLevel has no pearls";
                return false;
            }

            error = null;
            return true;
        }

        public List<BallLayoutEntry> BuildLayout()
        {
            if (bakedLevel != null && bakedLevel.pearls != null && bakedLevel.pearls.Count > 0)
            {
                mapName = bakedLevel.levelName;
                return new List<BallLayoutEntry>(bakedLevel.pearls);
            }

            Debug.LogError("MapDefinition requires a BakedPearlLevel: " + name);
            return new List<BallLayoutEntry>();
        }

        public LevelConfigJson LoadLevelConfig()
        {
            TextAsset configAsset = levelConfigJson;
            if (configAsset == null && !string.IsNullOrWhiteSpace(levelConfigResourcePath))
            {
                configAsset = Resources.Load<TextAsset>(levelConfigResourcePath);
            }

            if (configAsset == null || string.IsNullOrWhiteSpace(configAsset.text))
            {
                return null;
            }

            try
            {
                return JsonUtility.FromJson<LevelConfigJson>(configAsset.text);
            }
            catch (System.Exception exception)
            {
                Debug.LogError("Failed to parse level config JSON on " + name + ": " +
                               exception.Message);
                return null;
            }
        }
    }
}
