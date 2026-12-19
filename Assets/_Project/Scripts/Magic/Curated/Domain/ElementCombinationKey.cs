using System;
using System.Collections.Generic;
using System.Text;

namespace MagicWorld.Magic.Curated.Domain
{
    /// <summary>
    /// Chave imutável e normalizada por ordem para combinações de 1 até 3 elementos únicos.
    /// Usa máscara de 7 bits para lookup determinístico O(1) nas 63 combinações possíveis
    /// (7 únicas + 21 duplas + 35 triplas): Ignis + Terra == Terra + Ignis.
    /// </summary>
    public readonly struct ElementCombinationKey : IEquatable<ElementCombinationKey>
    {
        private readonly byte _bitmask;

        public byte Bitmask => _bitmask;
        public bool IsValid => Count >= 1 && Count <= 3;

        public int Count
        {
            get
            {
                int c = 0;
                byte m = _bitmask;
                while (m != 0)
                {
                    c += m & 1;
                    m >>= 1;
                }
                return c;
            }
        }

        private ElementCombinationKey(byte bitmask)
        {
            _bitmask = bitmask;
        }

        public static ElementCombinationKey From(params ElementType[] elements)
        {
            if (elements == null || elements.Length == 0) return default;
            byte mask = 0;
            int added = 0;
            for (int i = 0; i < elements.Length && added < 3; i++)
            {
                byte bit = (byte)(1 << (int)elements[i]);
                if ((mask & bit) == 0)
                {
                    mask |= bit;
                    added++;
                }
            }
            return new ElementCombinationKey(mask);
        }

        public static ElementCombinationKey From(IReadOnlyList<ElementType> elements)
        {
            if (elements == null || elements.Count == 0) return default;
            byte mask = 0;
            int added = 0;
            for (int i = 0; i < elements.Count && added < 3; i++)
            {
                byte bit = (byte)(1 << (int)elements[i]);
                if ((mask & bit) == 0)
                {
                    mask |= bit;
                    added++;
                }
            }
            return new ElementCombinationKey(mask);
        }

        public bool Contains(ElementType element) => (_bitmask & (1 << (int)element)) != 0;

        public bool Equals(ElementCombinationKey other) => _bitmask == other._bitmask;
        public override bool Equals(object obj) => obj is ElementCombinationKey other && Equals(other);
        public override int GetHashCode() => _bitmask;

        public static bool operator ==(ElementCombinationKey left, ElementCombinationKey right) => left._bitmask == right._bitmask;
        public static bool operator !=(ElementCombinationKey left, ElementCombinationKey right) => left._bitmask != right._bitmask;

        public override string ToString()
        {
            if (_bitmask == 0) return "None";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < 7; i++)
            {
                if ((_bitmask & (1 << i)) != 0)
                {
                    if (sb.Length > 0) sb.Append(" + ");
                    sb.Append(((ElementType)i).ToString());
                }
            }
            return sb.ToString();
        }
    }
}
