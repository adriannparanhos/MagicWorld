using System.Collections;
using MagicWorld.Magic.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Pilha de Impacto Visual Anime Personalizada por Conceito:
    /// - 7 Arquétipos de Impacto (FireballBurst, WindCyclone, EarthRupture, LiquidSplash, IceShatter, SkyPillar, GravityImplosion)
    /// - Textura de partícula 100% customizável vinda do ElementVisualProfile.particleTexture (MaterialPropertyBlock _BaseMap, zero quadrados!)
    /// - Pós-efeito persistente no solo APENAS quando ElementVisualProfile.hasPersistentAftermath == true
    /// - Pulso de Bloom + Chromatic Aberration + FOV Kick / Camera Shake.
    /// </summary>
    public sealed class AnimeImpactFX : MonoBehaviour
    {
        public static AnimeImpactFX Instance { get; private set; }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static MaterialPropertyBlock _mpb;

        private Volume _cachedVolume;
        private Bloom _bloom;
        private ChromaticAberration _chromatic;
        private float _baseBloomIntensity = 0.5f;
        private bool _hasBaseBloom;
        private Coroutine _postPunchRoutine;

        public static AnimeImpactFX EnsureInstance()
        {
            if (Instance != null) return Instance;
            Instance = FindAnyObjectByType<AnimeImpactFX>();
            if (Instance == null)
            {
                GameObject go = new GameObject("AnimeImpactFX");
                Instance = go.AddComponent<AnimeImpactFX>();
            }
            return Instance;
        }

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
            if (Instance == this)
            {
                RestorePostFxImmediate();
                Instance = null;
            }
        }

        // ==================== 1. DISPARO BOCA DE CANHÃO ARCANA ====================
        public static void SpawnArcaneCannonMuzzle(ResolvedElementProfile prof, Vector3 origin, Vector3 dir)
        {
            AnimeImpactFX fx = EnsureInstance();
            if (fx == null) return;

            Color primary = prof != null ? prof.PrimaryColor : new Color(1f, 0.5f, 0.1f);
            Color hdr = prof != null ? prof.EmissiveColor * 1.5f : primary * 4.0f;
            Quaternion rot = ModularSpellVfxController.ComputeSafeLookRotation(dir);
            Vector3 fwd = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;

            Material circleMat = Resources.Load<Material>("VFX/MAT_MagicCircle_Outer");
            if (circleMat != null)
            {
                GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "MuzzleMagicCircle";
                Destroy(quad.GetComponent<Collider>());
                quad.transform.position = origin + fwd * 0.25f;
                quad.transform.rotation = rot;
                quad.transform.localScale = Vector3.one * 0.35f;

                MeshRenderer mr = quad.GetComponent<MeshRenderer>();
                mr.sharedMaterial = circleMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                mr.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, hdr);
                _mpb.SetFloat("_Intensity", 2.5f);
                _mpb.SetFloat("_RotationSpeed", 3.5f);
                mr.SetPropertyBlock(_mpb);

                fx.StartCoroutine(fx.AnimateScaleAndDestroy(quad.transform, Vector3.one * 0.35f, Vector3.one * 2.1f, 0.30f, spinZ: 420f));
            }

            for (int i = 0; i < 2; i++)
            {
                SpawnExpandingRing(origin + fwd * (0.2f + i * 0.42f), rot, 0.22f, 2.0f + i * 0.8f, 0.22f + i * 0.05f, i == 0 ? Color.white * 3.5f : hdr, 0.12f);
            }

            SpawnFlashLight(origin + fwd * 0.3f, primary, intensity: 12f, range: 12f, duration: 0.15f);

            if (prof != null && (prof.IsFusion || prof.IsCataclysm))
                fx.TriggerPostProcessPunch(prof.IsCataclysm ? 0.95f : 0.40f);
        }

        // ==================== 2. ANÉIS SUPERSÔNICOS EM VOO (MACH RINGS) ====================
        public static void SpawnFlightMachRing(Vector3 pos, Vector3 forward, Color hdrColor, float scale = 1.0f)
        {
            Quaternion rot = ModularSpellVfxController.ComputeSafeLookRotation(forward);
            SpawnExpandingRing(pos, rot, 0.32f * scale, 1.65f * scale, 0.20f, hdrColor, 0.08f * scale);
        }

        // ==================== 3. EXPLOSÃO CONCEITUAL PERSONALIZADA (7 ARQUÉTIPOS) ====================
        public static void SpawnFiveLayerExplosion(ResolvedElementProfile prof, Vector3 pos, float scale = 1.0f, bool isHeavyOrFusion = false)
        {
            AnimeImpactFX fx = EnsureInstance();
            if (fx == null) return;

            ElementVisualDatabase db = ElementVisualDatabase.Load();
            ElementVisualProfile visualProf = db != null ? db.GetProfile(prof) : null;

            ImpactArchetype archetype = visualProf != null ? visualProf.impactArchetype : ResolveFallbackArchetype(prof);
            Texture2D particleTex = visualProf != null ? visualProf.particleTexture : null;
            bool additiveParticles = visualProf == null || visualProf.particleAdditiveBlend;
            bool persistentAftermath = visualProf != null && visualProf.hasPersistentAftermath;

            bool isCataclysm = prof != null && prof.IsCataclysm;
            float mult = Mathf.Clamp(scale * (isCataclysm ? 1.85f : (isHeavyOrFusion ? 1.35f : 1.0f)), 0.75f, 3.0f);
            Color primary = prof != null ? prof.PrimaryColor : new Color(1f, 0.55f, 0.12f);
            Color hdr = prof != null ? prof.EmissiveColor * 1.65f : primary * 4.5f;
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            Material alphaMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);

            // Luz dinâmica (exceto em materiais foscos puros como Lama/Terra)
            if (visualProf == null || !visualProf.suppressPointLight)
                SpawnFlashLight(pos + Vector3.up * 1.2f, primary, intensity: 22f * mult, range: 24f * mult, duration: 0.40f);

            Quaternion flatRot = Quaternion.Euler(90f, 0f, 0f);

            switch (archetype)
            {
                case ImpactArchetype.SkyPillar:
                {
                    // Lux / Solis / Fulgur / Prisma / Quasar / Aurora: Flash + Pilar vertical pro céu + anéis luminosos
                    GameObject flash = CreateNoColliderPrimitive("LightFlash", PrimitiveType.Sphere, pos, Vector3.one * (0.6f * mult), addMat, new Color(7f, 7f, 7f, 1f));
                    fx.StartCoroutine(fx.AnimateSphereFade(flash, 0.6f * mult, 3.4f * mult, 0.14f, new Color(7f, 7f, 7f, 1f)));

                    GameObject pillar = CreateNoColliderPrimitive("ImpactSkyPillar", PrimitiveType.Cylinder,
                        pos + Vector3.up * (7.5f * mult), new Vector3(1.4f * mult, 8.0f * mult, 1.4f * mult), addMat, hdr);
                    fx.StartCoroutine(fx.AnimatePillarFade(pillar, 1.5f * mult, 8.5f * mult, 0.50f, hdr));

                    SpawnExpandingRing(pos + Vector3.up * 0.25f, flatRot, 0.7f * mult, 9.5f * mult, 0.38f, hdr, 0.28f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.5f, primary, hdr, mult, particleTex, additiveParticles, count: 36, speed: 16f, gravity: 0.2f, stretch: true);
                    break;
                }

                case ImpactArchetype.FireballBurst:
                {
                    // Ignis / Vulcan / Inferna / Cineris / Stella: Explosão volumétrica de fogo em 3 esferas + fumaça + brasas subindo!
                    GameObject coreFlash = CreateNoColliderPrimitive("FireCoreFlash", PrimitiveType.Sphere, pos, Vector3.one * (0.8f * mult), addMat, new Color(6.5f, 4.8f, 1.6f, 1f));
                    fx.StartCoroutine(fx.AnimateSphereFade(coreFlash, 0.8f * mult, 4.6f * mult, 0.22f, new Color(6.5f, 4.8f, 1.6f, 1f)));

                    GameObject fireBall = CreateNoColliderPrimitive("FireballDome", PrimitiveType.Sphere, pos + Vector3.up * (0.6f * mult), Vector3.one * (1.2f * mult), addMat, hdr);
                    fx.StartCoroutine(fx.AnimateSphereFade(fireBall, 1.2f * mult, 6.2f * mult, 0.42f, hdr));

                    SpawnExpandingRing(pos + Vector3.up * 0.22f, flatRot, 0.9f * mult, 9.0f * mult, 0.36f, hdr, 0.32f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.6f, primary, hdr, mult, particleTex, additiveParticles, count: 44, speed: 12f, gravity: -0.45f, stretch: false);
                    break;
                }

                case ImpactArchetype.WindCyclone:
                {
                    // Ventus / Vortex / Arena / Nebula: Turbilhão horizontal em 4 anéis espirais subindo (SEM pilar reto!)
                    for (int r = 0; r < 4; r++)
                    {
                        float h = 0.25f + r * 0.95f * mult;
                        float startR = (0.5f + r * 0.25f) * mult;
                        float endR = (4.2f + r * 1.9f) * mult;
                        Quaternion tilt = Quaternion.Euler(90f + Random.Range(-10f, 10f), Random.Range(0f, 180f), 0f);
                        SpawnExpandingRing(pos + Vector3.up * h, tilt, startR, endR, 0.34f + r * 0.06f, hdr, 0.20f * mult);
                    }
                    SpawnTexturedBurst(pos + Vector3.up * 0.8f, primary, hdr, mult, particleTex, additiveParticles, count: 38, speed: 15f, gravity: -0.1f, stretch: false, orbitalY: 8.5f);
                    break;
                }

                case ImpactArchetype.EarthRupture:
                {
                    // Terra / Seismos / Obside / Monolith: Coroa de 6 rochas saltando do chão + nuvem de poeira opaca baixa!
                    SpawnCrownSpikes(pos, primary, visualProf != null ? visualProf.surfaceBaseColor : primary, mult, count: 6, isCrystal: false);
                    SpawnExpandingRing(pos + Vector3.up * 0.18f, flatRot, 0.8f * mult, 7.5f * mult, 0.34f, primary * 1.4f, 0.36f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.5f, visualProf != null ? visualProf.surfaceBaseColor : primary, primary, mult, particleTex, additive: false, count: 36, speed: 11f, gravity: 1.4f, stretch: false);
                    break;
                }

                case ImpactArchetype.LiquidSplash:
                {
                    // Aqua / Lutum / Venenum / Abyssus / Miasma: Coroa de respingos pesados subindo em arco e caindo!
                    Color tint = visualProf != null && visualProf.suppressPointLight ? visualProf.surfaceBaseColor : primary;
                    SpawnExpandingRing(pos + Vector3.up * 0.15f, flatRot, 0.6f * mult, 6.8f * mult, 0.36f, additiveParticles ? hdr : tint, 0.26f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.4f, tint, additiveParticles ? hdr : tint, mult, particleTex, additiveParticles, count: 46, speed: 12f, gravity: 1.65f, stretch: false);
                    break;
                }

                case ImpactArchetype.IceShatter:
                {
                    // Glacies / Crysta: Coroa de 6 estacas cristalinas translúcidas brotando + explosão de flocos de neve!
                    SpawnCrownSpikes(pos, primary, hdr, mult, count: 6, isCrystal: true);
                    SpawnExpandingRing(pos + Vector3.up * 0.2f, flatRot, 0.6f * mult, 7.5f * mult, 0.35f, hdr, 0.22f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.6f, Color.Lerp(primary, Color.white, 0.4f), hdr, mult, particleTex, additive: true, count: 44, speed: 10f, gravity: 0.25f, stretch: false);
                    break;
                }

                case ImpactArchetype.GravityImplosion:
                {
                    // Gravis / Nihil / Umbra / Vacuus / Eclipsa / Singularis: Anéis CONTRAIND0 para o centro + esfera negra!
                    GameObject darkCore = CreateNoColliderPrimitive("ImplosionCore", PrimitiveType.Sphere, pos + Vector3.up * 0.8f, Vector3.one * (2.6f * mult), alphaMat, new Color(0.02f, 0.01f, 0.04f, 0.95f));
                    fx.StartCoroutine(fx.AnimateSphereFade(darkCore, 2.8f * mult, 0.2f, 0.34f, new Color(0.02f, 0.01f, 0.04f, 0.95f)));

                    SpawnExpandingRing(pos + Vector3.up * 0.8f, flatRot, 8.5f * mult, 0.4f, 0.34f, hdr, 0.30f * mult);
                    SpawnExpandingRing(pos + Vector3.up * 0.8f, Quaternion.Euler(45f, 30f, 0f), 6.5f * mult, 0.3f, 0.30f, Color.white * 3.5f, 0.18f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.8f, primary, hdr, mult, particleTex, additiveParticles, count: 36, speed: -8f, gravity: 0f, stretch: false, orbitalY: 6.5f);
                    break;
                }
            }

            // Pós-efeito persistente no solo APENAS se o elemento realmente causa permanência (Ignis, Vulcan, Glacies, Lutum, Venenum, Nebula, Obside, etc.)
            if (persistentAftermath)
            {
                Color aftermathCol = visualProf != null && visualProf.suppressPointLight ? visualProf.surfaceBaseColor : primary;
                SpawnPersistentAftermath(pos, aftermathCol, additiveParticles ? hdr : aftermathCol, mult, particleTex, additiveParticles);
            }

            // Pulso de Pós-Processamento + Camera Kick se perto da câmera local
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                float dist = Vector3.Distance(mainCam.transform.position, pos);
                float proximity = Mathf.Clamp01(1f - dist / 55f);
                if (proximity > 0.08f)
                {
                    float punch = proximity * (isCataclysm ? 1.15f : (isHeavyOrFusion ? 0.72f : 0.38f));
                    fx.TriggerPostProcessPunch(punch);
                    if (SpellCameraFeedback.LocalInstance != null)
                        SpellCameraFeedback.LocalInstance.TriggerKick(0.40f * punch, 5.2f * punch, 0.20f * punch);
                }
            }
        }

        private static ImpactArchetype ResolveFallbackArchetype(ResolvedElementProfile prof)
        {
            if (prof == null) return ImpactArchetype.FireballBurst;
            if (prof.BaseElement == MagicElement.Lux) return ImpactArchetype.SkyPillar;
            if (prof.BaseElement == MagicElement.Ventus) return ImpactArchetype.WindCyclone;
            if (prof.BaseElement == MagicElement.Terra) return ImpactArchetype.EarthRupture;
            if (prof.BaseElement == MagicElement.Aqua) return ImpactArchetype.LiquidSplash;
            if (prof.BaseElement == MagicElement.Gravis || prof.BaseElement == MagicElement.Umbra) return ImpactArchetype.GravityImplosion;
            return ImpactArchetype.FireballBurst;
        }

        // ==================== 4. PULSO DE PÓS-PROCESSAMENTO ====================
        public void TriggerPostProcessPunch(float intensity)
        {
            if (_postPunchRoutine != null)
            {
                StopCoroutine(_postPunchRoutine);
                RestorePostFxImmediate();
            }
            _postPunchRoutine = StartCoroutine(PostProcessPunchRoutine(Mathf.Clamp(intensity, 0.15f, 1.3f)));
        }

        private IEnumerator PostProcessPunchRoutine(float intensity)
        {
            if (!TryResolveGlobalVolume())
            {
                _postPunchRoutine = null;
                yield break;
            }

            if (_bloom != null && !_hasBaseBloom)
            {
                _baseBloomIntensity = _bloom.intensity.value;
                _hasBaseBloom = true;
            }

            if (_chromatic == null && _cachedVolume.profile != null)
            {
                if (!_cachedVolume.profile.TryGet(out _chromatic))
                    _chromatic = _cachedVolume.profile.Add<ChromaticAberration>(true);
            }

            float elapsed = 0f;
            const float dur = 0.20f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                float env = Mathf.Sin(t * Mathf.PI);

                if (_bloom != null)
                    _bloom.intensity.Override(_baseBloomIntensity + 0.50f * intensity * env);

                if (_chromatic != null)
                {
                    _chromatic.active = true;
                    _chromatic.intensity.Override(0.38f * intensity * env);
                }
                yield return null;
            }

            RestorePostFxImmediate();
            _postPunchRoutine = null;
        }

        private void RestorePostFxImmediate()
        {
            if (_bloom != null && _hasBaseBloom)
                _bloom.intensity.Override(_baseBloomIntensity);
            if (_chromatic != null)
                _chromatic.intensity.Override(0f);
        }

        private bool TryResolveGlobalVolume()
        {
            if (_cachedVolume != null && _cachedVolume.profile != null) return true;
            Volume[] vols = FindObjectsByType<Volume>();
            for (int i = 0; i < vols.Length; i++)
            {
                if (vols[i] != null && vols[i].isGlobal && vols[i].profile != null)
                {
                    _cachedVolume = vols[i];
                    _cachedVolume.profile.TryGet(out _bloom);
                    _cachedVolume.profile.TryGet(out _chromatic);
                    return true;
                }
            }
            return false;
        }

        // ==================== HELPERS DE IMPACTO CONCEITUAL ====================
        private static void SpawnCrownSpikes(Vector3 center, Color primary, Color col, float mult, int count, bool isCrystal)
        {
            AnimeImpactFX fx = EnsureInstance();
            if (fx == null) return;

            Shader sh = Shader.Find(isCrystal ? "Custom/MagicWorld/StylizedCrystalSpell" : "Custom/MagicWorld/StylizedSolidSpell")
                ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = new Material(sh);
            if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, col);
            if (mat.HasProperty("_RimColor")) mat.SetColor("_RimColor", primary * 3.5f);

            GameObject root = new GameObject(isCrystal ? "IceCrownShatter" : "EarthCrownRupture");
            root.transform.position = center;

            for (int i = 0; i < count; i++)
            {
                float ang = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.2f, 0.2f);
                float r = (0.9f + Random.Range(0f, 0.8f)) * mult;
                GameObject spike = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(spike.GetComponent<Collider>());
                spike.transform.SetParent(root.transform, false);
                spike.transform.localPosition = new Vector3(Mathf.Cos(ang) * r, 0.45f * mult, Mathf.Sin(ang) * r);
                spike.transform.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(ang), 0.35f, Mathf.Sin(ang))) * Quaternion.Euler(52f, 0f, 0f);
                spike.transform.localScale = isCrystal
                    ? new Vector3(0.28f, 1.9f, 0.28f) * mult
                    : new Vector3(0.65f, 1.45f, 0.65f) * mult;

                MeshRenderer mr = spike.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            fx.StartCoroutine(fx.AnimateCrownAndDestroy(root, mat, 0.75f));
        }

        private IEnumerator AnimateCrownAndDestroy(GameObject root, Material tempMat, float dur)
        {
            float t = 0f;
            while (t < dur && root != null)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                float s = p < 0.25f ? Mathf.Lerp(0.15f, 1.15f, p / 0.25f) : Mathf.Lerp(1.15f, 0f, (p - 0.25f) / 0.75f);
                root.transform.localScale = Vector3.one * s;
                yield return null;
            }
            if (tempMat != null) Destroy(tempMat);
            if (root != null) Destroy(root);
        }

        private static void SpawnTexturedBurst(
            Vector3 pos, Color primary, Color hdr, float mult, Texture2D tex, bool additive,
            int count, float speed, float gravity, bool stretch, float orbitalY = 0f)
        {
            GameObject go = new GameObject("AnimeTexturedBurst");
            go.transform.position = pos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.duration = 0.25f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.90f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.65f * mult, speed * 1.25f * mult);
            main.startSize = new ParticleSystem.MinMaxCurve(0.32f * mult, 0.72f * mult);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = primary;
            main.gravityModifier = gravity;
            main.maxParticles = count + 8;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = (speed < 0f ? 3.5f : 0.55f) * mult;

            if (!Mathf.Approximately(orbitalY, 0f))
            {
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.orbitalY = orbitalY;
            }

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.75f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0f)));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch)
            {
                psr.lengthScale = 2.4f;
                psr.velocityScale = 0.14f;
            }
            psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: additive);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyParticleVisualBlock(psr, additive ? hdr : primary, tex);

            ps.Play(true);
            Destroy(go, 1.35f);
        }

        private static void SpawnPersistentAftermath(Vector3 pos, Color primary, Color hdr, float mult, Texture2D tex, bool additive)
        {
            Vector3 ground = pos;
            if (Physics.Raycast(pos + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
                ground = hit.point + Vector3.up * 0.08f;

            GameObject go = new GameObject("AnimeImpactAftermath");
            go.transform.position = ground;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.duration = 4.0f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f * mult);
            main.startSize = new ParticleSystem.MinMaxCurve(0.40f * mult, 0.85f * mult);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new Color(primary.r, primary.g, primary.b, 0.82f);
            main.gravityModifier = -0.15f;
            main.maxParticles = 36;

            var em = ps.emission;
            em.rateOverTime = 12f;

            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 1.4f * mult;
            sh.rotation = new Vector3(-90f, 0f, 0f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.35f, 1f), new Keyframe(1f, 0f)));

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: additive);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyParticleVisualBlock(psr, additive ? hdr * 0.75f : primary, tex);

            ps.Play(true);
            Destroy(go, 5.6f);
        }

        public static void ApplyParticleVisualBlock(Renderer r, Color col, Texture2D tex)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, col);
            _mpb.SetColor(ColorId, col);
            if (tex != null)
            {
                _mpb.SetTexture(BaseMapId, tex);
                _mpb.SetTexture(MainTexId, tex);
            }
            r.SetPropertyBlock(_mpb);
        }

        private static void SpawnExpandingRing(Vector3 pos, Quaternion rot, float startRadius, float endRadius, float duration, Color hdrColor, float lineWidth)
        {
            AnimeImpactFX fx = EnsureInstance();
            if (fx == null) return;

            GameObject go = new GameObject("AnimeShockwaveRing");
            go.transform.position = pos;
            go.transform.rotation = rot;

            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            const int segs = 32;
            lr.positionCount = segs;
            lr.startWidth = lineWidth;
            lr.endWidth = lineWidth;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.startColor = hdrColor;
            lr.endColor = hdrColor;

            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f));
            }

            fx.StartCoroutine(fx.AnimateRingRoutine(go, lr, startRadius, endRadius, lineWidth, duration, hdrColor));
        }

        private IEnumerator AnimateRingRoutine(GameObject go, LineRenderer lr, float startR, float endR, float startW, float dur, Color col)
        {
            float t = 0f;
            while (t < dur && go != null)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                float eased = 1f - (1f - p) * (1f - p);
                go.transform.localScale = Vector3.one * Mathf.Lerp(startR, endR, eased);

                float alpha = 1f - p;
                lr.startWidth = startW * alpha;
                lr.endWidth = startW * alpha;
                Color faded = new Color(col.r, col.g, col.b, alpha);
                lr.startColor = faded;
                lr.endColor = faded;
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private IEnumerator AnimateScaleAndDestroy(Transform tr, Vector3 start, Vector3 end, float dur, float spinZ)
        {
            float t = 0f;
            while (t < dur && tr != null)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                float eased = 1f - (1f - p) * (1f - p);
                tr.localScale = Vector3.Lerp(start, end, eased);
                tr.Rotate(0f, 0f, spinZ * Time.deltaTime, Space.Self);
                yield return null;
            }
            if (tr != null) Destroy(tr.gameObject);
        }

        private IEnumerator AnimateSphereFade(GameObject go, float startS, float endS, float dur, Color hdrCol)
        {
            MeshRenderer mr = go != null ? go.GetComponent<MeshRenderer>() : null;
            float t = 0f;
            while (t < dur && go != null)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                float eased = 1f - (1f - p) * (1f - p);
                go.transform.localScale = Vector3.one * Mathf.Lerp(startS, endS, eased);
                if (mr != null)
                {
                    float a = (1f - p) * (1f - p);
                    ApplyParticleVisualBlock(mr, new Color(hdrCol.r * a, hdrCol.g * a, hdrCol.b * a, a), null);
                }
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private IEnumerator AnimatePillarFade(GameObject go, float startWidth, float height, float dur, Color hdrCol)
        {
            MeshRenderer mr = go != null ? go.GetComponent<MeshRenderer>() : null;
            float t = 0f;
            while (t < dur && go != null)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / dur);
                float w = Mathf.Lerp(startWidth, 0.05f, p);
                float h = Mathf.Lerp(height * 0.4f, height * 1.25f, 1f - (1f - p) * (1f - p));
                go.transform.localScale = new Vector3(w, h, w);
                if (mr != null)
                {
                    float a = 1f - p;
                    ApplyParticleVisualBlock(mr, new Color(hdrCol.r * a, hdrCol.g * a, hdrCol.b * a, a), null);
                }
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private static void SpawnFlashLight(Vector3 pos, Color col, float intensity, float range, float duration)
        {
            AnimeImpactFX fx = EnsureInstance();
            if (fx == null) return;

            GameObject go = new GameObject("AnimeFlashLight");
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = col;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            fx.StartCoroutine(fx.FadeLightRoutine(go, l, intensity, duration));
        }

        private IEnumerator FadeLightRoutine(GameObject go, Light l, float startInt, float dur)
        {
            float t = 0f;
            while (t < dur && l != null)
            {
                t += Time.deltaTime;
                l.intensity = Mathf.Lerp(startInt, 0f, Mathf.Clamp01(t / dur));
                yield return null;
            }
            if (go != null) Destroy(go);
        }

        private static GameObject CreateNoColliderPrimitive(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, Color hdrCol)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.position = pos;
            go.transform.localScale = scale;
            Collider c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                ApplyParticleVisualBlock(mr, hdrCol, null);
            }
            return go;
        }
    }
}
