using MagicWorld.ArcaneLanguage;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Player;
using MagicWorld.Spells.Lua;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    /// <summary>
    /// Executa diretamente um CompiledAtelierSpell em 0ms no combate 3v3,
    /// criando 10 manifestações físicas radicalmente distintas no mundo 3D:
    /// SelfFlight, StoneCage, ElementalCeiling, GroundEruption, ContinuousStream,
    /// FreezeBlock, SolidWall, VortexField, BoomerangUnstable e Projectile.
    /// </summary>
    public sealed class AtelierSpellExecutor : MonoBehaviour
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
        private CompiledAtelierSpell _armedCompiled;
        private AtelierHologram3D _armedHologram;
        private Transform _lastStaffSpawnPoint;

        public bool HasArmedSpell => _armedBlueprint != null && _armedCompiled != null;
        public AtelierSpellBlueprint ArmedBlueprint => _armedBlueprint;
        public CompiledAtelierSpell ArmedCompiled => _armedCompiled;

        public void ArmSpell(AtelierSpellBlueprint bp, CompiledAtelierSpell compiled, Transform staffSpawnPoint)
        {
            ClearArmedSpell();
            if (bp == null || bp.IsEmpty) return;

            _lastStaffSpawnPoint = staffSpawnPoint;
            _armedBlueprint = bp.Clone();
            _armedCompiled = compiled != null ? compiled.Clone() : AtelierSpellCompiler.Compile(_armedBlueprint);
            _armedCompiled.source = _armedBlueprint;

            Color col = _armedCompiled.PrimaryColor;
            _armedHologram = AtelierHologram3D.Spawn(_armedBlueprint, staffSpawnPoint, staffSpawnPoint.position, staffSpawnPoint.forward, col, persistent: true);
            AudioController.PlayClip3D(magicClip != null ? magicClip : castClip, staffSpawnPoint.position, 0.7f);
        }

        public CompiledAtelierSpell ConsumeArmedSpell()
        {
            AtelierSpellBlueprint bp = _armedBlueprint;
            CompiledAtelierSpell comp = _armedCompiled;
            ClearArmedSpell();

            if (bp != null)
            {
                for (int i = 0; i < bp.glyphs.Count; i++) bp.glyphs[i].isRingClosed = true;
            }
            if (comp != null)
            {
                comp.startsArmed = false;
                if (comp.stabilityStatus == "ARMADO") comp.stabilityStatus = "ESTÁVEL";
                comp.source = bp;
            }
            return comp;
        }

        public void ClearArmedSpell()
        {
            _armedBlueprint = null;
            _armedCompiled = null;
            if (_armedHologram != null)
            {
                Destroy(_armedHologram.gameObject);
                _armedHologram = null;
            }
        }

        public void ExecuteCompiled(
            CompiledAtelierSpell compiled,
            CombatantIdentity owner,
            Vector3 staffOrigin,
            Vector3 aimDirection,
            Vector3 aimPoint)
        {
            if (compiled == null) return;
            compiled.ValidateAndClamp();

            Vector3 dir = aimDirection.sqrMagnitude > 0.001f ? aimDirection.normalized : Vector3.forward;
            Vector3 flatFwd = new Vector3(dir.x, 0f, dir.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            flatFwd.Normalize();

            // Projeta o holograma 3D do círculo na ponta do cajado
            if (compiled.source != null && !compiled.source.IsEmpty)
                AtelierHologram3D.Spawn(compiled.source, null, staffOrigin, dir, compiled.PrimaryColor, persistent: false);

            // Auto-recuo leve se houver penalidade de paradoxo (para BoomerangUnstable, o dano ocorre no retorno!)
            if (compiled.manifestationType != "BoomerangUnstable" && owner != null)
            {
                if (compiled.selfDamageOnCast > 0.5f)
                    ArcaneCombatUtils.Damage(owner, compiled.selfDamageOnCast, staffOrigin, owner, "Backfire");
                if (compiled.selfRecoilForce > 0.5f)
                {
                    PhysicsImpulseReceiver imp = owner.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(-dir * compiled.selfRecoilForce + Vector3.up * 4f);
                }
            }

            switch (compiled.manifestationType)
            {
                case "SelfFlight":
                    ExecuteSelfFlight(compiled, owner);
                    break;
                case "StoneCage":
                    ExecuteStoneCage(compiled, owner, aimPoint);
                    break;
                case "ElementalCeiling":
                    ExecuteElementalCeiling(compiled, owner, aimPoint);
                    break;
                case "GroundEruption":
                    ExecuteGroundEruption(compiled, owner, aimPoint);
                    break;
                case "ContinuousStream":
                    ExecuteContinuousStream(compiled, owner, staffOrigin);
                    break;
                case "FreezeBlock":
                    ExecuteFreezeBlock(compiled, owner, aimPoint);
                    break;
                case "SolidWall":
                    ExecuteSolidWall(compiled, owner, aimPoint, flatFwd);
                    break;
                case "VortexField":
                    ExecuteVortexField(compiled, owner, aimPoint);
                    break;
                case "BoomerangUnstable":
                    ExecuteBoomerangUnstable(compiled, owner, staffOrigin, dir);
                    break;
                case "Projectile":
                default:
                    ExecuteCompactProjectile(compiled, owner, staffOrigin, dir);
                    break;
            }
        }

        // 1. SelfFlight: Voo físico controlado no Player + VFX nos pés (ZERO projéteis!)
        private void ExecuteSelfFlight(CompiledAtelierSpell compiled, CombatantIdentity owner)
        {
            if (owner == null) return;
            float dur = Mathf.Clamp(compiled.duration, 2.5f, 9f);
            FirstPersonController fpc = owner.GetComponent<FirstPersonController>();
            if (fpc != null) fpc.ActivateFlight(dur, 6.8f);

            GameObject feetRing = CreatePrimitiveWithMaterial(PrimitiveType.Cylinder, "AtelierFlightAura", compiled.PrimaryColor, 2.2f);
            feetRing.transform.SetParent(owner.transform, false);
            feetRing.transform.localPosition = new Vector3(0f, -0.75f, 0f);
            feetRing.transform.localScale = new Vector3(1.5f, 0.06f, 1.5f);
            Collider col = feetRing.GetComponent<Collider>();
            if (col != null) Destroy(col);
            ProceduralShapeFactory.AttachProceduralVfx(feetRing, "vortex", compiled.PrimaryColor);
            Destroy(feetRing, dur);

            AudioController.PlayClip3D(whooshClip != null ? whooshClip : magicClip, owner.transform.position, 0.9f);
        }

        // 2. StoneCage: 6 pilares sólidos físicos em círculo ao redor do aimPoint prendendo inimigos
        private void ExecuteStoneCage(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 center = new Vector3(aimPoint.x, Mathf.Max(0f, aimPoint.y), aimPoint.z);
            float cageRadius = Mathf.Clamp(compiled.areaRadius * 0.85f, 2.0f, 4.2f);
            float dur = Mathf.Clamp(compiled.duration, 2.5f, 8.5f);

            GameObject root = new GameObject("AtelierStoneCage");
            root.transform.position = center;

            int pillarCount = 6;
            for (int i = 0; i < pillarCount; i++)
            {
                float ang = i * (360f / pillarCount) * Mathf.Deg2Rad;
                Vector3 offset = new Vector3(Mathf.Cos(ang) * cageRadius, 1.6f, Mathf.Sin(ang) * cageRadius);
                GameObject pillar = CreatePrimitiveWithMaterial(PrimitiveType.Cylinder, $"CagePillar_{i}", compiled.PrimaryColor, 0.6f);
                pillar.transform.SetParent(root.transform, false);
                pillar.transform.localPosition = offset;
                pillar.transform.localScale = new Vector3(0.7f, 1.6f, 0.7f);
            }

            ApplyNestedSecondaryAura(root, compiled, owner, dur);
            Destroy(root, dur);
            AudioController.PlayClip3D(impactClip != null ? impactClip : castClip, center, 1f);
        }

        // 3. ElementalCeiling: placa/teto elemental a 5m acima do aimPoint chovendo dano continuamente
        private void ExecuteElementalCeiling(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 ceilingPos = new Vector3(aimPoint.x, Mathf.Max(0.2f, aimPoint.y) + 5.0f, aimPoint.z);
            float width = Mathf.Clamp(compiled.areaRadius * 1.9f, 3.8f, 9.0f);

            GameObject ceiling = CreatePrimitiveWithMaterial(PrimitiveType.Cube, "AtelierElementalCeiling", compiled.PrimaryColor, 2.0f);
            ceiling.transform.position = ceilingPos;
            ceiling.transform.localScale = new Vector3(width, 0.42f, width);
            Collider col = ceiling.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;

            ProceduralShapeFactory.AttachProceduralVfx(ceiling, "fire", compiled.PrimaryColor);
            AtelierCeilingController ctrl = ceiling.AddComponent<AtelierCeilingController>();
            ctrl.Initialize(owner, compiled, baseUrpMaterial, impactClip);

            AudioController.PlayClip3D(castClip != null ? castClip : magicClip, ceilingPos, 0.95f);
        }

        // 4. GroundEruption: brota do chão no aimPoint arremessando inimigos para o alto
        private void ExecuteGroundEruption(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 ground = new Vector3(aimPoint.x, Mathf.Max(0f, aimPoint.y), aimPoint.z);
            float radius = Mathf.Clamp(compiled.areaRadius, 2.0f, 6.5f);

            GameObject root = new GameObject("AtelierGroundEruption");
            root.transform.position = ground + Vector3.down * 3.0f;

            for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f * Mathf.Deg2Rad;
                Vector3 local = i == 0 ? Vector3.zero : new Vector3(Mathf.Cos(ang) * 0.9f, -0.3f, Mathf.Sin(ang) * 0.9f);
                GameObject spike = CreatePrimitiveWithMaterial(PrimitiveType.Cylinder, $"EruptionSpike_{i}", compiled.PrimaryColor, 1.5f);
                spike.transform.SetParent(root.transform, false);
                spike.transform.localPosition = local;
                spike.transform.localRotation = Quaternion.Euler(Random.Range(-10f, 10f), 0f, Random.Range(-10f, 10f));
                spike.transform.localScale = new Vector3(i == 0 ? 1.1f : 0.7f, i == 0 ? 2.4f : 1.7f, i == 0 ? 1.1f : 0.7f);
            }

            ProceduralShapeFactory.AttachProceduralVfx(root, "fire", compiled.SecondaryColor);
            AtelierEruptionController erup = root.AddComponent<AtelierEruptionController>();
            erup.Initialize(ground + Vector3.up * 1.4f, Mathf.Clamp(compiled.duration, 2.0f, 5.0f));

            // Dano imediato + arremesso para o alto!
            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                if (!ArcaneCombatUtils.IsEnemy(owner, all[i])) continue;
                if (Vector3.Distance(all[i].transform.position, ground) <= radius)
                {
                    ArcaneCombatUtils.Damage(all[i], compiled.damage, all[i].transform.position + Vector3.up, owner, "GroundEruption");
                    PhysicsImpulseReceiver imp = all[i].GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(Vector3.up * Mathf.Clamp(Mathf.Abs(compiled.impulseForce) + 12f, 14f, 24f));
                }
            }

            ArcaneCombatUtils.SpawnBurst(ground + Vector3.up * 0.5f, radius, compiled.PrimaryColor, baseUrpMaterial);
            AudioController.PlayClip3D(explosionClip != null ? explosionClip : impactClip, ground, 1f);
        }

        // 5. ContinuousStream: Feixe/jato contínuo saindo do cajado em tempo real durante duration
        private void ExecuteContinuousStream(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 staffOrigin)
        {
            GameObject streamGo = new GameObject("AtelierContinuousStream");
            Transform anchor = _lastStaffSpawnPoint;
            if (anchor == null && owner != null)
            {
                Transform cam = owner.GetComponentInChildren<Camera>()?.transform;
                if (cam != null) anchor = cam.Find("StaffPivot/FireStaff/SpellSpawnPoint") ?? cam;
            }

            AtelierContinuousStreamController ctrl = streamGo.AddComponent<AtelierContinuousStreamController>();
            ctrl.Initialize(owner, anchor, compiled, baseUrpMaterial, impactClip);

            AudioClip clip = waterClip != null && compiled.counterSignature.sigil == SigilElement.Water ? waterClip : castClip;
            AudioController.PlayClip3D(clip, staffOrigin, 0.9f);
        }

        // 6. FreezeBlock: Bloco/cristal sólido translúcido ao redor do alvo travando movimento/ataques
        private void ExecuteFreezeBlock(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 aimPoint)
        {
            CombatantIdentity target = FindClosestEnemyNear(owner, aimPoint, Mathf.Max(3.5f, compiled.areaRadius));
            Vector3 pos = target != null ? target.transform.position + Vector3.up * 1.1f : aimPoint + Vector3.up * 1.1f;
            float dur = Mathf.Clamp(compiled.duration, 2.0f, 6.0f);

            Color iceCol = new Color(0.45f, 0.88f, 1f, 0.55f);
            GameObject block = CreatePrimitiveWithMaterial(PrimitiveType.Cube, "AtelierFreezeBlock", iceCol, 1.4f);
            block.transform.position = pos;
            block.transform.localScale = new Vector3(2.1f, 2.5f, 2.1f);
            ProceduralShapeFactory.AttachProceduralVfx(block, "sparks", iceCol);

            if (target != null)
            {
                ArcaneCombatUtils.Damage(target, compiled.damage * 0.65f, pos, owner, "FreezeBlock");
                AtelierFreezeEffect freeze = target.GetComponent<AtelierFreezeEffect>() ?? target.gameObject.AddComponent<AtelierFreezeEffect>();
                freeze.Apply(dur);
            }

            Destroy(block, dur);
            AudioController.PlayClip3D(waterClip != null ? waterClip : magicClip, pos, 0.95f);
        }

        // 7. SolidWall: Muralha larga e sólida perpendicular à mira no aimPoint
        private void ExecuteSolidWall(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 aimPoint, Vector3 flatFwd)
        {
            Vector3 pos = new Vector3(aimPoint.x, Mathf.Max(0.05f, aimPoint.y) + 1.5f, aimPoint.z);
            float dur = Mathf.Clamp(compiled.duration, 2.5f, 9f);

            GameObject wall = CreatePrimitiveWithMaterial(PrimitiveType.Cube, "AtelierSolidWall", compiled.PrimaryColor, 1.0f);
            wall.transform.position = pos;
            wall.transform.rotation = Quaternion.LookRotation(flatFwd, Vector3.up);
            wall.transform.localScale = new Vector3(
                Mathf.Clamp(4.2f * compiled.scale, 3.0f, 8.5f),
                Mathf.Clamp(2.8f * compiled.scale, 2.2f, 4.5f),
                0.75f);

            ApplyNestedSecondaryAura(wall, compiled, owner, dur);
            Destroy(wall, dur);
            AudioController.PlayClip3D(impactClip != null ? impactClip : castClip, pos, 0.95f);
        }

        // 8. VortexField: Zona gravitacional/espiral no aimPoint puxando/girando alvos próximos
        private void ExecuteVortexField(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 aimPoint)
        {
            Vector3 pos = aimPoint + Vector3.up * 1.1f;
            GameObject core = CreatePrimitiveWithMaterial(PrimitiveType.Sphere, "AtelierVortexField", compiled.PrimaryColor, 2.0f);
            core.transform.position = pos;
            core.transform.localScale = Vector3.one * Mathf.Clamp(1.1f * compiled.scale, 0.7f, 2.4f);

            Collider col = core.GetComponent<Collider>();
            if (col != null) col.isTrigger = true;
            ProceduralShapeFactory.AttachProceduralVfx(core, "vortex", compiled.SecondaryColor);

            if (!compiled.HasWhileActive("PullEnemies")) compiled.whileActiveBehaviors.Add("PullEnemies");
            if (!compiled.HasWhileActive("DamageOverTime")) compiled.whileActiveBehaviors.Add("DamageOverTime");

            AtelierSpellEntity ent = core.AddComponent<AtelierSpellEntity>();
            ent.Initialize(owner, compiled, baseUrpMaterial, impactClip, magicClip, Vector3.zero, isProjectile: false);
            AudioController.PlayClip3D(magicClip != null ? magicClip : whooshClip, pos, 0.95f);
        }

        // 9. BoomerangUnstable: Lança para frente e volta contra o próprio conjurador!
        private void ExecuteBoomerangUnstable(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 origin, Vector3 dir)
        {
            GameObject boom = CreatePrimitiveWithMaterial(PrimitiveType.Sphere, "AtelierBoomerangUnstable", compiled.PrimaryColor, 2.6f);
            boom.transform.position = origin + dir * 0.6f;
            boom.transform.localScale = Vector3.one * Mathf.Clamp(0.65f * compiled.scale, 0.45f, 1.4f);

            SphereCollider sc = boom.GetComponent<SphereCollider>();
            if (sc != null) sc.isTrigger = true;

            Rigidbody rb = boom.AddComponent<Rigidbody>();
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            ProceduralShapeFactory.AttachProceduralVfx(boom, "sparks", compiled.SecondaryColor);
            AtelierBoomerangController ctrl = boom.AddComponent<AtelierBoomerangController>();
            ctrl.Initialize(owner, compiled, dir, baseUrpMaterial, explosionClip != null ? explosionClip : impactClip);

            AudioController.PlayClip3D(whooshClip != null ? whooshClip : castClip, origin, 0.9f);
        }

        // 10. Projectile: Apenas para disparos compactos concentrados (ex: Dispersion invertido + Column)
        private void ExecuteCompactProjectile(CompiledAtelierSpell compiled, CombatantIdentity owner, Vector3 origin, Vector3 dir)
        {
            GameObject proj = CreatePrimitiveWithMaterial(PrimitiveType.Sphere, "AtelierCompactProjectile", compiled.PrimaryColor, 2.3f);
            proj.transform.position = origin;
            proj.transform.localScale = Vector3.one * Mathf.Clamp(0.42f * compiled.scale, 0.25f, 1.1f);

            SphereCollider sc = proj.GetComponent<SphereCollider>();
            if (sc != null) sc.isTrigger = true;

            Rigidbody rb = proj.AddComponent<Rigidbody>();
            rb.useGravity = compiled.hasGravity;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            ProceduralShapeFactory.AttachProceduralVfx(proj, "trail", compiled.PrimaryColor);
            AtelierSpellEntity ent = proj.AddComponent<AtelierSpellEntity>();
            ent.Initialize(
                owner,
                compiled,
                baseUrpMaterial,
                compiled.HasOnHit("ExplodeArea") && explosionClip != null ? explosionClip : impactClip,
                magicClip,
                dir * Mathf.Max(14f, compiled.speed),
                isProjectile: true);

            AudioController.PlayClip3D(castClip, origin, 0.85f);
        }

        private void ApplyNestedSecondaryAura(GameObject host, CompiledAtelierSpell compiled, CombatantIdentity owner, float dur)
        {
            if (string.IsNullOrEmpty(compiled.secondaryEffect) && compiled.whileActiveBehaviors.Count == 0) return;

            string vfxType = compiled.secondaryEffect == "FireAura" ? "fire" : "vortex";
            ProceduralShapeFactory.AttachProceduralVfx(host, vfxType, compiled.SecondaryColor);

            if (compiled.secondaryEffect == "FireAura" && !compiled.HasWhileActive("DamageOverTime"))
                compiled.whileActiveBehaviors.Add("DamageOverTime");

            AtelierSpellEntity auraEnt = host.AddComponent<AtelierSpellEntity>();
            auraEnt.Initialize(owner, compiled, baseUrpMaterial, impactClip, magicClip, Vector3.zero, isProjectile: false);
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
