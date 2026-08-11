using System.Collections.Generic;
using UnityEngine;

namespace PearlGem.MapBaker
{
    [CreateAssetMenu(fileName = "BakedPearlLevel", menuName = "Pearl Gem/Baked Pearl Level")]
    public sealed class BakedPearlLevel : ScriptableObject
    {
        public string levelName = "Baked Level";
        public Vector3 sourceBoundsSize;
        public float pearlSpacing;
        public int layerCount;
        public List<BallLayoutEntry> pearls = new List<BallLayoutEntry>();
    }
}
