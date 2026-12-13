using UnityEngine;

namespace MagicWorld.Spells.Modular
{
    public sealed class MagicBarrierBehaviour : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private float _timeRemaining;

        public static MagicBarrierBehaviour Spawn(
            Vector3 position,
            Quaternion rotation,
            SpellBlueprint blueprint,
            SpellStats stats,
            Material vfxMaterial)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = $"Barrier_{blueprint.spellName}";
            wall.transform.SetPositionAndRotation(position, rotation);
            wall.transform.localScale = new Vector3(Mathf.Clamp(stats.Radius * 1.6f, 3.2f, 7f), 3.0f, 0.45f);

            MeshRenderer mr = wall.GetComponent<MeshRenderer>();
            if (vfxMaterial != null) mr.sharedMaterial = vfxMaterial;

            Color col = blueprint.ResolveColor();
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor(BaseColorId, col);
            mpb.SetColor(EmissionColorId, col * 1.4f);
            mr.SetPropertyBlock(mpb);

            MagicBarrierBehaviour barrier = wall.AddComponent<MagicBarrierBehaviour>();
            barrier._timeRemaining = stats.Duration;
            return barrier;
        }

        private void Update()
        {
            _timeRemaining -= Time.deltaTime;
            if (_timeRemaining <= 0f)
            {
                Destroy(gameObject);
            }
        }
    }
}
