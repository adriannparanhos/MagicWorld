using MagicWorld.Audio;
using MagicWorld.Core;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.Spells.Compositional
{
    public sealed class CompositionalMeteorShower : MonoBehaviour
    {
        private CompositionalSpellRecipe _recipe;
        private CombatantIdentity _owner;
        private Material _baseMaterial;
        private AudioClip _whooshClip;
        private AudioClip _impactClip;
        private AudioClip _explosionClip;

        private float _elapsed;
        private float _spawnTimer;
        private float _spawnInterval;
        private int _index;

        public static void Spawn(
            Vector3 center,
            CompositionalSpellRecipe recipe,
            CombatantIdentity owner,
            Material baseMaterial,
            AudioClip whooshClip,
            AudioClip impactClip,
            AudioClip explosionClip)
        {
            GameObject go = new GameObject($"MeteorShower_{recipe.displayName}");
            go.transform.position = center;

            CompositionalMeteorShower shower = go.AddComponent<CompositionalMeteorShower>();
            shower._recipe = recipe;
            shower._owner = owner;
            shower._baseMaterial = baseMaterial;
            shower._whooshClip = whooshClip;
            shower._impactClip = impactClip;
            shower._explosionClip = explosionClip;
            shower._spawnInterval = recipe.HasModifier(CompositionalModifier.Triple) ? 0.25f : 0.45f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _elapsed += dt;
            if (_elapsed >= _recipe.duration)
            {
                Destroy(gameObject);
                return;
            }

            _spawnTimer -= dt;
            if (_spawnTimer <= 0f)
            {
                _spawnTimer = _spawnInterval;
                SpawnMeteor();
            }
        }

        private void SpawnMeteor()
        {
            _index++;
            float spread = Mathf.Clamp(_recipe.radius, 3f, 8f);
            float ox = Mathf.Sin(_index * 2.3f) * spread;
            float oz = Mathf.Cos(_index * 1.7f) * spread;
            Vector3 spawnPos = new Vector3(transform.position.x + ox, 15f, transform.position.z + oz);

            float scale = _recipe.HasModifier(CompositionalModifier.Giant) ? 1.85f : 0.95f;
            Color col = _recipe.GetElementColor();

            GameObject meteor = ProceduralShapeFactory.CreateShape(
                "sphere", spawnPos, Vector3.one * scale, col, useGravity: true, isSolid: false, _baseMaterial);
            meteor.name = $"Meteor_{_index}";
            ProceduralShapeFactory.AttachProceduralVfx(meteor, _recipe.GetVfxType(), col);

            CompositionalProjectile proj = meteor.AddComponent<CompositionalProjectile>();
            proj.Initialize(_recipe, new Vector3(0f, -15f, 0f), _owner, _baseMaterial, _impactClip, _explosionClip, useGravity: true);

            AudioController.PlayClip3D(_whooshClip, spawnPos, 0.7f);
        }
    }
}
