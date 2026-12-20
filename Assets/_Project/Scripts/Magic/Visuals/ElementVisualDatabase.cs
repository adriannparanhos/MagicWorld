using System.Collections.Generic;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Registro central de ElementVisualProfile com busca O(1) por MagicElement.
    /// </summary>
    [CreateAssetMenu(fileName = "ElementVisualDatabase", menuName = "MagicWorld/VFX/Element Visual Database")]
    public sealed class ElementVisualDatabase : ScriptableObject
    {
        public List<ElementVisualProfile> profiles = new List<ElementVisualProfile>();

        private Dictionary<MagicElement, ElementVisualProfile> _lookup;
        private static ElementVisualDatabase _cached;

        public static ElementVisualDatabase Load()
        {
            if (_cached != null) return _cached;

            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            if (lib != null && lib.elementVisualDatabase != null)
            {
                _cached = lib.elementVisualDatabase;
                return _cached;
            }

            _cached = Resources.Load<ElementVisualDatabase>("VFX/ElementVisualDatabase");
            return _cached;
        }

        public static void ClearCache() => _cached = null;

        private void OnEnable()
        {
            RebuildLookup();
        }

        private void OnValidate()
        {
            RebuildLookup();
        }

        public void RebuildLookup()
        {
            if (_lookup == null)
                _lookup = new Dictionary<MagicElement, ElementVisualProfile>(8);
            else
                _lookup.Clear();

            if (profiles == null) return;
            for (int i = 0; i < profiles.Count; i++)
            {
                ElementVisualProfile p = profiles[i];
                if (p == null) continue;
                _lookup[p.elementType] = p;
            }
        }

        public ElementVisualProfile GetProfile(MagicElement element)
        {
            if (_lookup == null || _lookup.Count == 0)
                RebuildLookup();

            if (_lookup != null && _lookup.TryGetValue(element, out ElementVisualProfile found) && found != null)
                return found;

            if (_lookup != null && _lookup.TryGetValue(MagicElement.Ignis, out ElementVisualProfile ignis) && ignis != null)
                return ignis;

            return profiles != null && profiles.Count > 0 ? profiles[0] : null;
        }
    }
}
