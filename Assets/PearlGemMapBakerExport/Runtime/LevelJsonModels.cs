using System;
using UnityEngine;

namespace PearlGem.MapBaker
{
    [Serializable]
    public sealed class LevelConfigJson
    {
        public string mapName;
        public string levelType = "normal";
        public string bakedLayoutId;
        public string backgroundId;
        public int maxShots;
        public string[] shotSequenceHex;
        public PearlLayerRotationConfigJson[] pearlLayerRotations;
        public BoosterConfigJson[] boosters;
        public ShieldLayerConfigJson[] shieldLayers;
        public HiddenItemConfigJson[] hiddenItems;
    }

    [Serializable]
    public sealed class PearlLayerRotationConfigJson
    {
        public int shellIndex;
        public Vector3 rotationAxis = Vector3.up;
        public float rotationSpeed;
    }

    [Serializable]
    public sealed class BoosterConfigJson
    {
        public string type;
        public int count;
    }

    [Serializable]
    public sealed class ShieldLayerConfigJson
    {
        public string shieldLayerId;
        public string prefabId;
        public string shieldType;
        public Vector3 localPosition;
        public Vector3 localEulerAngles;
        public RotationConfigJson rotation;
    }

    [Serializable]
    public sealed class HiddenItemConfigJson
    {
        public string hiddenItemId;
        public string itemType;
        public string prefabId;
        public int count;
        public int coinReward;
        public Vector3 localPosition;
        public Vector3 localEulerAngles;
        public RotationConfigJson rotation;
    }

    [Serializable]
    public sealed class RotationConfigJson
    {
        public Vector3 angularVelocity;
    }
}
