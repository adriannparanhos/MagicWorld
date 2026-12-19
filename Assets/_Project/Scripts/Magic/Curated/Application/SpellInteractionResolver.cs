using System;
using MagicWorld.Combat;
using MagicWorld.Magic.Curated.Domain;
using MagicWorld.Networking;
using MagicWorld.World;
using UnityEngine;

namespace MagicWorld.Magic.Curated.Application
{
    /// <summary>Dados imutáveis mínimos de uma receita de Clash para o Mediator (desacoplado de ScriptableObject).</summary>
    public readonly struct ClashRecipeInfo
    {
        public readonly ClashOutcome Outcome;
        public readonly float ShockwaveRadius;
        public readonly float ShockwaveForce;
        public readonly float ShockwaveDamage;
        public readonly Color ClashColor;
        public readonly GameObject ClashVfxPrefab;

        public ClashRecipeInfo(ClashOutcome outcome, float radius, float force, float damage, Color color, GameObject prefab)
        {
            Outcome = outcome;
            ShockwaveRadius = radius;
            ShockwaveForce = force;
            ShockwaveDamage = damage;
            ClashColor = color;
            ClashVfxPrefab = prefab;
        }
    }

    /// <summary>Provedor de receitas de Clash (Camada 1) injetado no Mediator.</summary>
    public interface ISpellClashRecipeProvider
    {
        bool TryGetClashRecipe(string spellIdA, string spellIdB, out ClashRecipeInfo recipe);
    }

    /// <summary>
    /// Mediator central de Interações Elementais com 3 Camadas de Prioridade:
    /// - Camada 1: Clashes Icônicos (SpellClashRecipe — ex: Buraco Negro + Buraco Branco -> Onda de Choque).
    /// - Camada 2: Regras Sistêmicas por Flags (Corte, Extinção, Derretimento, Gravidade, Reflexão, Condução).
    /// - Camada 3: Interação com o Terreno via ISurfaceReactionReceiver (VoxelSurfaceStateManager).
    /// </summary>
    public sealed class SpellInteractionResolver : MonoBehaviour
    {
        public static SpellInteractionResolver Instance { get; private set; }

        private readonly Collider[] _overlapBuffer = new Collider[48];
        private ISpellClashRecipeProvider _recipeProvider;
        private ISurfaceReactionReceiver _surfaceReceiver;

        // Eventos desacoplados para feedback visual/sonoro (e futuro broadcast RPC no Host)
        public event Action<Vector3, float, Color, GameObject> OnShockwaveFeedback;
        public event Action<Vector3, Color, float> OnSliceFeedback;
        public event Action<Vector3, Vector3, Vector3, Color, float> OnScenarioCutFeedback;
        public event Action<Vector3, float> OnSteamCloudFeedback;
        public event Action<Vector3, Vector3, Color> OnReflectFeedback;
        public event Action<Vector3, Color> OnConductiveBoostFeedback;

        // Contadores de diagnóstico / validação
        public int IconicClashesResolved { get; private set; }
        public int SliceInteractionsResolved { get; private set; }
        public int ScenarioCutsResolved { get; private set; }
        public int ExtinguishInteractionsResolved { get; private set; }
        public int MeltInteractionsResolved { get; private set; }
        public int ReflectInteractionsResolved { get; private set; }
        public int ConductiveAmplificationsResolved { get; private set; }
        public int GravityPulsesApplied { get; private set; }

        public void SetRecipeProvider(ISpellClashRecipeProvider provider) => _recipeProvider = provider;
        public void SetSurfaceReceiver(ISurfaceReactionReceiver receiver) => _surfaceReceiver = receiver;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private ISurfaceReactionReceiver GetSurfaceReceiver()
        {
            if (_surfaceReceiver != null) return _surfaceReceiver;
            _surfaceReceiver = VoxelSurfaceStateManager.EnsureInstance();
            return _surfaceReceiver;
        }

