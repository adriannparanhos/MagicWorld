using UnityEngine;

namespace MagicWorld.Core
{
    public readonly struct SpellCastRequest
    {
        public int SpellIndex { get; }
        public Vector3 Origin { get; }
        public Vector3 Direction { get; }
        public double Timestamp { get; }

        public SpellCastRequest(int spellIndex, Vector3 origin, Vector3 direction, double timestamp)
        {
            SpellIndex = spellIndex;
            Origin = origin;
            Direction = direction;
            Timestamp = timestamp;
        }
    }
}
