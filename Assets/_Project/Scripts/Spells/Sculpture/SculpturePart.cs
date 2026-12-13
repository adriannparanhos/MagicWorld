using System;

namespace MagicWorld.Spells.Sculpture
{
    [Serializable]
    public sealed class SculpturePart
    {
        public string shape = "cube";
        public float px;
        public float py;
        public float pz;
        public float rx;
        public float ry;
        public float rz;
        public float sx = 1f;
        public float sy = 1f;
        public float sz = 1f;
        public string hexColor = "#CCCCCC";
        public bool emissive;

        public SculpturePart Clone()
        {
            return new SculpturePart
            {
                shape = shape,
                px = px, py = py, pz = pz,
                rx = rx, ry = ry, rz = rz,
                sx = sx, sy = sy, sz = sz,
                hexColor = hexColor,
                emissive = emissive
            };
        }
    }
}