        /// <summary>Resolve colisão entre duas SpellEntity seguindo Camada 1 e Camada 2.</summary>
        public bool ResolveSpellVsSpell(ISpellEntityContext a, ISpellEntityContext b, float deltaTime = 0.02f)
        {
            if (a == null || b == null || ReferenceEquals(a, b)) return false;
            if (a.IsConsumed || b.IsConsumed) return false;
            if (!a.HasAuthority && !b.HasAuthority) return false;

            Vector3 mid = (a.Transform.position + b.Transform.position) * 0.5f;

            // ==================== CAMADA 1: CLASHES ICÔNICOS ====================
            if (_recipeProvider != null && _recipeProvider.TryGetClashRecipe(a.SpellId, b.SpellId, out ClashRecipeInfo recipe))
            {
                ExecuteIconicClash(a, b, recipe, mid);
                return true;
            }

            // ==================== CAMADA 2: REGRAS SISTÊMICAS POR TAGS ====================
            // 1. Reflexão (Reflective vs Projectile / Beam — ex: Prisma / Espelhos de Cristal)
            if (TryResolveReflection(a, b) || TryResolveReflection(b, a))
                return true;

            // 2. Corte (Cutting vs Sliceable ou Barrier/Earth — ex: Feixe de Luz cortando Meteoro ou Muralha ao tocar)
            if (TryResolveCut(a, b, deltaTime) || TryResolveCut(b, a, deltaTime))
                return true;

            // 3. Extinção (Water vs Heat/Burning — ex: Dilúvio apagando Lança-Chamas gerando vapor)
            if (TryResolveExtinguish(a, b, mid) || TryResolveExtinguish(b, a, mid))
                return true;

            // 4. Derretimento (Heat vs Earth/Shield — ex: Lança-Chamas / Rio de Magma derretendo Muralha)
            if (TryResolveMelt(a, b, deltaTime) || TryResolveMelt(b, a, deltaTime))
                return true;

            // 5. Bloqueio físico (Shield vs Projectile não-Piercing)
            if (TryResolveShieldBlock(a, b) || TryResolveShieldBlock(b, a))
                return true;

            return false;
        }

        private void ExecuteIconicClash(ISpellEntityContext a, ISpellEntityContext b, ClashRecipeInfo recipe, Vector3 mid)
        {
            IconicClashesResolved++;
            Debug.Log($"[SpellInteractionResolver] CLASH ICÔNICO: {a.DisplayName} vs {b.DisplayName} -> {recipe.Outcome}");

            if (recipe.Outcome == ClashOutcome.AnnihilateWithShockwave)
            {
                a.ConsumeAndDestroy();
                b.ConsumeAndDestroy();
                ApplyRadialShockwave(mid, recipe.ShockwaveRadius, recipe.ShockwaveForce, recipe.ShockwaveDamage);
                OnShockwaveFeedback?.Invoke(mid, recipe.ShockwaveRadius, recipe.ClashColor, recipe.ClashVfxPrefab);
            }
            else if (recipe.Outcome == ClashOutcome.WinnerDestroysLoser)
            {
                b.ConsumeAndDestroy();
                OnShockwaveFeedback?.Invoke(mid, recipe.ShockwaveRadius * 0.6f, recipe.ClashColor, recipe.ClashVfxPrefab);
            }
        }

        private bool TryResolveReflection(ISpellEntityContext reflector, ISpellEntityContext incoming)
        {
            if ((reflector.Tags & SpellInteractionTag.Reflective) == 0) return false;
            bool isReflectable = (incoming.Tags & SpellInteractionTag.Projectile) != 0 || incoming.Archetype == SpellArchetype.Beam;
            if (!isReflectable) return false;

            ReflectInteractionsResolved++;
            Vector3 normal = reflector.Transform.forward;
            if (Vector3.Dot(incoming.Velocity, normal) > 0f) normal = -normal;
            incoming.ReflectDirection(normal, reflector.OwnerObject, reflector.CasterRef);
            OnReflectFeedback?.Invoke(incoming.Transform.position, normal, reflector.PrimaryColor);
            Debug.Log($"[SpellInteractionResolver] REFLEXÃO: {reflector.DisplayName} refletiu {incoming.DisplayName}!");
            return true;
        }

        /// <summary>Registra corte de cenário/terreno quando um feixe cortante (Lux) toca uma superfície.</summary>
        public void NotifyScenarioCut(Vector3 hitPoint, Vector3 hitNormal, Vector3 cutDirection, Color beamColor, float cutWidth = 0.65f)
        {
            ScenarioCutsResolved++;
            OnScenarioCutFeedback?.Invoke(hitPoint, hitNormal, cutDirection, beamColor, cutWidth);
        }

        private bool TryResolveCut(ISpellEntityContext cutter, ISpellEntityContext target, float deltaTime)
        {
            if ((cutter.Tags & SpellInteractionTag.Cutting) == 0) return false;

            if ((target.Tags & SpellInteractionTag.Sliceable) != 0)
            {
                SliceInteractionsResolved++;
                Vector3 pos = target.Transform.position;
                Color col = target.PrimaryColor;
                float rad = Mathf.Max(0.8f, target.Radius * 0.5f);
                Debug.Log($"[SpellInteractionResolver] CORTE: {cutter.DisplayName} cortou {target.DisplayName}!");
                target.ConsumeAndDestroy();
                OnSliceFeedback?.Invoke(pos, col, rad);
                return true;
            }

            // Feixes cortantes (Lux) também fatiando barreiras/escudos continuamente ao tocar
            if ((target.Tags & (SpellInteractionTag.Shield | SpellInteractionTag.Earth)) != 0)
            {
                SliceInteractionsResolved++;
                Vector3 pos = target.Transform.position;
                Color col = target.PrimaryColor;
                float rad = Mathf.Max(0.8f, target.Radius * 0.45f);
                float cutDmg = Mathf.Max(42f, cutter.Damage * 2.5f) * Mathf.Clamp(deltaTime, 0.04f, 0.35f);
                target.ApplyIntegrityDamage(cutDmg);
                if (target.IsConsumed)
                {
                    Debug.Log($"[SpellInteractionResolver] CORTE DE BARREIRA: {cutter.DisplayName} partiu {target.DisplayName}!");
                    OnSliceFeedback?.Invoke(pos, col, rad);
                }
                return true;
            }

            return false;
        }

