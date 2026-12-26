using System.Collections.Generic;
using Fusion;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Magic.Audio;
using MagicWorld.Magic.Core;
using MagicWorld.Magic.UI;
using MagicWorld.Magic.Visuals;
using MagicWorld.Menu;
using MagicWorld.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace MagicWorld.Magic.Execution
{
    /// <summary>
    /// Tabela Oficial de Contrapostos Elementais do CARCER (2 Ciclos Perfeitos):
    /// - Natureza: Aqua -> Ignis -> Ventus -> Terra -> Aqua
    /// - Cósmicos: Lux -> Umbra -> Gravis -> Lux
    /// </summary>
    public static class QuadraElementCounter
    {
        public static MagicElement GetCounterElement(MagicElement prisonElem)
        {
            switch (prisonElem)
            {
                // Ciclo 1 — Natureza
                case MagicElement.Ignis:  return MagicElement.Aqua;
                case MagicElement.Aqua:   return MagicElement.Terra;
                case MagicElement.Terra:  return MagicElement.Ventus;
                case MagicElement.Ventus: return MagicElement.Ignis;

                // Ciclo 2 — Cósmicos
                case MagicElement.Umbra:  return MagicElement.Lux;
                case MagicElement.Lux:    return MagicElement.Gravis;
                case MagicElement.Gravis: return MagicElement.Umbra;

                default:                  return MagicElement.Lux;
            }
        }

        public static List<MagicElement> ExtractUniqueElements(SpellBlueprint bp, MagicElement fallback)
        {
            List<MagicElement> list = new List<MagicElement>(3);
            if (bp != null && bp.circles != null)
            {
                for (int i = 0; i < bp.circles.Count; i++)
                {
                    MagicElement e = bp.circles[i].element;
                    if (e != MagicElement.None && !list.Contains(e))
                        list.Add(e);
                }
            }
            if (list.Count == 0 && fallback != MagicElement.None)
                list.Add(fallback);
            return list;
        }

        public static List<MagicElement> GetCounterElements(List<MagicElement> prisonElements)
        {
            List<MagicElement> counters = new List<MagicElement>(3);
            for (int i = 0; i < prisonElements.Count; i++)
            {
                MagicElement c = GetCounterElement(prisonElements[i]);
                if (!counters.Contains(c))
                    counters.Add(c);
            }
            return counters;
        }

        public static string FormatElementList(List<MagicElement> elems)
        {
            if (elems == null || elems.Count == 0) return "LUX";
            if (elems.Count == 1) return elems[0].ToString().ToUpperInvariant();
            string s = elems[0].ToString().ToUpperInvariant();
            for (int i = 1; i < elems.Count; i++)
                s += " / " + elems[i].ToString().ToUpperInvariant();
            return s;
        }
    }

    // ==================== 1. CARCER — PRISÃO 3D FECHADA COM TETO (10s MÁX, ZERO DEBUFFS, CONTRAPOSTO + SHATTER COMBO!) ====================
    public sealed class QuadraCarcerBehaviour : MonoBehaviour
    {
        public const float MaxCarcerDuration = 10.0f;
        public const float TelegraphDuration = 0.22f;
        public const float ShatterComboBonusMultiplier = 0.25f;

        public static readonly List<QuadraCarcerBehaviour> ActiveCarcers = new List<QuadraCarcerBehaviour>();

        private SpellBlueprint _blueprint;
        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private ModularSpellExecutor _executor;
        private QuadraVisualBuilder.QuadraPalette _pal;

        private List<MagicElement> _prisonElements;
        private List<MagicElement> _counterElements;
        private string _prisonLabel;
        private string _counterLabel;
        private int _remainingCounterHits;

        private float _radius = 3.15f;
        private float _height = 4.6f;
        private float _elapsed;
        private float _activeElapsed;
        private float _hitFlash;
        private float _nextCounterHitAt;
        private float _nextImmuneToastAt;
        private bool _isLocked;
        private bool _isBroken;

        private Transform _telegraphSeal;
        private GameObject _cageVisualGo;
        private Renderer _cageRenderer;
        private GameObject _colliderRoot;

        public CombatantIdentity Owner => _owner;
        public Vector3 Center => transform.position + Vector3.up * (_height * 0.45f);
        public float Radius => _radius;
        public float TimeRemaining => Mathf.Max(0f, MaxCarcerDuration - _activeElapsed);
        public bool IsActivePrison => _isLocked && !_isBroken;
        public string PrisonLabel => _prisonLabel;
        public string CounterLabel => _counterLabel;
        public Color AccentColor => _profile != null ? _profile.PrimaryColor : Color.cyan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveCarcers.Clear();
        }

        private void OnEnable()
        {
            if (!ActiveCarcers.Contains(this)) ActiveCarcers.Add(this);
            CarcerTrappedHudOverlay.EnsureInstance();
        }

        private void OnDisable()
        {
            ActiveCarcers.Remove(this);
        }

        public void Initialize(
            SpellBlueprint bp,
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            ModularSpellExecutor executor,
            Vector3 targetPos)
        {
            _blueprint = bp;
            _profile = profile;
            _owner = owner;
            _executor = executor;
            _pal = QuadraVisualBuilder.ResolvePalette(profile, circle.element);

            _prisonElements = QuadraElementCounter.ExtractUniqueElements(bp, circle.element);
            _counterElements = QuadraElementCounter.GetCounterElements(_prisonElements);
            _prisonLabel = profile != null && !string.IsNullOrEmpty(profile.DialectWord)
                ? profile.DialectWord.ToUpperInvariant()
                : circle.element.ToString().ToUpperInvariant();
            _counterLabel = QuadraElementCounter.FormatElementList(_counterElements);

            // 1º Círculo = 1 hit contraposto | 2º/3º Círculo = 2 hits contrapostos (ou 1 fusão contraposta!)
            int tier = bp != null ? Mathf.Clamp(bp.circles.Count, 1, 3) : 1;
            _remainingCounterHits = tier >= 2 ? 2 : 1;
            _radius = tier >= 3 ? 3.85f : (tier == 2 ? 3.45f : 3.05f);
            _height = tier >= 3 ? 5.6f : (tier == 2 ? 5.0f : 4.5f);

            // Snap suave no inimigo mais próximo da mira (funciona tanto no chão quanto NO AR!)
            Vector3 snapPos = TrySnapToNearbyEnemy(targetPos, 4.5f, owner);
            transform.position = snapPos;

            // Telegrafia rápida de 0.22s (selo mágico brilhante avisando onde a jaula vai fechar!)
            GameObject seal = LuminousAoECircleBuilder.CreateGroundMagicCircle(
                transform, "CarcerTelegraphSeal", _radius * 1.05f, AccentColor, out _, intensity: 2.8f);
            if (seal != null)
            {
                seal.transform.localPosition = Vector3.up * 0.08f;
                _telegraphSeal = seal.transform;
            }

            SpellAudioLibrary.PlayCast(_profile, transform.position);
        }

        private static Vector3 TrySnapToNearbyEnemy(Vector3 aimPos, float maxSnapDist, CombatantIdentity owner)
        {
            Collider[] hits = Physics.OverlapSphere(aimPos, maxSnapDist);
            float bestDistSq = maxSnapDist * maxSnapDist;
            CombatantIdentity best = null;
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity cid = hits[i].GetComponentInParent<CombatantIdentity>();
                if (cid == null || cid == owner) continue;
                float dSq = (cid.transform.position - aimPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = cid;
                }
            }
            return best != null ? best.transform.position - Vector3.up * 0.25f : aimPos;
        }

        private void LockPrisonShut()
        {
            _isLocked = true;
            _activeElapsed = 0f;

            // Malha 3D esculpida no Blender (8 costelas curvas + 3 anéis + chave de abóbada no teto!)
            _cageVisualGo = QuadraVisualBuilder.CreateCarcerCageMesh(transform, _pal, _radius, _height / 2.25f);
            _cageRenderer = _cageVisualGo.GetComponent<Renderer>();

            BuildEnclosedPrisonColliders();
            AnimeImpactFX.SpawnFlightMachRing(transform.position + Vector3.up * 0.4f, Vector3.up, _pal.GlowHdr, _radius * 1.55f);
            SpellAudioLibrary.PlayImpact(_profile, Center);
        }

        private void BuildEnclosedPrisonColliders()
        {
            _colliderRoot = new GameObject("CarcerEnclosureColliders");
            _colliderRoot.transform.SetParent(transform, false);

            // 6 paredes perimetrais reais
            const int sides = 6;
            float segWidth = _radius * 1.18f;
            for (int i = 0; i < sides; i++)
            {
                float ang = (i / (float)sides) * Mathf.PI * 2f;
                GameObject wall = new GameObject($"CarcerSideCol_{i}");
                wall.transform.SetParent(_colliderRoot.transform, false);
                wall.transform.localPosition = new Vector3(Mathf.Cos(ang) * _radius, _height * 0.5f, Mathf.Sin(ang) * _radius);
                wall.transform.localRotation = Quaternion.LookRotation(new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)), Vector3.up);
                BoxCollider bc = wall.AddComponent<BoxCollider>();
                bc.size = new Vector3(segWidth, _height, 0.35f);
            }

            // Teto real impedindo voo para cima!
            GameObject roof = new GameObject("CarcerRoofCol");
            roof.transform.SetParent(_colliderRoot.transform, false);
            roof.transform.localPosition = Vector3.up * _height;
            BoxCollider roofBc = roof.AddComponent<BoxCollider>();
            roofBc.size = new Vector3(_radius * 2.15f, 0.42f, _radius * 2.15f);

            // Chão real caso a jaula seja conjurada no meio do ar (segura o alvo no ar sem cair!)
            GameObject floor = new GameObject("CarcerFloorCol");
            floor.transform.SetParent(_colliderRoot.transform, false);
            floor.transform.localPosition = Vector3.down * 0.15f;
            BoxCollider floorBc = floor.AddComponent<BoxCollider>();
            floorBc.size = new Vector3(_radius * 2.15f, 0.38f, _radius * 2.15f);
        }

        private void Update()
        {
            if (_isBroken) return;

            float dt = Time.deltaTime;
            _elapsed += dt;

            if (!_isLocked)
            {
                if (_telegraphSeal != null)
                    _telegraphSeal.Rotate(0f, 240f * dt, 0f, Space.Self);
                if (_elapsed >= TelegraphDuration)
                    LockPrisonShut();
                return;
            }

            _activeElapsed += dt;
            float reveal = Mathf.Clamp01(_activeElapsed / 0.22f);
            if (_hitFlash > 0f) _hitFlash = Mathf.Max(0f, _hitFlash - dt * 3.8f);

            // Nos últimos 0.45s faz dissolve suave se ninguém quebrou nos 10 segundos!
            float diss = _activeElapsed > (MaxCarcerDuration - 0.45f)
                ? Mathf.Clamp01((_activeElapsed - (MaxCarcerDuration - 0.45f)) / 0.45f)
                : 0f;

            if (_cageRenderer != null)
                QuadraVisualBuilder.ApplyCarcerMpb(_cageRenderer, _pal, reveal, _hitFlash, diss);

            if (_telegraphSeal != null)
                _telegraphSeal.Rotate(0f, 36f * dt, 0f, Space.Self);

            if (_activeElapsed >= MaxCarcerDuration)
            {
                _isBroken = true;
                Destroy(gameObject);
            }
        }

        public bool ContainsPosition(Vector3 worldPos)
        {
            if (!IsActivePrison) return false;
            Vector3 rel = worldPos - transform.position;
            if (rel.y < -0.5f || rel.y > _height + 0.5f) return false;
            return (rel.x * rel.x + rel.z * rel.z) <= (_radius + 0.45f) * (_radius + 0.45f);
        }

        /// <summary>
        /// Ponto central de interação com o CARCER (chamado por LMB, Trias, Flux e Penta):
        /// - Se o CONJURADOR acertar a própria prisão (com inimigo dentro) -> SHATTER COMBO (+25% Dano Bônus)!
        /// - Se o ALVO/ALIADO acertar com o ELEMENTO CONTRAPOSTO -> QUEBRA O CARCER imediatamente!
        /// </summary>
        public bool HandleElementalHit(
            CombatantIdentity attacker,
            MagicElement hitElement,
            ResolvedElementProfile hitProfile,
            Vector3 hitPos,
            float incomingDamage,
            ModularSpellExecutor executor)
        {
            if (!IsActivePrison) return false;

            // 1) SHATTER COMBO! Conjurador acerta a própria prisão com magia ofensiva enquanto há inimigo preso!
            bool isCasterCombo = attacker != null && attacker == _owner &&
                                 ((hitProfile != null && (hitProfile.IsFusion || hitProfile.IsCataclysm)) || incomingDamage >= 18f);
            if (isCasterCombo)
            {
                List<CombatantIdentity> trappedEnemies = FindTrappedEnemies();
                if (trappedEnemies.Count > 0)
                {
                    TriggerShatterCombo(trappedEnemies, hitProfile ?? _profile, incomingDamage, executor);
                    return true;
                }
            }

            // 2) QUEBRA PELO ELEMENTO CONTRAPOSTO!
            int counterStrength = EvaluateCounterMatchStrength(hitElement, hitProfile);
            if (counterStrength > 0)
            {
                if (Time.time < _nextCounterHitAt && counterStrength < 2)
                    return true;
                _nextCounterHitAt = Time.time + 0.42f;

                _remainingCounterHits -= counterStrength;
                _hitFlash = 1.0f;
                AnimeImpactFX.SpawnFlightMachRing(hitPos, Vector3.up, Color.white * 2.5f, 1.8f);
                SpellAudioLibrary.PlayImpact(hitProfile ?? _profile, hitPos);

                if (_remainingCounterHits <= 0)
                {
                    BreakCarcerByCounter(hitElement);
                }
                else
                {
                    CombatEventBannerHUD.ShowStatusToast($"CARCER RACHADO! (+{_remainingCounterHits} golpe de {_counterLabel})", Color.cyan, 1.2f);
                }
                return true;
            }

            // 3) Elemento errado -> deflete sem quebrar!
            _hitFlash = 0.35f;
            if (Time.time >= _nextImmuneToastAt && attacker != null && NetworkMagePlayer.LocalPlayer != null &&
                attacker == NetworkMagePlayer.LocalPlayer.GetComponent<CombatantIdentity>())
            {
                _nextImmuneToastAt = Time.time + 1.05f;
                CombatEventBannerHUD.ShowStatusToast($"IMUNE! Quebre o CARCER com [{_counterLabel}]", new Color(1f, 0.72f, 0.30f), 1.35f);
            }
            return false;
        }

        private int EvaluateCounterMatchStrength(MagicElement hitElem, ResolvedElementProfile hitProf)
        {
            if (_counterElements == null || _counterElements.Count == 0) return 0;

            bool primaryMatches = hitElem != MagicElement.None && _counterElements.Contains(hitElem);
            bool profileMatches = hitProf != null && hitProf.BaseElement != MagicElement.None && _counterElements.Contains(hitProf.BaseElement);

            // Também verifica os elementos componentes de fusões duplas/triplas!
            int fusionMatchCount = 0;
            if (hitProf != null && hitProf.Fusion != ElementalFusion.None)
            {
                for (int i = 0; i < _counterElements.Count; i++)
                {
                    if (FusionContainsElement(hitProf.Fusion, _counterElements[i]))
                        fusionMatchCount++;
                }
            }

            if (fusionMatchCount >= 2) return 2; // Fusão contendo ambos os contrapostos quebra 2º/3º círculo em 1 hit!
            if ((primaryMatches || profileMatches || fusionMatchCount >= 1) && hitProf != null && (hitProf.IsFusion || hitProf.IsCataclysm))
                return 2; // Magia de 2º/3º círculo contendo contraposto quebra direto!
            if (primaryMatches || profileMatches || fusionMatchCount >= 1)
                return 1;
            return 0;
        }

        private static bool FusionContainsElement(ElementalFusion f, MagicElement e)
        {
            switch (f)
            {
                case ElementalFusion.Glacies: return e == MagicElement.Aqua || e == MagicElement.Ventus;
                case ElementalFusion.Nebula:  return e == MagicElement.Aqua || e == MagicElement.Ignis;
                case ElementalFusion.Lutum:   return e == MagicElement.Aqua || e == MagicElement.Terra;
                case ElementalFusion.Prisma:  return e == MagicElement.Aqua || e == MagicElement.Lux;
                case ElementalFusion.Venenum: return e == MagicElement.Aqua || e == MagicElement.Umbra;
                case ElementalFusion.Abyssus: return e == MagicElement.Aqua || e == MagicElement.Gravis;
                case ElementalFusion.Vulcan:  return e == MagicElement.Ignis || e == MagicElement.Terra;
                case ElementalFusion.Inferna: return e == MagicElement.Ignis || e == MagicElement.Ventus;
                case ElementalFusion.Solis:   return e == MagicElement.Ignis || e == MagicElement.Lux;
                case ElementalFusion.Cineris: return e == MagicElement.Ignis || e == MagicElement.Umbra;
                case ElementalFusion.Stella:  return e == MagicElement.Ignis || e == MagicElement.Gravis;
                case ElementalFusion.Arena:   return e == MagicElement.Terra || e == MagicElement.Ventus;
                case ElementalFusion.Crysta:  return e == MagicElement.Terra || e == MagicElement.Lux;
                case ElementalFusion.Obside:  return e == MagicElement.Terra || e == MagicElement.Umbra;
                case ElementalFusion.Seismos: return e == MagicElement.Terra || e == MagicElement.Gravis;
                case ElementalFusion.Fulgur:  return e == MagicElement.Ventus || e == MagicElement.Lux;
                case ElementalFusion.Vacuus:  return e == MagicElement.Ventus || e == MagicElement.Umbra;
                case ElementalFusion.Vortex:  return e == MagicElement.Ventus || e == MagicElement.Gravis;
                case ElementalFusion.Eclipsa: return e == MagicElement.Lux || e == MagicElement.Umbra;
                case ElementalFusion.Quasar:  return e == MagicElement.Lux || e == MagicElement.Gravis;
                case ElementalFusion.Nihil:   return e == MagicElement.Umbra || e == MagicElement.Gravis;
                default: return false;
            }
        }

        private List<CombatantIdentity> FindTrappedEnemies()
        {
            List<CombatantIdentity> list = new List<CombatantIdentity>();
            Collider[] hits = Physics.OverlapSphere(Center, _radius + 0.65f);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity cid = hits[i].GetComponentInParent<CombatantIdentity>();
                if (cid == null || cid == _owner || list.Contains(cid)) continue;
                list.Add(cid);
            }
            return list;
        }

        private void TriggerShatterCombo(List<CombatantIdentity> trappedEnemies, ResolvedElementProfile comboProf, float incomingDamage, ModularSpellExecutor executor)
        {
            _isBroken = true;
            float bonusDamage = Mathf.Max(18f, incomingDamage * ShatterComboBonusMultiplier);

            QuadraVisualBuilder.SpawnQuadraShatterShards(Center, _pal, count: 24, spreadRadius: _radius * 0.85f, burstSpeed: 19f, isShatterCombo: true);
            SpellAudioLibrary.PlayImpact(comboProf ?? _profile, Center);
            CombatEventBannerHUD.ShowStatusToast("SHATTER COMBO! +25% DANO", new Color(1.0f, 0.84f, 0.22f), 2.1f);

            // Aplica o dano bônus +25% em todos os inimigos presos dentro do CARCER (autoritativo no dono)!
            NetworkObject ownerNet = _owner != null ? _owner.GetComponent<NetworkObject>() : null;
            bool isAttackerAuthority = !NetworkAuthorityContext.IsOnline ||
                                       (ownerNet != null && ownerNet.IsValid && ownerNet.HasStateAuthority) ||
                                       (ownerNet == null && NetworkAuthorityContext.IsAuthoritative);
            if (isAttackerAuthority)
            {
                PlayerRef attackerRef = GetOwnerPlayerRef();
                for (int i = 0; i < trappedEnemies.Count; i++)
                {
                    CombatantIdentity target = trappedEnemies[i];
                    if (target == null) continue;
                    NetworkCombatant nc = target.GetComponent<NetworkCombatant>();
                    if (nc != null && nc.Object != null && nc.Object.IsValid && !nc.HasStateAuthority)
                    {
                        nc.RPC_TakeDamage(bonusDamage, attackerRef, target.transform.position + Vector3.up);
                    }
                    else
                    {
                        HealthComponent hp = target.GetComponent<HealthComponent>();
                        if (hp != null)
                            hp.TakeDamage(new DamageContext(_owner != null ? _owner.PlayerId : "ShatterCombo", _owner != null ? _owner.TeamId : TeamId.None, bonusDamage, target.transform.position + Vector3.up, "ShatterCombo"));
                    }
                }
            }

            Destroy(gameObject);
        }

        private void BreakCarcerByCounter(MagicElement breakerElem)
        {
            _isBroken = true;
            QuadraVisualBuilder.SpawnQuadraShatterShards(Center, _pal, count: 18, spreadRadius: _radius * 0.75f, burstSpeed: 14f, isShatterCombo: false);
            SpellAudioLibrary.PlayImpact(_profile, Center);
            CombatEventBannerHUD.ShowStatusToast($"CARCER QUEBRADO ({breakerElem.ToString().ToUpperInvariant()})!", new Color(0.40f, 0.96f, 0.78f), 1.6f);
            Destroy(gameObject);
        }

        private PlayerRef GetOwnerPlayerRef()
        {
            if (_owner == null) return PlayerRef.None;
            NetworkObject no = _owner.GetComponent<NetworkObject>();
            if (no == null || !no.IsValid) return PlayerRef.None;
            return no.StateAuthority != PlayerRef.None ? no.StateAuthority : no.InputAuthority;
        }

        /// <summary>
        /// Notifica qualquer CARCER atingido por impacto/feixe/projétil/LMB próximo a uma posição.
        /// </summary>
        public static bool NotifyHitNearPosition(
            Vector3 worldPos,
            float hitRadius,
            CombatantIdentity attacker,
            MagicElement hitElem,
            ResolvedElementProfile hitProf,
            float incomingDamage,
            ModularSpellExecutor executor)
        {
            bool anyTriggered = false;
            for (int i = ActiveCarcers.Count - 1; i >= 0; i--)
            {
                QuadraCarcerBehaviour c = ActiveCarcers[i];
                if (c == null || !c.IsActivePrison) continue;
                float dist = Vector3.Distance(worldPos, c.Center);
                if (dist <= c.Radius + hitRadius + 1.0f)
                {
                    if (c.HandleElementalHit(attacker, hitElem, hitProf, worldPos, incomingDamage, executor))
                        anyTriggered = true;
                }
            }
            return anyTriggered;
        }
    }

    // ==================== HUD AUTOMÁTICA PARA JOGADOR PRESO EM CARCER ====================
    public sealed class CarcerTrappedHudOverlay : MonoBehaviour
    {
        private static CarcerTrappedHudOverlay _instance;
        private GameObject _pillRoot;
        private Image _frameImg;
        private TMP_Text _labelText;
        private Image _timerFill;

        public static void EnsureInstance()
        {
            if (_instance != null) return;
            GameObject go = new GameObject("CarcerTrappedHudOverlay");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<CarcerTrappedHudOverlay>();
        }

        private void Awake()
        {
            BuildHud();
        }

        private void BuildHud()
        {
            GameObject canvasGo = new GameObject("CarcerHudCanvas", typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 66;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _pillRoot = new GameObject("CarcerTrappedPill", typeof(RectTransform), typeof(Image));
            _pillRoot.transform.SetParent(canvas.transform, false);
            RectTransform rt = _pillRoot.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.30f, 0.785f);
            rt.anchorMax = new Vector2(0.70f, 0.848f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image bg = _pillRoot.GetComponent<Image>();
            bg.sprite = ArcaneUiSpriteLibrary.PillBodySprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.06f, 0.08f, 0.16f, 0.90f);
            bg.raycastTarget = false;

            GameObject frameGo = new GameObject("Frame", typeof(RectTransform), typeof(Image));
            frameGo.transform.SetParent(_pillRoot.transform, false);
            RectTransform frt = frameGo.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            _frameImg = frameGo.GetComponent<Image>();
            _frameImg.sprite = ArcaneUiSpriteLibrary.PillFrameSprite;
            _frameImg.type = Image.Type.Sliced;
            _frameImg.color = MenuUIHelpers.GoldAccent;
            _frameImg.raycastTarget = false;

            _labelText = MenuUIHelpers.CreateLabel(_pillRoot.transform, "", 16f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, 32f);
            RectTransform lrt = _labelText.GetComponent<RectTransform>();
            lrt.anchorMin = new Vector2(0f, 0.24f);
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(14f, 0f);
            lrt.offsetMax = new Vector2(-14f, -3f);
            _labelText.enableAutoSizing = true;
            _labelText.fontSizeMin = 12f;
            _labelText.fontSizeMax = 16f;
            _labelText.raycastTarget = false;

            GameObject barBg = new GameObject("TimerBg", typeof(RectTransform), typeof(Image));
            barBg.transform.SetParent(_pillRoot.transform, false);
            RectTransform bbgRt = barBg.GetComponent<RectTransform>();
            bbgRt.anchorMin = new Vector2(0.04f, 0.08f);
            bbgRt.anchorMax = new Vector2(0.96f, 0.20f);
            bbgRt.offsetMin = Vector2.zero;
            bbgRt.offsetMax = Vector2.zero;
            Image bbgImg = barBg.GetComponent<Image>();
            bbgImg.color = new Color(0.14f, 0.18f, 0.28f, 0.85f);
            bbgImg.raycastTarget = false;

            GameObject barFill = new GameObject("TimerFill", typeof(RectTransform), typeof(Image));
            barFill.transform.SetParent(barBg.transform, false);
            RectTransform bfRt = barFill.GetComponent<RectTransform>();
            bfRt.anchorMin = Vector2.zero;
            bfRt.anchorMax = Vector2.one;
            bfRt.offsetMin = Vector2.zero;
            bfRt.offsetMax = Vector2.zero;
            _timerFill = barFill.GetComponent<Image>();
            _timerFill.type = Image.Type.Filled;
            _timerFill.fillMethod = Image.FillMethod.Horizontal;
            _timerFill.fillOrigin = 0;
            _timerFill.raycastTarget = false;

            _pillRoot.SetActive(false);
        }

        private void Update()
        {
            NetworkMagePlayer local = NetworkMagePlayer.LocalPlayer;
            if (local == null || QuadraCarcerBehaviour.ActiveCarcers.Count == 0)
            {
                if (_pillRoot != null && _pillRoot.activeSelf) _pillRoot.SetActive(false);
                return;
            }

            Vector3 playerPos = local.transform.position + Vector3.up * 0.9f;
            QuadraCarcerBehaviour trapping = null;
            for (int i = 0; i < QuadraCarcerBehaviour.ActiveCarcers.Count; i++)
            {
                QuadraCarcerBehaviour c = QuadraCarcerBehaviour.ActiveCarcers[i];
                if (c != null && c.IsActivePrison && c.ContainsPosition(playerPos))
                {
                    trapping = c;
                    break;
                }
            }

            if (trapping == null)
            {
                if (_pillRoot.activeSelf) _pillRoot.SetActive(false);
                return;
            }

            if (!_pillRoot.activeSelf) _pillRoot.SetActive(true);
            float rem = trapping.TimeRemaining;
            _labelText.text = $"PRESO EM CARCER ({trapping.PrisonLabel})  ·  <color=#FFD766>Quebre com [{trapping.CounterLabel}]</color>  ({rem:0.0}s)";
            _frameImg.color = trapping.AccentColor;
            _timerFill.color = trapping.AccentColor;
            _timerFill.fillAmount = Mathf.Clamp01(rem / QuadraCarcerBehaviour.MaxCarcerDuration);
        }
    }

    // ==================== 2. CATENA — CORRENTES / GRILHÃO ANTI-VOO (3.5s) ====================
    public sealed class QuadraCatenaBehaviour : MonoBehaviour
    {
        private const float TravelSpeed = 52f;
        private const float MaxRange = 42f;
        private const float TetherDuration = 3.5f;
        private const float LeashRadius = 2.8f;

        private static readonly int LineBaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LineColorId = Shader.PropertyToID("_Color");

        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private QuadraVisualBuilder.QuadraPalette _pal;
        private Vector3 _dir;
        private Vector3 _startPos;

        private bool _latched;
        private float _travelled;
        private float _tetherElapsed;
        private float _groundPulseTimer;
        private CombatantIdentity _target;
        private NetworkMagePlayer _targetMage;
        private Vector3 _anchorPos;

        private GameObject _spearHead;
        private Transform _shackleRing;
        private Transform _anchorStake;
        private LineRenderer[] _chains;

        public void Initialize(MagicCircleData circle, ResolvedElementProfile profile, CombatantIdentity owner, Vector3 origin, Vector3 dir)
        {
            _profile = profile;
            _owner = owner;
            _pal = QuadraVisualBuilder.ResolvePalette(profile, circle.element);
            _startPos = origin;
            _dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector3.forward;
            transform.position = origin;

            _spearHead = QuadraVisualBuilder.CreateCatenaShackleMesh(transform, _pal, 0.45f);
            _spearHead.transform.localRotation = Quaternion.LookRotation(_dir) * Quaternion.Euler(90f, 0f, 0f);

            // Corrente guia ligando o disparo em voo
            _chains = new LineRenderer[1];
            _chains[0] = CreateChainLine("CatenaFlightChain", 0.08f, _pal.GlowHdr);
            SpellAudioLibrary.PlayCast(_profile, origin);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (!_latched)
            {
                StepHomingFlight(dt);
                return;
            }

            _tetherElapsed += dt;
            if (_tetherElapsed >= TetherDuration || _target == null)
            {
                QuadraVisualBuilder.SpawnQuadraShatterShards(
                    _target != null ? _target.transform.position + Vector3.up : _anchorPos,
                    _pal, count: 10, spreadRadius: 1.2f, burstSpeed: 10f, isShatterCombo: false);
                Destroy(gameObject);
                return;
            }

            Vector3 targetCenter = _target.transform.position + Vector3.up * 1.0f;
            if (_shackleRing != null)
            {
                _shackleRing.position = targetCenter;
                _shackleRing.Rotate(0f, 95f * dt, 0f, Space.Self);
            }

            // Aplica coleira elástica e mantém voo bloqueado enquanto ancorado!
            _groundPulseTimer -= dt;
            if (_groundPulseTimer <= 0f)
            {
                _groundPulseTimer = 0.45f;
                if (_targetMage != null)
                    _targetMage.RequestForceGroundFlight(18f);
            }

            Vector3 offset = targetCenter - (_anchorPos + Vector3.up * 1.0f);
            if (offset.magnitude > LeashRadius)
            {
                Vector3 pull = -offset.normalized * ((offset.magnitude - LeashRadius) * 14f + 6f);
                if (_targetMage != null)
                    _targetMage.RequestApplyExternalPull(pull * dt * 8f);
                PhysicsImpulseReceiver imp = _target.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null) imp.AddImpulse(pull * dt * 6f);
            }

            // Atualiza as 3 correntes rúnicas esticadas do colar até a âncora no chão!
            if (_chains != null)
            {
                for (int i = 0; i < _chains.Length; i++)
                {
                    if (_chains[i] == null) continue;
                    float ang = (i / (float)_chains.Length) * Mathf.PI * 2f + _tetherElapsed * 0.8f;
                    Vector3 collarPt = targetCenter + new Vector3(Mathf.Cos(ang) * 0.72f, 0f, Mathf.Sin(ang) * 0.72f);
                    Vector3 stakePt = _anchorPos + new Vector3(Mathf.Cos(ang) * 0.85f, 0.18f, Mathf.Sin(ang) * 0.85f);
                    UpdateSaggingChain(_chains[i], collarPt, stakePt);
                }
            }
        }

        private void StepHomingFlight(float dt)
        {
            // Homing suave para laçar alvos voando a Mach 2!
            CombatantIdentity nearest = FindNearestEnemyInCone(transform.position, _dir, 26f, 22f);
            if (nearest != null)
            {
                Vector3 toTarget = (nearest.transform.position + Vector3.up * 1.0f - transform.position).normalized;
                _dir = Vector3.Slerp(_dir, toTarget, Mathf.Clamp01(dt * 8.5f)).normalized;
            }

            float step = TravelSpeed * dt;
            transform.position += _dir * step;
            _travelled += step;

            if (_spearHead != null)
                _spearHead.transform.Rotate(0f, 0f, 480f * dt, Space.Self);
            if (_chains != null && _chains[0] != null)
                UpdateSaggingChain(_chains[0], _startPos, transform.position);

            // Checa acerto em inimigo
            Collider[] hits = Physics.OverlapSphere(transform.position, 1.85f);
            for (int i = 0; i < hits.Length; i++)
            {
                CombatantIdentity cid = hits[i].GetComponentInParent<CombatantIdentity>();
                if (cid != null && cid != _owner)
                {
                    LatchOntoTarget(cid);
                    return;
                }
            }

            if (_travelled >= MaxRange)
            {
                // Tenta laçar qualquer inimigo próximo ao ponto final antes de dissipar
                Collider[] endHits = Physics.OverlapSphere(transform.position, 3.6f);
                for (int i = 0; i < endHits.Length; i++)
                {
                    CombatantIdentity cid = endHits[i].GetComponentInParent<CombatantIdentity>();
                    if (cid != null && cid != _owner)
                    {
                        LatchOntoTarget(cid);
                        return;
                    }
                }
                Destroy(gameObject);
            }
        }

        private void LatchOntoTarget(CombatantIdentity target)
        {
            _latched = true;
            _target = target;
            _targetMage = target.GetComponent<NetworkMagePlayer>();
            _tetherElapsed = 0f;

            if (_spearHead != null) Destroy(_spearHead);
            if (_chains != null && _chains[0] != null) Destroy(_chains[0].gameObject);

            // Corta o voo do alvo e puxa para baixo!
            Vector3 targetPos = target.transform.position;
            if (Physics.Raycast(targetPos + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 28f, ~0, QueryTriggerInteraction.Ignore))
                _anchorPos = hit.point;
            else
                _anchorPos = targetPos - Vector3.up * 1.5f;

            if (_targetMage != null)
            {
                _targetMage.RequestForceGroundFlight(28f);
                _targetMage.RequestApplyControlDebuff(slowMoveMult: 0.55f, slowJumpMult: 0.25f, slowDuration: TetherDuration);
                _targetMage.RequestApplyExternalPull((_anchorPos - targetPos).normalized * 14f + Vector3.down * 8f);
            }

            // Colar rúnico 3D no alvo + selo de âncora no solo + 3 correntes brilhantes!
            _shackleRing = QuadraVisualBuilder.CreateCatenaShackleMesh(transform, _pal, 0.78f).transform;
            _shackleRing.position = targetPos + Vector3.up * 1.0f;

            GameObject seal = LuminousAoECircleBuilder.CreateGroundMagicCircle(
                transform, "CatenaAnchorSeal", 1.85f, _profile != null ? _profile.PrimaryColor : Color.cyan, out _, intensity: 2.5f);
            if (seal != null)
            {
                seal.transform.position = _anchorPos + Vector3.up * 0.08f;
                _anchorStake = seal.transform;
            }

            _chains = new LineRenderer[3];
            for (int i = 0; i < 3; i++)
                _chains[i] = CreateChainLine($"CatenaAnchorChain_{i}", 0.075f, _pal.GlowHdr);

            AnimeImpactFX.SpawnFlightMachRing(targetPos + Vector3.up, Vector3.up, _pal.GlowHdr, 2.4f);
            SpellAudioLibrary.PlayImpact(_profile, targetPos);
            CombatEventBannerHUD.ShowStatusToast("CATENA! ALVO ANCORADO!", _profile != null ? _profile.PrimaryColor : Color.cyan, 1.35f);
        }

        private LineRenderer CreateChainLine(string name, float width, Color hdrCol)
        {
            GameObject g = new GameObject(name);
            g.transform.SetParent(transform, false);
            LineRenderer lr = g.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.sharedMaterial = SpellElementFlyweight.GetSharedParticlesMaterial(additive: true);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.startWidth = width;
            lr.endWidth = width * 0.85f;
            lr.startColor = Color.white;
            lr.endColor = _profile != null ? _profile.PrimaryColor : Color.cyan;
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor(LineBaseColorId, hdrCol);
            mpb.SetColor(LineColorId, hdrCol);
            lr.SetPropertyBlock(mpb);
            return lr;
        }

        private static void UpdateSaggingChain(LineRenderer lr, Vector3 a, Vector3 b)
        {
            const int segs = 9;
            lr.positionCount = segs;
            for (int i = 0; i < segs; i++)
            {
                float t = i / (float)(segs - 1);
                Vector3 p = Vector3.Lerp(a, b, t);
                p.y -= Mathf.Sin(t * Mathf.PI) * 0.35f;
                lr.SetPosition(i, p);
            }
        }

        private CombatantIdentity FindNearestEnemyInCone(Vector3 origin, Vector3 forward, float range, float maxAngleDeg)
        {
            float cosLim = Mathf.Cos(maxAngleDeg * Mathf.Deg2Rad);
            Collider[] cols = Physics.OverlapSphere(origin + forward * (range * 0.5f), range * 0.6f);
            CombatantIdentity best = null;
            float bestScore = float.MaxValue;
            for (int i = 0; i < cols.Length; i++)
            {
                CombatantIdentity cid = cols[i].GetComponentInParent<CombatantIdentity>();
                if (cid == null || cid == _owner) continue;
                Vector3 delta = (cid.transform.position + Vector3.up) - origin;
                float dist = delta.magnitude;
                if (dist > range || dist < 0.2f) continue;
                if (Vector3.Dot(delta / dist, forward) < cosLim) continue;
                if (dist < bestScore)
                {
                    bestScore = dist;
                    best = cid;
                }
            }
            return best;
        }
    }

    // ==================== 3. VALLUM — MURALHA CURVA 3D / ESCUDO DEFENSIVO (SUBSTITUI ORBIS!) ====================
    public sealed class QuadraVallumBehaviour : MonoBehaviour
    {
        public const int MaxActiveWallsPerPlayer = 4;
        private static readonly Dictionary<string, Queue<QuadraVallumBehaviour>> WallsByOwner = new Dictionary<string, Queue<QuadraVallumBehaviour>>();

        private ResolvedElementProfile _profile;
        private CombatantIdentity _owner;
        private QuadraVisualBuilder.QuadraPalette _pal;
        private Renderer _wallRenderer;
        private float _hp;
        private float _maxHp;
        private float _duration;
        private float _elapsed;
        private float _hitFlash;
        private bool _isBroken;
        private readonly Collider[] _interceptBuf = new Collider[24];

        public CombatantIdentity Owner => _owner;
        public bool IsBroken => _isBroken;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            WallsByOwner.Clear();
        }

        public void Initialize(
            SpellBlueprint bp,
            MagicCircleData circle,
            ResolvedElementProfile profile,
            CombatantIdentity owner,
            Vector3 spawnPos,
            Vector3 forward)
        {
            _profile = profile;
            _owner = owner;
            _pal = QuadraVisualBuilder.ResolvePalette(profile, circle.element);

            int tier = bp != null ? Mathf.Clamp(bp.circles.Count, 1, 3) : 1;
            bool isFortress = _pal.Solidness > 0.85f;
            float baseHp = tier >= 3 ? 280f : (tier == 2 ? 180f : 115f);
            _maxHp = isFortress ? baseHp * 1.6f : baseHp;
            _hp = _maxHp;
            _duration = isFortress ? 40.0f : 10.0f;

            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 0.001f) flatFwd = Vector3.forward;
            transform.position = spawnPos;
            transform.rotation = Quaternion.LookRotation(flatFwd.normalized, Vector3.up);

            float scaleMult = tier >= 3 ? 1.25f : (tier == 2 ? 1.10f : 1.0f);
            GameObject wallGo = QuadraVisualBuilder.CreateVallumWallMesh(transform, _pal, scaleMult);
            _wallRenderer = wallGo.GetComponent<Renderer>();

            // 3 BoxColliders angulados acompanhando a curva da muralha para bloqueio físico real!
            BuildCurvedWallColliders(scaleMult);
            RegisterWallFifo();

            AnimeImpactFX.SpawnFlightMachRing(spawnPos + Vector3.up * 0.35f, Vector3.up, _pal.GlowHdr, 3.8f * scaleMult);
            SpellAudioLibrary.PlayCast(_profile, spawnPos);
        }

        private void BuildCurvedWallColliders(float scale)
        {
            float[] angles = { -22f, 0f, 22f };
            Vector3[] offsets =
            {
                new Vector3(-2.35f * scale, 2.2f * scale, -0.55f * scale),
                new Vector3(0f, 2.3f * scale, 0f),
                new Vector3(2.35f * scale, 2.2f * scale, -0.55f * scale)
            };

            for (int i = 0; i < 3; i++)
            {
                GameObject colGo = new GameObject($"VallumCol_{i}");
                colGo.transform.SetParent(transform, false);
                colGo.transform.localPosition = offsets[i];
                colGo.transform.localRotation = Quaternion.Euler(0f, angles[i], 0f);
                BoxCollider bc = colGo.AddComponent<BoxCollider>();
                bc.size = new Vector3(2.65f * scale, 4.55f * scale, 0.72f * scale);
            }
        }

        private void RegisterWallFifo()
        {
            string key = _owner != null && !string.IsNullOrEmpty(_owner.PlayerId) ? _owner.PlayerId : "World";
            if (!WallsByOwner.TryGetValue(key, out Queue<QuadraVallumBehaviour> q))
            {
                q = new Queue<QuadraVallumBehaviour>();
                WallsByOwner[key] = q;
            }
            while (q.Count > 0 && (q.Peek() == null || q.Peek()._isBroken)) q.Dequeue();
            q.Enqueue(this);
            while (q.Count > MaxActiveWallsPerPlayer)
            {
                QuadraVallumBehaviour oldest = q.Dequeue();
                if (oldest != null && oldest != this && !oldest._isBroken)
                    oldest.ShatterWall();
            }
        }

        private void Update()
        {
            if (_isBroken) return;
            float dt = Time.deltaTime;
            _elapsed += dt;

            float reveal = Mathf.Clamp01(_elapsed / 0.24f);
            if (_hitFlash > 0f) _hitFlash = Mathf.Max(0f, _hitFlash - dt * 3.8f);
            float diss = _elapsed > (_duration - 0.50f)
                ? Mathf.Clamp01((_elapsed - (_duration - 0.50f)) / 0.50f)
                : 0f;

            if (_wallRenderer != null)
                QuadraVisualBuilder.ApplyVallumMpb(_wallRenderer, _pal, reveal, _hitFlash, diss);

            // Interceptação ativa de projéteis inimigos (papel defensivo do antigo Orbis!)
            InterceptEnemyProjectiles();

            if (_elapsed >= _duration)
            {
                _isBroken = true;
                Destroy(gameObject);
            }
        }

        private void InterceptEnemyProjectiles()
        {
            Vector3 center = transform.position + Vector3.up * 2.2f;
            int count = Physics.OverlapSphereNonAlloc(center, 3.9f, _interceptBuf, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider col = _interceptBuf[i];
                if (col == null) continue;
                IClashableProjectile proj = col.GetComponentInParent<IClashableProjectile>();
                if (proj == null || !proj.IsClashActive || proj.OwnerIdentity == _owner) continue;

                Vector3 hitPt = col.transform.position;
                proj.ShatterFromClash(hitPt);
                AbsorbHit(26f, hitPt);
            }
        }

        public void AbsorbHit(float damage, Vector3 hitPos)
        {
            if (_isBroken) return;
            _hp -= Mathf.Max(8f, damage);
            _hitFlash = 1.0f;
            AnimeImpactFX.SpawnFlightMachRing(hitPos, transform.forward, _pal.GlowHdr * 1.4f, _pal.IsReflectiveWall ? 2.4f : 1.7f);
            SpellAudioLibrary.PlayImpact(_profile, hitPos);

            if (_hp <= 0f)
                ShatterWall();
        }

        public void ShatterWall()
        {
            if (_isBroken) return;
            _isBroken = true;
            QuadraVisualBuilder.SpawnQuadraShatterShards(
                transform.position + Vector3.up * 2.0f, _pal, count: 20, spreadRadius: 2.8f, burstSpeed: 13f, isShatterCombo: false);
            SpellAudioLibrary.PlayImpact(_profile, transform.position + Vector3.up * 2.0f);
            Destroy(gameObject);
        }
    }
}
