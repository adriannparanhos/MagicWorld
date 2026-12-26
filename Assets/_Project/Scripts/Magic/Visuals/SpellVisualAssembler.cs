using MagicWorld.Magic.Core;
using UnityEngine;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Fábrica visual estilo Anime (Zoltraak / Frieren) para os 12 arquétipos (Forma x Efeito) em Unity 6 URP.
    /// Combina geometria procedural URP (Particles/Unlit Additive/Alpha com HDR 1.5..2.4) + prefabs Hovl Studio.
    /// Zero primitivas chapadas ou materiais rosa; custo zero de banda extra na rede (montado localmente).
    /// </summary>
    public static class SpellVisualAssembler
    {
        // ==================== 0. IMPACTO / EXPLOSÃO + CÚPULA DE CHOQUE ====================
        public static void SpawnImpactExplosion(ResolvedElementProfile prof, Vector3 pos, float scale = 1.0f, bool withShockwaveDome = false)
        {
            // Sistema Modular de Explosão Elemental (7 Elementos + 21 Fusões + 6 Cataclismos, Bloom calibrado, ZERO material cloning)
            ElementalEndExplosionVfx.Spawn(
                prof, pos, baseScale: scale,
                isFragorOrMuta: withShockwaveDome,
                triggerImpactFrameAndShake: withShockwaveDome || (prof != null && prof.IsCataclysm));

            ElementVisualStyle style = ElementVisualStyle.FromProfile(prof);
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            GameObject prefab = lib != null ? lib.GetHitPrefab(prof) : null;
            if (prefab != null)
            {
                GameObject inst = Object.Instantiate(prefab, pos, Quaternion.identity);
                inst.transform.localScale = Vector3.one * Mathf.Clamp(scale * 0.78f, 0.35f, 2.0f);
                VfxElementTinter.SanitizeForPvP(inst, autoDestroySeconds: 2.4f);
                VfxElementTinter.ApplyElementTint(inst, prof);
            }

            // Camada extra de impacto/explosão do pacote Free Quick Effects Vol. 1 via ObjectPool + Flyweight (0 Instantiate/Destroy)
            if (lib != null)
            {
                GameObject qfx = (prof != null && prof.PullsObjects && lib.quickImplosionPrefab != null)
                    ? lib.quickImplosionPrefab
                    : (withShockwaveDome && lib.quickExplosionPrefab != null ? lib.quickExplosionPrefab : lib.quickImpactPrefab);
                if (qfx != null)
                {
                    SpellObjectPool.SpawnPooledVfx(qfx, pos, Quaternion.identity, Mathf.Clamp(scale * 0.85f, 0.4f, 1.8f), 2.0f, prof);
                }
            }

            if (withShockwaveDome)
            {
                GameObject shockRoot = new GameObject($"FragorShockwave_{prof.DialectWord}");
                shockRoot.transform.position = pos;

                // Anéis horizontais rápidos de onda de choque (ZERO cúpula/esfera sólida opaca tampando o impacto!)
                Mesh ringMesh = lib != null ? lib.shockwaveRingMesh : null;
                if (ringMesh != null)
                {
                    Material ringMat = style.CreateArcaneScrollMaterial(
                        style.OuterColor, Color.white, additive: true, alpha: 0.82f,
                        scrollX: 0.6f, scrollY: -2.2f, fresnelPower: 1.8f, fresnelIntensity: 1.0f, centerAlpha: 0.72f, hdrClamp: 2.0f, edgeFadeBottom: 0.05f, edgeFadeTop: 0.05f);
                    GameObject rObj = CreateCustomMeshObject(shockRoot.transform, "ImpactShockwaveRing", ringMesh, ringMat, Vector3.up * 0.14f, Quaternion.identity, Vector3.one);
                    float rNorm = GetNormalizedMeshScale(ringMesh, 1.0f);
                    rObj.AddComponent<ExpandingShockwave>().Configure(0.35f * scale * rNorm, 4.4f * scale * rNorm, 0.38f, fadeRenderer: true);

                    GameObject rObj2 = CreateCustomMeshObject(shockRoot.transform, "ImpactShockwaveRingUpper", ringMesh, ringMat, Vector3.up * 0.55f, Quaternion.Euler(14f, 45f, -12f), Vector3.one);
                    rObj2.AddComponent<ExpandingShockwave>().Configure(0.25f * scale * rNorm, 3.3f * scale * rNorm, 0.30f, fadeRenderer: true);
                }
                else
                {
                    GameObject ring = AddRunicRing(shockRoot.transform, 1.0f, 0.20f, style.CoreColor, style, 220f, additive: true, alpha: 0.85f);
                    ring.AddComponent<ExpandingShockwave>().Configure(0.5f * scale, 5.8f * scale, 0.38f);
                }

                // Pluma de poeira / fumaça volumétrica + faíscas subindo da cratera
                GameObject smokePlume = new GameObject("ShockwaveDustPlume");
                smokePlume.SetActive(false);
                smokePlume.transform.SetParent(shockRoot.transform, false);
                smokePlume.transform.localPosition = Vector3.up * 0.25f;
                ParticleSystem sps = smokePlume.AddComponent<ParticleSystem>();
                var sm = sps.main;
                sm.playOnAwake = false;
                sm.loop = false;
                sm.duration = 0.4f;
                sm.simulationSpace = ParticleSystemSimulationSpace.World;
                sm.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
                sm.startSpeed = new ParticleSystem.MinMaxCurve(3.8f * scale, 8.8f * scale);
                sm.startSize = new ParticleSystem.MinMaxCurve(0.85f * scale, 2.05f * scale);
                sm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                sm.startColor = new Color(0.24f, 0.20f, 0.18f, 0.62f);
                sm.gravityModifier = -0.18f;
                sm.maxParticles = 32;
                var sem = sps.emission;
                sem.rateOverTime = 0f;
                sem.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
                var ssh = sps.shape;
                ssh.shapeType = ParticleSystemShapeType.Cone;
                ssh.angle = 38f;
                ssh.radius = 0.8f * scale;
                var spsr = smokePlume.GetComponent<ParticleSystemRenderer>();
                if (spsr != null)
                {
                    spsr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                    spsr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    spsr.receiveShadows = false;
                }
                smokePlume.SetActive(true);
                sps.Play(true);

                AddPointLight(shockRoot.transform, style, 1.15f);
                if (Application.isPlaying) Object.Destroy(shockRoot, 1.65f);
            }
        }

        // ==================== 0.5 BRILHO DE CONJURAÇÃO & ACERTO EM INIMIGO (POOLED FREE QUICK EFFECTS) ====================
        public static void SpawnCastMuzzleFlash(ResolvedElementProfile prof, Vector3 pos, Vector3 dir)
        {
            // Disparo Boca de Canhão Arcana (Círculo Mágico + 2 Anéis de Pressão + Flash de Luz no mago)
            AnimeImpactFX.SpawnArcaneCannonMuzzle(prof, pos, dir);

            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            if (lib == null || lib.quickMuzzleFlashPrefab == null) return;
            Quaternion rot = dir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : Quaternion.identity;
            SpellObjectPool.SpawnPooledVfx(lib.quickMuzzleFlashPrefab, pos, rot, 0.55f, 1.1f, prof);
        }

        public static void SpawnEnemyHitSparks(ResolvedElementProfile prof, Vector3 pos)
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            if (lib == null) return;
            GameObject pfb = lib.quickSparksPrefab != null ? lib.quickSparksPrefab : lib.quickImpactPrefab;
            if (pfb == null) return;
            SpellObjectPool.SpawnPooledVfx(pfb, pos, Quaternion.identity, 0.75f, 1.2f, prof);
        }

        // ==================== 1. MINI-CÍRCULO DE OMBRO (SALVA DE ZOLTRAAK / PULSUS) ====================
        public static GameObject SpawnShoulderMiniCircle(ResolvedElementProfile prof, Vector3 pos, Vector3 dir, float life = 0.85f, float radius = 0.46f, float intensity = 2.15f)
        {
            GameObject root = new GameObject($"MiniCircle_Zoltraak_{prof?.DialectWord ?? "Arcane"}");
            root.transform.position = pos;
            root.transform.rotation = Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward, Vector3.up);

            Color elemCol = LuminousAoECircleBuilder.ResolveExactElementColor(prof);
            LuminousAoECircleBuilder.CreateZoltraakBloomCircle(root.transform, "ZoltraakRoseBloom", radius, elemCol, intensity: intensity);
            root.AddComponent<ScalePunchAndFade>().Configure(targetScale: 1.0f, punchPeak: 1.15f, punchTime: 0.09f, totalLife: life);
            if (Application.isPlaying) Object.Destroy(root, life + 0.06f);
            return root;
        }

        // ==================== 2. TRIAS — PROJÉTEIS (PULSUS LANÇA & FRAGOR COMETA) ====================
        public static GameObject BuildTriasProjectile(
            MagicCircleData circle, ResolvedElementProfile prof, Vector3 origin, Vector3 dir, bool isHeavyFragor)
        {
            ElementVisualStyle style = ElementVisualStyle.FromProfile(prof);
            GameObject root = new GameObject($"Trias_{circle.effectMode}_{prof.DialectWord}");
            root.transform.position = origin;
            root.transform.rotation = ModularSpellVfxController.ComputeSafeLookRotation(dir);

            SphereCollider col = root.AddComponent<SphereCollider>();
            col.isTrigger = true;
            col.radius = isHeavyFragor ? 0.50f : 0.28f;

            SpellVfxLibrary lib = SpellVfxLibrary.Load();

            // Camada 2: Chassi Modular VFX_Chassis_Trias + ElementVisualProfile (MaterialPropertyBlock, zero material cloning)
            GameObject triasChassis = lib != null ? lib.triasChassisPrefab : null;
            ElementVisualDatabase visualDb = lib != null && lib.elementVisualDatabase != null
                ? lib.elementVisualDatabase
                : ElementVisualDatabase.Load();
            if (triasChassis != null && visualDb != null)
            {
                ElementVisualProfile elemVisualProfile = prof != null
                    ? visualDb.GetProfile(prof)
                    : visualDb.GetProfile(circle != null && circle.element != MagicElement.None ? circle.element : MagicElement.Ignis);
                if (elemVisualProfile != null)
                {
                    GameObject chassisInst = Object.Instantiate(triasChassis, root.transform, false);
                    chassisInst.name = triasChassis.name;
                    chassisInst.transform.localPosition = Vector3.zero;
                    chassisInst.transform.localRotation = Quaternion.identity;
                    chassisInst.transform.localScale = Vector3.one * (isHeavyFragor ? 1.35f : 1.0f);

                    ModularSpellVfxController vfxController = chassisInst.GetComponent<ModularSpellVfxController>();
                    if (vfxController == null) vfxController = chassisInst.AddComponent<ModularSpellVfxController>();
                    vfxController.ApplyElement(elemVisualProfile);
                    return root;
                }
            }

            Material modularMat = lib != null ? lib.modularSpellVfxMaterial : null;
            GameObject modularPrefab = lib != null ? lib.modularProjectileVfxPrefab : null;
            ElementVFXProfile modularProfile = lib != null ? lib.GetModularElementProfile(prof) : null;

            if (modularPrefab != null && modularMat != null && modularProfile != null)
            {
                GameObject vfxInstance = Object.Instantiate(modularPrefab, root.transform, false);
                vfxInstance.name = modularPrefab.name;
                vfxInstance.transform.localPosition = Vector3.zero;
                vfxInstance.transform.localRotation = Quaternion.identity;
                vfxInstance.transform.localScale = Vector3.one * (isHeavyFragor ? 1.35f : 0.85f);
                VfxElementTinter.SanitizeForPvP(vfxInstance);

                // Remove applier interno do prefab para que o ModularVFXApplier na raiz controle toda a hierarquia (incluindo o Trail da raiz)
                ModularVFXApplier childApplier = vfxInstance.GetComponent<ModularVFXApplier>();
                if (childApplier != null)
                {
                    if (Application.isPlaying) Object.Destroy(childApplier);
                    else Object.DestroyImmediate(childApplier);
                }

                AddTrail(root, style, isHeavyFragor ? 0.48f : 0.24f, isHeavyFragor ? 0.40f : 0.24f, modularMat);

                Renderer[] allRenderers = root.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < allRenderers.Length; i++)
                {
                    if (allRenderers[i] != null)
                    {
                        allRenderers[i].enabled = true;
                        allRenderers[i].sharedMaterial = modularMat;
                    }
                }

                ModularVFXApplier applier = root.AddComponent<ModularVFXApplier>();
                applier.RefreshTargets();
                applier.ApplyProfile(modularProfile);

                AddPointLight(root.transform, style, isHeavyFragor ? 1.0f : 0.65f);
                return root;
            }

            bool isDarkCore = IsDarkCoreStyle(prof, style);
            Material coreMat = isDarkCore
                ? style.CreateParticlesUnlitMaterial(new Color(0.02f, 0.01f, 0.04f), 0.2f, additive: false, alpha: 0.96f)
                : style.CreateParticlesUnlitMaterial(Color.Lerp(style.CoreColor, Color.white, 0.5f), 2.15f, additive: true, alpha: 0.95f);
            Material auraMat = style.CreateParticlesUnlitMaterial(style.OuterColor, 1.95f, additive: true, alpha: 0.62f);

            // Prefab real do pacote Hovl Studio somado à silhueta anime
            GameObject hovlPrefab = lib != null ? lib.GetProjectilePrefab(prof) : null;
            if (hovlPrefab != null)
            {
                GameObject vfx = Object.Instantiate(hovlPrefab, root.transform, false);
                vfx.transform.localPosition = Vector3.zero;
                vfx.transform.localRotation = Quaternion.identity;
                vfx.transform.localScale = Vector3.one * (isHeavyFragor ? 0.64f : 0.36f);
                VfxElementTinter.SanitizeForPvP(vfx);
                VfxElementTinter.ApplyElementTint(vfx, prof);
            }

            if (lib != null && lib.quickProjectileTrailPrefab != null)
            {
                GameObject qTrail = Object.Instantiate(lib.quickProjectileTrailPrefab, root.transform, false);
                qTrail.transform.localPosition = Vector3.zero;
                qTrail.transform.localRotation = Quaternion.identity;
                qTrail.transform.localScale = Vector3.one * (isHeavyFragor ? 0.45f : 0.30f);
                VfxElementTinter.SanitizeForPvP(qTrail);
                VfxElementTinter.ApplyElementTint(qTrail, prof);
            }

            if (isHeavyFragor)
            {
                // FRAGOR: Prefab Hero VFX_Hero_StylizedOrb (4 camadas: Core + Shell Fresnel + DarkRibbons + Halo + Sparks) + Trail
                StylizedOrbController orbPrefab = StylizedOrbController.LoadPrefab();
                if (orbPrefab != null)
                {
                    StylizedOrbController orb = Object.Instantiate(orbPrefab, root.transform, false);
                    orb.name = $"HeroStylizedOrb_{prof.DialectWord}";
                    orb.transform.localPosition = Vector3.zero;
                    orb.transform.localRotation = Quaternion.identity;
                    orb.transform.localScale = Vector3.one * 1.05f;
                    orb.Configure(prof, isSurroundingPlayer: false);
                }
                else
                {
                    CreateMeshNoCollider(root.transform, "CometCore", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.44f, Quaternion.identity, coreMat);
                    GameObject shell = CreateMeshNoCollider(root.transform, "CometShell", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.68f, Quaternion.identity, auraMat);
                    shell.AddComponent<SpellPartAnimator>().Configure(new Vector3(140f, 220f, 95f), 0.12f, 14f);
                    AddRunicRing(root.transform, 0.66f, 0.045f, style.OuterColor, style, 360f, additive: true, alpha: 0.85f, eulerOffset: new Vector3(90f, 0f, 0f));
                    AddPointLight(root.transform, style, 1.0f);
                }

                AddTrail(root, style, 0.48f, 0.40f, modularMat);
            }
            else
            {
                // PULSUS: Lâmina cortante VFX_Wind_Crescent (especialmente Ventus, Lux, Fulgur) ou lança energética
                Mesh crescentMesh = lib != null ? lib.windCrescentMesh : null;
                if (crescentMesh != null)
                {
                    Material bladeMat = style.CreateArcaneScrollMaterial(
                        style.OuterColor, isDarkCore ? style.OuterColor : Color.white,
                        additive: !isDarkCore, alpha: 0.92f,
                        scrollX: 0.6f, scrollY: -3.0f, fresnelPower: 2.0f, fresnelIntensity: 1.5f, centerAlpha: 0.75f, hdrClamp: 2.1f, edgeFadeBottom: 0.05f, edgeFadeTop: 0.05f);
                    float cNorm = GetNormalizedMeshScale(crescentMesh, 1.15f);
                    GameObject blade = CreateCustomMeshObject(root.transform, "WindCrescentBlade", crescentMesh, bladeMat,
                        Vector3.zero, Quaternion.Euler(0f, 0f, Random.Range(-28f, 28f)), Vector3.one * cNorm);
                    blade.AddComponent<SpellPartAnimator>().Configure(new Vector3(0f, 0f, 540f), 0.06f, 16f);
                }
                else
                {
                    CreateMeshNoCollider(root.transform, "LanceCore", PrimitiveType.Capsule, Vector3.zero, new Vector3(0.11f, 0.58f, 0.11f), Quaternion.Euler(90f, 0f, 0f), coreMat);
                    CreateMeshNoCollider(root.transform, "LanceAura", PrimitiveType.Capsule, Vector3.zero, new Vector3(0.22f, 0.68f, 0.22f), Quaternion.Euler(90f, 0f, 0f), auraMat);
                }
                AddTrail(root, style, 0.24f, 0.24f, modularMat);
                AddPointLight(root.transform, style, 0.65f);
            }

            return root;
        }

        /// <summary>
        /// Telegrafia PvP para projéteis carregados com OnHitTrigger (Estilo Noita / Counter-Play justo):
        /// Anexa um duplo anel rúnico giratório + núcleo satélite na cor do elemento/fusão engatilhado,
        /// permitindo que o adversário identifique visualmente em voo que o projétil guarda uma segunda magia!
        /// </summary>
        public static GameObject AttachTriggerPayloadTelegraph(GameObject projectileRoot, SpellBlueprint onHitPayload)
        {
            if (projectileRoot == null || onHitPayload == null || onHitPayload.IsEmpty) return null;

            ResolvedElementProfile payloadProf = ElementalFusionResolver.Resolve(onHitPayload);
            SpellElementFlyweight fw = SpellElementFlyweight.Get(payloadProf);
            Material sharedAddMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);

            GameObject telegraphRoot = new GameObject($"TriggerPayloadTelegraphRing_{payloadProf.DialectWord}");
            telegraphRoot.transform.SetParent(projectileRoot.transform, false);
            telegraphRoot.transform.localPosition = Vector3.zero;
            telegraphRoot.transform.localRotation = Quaternion.identity;

            // Anel rúnico externo perpendicular à trajetória girando rápido
            GameObject ringOuter = new GameObject("TriggerOuterRuneRing");
            ringOuter.transform.SetParent(telegraphRoot.transform, false);
            LineRenderer lrOuter = ringOuter.AddComponent<LineRenderer>();
            ConfigureTelegraphRing(lrOuter, sharedAddMat, fw.PrimaryColor, fw.HdrCoreColor, radius: 0.58f, width: 0.055f, segments: 24);
            ringOuter.AddComponent<SpellPartAnimator>().Configure(new Vector3(0f, 0f, 420f), 0.10f, 16f);

            // Segundo anel inclinado giroscópico na cor do payload interno
            GameObject ringGyro = new GameObject("TriggerGyroRing");
            ringGyro.transform.SetParent(telegraphRoot.transform, false);
            ringGyro.transform.localRotation = Quaternion.Euler(55f, 35f, 0f);
            LineRenderer lrGyro = ringGyro.AddComponent<LineRenderer>();
            ConfigureTelegraphRing(lrGyro, sharedAddMat, fw.SecondaryColor, fw.HdrOuterColor, radius: 0.44f, width: 0.042f, segments: 20);
            ringGyro.AddComponent<SpellPartAnimator>().Configure(new Vector3(260f, 320f, 0f), 0f, 0f);

            return telegraphRoot;
        }

        private static void ConfigureTelegraphRing(LineRenderer lr, Material mat, Color primary, Color hdr, float radius, float width, int segments)
        {
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = segments;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.numCapVertices = 0;
            lr.sharedMaterial = mat;
            lr.startColor = primary;
            lr.endColor = hdr;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SpellElementFlyweight.ApplyColorWithPropertyBlock(lr, primary, hdr);

            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
            }
        }

        // ==================== 3. TRIAS + FLUX — PREFAB HERO ZOLTRAAK (REGRA DOS 4 TEMPOS) ====================
        public static ZoltraakBeamController SpawnHeroZoltraakBeam(
            ResolvedElementProfile prof,
            Vector3 origin,
            Vector3 dir,
            float duration,
            Transform originTransform = null,
            System.Func<Vector3> getAimDirection = null,
            MagicWorld.Core.CombatantIdentity owner = null,
            bool externallyDriven = true)
        {
            ZoltraakBeamController prefab = ZoltraakBeamController.LoadPrefab();
            if (prefab == null) return null;

            ElementVisualStyle style = ElementVisualStyle.FromProfile(prof);
            Quaternion rot = Quaternion.LookRotation(dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward, Vector3.up);
            ZoltraakBeamController inst = Object.Instantiate(prefab, origin, rot);
            inst.name = $"HeroZoltraak_{prof?.DialectWord ?? "Arcane"}";
            inst.Configure(style.CoreColor, style.OuterColor, duration, originTransform, getAimDirection, prof, owner, externallyDriven);
            return inst;
        }

        public static ZoltraakBeamRig BuildZoltraakBeam(ResolvedElementProfile prof, Vector3 origin, Vector3 dir, float duration = 3.2f)
        {
            ElementVisualStyle style = ElementVisualStyle.FromProfile(prof);
            GameObject root = new GameObject($"Zoltraak_{prof.DialectWord}");
            root.transform.position = origin;
            ZoltraakBeamRig rig = root.AddComponent<ZoltraakBeamRig>();
            rig.Initialize(prof, style, origin, dir, duration);
            return rig;
        }

        // Mantido para compatibilidade caso algo chame o método antigo
        public static GameObject BuildTriasFluxBeam(
            ResolvedElementProfile prof, out LineRenderer coreLine, out LineRenderer auraLine, out Transform impactVfx)
        {
            ZoltraakBeamRig rig = BuildZoltraakBeam(prof, Vector3.zero, Vector3.forward, 3.2f);
            coreLine = rig.CoreLine;
            auraLine = rig.AuraLine;
            impactVfx = rig.ImpactRoot;
            return rig.gameObject;
        }

        public static void UpdateBeamGeometry(LineRenderer coreLine, LineRenderer auraLine, Vector3 start, Vector3 end, ResolvedElementProfile prof)
        {
            if (coreLine == null || auraLine == null) return;
            ZoltraakBeamRig rig = coreLine.GetComponentInParent<ZoltraakBeamRig>();
            if (rig != null)
            {
                rig.UpdateBeam(start, end, Vector3.up, 0.5f);
            }
        }

        // ==================== 4. ORBIS (FLUX / PULSUS / FRAGOR — TRANSPARENTE E SEGURO) ====================
        public static GameObject BuildOrbisVisual(
            MagicCircleData circle, ResolvedElementProfile prof, Transform ownerTransform, Vector3 center, float duration)
        {
            ElementVisualStyle style = ElementVisualStyle.FromProfile(prof);
            GameObject root = new GameObject($"Orbis_{circle.effectMode}_{prof.DialectWord}");
            // Posiciona na altura do tronco (abaixo dos olhos) para nunca cruzar a câmera 1ª pessoa
            Vector3 safeCenter = ownerTransform != null ? ownerTransform.position + Vector3.up * 0.95f : center;
            root.transform.position = safeCenter;
            if (ownerTransform != null && circle.effectMode != SpellEffectMode.Fragor)
                root.transform.SetParent(ownerTransform, true);

            const float safeOrbitRadius = 3.0f; // >= 2.8m garantido

            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            GameObject shieldPrefab = lib != null ? lib.GetShieldPrefab(prof) : null;
            if (shieldPrefab != null && circle.effectMode == SpellEffectMode.Flux)
            {
                GameObject vfx = Object.Instantiate(shieldPrefab, root.transform, false);
                vfx.transform.localScale = Vector3.one * 1.65f;
                VfxElementTinter.SanitizeForPvP(vfx, isSurroundingPlayer: true);
                VfxElementTinter.ApplyElementTint(vfx, prof, isSurroundingPlayer: true);
            }

            if (circle.effectMode == SpellEffectMode.Flux)
            {
                // VFX_Arcane_Dome em AlphaBlend com Fresnel (centro transparente <= 0.35, bordas brilhantes, raio seguro 3.0m)
                Mesh domeMesh = lib != null ? lib.arcaneDomeMesh : null;
                if (domeMesh != null)
                {
                    Material domeMat = style.CreateArcaneScrollMaterial(
                        style.OuterColor, Color.Lerp(style.OuterColor, Color.white, 0.5f),
                        additive: false, alpha: 0.34f,
                        scrollX: 0.22f, scrollY: -0.65f, fresnelPower: 3.0f, fresnelIntensity: 1.85f, centerAlpha: 0.08f, hdrClamp: 1.45f, edgeFadeBottom: 0.06f, edgeFadeTop: 0.06f);
                    float dNorm = GetNormalizedMeshScale(domeMesh, safeOrbitRadius * 2.0f);
                    GameObject dome = CreateCustomMeshObject(root.transform, "OrbisArcaneDome", domeMesh, domeMat, Vector3.zero, Quaternion.identity, Vector3.one * dNorm);
                    dome.AddComponent<SpellPartAnimator>().Configure(new Vector3(0f, 28f, 0f), 0f, 0f);
                }
                AddRunicRing(root.transform, safeOrbitRadius, 0.055f, style.CoreColor, style, 95f, additive: true, alpha: 0.32f);
                AddRunicRing(root.transform, safeOrbitRadius + 0.14f, 0.042f, style.OuterColor, style, -75f, additive: true, alpha: 0.30f, eulerOffset: new Vector3(24f, 0f, 18f));
                AddParticles(root.transform, style, radius: safeOrbitRadius, rate: 16f, alphaCap: 0.32f);
            }
            else if (circle.effectMode == SpellEffectMode.Pulsus)
            {
                // 4 versões compactas (scale 0.45) do VFX_Hero_StylizedOrb orbitando no raio seguro (3.0m) na altura do tronco
                StylizedOrbController orbPrefab = StylizedOrbController.LoadPrefab();
                Material fallbackOrbMat = orbPrefab == null ? style.CreateParticlesUnlitMaterial(style.OuterColor, 1.8f, additive: true, alpha: 0.34f) : null;
                GameObject spinner = new GameObject("OrbitalRing");
                spinner.transform.SetParent(root.transform, false);
                spinner.AddComponent<SpellPartAnimator>().Configure(new Vector3(0f, 185f, 0f), 0f, 0f);
                for (int i = 0; i < 4; i++)
                {
                    float a = i * 90f * Mathf.Deg2Rad;
                    Vector3 lp = new Vector3(Mathf.Cos(a) * safeOrbitRadius, 0f, Mathf.Sin(a) * safeOrbitRadius);
                    if (orbPrefab != null)
                    {
                        StylizedOrbController orb = Object.Instantiate(orbPrefab, spinner.transform, false);
                        orb.name = $"OrbitalHeroOrb_{i}";
                        orb.transform.localPosition = lp;
                        orb.transform.localScale = Vector3.one * 0.45f;
                        orb.Configure(prof, isSurroundingPlayer: true);
                    }
                    else
                    {
                        CreateMeshNoCollider(spinner.transform, $"Orb_{i}", PrimitiveType.Sphere, lp, Vector3.one * 0.32f, Quaternion.identity, fallbackOrbMat);
                    }
                }
                AddRunicRing(root.transform, safeOrbitRadius, 0.042f, style.OuterColor, style, -65f, additive: true, alpha: 0.32f);
            }
            else // Fragor: Nova radial 360° com VFX_Shockwave_Ring começando fora da câmera (2.4m -> 5.6m)
            {
                Mesh ringMesh = lib != null ? lib.shockwaveRingMesh : null;
                if (ringMesh != null)
                {
                    Material ringMat = style.CreateArcaneScrollMaterial(
                        style.OuterColor, Color.white, additive: true, alpha: 0.34f,
                        scrollX: 0.5f, scrollY: -2.0f, fresnelPower: 2.0f, fresnelIntensity: 1.2f, centerAlpha: 0.8f, hdrClamp: 1.45f, edgeFadeBottom: 0.05f, edgeFadeTop: 0.05f);
                    float rNorm = GetNormalizedMeshScale(ringMesh, 1.0f);
                    GameObject sw = CreateCustomMeshObject(root.transform, "OrbisShockwaveRing", ringMesh, ringMat, Vector3.zero, Quaternion.identity, Vector3.one);
                    sw.AddComponent<ExpandingShockwave>().Configure(2.4f * rNorm, 5.6f * rNorm, 0.45f, fadeRenderer: true);
                }
                GameObject ring = AddRunicRing(root.transform, 1.0f, 0.14f, style.OuterColor, style, 180f, additive: true, alpha: 0.34f);
                ring.AddComponent<ExpandingShockwave>().Configure(startScale: 2.4f, endScale: 5.6f, duration: 0.45f);
                AddParticles(root.transform, style, radius: 2.8f, rate: 24f, alphaCap: 0.34f);
            }

            VfxElementTinter.ApplyElementTint(root, prof, isSurroundingPlayer: true);
            AddPointLight(root.transform, style, 0.30f);
            if (Application.isPlaying) Object.Destroy(root, duration);
            return root;
        }

        // ==================== 5. PENTA — PILAR CELESTIAL / CATACLISMO ====================
        public static GameObject BuildPentaVisual(
            MagicCircleData circle, ResolvedElementProfile prof, Vector3 center, float radius, float duration)
        {
            ElementVisualStyle style = ElementVisualStyle.FromProfile(prof);
            GameObject root = new GameObject($"Penta_{circle.effectMode}_{prof.DialectWord}");
            root.transform.position = center;

            PentaCataclysmDriver driver = root.AddComponent<PentaCataclysmDriver>();
            driver.Initialize(circle, prof, style, radius, duration);

            if (Application.isPlaying) Object.Destroy(root, duration + 0.2f);
            return root;
        }

        // ==================== 6. QUADRA — MURALHA / PRISÃO COM BRILHO RÚNICO ====================
        public static GameObject BuildQuadraStructure(
            MagicCircleData circle, ResolvedElementProfile prof, Vector3 basePos, Vector3 forward, float duration)
        {
            ElementVisualStyle style = ElementVisualStyle.FromProfile(prof);
            GameObject root = new GameObject($"Quadra_{circle.effectMode}_{prof.DialectWord}");
            root.transform.position = basePos;

            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            root.transform.rotation = Quaternion.LookRotation(flatFwd.normalized, Vector3.up);

            Material coreMat = style.CreateCoreMaterial();
            Material outerMat = style.CreateOuterMaterial();

            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh spikeMesh = lib != null ? lib.crystalSpikeMesh : null;
            Material crystalMat = spikeMesh != null
                ? style.CreateArcaneScrollMaterial(
                    style.OuterColor, Color.Lerp(style.CoreColor, Color.white, 0.45f),
                    additive: false, alpha: 0.86f,
                    scrollX: 0.15f, scrollY: -0.9f, fresnelPower: 2.4f, fresnelIntensity: 2.0f, centerAlpha: 0.72f, hdrClamp: 1.85f, edgeFadeBottom: 0.02f, edgeFadeTop: 0.02f)
                : null;

            bool isWall = circle.location == CastLocation.Surgo;
            if (isWall)
            {
                for (int x = -2; x <= 2; x++)
                {
                    if (spikeMesh != null)
                    {
                        float sNorm = GetNormalizedMeshScale(spikeMesh, 2.65f);
                        Vector3 lp = new Vector3(x * 0.82f, 0f, 0f);
                        Quaternion tilt = Quaternion.Euler(Random.Range(-10f, 10f), x * 24f, Random.Range(-12f, 12f));
                        GameObject spike = CreateCustomMeshObject(root.transform, $"CrystalWallSpike_{x}", spikeMesh, crystalMat, lp, tilt, Vector3.one * (sNorm * Random.Range(0.88f, 1.15f)));
                        BoxCollider bc = spike.AddComponent<BoxCollider>();
                        bc.size = Vector3.one * (0.85f / Mathf.Max(0.1f, sNorm));
                        spike.AddComponent<RiseFromGround>().Configure(0.16f + Mathf.Abs(x) * 0.04f);
                    }
                    else
                    {
                        for (int y = 0; y < 3; y++)
                        {
                            Vector3 lp = new Vector3(x * 0.80f, 0.42f + y * 0.80f, 0f);
                            GameObject blk = AddSolidBlock(root.transform, $"WallBlk_{x}_{y}", lp, new Vector3(0.78f, 0.78f, 0.72f), (x + y) % 2 == 0 ? coreMat : outerMat);
                            blk.AddComponent<RiseFromGround>().Configure(0.16f + Mathf.Abs(x) * 0.035f);
                        }
                    }
                }
                AddRunicRing(root.transform, 2.2f, 0.055f, style.OuterColor, style, 95f, additive: true, alpha: 0.75f);
            }
            else
            {
                int pillars = 6;
                float ringR = 2.15f;
                for (int i = 0; i < pillars; i++)
                {
                    float a = (360f / pillars) * i * Mathf.Deg2Rad;
                    if (spikeMesh != null)
                    {
                        float sNorm = GetNormalizedMeshScale(spikeMesh, 3.0f);
                        Vector3 lp = new Vector3(Mathf.Cos(a) * ringR, 0f, Mathf.Sin(a) * ringR);
                        // Inclina levemente as estacas para fora/dentro com variação natural
                        Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        Quaternion tilt = Quaternion.LookRotation(outward, Vector3.up) * Quaternion.Euler(Random.Range(-14f, 12f), 0f, Random.Range(-8f, 8f));
                        GameObject spike = CreateCustomMeshObject(root.transform, $"CrystalCageSpike_{i}", spikeMesh, crystalMat, lp, tilt, Vector3.one * (sNorm * Random.Range(0.90f, 1.12f)));
                        BoxCollider bc = spike.AddComponent<BoxCollider>();
                        bc.size = Vector3.one * (0.85f / Mathf.Max(0.1f, sNorm));
                        spike.AddComponent<RiseFromGround>().Configure(0.14f + i * 0.04f);
                    }
                    else
                    {
                        Vector3 lp = new Vector3(Mathf.Cos(a) * ringR, 1.42f, Mathf.Sin(a) * ringR);
                        GameObject pillar = AddSolidBlock(root.transform, $"CagePillar_{i}", lp, new Vector3(0.78f, 2.85f, 0.78f), i % 2 == 0 ? coreMat : outerMat);
                        pillar.AddComponent<RiseFromGround>().Configure(0.14f + i * 0.04f);
                    }
                }

                AddRunicRing(root.transform, ringR + 0.22f, 0.08f, style.OuterColor, style, 175f, additive: true, alpha: 0.80f);
            }

            GameObject barrierVfx = lib != null ? lib.GetBarrierPrefab(prof) : null;
            if (barrierVfx != null)
            {
                GameObject vfx = Object.Instantiate(barrierVfx, root.transform, false);
                vfx.transform.localScale = Vector3.one * 0.68f;
                VfxElementTinter.SanitizeForPvP(vfx, isSurroundingPlayer: true);
                VfxElementTinter.ApplyElementTint(vfx, prof, isSurroundingPlayer: true);
            }
            AddParticles(root.transform, style, radius: 2.0f, rate: 22f, alphaCap: 0.70f);
            AddPointLight(root.transform, style, 0.9f);
            if (Application.isPlaying) Object.Destroy(root, duration);
            return root;
        }

        // ==================== HELPERS DE GEOMETRIA ANIME ====================
        internal static bool IsDarkCoreStyle(ResolvedElementProfile prof, ElementVisualStyle style)
        {
            if (prof != null && (prof.Fusion == ElementalFusion.Nihil || prof.Fusion == ElementalFusion.Eclipsa || prof.Fusion == ElementalFusion.Cineris || prof.BaseElement == MagicElement.Umbra))
                return true;
            return style != null && (style.Motif == VisualArchetypeMotif.BlackHole || style.Motif == VisualArchetypeMotif.ShadowVoid || style.Motif == VisualArchetypeMotif.Eclipse);
        }

        internal static void BuildMagicCircleDisc(Transform parent, ElementVisualStyle style, float radius, float lineWidth, float spinSpeed)
        {
            GameObject disc = new GameObject("MagicCircleDisc");
            disc.transform.SetParent(parent, false);
            disc.AddComponent<SpellPartAnimator>().Configure(new Vector3(0f, 0f, spinSpeed), 0f, 0f);

            // Anel externo + anel interno no plano XY (perpendicular à mira +Z)
            CreatePolygonLine(disc.transform, "OuterRing", 32, radius, 0f, lineWidth, style.OuterColor, style, xyPlane: true, additive: true, alpha: 0.92f);
            CreatePolygonLine(disc.transform, "InnerRing", 24, radius * 0.76f, 0f, lineWidth * 0.72f, style.CoreColor, style, xyPlane: true, additive: true, alpha: 0.88f);
            // Hexagrama (2 triângulos invertidos estilo Frieren)
            CreatePolygonLine(disc.transform, "HexA", 3, radius * 0.92f, 90f, lineWidth * 0.68f, style.OuterColor, style, xyPlane: true, additive: true, alpha: 0.85f);
            CreatePolygonLine(disc.transform, "HexB", 3, radius * 0.92f, -90f, lineWidth * 0.68f, style.CoreColor, style, xyPlane: true, additive: true, alpha: 0.85f);
        }

        internal static LineRenderer CreatePolygonLine(
            Transform parent, string name, int sides, float radius, float angleOffsetDeg,
            float width, Color col, ElementVisualStyle style, bool xyPlane, bool additive = true, float alpha = 0.9f)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.material = style.CreateParticlesUnlitMaterial(col, 2.0f, additive, alpha);
            lr.startColor = Color.white;
            lr.endColor = Color.white;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.positionCount = sides;
            for (int i = 0; i < sides; i++)
            {
                float rad = (angleOffsetDeg + (360f / sides) * i) * Mathf.Deg2Rad;
                float a = Mathf.Cos(rad) * radius;
                float b = Mathf.Sin(rad) * radius;
                lr.SetPosition(i, xyPlane ? new Vector3(a, b, 0f) : new Vector3(a, 0f, b));
            }
            return lr;
        }

        internal static GameObject CreateCustomMeshObject(
            Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        public static float GetNormalizedMeshScale(Mesh mesh, float targetMaxExtent)
        {
            if (mesh == null) return targetMaxExtent;
            Vector3 sz = mesh.bounds.size;
            float maxAxis = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
            if (maxAxis < 0.001f) return targetMaxExtent;
            return targetMaxExtent / maxAxis;
        }

        internal static GameObject CreateMeshNoCollider(Transform parent, string name, PrimitiveType type, Vector3 lp, Vector3 scale, Quaternion rot, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lp;
            go.transform.localRotation = rot;
            go.transform.localScale = scale;
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                if (Application.isPlaying) Object.Destroy(c);
                else Object.DestroyImmediate(c);
            }
            Renderer r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        private static GameObject AddSolidBlock(Transform parent, string name, Vector3 lp, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = lp;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        internal static GameObject AddRunicRing(
            Transform parent, float r, float width, Color col, ElementVisualStyle style, float spinSpeed,
            bool additive = true, float alpha = 0.85f, Vector3 eulerOffset = default)
        {
            GameObject go = new GameObject("RunicRing");
            go.transform.SetParent(parent, false);
            go.transform.localRotation = Quaternion.Euler(eulerOffset);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.material = style.CreateParticlesUnlitMaterial(col, 1.95f, additive, alpha);
            lr.startColor = Color.white;
            lr.endColor = Color.white;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            const int segs = 32;
            lr.positionCount = segs;
            for (int i = 0; i < segs; i++)
            {
                float a = (360f * i / segs) * Mathf.Deg2Rad;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
            go.AddComponent<SpellPartAnimator>().Configure(new Vector3(0f, spinSpeed, 0f), 0f, 0f);
            return go;
        }

        private static void AddTrail(GameObject go, ElementVisualStyle style, float width, float time, Material sharedMaterialOverride = null)
        {
            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = time;
            tr.startWidth = width;
            tr.endWidth = 0.015f;
            tr.sharedMaterial = sharedMaterialOverride != null
                ? sharedMaterialOverride
                : style.CreateParticlesUnlitMaterial(style.OuterColor, 1.95f, additive: true, alpha: 0.85f);
            tr.startColor = Color.white;
            tr.endColor = new Color(1f, 1f, 1f, 0f);
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        internal static void AddParticles(Transform parent, ElementVisualStyle style, float radius, float rate, float alphaCap = 0.85f)
        {
            GameObject pGo = new GameObject("SpellParticles");
            pGo.transform.SetParent(parent, false);
            ParticleSystem ps = pGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.52f;
            main.startSize = 0.12f;
            main.startSpeed = style.ParticlesPullInward ? -2.2f : 2.0f;
            main.gravityModifier = style.ParticlesRise ? -0.55f : 0.15f;
            Color c1 = new Color(style.CoreColor.r, style.CoreColor.g, style.CoreColor.b, alphaCap);
            Color c2 = new Color(style.ParticleColor.r, style.ParticleColor.g, style.ParticleColor.b, alphaCap);
            main.startColor = new ParticleSystem.MinMaxGradient(c1, c2);
            main.maxParticles = 48;
            var em = ps.emission;
            em.rateOverTime = rate;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = radius;
            pGo.GetComponent<ParticleSystemRenderer>().material = style.CreateParticlesUnlitMaterial(Color.white, 1.6f, additive: true, alpha: alphaCap);
            ps.Play();
        }

        internal static void AddPointLight(Transform parent, ElementVisualStyle style, float mult)
        {
            if (!style.HasPointLight) return;
            GameObject lGo = new GameObject("SpellLight");
            lGo.transform.SetParent(parent, false);
            Light l = lGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = style.OuterColor;
            l.intensity = Mathf.Min(2.4f, style.LightIntensity * mult);
            l.range = Mathf.Min(8.0f, style.LightRange);
        }
    }

    /// <summary>
    /// Rig completo do Feixe Estilo Zoltraak (Frieren) com duração estendida (2.8s..4.0s):
    /// 1) Muzzle Blast explosivo no cajado (anel de choque grande + burst de partículas + flash breve HDR-clamped)
    /// 2) Curva de intensidade: Abertura explosiva (0..0.15s -> 1.35x -> 1.0x), Sustentação pulsante, Encerramento (últimos 0.35s)
    /// 3) Núcleo Interno Branco HDR (ou Negro Abissal em Nihil/Umbra) + Aura Elemental Externa 2.8x
    /// 4) 6 Anéis de Choque deslizando em alta velocidade + 2 Fitas Espiraladas (hélice dupla / Fulgur)
    /// 5) Zona de Impacto Explosivo Contínuo alinhada à superfície (cúpula pulsando + anéis de pressão + Hovl + estilhaços)
    /// 6) Descarga Final (Clímax) no encerramento
    /// </summary>
    public sealed class ZoltraakBeamRig : MonoBehaviour
    {
        private const int SlidingRingCount = 6;
        private const int ImpactRingCount = 2;

        private ResolvedElementProfile _profile;
        private ElementVisualStyle _style;
        private Transform _castCircleRoot;
        private Light _muzzleFlashLight;
        private LineRenderer _coreLine;
        private LineRenderer _auraLine;
        private readonly LineRenderer[] _spiralLines = new LineRenderer[2];
        private readonly Transform[] _slidingRings = new Transform[SlidingRingCount];
        private Transform _impactRoot;
        private Transform _impactDome;
        private Transform _impactCone;
        private Transform _helixMeshRoot;
        private float _helixBaseLength = 1f;
        private float _helixRadialScale = 0.5f;
        private bool _helixAlongY;
        private readonly Transform[] _impactSurfaceRings = new Transform[ImpactRingCount];
        private float _spawnTime;
        private float _duration = 3.2f;
        private Vector3 _start;
        private Vector3 _end;
        private Vector3 _lastNormal = Vector3.up;
        private bool _climaxFired;

        public LineRenderer CoreLine => _coreLine;
        public LineRenderer AuraLine => _auraLine;
        public Transform ImpactRoot => _impactRoot;
        public float Duration => _duration;

        public void Initialize(ResolvedElementProfile prof, ElementVisualStyle style, Vector3 origin, Vector3 dir, float duration = 3.2f)
        {
            _profile = prof;
            _style = style;
            _duration = Mathf.Clamp(duration, 1.5f, 4.5f);
            _spawnTime = Time.time;
            _start = origin;
            Vector3 fwd = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
            _end = origin + fwd * 20f;

            bool isDarkCore = SpellVisualAssembler.IsDarkCoreStyle(prof, style);

            // 1. Círculo de Disparo perpendicular à mira na ponta do cajado + Muzzle Blast explosivo
            GameObject ccGo = new GameObject("ZoltraakCastCircle");
            ccGo.transform.SetParent(transform, false);
            _castCircleRoot = ccGo.transform;
            SpellVisualAssembler.BuildMagicCircleDisc(_castCircleRoot, style, radius: 0.58f, lineWidth: 0.030f, spinSpeed: 460f);
            SpawnMuzzleBlast(origin + fwd * 0.45f, fwd, style, isDarkCore);

            // 2. Núcleo Interno (Branco HDR 2.25x, ou Negro Abissal Alpha Blend em Nihil/Umbra)
            _coreLine = CreateWorldLine("ZoltraakCore", 0.18f, 0.12f,
                isDarkCore
                    ? style.CreateParticlesUnlitMaterial(new Color(0.01f, 0.005f, 0.02f), 0.15f, additive: false, alpha: 0.98f)
                    : style.CreateParticlesUnlitMaterial(Color.white, 2.25f, additive: true, alpha: 0.98f));

            // 3. Aura Elemental Externa (2.8x mais larga)
            _auraLine = CreateWorldLine("ZoltraakAura", 0.50f, 0.36f,
                style.CreateParticlesUnlitMaterial(style.OuterColor, 2.05f, additive: true, alpha: 0.72f));

            // 4. 6 Anéis de Choque Deslizantes ao longo do feixe (VFX_Shockwave_Ring ou anel rúnico)
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh ringMesh = lib != null ? lib.shockwaveRingMesh : null;
            for (int i = 0; i < SlidingRingCount; i++)
            {
                GameObject rGo = new GameObject($"ShockRing_{i}");
                rGo.transform.SetParent(transform, false);
                Color ringCol = (i % 2 == 0) ? style.OuterColor : (isDarkCore ? style.OuterColor : Color.white);
                if (ringMesh != null)
                {
                    Material rMat = style.CreateArcaneScrollMaterial(
                        ringCol, Color.white, additive: true, alpha: 0.85f,
                        scrollX: 0.5f, scrollY: -2.0f, fresnelPower: 1.8f, fresnelIntensity: 1.1f, centerAlpha: 0.85f, hdrClamp: 2.0f, edgeFadeBottom: 0.05f, edgeFadeTop: 0.05f);
                    float rNorm = SpellVisualAssembler.GetNormalizedMeshScale(ringMesh, 0.95f);
                    SpellVisualAssembler.CreateCustomMeshObject(rGo.transform, "ShockRingMesh", ringMesh, rMat, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), Vector3.one * rNorm);
                }
                else
                {
                    SpellVisualAssembler.CreatePolygonLine(rGo.transform, "Ring", 24, 0.44f, 0f, 0.038f, ringCol, style, xyPlane: true, additive: true, alpha: 0.88f);
                }
                _slidingRings[i] = rGo.transform;
            }

            // 5. Malha 3D VFX_Zoltraak_Helix girando ao longo do feixe + 2 Fitas Espiraladas
            Mesh helixMesh = lib != null ? lib.zoltraakHelixMesh : null;
            if (helixMesh != null)
            {
                Vector3 hSz = helixMesh.bounds.size;
                _helixAlongY = hSz.y >= hSz.z && hSz.y >= hSz.x;
                _helixBaseLength = Mathf.Max(0.1f, _helixAlongY ? hSz.y : Mathf.Max(hSz.z, hSz.x));
                float crossMax = Mathf.Max(0.1f, _helixAlongY ? Mathf.Max(hSz.x, hSz.z) : Mathf.Max(hSz.x, hSz.y));
                _helixRadialScale = 0.85f / crossMax;

                Material helixMat = style.CreateArcaneScrollMaterial(
                    style.OuterColor, isDarkCore ? style.ParticleColor : Color.white,
                    additive: true, alpha: 0.86f,
                    scrollX: 0.45f, scrollY: -3.6f, fresnelPower: 2.2f, fresnelIntensity: 1.4f, centerAlpha: 0.72f, hdrClamp: 2.15f, edgeFadeBottom: 0.12f, edgeFadeTop: 0.12f);
                GameObject hGo = SpellVisualAssembler.CreateCustomMeshObject(transform, "ZoltraakHelixMesh", helixMesh, helixMat, Vector3.zero, Quaternion.identity, Vector3.one);
                _helixMeshRoot = hGo.transform;
            }

            for (int s = 0; s < 2; s++)
            {
                Color spCol = s == 0 ? style.OuterColor : (isDarkCore ? style.ParticleColor : Color.Lerp(style.OuterColor, Color.white, 0.45f));
                _spiralLines[s] = CreateWorldLine($"SpiralRibbon_{s}", 0.058f, 0.034f,
                    style.CreateParticlesUnlitMaterial(spCol, 2.0f, additive: true, alpha: 0.85f));
            }

            // 6. Zona de Impacto Explosivo Contínuo (VFX_Impact_Cone + cúpula pulsando + anéis de superfície + Hovl + estilhaços)
            GameObject impGo = new GameObject("ZoltraakImpact");
            impGo.transform.SetParent(transform, false);
            _impactRoot = impGo.transform;

            Mesh domeMesh = lib != null ? lib.arcaneDomeMesh : null;
            Material impactDomeMat = style.CreateArcaneScrollMaterial(
                style.OuterColor, Color.white, additive: true, alpha: 0.36f,
                scrollX: 0.4f, scrollY: -2.0f, fresnelPower: 2.5f, fresnelIntensity: 1.5f, centerAlpha: 0.14f, hdrClamp: 1.95f);
            GameObject domeGo = domeMesh != null
                ? SpellVisualAssembler.CreateCustomMeshObject(_impactRoot, "ImpactShockDome", domeMesh, impactDomeMat, Vector3.zero, Quaternion.identity, Vector3.one * SpellVisualAssembler.GetNormalizedMeshScale(domeMesh, 0.95f))
                : SpellVisualAssembler.CreateMeshNoCollider(_impactRoot, "ImpactShockDome", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.85f, Quaternion.identity, impactDomeMat);
            _impactDome = domeGo.transform;

            Mesh coneMesh = lib != null ? lib.impactConeMesh : null;
            if (coneMesh != null)
            {
                Material coneMat = style.CreateArcaneScrollMaterial(
                    style.OuterColor, isDarkCore ? style.ParticleColor : Color.white,
                    additive: true, alpha: 0.84f,
                    scrollX: 0.5f, scrollY: -3.4f, fresnelPower: 2.0f, fresnelIntensity: 1.4f, centerAlpha: 0.65f, hdrClamp: 2.15f, edgeFadeBottom: 0.08f, edgeFadeTop: 0.16f);
                float cNorm = SpellVisualAssembler.GetNormalizedMeshScale(coneMesh, 1.45f);
                GameObject coneGo = SpellVisualAssembler.CreateCustomMeshObject(_impactRoot, "ImpactConeMesh", coneMesh, coneMat, Vector3.zero, Quaternion.identity, Vector3.one * cNorm);
                _impactCone = coneGo.transform;
            }

            for (int i = 0; i < ImpactRingCount; i++)
            {
                GameObject srGo = new GameObject($"ImpactSurfaceRing_{i}");
                srGo.transform.SetParent(_impactRoot, false);
                SpellVisualAssembler.CreatePolygonLine(srGo.transform, "SurfaceRing", 28, 1.0f, 0f, 0.075f,
                    i == 0 ? (isDarkCore ? style.OuterColor : Color.white) : style.OuterColor,
                    style, xyPlane: false, additive: true, alpha: 0.85f);
                _impactSurfaceRings[i] = srGo.transform;
            }

            GameObject hitPrefab = lib != null ? lib.GetHitPrefab(prof) : null;
            if (hitPrefab != null)
            {
                GameObject vfx = Instantiate(hitPrefab, _impactRoot, false);
                vfx.transform.localScale = Vector3.one * 0.72f;
                VfxElementTinter.SanitizeForPvP(vfx);
                VfxElementTinter.ApplyElementTint(vfx, prof);
            }
            SpellVisualAssembler.AddParticles(_impactRoot, style, radius: 0.55f, rate: 46f, alphaCap: 0.90f);
            SpellVisualAssembler.AddPointLight(_impactRoot, style, 1.25f);

            UpdateBeam(_start, _end, Vector3.up, 0f);
        }

        private void SpawnMuzzleBlast(Vector3 pos, Vector3 fwd, ElementVisualStyle style, bool isDarkCore)
        {
            // Anel de choque grande (VFX_Shockwave_Ring) expandindo de 0.2 -> 2.5 a partir do círculo do cajado
            GameObject blastGo = new GameObject("ZoltraakMuzzleBlast");
            blastGo.transform.SetParent(transform, false);
            blastGo.transform.position = pos;
            blastGo.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);

            Color blastCol = isDarkCore ? style.OuterColor : Color.Lerp(style.OuterColor, Color.white, 0.35f);
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh ringMesh = lib != null ? lib.shockwaveRingMesh : null;
            if (ringMesh != null)
            {
                Material blastMat = style.CreateArcaneScrollMaterial(
                    blastCol, Color.white, additive: true, alpha: 0.88f,
                    scrollX: 0.6f, scrollY: -2.5f, fresnelPower: 1.8f, fresnelIntensity: 1.2f, centerAlpha: 0.85f, hdrClamp: 2.1f, edgeFadeBottom: 0.05f, edgeFadeTop: 0.05f);
                float rNorm = SpellVisualAssembler.GetNormalizedMeshScale(ringMesh, 1.0f);
                GameObject ringObj = SpellVisualAssembler.CreateCustomMeshObject(blastGo.transform, "MuzzleShockwaveRingMesh", ringMesh, blastMat, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), Vector3.one);
                ringObj.AddComponent<ExpandingShockwave>().Configure(0.20f * rNorm, 2.50f * rNorm, 0.26f, fadeRenderer: true);
            }
            else
            {
                SpellVisualAssembler.CreatePolygonLine(blastGo.transform, "MuzzleShockRing", 32, 1.0f, 0f, 0.085f, blastCol, style, xyPlane: true, additive: true, alpha: 0.82f);
                blastGo.AddComponent<ExpandingShockwave>().Configure(0.25f, 2.2f, 0.24f);
            }

            // Burst rápido de partículas elementais
            GameObject pGo = new GameObject("MuzzleBurstParticles");
            pGo.transform.SetParent(blastGo.transform, false);
            ParticleSystem ps = pGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.35f;
            main.startLifetime = 0.32f;
            main.startSize = 0.08f;
            main.startSpeed = 4.2f;
            main.startColor = new ParticleSystem.MinMaxGradient(blastCol, style.ParticleColor);
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 22) });
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 32f;
            sh.radius = 0.18f;
            pGo.GetComponent<ParticleSystemRenderer>().material = style.CreateParticlesUnlitMaterial(Color.white, 1.6f, additive: true, alpha: 0.78f);
            if (Application.isPlaying) ps.Play();

            // Flash breve da PointLight (clampado em 2.1f para nunca cegar a câmera)
            GameObject lGo = new GameObject("MuzzleFlashLight");
            lGo.transform.SetParent(_castCircleRoot, false);
            _muzzleFlashLight = lGo.AddComponent<Light>();
            _muzzleFlashLight.type = LightType.Point;
            _muzzleFlashLight.color = style.OuterColor;
            _muzzleFlashLight.intensity = 2.1f;
            _muzzleFlashLight.range = 6.5f;

            if (Application.isPlaying) Destroy(blastGo, 0.55f);
        }

        public static float EvaluateIntensityEnvelope(float elapsed, float duration)
        {
            const float openTime = 0.15f;
            const float closeTime = 0.35f;

            if (elapsed < openTime)
            {
                // Abertura explosiva: nasce fino -> estoura para 1.35x -> estabiliza em 1.0x
                if (elapsed < 0.08f)
                    return Mathf.Lerp(0.28f, 1.35f, elapsed / 0.08f);
                return Mathf.Lerp(1.35f, 1.0f, (elapsed - 0.08f) / (openTime - 0.08f));
            }

            float remaining = duration - elapsed;
            if (remaining <= closeTime)
            {
                // Encerramento: pico final de brilho/espessura e afina até 0
                float closeElapsed = closeTime - Mathf.Max(0f, remaining);
                if (closeElapsed < 0.09f)
                    return Mathf.Lerp(1.0f, 1.24f, closeElapsed / 0.09f);
                return Mathf.Lerp(1.24f, 0.0f, (closeElapsed - 0.09f) / (closeTime - 0.09f));
            }

            return 1.0f;
        }

        public void UpdateBeam(Vector3 start, Vector3 end, Vector3 hitNormal = default, float elapsedOverride = -1f)
        {
            _start = start;
            _end = end;
            if (hitNormal.sqrMagnitude > 0.001f) _lastNormal = hitNormal.normalized;

            Vector3 delta = end - start;
            float dist = Mathf.Max(0.25f, delta.magnitude);
            Vector3 fwd = delta / dist;
            Quaternion beamRot = Quaternion.LookRotation(fwd, Vector3.up);

            Vector3 perpA = Vector3.Cross(fwd, Vector3.up);
            if (perpA.sqrMagnitude < 0.001f) perpA = Vector3.right;
            perpA.Normalize();
            Vector3 perpB = Vector3.Cross(fwd, perpA).normalized;

            float age = elapsedOverride >= 0f ? elapsedOverride : (Time.time - _spawnTime);
            float envWidth = EvaluateIntensityEnvelope(age, _duration);
            float pulse = 1.0f + Mathf.Sin(Time.time * 38f) * 0.14f;

            // Flash inicial da luz do cajado decai em 0.18s
            if (_muzzleFlashLight != null)
            {
                _muzzleFlashLight.intensity = age < 0.18f ? Mathf.Lerp(2.1f, 0.45f, age / 0.18f) : 0.45f * Mathf.Clamp01(envWidth);
            }

            // 1. Círculo no cajado com punch 0 -> 1.28 -> 1.0 e fade no encerramento
            if (_castCircleRoot != null)
            {
                _castCircleRoot.position = start + fwd * 0.35f;
                _castCircleRoot.rotation = beamRot;
                float punchScale = age < 0.07f
                    ? Mathf.Lerp(0f, 1.28f, age / 0.07f)
                    : (age < 0.13f ? Mathf.Lerp(1.28f, 1.0f, (age - 0.07f) / 0.06f) : Mathf.Clamp01(envWidth * 1.15f));
                _castCircleRoot.localScale = Vector3.one * punchScale;
            }

            // 2 & 3. Núcleo + Aura seguindo a curva de abertura explosiva / sustentação / encerramento
            const int beamPts = 14;
            _coreLine.positionCount = beamPts;
            _auraLine.positionCount = beamPts;
            _coreLine.widthMultiplier = Mathf.Max(0.005f, 0.18f * envWidth * pulse);
            _auraLine.widthMultiplier = Mathf.Max(0.01f, 0.50f * envWidth * (0.94f + Mathf.Sin(Time.time * 28f + 1.1f) * 0.12f));

            for (int i = 0; i < beamPts; i++)
            {
                float t = (float)i / (beamPts - 1);
                Vector3 p = Vector3.Lerp(start, end, t);
                if (i > 0 && i < beamPts - 1 && _style.IsElectricZigZag)
                {
                    p += perpA * Random.Range(-0.30f, 0.30f) + perpB * Random.Range(-0.30f, 0.30f);
                }
                _coreLine.SetPosition(i, p);
                _auraLine.SetPosition(i, p);
            }

            // 4. Anéis de Choque deslizando em alta velocidade ao longo do feixe
            for (int i = 0; i < SlidingRingCount; i++)
            {
                Transform r = _slidingRings[i];
                if (r == null) continue;
                float u = ((Time.time * 2.6f) + (float)i / SlidingRingCount) % 1.0f;
                r.position = Vector3.Lerp(start + fwd * 0.4f, end, u);
                r.rotation = beamRot;
                float s = Mathf.Lerp(0.45f, 1.55f, u) * Mathf.Clamp(envWidth, 0.2f, 1.35f);
                r.localScale = Vector3.one * s;
            }

            // 5a. Atualiza VFX_Zoltraak_Helix esticada ao longo do feixe e girando rápido no eixo longitudinal
            if (_helixMeshRoot != null)
            {
                _helixMeshRoot.position = Vector3.Lerp(start + fwd * 0.35f, end, 0.5f);
                Quaternion align = _helixAlongY
                    ? beamRot * Quaternion.Euler(90f, 0f, 0f) * Quaternion.Euler(0f, Time.time * 720f, 0f)
                    : beamRot * Quaternion.Euler(0f, 0f, Time.time * 720f);
                _helixMeshRoot.rotation = align;
                float lenScale = Mathf.Max(0.2f, dist - 0.35f) / _helixBaseLength;
                float radScale = _helixRadialScale * Mathf.Clamp(envWidth, 0.15f, 1.35f);
                _helixMeshRoot.localScale = _helixAlongY
                    ? new Vector3(radScale, lenScale, radScale)
                    : new Vector3(radScale, radScale, lenScale);
            }

            // 5b. Dupla hélice espiralada (ou arco elétrico em Fulgur)
            const int spiralPts = 28;
            float turns = Mathf.Clamp(dist * 0.34f, 2.5f, 10f);
            for (int s = 0; s < 2; s++)
            {
                LineRenderer lr = _spiralLines[s];
                lr.positionCount = spiralPts;
                lr.widthMultiplier = Mathf.Max(0.005f, 0.058f * envWidth);
                float phase = s * Mathf.PI + Time.time * 20f;
                for (int i = 0; i < spiralPts; i++)
                {
                    float t = (float)i / (spiralPts - 1);
                    Vector3 center = Vector3.Lerp(start + fwd * 0.35f, end, t);
                    float env = Mathf.Sin(t * Mathf.PI);
                    if (_style.IsElectricZigZag)
                    {
                        float amp = 0.58f * env * envWidth;
                        center += perpA * Random.Range(-amp, amp) + perpB * Random.Range(-amp, amp);
                    }
                    else
                    {
                        float angle = t * turns * Mathf.PI * 2f - phase;
                        float rad = 0.40f * Mathf.Clamp01(env * 2.2f) * Mathf.Clamp(envWidth, 0.3f, 1.35f);
                        center += (perpA * Mathf.Cos(angle) + perpB * Mathf.Sin(angle)) * rad;
                    }
                    lr.SetPosition(i, center);
                }
            }

            // 6. Zona de Impacto Explosivo Contínuo alinhada à superfície atingida
            if (_impactRoot != null)
            {
                _impactRoot.position = end;
                Quaternion surfaceRot = Quaternion.FromToRotation(Vector3.up, _lastNormal);
                if (_impactDome != null)
                {
                    float domeScale = (0.85f + Mathf.Sin(Time.time * 26f) * 0.25f) * Mathf.Clamp(envWidth, 0.2f, 1.35f);
                    _impactDome.localScale = Vector3.one * domeScale;
                }
                if (_impactCone != null)
                {
                    _impactCone.rotation = surfaceRot * Quaternion.Euler(0f, Time.time * 540f, 0f);
                    float conePulse = (1.0f + Mathf.Sin(Time.time * 32f) * 0.18f) * Mathf.Clamp(envWidth, 0.2f, 1.35f);
                    _impactCone.localScale = Vector3.one * (1.25f * conePulse);
                }
                for (int i = 0; i < ImpactRingCount; i++)
                {
                    Transform sr = _impactSurfaceRings[i];
                    if (sr == null) continue;
                    float cycle = ((Time.time * 3.4f) + (float)i / ImpactRingCount) % 1.0f;
                    sr.rotation = surfaceRot;
                    sr.localPosition = _lastNormal * (0.08f + cycle * 0.25f);
                    sr.localScale = Vector3.one * Mathf.Lerp(0.35f, 2.35f, cycle) * Mathf.Clamp(envWidth, 0.2f, 1.35f);
                }
            }
        }

        public void TriggerClimaxDischarge()
        {
            if (_climaxFired) return;
            _climaxFired = true;
            SpellVisualAssembler.SpawnImpactExplosion(_profile, _end, scale: 1.25f, withShockwaveDome: true);
        }

        private LineRenderer CreateWorldLine(string name, float startW, float endW, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.startWidth = startW;
            lr.endWidth = endW;
            lr.material = mat;
            lr.startColor = Color.white;
            lr.endColor = Color.white;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }
    }

    /// <summary>
    /// Controlador de Penta (Pilar Celestial / Cataclismo):
    /// Pentagrama gigante no chão -> flash de antecipação (0.15s) -> coluna massiva de energia + anéis horizontais + Hovl AoE.
    /// </summary>
    public sealed class PentaCataclysmDriver : MonoBehaviour
    {
        private MagicCircleData _circle;
        private ResolvedElementProfile _profile;
        private ElementVisualStyle _style;
        private float _radius;
        private float _duration;
        private float _elapsed;
        private bool _unleashed;
        private bool _climaxFired;
        private Transform _pillarCore;
        private Transform _pillarAura;
        private Vector3 _baseCoreScale;
        private Vector3 _baseAuraScale;
        private float _nextWaveTime;

        public void Initialize(MagicCircleData circle, ResolvedElementProfile prof, ElementVisualStyle style, float radius, float duration)
        {
            _circle = circle;
            _profile = prof;
            _style = style;
            _radius = Mathf.Clamp(radius, 2.6f, 6.5f);
            _duration = duration;

            // Pentagrama gigante brilhante no chão
            GameObject groundSeal = new GameObject("GroundPentagram");
            groundSeal.transform.SetParent(transform, false);
            groundSeal.transform.localPosition = Vector3.up * 0.08f;
            groundSeal.AddComponent<SpellPartAnimator>().Configure(new Vector3(0f, 38f, 0f), 0f, 0f);
            SpellVisualAssembler.CreatePolygonLine(groundSeal.transform, "OuterSeal", 36, _radius, 0f, 0.11f, style.OuterColor, style, xyPlane: false, additive: true, alpha: 0.92f);
            SpellVisualAssembler.CreatePolygonLine(groundSeal.transform, "InnerSeal", 36, _radius * 0.78f, 0f, 0.07f, style.CoreColor, style, xyPlane: false, additive: true, alpha: 0.85f);

            // Estrela de 5 pontas no chão
            GameObject starGo = new GameObject("PentagramStar");
            starGo.transform.SetParent(groundSeal.transform, false);
            LineRenderer starLr = starGo.AddComponent<LineRenderer>();
            starLr.useWorldSpace = false;
            starLr.loop = false;
            starLr.startWidth = 0.085f;
            starLr.endWidth = 0.085f;
            starLr.material = style.CreateParticlesUnlitMaterial(style.OuterColor, 2.0f, additive: true, alpha: 0.92f);
            starLr.startColor = Color.white;
            starLr.endColor = Color.white;
            int[] order = { 0, 2, 4, 1, 3, 0 };
            starLr.positionCount = order.Length;
            for (int i = 0; i < order.Length; i++)
            {
                float rad = (90f + order[i] * 72f) * Mathf.Deg2Rad;
                starLr.SetPosition(i, new Vector3(Mathf.Cos(rad) * _radius * 0.95f, 0f, Mathf.Sin(rad) * _radius * 0.95f));
            }

            SpellVisualAssembler.AddPointLight(transform, style, 1.1f);
            if (!Application.isPlaying) UnleashPillar();
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            if (!_unleashed)
            {
                if (_elapsed >= 0.15f)
                    UnleashPillar();
                return;
            }

            float pillarAge = Mathf.Max(0f, _elapsed - 0.15f);
            float pillarDur = Mathf.Max(0.8f, _duration - 0.15f);
            float env = ZoltraakBeamRig.EvaluateIntensityEnvelope(pillarAge, pillarDur);
            float pulse = 1.0f + Mathf.Sin(Time.time * 24f) * 0.08f;

            if (_pillarCore != null)
                _pillarCore.localScale = new Vector3(_baseCoreScale.x * env * pulse, _baseCoreScale.y, _baseCoreScale.z * env * pulse);
            if (_pillarAura != null)
                _pillarAura.localScale = new Vector3(_baseAuraScale.x * env * pulse, _baseAuraScale.y, _baseAuraScale.z * env * pulse);

            // Anéis periódicos de choque durante Penta + Flux
            if (_circle.effectMode == SpellEffectMode.Flux && _elapsed >= _nextWaveTime && pillarAge < pillarDur - 0.4f)
            {
                _nextWaveTime = _elapsed + 0.55f;
                GameObject ring = SpellVisualAssembler.AddRunicRing(transform, 1.0f, 0.15f, _style.OuterColor, _style, 160f, additive: true, alpha: 0.80f);
                ring.transform.localPosition = Vector3.up * 0.35f;
                ring.AddComponent<ExpandingShockwave>().Configure(0.5f, _radius * 1.35f, 0.48f);
                if (Application.isPlaying) Destroy(ring, 0.55f);
            }

            if (!_climaxFired && pillarAge >= pillarDur - 0.08f)
            {
                _climaxFired = true;
                SpellVisualAssembler.SpawnImpactExplosion(_profile, transform.position + Vector3.up * 0.3f, scale: 1.25f, withShockwaveDome: true);
            }
        }

        private void UnleashPillar()
        {
            if (_unleashed) return;
            _unleashed = true;
            _nextWaveTime = _elapsed + 0.55f;

            bool isDarkCore = SpellVisualAssembler.IsDarkCoreStyle(_profile, _style);

            Material coreMat = isDarkCore
                ? _style.CreateParticlesUnlitMaterial(new Color(0.02f, 0.01f, 0.04f), 0.2f, additive: false, alpha: 0.95f)
                : _style.CreateParticlesUnlitMaterial(Color.white, 2.1f, additive: true, alpha: 0.88f);
            Material auraMat = _style.CreateParticlesUnlitMaterial(_style.OuterColor, 1.95f, additive: true, alpha: 0.48f);

            // Pilar massivo de energia (desce do céu em Cado ou sobe do chão em Surgo/Locus)
            _baseCoreScale = new Vector3(_radius * 0.55f, 8.5f, _radius * 0.55f);
            _baseAuraScale = new Vector3(_radius * 1.08f, 8.5f, _radius * 1.08f);

            GameObject pillarCore = SpellVisualAssembler.CreateMeshNoCollider(transform, "CelestialCore", PrimitiveType.Cylinder,
                new Vector3(0f, 8.5f, 0f), _baseCoreScale, Quaternion.identity, coreMat);
            _pillarCore = pillarCore.transform;

            GameObject pillarAura = SpellVisualAssembler.CreateMeshNoCollider(transform, "CelestialAura", PrimitiveType.Cylinder,
                new Vector3(0f, 8.5f, 0f), _baseAuraScale, Quaternion.identity, auraMat);
            _pillarAura = pillarAura.transform;

            // 3 anéis de choque horizontais expandindo na abertura
            for (int i = 0; i < 3; i++)
            {
                GameObject ring = SpellVisualAssembler.AddRunicRing(transform, 1.0f, 0.16f, i == 0 ? Color.white : _style.OuterColor, _style, (i % 2 == 0 ? 140f : -160f), additive: true, alpha: 0.85f);
                ring.transform.localPosition = Vector3.up * (0.35f + i * 1.25f);
                ring.AddComponent<ExpandingShockwave>().Configure(0.45f, _radius * (1.2f + i * 0.22f), 0.38f + i * 0.10f);
            }

            // Prefab Hovl AoE real
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            GameObject aoePrefab = lib != null ? lib.GetAoEPrefab(_profile) : null;
            if (aoePrefab != null)
            {
                GameObject vfx = Instantiate(aoePrefab, transform, false);
                vfx.transform.localScale = Vector3.one * Mathf.Clamp((_radius / 3.5f) * 0.78f, 0.58f, 1.45f);
                VfxElementTinter.SanitizeForPvP(vfx);
                VfxElementTinter.ApplyElementTint(vfx, _profile);
            }
            SpellVisualAssembler.AddParticles(transform, _style, radius: _radius * 0.85f, rate: 36f, alphaCap: 0.85f);
        }
    }

    public sealed class ScalePunchAndFade : MonoBehaviour
    {
        private float _targetScale = 1f;
        private float _punchPeak = 1.25f;
        private float _punchTime = 0.10f;
        private float _totalLife = 0.75f;
        private float _elapsed;

        public void Configure(float targetScale, float punchPeak, float punchTime, float totalLife)
        {
            _targetScale = targetScale;
            _punchPeak = punchPeak;
            _punchTime = Mathf.Max(0.04f, punchTime);
            _totalLife = Mathf.Max(0.2f, totalLife);
            transform.localScale = Vector3.zero;
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float s;
            if (_elapsed < _punchTime * 0.6f)
                s = Mathf.Lerp(0f, _punchPeak, _elapsed / (_punchTime * 0.6f));
            else if (_elapsed < _punchTime)
                s = Mathf.Lerp(_punchPeak, _targetScale, (_elapsed - _punchTime * 0.6f) / (_punchTime * 0.4f));
            else if (_elapsed > _totalLife * 0.75f)
                s = Mathf.Lerp(_targetScale, 0f, (_elapsed - _totalLife * 0.75f) / (_totalLife * 0.25f));
            else
                s = _targetScale;
            transform.localScale = Vector3.one * Mathf.Max(0f, s);
        }
    }

    public sealed class SpellPartAnimator : MonoBehaviour
    {
        private Vector3 _spin;
        private float _pulseAmp;
        private float _pulseFreq;
        private Vector3 _baseScale;

        public void Configure(Vector3 spinSpeed, float pulseAmp, float pulseFreq)
        {
            _spin = spinSpeed;
            _pulseAmp = pulseAmp;
            _pulseFreq = pulseFreq;
            _baseScale = transform.localScale;
        }

        private void Update()
        {
            if (_spin.sqrMagnitude > 0.001f)
                transform.Rotate(_spin * Time.deltaTime, Space.Self);
            if (_pulseAmp > 0.001f)
                transform.localScale = _baseScale * (1f + Mathf.Sin(Time.time * _pulseFreq) * _pulseAmp);
        }
    }

    public sealed class ExpandingShockwave : MonoBehaviour
    {
        private float _start;
        private float _end;
        private float _dur;
        private float _elapsed;
        private bool _fadeRenderer;
        private Renderer _rend;
        private Color _initialColor;
        private float _initialShaderAlpha = 1f;

        public void Configure(float startScale, float endScale, float duration, bool fadeRenderer = false)
        {
            _start = startScale;
            _end = endScale;
            _dur = Mathf.Max(0.1f, duration);
            _fadeRenderer = fadeRenderer;
            transform.localScale = Vector3.one * _start;
            if (_fadeRenderer)
            {
                _rend = GetComponent<Renderer>();
                Material m = _rend != null ? _rend.sharedMaterial : null;
                if (m != null)
                {
                    if (m.HasProperty("_Alpha")) _initialShaderAlpha = m.GetFloat("_Alpha");
                    if (m.HasProperty("_BaseColor")) _initialColor = m.GetColor("_BaseColor");
                }
            }
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _dur);
            float ease = 1f - (1f - t) * (1f - t);
            transform.localScale = Vector3.one * Mathf.Lerp(_start, _end, ease);
            if (_fadeRenderer && _rend != null && _rend.sharedMaterial != null)
            {
                Material m = _rend.sharedMaterial;
                if (m.HasProperty("_Alpha"))
                {
                    m.SetFloat("_Alpha", Mathf.Lerp(_initialShaderAlpha, 0f, t));
                }
                else if (m.HasProperty("_BaseColor"))
                {
                    Color c = _initialColor;
                    c.a = Mathf.Lerp(_initialColor.a, 0f, t);
                    m.SetColor("_BaseColor", c);
                }
            }
        }
    }

    public sealed class RiseFromGround : MonoBehaviour
    {
        private float _dur;
        private float _elapsed;
        private Vector3 _targetLocalPos;

        public void Configure(float duration)
        {
            _dur = Mathf.Max(0.08f, duration);
            _targetLocalPos = transform.localPosition;
            transform.localPosition = _targetLocalPos - Vector3.up * 2.4f;
        }

        private void Update()
        {
            if (_elapsed >= _dur) return;
            _elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(_elapsed / _dur));
            transform.localPosition = Vector3.Lerp(_targetLocalPos - Vector3.up * 2.4f, _targetLocalPos, t);
        }
    }
}