        private bool TryResolveExtinguish(ISpellEntityContext waterEntity, ISpellEntityContext fireEntity, Vector3 mid)
        {
            if ((waterEntity.Tags & SpellInteractionTag.Water) == 0) return false;
            bool isFire = (fireEntity.Tags & (SpellInteractionTag.Heat | SpellInteractionTag.Burning)) != 0;
            if (!isFire) return false;

            ExtinguishInteractionsResolved++;
            Debug.Log($"[SpellInteractionResolver] EXTINÇÃO: {waterEntity.DisplayName} apagou {fireEntity.DisplayName} gerando vapor!");
            fireEntity.ConsumeAndDestroy();
            OnSteamCloudFeedback?.Invoke(mid, Mathf.Max(2.2f, fireEntity.Radius));
            return true;
        }

        private bool TryResolveMelt(ISpellEntityContext heatEntity, ISpellEntityContext barrierEntity, float deltaTime)
        {
            if ((heatEntity.Tags & SpellInteractionTag.Heat) == 0) return false;
            bool isEarthOrShield = (barrierEntity.Tags & (SpellInteractionTag.Earth | SpellInteractionTag.Shield)) != 0;
            if (!isEarthOrShield) return false;

            MeltInteractionsResolved++;
            float meltDamage = Mathf.Max(28f, heatEntity.Damage * 2.2f) * Mathf.Clamp(deltaTime, 0.05f, 0.5f);
            barrierEntity.ApplyIntegrityDamage(meltDamage);

            if ((heatEntity.Tags & SpellInteractionTag.Projectile) != 0 && (heatEntity.Tags & SpellInteractionTag.Piercing) == 0)
            {
                heatEntity.ConsumeAndDestroy();
            }
            return true;
        }

        private bool TryResolveShieldBlock(ISpellEntityContext shieldEntity, ISpellEntityContext projEntity)
        {
            if ((shieldEntity.Tags & SpellInteractionTag.Shield) == 0) return false;
            if ((projEntity.Tags & SpellInteractionTag.Projectile) == 0) return false;
            if ((projEntity.Tags & SpellInteractionTag.Piercing) != 0) return false;

            shieldEntity.ApplyIntegrityDamage(Mathf.Max(10f, projEntity.Damage * 0.5f));
            projEntity.ConsumeAndDestroy();
            return true;
        }

        /// <summary>
        /// Regra de Condução (Camada 2): amplifica em 1.5x o dano de magias Conductive (Relâmpago) em alvos sobre terreno Wet ou molhados.
        /// </summary>
        public float ResolveConductiveDamageMultiplier(ISpellEntityContext source, Vector3 targetPosition, GameObject targetObject)
        {
            if (source == null || (source.Tags & SpellInteractionTag.Conductive) == 0) return 1f;

            ISurfaceReactionReceiver surface = GetSurfaceReceiver();
            bool isWetSurface = surface != null && surface.GetSurfaceStateAt(targetPosition) == SurfaceState.Wet;
            if (isWetSurface)
            {
                ConductiveAmplificationsResolved++;
                OnConductiveBoostFeedback?.Invoke(targetPosition + Vector3.up * 1.1f, source.PrimaryColor);
                return 1.5f;
            }
            return 1f;
        }

