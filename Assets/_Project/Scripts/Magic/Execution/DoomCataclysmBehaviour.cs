using System.Collections;
using System.Collections.Generic;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.UI;
using MagicWorld.Magic.Visuals;
using MagicWorld.Networking;
using MagicWorld.VoxelWorld;
using MagicWorld.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Magia Proibida Secreta: D O O M (6-6-6 — 3x Umbra em Fusão ou comando de voz "Doom").
    /// Fases:
    /// 1) Ritual de 3.0s (orquestrado antes do lançamento, interrompível por stun/freeze/morte):
    ///    - Silêncio abrupto na música da arena + 3 badaladas graves de sino de catedral + Sub-Bass Drop
    ///    - Banner minimalista preto "D O O M" tremendo na tela (sem subtítulo)
    ///    - Penumbra carmesim-negra global no céu, nuvens, sol e névoa
    ///    - Fenda Dimensional / Olho Abissal 3D (SM_VFX_Doom_SkyRiftEye.fbx, ~155m) rasga o céu lentamente!
    /// 2) Fase 1 do Clímax (2.0s) — INVERSÃO GRAVITACIONAL (raio 28m):
    ///    - Inimigos, árvores reais, ruínas/pilares e blocos arrancados do terreno flutuam impotentes para o céu
    ///      conectados por filamentos de energia carmesim-negra ao Olho Abissal!
    /// 3) Fase 2 do Clímax (Esmagamento do Julgamento):
    ///    - Anime Impact Frame P&B (4 frames) + estrondo apocalíptico
    ///    - TUDO despenca violentamente para o solo (derruba voo, quebra escudos, dispel, silêncio, cegueira, stun)
    ///    - 11 Pilares verticais de Chamas Negras & Carmesins rasgam o campo de batalha esculpindo crateras reais!
    /// 4) Encerramento (1.8s):
    ///    - Pilares dissolvem em cinzas, Fenda no Céu costura e fecha, luz do dia e música retornam!
    /// 100% sharedMaterial + MaterialPropertyBlock (ZERO clonagem), ShadowCastingMode.Off, ZERO bolinhas sólidas.
    /// </summary>
    public sealed class DoomCataclysmBehaviour : MonoBehaviour
    {
        public const float CastDuration = 3.0f;
        public const float GravityInvertDuration = 2.0f;
        public const float FlamePillarsDuration = 2.85f;
        public const float ClosingDuration = 1.85f;
        public const float EffectRadius = 84.0f;   // 3x maior: 168m de diâmetro cobrindo toda a arena!
        public const float SkyRiftHeight = 115.0f; // Alto nos céus rasgando acima das nuvens!

        private static readonly int IrisColorId = Shader.PropertyToID("_IrisColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int VoidColorId = Shader.PropertyToID("_VoidColor");
        private static readonly int OpenAmountId = Shader.PropertyToID("_OpenAmount");
        private static readonly int PulseIntensityId = Shader.PropertyToID("_PulseIntensity");
        private static readonly int SlitWidthId = Shader.PropertyToID("_SlitWidth");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");

        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int BodyColorId = Shader.PropertyToID("_BodyColor");
        private static readonly int BeamRimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int FlowParamsId = Shader.PropertyToID("_FlowParams");
        private static readonly int BeamParamsId = Shader.PropertyToID("_BeamParams");
        private static readonly int LifecycleParamsId = Shader.PropertyToID("_LifecycleParams");

        private static Material _sharedSkyRiftMat;
        private static MaterialPropertyBlock _mpb;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sharedSkyRiftMat = null;
            _mpb = null;
        }

        private static Material GetSkyRiftMaterial()
        {
            if (_sharedSkyRiftMat == null)
            {
                Shader sh = Shader.Find("Custom/MagicWorld/DoomSkyRift")
                    ?? Shader.Find("Custom/MagicWorld/BleachEclipseMoon")
                    ?? Shader.Find("Universal Render Pipeline/Unlit");
                _sharedSkyRiftMat = new Material(sh) { name = "MAT_DoomSkyRift_Shared", enableInstancing = true };
            }
            return _sharedSkyRiftMat;
        }

        private static MaterialPropertyBlock Mpb => _mpb ?? (_mpb = new MaterialPropertyBlock());

        // ==================== HANDLE DO OLHO ABISSAL NO CÉU (COMPARTILHADO ENTRE CAST E CLÍMAX) ====================
        public sealed class SkyRiftVisualHandle
        {
            public GameObject Root;
            public Renderer RiftRenderer;
            public Transform RiftTransform;
            public Transform HaloRingTransform;
            public Light SkyRedLight;
            public ParticleSystem AshParticles;
            public int PenumbraToken = -1;

            public void ApplyEyeState(float openAmount, float pulseIntensity, float slitWidth, float alpha)
            {
                if (RiftRenderer == null) return;
                MaterialPropertyBlock b = Mpb;
                b.Clear();
                b.SetColor(IrisColorId, new Color(3.2f, 0.12f, 0.18f, 1f));
                b.SetColor(RimColorId, new Color(3.8f, 0.16f, 0.28f, 1f));
                b.SetColor(VoidColorId, new Color(0.010f, 0.003f, 0.018f, 1f));
                b.SetFloat(OpenAmountId, Mathf.Clamp01(openAmount));
                b.SetFloat(PulseIntensityId, Mathf.Max(0f, pulseIntensity));
                b.SetFloat(SlitWidthId, Mathf.Clamp(slitWidth, 0.025f, 0.30f));
                b.SetFloat(AlphaId, Mathf.Clamp01(alpha));
                RiftRenderer.SetPropertyBlock(b);
            }
        }

        public static SkyRiftVisualHandle SpawnSkyRiftOverhead(Vector3 arenaCenter)
        {
            SkyRiftVisualHandle handle = new SkyRiftVisualHandle();
            Vector3 skyPos = arenaCenter + Vector3.up * SkyRiftHeight;

            GameObject root = new GameObject("Doom_AbyssalSkyRiftRoot");
            root.transform.position = skyPos;
            handle.Root = root;

            // 1) Malha 3D Blender: SM_VFX_Doom_SkyRiftEye.fbx (escala 8.4x -> ~392m rasgando o horizonte inteiro!)
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh riftMesh = lib != null && lib.doomSkyRiftMesh != null
                ? lib.doomSkyRiftMesh
                : ProceduralSpellMeshCache.GetAccretionDiskMesh();

            GameObject eyeGo = new GameObject("Doom_SkyRiftEyeMesh");
            eyeGo.transform.SetParent(root.transform, false);
            eyeGo.transform.localPosition = Vector3.zero;
            eyeGo.transform.localRotation = Quaternion.identity;
            eyeGo.transform.localScale = Vector3.one * 8.4f;

            MeshFilter mf = eyeGo.AddComponent<MeshFilter>();
            mf.sharedMesh = riftMesh;
            MeshRenderer mr = eyeGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = GetSkyRiftMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            handle.RiftRenderer = mr;
            handle.RiftTransform = eyeGo.transform;
            handle.ApplyEyeState(openAmount: 0.02f, pulseIntensity: 0.5f, slitWidth: 0.11f, alpha: 1f);

            // 2) Selo Rúnico Proibido Colossal ao redor da fenda no céu (3x maior: 252m de diâmetro!)
            GameObject halo = LuminousAoECircleBuilder.CreateGroundMagicCircle(
                root.transform, "DoomSkyForbiddenSeal",
                radius: 126f,
                elementColor: new Color(0.90f, 0.06f, 0.14f, 1f),
                out _,
                intensity: 3.1f);
            if (halo != null)
            {
                halo.transform.localPosition = Vector3.down * 4.5f;
                halo.transform.localRotation = Quaternion.Euler(180f, 0f, 0f); // Virado para baixo olhando para a arena!
                handle.HaloRingTransform = halo.transform;
            }

            // Afasta nuvens próximas radialmente para abrir os céus ao redor do Olho Abissal!
            PartNearbySkyClouds(skyPos, 155f);

            // 3) Luz carmesim sinistra projetando do rasgo no céu sobre toda a arena
            GameObject lightGo = new GameObject("DoomSkyCrimsonLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = Vector3.down * 18f;
            Light l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.95f, 0.08f, 0.16f, 1f);
            l.intensity = 26f;
            l.range = 340f;
            l.shadows = LightShadows.None;
            handle.SkyRedLight = l;

            // 4) Cinzas negras e faíscas carmesins escorrendo da fenda dimensional colossal
            GameObject ashGo = new GameObject("DoomSkyAshCurtain");
            ashGo.SetActive(false);
            ashGo.transform.SetParent(root.transform, false);
            ashGo.transform.localPosition = Vector3.down * 6f;
            ParticleSystem ps = ashGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.4f, 4.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 18f);
            main.startSize = new ParticleSystem.MinMaxCurve(2.4f, 6.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.95f, 0.10f, 0.18f, 0.85f),
                new Color(0.05f, 0.01f, 0.05f, 0.90f));
            main.gravityModifier = 0.25f;
            main.maxParticles = 240;
            var em = ps.emission;
            em.rateOverTime = 84f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(175f, 6f, 88f);
            var psr = ashGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            ashGo.SetActive(true);
            ps.Play(true);
            handle.AshParticles = ps;

            // 5) Penumbra apocalíptica carmesim-negra global
            handle.PenumbraToken = EclipsePenumbraAtmosphereController.Acquire(isCrimson: true);
            EclipsePenumbraAtmosphereController.SetWeight(handle.PenumbraToken, 0.15f, isCrimson: true);

            return handle;
        }

        private static void PartNearbySkyClouds(Vector3 skyCenter, float radius)
        {
            EnvironmentalCloudTag[] clouds = FindObjectsByType<EnvironmentalCloudTag>();
            float rSq = radius * radius;
            for (int i = 0; i < clouds.Length; i++)
            {
                EnvironmentalCloudTag c = clouds[i];
                if (c == null) continue;
                Vector3 d = c.transform.position - skyCenter;
                Vector2 flat = new Vector2(d.x, d.z);
                if (flat.sqrMagnitude <= rSq)
                {
                    Vector3 pushDir = flat.sqrMagnitude > 1f
                        ? new Vector3(d.x, 0f, d.z).normalized
                        : Vector3.right;
                    c.PushAndDissipate(pushDir, 32f);
                }
            }
        }

        public static IEnumerator CollapseInterruptedRiftRoutine(SkyRiftVisualHandle handle)
        {
            if (handle == null) yield break;
            if (handle.AshParticles != null)
                handle.AshParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            float t = 0f;
            const float dur = 0.75f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                handle.ApplyEyeState(1f - u, 0.3f, 0.06f, 1f - u);
                if (handle.PenumbraToken >= 0)
                    EclipsePenumbraAtmosphereController.SetWeight(handle.PenumbraToken, 1f - u, isCrimson: true);
                if (handle.SkyRedLight != null)
                    handle.SkyRedLight.intensity = Mathf.Lerp(14f, 0f, u);
                yield return null;
            }

            if (handle.PenumbraToken >= 0)
                EclipsePenumbraAtmosphereController.Release(handle.PenumbraToken);
            if (handle.Root != null)
                Destroy(handle.Root);
        }

        // ==================== EXECUÇÃO DO CLÍMAX (INVERSÃO GRAVITACIONAL -> ESMAGAMENTO -> PILARES) ====================

        private sealed class LevitatedPropRecord
        {
            public UprootedScenePropHandle Handle;
            public Transform Tr;
            public Vector3 StartPos;
            public float TargetLift;
            public Vector3 SpinAxis;
            public LineRenderer Tether;
        }

        private sealed class LevitatedClodRecord
        {
            public GameObject Go;
            public Transform Tr;
            public Vector3 BasePos;
            public float TargetLift;
            public Vector3 SpinAxis;
            public bool Slammed;
            public Vector3 SlamVel;
        }

        private sealed class FlamePillarRecord
        {
            public GameObject Root;
            public Transform Core;
            public Transform Sheath;
            public Transform Ribbons;
            public Renderer[] Renderers;
            public Vector3 BaseCoreScale;
            public Vector3 BaseSheathScale;
            public Vector3 BaseRibbonsScale;
            public float SpawnDelay;
            public bool ImpactTriggered;
            public Vector3 GroundPos;
        }

        private readonly List<LevitatedPropRecord> _levitatedProps = new List<LevitatedPropRecord>(56);
        private readonly List<LevitatedClodRecord> _levitatedClods = new List<LevitatedClodRecord>(60);
        private readonly List<LineRenderer> _playerTethers = new List<LineRenderer>(16);
        private readonly List<FlamePillarRecord> _flamePillars = new List<FlamePillarRecord>(20);

        private SkyRiftVisualHandle _skyRift;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private Vector3 _center;
        private int _castSeed;
        private bool _isOwnerAuthoritative;
        private GameObject _groundSeal;
        private ParticleSystem _risingAshVortex;
        private bool _releasedProps;

        public void Launch(
            SkyRiftVisualHandle existingSkyRift,
            Vector3 arenaCenter,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            int castSeed,
            bool isOwnerAuthoritative)
        {
            _center = SnapGround(arenaCenter);
            transform.position = _center;
            _skyRift = existingSkyRift ?? SpawnSkyRiftOverhead(_center);
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _castSeed = castSeed;
            _isOwnerAuthoritative = isOwnerAuthoritative;

            if (_skyRift.Root != null)
                _skyRift.Root.transform.position = _center + Vector3.up * SkyRiftHeight;

            StartCoroutine(RunDoomClimaxSequence());
        }

        private IEnumerator RunDoomClimaxSequence()
        {
            // Selo proibido gigante no solo sob o olhar do Olho Abissal
            _groundSeal = LuminousAoECircleBuilder.CreateGroundMagicCircle(
                transform, "DoomGroundAbyssSeal",
                radius: EffectRadius,
                elementColor: new Color(0.92f, 0.06f, 0.14f, 1f),
                out _,
                intensity: 3.1f);
            if (_groundSeal != null)
                _groundSeal.transform.localPosition = Vector3.up * 0.18f;

            SpawnRisingGravityVortexParticles();

            // ------------------------------------------------------------------
            // FASE 1 (2.0s): INVERSÃO GRAVITACIONAL (TUDO FLUTUA PARA O OLHO NO CÉU!)
            // ------------------------------------------------------------------
            ClaimNearbyPropsForLevitation();
            SpawnLevitatingGroundClods();

            float elapsed = 0f;
            float pullTick = 0f;
            Vector3 eyePos = _center + Vector3.up * (SkyRiftHeight - 2f);

            while (elapsed < GravityInvertDuration)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                float u = Mathf.Clamp01(elapsed / GravityInvertDuration);

                // Mantém penumbra máxima e pulsa o Olho Abissal observando a arena
                if (_skyRift != null)
                {
                    if (_skyRift.PenumbraToken >= 0)
                        EclipsePenumbraAtmosphereController.SetWeight(_skyRift.PenumbraToken, 1.0f, isCrimson: true);
                    float pulse = 1.2f + u * 2.2f + Mathf.Sin(elapsed * 14f) * 0.35f;
                    float slit = Mathf.Lerp(0.11f, 0.055f, u); // Pupila estreita fixando nas vítimas!
                    _skyRift.ApplyEyeState(1.0f, pulse, slit, 1.0f);
                    if (_skyRift.HaloRingTransform != null)
                        _skyRift.HaloRingTransform.Rotate(0f, 32f * dt, 0f, Space.Self);
                    if (_skyRift.SkyRedLight != null)
                        _skyRift.SkyRedLight.intensity = Mathf.Lerp(26f, 52f, u);
                }

                if (_groundSeal != null)
                    _groundSeal.transform.Rotate(0f, -20f * dt, 0f, Space.Self);

                // Levita árvores, estruturas e pedras arrancadas do chão lentamente para o alto
                StepLevitationUpward(u, dt, eyePos);

                // Inverte a gravidade dos inimigos na área colossal de 84m!
                pullTick -= dt;
                if (pullTick <= 0f)
                {
                    pullTick = 0.10f;
                    ApplyGravityInversionToPlayers(eyePos, u);
                }

                // Tremor crescente na câmera em toda a arena
                if (NetworkMagePlayer.LocalPlayer != null && Vector3.Distance(NetworkMagePlayer.LocalPlayer.transform.position, _center) <= EffectRadius + 65f)
                {
                    NetworkMagePlayer.LocalPlayer.TriggerCameraMicroShake(0.06f + u * 0.15f, 0.12f);
                }

                yield return null;
            }

            // Limpa filamentos de levitação antes do esmagamento
            ClearPlayerTethers();
            if (_risingAshVortex != null)
                _risingAshVortex.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            // ------------------------------------------------------------------
            // FASE 2: ESMAGAMENTO DO JULGAMENTO (IMPACT FRAME + SLAM + 11 PILARES!)
            // ------------------------------------------------------------------
            AnimeImpactFX.TriggerAnimeImpactFrame(frameCount: 4, shakeStrength: 1.40f);
            SpellAudioLibrary.PlayDoomJudgmentSlam(_center);

            if (SpellCameraFeedback.LocalInstance != null)
                SpellCameraFeedback.LocalInstance.TriggerKick(0.95f, 11.5f, 0.42f);

            if (_skyRift != null)
            {
                _skyRift.ApplyEyeState(1.0f, 4.0f, 0.18f, 1.0f);
                if (_skyRift.SkyRedLight != null) _skyRift.SkyRedLight.intensity = 90f;
            }

            // 1) Esmaga violentamente TODOS os inimigos no raio colossal de 84m + dano massivo + quebra escudos + dispel + silêncio!
            ExecuteJudgmentSlamOnPlayers();

            // 2) Esmaga todas as árvores/estruturas levitadas e os torrões de rocha de volta no chão!
            SlamLevitatedPropsAndClodsDown();

            // 3) 3 Ondas de choque apocalípticas carmesim-negras horizontais varrendo toda a arena (168m!)
            AnimeImpactFX.SpawnFlightMachRing(_center + Vector3.up * 1.2f, Vector3.up, new Color(2.6f, 0.12f, 0.22f, 1f), 38.0f);
            AnimeImpactFX.SpawnFlightMachRing(_center + Vector3.up * 3.0f, Vector3.up, new Color(1.4f, 0.05f, 0.14f, 1f), 64.0f);
            AnimeImpactFX.SpawnFlightMachRing(_center + Vector3.up * 4.8f, Vector3.up, new Color(0.95f, 0.04f, 0.12f, 1f), 88.0f);

            // 4) Ergue 19 Pilares Verticais Colosso de Chamas Negras & Carmesins por toda a arena!
            SpawnBlackCrimsonFlamePillars();

            // Mantém os 11 pilares rugindo e queimando por 2.65s enquanto os torrões caem
            float pillarElapsed = 0f;
            while (pillarElapsed < FlamePillarsDuration)
            {
                float dt = Time.deltaTime;
                pillarElapsed += dt;
                float pu = Mathf.Clamp01(pillarElapsed / FlamePillarsDuration);

                StepSlammedClods(dt);
                StepFlamePillars(pillarElapsed, pu, dt);

                if (_skyRift != null)
                {
                    float eyePulse = Mathf.Lerp(3.6f, 1.0f, pu);
                    _skyRift.ApplyEyeState(1.0f, eyePulse, Mathf.Lerp(0.16f, 0.08f, pu), 1.0f);
                    if (_skyRift.HaloRingTransform != null)
                        _skyRift.HaloRingTransform.Rotate(0f, 48f * dt, 0f, Space.Self);
                    if (_skyRift.SkyRedLight != null)
                        _skyRift.SkyRedLight.intensity = Mathf.Lerp(54f, 16f, pu);
                }

                yield return null;
            }

            // Destrói os pilares de chama negra após dissiparem
            for (int i = 0; i < _flamePillars.Count; i++)
                if (_flamePillars[i] != null && _flamePillars[i].Root != null)
                    Destroy(_flamePillars[i].Root);
            _flamePillars.Clear();

            if (_groundSeal != null) Destroy(_groundSeal);

            // ------------------------------------------------------------------
            // FASE 3 (1.85s): FENDA NO CÉU COSTURA E FECHA + RETORNO DO DIA
            // ------------------------------------------------------------------
            if (_skyRift != null && _skyRift.AshParticles != null)
                _skyRift.AshParticles.Stop(true, ParticleSystemStopBehavior.StopEmitting);

            float closeElapsed = 0f;
            while (closeElapsed < ClosingDuration)
            {
                float dt = Time.deltaTime;
                closeElapsed += dt;
                float cu = Mathf.Clamp01(closeElapsed / ClosingDuration);
                float ease = cu * cu * (3f - 2f * cu);

                StepSlammedClods(dt);

                if (_skyRift != null)
                {
                    float openAmt = Mathf.Clamp01(1f - ease);
                    float alpha = 1f - Mathf.SmoothStep(0.75f, 1.0f, cu);
                    _skyRift.ApplyEyeState(openAmt, Mathf.Lerp(1.2f, 0.2f, cu), Mathf.Lerp(0.08f, 0.025f, cu), alpha);
                    if (_skyRift.HaloRingTransform != null)
                        _skyRift.HaloRingTransform.localScale = Vector3.one * Mathf.Max(0.01f, 1f - ease);
                    if (_skyRift.SkyRedLight != null)
                        _skyRift.SkyRedLight.intensity = Mathf.Lerp(16f, 0f, ease);
                    if (_skyRift.PenumbraToken >= 0)
                        EclipsePenumbraAtmosphereController.SetWeight(_skyRift.PenumbraToken, 1f - ease, isCrimson: true);
                }

                yield return null;
            }

            CleanupAll();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            CleanupAll();
        }

        private void CleanupAll()
        {
            ClearPlayerTethers();

            if (!_releasedProps)
                SlamLevitatedPropsAndClodsDown();

            for (int i = 0; i < _levitatedClods.Count; i++)
                if (_levitatedClods[i] != null && _levitatedClods[i].Go != null)
                    Destroy(_levitatedClods[i].Go);
            _levitatedClods.Clear();

            for (int i = 0; i < _flamePillars.Count; i++)
                if (_flamePillars[i] != null && _flamePillars[i].Root != null)
                    Destroy(_flamePillars[i].Root);
            _flamePillars.Clear();

            if (_skyRift != null)
            {
                if (_skyRift.PenumbraToken >= 0)
                {
                    EclipsePenumbraAtmosphereController.Release(_skyRift.PenumbraToken);
                    _skyRift.PenumbraToken = -1;
                }
                if (_skyRift.Root != null)
                {
                    Destroy(_skyRift.Root);
                    _skyRift.Root = null;
                }
            }
        }

        // ==================== INVERSÃO GRAVITACIONAL EM PLAYERS, ÁRVORES & TERRENO ====================

        private void ClaimNearbyPropsForLevitation()
        {
            float rSq = EffectRadius * EffectRadius;
            const int maxProps = 54;

            for (int i = 0; i < FlammableTreeVisual.AllTrees.Count && _levitatedProps.Count < maxProps; i++)
            {
                FlammableTreeVisual tree = FlammableTreeVisual.AllTrees[i];
                if (tree == null || !tree.gameObject.activeInHierarchy) continue;
                Vector3 d = tree.transform.position - _center;
                d.y = 0f;
                if (d.sqrMagnitude <= rSq) TryClaimProp(tree.gameObject);
            }

            for (int i = 0; i < DestructibleArcaneProp.AllProps.Count && _levitatedProps.Count < maxProps; i++)
            {
                DestructibleArcaneProp prop = DestructibleArcaneProp.AllProps[i];
                if (prop == null || !prop.gameObject.activeInHierarchy) continue;
                Vector3 d = prop.transform.position - _center;
                d.y = 0f;
                if (d.sqrMagnitude <= rSq) TryClaimProp(prop.gameObject);
            }
        }

        private void TryClaimProp(GameObject go)
        {
            UprootedScenePropHandle handle = go.GetComponent<UprootedScenePropHandle>();
            if (handle == null) handle = go.AddComponent<UprootedScenePropHandle>();
            if (!handle.TryClaim()) return;

            LineRenderer tether = null;
            if (_levitatedProps.Count < 16)
            {
                tether = CreateGravityTetherLine(transform, $"DoomPropTether_{_levitatedProps.Count}", width: 0.34f);
            }

            _levitatedProps.Add(new LevitatedPropRecord
            {
                Handle = handle,
                Tr = go.transform,
                StartPos = go.transform.position,
                TargetLift = Random.Range(11.0f, 28.0f),
                SpinAxis = Random.onUnitSphere,
                Tether = tether
            });
        }

        private void SpawnLevitatingGroundClods()
        {
            System.Random rng = new System.Random(_castSeed ^ 6661);
            Material rockMat = PentaVisualExtensions.SolidMat;
            Color crimsonCrack = new Color(2.4f, 0.14f, 0.22f, 1f);

            for (int i = 0; i < 56; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float dist = Mathf.Lerp(5.0f, EffectRadius * 0.92f, Mathf.Sqrt((float)rng.NextDouble()));
                Vector3 basePos = SnapGround(new Vector3(_center.x + Mathf.Cos(ang) * dist, _center.y, _center.z + Mathf.Sin(ang) * dist));

                GameObject clod = GameObject.CreatePrimitive(PrimitiveType.Cube);
                clod.name = $"DoomGravityRock_{i}";
                Collider col = clod.GetComponent<Collider>();
                if (col != null) Destroy(col);
                clod.transform.position = basePos + Vector3.up * 0.35f;
                clod.transform.rotation = Random.rotation;

                float s = (float)(1.15 + rng.NextDouble() * 2.15);
                clod.transform.localScale = new Vector3(s * 1.25f, s * 0.85f, s * 1.05f);

                MeshRenderer mr = clod.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.sharedMaterial = rockMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    TornadoVisualBuilder.ApplySolidRockMpb(mr, new Color(0.14f, 0.11f, 0.16f, 1f), crimsonCrack, 0.72f);
                }

                _levitatedClods.Add(new LevitatedClodRecord
                {
                    Go = clod,
                    Tr = clod.transform,
                    BasePos = basePos,
                    TargetLift = (float)(10.0 + rng.NextDouble() * 26.0),
                    SpinAxis = Random.onUnitSphere
                });
            }
        }

        private void StepLevitationUpward(float u, float dt, Vector3 eyePos)
        {
            float smoothLift = Mathf.SmoothStep(0f, 1f, u);
            for (int i = 0; i < _levitatedProps.Count; i++)
            {
                LevitatedPropRecord p = _levitatedProps[i];
                if (p == null || p.Tr == null) continue;
                float wobble = Mathf.Sin(Time.time * 4.5f + i) * 0.35f;
                p.Tr.position = p.StartPos + Vector3.up * (p.TargetLift * smoothLift + wobble);
                p.Tr.Rotate(p.SpinAxis, (35f + u * 65f) * dt, Space.World);
                if (p.Tether != null)
                {
                    p.Tether.SetPosition(0, p.Tr.position);
                    p.Tether.SetPosition(1, eyePos);
                }
            }

            for (int i = 0; i < _levitatedClods.Count; i++)
            {
                LevitatedClodRecord c = _levitatedClods[i];
                if (c == null || c.Tr == null) continue;
                c.Tr.position = c.BasePos + Vector3.up * (0.25f + c.TargetLift * smoothLift);
                c.Tr.Rotate(c.SpinAxis, (55f + u * 90f) * dt, Space.World);
            }
        }

        private void ApplyGravityInversionToPlayers(Vector3 eyePos, float progress)
        {
            ClearPlayerTethers();
            float rSq = EffectRadius * EffectRadius;

            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p == null || !p.gameObject.activeInHierarchy) continue;

                // Conjurador não sofre dano nem é esmagado pela própria magia proibida
                CombatantIdentity cid = p.GetComponent<CombatantIdentity>();
                if (_owner != null && cid == _owner) continue;

                Vector3 delta = p.transform.position - _center;
                Vector2 flat = new Vector2(delta.x, delta.z);
                if (flat.sqrMagnitude > rSq) continue;

                // Filamento carmesim conectando a vítima flutuante ao Olho Abissal
                LineRenderer lr = CreateGravityTetherLine(transform, $"DoomVictimTether_{i}", width: 0.24f);
                lr.SetPosition(0, p.transform.position + Vector3.up * 1.1f);
                lr.SetPosition(1, eyePos);
                _playerTethers.Add(lr);

                if (_isOwnerAuthoritative)
                {
                    // Puxa suavemente para cima (inversão gravitacional!) + puxão leve em direção ao centro
                    Vector3 inward = flat.sqrMagnitude > 4f ? new Vector3(-delta.x, 0f, -delta.z).normalized * 2.2f : Vector3.zero;
                    float upVel = Mathf.Lerp(7.5f, 10.5f, progress);
                    p.RequestApplyExternalPull(Vector3.up * upVel + inward, isVentusKnockback: false);
                    p.RequestApplyControlDebuff(0.45f, 0.35f, 0.25f);
                }
            }
        }

        private void ExecuteJudgmentSlamOnPlayers()
        {
            if (!_isOwnerAuthoritative) return;

            // 1) Dano massivo autoritativo + quebra de escudos + dispel + reações de terreno em toda a área colossal (84m!)
            if (_executor != null)
            {
                _executor.ApplyAreaEffectAuthoritative(_center, EffectRadius, _profile, _owner, _profile != null ? _profile.BaseDamage : 68f, verticalHeight: 52f);
            }

            // 2) Esmaga todos os inimigos violentamente contra o solo + Silêncio + Cegueira + Stun breve!
            float rSq = EffectRadius * EffectRadius;
            for (int i = 0; i < NetworkMagePlayer.AllPlayers.Count; i++)
            {
                NetworkMagePlayer p = NetworkMagePlayer.AllPlayers[i];
                if (p == null || !p.gameObject.activeInHierarchy) continue;
                CombatantIdentity cid = p.GetComponent<CombatantIdentity>();
                if (_owner != null && cid == _owner) continue;

                Vector3 d = p.transform.position - _center;
                if (d.x * d.x + d.z * d.z > rSq) continue;

                p.RequestForceGroundFlight(52f);
                p.RequestApplySilence(2.8f);
                p.RequestApplyBlind(2.0f);
                p.RequestApplyStun(0.85f);
            }

            // 3) Destrói estruturas/escudos/projéteis inimigos no raio
            PentaVisualExtensions.DispelEnemySpellsInRadius(_center, EffectRadius, _owner, new Color(0.92f, 0.06f, 0.14f, 1f));
        }

        private void SlamLevitatedPropsAndClodsDown()
        {
            _releasedProps = true;
            for (int i = 0; i < _levitatedProps.Count; i++)
            {
                LevitatedPropRecord p = _levitatedProps[i];
                if (p == null) continue;
                if (p.Tether != null) Destroy(p.Tether.gameObject);
                if (p.Handle != null)
                {
                    Vector3 outDir = p.Tr != null ? (p.Tr.position - _center) : Random.onUnitSphere;
                    outDir.y = 0f;
                    outDir = outDir.sqrMagnitude > 0.01f ? outDir.normalized : Vector3.forward;
                    p.Handle.ReleaseWithFling(Vector3.down * 36f + outDir * Random.Range(4f, 10f), respawnDelay: 22f);
                }
            }
            _levitatedProps.Clear();

            for (int i = 0; i < _levitatedClods.Count; i++)
            {
                LevitatedClodRecord c = _levitatedClods[i];
                if (c == null || c.Tr == null) continue;
                c.Slammed = true;
                c.SlamVel = Vector3.down * Random.Range(42f, 64f);
            }
        }

        private void StepSlammedClods(float dt)
        {
            for (int i = _levitatedClods.Count - 1; i >= 0; i--)
            {
                LevitatedClodRecord c = _levitatedClods[i];
                if (c == null || c.Tr == null)
                {
                    _levitatedClods.RemoveAt(i);
                    continue;
                }
                if (!c.Slammed) continue;

                c.SlamVel += Vector3.down * (45f * dt);
                c.Tr.position += c.SlamVel * dt;
                c.Tr.Rotate(c.SpinAxis, 260f * dt, Space.World);

                if (c.Tr.position.y <= c.BasePos.y + 0.15f)
                {
                    Destroy(c.Go);
                    _levitatedClods.RemoveAt(i);
                }
            }
        }

        // ==================== 11 PILARES VERTICAIS DE CHAMAS NEGRAS & CARMESINS ====================

        private void SpawnBlackCrimsonFlamePillars()
        {
            SpellVfxLibrary lib = SpellVfxLibrary.Load();
            Mesh coreMesh = lib != null && lib.beamCoreMesh != null ? lib.beamCoreMesh : ProceduralSpellMeshCache.GetCrystalSpikeMesh();
            Mesh sheathMesh = lib != null && lib.beamOuterSheathMesh != null ? lib.beamOuterSheathMesh : coreMesh;
            Mesh ribbonsMesh = lib != null && lib.beamHelixRibbonsMesh != null ? lib.beamHelixRibbonsMesh : null;
            Material beamMat = BeamVisualBuilder.GetSharedBeamMaterial();

            System.Random rng = new System.Random(_castSeed ^ 9993);

            // 1 pilar Titã no centro + 5 no anel 1 (24m) + 6 no anel 2 (48m) + 7 no anel 3 (72m) = 19 Pilares Colosso!
            List<(Vector3 pos, float width, float delay)> specs = new List<(Vector3, float, float)>(19)
            {
                (_center, 11.5f, 0.0f)
            };

            for (int i = 0; i < 5; i++)
            {
                float ang = (i / 5f) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.42);
                float r = 21.0f + (float)(rng.NextDouble() * 8.0);
                specs.Add((SnapGround(_center + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r)), 7.2f, 0.04f + i * 0.035f));
            }
            for (int i = 0; i < 6; i++)
            {
                float ang = (i / 6f) * Mathf.PI * 2f + 0.35f + (float)(rng.NextDouble() * 0.35);
                float r = 43.0f + (float)(rng.NextDouble() * 11.0);
                specs.Add((SnapGround(_center + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r)), 6.2f, 0.12f + i * 0.032f));
            }
            for (int i = 0; i < 7; i++)
            {
                float ang = (i / 7f) * Mathf.PI * 2f + 0.18f + (float)(rng.NextDouble() * 0.30);
                float r = 64.0f + (float)(rng.NextDouble() * 14.0);
                specs.Add((SnapGround(_center + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r)), 5.4f, 0.20f + i * 0.030f));
            }

            // Paleta de Chamas Negras & Carmesins Proibidas
            Color voidCore = new Color(0.06f, 0.01f, 0.09f, 1f);
            Color crimsonBody = new Color(2.8f, 0.08f, 0.16f, 1f);
            Color bloodRim = new Color(4.0f, 0.18f, 0.28f, 1f);

            for (int i = 0; i < specs.Count; i++)
            {
                var sp = specs[i];
                GameObject pRoot = new GameObject($"DoomBlackCrimsonPillar_{i}");
                pRoot.transform.position = sp.pos;
                float height = SkyRiftHeight + 24f;

                List<Renderer> rends = new List<Renderer>(3);

                // Núcleo Negro-Carmesim
                GameObject coreGo = CreatePillarMesh(pRoot.transform, "DoomPillarCore", coreMesh,
                    new Vector3(sp.width * 0.48f, height, sp.width * 0.48f), beamMat, out Renderer cr);
                ApplyDoomPillarMpb(cr, voidCore, crimsonBody, bloodRim, flowSpeed: 5.5f, mode: 0f, reveal: 0f);
                rends.Add(cr);

                // Manto Espiral de Fogo Carmesim-Negro
                GameObject sheathGo = CreatePillarMesh(pRoot.transform, "DoomPillarSheath", sheathMesh,
                    new Vector3(sp.width * 0.92f, height, sp.width * 0.92f), beamMat, out Renderer sr);
                ApplyDoomPillarMpb(sr, crimsonBody * 0.85f, voidCore, bloodRim * 1.1f, flowSpeed: 4.4f, mode: 1f, reveal: 0f);
                rends.Add(sr);

                // Fitas Helicoidais de Chama Negra
                Transform ribTr = null;
                if (ribbonsMesh != null)
                {
                    GameObject ribGo = CreatePillarMesh(pRoot.transform, "DoomPillarRibbons", ribbonsMesh,
                        new Vector3(sp.width * 1.15f, height, sp.width * 1.15f), beamMat, out Renderer rr);
                    ApplyDoomPillarMpb(rr, bloodRim, crimsonBody, bloodRim, flowSpeed: 6.2f, mode: 2f, reveal: 0f);
                    rends.Add(rr);
                    ribTr = ribGo.transform;
                }

                // Pluma de fumaça negra + chamas carmesins subindo da base do pilar
                SpawnPillarBaseFireAndSmoke(pRoot.transform, sp.width);

                _flamePillars.Add(new FlamePillarRecord
                {
                    Root = pRoot,
                    Core = coreGo.transform,
                    Sheath = sheathGo.transform,
                    Ribbons = ribTr,
                    Renderers = rends.ToArray(),
                    BaseCoreScale = coreGo.transform.localScale,
                    BaseSheathScale = sheathGo.transform.localScale,
                    BaseRibbonsScale = ribTr != null ? ribTr.localScale : Vector3.one,
                    SpawnDelay = sp.delay,
                    GroundPos = sp.pos
                });
            }
        }

        private void StepFlamePillars(float elapsed, float normalizedPhase, float dt)
        {
            for (int i = 0; i < _flamePillars.Count; i++)
            {
                FlamePillarRecord p = _flamePillars[i];
                if (p == null || p.Root == null) continue;

                float localT = elapsed - p.SpawnDelay;
                if (localT < 0f)
                {
                    p.Root.SetActive(false);
                    continue;
                }
                if (!p.Root.activeSelf) p.Root.SetActive(true);

                // Esculpe cratera voxel real + anel de impacto no instante em que o pilar explode do chão!
                if (!p.ImpactTriggered)
                {
                    p.ImpactTriggered = true;
                    float carveR = i == 0 ? 9.5f : (i <= 5 ? 5.5f : 4.4f);
                    ModularSpellExecutor.CarveVoxelsAuthoritative(p.GroundPos, carveR, 0.28f, _owner);
                    AnimeImpactFX.SpawnFlightMachRing(p.GroundPos + Vector3.up * 0.6f, Vector3.up, new Color(2.6f, 0.10f, 0.18f, 1f), i == 0 ? 18.0f : 9.5f);
                }

                // Abertura instantânea (0.18s) -> sustentação rugindo -> afinamento dramático nos últimos 0.65s
                float openEnv = Mathf.Clamp01(localT / 0.16f);
                float fadeOut = 1f - Mathf.SmoothStep(0.72f, 1.0f, normalizedPhase);
                float widthMul = Mathf.Max(0.02f, openEnv * fadeOut * (0.92f + 0.16f * Mathf.Sin(elapsed * 26f + i * 1.7f)));

                if (p.Core != null)
                {
                    p.Core.localScale = new Vector3(p.BaseCoreScale.x * widthMul, p.BaseCoreScale.y, p.BaseCoreScale.z * widthMul);
                    p.Core.Rotate(0f, 120f * dt, 0f, Space.Self);
                }
                if (p.Sheath != null)
                {
                    p.Sheath.localScale = new Vector3(p.BaseSheathScale.x * widthMul, p.BaseSheathScale.y, p.BaseSheathScale.z * widthMul);
                    p.Sheath.Rotate(0f, -180f * dt, 0f, Space.Self);
                }
                if (p.Ribbons != null)
                {
                    p.Ribbons.localScale = new Vector3(p.BaseRibbonsScale.x * widthMul, p.BaseRibbonsScale.y, p.BaseRibbonsScale.z * widthMul);
                    p.Ribbons.Rotate(0f, 240f * dt, 0f, Space.Self);
                }

                if (p.Renderers != null)
                {
                    for (int r = 0; r < p.Renderers.Length; r++)
                    {
                        Renderer rend = p.Renderers[r];
                        if (rend == null) continue;
                        rend.GetPropertyBlock(Mpb);
                        Mpb.SetVector(LifecycleParamsId, new Vector4(openEnv, fadeOut, 1f - fadeOut, 1f));
                        rend.SetPropertyBlock(Mpb);
                    }
                }
            }
        }

        // ==================== HELPERS VISUAIS (ZERO ALOCAÇÃO / ZERO BOLINHAS SÓLIDAS) ====================

        private static GameObject CreatePillarMesh(Transform parent, string name, Mesh mesh, Vector3 scale, Material mat, out Renderer rend)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = scale;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            rend = mr;
            return go;
        }

        private static void ApplyDoomPillarMpb(Renderer r, Color core, Color body, Color rim, float flowSpeed, float mode, float reveal)
        {
            if (r == null) return;
            MaterialPropertyBlock b = Mpb;
            b.Clear();
            b.SetColor(CoreColorId, core);
            b.SetColor(BodyColorId, body);
            b.SetColor(BeamRimColorId, rim);
            b.SetVector(FlowParamsId, new Vector4(flowSpeed, 2.2f, 4.4f, 2.8f));
            b.SetVector(BeamParamsId, new Vector4(2.1f, 0.92f, 0f, mode));
            b.SetVector(LifecycleParamsId, new Vector4(reveal, 1f, 0f, 1f));
            r.SetPropertyBlock(b);
        }

        private void SpawnRisingGravityVortexParticles()
        {
            GameObject go = new GameObject("DoomGravityRisingEmbers");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.up * 0.5f;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(18f, 38f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.95f, 3.1f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.95f, 0.08f, 0.16f, 0.95f),
                new Color(0.06f, 0.01f, 0.08f, 0.92f));
            main.gravityModifier = -0.85f; // Sobe direto para o Olho Abissal!
            main.maxParticles = 340;
            var em = ps.emission;
            em.rateOverTime = 165f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = EffectRadius * 0.88f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var psr = go.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            go.SetActive(true);
            ps.Play(true);
            _risingAshVortex = ps;
        }

        private static void SpawnPillarBaseFireAndSmoke(Transform parent, float width)
        {
            // Fumaça negra densa
            GameObject smokeGo = new GameObject("DoomPillarBlackSmoke");
            smokeGo.SetActive(false);
            smokeGo.transform.SetParent(parent, false);
            smokeGo.transform.localPosition = Vector3.up * 0.6f;
            ParticleSystem ps = smokeGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 18f);
            main.startSize = new ParticleSystem.MinMaxCurve(width * 0.65f, width * 1.35f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.04f, 0.01f, 0.05f, 0.92f),
                new Color(0.18f, 0.02f, 0.06f, 0.85f));
            main.gravityModifier = -0.35f;
            main.maxParticles = 45;
            var em = ps.emission;
            em.rateOverTime = 24f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 14f;
            sh.radius = width * 0.55f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var psr = smokeGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                psr.sharedMaterial = SpellElementFlyweight.GetSharedSmokeMaterial();
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;
            }
            smokeGo.SetActive(true);
            ps.Play(true);

            // Chamas carmesins vibrantes
            GameObject fireGo = new GameObject("DoomPillarCrimsonFire");
            fireGo.SetActive(false);
            fireGo.transform.SetParent(parent, false);
            fireGo.transform.localPosition = Vector3.up * 0.5f;
            ParticleSystem fps = fireGo.AddComponent<ParticleSystem>();
            var fmain = fps.main;
            fmain.playOnAwake = false;
            fmain.loop = true;
            fmain.simulationSpace = ParticleSystemSimulationSpace.World;
            fmain.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            fmain.startSpeed = new ParticleSystem.MinMaxCurve(10f, 24f);
            fmain.startSize = new ParticleSystem.MinMaxCurve(width * 0.55f, width * 1.15f);
            fmain.startColor = new ParticleSystem.MinMaxGradient(
                new Color(1.0f, 0.08f, 0.14f, 0.90f),
                new Color(0.85f, 0.02f, 0.10f, 0.72f));
            fmain.gravityModifier = -0.5f;
            fmain.maxParticles = 45;
            var fem = fps.emission;
            fem.rateOverTime = 26f;
            var fsh = fps.shape;
            fsh.shapeType = ParticleSystemShapeType.Cone;
            fsh.angle = 12f;
            fsh.radius = width * 0.45f;
            fsh.rotation = new Vector3(-90f, 0f, 0f);
            var fpsr = fireGo.GetComponent<ParticleSystemRenderer>();
            if (fpsr != null)
            {
                fpsr.sharedMaterial = SpellElementFlyweight.GetSharedFireMaterial();
                fpsr.shadowCastingMode = ShadowCastingMode.Off;
                fpsr.receiveShadows = false;
            }
            fireGo.SetActive(true);
            fps.Play(true);
        }

        private static LineRenderer CreateGravityTetherLine(Transform parent, string name, float width)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.startWidth = width;
            lr.endWidth = width * 2.4f;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.startColor = new Color(1.0f, 0.10f, 0.18f, 0.85f);
            lr.endColor = new Color(0.28f, 0.02f, 0.08f, 0.25f);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        private void ClearPlayerTethers()
        {
            for (int i = 0; i < _playerTethers.Count; i++)
                if (_playerTethers[i] != null) Destroy(_playerTethers[i].gameObject);
            _playerTethers.Clear();
        }

        private static Vector3 SnapGround(Vector3 p)
        {
            if (VoxelWorldManager.Instance != null && VoxelWorldManager.Instance.IsWorldReady)
            {
                float h = VoxelWorldManager.Instance.GetSurfaceHeight(p.x, p.z);
                if (h > 0.05f) return new Vector3(p.x, h, p.z);
            }
            if (Physics.Raycast(new Vector3(p.x, p.y + 45f, p.z), Vector3.down, out RaycastHit hit, 120f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point;
            return p;
        }
    }
}
