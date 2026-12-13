using System;
using System.Collections.Generic;
using MagicWorld.Audio;
using MagicWorld.Core;
using MagicWorld.Spells.Behaviors;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.Spells.Sculpture
{
    public sealed class ProceduralSculptureBuilder : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("Base URP Material")]
        [SerializeField] private Material baseUrpMaterial;

        [Header("Audio Clips (A.M.P. DEMO)")]
        [SerializeField] private AudioClip spawnClip;
        [SerializeField] private AudioClip despawnClip;
        [SerializeField] private AudioClip shootClip;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField] private AudioClip magicClip;
        [SerializeField] private AudioClip healClip;

        private readonly Dictionary<string, Material> _materialCache = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);

        public GameObject SpawnSculpture(
            SculptedSpellBlueprint blueprint,
            CombatantIdentity ownerIdentity,
            Vector3 origin,
            Vector3 direction,
            Vector3 aimPoint)
        {
            if (blueprint == null) return null;

            Vector3 flatForward = new Vector3(direction.x, 0f, direction.z);
            if (flatForward.sqrMagnitude < 0.001f) flatForward = Vector3.forward;
            flatForward.Normalize();

            Vector3 spawnPos = ResolveSpawnPosition(blueprint.spawnMode, ownerIdentity, origin, flatForward, aimPoint);
            Quaternion spawnRot = Quaternion.LookRotation(flatForward, Vector3.up);

            GameObject root = new GameObject($"SculptedEntity_{blueprint.spellName}");
            root.transform.SetPositionAndRotation(spawnPos, spawnRot);

            // Build all visual parts
            for (int i = 0; i < blueprint.parts.Count; i++)
            {
                SculpturePart part = blueprint.parts[i];
                if (part == null) continue;
                CreatePartChild(root.transform, part, i);
            }

            // Compute combined local bounds & fit a single BoxCollider on root
            Bounds localBounds = ComputeLocalBounds(root);
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = localBounds.center;
            box.size = new Vector3(
                Mathf.Max(0.4f, localBounds.size.x),
                Mathf.Max(0.4f, localBounds.size.y),
                Mathf.Max(0.4f, localBounds.size.z));

            bool isSolidBarrier = HasBehavior(blueprint, "SolidBarrier");
            bool isBounce = HasBehavior(blueprint, "BounceProjectile");
            bool isFlying = HasBehavior(blueprint, "FlyTowardsEnemy") || HasBehavior(blueprint, "OrbitCaster") ||
                            string.Equals(blueprint.spawnMode, "AboveAimPoint", StringComparison.OrdinalIgnoreCase);

            box.isTrigger = !isSolidBarrier;

            // Ground alignment so grounded sculptures rest cleanly on y = 0 without sinking
            if (!isFlying && !isBounce)
            {
                float minYOffset = -localBounds.min.y;
                Vector3 groundedPos = root.transform.position;
                groundedPos.y = Mathf.Max(0.02f, minYOffset);
                root.transform.position = groundedPos;
            }

            // Identity matching caster's TeamId
            CombatantIdentity entityId = root.AddComponent<CombatantIdentity>();
            entityId.Initialize(
                $"Sculpture_{blueprint.normalizedPhrase}_{Guid.NewGuid().ToString("N").Substring(0, 8)}",
                ownerIdentity != null ? ownerIdentity.TeamId : TeamId.None);

            // Shared context for all modular C# behaviors
            SculptedEntityContext ctx = new SculptedEntityContext(
                blueprint,
                ownerIdentity,
                root,
                direction,
                baseUrpMaterial,
                shootClip,
                explosionClip,
                magicClip,
                healClip);

            AttachBehaviors(root, blueprint, ctx);

            // Lifetime & despawn audio
            SculptedEntityLifetime lifetime = root.AddComponent<SculptedEntityLifetime>();
            lifetime.Initialize(blueprint.duration, despawnClip);

            AudioController.PlayClip3D(spawnClip != null ? spawnClip : magicClip, root.transform.position, 0.85f);
            return root;
        }

        private void CreatePartChild(Transform parent, SculpturePart part, int index)
        {
            string shapeKey = string.IsNullOrWhiteSpace(part.shape) ? "cube" : part.shape.Trim().ToLowerInvariant();
            GameObject child;

            switch (shapeKey)
            {
                case "sphere":
                    child = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    break;
                case "cylinder":
                    child = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    break;
                case "capsule":
                    child = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    break;
                case "ring":
                    child = ProceduralShapeFactory.CreateShape("ring", Vector3.zero, Vector3.one, Color.white, false, false, baseUrpMaterial);
                    Destroy(child.GetComponent<Rigidbody>());
                    break;
                default:
                    child = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    break;
            }

            child.name = $"Part_{index}_{shapeKey}";
            child.transform.SetParent(parent, false);
            child.transform.localPosition = new Vector3(part.px, part.py, part.pz);
            child.transform.localRotation = Quaternion.Euler(part.rx, part.ry, part.rz);
            child.transform.localScale = new Vector3(part.sx, part.sy, part.sz);

            // Remove individual child colliders; root owns the single fitted BoxCollider
            foreach (Collider col in child.GetComponentsInChildren<Collider>(true))
            {
                Destroy(col);
            }

            MeshRenderer mr = child.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = GetOrCreateCachedMaterial(part.hexColor, part.emissive);
            }
        }

        private Material GetOrCreateCachedMaterial(string hexColor, bool emissive)
        {
            string cleanHex = string.IsNullOrWhiteSpace(hexColor) ? "#CCCCCC" : hexColor.Trim().ToUpperInvariant();
            string cacheKey = $"{cleanHex}_{(emissive ? "E" : "N")}";

            if (_materialCache.TryGetValue(cacheKey, out Material cached) && cached != null)
            {
                return cached;
            }

            Color col = ColorUtility.TryParseHtmlString(cleanHex, out Color parsed) ? parsed : Color.gray;
            Shader shader = baseUrpMaterial != null
                ? baseUrpMaterial.shader
                : (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));

            Material mat = new Material(shader) { name = $"SculptMat_{cacheKey}" };
            mat.SetColor(BaseColorId, col);
            mat.SetFloat("_Smoothness", emissive ? 0.55f : 0.25f);

            if (emissive)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, col * 2.2f);
            }

            _materialCache[cacheKey] = mat;
            return mat;
        }

        private static void AttachBehaviors(GameObject root, SculptedSpellBlueprint bp, SculptedEntityContext ctx)
        {
            if (bp.behaviors == null) return;

            for (int i = 0; i < bp.behaviors.Count; i++)
            {
                ISpellBehavior behavior = AddBehaviorByName(root, bp.behaviors[i]);
                behavior?.Initialize(ctx);
            }
        }

        private static ISpellBehavior AddBehaviorByName(GameObject root, string behaviorName)
        {
            if (string.IsNullOrWhiteSpace(behaviorName)) return null;

            switch (behaviorName.Trim())
            {
                case "WalkTowardsEnemy": return root.AddComponent<WalkTowardsEnemyBehavior>();
                case "FlyTowardsEnemy": return root.AddComponent<FlyTowardsEnemyBehavior>();
                case "RapidFireTurret": return root.AddComponent<RapidFireTurretBehavior>();
                case "LaserBeamAttack": return root.AddComponent<LaserBeamAttackBehavior>();
                case "ExplodeOnContact": return root.AddComponent<ExplodeOnContactBehavior>();
                case "GravityPull": return root.AddComponent<GravityPullBehavior>();
                case "SolidBarrier": return root.AddComponent<SolidBarrierBehavior>();
                case "BounceProjectile": return root.AddComponent<BounceProjectileBehavior>();
                case "OrbitCaster": return root.AddComponent<OrbitCasterBehavior>();
                case "GrowOverTime": return root.AddComponent<GrowOverTimeBehavior>();
                case "HealCaster": return root.AddComponent<HealCasterBehavior>();
                default: return null;
            }
        }

        private static Vector3 ResolveSpawnPosition(string spawnMode, CombatantIdentity owner, Vector3 origin, Vector3 flatForward, Vector3 aimPoint)
        {
            Vector3 ownerPos = owner != null ? owner.transform.position : origin;
            string mode = string.IsNullOrWhiteSpace(spawnMode) ? "InFrontOfCaster" : spawnMode.Trim();

            switch (mode)
            {
                case "AtAimPoint":
                    return ClampArena(new Vector3(aimPoint.x, Mathf.Max(0.1f, aimPoint.y), aimPoint.z));
                case "AboveAimPoint":
                    return ClampArena(new Vector3(aimPoint.x, Mathf.Max(2.5f, aimPoint.y + 2.5f), aimPoint.z));
                case "AtCaster":
                    return ClampArena(ownerPos + Vector3.up * 0.5f);
                default: // InFrontOfCaster
                    return ClampArena(ownerPos + flatForward * 3.5f + Vector3.up * 0.5f);
            }
        }

        private static Vector3 ClampArena(Vector3 p)
        {
            return new Vector3(Mathf.Clamp(p.x, -18.5f, 18.5f), Mathf.Clamp(p.y, 0.05f, 20f), Mathf.Clamp(p.z, -18.5f, 18.5f));
        }

        private static Bounds ComputeLocalBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.one);

            bool hasBounds = false;
            Bounds combined = new Bounds();
            Transform rootTr = root.transform;

            for (int i = 0; i < renderers.Length; i++)
            {
                Bounds wb = renderers[i].bounds;
                Vector3[] corners =
                {
                    new Vector3(wb.min.x, wb.min.y, wb.min.z),
                    new Vector3(wb.min.x, wb.min.y, wb.max.z),
                    new Vector3(wb.min.x, wb.max.y, wb.min.z),
                    new Vector3(wb.min.x, wb.max.y, wb.max.z),
                    new Vector3(wb.max.x, wb.min.y, wb.min.z),
                    new Vector3(wb.max.x, wb.min.y, wb.max.z),
                    new Vector3(wb.max.x, wb.max.y, wb.min.z),
                    new Vector3(wb.max.x, wb.max.y, wb.max.z)
                };

                for (int c = 0; c < corners.Length; c++)
                {
                    Vector3 lc = rootTr.InverseTransformPoint(corners[c]);
                    if (!hasBounds)
                    {
                        combined = new Bounds(lc, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        combined.Encapsulate(lc);
                    }
                }
            }

            return combined;
        }

        private static bool HasBehavior(SculptedSpellBlueprint bp, string name)
        {
            if (bp.behaviors == null) return false;
            for (int i = 0; i < bp.behaviors.Count; i++)
            {
                if (string.Equals(bp.behaviors[i], name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }
    }

    public sealed class SculptedEntityLifetime : MonoBehaviour
    {
        private float _remaining;
        private AudioClip _despawnClip;

        public void Initialize(float duration, AudioClip despawnClip)
        {
            _remaining = duration;
            _despawnClip = despawnClip;
        }

        private void Update()
        {
            _remaining -= Time.deltaTime;
            if (_remaining <= 0f)
            {
                if (_despawnClip != null)
                {
                    AudioController.PlayClip3D(_despawnClip, transform.position, 0.7f);
                }
                Destroy(gameObject);
            }
        }
    }
}