        /// <summary>
        /// Regra de Gravidade (Camada 2): GravityPull / GravityPush em jogadores e projéteis no raio + checagem de Clash Icônico.
        /// </summary>
        public void ApplyGravityField(ISpellEntityContext source, float dt)
        {
            if (source == null || source.IsConsumed || !source.HasAuthority) return;
            bool isPull = (source.Tags & SpellInteractionTag.GravityPull) != 0;
            bool isPush = (source.Tags & SpellInteractionTag.GravityPush) != 0;
            if (!isPull && !isPush) return;

            GravityPulsesApplied++;
            Vector3 center = source.Transform.position;
            float radius = Mathf.Max(2f, source.Radius);
            float strength = Mathf.Max(5f, source.ForceStrength);
            float sign = isPull ? 1f : -1f;

            int count = Physics.OverlapSphereNonAlloc(center, radius, _overlapBuffer, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;

                ISpellEntityContext otherSpell = col.GetComponentInParent<ISpellEntityContext>();
                if (otherSpell != null && !ReferenceEquals(otherSpell, source) && !otherSpell.IsConsumed)
                {
                    if (_recipeProvider != null && _recipeProvider.TryGetClashRecipe(source.SpellId, otherSpell.SpellId, out ClashRecipeInfo recipe))
                    {
                        ExecuteIconicClash(source, otherSpell, recipe, (center + otherSpell.Transform.position) * 0.5f);
                        return;
                    }

                    if ((otherSpell.Tags & SpellInteractionTag.Projectile) != 0)
                    {
                        Vector3 toCenter = center - otherSpell.Transform.position;
                        float dist = Mathf.Max(0.8f, toCenter.magnitude);
                        float falloff = 1f - Mathf.Clamp01(dist / radius) * 0.65f;
                        otherSpell.ApplyExternalAcceleration(toCenter.normalized * (sign * strength * 2.4f * falloff), dt);
                    }
                    continue;
                }

                NetworkMagePlayer mage = col.GetComponentInParent<NetworkMagePlayer>();
                if (mage != null)
                {
                    Vector3 toCenter = center - (mage.transform.position + Vector3.up * 0.9f);
                    float dist = Mathf.Max(1.0f, toCenter.magnitude);
                    float falloff = 1f - Mathf.Clamp01(dist / radius) * 0.6f;
                    mage.RequestApplyExternalPull(toCenter.normalized * (sign * strength * falloff * dt * 2.0f));
                    continue;
                }

                PhysicsImpulseReceiver imp = col.GetComponentInParent<PhysicsImpulseReceiver>();
                if (imp != null)
                {
                    Vector3 toCenter = center - imp.transform.position;
                    float dist = Mathf.Max(1.0f, toCenter.magnitude);
                    imp.AddImpulse(toCenter.normalized * (sign * strength * dt * 1.5f));
                }
            }
        }

        /// <summary>Camada 3: aplica estados elementais no terreno via ISurfaceReactionReceiver (VoxelSurfaceStateManager).</summary>
        public void ApplySurfaceInteraction(ISpellEntityContext source, Vector3 worldPos, float radius)
        {
            if (source == null || !source.HasAuthority) return;
            ISurfaceReactionReceiver surface = GetSurfaceReceiver();
            if (surface == null) return;

            if ((source.Tags & SpellInteractionTag.Water) != 0)
            {
                if (surface.TryExtinguishBurningArea(worldPos, radius, out Vector3 extPos))
                {
                    ExtinguishInteractionsResolved++;
                    OnSteamCloudFeedback?.Invoke(extPos + Vector3.up * 0.6f, Mathf.Max(2.5f, radius));
                }
                SurfaceState targetState = (source.Tags & SpellInteractionTag.Earth) != 0 ? SurfaceState.Muddy : SurfaceState.Wet;
                surface.ApplySurfaceStateArea(worldPos, radius, targetState, 10f, source.CasterRef);
            }
            else if ((source.Tags & SpellInteractionTag.Frozen) != 0)
            {
                surface.ApplySurfaceStateArea(worldPos, radius, SurfaceState.Frozen, 10f, source.CasterRef);
            }
            else if ((source.Tags & (SpellInteractionTag.Heat | SpellInteractionTag.Burning)) != 0)
            {
                SurfaceState targetState = (source.Tags & SpellInteractionTag.Earth) != 0 ? SurfaceState.Molten : SurfaceState.Burning;
                surface.ApplySurfaceStateArea(worldPos, radius, targetState, 8f, source.CasterRef);
            }
        }

        private void ApplyRadialShockwave(Vector3 center, float radius, float force, float damage)
        {
            int count = Physics.OverlapSphereNonAlloc(center, radius, _overlapBuffer, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null) continue;

                Vector3 outDir = col.transform.position - center;
                if (outDir.sqrMagnitude < 0.01f) outDir = Vector3.up;
                outDir = (outDir.normalized + Vector3.up * 0.35f).normalized;

                NetworkMagePlayer mage = col.GetComponentInParent<NetworkMagePlayer>();
                if (mage != null) mage.RequestApplyExternalPull(outDir * force);

                PhysicsImpulseReceiver imp = col.GetComponentInParent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(outDir * force);

                Rigidbody rb = col.attachedRigidbody;
                if (rb != null && !rb.isKinematic) rb.AddForce(outDir * force, ForceMode.VelocityChange);
            }
        }
    }
}
