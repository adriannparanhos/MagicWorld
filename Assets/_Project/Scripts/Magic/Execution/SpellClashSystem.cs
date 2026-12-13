using System.Collections.Generic;
using Fusion;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Interface comum para projéteis que participam de Spell Clash e Parry Arcano (LMB Fireball e Trias).
    /// </summary>
    public interface IClashableProjectile
    {
        int ProjectileId { get; }
        int PowerLevel { get; }
        CombatantIdentity OwnerIdentity { get; }
        PlayerRef CasterRef { get; }
        Vector3 CurrentPosition { get; }
        Vector3 CurrentVelocity { get; }
        bool IsClashActive { get; }

        void ReducePowerFromClash(int newPowerLevel, float damageRatio);
        void ShatterFromClash(Vector3 clashPoint);
        void ApplyParryReflect(Vector3 newDirection, CombatantIdentity newOwner, PlayerRef newCasterRef, float speedMult = 1.30f, int powerBonus = 1);
    }

    public sealed class ActiveFluxBeamRecord
    {
        public int BeamId;
        public CombatantIdentity Owner;
        public int PowerLevel;
        public Vector3 Origin;
        public Vector3 Direction;
        public float MaxRange;
        public Color BeamColor;
        public float PushProgress; // -1..+1 deslocamento da esfera de choque
    }

    /// <summary>
    /// Sistema central de Colisão de Magias no Ar (Spell Clash) e Disputa de Feixes (Flux x Flux):
    /// - Calcula PowerLevel (LMB=1, 1 círculo=2, 2 círculos=4, 3 círculos=6).
    /// - Resolve choques Projétil x Projétil (anulação mútua ou vitória do mais forte com redução de poder).
    /// - Resolve disputa de feixes Flux x Flux com Esfera de Choque vibrante empurrada pelo feixe mais forte.
    /// - Usa exclusivamente MaterialPropertyBlock (Flyweight) para os VFX de onda de choque e esfera de disputa.
    /// </summary>
    public static class SpellClashSystem
    {
        private static readonly Dictionary<int, IClashableProjectile> ActiveProjectiles = new Dictionary<int, IClashableProjectile>();
        private static readonly List<ActiveFluxBeamRecord> ActiveBeams = new List<ActiveFluxBeamRecord>();
        private static int _nextProjectileId = 1000;
        private static GameObject _beamClashSphere;
        private static float _beamClashSphereLastTouchTime;

        public static int TotalClashesResolved { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveProjectiles.Clear();
            ActiveBeams.Clear();
            _nextProjectileId = 1000;
            _beamClashSphere = null;
            TotalClashesResolved = 0;
        }

        public static int ComputePowerLevel(SpellBlueprint bp)
        {
            if (bp == null || bp.IsEmpty) return 1;
            int count = bp.circles.Count;
            if (count >= 3) return 6;
            if (count == 2) return 4;
            return 2;
        }

        public static int AllocateProjectileId(int preferredSeed = 0)
        {
            int id = preferredSeed > 0 ? preferredSeed : ++_nextProjectileId;
            while (ActiveProjectiles.ContainsKey(id)) id = ++_nextProjectileId;
            return id;
        }

        public static void RegisterProjectile(IClashableProjectile proj)
        {
            if (proj == null) return;
            ActiveProjectiles[proj.ProjectileId] = proj;
        }

        public static void UnregisterProjectile(IClashableProjectile proj)
        {
            if (proj == null) return;
            ActiveProjectiles.Remove(proj.ProjectileId);
        }

        public static IClashableProjectile FindProjectile(int projectileId)
        {
            return ActiveProjectiles.TryGetValue(projectileId, out IClashableProjectile p) ? p : null;
        }

        /// <summary>
        /// Resolve o choque entre dois projéteis inimigos (casterA != casterB).
        /// Retorna true se o clash foi processado.
        /// </summary>
        public static bool TryResolveProjectileClash(IClashableProjectile a, IClashableProjectile b)
        {
            if (a == null || b == null || a == b) return false;
            if (!a.IsClashActive || !b.IsClashActive) return false;

            // Ignora projéteis do mesmo conjurador
            if (a.OwnerIdentity != null && b.OwnerIdentity != null && a.OwnerIdentity == b.OwnerIdentity)
                return false;
            if (a.CasterRef != PlayerRef.None && b.CasterRef != PlayerRef.None && a.CasterRef == b.CasterRef)
                return false;

            // Evita resolver o mesmo par duas vezes no mesmo frame (apenas o menor ID resolve)
            if (a.ProjectileId > b.ProjectileId)
                return true;

            Vector3 clashPoint = (a.CurrentPosition + b.CurrentPosition) * 0.5f;
            int powerA = Mathf.Max(1, a.PowerLevel);
            int powerB = Mathf.Max(1, b.PowerLevel);
            float intensity = Mathf.Clamp((powerA + powerB) * 0.35f, 0.8f, 3.0f);

            TotalClashesResolved++;
            BroadcastOrSpawnClashVfx(clashPoint, intensity, a.OwnerIdentity);

            if (powerA == powerB)
            {
                // Poder igual: ambos se anulam com onda de choque
                a.ShatterFromClash(clashPoint);
                b.ShatterFromClash(clashPoint);
                Debug.Log($"[SpellClash] ANULACAO MUTUA (Poder {powerA} vs {powerB}) em {clashPoint}");
            }
            else if (powerA > powerB)
            {
                int remaining = powerA - powerB;
                a.ReducePowerFromClash(remaining, (float)remaining / powerA);
                b.ShatterFromClash(clashPoint);
                Debug.Log($"[SpellClash] Projetil A ({powerA}) venceu B ({powerB}) -> poder restante={remaining}");
            }
            else
            {
                int remaining = powerB - powerA;
                b.ReducePowerFromClash(remaining, (float)remaining / powerB);
                a.ShatterFromClash(clashPoint);
                Debug.Log($"[SpellClash] Projetil B ({powerB}) venceu A ({powerA}) -> poder restante={remaining}");
            }

            return true;
        }

        private static void BroadcastOrSpawnClashVfx(Vector3 point, float intensity, CombatantIdentity owner)
        {
            NetworkSpellCaster caster = owner != null ? owner.GetComponent<NetworkSpellCaster>() : null;
            if (caster != null && caster.Object != null && caster.Object.IsValid && caster.Runner != null && caster.Runner.IsRunning)
            {
                caster.RPC_SpawnSpellClash(point, intensity);
            }
            else
            {
                SpawnSpellClashLocal(point, intensity);
            }
        }

        /// <summary>
        /// Onda de choque expansiva sincronizada (VFX Flyweight + áudio + empurrão leve em jogadores muito próximos).
        /// </summary>
        public static void SpawnSpellClashLocal(Vector3 point, float intensity)
        {
            float scale = Mathf.Clamp(intensity, 0.8f, 3.0f);
            Color clashColor = new Color(0.95f, 0.92f, 1.0f, 1f);
            Color hdrGlow = new Color(2.2f, 1.9f, 2.5f, 1f);

            // Anel expansivo Flyweight
            GameObject ringGo = new GameObject("SpellClashShockwave");
            ringGo.transform.position = point;
            LineRenderer lr = ringGo.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 32;
            lr.positionCount = segs;
            lr.startWidth = 0.24f * scale;
            lr.endWidth = 0.24f * scale;
            lr.numCapVertices = 0;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = clashColor;
            lr.endColor = clashColor;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, clashColor, hdrGlow);
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
            }
            ringGo.AddComponent<ExpandingShockwave>().Configure(0.4f, 3.4f * scale, 0.35f, fadeRenderer: false);
            Object.Destroy(ringGo, 0.42f);

            ArcaneCombatUtils.SpawnBurst(point, 2.6f * scale, clashColor, null);
            SpellAudioLibrary.PlayImpact(ElementalFusionResolver.GetBaseProfile(MagicElement.Lux), point);

            // Empurrão leve em jogadores muito próximos (< 4.5m)
            Collider[] hits = Physics.OverlapSphere(point, 4.5f);
            for (int i = 0; i < hits.Length; i++)
            {
                NetworkMagePlayer mage = hits[i].GetComponentInParent<NetworkMagePlayer>();
                if (mage != null && (!NetworkAuthorityContext.IsOnline || (mage.Object != null && mage.Object.IsValid && mage.HasStateAuthority)))
                {
                    Vector3 push = (mage.transform.position - point);
                    push.y = 0.35f;
                    if (push.sqrMagnitude > 0.01f)
                        mage.RequestApplyExternalPull(push.normalized * (6.5f * scale));
                }
            }
        }

        // ==================== DISPUTA DE FEIXES (FLUX x FLUX) ====================

        public static void RegisterFluxBeam(ActiveFluxBeamRecord beam)
        {
            if (beam != null && !ActiveBeams.Contains(beam))
                ActiveBeams.Add(beam);
        }

        public static void UnregisterFluxBeam(ActiveFluxBeamRecord beam)
        {
            ActiveBeams.Remove(beam);
            if (ActiveBeams.Count < 2 && _beamClashSphere != null)
            {
                Object.Destroy(_beamClashSphere);
                _beamClashSphere = null;
            }
        }

        /// <summary>
        /// Detecta disputa entre dois feixes Flux inimigos em direções opostas e empurra a Esfera de Choque
        /// gradualmente na direção do conjurador mais fraco.
        /// </summary>
        public static bool TryResolveBeamStruggle(ActiveFluxBeamRecord myBeam, float dt, out Vector3 clashPoint)
        {
            clashPoint = Vector3.zero;
            if (myBeam == null) return false;

            for (int i = 0; i < ActiveBeams.Count; i++)
            {
                ActiveFluxBeamRecord other = ActiveBeams[i];
                if (other == null || other == myBeam) continue;
                if (myBeam.Owner != null && other.Owner != null && myBeam.Owner == other.Owner) continue;

                // Feixes precisam apontar em direções aproximadamente opostas
                if (Vector3.Dot(myBeam.Direction, other.Direction) > -0.25f) continue;

                // Encontra o ponto mais próximo entre os dois segmentos de feixe
                float dist = ClosestPointsBetweenLines(
                    myBeam.Origin, myBeam.Direction, myBeam.MaxRange,
                    other.Origin, other.Direction, other.MaxRange,
                    out Vector3 pA, out Vector3 pB);

                if (dist > 2.2f) continue;

                // Empurra a esfera de choque gradualmente para o lado do feixe mais fraco
                float powerDiff = myBeam.PowerLevel - other.PowerLevel;
                myBeam.PushProgress = Mathf.Clamp(myBeam.PushProgress + powerDiff * dt * 0.22f, -0.75f, 0.75f);

                Vector3 mid = (pA + pB) * 0.5f;
                Vector3 axis = (other.Origin - myBeam.Origin);
                float halfSpan = Mathf.Max(1f, axis.magnitude * 0.45f);
                Vector3 axisDir = axis.sqrMagnitude > 0.01f ? axis.normalized : myBeam.Direction;
                clashPoint = mid + axisDir * (myBeam.PushProgress * halfSpan);

                UpdateBeamClashSphereVisual(clashPoint, Color.Lerp(myBeam.BeamColor, other.BeamColor, 0.5f));
                return true;
            }

            if (_beamClashSphere != null && Time.time - _beamClashSphereLastTouchTime > 0.15f)
            {
                Object.Destroy(_beamClashSphere);
                _beamClashSphere = null;
            }
            return false;
        }

        private static void UpdateBeamClashSphereVisual(Vector3 pos, Color tint)
        {
            _beamClashSphereLastTouchTime = Time.time;
            if (_beamClashSphere == null)
            {
                _beamClashSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _beamClashSphere.name = "FluxBeamClashSphere";
                Collider c = _beamClashSphere.GetComponent<Collider>();
                if (c != null) Object.Destroy(c);
                Renderer r = _beamClashSphere.GetComponent<Renderer>();
                if (r != null) r.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            }

            _beamClashSphere.transform.position = pos;
            float pulse = 1.45f + Mathf.Sin(Time.time * 32f) * 0.28f;
            _beamClashSphere.transform.localScale = Vector3.one * pulse;
            Renderer rend = _beamClashSphere.GetComponent<Renderer>();
            if (rend != null)
            {
                Color hdr = new Color(Mathf.Clamp(tint.r * 2.2f, 0.6f, 2.4f), Mathf.Clamp(tint.g * 2.2f, 0.6f, 2.4f), Mathf.Clamp(tint.b * 2.2f, 0.6f, 2.4f), 0.9f);
                SpellElementFlyweight.ApplyColorWithPropertyBlock(rend, hdr, hdr);
            }
        }

        private static float ClosestPointsBetweenLines(
            Vector3 o1, Vector3 d1, float len1,
            Vector3 o2, Vector3 d2, float len2,
            out Vector3 p1, out Vector3 p2)
        {
            Vector3 r = o1 - o2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);
            float c = Vector3.Dot(d1, r);
            float b = Vector3.Dot(d1, d2);
            float denom = a * e - b * b;

            float s = denom > 0.0001f ? Mathf.Clamp((b * f - c * e) / denom, 0.5f, len1) : len1 * 0.5f;
            float t = Mathf.Clamp((b * s + f) / Mathf.Max(0.0001f, e), 0.5f, len2);

            p1 = o1 + d1 * s;
            p2 = o2 + d2 * t;
            return Vector3.Distance(p1, p2);
        }
    }
}
