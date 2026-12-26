using System.Collections;
using MagicWorld.Magic.Core;
using MagicWorld.Networking;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace MagicWorld.Magic.Visuals
{
    /// <summary>
    /// Pilha de Impacto Visual Anime Personalizada por Conceito:
    /// - 7 Arquétipos de Impacto (FireballBurst, WindCyclone, EarthRupture, LiquidSplash, IceShatter, SkyPillar, GravityImplosion)
    /// - Textura de partícula 100% customizável vinda do ElementVisualProfile.particleTexture (MaterialPropertyBlock _BaseMap, ZERO clonagem!)
    /// - Anime Impact Frame Preto-e-Branco (2–4 frames de linhas radiais de alto contraste + flash + camera shake + ponto de luz rápido)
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
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");

        private static MaterialPropertyBlock _mpb;
        private static Material _sharedCrystalSpikeMat;
        private static Material _sharedSolidSpikeMat;
        private static Sprite _impactLinesSprite;

        private Volume _cachedVolume;
        private Bloom _bloom;
        private ChromaticAberration _chromatic;
        private float _baseBloomIntensity = 0.46f;
        private bool _hasBaseBloom;
        private Coroutine _postPunchRoutine;

        // Overlay de Anime Impact Frame (preto e branco com linhas radiais)
        private Canvas _impactFrameCanvas;
        private Image _impactFlashBg;
        private Image _impactLinesImg;
        private Coroutine _impactFrameRoutine;
        private float _lastImpactFrameTime = -10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _mpb = null;
            _sharedCrystalSpikeMat = null;
            _sharedSolidSpikeMat = null;
            _impactLinesSprite = null;
        }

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

        // ==================== 0. ANIME IMPACT FRAME (2–4 FRAMES P&B DE ALTO CONTRASTE) ====================
        public static void TriggerAnimeImpactFrame(int frameCount = 3, float shakeStrength = 0.65f)
        {
            AnimeImpactFX fx = EnsureInstance();
            if (fx == null) return;
            if (Time.unscaledTime - fx._lastImpactFrameTime < 0.48f) return; // Anti-strobe cooldown
            fx._lastImpactFrameTime = Time.unscaledTime;

            fx.EnsureImpactFrameOverlay();
            if (fx._impactFrameRoutine != null) fx.StopCoroutine(fx._impactFrameRoutine);
            fx._impactFrameRoutine = fx.StartCoroutine(fx.AnimeImpactFrameRoutine(Mathf.Clamp(frameCount, 2, 4), shakeStrength));
        }

        private void EnsureImpactFrameOverlay()
        {
            if (_impactFrameCanvas != null) return;

            GameObject canvasGo = new GameObject("AnimeImpactFrameCanvas");
            canvasGo.transform.SetParent(transform, false);
            _impactFrameCanvas = canvasGo.AddComponent<Canvas>();
            _impactFrameCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _impactFrameCanvas.sortingOrder = 240;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Fundo de contraste P&B
            GameObject bgGo = new GameObject("ImpactFlashBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(canvasGo.transform, false);
            RectTransform bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            _impactFlashBg = bgGo.GetComponent<Image>();
            _impactFlashBg.raycastTarget = false;

            // Linhas radiais de velocidade estilo Anime Impact Frame (T_FX_ImpactLines.png)
            GameObject linesGo = new GameObject("ImpactRadialLines", typeof(RectTransform), typeof(Image));
            linesGo.transform.SetParent(canvasGo.transform, false);
            RectTransform linesRt = linesGo.GetComponent<RectTransform>();
            linesRt.anchorMin = Vector2.zero;
            linesRt.anchorMax = Vector2.one;
            linesRt.offsetMin = new Vector2(-180f, -180f);
            linesRt.offsetMax = new Vector2(180f, 180f);
            _impactLinesImg = linesGo.GetComponent<Image>();
            _impactLinesImg.raycastTarget = false;
            _impactLinesImg.preserveAspect = false;

            if (_impactLinesSprite == null)
            {
                Texture2D tex = Resources.Load<Texture2D>("VFX/T_FX_ImpactLines");
                if (tex != null)
                    _impactLinesSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            }
            if (_impactLinesSprite != null) _impactLinesImg.sprite = _impactLinesSprite;

            canvasGo.SetActive(false);
        }

        private IEnumerator AnimeImpactFrameRoutine(int frameCount, float shakeStrength)
        {
            if (_impactFrameCanvas == null) yield break;

            if (SpellCameraFeedback.LocalInstance != null)
                SpellCameraFeedback.LocalInstance.TriggerKick(0.55f * shakeStrength, 7.5f * shakeStrength, 0.24f);
            if (NetworkMagePlayer.LocalPlayer != null)
                NetworkMagePlayer.LocalPlayer.TriggerCameraMicroShake(0.24f * shakeStrength, 0.22f);

            _impactFrameCanvas.gameObject.SetActive(true);
            float baseAngle = Random.Range(0f, 360f);

            // Frame 1: Flash branco estourado + linhas radiais preto-puro (silhueta anime!)
            _impactFlashBg.color = new Color(1f, 1f, 1f, 0.78f);
            _impactLinesImg.color = new Color(0.02f, 0.02f, 0.03f, 0.96f);
            _impactLinesImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, baseAngle);
            _impactLinesImg.rectTransform.localScale = Vector3.one * 1.06f;
            yield return null;

            // Frame 2: Inversão dramática — fundo preto profundo + linhas radiais branco-puro!
            _impactFlashBg.color = new Color(0.01f, 0.01f, 0.02f, 0.84f);
            _impactLinesImg.color = new Color(1f, 1f, 1f, 0.98f);
            _impactLinesImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, baseAngle + 14f);
            _impactLinesImg.rectTransform.localScale = Vector3.one * 1.18f;
            yield return null;

            if (frameCount >= 3)
            {
                // Frame 3: Pulso de retorno branco + linhas pretas finas
                _impactFlashBg.color = new Color(1f, 1f, 1f, 0.42f);
                _impactLinesImg.color = new Color(0.02f, 0.02f, 0.03f, 0.72f);
                _impactLinesImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, baseAngle - 11f);
                _impactLinesImg.rectTransform.localScale = Vector3.one * 1.28f;
                yield return null;
            }

            if (frameCount >= 4)
            {
                // Frame 4 (Cataclismos Triplos): Pós-contraste nítido
                _impactFlashBg.color = new Color(0.02f, 0.02f, 0.04f, 0.26f);
                _impactLinesImg.color = new Color(1f, 1f, 1f, 0.42f);
                _impactLinesImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, baseAngle + 22f);
                _impactLinesImg.rectTransform.localScale = Vector3.one * 1.38f;
                yield return null;
            }

            _impactFrameCanvas.gameObject.SetActive(false);
            _impactFrameRoutine = null;
        }

        // ==================== 1. DISPARO BOCA DE CANHÃO ARCANA ====================
        public static void SpawnArcaneCannonMuzzle(ResolvedElementProfile prof, Vector3 origin, Vector3 dir)
        {
            AnimeImpactFX fx = EnsureInstance();
            if (fx == null) return;

            Color primary = LuminousAoECircleBuilder.ResolveExactElementColor(prof);
            Color hdr = prof != null ? prof.EmissiveColor * 1.55f : primary * 4.0f;
            Quaternion rot = ModularSpellVfxController.ComputeSafeLookRotation(dir);
            Vector3 fwd = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;

            // Círculo mágico Zoltraak discreto na ponta do cajado (menor e sem estourar bloom!)
            GameObject muzzleRoot = new GameObject("MuzzleZoltraakCircle");
            muzzleRoot.transform.position = origin + fwd * 0.34f;
            muzzleRoot.transform.rotation = rot;
            muzzleRoot.transform.localScale = Vector3.one * 0.30f;
            LuminousAoECircleBuilder.CreateZoltraakBloomCircle(muzzleRoot.transform, "MuzzleRose", radius: 0.44f, primary, intensity: 2.05f);
            fx.StartCoroutine(fx.AnimateScaleAndDestroy(muzzleRoot.transform, Vector3.one * 0.30f, Vector3.one * 0.92f, 0.28f, spinZ: 240f));

            for (int i = 0; i < 2; i++)
            {
                SpawnExpandingRing(origin + fwd * (0.24f + i * 0.38f), rot, 0.16f, 1.15f + i * 0.45f, 0.20f + i * 0.04f, i == 0 ? primary * 1.45f : primary * 1.15f, 0.06f);
            }

            SpawnFlashLight(origin + fwd * 0.3f, primary, intensity: 6.0f, range: 9f, duration: 0.14f);

            if (prof != null && (prof.IsFusion || prof.IsCataclysm))
                fx.TriggerPostProcessPunch(prof.IsCataclysm ? 1.0f : 0.42f);
        }

        // ==================== 2. ANÉIS SUPERSÔNICOS EM VOO (MACH RINGS) ====================
        public static void SpawnFlightMachRing(Vector3 pos, Vector3 forward, Color hdrColor, float scale = 1.0f)
        {
            Quaternion rot = ModularSpellVfxController.ComputeSafeLookRotation(forward);
            SpawnExpandingRing(pos, rot, 0.32f * scale, 1.85f * scale, 0.22f, hdrColor, 0.09f * scale);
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
            int sheetX = visualProf != null ? Mathf.Max(1, visualProf.particleSheetTilesX) : 1;
            int sheetY = visualProf != null ? Mathf.Max(1, visualProf.particleSheetTilesY) : 1;
            bool additiveParticles = visualProf == null || visualProf.particleAdditiveBlend;
            bool persistentAftermath = visualProf != null && visualProf.hasPersistentAftermath;

            bool isCataclysm = prof != null && prof.IsCataclysm;
            float mult = Mathf.Clamp(scale * (isCataclysm ? 1.95f : (isHeavyOrFusion ? 1.38f : 1.0f)), 0.75f, 3.2f);
            Color primary = prof != null ? prof.PrimaryColor : new Color(1f, 0.55f, 0.12f);
            Color hdr = prof != null ? prof.EmissiveColor * 1.75f : primary * 4.5f;
            Material addMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            Material alphaMat = SpellElementFlyweight.GetSharedParticlesMaterial(additive: false);

            // Luz dinâmica de alto impacto (exceto materiais puramente foscos como Lama/Rocha pura)
            if (visualProf == null || !visualProf.suppressPointLight)
                SpawnFlashLight(pos + Vector3.up * 1.2f, primary, intensity: 28f * mult, range: 28f * mult, duration: 0.36f);

            Quaternion flatRot = Quaternion.Euler(90f, 0f, 0f);

            switch (archetype)
            {
                case ImpactArchetype.SkyPillar:
                {
                    // Duplo anel de choque celeste + faíscas radiais velozes (ZERO esfera sólida na base!)
                    SpawnExpandingRing(pos + Vector3.up * 0.25f, flatRot, 0.8f * mult, 11.5f * mult, 0.38f, hdr, 0.36f * mult);
                    SpawnExpandingRing(pos + Vector3.up * 0.85f, Quaternion.Euler(82f, 25f, 0f), 0.5f * mult, 8.0f * mult, 0.30f, Color.white * 2.4f, 0.22f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.6f, primary, hdr, mult * 1.15f, particleTex, additiveParticles, count: 52, speed: 18f, gravity: 0.25f, stretch: true, sheetX: sheetX, sheetY: sheetY);
                    SpawnTexturedBurst(pos + Vector3.up * 0.9f, new Color(0.28f, 0.24f, 0.20f, 0.68f), new Color(0.28f, 0.24f, 0.20f, 0.68f), mult * 1.15f, null, false, count: 18, speed: 7.5f, gravity: -0.25f, stretch: false, matOverride: SpellElementFlyweight.GetSharedSmokeMaterial());
                    break;
                }

                case ImpactArchetype.FireballBurst:
                {
                    // Explosão vulcânica/ígnea volumétrica real: 2 anéis de choque + pluma de chamas + cogumelo de fumaça + faíscas balísticas (ZERO esferas sólidas!)
                    SpawnExpandingRing(pos + Vector3.up * 0.22f, flatRot, 0.9f * mult, 11.2f * mult, 0.38f, hdr, 0.38f * mult);
                    SpawnExpandingRing(pos + Vector3.up * 0.75f, Quaternion.Euler(78f, 40f, 0f), 0.6f * mult, 7.6f * mult, 0.28f, new Color(3.2f, 2.2f, 0.8f, 1f), 0.22f * mult);
                    Material fireMat = (sheetX > 1 || sheetY > 1) ? null : SpellElementFlyweight.GetSharedFireMaterial();
                    SpawnTexturedBurst(pos + Vector3.up * 0.65f, primary, hdr, mult * 1.25f, particleTex, additiveParticles, count: 64, speed: 14.5f, gravity: -0.55f, stretch: false, matOverride: fireMat, sheetX: sheetX, sheetY: sheetY);
                    // Faíscas incandescentes voando em arco balístico
                    SpawnTexturedBurst(pos + Vector3.up * 0.5f, Color.Lerp(primary, Color.white, 0.55f), hdr * 1.3f, mult * 0.9f, null, true, count: 44, speed: 19f, gravity: 1.35f, stretch: true);
                    // Coluna espessa de fumaça vulcânica subindo alto
                    SpawnTexturedBurst(pos + Vector3.up * (1.3f * mult), new Color(0.20f, 0.17f, 0.18f, 0.82f), new Color(0.20f, 0.17f, 0.18f, 0.82f), mult * 1.45f, null, false, count: 26, speed: 7.2f, gravity: -0.42f, stretch: false, matOverride: SpellElementFlyweight.GetSharedSmokeMaterial());
                    break;
                }

                case ImpactArchetype.WindCyclone:
                {
                    for (int r = 0; r < 4; r++)
                    {
                        float h = 0.25f + r * 0.95f * mult;
                        float startR = (0.5f + r * 0.25f) * mult;
                        float endR = (4.5f + r * 2.1f) * mult;
                        Quaternion tilt = Quaternion.Euler(90f + Random.Range(-10f, 10f), Random.Range(0f, 180f), 0f);
                        SpawnExpandingRing(pos + Vector3.up * h, tilt, startR, endR, 0.34f + r * 0.06f, hdr, 0.22f * mult);
                    }
                    SpawnTexturedBurst(pos + Vector3.up * 0.8f, primary, hdr, mult, particleTex, additiveParticles, count: 42, speed: 15f, gravity: -0.1f, stretch: false, orbitalY: 8.8f, sheetX: sheetX, sheetY: sheetY);
                    break;
                }

                case ImpactArchetype.EarthRupture:
                {
                    SpawnCrownSpikes(pos, primary, visualProf != null ? visualProf.surfaceBaseColor : primary, mult, count: 6, isCrystal: false);
                    SpawnExpandingRing(pos + Vector3.up * 0.18f, flatRot, 0.8f * mult, 8.2f * mult, 0.34f, primary * 1.45f, 0.38f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.5f, visualProf != null ? visualProf.surfaceBaseColor : primary, primary, mult, particleTex, additive: false, count: 40, speed: 11.5f, gravity: 1.4f, stretch: false, sheetX: sheetX, sheetY: sheetY);
                    break;
                }

                case ImpactArchetype.LiquidSplash:
                {
                    Color tint = visualProf != null && visualProf.suppressPointLight ? visualProf.surfaceBaseColor : primary;
                    SpawnExpandingRing(pos + Vector3.up * 0.15f, flatRot, 0.6f * mult, 7.2f * mult, 0.36f, additiveParticles ? hdr : tint, 0.28f * mult);
                    Material fluidMat = (sheetX > 1 || sheetY > 1) ? null : SpellElementFlyweight.GetSharedFluidMaterial();
                    SpawnTexturedBurst(pos + Vector3.up * 0.4f, tint, additiveParticles ? hdr : tint, mult, particleTex, additiveParticles, count: 48, speed: 12.5f, gravity: 1.65f, stretch: false, matOverride: fluidMat, sheetX: sheetX, sheetY: sheetY);
                    break;
                }

                case ImpactArchetype.IceShatter:
                {
                    SpawnCrownSpikes(pos, primary, hdr, mult, count: 6, isCrystal: true);
                    SpawnExpandingRing(pos + Vector3.up * 0.2f, flatRot, 0.6f * mult, 8.2f * mult, 0.35f, hdr, 0.24f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.6f, Color.Lerp(primary, Color.white, 0.4f), hdr, mult, particleTex, additive: true, count: 48, speed: 10.5f, gravity: 0.25f, stretch: false, sheetX: sheetX, sheetY: sheetY);
                    break;
                }

                case ImpactArchetype.GravityImplosion:
                {
                    GameObject darkCore = CreateNoColliderPrimitive("ImplosionCore", PrimitiveType.Sphere, pos + Vector3.up * 0.8f, Vector3.one * (2.8f * mult), alphaMat, new Color(0.02f, 0.01f, 0.04f, 0.96f));
                    fx.StartCoroutine(fx.AnimateSphereFade(darkCore, 2.8f * mult, 0.2f, 0.34f, new Color(0.02f, 0.01f, 0.04f, 0.96f)));

                    SpawnExpandingRing(pos + Vector3.up * 0.8f, flatRot, 9.2f * mult, 0.4f, 0.34f, hdr, 0.32f * mult);
                    SpawnExpandingRing(pos + Vector3.up * 0.8f, Quaternion.Euler(45f, 30f, 0f), 7.0f * mult, 0.3f, 0.30f, Color.white * 2.2f, 0.20f * mult);
                    SpawnTexturedBurst(pos + Vector3.up * 0.8f, primary, hdr, mult, particleTex, additiveParticles, count: 40, speed: -8.5f, gravity: 0f, stretch: false, orbitalY: 7.0f, sheetX: sheetX, sheetY: sheetY);
                    break;
                }
            }

            if (persistentAftermath)
            {
                Color aftermathCol = visualProf != null && visualProf.suppressPointLight ? visualProf.surfaceBaseColor : primary;
                Material aftermathMat = (sheetX > 1 || sheetY > 1)
                    ? null
                    : (archetype == ImpactArchetype.FireballBurst
                        ? SpellElementFlyweight.GetSharedFireMaterial()
                        : (archetype == ImpactArchetype.LiquidSplash
                            ? SpellElementFlyweight.GetSharedFluidMaterial()
                            : SpellElementFlyweight.GetSharedSmokeMaterial()));
                SpawnPersistentAftermath(pos, aftermathCol, additiveParticles ? hdr : aftermathCol, mult, particleTex, additiveParticles, aftermathMat, sheetX, sheetY);
            }

            // Pulso de Pós-Processamento + Camera Shake + Anime Impact Frame P&B (Fragor / Fusões Pesadas / Cataclismos)
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                float dist = Vector3.Distance(mainCam.transform.position, pos);
                float proximity = Mathf.Clamp01(1f - dist / 65f);
                if (proximity > 0.08f)
                {
                    float punch = proximity * (isCataclysm ? 1.25f : (isHeavyOrFusion ? 0.78f : 0.40f));
                    fx.TriggerPostProcessPunch(punch);
                    if (SpellCameraFeedback.LocalInstance != null)
                        SpellCameraFeedback.LocalInstance.TriggerKick(0.45f * punch, 5.6f * punch, 0.22f * punch);

                    if ((isCataclysm || (isHeavyOrFusion && scale >= 1.15f)) && proximity > 0.22f)
                    {
                        int frames = isCataclysm ? 4 : (scale >= 1.55f ? 3 : 2);
                        TriggerAnimeImpactFrame(frames, punch);
                    }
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
            _postPunchRoutine = StartCoroutine(PostProcessPunchRoutine(Mathf.Clamp(intensity, 0.15f, 1.35f)));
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
            const float dur = 0.22f;
            while (elapsed < dur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / dur);
                float env = Mathf.Sin(t * Mathf.PI);

                if (_bloom != null)
                    _bloom.intensity.Override(_baseBloomIntensity + 0.55f * intensity * env);

                if (_chromatic != null)
                {
                    _chromatic.active = true;
                    _chromatic.intensity.Override(0.45f * intensity * env);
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

        // ==================== HELPERS DE IMPACTO CONCEITUAL (ZERO MATERIAL CLONING) ====================
        private static Material GetSharedSpikeMaterial(bool isCrystal)
        {
            if (isCrystal)
            {
                if (_sharedCrystalSpikeMat == null)
                {
                    Shader sh = Shader.Find("Custom/MagicWorld/StylizedCrystalSpell") ?? Shader.Find("Universal Render Pipeline/Unlit");
                    _sharedCrystalSpikeMat = new Material(sh) { name = "MAT_SharedCrystalCrownSpike", enableInstancing = true };
                }
                return _sharedCrystalSpikeMat;
            }
            if (_sharedSolidSpikeMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/StylizedSolidSpell") ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedSolidSpikeMat = new Material(sh) { name = "MAT_SharedSolidCrownSpike", enableInstancing = true };
            }
            return _sharedSolidSpikeMat;
        }

        private static void SpawnCrownSpikes(Vector3 center, Color primary, Color col, float mult, int count, bool isCrystal)
        {
            AnimeImpactFX fx = EnsureInstance();
            if (fx == null) return;

            Material sharedMat = GetSharedSpikeMaterial(isCrystal);
            GameObject root = new GameObject(isCrystal ? "IceCrownShatter" : "EarthCrownRupture");
            root.transform.position = center;

            if (_mpb == null) _mpb = new MaterialPropertyBlock();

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
                mr.sharedMaterial = sharedMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                _mpb.Clear();
                _mpb.SetColor(BaseColorId, col);
                _mpb.SetColor(RimColorId, primary * 3.5f);
                mr.SetPropertyBlock(_mpb);
            }

            fx.StartCoroutine(fx.AnimateCrownAndDestroy(root, 0.78f));
        }

        private IEnumerator AnimateCrownAndDestroy(GameObject root, float dur)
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
            if (root != null) Destroy(root);
        }

        private static void SpawnTexturedBurst(
            Vector3 pos, Color primary, Color hdr, float mult, Texture2D tex, bool additive,
            int count, float speed, float gravity, bool stretch, float orbitalY = 0f, Material matOverride = null,
            int sheetX = 1, int sheetY = 1)
        {
            // Desativado antes do AddComponent para evitar Assert "Setting duration while system is still playing"
            GameObject go = new GameObject("AnimeTexturedBurst");
            go.SetActive(false);
            go.transform.position = pos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.duration = 0.25f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.90f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.65f * mult, speed * 1.25f * mult);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f * mult, 0.98f * mult);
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

            ConfigureParticleSheet(ps, sheetX, sheetY);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch)
            {
                psr.lengthScale = 2.4f;
                psr.velocityScale = 0.14f;
            }
            psr.sharedMaterial = matOverride != null ? matOverride : SpellElementFlyweight.GetSharedParticlesMaterial(additive: additive);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyParticleVisualBlock(psr, additive ? hdr : primary, tex);

            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 1.35f);
        }

        private static void SpawnPersistentAftermath(Vector3 pos, Color primary, Color hdr, float mult, Texture2D tex, bool additive, Material matOverride = null, int sheetX = 1, int sheetY = 1)
        {
            Vector3 ground = pos;
            if (Physics.Raycast(pos + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
                ground = hit.point + Vector3.up * 0.08f;

            GameObject go = new GameObject("AnimeImpactAftermath");
            go.SetActive(false);
            go.transform.position = ground;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.duration = 4.0f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f * mult);
            main.startSize = new ParticleSystem.MinMaxCurve(0.55f * mult, 1.15f * mult);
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

            ConfigureParticleSheet(ps, sheetX, sheetY);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = matOverride != null ? matOverride : SpellElementFlyweight.GetSharedParticlesMaterial(additive: additive);
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyParticleVisualBlock(psr, additive ? hdr * 0.75f : primary, tex);

            go.SetActive(true);
            ps.Play(true);
            Destroy(go, 5.6f);
        }

        public static void ConfigureParticleSheet(ParticleSystem ps, int tilesX, int tilesY)
        {
            if (ps == null) return;
            var tsa = ps.textureSheetAnimation;
            if (tilesX > 1 || tilesY > 1)
            {
                tsa.enabled = true;
                tsa.mode = ParticleSystemAnimationMode.Grid;
                tsa.numTilesX = Mathf.Max(1, tilesX);
                tsa.numTilesY = Mathf.Max(1, tilesY);
                tsa.animation = ParticleSystemAnimationType.WholeSheet;
                tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
                tsa.cycleCount = 1;
            }
            else
            {
                tsa.enabled = false;
            }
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
