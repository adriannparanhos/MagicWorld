using UnityEngine;
using UnityEngine.VFX;

namespace MagicWorld.Magic.Execution
{
    public static class PentaVerticalBeamVfxBinder
    {
        private const string ResourcePath = "VFX/PF_VFX_VerticalBeam";
        private static GameObject cachedPrefab;

        public static GameObject TrySpawnUnder(Transform parent, float beamWidth)
        {
            GameObject prefab = LoadPrefab();
            if (prefab == null || parent == null)
            {
                return null;
            }

            GameObject instance = Object.Instantiate(prefab, parent);
            instance.name = "VFX_VerticalBeamInstance";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            float horizontalScale = Mathf.Clamp(beamWidth * 0.28f, 0.55f, 1.5f);
            instance.transform.localScale = new Vector3(horizontalScale, 1f, horizontalScale);

            VisualEffect vfx = instance.GetComponentInChildren<VisualEffect>();
            if (vfx != null)
            {
                vfx.Reinit();
                vfx.Play();
            }

            return instance;
        }

        private static GameObject LoadPrefab()
        {
            if (cachedPrefab == null)
            {
                cachedPrefab = Resources.Load<GameObject>(ResourcePath);
            }

            return cachedPrefab;
        }
    }
}