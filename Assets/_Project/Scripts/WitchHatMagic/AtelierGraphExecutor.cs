using System.Collections;
using System.Collections.Generic;
using MagicWorld.ArcaneLanguage;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Networking;
using MagicWorld.Player;
using MagicWorld.Spells.Lua;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    /// <summary>
    /// Executor de Grafo Físico 100% determinístico (0ms):
    /// percorre todas as etapas de CompiledSpellGraph em cadeia (OnHit ou após 0.35s / 0.25s para efeitos de corpo),
    /// garantindo que nenhum glifo desenhado seja ignorado.
    /// </summary>
    public sealed class AtelierGraphExecutor : MonoBehaviour
    {
        [Header("Material (URP Lit)")]
        [SerializeField] private Material baseUrpMaterial;

        [Header("Audio Clips (A.M.P. DEMO)")]
        [SerializeField] private AudioClip castClip;
        [SerializeField] private AudioClip impactClip;
        [SerializeField] private AudioClip explosionClip;
        [SerializeField] private AudioClip whooshClip;
        [SerializeField] private AudioClip magicClip;
        [SerializeField] private AudioClip waterClip;
        [SerializeField] private AudioClip healClip;

        private AtelierSpellBlueprint _armedBlueprint;
        private CompiledSpellGraph _armedGraph;
        private AtelierHologram3D _armedHologram;
        private Transform _lastStaffSpawnPoint;

        public bool HasArmedSpell => _armedBlueprint != null && _armedGraph != null;
        public AtelierSpellBlueprint ArmedBlueprint => _armedBlueprint;
        public CompiledSpellGraph ArmedGraph => _armedGraph;

        public void ArmSpell(AtelierSpellBlueprint bp, CompiledSpellGraph graph, Transform staffSpawnPoint)
        {
            ClearArmedSpell();
            if (bp == null || bp.IsEmpty) return;

            _lastStaffSpawnPoint = staffSpawnPoint;
            _armedBlueprint = bp.Clone();
            _armedGraph = graph ?? AtelierGraphCompiler.Compile(_armedBlueprint);
            _armedGraph.source = _armedBlueprint;

            _armedHologram = AtelierHologram3D.Spawn(
                _armedBlueprint,
                staffSpawnPoint,
                staffSpawnPoint.position,
                staffSpawnPoint.forward,
                _armedGraph.primaryColor,
                persistent: true);
            AudioController.PlayClip3D(magicClip != null ? magicClip : castClip, staffSpawnPoint.position, 0.7f);
        }

        public CompiledSpellGraph ConsumeArmedSpell()
        {
            AtelierSpellBlueprint bp = _armedBlueprint;
            CompiledSpellGraph g = _armedGraph;
            ClearArmedSpell();

            if (bp != null)
            {
                for (int i = 0; i < bp.glyphs.Count; i++) bp.glyphs[i].isRingClosed = true;
            }
            if (g != null)
            {
                g.startsArmed = false;
                if (g.stabilityLabel == "[ARMADO]") g.stabilityLabel = "[ESTÁVEL]";
                g.source = bp;
            }
            return g;
        }

        public void ClearArmedSpell()
        {
            _armedBlueprint = null;
            _armedGraph = null;
            if (_armedHologram != null)
            {
                Destroy(_armedHologram.gameObject);
                _armedHologram = null;
            }
        }

        public void ExecuteGraph(
            CompiledSpellGraph graph,
            CombatantIdentity owner,
            Vector3 staffOrigin,
            Vector3 aimDirection,
            Vector3 aimPoint)
        {
            if (graph == null || graph.IsEmpty) return;

            Vector3 dir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector3.forward;

            // Projeta o holograma 3D do círculo na ponta do cajado
            if (graph.source != null && !graph.source.IsEmpty)
                AtelierHologram3D.Spawn(graph.source, null, staffOrigin, dir, graph.primaryColor, persistent: false);

            ExecuteStepAtIndex(graph, 0, owner, staffOrigin, dir, aimPoint);
        }

        private void ExecuteStepAtIndex(
            CompiledSpellGraph graph,
            int index,
            CombatantIdentity owner,
            Vector3 origin,
            Vector3 dir,
            Vector3 targetPoint)
        {
            if (graph == null || index < 0 || index >= graph.steps.Count) return;

            CompiledGlyphStep step = graph.steps[index];
            bool hasNext = index + 1 < graph.steps.Count;
            Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            CompiledAtelierSpell adapter = BuildStepAdapter(step, graph.source);

            // Se for Projétil Condensado, a próxima etapa dispara exatamente no ponto de impacto (OnHit)!
            if (step.manifestation == GraphManifestationType.Projectile)
            {
                AtelierSpellEntity proj = SpawnCompactProjectile(adapter, owner, origin, dir);
                if (hasNext && proj != null)
                {
                    proj.SetOnImpactCallback(hitPos =>
                    {
                        if (this != null && gameObject.activeInHierarchy)
                            ExecuteStepAtIndex(graph, index + 1, owner, hitPos, dir, hitPos);
                    });
                }
                return;
            }

            Vector3 nextAnchorPoint = targetPoint;

            switch (step.manifestation)
            {
                case GraphManifestationType.SelfFlight:
                    ExecuteSelfFlight(step, owner);
                    nextAnchorPoint = owner != null ? owner.transform.position + dir * 6f : targetPoint;
                    break;

                case GraphManifestationType.SelfHeal:
                    ExecuteSelfHeal(step, owner, origin);
                    nextAnchorPoint = owner != null ? owner.transform.position + dir * 6f : targetPoint;
                    break;

                case GraphManifestationType.SelfShield:
                    ExecuteSelfShield(adapter, step, owner, origin);
                    nextAnchorPoint = owner != null ? owner.transform.position + dir * 6f : targetPoint;
                    break;

                case GraphManifestationType.StoneCage:
                    ExecuteStoneCage(adapter, step, owner, targetPoint);
                    nextAnchorPoint = targetPoint;
                    break;

                case GraphManifestationType.ElementalCeiling:
                    ExecuteElementalCeiling(adapter, step, owner, targetPoint);
                    nextAnchorPoint = targetPoint;
                    break;

                case GraphManifestationType.GroundEruption:
                    ExecuteGroundEruption(step, owner, targetPoint);
                    nextAnchorPoint = targetPoint;
                    break;

                case GraphManifestationType.ContinuousStream:
                    ExecuteContinuousStream(adapter, step, owner, origin);
                    nextAnchorPoint = targetPoint;
                    break;

                case GraphManifestationType.FreezeBlock:
                    nextAnchorPoint = ExecuteFreezeBlock(step, owner, targetPoint);
                    break;

                case GraphManifestationType.SolidWall:
                    ExecuteSolidWall(adapter, step, owner, targetPoint, flatFwd);
                    nextAnchorPoint = targetPoint;
                    break;

                case GraphManifestationType.VortexField:
                    ExecuteVortexField(adapter, step, owner, targetPoint);
                    nextAnchorPoint = targetPoint;
                    break;

                case GraphManifestationType.BoomerangUnstable:
                    ExecuteBoomerangUnstable(adapter, step, owner, origin, dir);
                    nextAnchorPoint = targetPoint;
                    break;

                case GraphManifestationType.AreaBurst:
                    ExecuteAreaBurst(step, owner, targetPoint);
                    nextAnchorPoint = targetPoint;
                    break;

                case GraphManifestationType.PureDischarge:
                default:
                    ExecutePureDischarge(step, owner, origin, dir);
                    nextAnchorPoint = origin + dir * 4f;
                    break;
            }

            if (hasNext)
            {
                float delay = step.IsBodyEffect ? 0.25f : 0.35f;
                StartCoroutine(ChainNextStepCoroutine(graph, index + 1, owner, step.IsBodyEffect, nextAnchorPoint, dir, delay));
            }
        }

        private IEnumerator ChainNextStepCoroutine(
            CompiledSpellGraph graph,
            int nextIndex,
            CombatantIdentity owner,
            bool fromPlayerBody,
            Vector3 fallbackPoint,
            Vector3 fallbackDir,
            float delay)
        {
            yield return new WaitForSeconds(delay);
            if (owner == null) yield break;

            Vector3 nextOrigin = fromPlayerBody ? owner.transform.position + Vector3.up * 1.4f : fallbackPoint;
            Vector3 nextDir = fallbackDir;
            Vector3 nextAim = fallbackPoint;

            if (fromPlayerBody)
            {
                Camera cam = owner.GetComponentInChildren<Camera>();
                if (cam != null)
                {
                    nextDir = cam.transform.forward;
                    nextOrigin = cam.transform.position + nextDir * 0.9f;
                    nextAim = Physics.Raycast(cam.transform.position, nextDir, out RaycastHit hit, 35f, ~0, QueryTriggerInteraction.Ignore)
                        ? hit.point
                        : cam.transform.position + nextDir * 14f;
                }
            }

            ExecuteStepAtIndex(graph, nextIndex, owner, nextOrigin, nextDir, nextAim);
        }

        private void ExecuteSelfFlight(CompiledGlyphStep step, CombatantIdentity owner)
        {
            if (owner == null) return;
            float dur = Mathf.Clamp(step.duration, 2.5f, 9f);
            FirstPersonController fpc = owner.GetComponent<FirstPersonController>();
            if (fpc != null) fpc.ActivateFlight(dur, 6.8f);
            NetworkMagePlayer netPlayer = owner.GetComponent<NetworkMagePlayer>();
            if (netPlayer != null && NetworkAuthorityContext.IsAuthoritative)
                netPlayer.ActivateFlightAuthoritative(dur, 6.8f);

            GameObject feetRing = CreatePrimitiveWithMaterial(PrimitiveType.Cylinder, "GraphFlightAura", step.primaryColor, 2.2f);
            feetRing.transform.SetParent(owner.transform, false);
            feetRing.transform.localPosition = new Vector3(0f, -0.75f, 0f);
            feetRing.transform.localScale = new Vector3(1.5f, 0.06f, 1.5f);
            Collider c = feetRing.GetComponent<Collider>();
            if (c != null) Destroy(c);
            ProceduralShapeFactory.AttachProceduralVfx(feetRing, "vortex", step.primaryColor);
            Destroy(feetRing, dur);
            AudioController.PlayClip3D(whooshClip != null ? whooshClip : magicClip, owner.transform.position, 0.9f);
        }

        private void ExecuteSelfHeal(CompiledGlyphStep step, CombatantIdentity owner, Vector3 origin)
        {
            if (owner != null && NetworkAuthorityContext.IsAuthoritative)
            {
                NetworkCombatant nc = owner.GetComponent<NetworkCombatant>();
                if (nc != null && nc.Object != null && nc.Object.IsValid)
                    nc.HealOnHost(step.healOrShieldAmount);
                else
                {
                    HealthComponent hp = owner.GetComponent<HealthComponent>();
                    if (hp != null) hp.Heal(step.healOrShieldAmount);
                }
            }
            ArcaneCombatUtils.SpawnBurst(origin, 2.2f, step.primaryColor, baseUrpMaterial);
            AudioController.PlayClip3D(healClip != null ? healClip : magicClip, origin, 0.9f);
        }

        private void ExecuteSelfShield(CompiledAtelierSpell adapter, CompiledGlyphStep step, CombatantIdentity owner, Vector3 origin)
        {
            GameObject shield = CreatePrimitiveWithMaterial(PrimitiveType.Sphere, "GraphSelfShield", step.primaryColor, 1.4f);
            shield.transform.position = owner != null ? owner.transform.position + Vector3.up : origin;
            if (owner != null) shield.transform.SetParent(owner.transform, true);
            shield.transform.localScale = Vector3.one * Mathf.Clamp(2.2f * step.scale, 1.8f, 3.6f);
            Collider c = shield.GetComponent<Collider>();
            if (c != null) c.isTrigger = true;
            ProceduralShapeFactory.AttachProceduralVfx(shield, "vortex", step.primaryColor);
            AttachNestedAuras(shield, adapter, step, owner);
            Destroy(shield, step.duration);
            AudioController.PlayClip3D(healClip != null ? healClip : magicClip, origin, 0.85f);
        }

        private void ExecuteStoneCage(CompiledAtelierSpell adapter, CompiledGlyphStep step, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 center = new Vector3(aimPoint.x, Mathf.Max(0f, aimPoint.y), aimPoint.z);
            float r = Mathf.Clamp(step.areaRadius * 0.85f, 2.2f, 4.2f);

            if (VoxelWorldManager.Instance != null)
            {
                // Constrói pilares reais de Stone no VoxelWorld (destrutíveis por outras magias!)
                List<Vector3Int> coords = new List<Vector3Int>();
                float bs = VoxelWorldManager.Instance.BlockSize;
                for (int i = 0; i < 6; i++)
                {
                    float ang = i * 60f * Mathf.Deg2Rad;
                    float wx = center.x + Mathf.Cos(ang) * r;
                    float wz = center.z + Mathf.Sin(ang) * r;
                    int gx = Mathf.FloorToInt(wx / bs);
                    int gz = Mathf.FloorToInt(wz / bs);
                    int baseY = Mathf.FloorToInt(VoxelWorldManager.Instance.GetSurfaceHeight(wx, wz) / bs);
                    for (int dy = 0; dy < 4; dy++)
                        coords.Add(new Vector3Int(gx, baseY + dy, gz));
                }
                VoxelWorldManager.Instance.PlaceBlocksBatch(coords, BlockType.Stone, step.duration);

                if (step.attachedNestedEffects != null && step.attachedNestedEffects.Count > 0)
                {
                    GameObject auraHost = new GameObject("VoxelCageAura");
                    auraHost.transform.position = center + Vector3.up * 1.5f;
                    AttachNestedAuras(auraHost, adapter, step, owner);
                    Destroy(auraHost, step.duration);
                }
            }
            else
            {
                GameObject root = new GameObject("AtelierStoneCage");
                root.transform.position = center;

                for (int i = 0; i < 6; i++)
                {
                    float ang = i * 60f * Mathf.Deg2Rad;
                    GameObject pillar = CreatePrimitiveWithMaterial(PrimitiveType.Cylinder, $"CagePillar_{i}", step.primaryColor, 0.6f);
                    pillar.transform.SetParent(root.transform, false);
                    pillar.transform.localPosition = new Vector3(Mathf.Cos(ang) * r, 1.6f, Mathf.Sin(ang) * r);
                    pillar.transform.localScale = new Vector3(0.7f, 1.6f, 0.7f);
                }

                AttachNestedAuras(root, adapter, step, owner);
                Destroy(root, step.duration);
            }
            AudioController.PlayClip3D(impactClip != null ? impactClip : castClip, center, 1f);
        }

        private void ExecuteElementalCeiling(CompiledAtelierSpell adapter, CompiledGlyphStep step, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 ceilingPos = new Vector3(aimPoint.x, Mathf.Max(0.2f, aimPoint.y) + 5.0f, aimPoint.z);
            float width = Mathf.Clamp(step.areaRadius * 1.9f, 3.8f, 9.0f);

            GameObject ceiling = CreatePrimitiveWithMaterial(PrimitiveType.Cube, "AtelierElementalCeiling", step.primaryColor, 2.0f);
            ceiling.transform.position = ceilingPos;
            ceiling.transform.localScale = new Vector3(width, 0.42f, width);
            Collider col = ceiling.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            ProceduralShapeFactory.AttachProceduralVfx(ceiling, "fire", step.primaryColor);
            AtelierCeilingController ctrl = ceiling.AddComponent<AtelierCeilingController>();
            ctrl.Initialize(owner, adapter, baseUrpMaterial, impactClip);
            AudioController.PlayClip3D(castClip != null ? castClip : magicClip, ceilingPos, 0.95f);
        }

        private void ExecuteGroundEruption(CompiledGlyphStep step, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 ground = new Vector3(aimPoint.x, Mathf.Max(0f, aimPoint.y), aimPoint.z);
            GameObject root = new GameObject("AtelierGroundEruption");
            root.transform.position = ground + Vector3.down * 3.0f;

            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad;
                GameObject spike = CreatePrimitiveWithMaterial(PrimitiveType.Cylinder, $"EruptionSpike_{i}", step.primaryColor, 1.5f);
                spike.transform.SetParent(root.transform, false);
                spike.transform.localPosition = i == 0 ? Vector3.zero : new Vector3(Mathf.Cos(ang) * 0.9f, -0.3f, Mathf.Sin(ang) * 0.9f);
                spike.transform.localScale = new Vector3(i == 0 ? 1.1f : 0.7f, i == 0 ? 2.4f : 1.7f, i == 0 ? 1.1f : 0.7f);
            }

            ProceduralShapeFactory.AttachProceduralVfx(root, "fire", step.secondaryColor);
            root.AddComponent<AtelierEruptionController>().Initialize(ground + Vector3.up * 1.4f, Mathf.Clamp(step.duration, 2f, 5f));

            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                if (!ArcaneCombatUtils.IsEnemy(owner, all[i])) continue;
                if (Vector3.Distance(all[i].transform.position, ground) <= step.areaRadius)
                {
                    ArcaneCombatUtils.Damage(all[i], step.damage, all[i].transform.position + Vector3.up, owner, "GroundEruption");
                    PhysicsImpulseReceiver imp = all[i].GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(Vector3.up * Mathf.Clamp(step.impulseForce + 6f, 14f, 24f));
                }
            }

            ArcaneCombatUtils.SpawnBurst(ground + Vector3.up * 0.5f, step.areaRadius, step.primaryColor, baseUrpMaterial);
            VoxelWorldManager.Instance?.ExplodeRadius(ground + Vector3.up * 0.3f, Mathf.Clamp(step.areaRadius * 0.85f, 2.0f, 5.0f), 0.4f);
            AudioController.PlayClip3D(explosionClip != null ? explosionClip : impactClip, ground, 1f);
        }

        private void ExecuteContinuousStream(CompiledAtelierSpell adapter, CompiledGlyphStep step, CombatantIdentity owner, Vector3 origin)
        {
            GameObject streamGo = new GameObject("AtelierContinuousStream");
            Transform anchor = _lastStaffSpawnPoint;
            if (anchor == null && owner != null)
            {
                Transform cam = owner.GetComponentInChildren<Camera>()?.transform;
                if (cam != null) anchor = cam.Find("StaffPivot/FireStaff/SpellSpawnPoint") ?? cam;
            }
            streamGo.AddComponent<AtelierContinuousStreamController>().Initialize(owner, anchor, adapter, baseUrpMaterial, impactClip);
            AudioClip clip = waterClip != null && step.sigil == SigilElement.Water ? waterClip : castClip;
            AudioController.PlayClip3D(clip, origin, 0.9f);
        }

        private Vector3 ExecuteFreezeBlock(CompiledGlyphStep step, CombatantIdentity owner, Vector3 aimPoint)
        {
            CombatantIdentity target = FindClosestEnemyNear(owner, aimPoint, Mathf.Max(3.5f, step.areaRadius));
            Vector3 pos = target != null ? target.transform.position + Vector3.up * 1.1f : aimPoint + Vector3.up * 1.1f;

            Color iceCol = new Color(0.45f, 0.88f, 1f, 0.55f);
            GameObject block = CreatePrimitiveWithMaterial(PrimitiveType.Cube, "AtelierFreezeBlock", iceCol, 1.4f);
            block.transform.position = pos;
            block.transform.localScale = new Vector3(2.1f, 2.5f, 2.1f);
            ProceduralShapeFactory.AttachProceduralVfx(block, "sparks", iceCol);

            if (target != null)
            {
                ArcaneCombatUtils.Damage(target, step.damage * 0.65f, pos, owner, "FreezeBlock");
                AtelierFreezeEffect freeze = target.GetComponent<AtelierFreezeEffect>() ?? target.gameObject.AddComponent<AtelierFreezeEffect>();
                freeze.Apply(step.duration);
            }

            Destroy(block, step.duration);
            AudioController.PlayClip3D(waterClip != null ? waterClip : magicClip, pos, 0.95f);
            return pos;
        }

        private void ExecuteSolidWall(CompiledAtelierSpell adapter, CompiledGlyphStep step, CombatantIdentity owner, Vector3 aimPoint, Vector3 flatFwd)
        {
            Vector3 pos = new Vector3(aimPoint.x, Mathf.Max(0.05f, aimPoint.y) + 1.5f, aimPoint.z);

            if (VoxelWorldManager.Instance != null)
            {
                // Constrói uma muralha real de blocos Stone no VoxelWorld (destrutível por outras magias!)
                float bs = VoxelWorldManager.Instance.BlockSize;
                Vector3 right = Vector3.Cross(Vector3.up, flatFwd).normalized;
                int halfW = Mathf.Clamp(Mathf.RoundToInt(2.0f * step.scale), 2, 4);
                int height = Mathf.Clamp(Mathf.RoundToInt(3.0f * step.scale), 3, 5);
                List<Vector3Int> coords = new List<Vector3Int>();

                for (int w = -halfW; w <= halfW; w++)
                {
                    Vector3 sample = aimPoint + right * (w * bs);
                    int gx = Mathf.FloorToInt(sample.x / bs);
                    int gz = Mathf.FloorToInt(sample.z / bs);
                    int baseY = Mathf.FloorToInt(VoxelWorldManager.Instance.GetSurfaceHeight(sample.x, sample.z) / bs);
                    for (int h = 0; h < height; h++)
                        coords.Add(new Vector3Int(gx, baseY + h, gz));
                }
                VoxelWorldManager.Instance.PlaceBlocksBatch(coords, BlockType.Stone, step.duration);

                if (step.attachedNestedEffects != null && step.attachedNestedEffects.Count > 0)
                {
                    GameObject auraHost = new GameObject("VoxelWallAura");
                    auraHost.transform.position = pos;
                    AttachNestedAuras(auraHost, adapter, step, owner);
                    Destroy(auraHost, step.duration);
                }
            }
            else
            {
                GameObject wall = CreatePrimitiveWithMaterial(PrimitiveType.Cube, "AtelierSolidWall", step.primaryColor, 1.0f);
                wall.transform.position = pos;
                wall.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
                wall.transform.localScale = new Vector3(Mathf.Clamp(4.2f * step.scale, 3f, 8.5f), Mathf.Clamp(2.8f * step.scale, 2.2f, 4.5f), 0.75f);

                AttachNestedAuras(wall, adapter, step, owner);
                Destroy(wall, step.duration);
            }
            AudioController.PlayClip3D(impactClip != null ? impactClip : castClip, pos, 0.95f);
        }

        private void ExecuteVortexField(CompiledAtelierSpell adapter, CompiledGlyphStep step, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 pos = aimPoint + Vector3.up * 1.1f;
            GameObject core = CreatePrimitiveWithMaterial(PrimitiveType.Sphere, "AtelierVortexField", step.primaryColor, 2.0f);
            core.transform.position = pos;
            core.transform.localScale = Vector3.one * Mathf.Clamp(1.1f * step.scale, 0.7f, 2.4f);
            Collider col = core.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            ProceduralShapeFactory.AttachProceduralVfx(core, "vortex", step.secondaryColor);
            if (!adapter.HasWhileActive("PullEnemies")) adapter.whileActiveBehaviors.Add("PullEnemies");
            if (!adapter.HasWhileActive("DamageOverTime")) adapter.whileActiveBehaviors.Add("DamageOverTime");

            core.AddComponent<AtelierSpellEntity>().Initialize(owner, adapter, baseUrpMaterial, impactClip, magicClip, Vector3.zero, isProjectile: false);
            AudioController.PlayClip3D(magicClip != null ? magicClip : whooshClip, pos, 0.95f);
        }

        private void ExecuteBoomerangUnstable(CompiledAtelierSpell adapter, CompiledGlyphStep step, CombatantIdentity owner, Vector3 origin, Vector3 dir)
        {
            GameObject boom = CreatePrimitiveWithMaterial(PrimitiveType.Sphere, "AtelierBoomerangUnstable", step.primaryColor, 2.6f);
            boom.transform.position = origin + dir * 0.6f;
            boom.transform.localScale = Vector3.one * Mathf.Clamp(0.65f * step.scale, 0.45f, 1.4f);
            SphereCollider sc = boom.GetComponent<SphereCollider>();
            if (sc != null) sc.isTrigger = true;
            Rigidbody rb = boom.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            ProceduralShapeFactory.AttachProceduralVfx(boom, "sparks", step.secondaryColor);
            boom.AddComponent<AtelierBoomerangController>().Initialize(owner, adapter, dir, baseUrpMaterial, explosionClip != null ? explosionClip : impactClip);
            AudioController.PlayClip3D(whooshClip != null ? whooshClip : castClip, origin, 0.9f);
        }

        private void ExecuteAreaBurst(CompiledGlyphStep step, CombatantIdentity owner, Vector3 center)
        {
            ArcaneCombatUtils.SpawnBurst(center + Vector3.up * 0.5f, step.areaRadius, step.primaryColor, baseUrpMaterial);
            VoxelWorldManager.Instance?.ExplodeRadius(center + Vector3.up * 0.3f, Mathf.Clamp(step.areaRadius, 2.0f, 6.0f), 0.40f);
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                if (!ArcaneCombatUtils.IsEnemy(owner, all[i])) continue;
                Vector3 diff = all[i].transform.position - center;
                if (diff.magnitude <= step.areaRadius)
                {
                    ArcaneCombatUtils.Damage(all[i], step.damage, all[i].transform.position + Vector3.up, owner, "AreaBurst");
                    PhysicsImpulseReceiver imp = all[i].GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse((diff.normalized + Vector3.up * 0.4f).normalized * Mathf.Clamp(step.impulseForce, 8f, 20f));
                }
            }
            AudioController.PlayClip3D(explosionClip != null ? explosionClip : impactClip, center, 0.95f);
        }

        private void ExecutePureDischarge(CompiledGlyphStep step, CombatantIdentity owner, Vector3 origin, Vector3 dir)
        {
            Vector3 burstPos = origin + dir * 2.6f;
            ArcaneCombatUtils.SpawnBurst(burstPos, Mathf.Max(2.2f, step.areaRadius * 0.8f), step.primaryColor, baseUrpMaterial);
            VoxelWorldManager.Instance?.ExplodeRadius(burstPos, 1.8f, 0.3f);
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                if (!ArcaneCombatUtils.IsEnemy(owner, all[i])) continue;
                if (Vector3.Distance(all[i].transform.position, burstPos) <= Mathf.Max(2.6f, step.areaRadius))
                {
                    ArcaneCombatUtils.Damage(all[i], step.damage * 0.75f, all[i].transform.position + Vector3.up, owner, "PureDischarge");
                }
            }
            AudioController.PlayClip3D(castClip, burstPos, 0.8f);
        }

        private AtelierSpellEntity SpawnCompactProjectile(CompiledAtelierSpell adapter, CombatantIdentity owner, Vector3 origin, Vector3 dir)
        {
            GameObject proj = CreatePrimitiveWithMaterial(PrimitiveType.Sphere, "AtelierCompactProjectile", adapter.PrimaryColor, 2.3f);
            proj.transform.position = origin;
            proj.transform.localScale = Vector3.one * Mathf.Clamp(0.45f * adapter.scale, 0.28f, 1.2f);
            SphereCollider sc = proj.GetComponent<SphereCollider>();
            if (sc != null) sc.isTrigger = true;

            Rigidbody rb = proj.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            ProceduralShapeFactory.AttachProceduralVfx(proj, "trail", adapter.PrimaryColor);
            AtelierSpellEntity ent = proj.AddComponent<AtelierSpellEntity>();
            ent.Initialize(owner, adapter, baseUrpMaterial, impactClip, magicClip, dir * Mathf.Max(16f, adapter.speed), isProjectile: true);
            AudioController.PlayClip3D(castClip, origin, 0.85f);
            return ent;
        }

        private void AttachNestedAuras(GameObject host, CompiledAtelierSpell adapter, CompiledGlyphStep step, CombatantIdentity owner)
        {
            if (step.attachedNestedEffects == null || step.attachedNestedEffects.Count == 0) return;
            for (int i = 0; i < step.attachedNestedEffects.Count; i++)
            {
                NestedGlyphEffect eff = step.attachedNestedEffects[i];
                ProceduralShapeFactory.AttachProceduralVfx(host, eff.dealsFireDoT ? "fire" : "vortex", eff.color);
                if (eff.dealsFireDoT && !adapter.HasWhileActive("DamageOverTime")) adapter.whileActiveBehaviors.Add("DamageOverTime");
                if (eff.pullsEnemies && !adapter.HasWhileActive("PullEnemies")) adapter.whileActiveBehaviors.Add("PullEnemies");
                if (eff.pushesEnemies && !adapter.HasWhileActive("PushEnemies")) adapter.whileActiveBehaviors.Add("PushEnemies");
            }
            host.AddComponent<AtelierSpellEntity>().Initialize(owner, adapter, baseUrpMaterial, impactClip, magicClip, Vector3.zero, isProjectile: false);
        }

        private static CompiledAtelierSpell BuildStepAdapter(CompiledGlyphStep step, AtelierSpellBlueprint source)
        {
            CompiledAtelierSpell c = new CompiledAtelierSpell
            {
                manifestationType = step.manifestation.ToString(),
                primaryHexColor = "#" + ColorUtility.ToHtmlStringRGB(step.primaryColor),
                secondaryHexColor = "#" + ColorUtility.ToHtmlStringRGB(step.secondaryColor),
                damage = step.damage,
                areaRadius = step.areaRadius,
                duration = step.duration,
                scale = step.scale,
                speed = step.speed,
                impulseForce = step.impulseForce,
                healOrShieldAmount = step.healOrShieldAmount,
                manaCost = step.manaCost,
                symmetryScore = step.symmetryScore,
                counterSignature = step.counterSignature,
                source = source
            };
            return c;
        }

        private static CombatantIdentity FindClosestEnemyNear(CombatantIdentity owner, Vector3 center, float maxDist)
        {
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            CombatantIdentity best = null;
            float bestSqr = maxDist * maxDist;
            for (int i = 0; i < all.Length; i++)
            {
                if (!ArcaneCombatUtils.IsEnemy(owner, all[i])) continue;
                float sqr = (all[i].transform.position - center).sqrMagnitude;
                if (sqr < bestSqr) { bestSqr = sqr; best = all[i]; }
            }
            return best;
        }

        private GameObject CreatePrimitiveWithMaterial(PrimitiveType type, string name, Color col, float emissionIntensity)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && baseUrpMaterial != null)
            {
                Material mat = new Material(baseUrpMaterial);
                mat.color = col;
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", col * emissionIntensity);
                }
                mr.sharedMaterial = mat;
            }
            return go;
        }
    }
}
