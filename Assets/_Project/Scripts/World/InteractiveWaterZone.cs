using System.Collections.Generic;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.Execution;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.World
{
    /// <summary>
    /// Lago/Rio Cristalino Interativo de MagicWorld:
    /// - Aplica status Wet continuo em qualquer combatente que entrar na agua;
    /// - Conduz Relampago em Cadeia (Fulgur) por todo o corpo d'agua com arcos eletricos + Stun 1.4s;
    /// - Congela em uma Plataforma/Ponte de Gelo SOLIDA transitavel (Frozen) ao ser atingido por Glacies
    ///   (amplifica knockback de Ventus em 1.8x e reflete feixes de Lux via Vector3.Reflect!);
    /// - Derrete de volta para agua ao contato com Ignis / Vulcan!
    /// - 100% MaterialPropertyBlock sobre materiais compartilhados (ZERO material cloning).
    /// </summary>
    public sealed class InteractiveWaterZone : MonoBehaviour
    {
        public static readonly List<InteractiveWaterZone> AllZones = new List<InteractiveWaterZone>();

        [SerializeField] private float waterRadius = 13.5f;
        [SerializeField] private float waterLevelY = 6.95f;

        private static readonly int ElectricIntensityId = Shader.PropertyToID("_ElectricIntensity");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static MaterialPropertyBlock _mpb;

        private static Material _sharedIceBridgeMat;
        private Renderer _waterSurfaceRenderer;
        private float _electricChargeTimer;
        private float _wetTickTimer;

        private readonly List<GameObject> _frozenPlatforms = new List<GameObject>();

        public Vector3 Center => transform.position;
        public float Radius => waterRadius;

        public void Configure(Vector3 centerPos, float radius, Renderer waterRenderer = null)
        {
            transform.position = centerPos;
            waterRadius = Mathf.Max(4f, radius);
            waterLevelY = centerPos.y;
            _waterSurfaceRenderer = waterRenderer;
        }

        private void OnEnable()
        {
            if (!AllZones.Contains(this)) AllZones.Add(this);
        }

        private void OnDisable()
        {
            AllZones.Remove(this);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            // 1. Atualiza brilho eletrico na superficie da agua via MaterialPropertyBlock
            if (_electricChargeTimer > 0f)
            {
                _electricChargeTimer = Mathf.Max(0f, _electricChargeTimer - dt);
                ApplyElectricWaterGlow(_electricChargeTimer > 0f ? Mathf.Clamp01(_electricChargeTimer) * 1.8f : 0f);
            }

            // 2. Aplica status Molhado (Wet) em qualquer combatente dentro do lago/rio
            _wetTickTimer -= dt;
            if (_wetTickTimer <= 0f)
            {
                _wetTickTimer = 0.45f;
                ApplyWetToCombatantsInWater();
            }
        }

        private void ApplyWetToCombatantsInWater()
        {
            float rSqr = waterRadius * waterRadius;
            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p == null) continue;
                Vector3 d = p.transform.position - transform.position;
                float horizSqr = d.x * d.x + d.z * d.z;
                if (horizSqr <= rSqr && Mathf.Abs(p.transform.position.y - waterLevelY) <= 2.4f)
                {
                    if (!p.IsStandingOnFrozenSurface)
                    {
                        NetworkCombatant nc = p.GetComponent<NetworkCombatant>();
                        if (nc != null && nc.HasStateAuthority) nc.RequestApplyWet(4.0f);
                        ElementalStatusTracker tr = p.GetComponent<ElementalStatusTracker>() ?? p.gameObject.AddComponent<ElementalStatusTracker>();
                        tr.ApplyWet(4.0f);
                    }
                }
            }
        }

        public bool ContainsHorizontal(Vector3 worldPos, float extraMargin = 2.0f)
        {
            float dx = worldPos.x - transform.position.x;
            float dz = worldPos.z - transform.position.z;
            float r = waterRadius + Mathf.Min(extraMargin, 4.5f);
            return dx * dx + dz * dz <= r * r && Mathf.Abs(worldPos.y - waterLevelY) <= 5.5f;
        }

        /// <summary>
        /// Processa reacoes quimicas de magias na agua: Fulgur (Cadeia Eletrica + Stun), Glacies (Ponte de Gelo Solida), Ignis (Derrete).
        /// </summary>
        public void HandleElementalContact(Vector3 hitPos, float radius, ResolvedElementProfile prof, CombatantIdentity owner)
        {
            if (prof == null || !ContainsHorizontal(hitPos, Mathf.Min(radius, 4.0f))) return;

            bool isIce = prof.FreezesTarget || prof.CreatesIce || prof.Fusion == ElementalFusion.Glacies || prof.Cataclysm == TripleCataclysm.Aurora;
            bool isElectric = prof.ChainLightning || prof.Fusion == ElementalFusion.Fulgur;
            bool isFire = prof.BaseElement == MagicElement.Ignis || prof.CreatesMagma || prof.Fusion == ElementalFusion.Vulcan || prof.Fusion == ElementalFusion.Inferna;

            if (isIce)
            {
                // Mantém a ponte de gelo contida dentro da área do lago
                Vector2 relXZ = new Vector2(hitPos.x - transform.position.x, hitPos.z - transform.position.z);
                float maxOff = Mathf.Max(0.5f, waterRadius - 2.0f);
                if (relXZ.magnitude > maxOff) relXZ = relXZ.normalized * maxOff;
                Vector3 clampedSurface = new Vector3(transform.position.x + relXZ.x, waterLevelY + 0.04f, transform.position.z + relXZ.y);
                SpawnWalkableIcePlatform(clampedSurface, Mathf.Clamp(radius * 0.72f, 2.8f, 7.5f), duration: 18f);
            }
            else if (isElectric)
            {
                ConductChainLightningAcrossWater(hitPos, prof, owner);
            }
            else if (isFire)
            {
                MeltIcePlatformsNear(hitPos, radius + 2.5f);
            }
        }

        public void SpawnWalkableIcePlatform(Vector3 surfacePos, float platformRadius, float duration = 18f)
        {
            if (_sharedIceBridgeMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedCrystalSpell") ?? Shader.Find("Universal Render Pipeline/Lit");
                _sharedIceBridgeMat = new Material(sh) { name = "MAT_SharedFrozenWaterBridge" };
            }

            // Nome contem "FrozenIcePlatform" -> VoxelSurfaceStateManager.IsReflectiveSurfaceAt retorna TRUE automaticamente para Lux (Vector3.Reflect)!
            // CRÍTICO: PrimitiveType.Cylinder traz CapsuleCollider que, com scale X/Z grande, vira uma ESFERA GIGANTE de 19m que arremessa jogadores!
            // Substituímos imediatamente por um MeshCollider convexo fino (0.22m reais de altura)!
            GameObject ice = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ice.name = "FrozenIcePlatform_WaterBridge";
            Collider defaultCol = ice.GetComponent<Collider>();
            if (defaultCol != null) DestroyImmediate(defaultCol);
            ice.transform.position = surfacePos;
            ice.transform.localScale = new Vector3(platformRadius * 2f, 0.14f, platformRadius * 2f);
            MeshCollider flatMc = ice.AddComponent<MeshCollider>();
            flatMc.convex = true;

            MeshRenderer mr = ice.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = _sharedIceBridgeMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                mr.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, new Color(0.68f, 0.94f, 1.0f, 1f));
                _mpb.SetColor(RimColorId, new Color(1.4f, 2.6f, 3.2f, 1f));
                _mpb.SetFloat(AlphaId, 0.86f);
                mr.SetPropertyBlock(_mpb);
            }

            // Marca a grade de superficie como Frozen para deslize + 1.8x knockback de Ventus!
            VoxelSurfaceStateManager.EnsureInstance().ApplyElementToSurface(surfacePos, platformRadius, MagicElement.Aqua, default, ElementalFusion.Glacies);

            _frozenPlatforms.Add(ice);
            Destroy(ice, duration);
        }

        private void MeltIcePlatformsNear(Vector3 pos, float radius)
        {
            float rSqr = radius * radius;
            for (int i = _frozenPlatforms.Count - 1; i >= 0; i--)
            {
                GameObject p = _frozenPlatforms[i];
                if (p == null) { _frozenPlatforms.RemoveAt(i); continue; }
                if ((p.transform.position - pos).sqrMagnitude <= rSqr)
                {
                    FlammableTreeVisual.SpawnNebulaSteamCloud(p.transform.position + Vector3.up * 0.5f);
                    Destroy(p);
                    _frozenPlatforms.RemoveAt(i);
                }
            }
        }

        private void ConductChainLightningAcrossWater(Vector3 hitPos, ResolvedElementProfile prof, CombatantIdentity owner)
        {
            _electricChargeTimer = 1.6f;
            ApplyElectricWaterGlow(1.8f);

            // Visuais de arcos eletricos saltando pela superficie da agua (100% locais)
            Vector3 prevArc = new Vector3(hitPos.x, waterLevelY + 0.35f, hitPos.z);
            Collider[] hits = Physics.OverlapSphere(transform.position, waterRadius + 1.5f, ~0, QueryTriggerInteraction.Collide);
            HashSet<int> shocked = new HashSet<int>();

            bool isAuthoritative = owner == null || !NetworkAuthorityContext.IsOnline || NetworkAuthorityContext.IsAuthoritative;
            if (owner != null)
            {
                var no = owner.GetComponent<Fusion.NetworkObject>();
                if (no != null && no.IsValid) isAuthoritative = no.HasStateAuthority;
            }

            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity cid = hits[i] != null ? hits[i].GetComponentInParent<CombatantIdentity>() : null;
                if (cid == null || cid == owner) continue;
                if (!shocked.Add(cid.gameObject.GetHashCode())) continue;
                if (!ContainsHorizontal(cid.transform.position, 1.5f)) continue;

                Vector3 targetPt = cid.transform.position + Vector3.up * 0.9f;
                SpawnElectricWaterArc(prevArc, targetPt);
                prevArc = targetPt;

                if (isAuthoritative)
                {
                    NetworkMagePlayer mage = cid.GetComponent<NetworkMagePlayer>();
                    if (mage != null) mage.RequestApplyStun(1.4f);

                    ElementalStatusTracker tr = cid.GetComponent<ElementalStatusTracker>() ?? cid.gameObject.AddComponent<ElementalStatusTracker>();
                    tr.ApplyStun(1.4f);
                    tr.RecordReaction("WaterChainLightning");

                    NetworkCombatant nc = cid.GetComponent<NetworkCombatant>();
                    float dmg = (prof != null ? prof.BaseDamage : 24f) * 0.65f;
                    if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
                    {
                        nc.RPC_TakeDamage(dmg, default, targetPt);
                    }
                    else
                    {
                        HealthComponent hp = cid.GetComponent<HealthComponent>();
                        hp?.TakeDamage(new DamageContext(owner != null ? owner.PlayerId : "WaterLightning", owner != null ? owner.TeamId : TeamId.None, dmg, targetPt, "FulgurWaterChain"));
                    }
                }
            }

            // Sempre gera 3 arcos esteticos na superficie da agua para feedback visual imediato
            for (int a = 0; a < 3; a++)
            {
                float ang = (a / 3f) * Mathf.PI * 2f + Random.Range(-0.4f, 0.4f);
                Vector3 endPt = new Vector3(transform.position.x + Mathf.Cos(ang) * waterRadius * 0.72f, waterLevelY + 0.3f, transform.position.z + Mathf.Sin(ang) * waterRadius * 0.72f);
                SpawnElectricWaterArc(new Vector3(hitPos.x, waterLevelY + 0.35f, hitPos.z), endPt);
            }
        }

        private static void SpawnElectricWaterArc(Vector3 a, Vector3 b)
        {
            GameObject go = new GameObject("WaterChainLightningArc");
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            const int pts = 9;
            lr.positionCount = pts;
            lr.startWidth = 0.16f;
            lr.endWidth = 0.08f;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            Color col = new Color(0.55f, 0.92f, 1.0f, 1f);
            lr.startColor = Color.white;
            lr.endColor = col;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, col, new Color(1.4f, 2.8f, 4.2f, 1f));

            for (int i = 0; i < pts; i++)
            {
                float t = i / (float)(pts - 1);
                Vector3 p = Vector3.Lerp(a, b, t);
                if (i > 0 && i < pts - 1)
                    p += new Vector3(Random.Range(-0.65f, 0.65f), Random.Range(0.05f, 0.65f), Random.Range(-0.65f, 0.65f));
                lr.SetPosition(i, p);
            }
            Destroy(go, 0.38f);
        }

        private void ApplyElectricWaterGlow(float intensity)
        {
            if (_waterSurfaceRenderer == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _waterSurfaceRenderer.GetPropertyBlock(_mpb);
            _mpb.SetFloat(ElectricIntensityId, intensity);
            _waterSurfaceRenderer.SetPropertyBlock(_mpb);
        }
    }
}
