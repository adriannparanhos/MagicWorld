using System.Collections;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// 7ª Forma — GLADIUS (Lâmina / Corte Elemental) sincronizada em GameMode.Shared:
    /// Ataque elemental de curto/médio alcance à frente do mago com VFX Flyweight (MaterialPropertyBlock):
    /// 1. Ignis: Arco cortante de fogo em meia-lua larga aplicando queimadura (Burn)
    /// 2. Lux: Estocada de lança de luz super rápida que PERFURA escudos (Orbis)
    /// 3. Terra: Martelo pesado esmagando o solo à frente (cratera no VoxelWorld + knock-up)
    /// 4. Ventus: 3 cortes de vento em sequência rápida empurrando o alvo para trás
    /// 5. Aqua: Chicote/lâmina de água de alcance médio aplicando lentidão + empurrão
    /// 6. Umbra: Corte sombrio veloz atravessando o alvo + cegueira/dreno breve
    /// 7. Gravis: Golpe gravitacional pesado puxando inimigos à frente e quebrando postura (root breve)
    /// </summary>
    public sealed class GladiusSlashBehaviour : MonoBehaviour
    {
        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private Vector3 _origin;
        private Vector3 _dir;
        private bool _isOwnerAuthority;

        public int SlashesPerformed { get; private set; }
        public MagicElement Element => _circle != null ? _circle.element : MagicElement.None;

        public void Execute(
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            Vector3 origin,
            Vector3 dir)
        {
            _circle = circle;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _origin = origin;
            _dir = dir.sqrMagnitude > 0.001f ? dir.normalized : (owner != null ? owner.transform.forward : Vector3.forward);
            _isOwnerAuthority = CheckIsOwnerAuthority(owner);

            StartCoroutine(RunGladiusRoutine());
        }

        private IEnumerator RunGladiusRoutine()
        {
            float baseDmg = _profile != null ? _profile.BaseDamage : 26f;
            float modeMult = _circle.effectMode == SpellEffectMode.Fragor ? 1.25f : (_circle.effectMode == SpellEffectMode.Flux ? 1.1f : 0.85f);

            switch (_circle.element)
            {
                case MagicElement.Ignis:
                    // Arco cortante de fogo em meia-lua larga à frente + queimadura
                    PerformCrescentSlash(range: 5.2f, halfAngle: 68f, damage: baseDmg * 1.05f * modeMult, applyBurn: true, pushForce: 4f);
                    break;

                case MagicElement.Lux:
                    // Estocada de lança de luz super rápida que PERFURA escudos (Orbis)
                    PerformLightSpearThrust(range: 8.0f, damage: baseDmg * 1.15f * modeMult);
                    break;

                case MagicElement.Terra:
                    // Martelo pesado esmagando o solo à frente: cratera no VoxelWorld + knock-up
                    PerformTerraHammerSmash(damage: baseDmg * 1.25f * modeMult);
                    break;

                case MagicElement.Ventus:
                    // 3 cortes de vento em sequência rápida empurrando o alvo para trás
                    for (int i = 0; i < 3; i++)
                    {
                        float roll = (i - 1) * 28f;
                        PerformCrescentSlash(range: 5.8f, halfAngle: 52f, damage: baseDmg * 0.45f * modeMult, applyBurn: false, pushForce: 11f, rollDeg: roll);
                        yield return new WaitForSeconds(0.13f);
                    }
                    break;

                case MagicElement.Aqua:
                    // Chicote/lâmina de água de alcance médio aplicando lentidão + empurrão
                    PerformCrescentSlash(range: 6.6f, halfAngle: 45f, damage: baseDmg * 0.95f * modeMult, applyBurn: false, pushForce: 9.5f, applySlow: true);
                    break;

                case MagicElement.Umbra:
                    // Corte sombrio veloz que atravessa o alvo + breve escurecimento/lentidão
                    PerformCrescentSlash(range: 6.2f, halfAngle: 55f, damage: baseDmg * 1.05f * modeMult, applyBurn: false, pushForce: 3f, applyBlindSlow: true);
                    break;

                case MagicElement.Gravis:
                    // Golpe gravitacional pesado puxando inimigos à frente e quebrando postura
                    PerformCrescentSlash(range: 6.0f, halfAngle: 60f, damage: baseDmg * 1.10f * modeMult, applyBurn: false, pushForce: -11f, applyStaggerRoot: true);
                    break;

                default:
                    PerformCrescentSlash(range: 5.2f, halfAngle: 60f, damage: baseDmg * modeMult, applyBurn: false, pushForce: 6f);
                    break;
            }

            Destroy(gameObject, 0.45f);
        }

        private void PerformCrescentSlash(
            float range, float halfAngle, float damage, bool applyBurn, float pushForce,
            float rollDeg = 0f, bool applySlow = false, bool applyBlindSlow = false, bool applyStaggerRoot = false)
        {
            SlashesPerformed++;
            Vector3 pivot = _owner != null ? _owner.transform.position + Vector3.up * 1.25f : _origin;
            SpawnCrescentArcVisual(pivot, _dir, range * 0.82f, halfAngle * 2f, rollDeg);
            SpellAudioLibrary.PlayImpact(_profile, pivot + _dir * (range * 0.5f));

            if (!_isOwnerAuthority) return;

            PlayerRef ownerRef = GetOwnerPlayerRef();
            Collider[] hits = Physics.OverlapSphere(pivot + _dir * (range * 0.45f), range * 0.72f);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;

                Vector3 toTarget = (target.transform.position + Vector3.up * 1.0f) - pivot;
                if (toTarget.magnitude > range) continue;
                if (Vector3.Angle(_dir, toTarget.normalized) > halfAngle + 15f) continue;

                DealDamage(target, damage, target.transform.position + Vector3.up, pierceShield: false);

                NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                if (applyBurn && nc != null)
                    nc.RequestApplyBurn(8.5f, 2.8f, ownerRef, _owner != null ? _owner.PlayerId : "IgnisGladius");
                if (applySlow && tm != null)
                    tm.RequestApplyControlDebuff(0.55f, 0.85f, 2.2f);
                if (applyBlindSlow)
                {
                    if (tm != null) tm.RequestApplyControlDebuff(0.70f, 0.80f, 1.8f);
                    if (nc != null) nc.RequestApplyMpRegenDamp(2.2f);
                }
                if (applyStaggerRoot && tm != null)
                    tm.RequestApplyControlDebuff(0.40f, 0.40f, 1.2f, rootDuration: 0.75f);

                if (Mathf.Abs(pushForce) > 0.1f)
                {
                    Vector3 pushDir = toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : _dir;
                    Vector3 impulse = pushDir * pushForce + Vector3.up * 2.5f;
                    if (tm != null) tm.RequestApplyExternalPull(impulse);
                    PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(impulse);
                }
            }
        }

        private void PerformLightSpearThrust(float range, float damage)
        {
            SlashesPerformed++;
            Vector3 start = _owner != null ? _owner.transform.position + Vector3.up * 1.32f : _origin;
            Vector3 end = start + _dir * range;

            // Lança de luz HDR (LineRenderer Flyweight)
            GameObject spear = new GameObject("LuxGladiusSpear");
            LineRenderer lr = spear.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.positionCount = 2;
            lr.numCapVertices = 0;
            lr.startWidth = 0.34f;
            lr.endWidth = 0.06f;
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = fw.HdrCoreColor;
            lr.endColor = fw.PrimaryColor;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, fw.HdrCoreColor, fw.HdrCoreColor);
            lr.SetPosition(0, start);
            lr.SetPosition(1, end);
            Destroy(spear, 0.24f);

            SpellAudioLibrary.PlayImpact(_profile, start + _dir * 2.5f);
            if (!_isOwnerAuthority) return;

            RaycastHit[] hits = Physics.SphereCastAll(start, 0.65f, _dir, range, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity target = hits[i].collider.GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;
                // Lux + Gladius PERFURA escudos Orbis!
                DealDamage(target, damage, hits[i].point, pierceShield: true);
            }
        }

        private void PerformTerraHammerSmash(float damage)
        {
            SlashesPerformed++;
            Vector3 pivot = _owner != null ? _owner.transform.position : _origin;
            Vector3 flatFwd = new Vector3(_dir.x, 0f, _dir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            Vector3 smashPos = SpellTrap.SnapToGround(pivot + flatFwd.normalized * 3.4f);

            SpellVisualAssembler.SpawnImpactExplosion(_profile, smashPos + Vector3.up * 0.3f, scale: 1.35f, withShockwaveDome: true);
            SpellAudioLibrary.PlayImpact(_profile, smashPos);

            if (!_isOwnerAuthority) return;

            if (_executor != null)
                _executor.ApplyAreaEffectAuthoritative(smashPos, 4.6f, _profile, _owner, damage);

            Collider[] hits = Physics.OverlapSphere(smashPos + Vector3.up * 0.8f, 4.6f);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity target = hits[i].GetComponentInParent<CombatantIdentity>();
                if (target == null || target == _owner) continue;
                NetworkMagePlayer tm = target.GetComponent<NetworkMagePlayer>();
                if (tm != null) tm.RequestApplyExternalPull(Vector3.up * 11.5f);
                PhysicsImpulseReceiver imp = target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(Vector3.up * 11.5f);
            }

            if (VoxelNetworkManager.Instance != null && VoxelNetworkManager.Instance.Object != null && VoxelNetworkManager.Instance.Object.IsValid)
                VoxelNetworkManager.Instance.RequestExplodeRadius(smashPos, 3.0f, 0.35f);
            else
                VoxelWorldManager.Instance?.ExplodeRadius(smashPos, 3.0f, 0.35f);
        }

        private void SpawnCrescentArcVisual(Vector3 pivot, Vector3 forward, float radius, float arcDegrees, float rollDeg)
        {
            SpellElementFlyweight fw = SpellElementFlyweight.Get(_profile);
            GameObject arc = new GameObject($"GladiusArc_{_circle.element}");
            arc.transform.position = pivot;
            arc.transform.rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(0f, 0f, rollDeg);

            LineRenderer lr = arc.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = false;
            const int segs = 22;
            lr.positionCount = segs;
            lr.numCapVertices = 0;
            lr.startWidth = 0.08f;
            lr.endWidth = 0.08f;
            lr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.08f), new Keyframe(0.5f, 0.45f), new Keyframe(1f, 0.08f));
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = fw.PrimaryColor;
            lr.endColor = fw.HdrCoreColor;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, fw.PrimaryColor, fw.HdrCoreColor);

            float halfRad = (arcDegrees * 0.5f) * Mathf.Deg2Rad;
            for (int i = 0; i < segs; i++)
            {
                float a = Mathf.Lerp(-halfRad, halfRad, i / (float)(segs - 1));
                lr.SetPosition(i, new Vector3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius));
            }

            Destroy(arc, 0.28f);
        }

        private void DealDamage(CombatantIdentity target, float damage, Vector3 hitPoint, bool pierceShield)
        {
            if (target == null || damage <= 0f) return;
            NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
            // Lux + Gladius: aplica dano bônus para perfurar escudos Orbis
            float effectiveDmg = pierceShield && nc != null && nc.ActiveShieldHP > 0f
                ? damage + nc.ActiveShieldHP
                : damage;

            if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
            {
                nc.RPC_TakeDamage(effectiveDmg, GetOwnerPlayerRef(), hitPoint);
            }
            else
            {
                HealthComponent hp = target.GetComponent<HealthComponent>();
                if (hp != null)
                {
                    hp.TakeDamage(new DamageContext(
                        _owner != null ? _owner.PlayerId : "Gladius",
                        _owner != null ? _owner.TeamId : TeamId.None,
                        effectiveDmg, hitPoint, _profile != null ? _profile.DialectWord : "Gladius"));
                }
            }
        }

        private bool CheckIsOwnerAuthority(CombatantIdentity owner)
        {
            if (!NetworkAuthorityContext.IsOnline) return true;
            if (owner == null) return NetworkAuthorityContext.IsAuthoritative;
            NetworkObject no = owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return NetworkAuthorityContext.IsAuthoritative;
            return no.HasStateAuthority;
        }

        private PlayerRef GetOwnerPlayerRef()
        {
            if (_owner == null) return PlayerRef.None;
            NetworkObject no = _owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return PlayerRef.None;
            return no.StateAuthority != PlayerRef.None ? no.StateAuthority : no.InputAuthority;
        }
    }
}
