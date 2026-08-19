using System;
using UnityEngine;

namespace PearlGem.MapBaker
{
    [Serializable]
    public class BallLayoutEntry
    {
        public Vector3 localPosition;
        public string hexColor;
        public int gradientPresetIndex = -1;
        public int shellIndex;
        public int patchId;
    }
}
