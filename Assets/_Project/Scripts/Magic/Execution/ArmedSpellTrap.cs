using System.Collections.Generic;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Armadilha de Anel Aberto (Modo Porta):
    /// fixa-se no chão, parede voxel ou diretamente em um inimigo atingido, brilhando até ser detonada por:
    /// 1) Toque de combatente, 2) Colisão com outra magia (SpellCollisionVolume), ou 3) Tecla F do conjurador.
    /// </summary>
    public sealed class ArmedSpellTrap : MonoBehaviour
    {
        public static readonly List<ArmedSpellTrap> ActiveTraps = new List<ArmedSpellTrap>();

        private SpellBlueprint _blueprint;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private Vector3 _storedDirection;
        private float _armedAtTime;
        private bool _detonated;
        private LineRenderer _ringVisual;

        public CombatantIdentity Owner => _owner;
        public bool IsDetonated => _detonated;

        public void Initialize(
            SpellBlueprint blueprint,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            Vector3 direction,
            Transform stickTarget = null)
        {
            _blueprint = blueprint.Clone();
            _blueprint.outerTrigger = OuterRingTrigger.Clavis; // Ao detonar, executa imediatamente!
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _storedDirection = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
            _armedAtTime = Time.time + 0.55f;
            _detonated = false;

            if (stickTarget != null)
            {
                transform.SetParent(stickTarget, true);
            }

            if (!ActiveTraps.Contains(this)) ActiveTraps.Add(this);

            // Collider de gatilho + SpellCollisionVolume (Magia x Magia)
            SphereCollider sc = gameObject.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 2.2f;

            SpellCollisionVolume vol = gameObject.AddComponent<SpellCollisionVolume>();
            vol.Initialize(_blueprint, _profile, _owner, isTrap: true);
            vol.OnSpellCollided += _ => Detonate();

            BuildBrokenRingVisual();
            AttachHovlTrapLoopVfx();
            if (Application.isPlaying) Destroy(gameObject, 25f);
        }

        private void AttachHovlTrapLoopVfx()
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            GameObject loopPrefab = lib != null ? lib.GetTrapLoopPrefab(_profile) : null;
            if (loopPrefab == null) return;

            GameObject vfx = Instantiate(loopPrefab, transform, false);
            vfx.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            vfx.transform.localScale = Vector3.one * 0.85f;
            VfxElementTinter.SanitizeForPvP(vfx);
            VfxElementTinter.ApplyElementTint(vfx, _profile);
        }

        private void OnDestroy()
        {
            ActiveTraps.Remove(this);
        }

        private void Update()
        {
            if (_ringVisual != null)
            {
                transform.Rotate(Vector3.up, 55f * Time.deltaTime, Space.Self);
                float pulse = 1f + Mathf.Sin(Time.time * 6.5f) * 0.08f;
                _ringVisual.transform.localScale = Vector3.one * pulse;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_detonated || Time.time < _armedAtTime) return;
            if (!NetworkAuthorityContext.IsAuthoritative) return;

            CombatantIdentity hitCombatant = other.GetComponentInParent<CombatantIdentity>();
            if (hitCombatant != null && hitCombatant != _owner)
            {
                Detonate();
            }
        }

        public void Detonate()
        {
            if (_detonated) return;
            _detonated = true;
            ActiveTraps.Remove(this);

            Vector3 pos = transform.position;
            SpellAudioLibrary.PlayPortaDetonate(_profile, pos);
            if (_executor != null && _blueprint != null)
            {
                _executor.ExecuteResolvedSpell(_blueprint, _owner, pos, _storedDirection, pos);
            }

            Destroy(gameObject);
        }

        public static int DetonateAllForOwner(CombatantIdentity owner)
        {
            int count = 0;
            for (int i = ActiveTraps.Count - 1; i >= 0; i--)
            {
                ArmedSpellTrap trap = ActiveTraps[i];
                if (trap != null && trap.Owner == owner)
                {
                    trap.Detonate();
                    count++;
                }
            }
            return count;
        }

        private void BuildBrokenRingVisual()
        {
            GameObject vis = new GameObject("PortaTrapRing");
            vis.transform.SetParent(transform, false);
            _ringVisual = vis.AddComponent<LineRenderer>();
            _ringVisual.useWorldSpace = false;
            _ringVisual.loop = false;
            _ringVisual.startWidth = 0.08f;
            _ringVisual.endWidth = 0.08f;
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            _ringVisual.material = new Material(sh);
            Color c = _profile != null ? _profile.EmissiveColor : Color.cyan;
            _ringVisual.startColor = c;
            _ringVisual.endColor = c;

            // Anel aberto (280 graus, deixando abertura visível de modo Porta)
            const int segs = 24;
            _ringVisual.positionCount = segs + 1;
            for (int i = 0; i <= segs; i++)
            {
                float rad = (280f * i / segs) * Mathf.Deg2Rad;
                _ringVisual.SetPosition(i, new Vector3(Mathf.Cos(rad) * 1.45f, 0.15f, Mathf.Sin(rad) * 1.45f));
            }
        }
    }
}
