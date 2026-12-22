using System.Collections.Generic;
using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Registro central de ElementVisualProfile com busca O(1) por MagicElement (7 base) e ElementalFusion (21 fusões).
    /// </summary>
    [CreateAssetMenu(fileName = "ElementVisualDatabase", menuName = "MagicWorld/VFX/Element Visual Database")]
    public sealed class ElementVisualDatabase : ScriptableObject
    {
        public List<ElementVisualProfile> profiles = new List<ElementVisualProfile>();

        private Dictionary<MagicElement, ElementVisualProfile> _baseLookup;
        private Dictionary<ElementalFusion, ElementVisualProfile> _fusionLookup;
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
            if (_baseLookup == null)
                _baseLookup = new Dictionary<MagicElement, ElementVisualProfile>(8);
            else
                _baseLookup.Clear();

            if (_fusionLookup == null)
                _fusionLookup = new Dictionary<ElementalFusion, ElementVisualProfile>(24);
            else
                _fusionLookup.Clear();

            if (profiles == null) return;
            for (int i = 0; i < profiles.Count; i++)
            {
                ElementVisualProfile p = profiles[i];
                if (p == null) continue;

                if (p.IsFusionProfile)
                    _fusionLookup[p.fusionType] = p;
                else if (p.elementType != MagicElement.None)
                    _baseLookup[p.elementType] = p;
            }
        }

        public ElementVisualProfile GetProfile(MagicElement element)
        {
            if (_baseLookup == null || (_baseLookup.Count == 0 && profiles != null && profiles.Count > 0))
                RebuildLookup();

            if (_baseLookup != null && _baseLookup.TryGetValue(element, out ElementVisualProfile found) && found != null)
                return found;

            if (_baseLookup != null && _baseLookup.TryGetValue(MagicElement.Ignis, out ElementVisualProfile ignis) && ignis != null)
                return ignis;

            return profiles != null && profiles.Count > 0 ? profiles[0] : null;
        }

        public ElementVisualProfile GetProfile(ElementalFusion fusion, MagicElement fallbackElement = MagicElement.Ignis)
        {
            if (_fusionLookup == null || (_fusionLookup.Count == 0 && _baseLookup != null && _baseLookup.Count == 0 && profiles != null && profiles.Count > 0))
                RebuildLookup();

            if (fusion != ElementalFusion.None && _fusionLookup != null && _fusionLookup.TryGetValue(fusion, out ElementVisualProfile found) && found != null)
                return found;

            return GetProfile(fallbackElement != MagicElement.None ? fallbackElement : MagicElement.Ignis);
        }

        public ElementVisualProfile GetProfile(ResolvedElementProfile resolved)
        {
            if (resolved == null)
                return GetProfile(MagicElement.Ignis);

            if (resolved.IsFusion && resolved.Fusion != ElementalFusion.None)
                return GetProfile(resolved.Fusion, resolved.BaseElement);

            return GetProfile(resolved.BaseElement != MagicElement.None ? resolved.BaseElement : MagicElement.Ignis);
        }
    }
}
