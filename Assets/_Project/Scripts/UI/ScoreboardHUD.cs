using System.Collections.Generic;
using System.Text;
using MagicWorld.Magic.UI;
using MagicWorld.Menu;
using MagicWorld.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace MagicWorld.UI
{
    /// <summary>
    /// HUD completa do loop de partida Deathmatch PvP:
    /// 1. Barra de Placar no topo da tela (Meta + Jogadores/Bots ordenados por Abates em tempo real).
    /// 2. Contador regressivo de Respawn (20s) enquanto o jogador local estiver derrotado.
    /// 3. Tela de Fim de Partida destacando o Vencedor, placar final e botões "Jogar Novamente" / "Voltar ao Menu".
    /// </summary>
    public sealed class ScoreboardHUD : MonoBehaviour
    {
        public static ScoreboardHUD Instance { get; private set; }

        private GameObject _topScoreBar;
        private TMP_Text _topScoreText;
        private GameObject _respawnBanner;
        private TMP_Text _respawnCountdownText;

        private GameObject _victoryPanel;
        private TMP_Text _victoryWinnerText;
        private TMP_Text _victoryStandingsText;
        private Button _playAgainBtn;
        private TMP_Text _playAgainBtnLabel;

        // Hitmarker sincronizado (confirmação de dano pelo Host) + Som seco de acerto + Mira Reativa + Badge Mach
        private TMP_Text _hitmarkerText;
        private RectTransform _hitmarkerXRoot;
        private Image[] _hitmarkerXArms;
        private float _hitmarkerTimer;
        private float _hitmarkerMaxTime = 0.24f;
        private AudioSource _uiAudioSource;
        private static AudioClip _hitTickClip;
        private static AudioClip _killTickClip;

        private RectTransform _crosshairRoot;
        private Image[] _crosshairArms;
        private float _crosshairScale = 1f;
        private Color _crosshairColor = new Color(1f, 1f, 1f, 0.88f);
        private TMP_Text _flightMachLabel;

        private int _lastDisplayedRespawnSecs = -1;

        private bool _wasEnded;

        public string TopScoreText => _topScoreText != null ? _topScoreText.text : string.Empty;
        public string RespawnText => _respawnCountdownText != null ? _respawnCountdownText.text : string.Empty;
        public bool IsRespawnVisible => _respawnBanner != null && _respawnBanner.activeSelf;
        public bool IsVictoryVisible => _victoryPanel != null && _victoryPanel.activeSelf;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            BuildUI();
            NetworkMatchManager.OnScoreboardChanged += RefreshScoreboard;
        }

        private void OnDestroy()
        {
            NetworkMatchManager.OnScoreboardChanged -= RefreshScoreboard;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            UpdateScoreboardTabVisibility();
            UpdateRespawnOverlay();
            UpdateVictoryState();
            UpdateHitmarker();
            UpdateReactiveCrosshair();
            UpdateFlightMachBadge();
        }

        private void UpdateScoreboardTabVisibility()
        {
            if (_topScoreBar == null) return;
            bool grimoireOpen = GrimoirePageController.Instance != null && GrimoirePageController.Instance.IsOpen;
            // TAB agora alterna o elemento base do LMB; Placar fica em [P] ou [`] para não piscar ao trocar de elemento!
            bool scoreKeyHeld = !grimoireOpen && Keyboard.current != null &&
                                (Keyboard.current.pKey.isPressed || Keyboard.current.backquoteKey.isPressed);
            bool show = scoreKeyHeld && !IsVictoryVisible;
            if (_topScoreBar.activeSelf != show)
            {
                _topScoreBar.SetActive(show);
                if (show) RefreshScoreboard();
            }
        }

        public void TriggerHitmarker(bool wasKill, float damageAmount)
        {
            _hitmarkerMaxTime = wasKill ? 0.38f : 0.22f;
            _hitmarkerTimer = _hitmarkerMaxTime;

            Color hmCol = wasKill ? new Color(1f, 0.22f, 0.26f, 1f) : new Color(1f, 0.94f, 0.55f, 1f);
            if (_hitmarkerText != null)
            {
                _hitmarkerText.text = wasKill ? $"ABATE! -{Mathf.RoundToInt(damageAmount)}" : $"-{Mathf.RoundToInt(damageAmount)}";
                _hitmarkerText.color = hmCol;
                _hitmarkerText.gameObject.SetActive(true);
            }

            if (_hitmarkerXRoot != null)
            {
                _hitmarkerXRoot.gameObject.SetActive(true);
                _hitmarkerXRoot.localScale = Vector3.one * (wasKill ? 1.45f : 1.25f);
                if (_hitmarkerXArms != null)
                {
                    for (int i = 0; i < _hitmarkerXArms.Length; i++)
                        if (_hitmarkerXArms[i] != null) _hitmarkerXArms[i].color = hmCol;
                }
            }

            PlayHitmarkerTick(wasKill);
        }

        private void PlayHitmarkerTick(bool wasKill)
        {
            if (_uiAudioSource == null)
            {
                _uiAudioSource = gameObject.AddComponent<AudioSource>();
                _uiAudioSource.spatialBlend = 0f;
                _uiAudioSource.playOnAwake = false;
            }
            AudioClip clip = GetHitmarkerTickClip(wasKill);
            if (clip != null)
                _uiAudioSource.PlayOneShot(clip, wasKill ? 0.95f : 0.78f);
        }

        private static AudioClip GetHitmarkerTickClip(bool wasKill)
        {
            if (wasKill && _killTickClip != null) return _killTickClip;
            if (!wasKill && _hitTickClip != null) return _hitTickClip;

            const int sr = 44100;
            float dur = wasKill ? 0.11f : 0.065f;
            int len = Mathf.RoundToInt(sr * dur);
            float[] samples = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = i / (float)sr;
                float env = Mathf.Exp(-t * (wasKill ? 32f : 58f));
                float f1 = wasKill ? 2400f : 1950f;
                float f2 = wasKill ? 3600f : 2900f;
                float click = Mathf.Sin(2f * Mathf.PI * f1 * t) * 0.55f + Mathf.Sin(2f * Mathf.PI * f2 * t) * 0.35f;
                if (t < 0.008f) click += (Random.value * 2f - 1f) * 0.45f;
                samples[i] = Mathf.Clamp(click * env, -1f, 1f);
            }
            AudioClip clip = AudioClip.Create(wasKill ? "HitmarkerKillTick" : "HitmarkerTick", len, 1, sr, false);
            clip.SetData(samples, 0);
            if (wasKill) _killTickClip = clip; else _hitTickClip = clip;
            return clip;
        }

        private void UpdateHitmarker()
        {
            if (_hitmarkerTimer <= 0f) return;
            _hitmarkerTimer -= Time.deltaTime;
            float norm = Mathf.Clamp01(_hitmarkerTimer / Mathf.Max(0.05f, _hitmarkerMaxTime));

            if (_hitmarkerXRoot != null)
            {
                _hitmarkerXRoot.localScale = Vector3.Lerp(Vector3.one * 0.92f, Vector3.one * 1.28f, norm);
                if (_hitmarkerXArms != null)
                {
                    for (int i = 0; i < _hitmarkerXArms.Length; i++)
                    {
                        if (_hitmarkerXArms[i] == null) continue;
                        Color c = _hitmarkerXArms[i].color;
                        c.a = norm;
                        _hitmarkerXArms[i].color = c;
                    }
                }
            }

            if (_hitmarkerTimer <= 0f)
            {
                if (_hitmarkerText != null) _hitmarkerText.gameObject.SetActive(false);
                if (_hitmarkerXRoot != null) _hitmarkerXRoot.gameObject.SetActive(false);
            }
        }

        private void UpdateReactiveCrosshair()
        {
            if (_crosshairRoot == null || _crosshairArms == null) return;
            Camera cam = Camera.main;
            NetworkMagePlayer local = NetworkMagePlayer.LocalPlayer;
            bool aimingEnemy = false;

            if (cam != null && local != null)
            {
                Ray ray = new Ray(cam.transform.position, cam.transform.forward);
                RaycastHit[] hits = Physics.RaycastAll(ray, 85f, ~0, QueryTriggerInteraction.Ignore);
                float best = 85f;
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i].collider;
                    if (col == null || col.transform.IsChildOf(local.transform)) continue;
                    if (hits[i].distance < best)
                    {
                        best = hits[i].distance;
                        var cid = col.GetComponentInParent<MagicWorld.Core.CombatantIdentity>();
                        var nc = col.GetComponentInParent<NetworkCombatant>();
                        aimingEnemy = (cid != null && !cid.transform.IsChildOf(local.transform)) &&
                                      (nc == null || !nc.IsDead);
                    }
                }
            }

            float targetScale = aimingEnemy ? 1.32f : 1.0f;
            Color targetColor = aimingEnemy ? new Color(1f, 0.24f, 0.24f, 0.98f) : new Color(1f, 1f, 1f, 0.85f);
            _crosshairScale = Mathf.Lerp(_crosshairScale, targetScale, Time.deltaTime * 16f);
            _crosshairColor = Color.Lerp(_crosshairColor, targetColor, Time.deltaTime * 16f);
            _crosshairRoot.localScale = Vector3.one * _crosshairScale;
            for (int i = 0; i < _crosshairArms.Length; i++)
            {
                if (_crosshairArms[i] != null) _crosshairArms[i].color = _crosshairColor;
            }
        }

        private void UpdateFlightMachBadge()
        {
            if (_flightMachLabel == null) return;
            NetworkMagePlayer local = NetworkMagePlayer.LocalPlayer;
            if (local == null || !local.IsManualFlying || local.FlightMachTier <= 0)
            {
                if (_flightMachLabel.gameObject.activeSelf) _flightMachLabel.gameObject.SetActive(false);
                return;
            }

            if (!_flightMachLabel.gameObject.activeSelf) _flightMachLabel.gameObject.SetActive(true);
            if (local.FlightMachTier == 1)
            {
                _flightMachLabel.text = ">> MACH 1 <<";
                _flightMachLabel.color = new Color(0.35f, 0.92f, 1f, 0.95f);
            }
            else
            {
                _flightMachLabel.text = ">>> MACH 2 <<<";
                _flightMachLabel.color = new Color(1f, 0.65f, 0.18f, 1f);
            }
        }

        private void BuildUI()
        {
            GameObject canvasGo = new GameObject("ScoreboardHUDCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 75;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // 1. BARRA DE PLACAR (EXIBIDA APENAS AO SEGURAR TAB)
            _topScoreBar = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "TopScoreboardBar",
                new Vector2(0.20f, 0.875f), new Vector2(0.80f, 0.965f),
                new Color(0.043f, 0.063f, 0.125f, 0.92f), MenuUIHelpers.GoldAccent, cornerOrnaments: true);
            Image topImg = _topScoreBar.GetComponent<Image>();
            if (topImg != null) topImg.raycastTarget = false;

            _topScoreText = MenuUIHelpers.CreateLabel(_topScoreBar.transform, "META: 5 ABATES  |  Aguardando jogadores...",
                21f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, 54f);
            RectTransform topTxtRt = _topScoreText.GetComponent<RectTransform>();
            topTxtRt.anchorMin = Vector2.zero;
            topTxtRt.anchorMax = Vector2.one;
            topTxtRt.offsetMin = new Vector2(18f, 6f);
            topTxtRt.offsetMax = new Vector2(-18f, -6f);
            _topScoreBar.SetActive(false);

            // 2. OVERLAY DE RESPAWN (20s)
            _respawnBanner = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "RespawnCountdownBanner",
                new Vector2(0.27f, 0.44f), new Vector2(0.73f, 0.57f),
                new Color(0.18f, 0.04f, 0.06f, 0.92f), new Color(1f, 0.35f, 0.38f), cornerOrnaments: true);
            Image respImg = _respawnBanner.GetComponent<Image>();
            if (respImg != null) respImg.raycastTarget = false;

            _respawnCountdownText = MenuUIHelpers.CreateLabel(_respawnBanner.transform,
                "Você foi derrotado — Respawn em 20s...", 28f, new Color(1f, 0.88f, 0.82f),
                TextAlignmentOptions.Center, FontStyles.Bold, 80f);
            RectTransform rRt = _respawnCountdownText.GetComponent<RectTransform>();
            rRt.anchorMin = Vector2.zero;
            rRt.anchorMax = Vector2.one;
            rRt.offsetMin = new Vector2(18f, 10f);
            rRt.offsetMax = new Vector2(-18f, -10f);
            _respawnBanner.SetActive(false);

            // 3. TELA DE FIM DE PARTIDA / VITÓRIA
            _victoryPanel = MenuUIHelpers.CreateBorderedPanel(canvas.transform, "MatchVictoryPanel",
                new Vector2(0.24f, 0.18f), new Vector2(0.76f, 0.82f),
                new Color(0.043f, 0.063f, 0.125f, 0.95f), MenuUIHelpers.GoldAccent, cornerOrnaments: true);
            MenuUIHelpers.AddVBox(_victoryPanel, spacing: 14f, padding: 28);

            MenuUIHelpers.CreateLabel(_victoryPanel.transform, "FIM DE PARTIDA", 38f, MenuUIHelpers.GoldAccent,
                TextAlignmentOptions.Center, FontStyles.Bold, 48f);
            MenuUIHelpers.CreateArcaneDivider(_victoryPanel.transform, MenuUIHelpers.GoldAccent, 12f);

            _victoryWinnerText = MenuUIHelpers.CreateLabel(_victoryPanel.transform, "VENCEDOR: ---", 28f,
                MenuUIHelpers.CyanBorder, TextAlignmentOptions.Center, FontStyles.Bold, 42f);

            _victoryStandingsText = MenuUIHelpers.CreateLabel(_victoryPanel.transform, "", 21f, Color.white,
                TextAlignmentOptions.Top, FontStyles.Normal, 240f);
            _victoryStandingsText.GetComponent<LayoutElement>().flexibleHeight = 1f;
            _victoryStandingsText.lineSpacing = 12f;

            MenuUIHelpers.CreateArcaneDivider(_victoryPanel.transform, MenuUIHelpers.CyanBorder, 10f);

            GameObject btnRow = MenuUIHelpers.CreateRow(_victoryPanel.transform, 54f, 16f);
            _playAgainBtn = MenuUIHelpers.CreateButton(btnRow.transform, "▶  Jogar Novamente", MenuUIHelpers.BtnPrimary,
                OnPlayAgainClicked, 54f, 20f, out _playAgainBtnLabel, out _, MenuUIHelpers.GoldAccent);
            MenuUIHelpers.CreateButton(btnRow.transform, "Voltar ao Menu", MenuUIHelpers.BtnDanger,
                NetworkMatchManager.ReturnToStartMenu, 54f, 20f, out _, out _, new Color(1f, 0.45f, 0.45f));

            _victoryPanel.SetActive(false);

            // 4. HITMARKER CENTRAL ("X" na mira + texto de dano)
            GameObject hmXGo = new GameObject("HitmarkerXRoot", typeof(RectTransform));
            hmXGo.transform.SetParent(canvas.transform, false);
            _hitmarkerXRoot = hmXGo.GetComponent<RectTransform>();
            _hitmarkerXRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _hitmarkerXRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _hitmarkerXRoot.sizeDelta = new Vector2(36f, 36f);
            _hitmarkerXArms = new Image[4];
            float[] xAngles = { 45f, 135f, 225f, 315f };
            for (int i = 0; i < 4; i++)
            {
                GameObject arm = new GameObject($"XArm_{i}", typeof(RectTransform), typeof(Image));
                arm.transform.SetParent(_hitmarkerXRoot, false);
                RectTransform art = arm.GetComponent<RectTransform>();
                art.sizeDelta = new Vector2(11f, 2.8f);
                float rad = xAngles[i] * Mathf.Deg2Rad;
                art.anchoredPosition = new Vector2(Mathf.Cos(rad) * 10f, Mathf.Sin(rad) * 10f);
                art.localRotation = Quaternion.Euler(0f, 0f, xAngles[i]);
                Image img = arm.GetComponent<Image>();
                img.color = new Color(1f, 0.94f, 0.55f, 1f);
                img.raycastTarget = false;
                _hitmarkerXArms[i] = img;
            }
            _hitmarkerXRoot.gameObject.SetActive(false);

            _hitmarkerText = MenuUIHelpers.CreateLabel(canvas.transform, "", 20f, new Color(1f, 0.92f, 0.45f),
                TextAlignmentOptions.Center, FontStyles.Bold, 34f);
            RectTransform hmRt = _hitmarkerText.GetComponent<RectTransform>();
            hmRt.anchorMin = new Vector2(0.42f, 0.525f);
            hmRt.anchorMax = new Vector2(0.58f, 0.575f);
            hmRt.offsetMin = Vector2.zero;
            hmRt.offsetMax = Vector2.zero;
            _hitmarkerText.raycastTarget = false;
            _hitmarkerText.gameObject.SetActive(false);

            // 5. MIRA REATIVA CENTRAL (branco -> vermelho + expansão ao mirar em inimigo)
            GameObject chGo = new GameObject("ReactiveCrosshairRoot", typeof(RectTransform));
            chGo.transform.SetParent(canvas.transform, false);
            _crosshairRoot = chGo.GetComponent<RectTransform>();
            _crosshairRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _crosshairRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _crosshairRoot.sizeDelta = new Vector2(28f, 28f);
            _crosshairArms = new Image[4];
            Vector2[] chOffsets = { new Vector2(0f, 8f), new Vector2(0f, -8f), new Vector2(8f, 0f), new Vector2(-8f, 0f) };
            Vector2[] chSizes = { new Vector2(2.2f, 7f), new Vector2(2.2f, 7f), new Vector2(7f, 2.2f), new Vector2(7f, 2.2f) };
            for (int i = 0; i < 4; i++)
            {
                GameObject arm = new GameObject($"CrossArm_{i}", typeof(RectTransform), typeof(Image));
                arm.transform.SetParent(_crosshairRoot, false);
                RectTransform art = arm.GetComponent<RectTransform>();
                art.anchoredPosition = chOffsets[i];
                art.sizeDelta = chSizes[i];
                Image img = arm.GetComponent<Image>();
                img.color = _crosshairColor;
                img.raycastTarget = false;
                _crosshairArms[i] = img;
            }

            // 6. INDICADOR MACH 1 / MACH 2 (abaixo da mira durante voo acelerado)
            _flightMachLabel = MenuUIHelpers.CreateLabel(canvas.transform, "", 16f, new Color(0.35f, 0.92f, 1f),
                TextAlignmentOptions.Center, FontStyles.Bold, 26f);
            RectTransform machRt = _flightMachLabel.GetComponent<RectTransform>();
            machRt.anchorMin = new Vector2(0.42f, 0.435f);
            machRt.anchorMax = new Vector2(0.58f, 0.470f);
            machRt.offsetMin = Vector2.zero;
            machRt.offsetMax = Vector2.zero;
            _flightMachLabel.raycastTarget = false;
            _flightMachLabel.gameObject.SetActive(false);

            RefreshScoreboard();
        }

        public void RefreshScoreboard()
        {
            if (_topScoreText == null) return;
            NetworkMatchManager mm = NetworkMatchManager.Instance;
            if (mm == null || mm.Object == null || !mm.Object.IsValid)
            {
                _topScoreText.text = "META: 5 ABATES  |  Arena pronta";
                return;
            }

            List<ScoreboardEntry> entries = mm.GetSortedScores();
            StringBuilder sb = new StringBuilder();
            sb.Append($"<color=#E6B85C>META: {mm.MaxKills}</color>");

            if (entries.Count == 0)
            {
                sb.Append("  |  Aguardando combatentes...");
            }
            else
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    ScoreboardEntry e = entries[i];
                    string col = i == 0 && e.Kills > 0 ? "#42F59B" : "#E8F1FF";
                    sb.Append($"  <color=#567090>|</color>  <color={col}><b>{e.DisplayName}: {e.Kills}</b></color>");
                }
            }

            _topScoreText.text = sb.ToString();

            if (_victoryPanel != null && _victoryPanel.activeSelf)
            {
                PopulateVictoryScreen(mm, entries);
            }
        }

        private void UpdateRespawnOverlay()
        {
            if (_respawnBanner == null) return;
            bool matchEnded = NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.IsMatchEnded;
            NetworkMagePlayer local = NetworkMagePlayer.LocalPlayer;
            NetworkCombatant combatant = local != null ? local.GetComponent<NetworkCombatant>() : null;

            bool showRespawn = !matchEnded && combatant != null && combatant.IsDead;
            if (_respawnBanner.activeSelf != showRespawn)
                _respawnBanner.SetActive(showRespawn);

            if (showRespawn && _respawnCountdownText != null)
            {
                int secs = Mathf.Max(1, Mathf.CeilToInt(combatant.RemainingRespawnSeconds));
                if (secs != _lastDisplayedRespawnSecs)
                {
                    _lastDisplayedRespawnSecs = secs;
                    _respawnCountdownText.text = $"Você foi derrotado — Respawn em {secs}s...";
                }
            }
            else if (!showRespawn)
            {
                _lastDisplayedRespawnSecs = -1;
            }
        }

        private void UpdateVictoryState()
        {
            if (_victoryPanel == null) return;
            NetworkMatchManager mm = NetworkMatchManager.Instance;
            bool ended = mm != null && mm.Object != null && mm.Object.IsValid && (bool)mm.IsMatchEnded;

            if (ended && !_wasEnded)
            {
                _wasEnded = true;
                _victoryPanel.SetActive(true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                PopulateVictoryScreen(mm, mm.GetSortedScores());
            }
            else if (!ended && _wasEnded)
            {
                _wasEnded = false;
                _victoryPanel.SetActive(false);
            }
        }

        private void PopulateVictoryScreen(NetworkMatchManager mm, List<ScoreboardEntry> entries)
        {
            _victoryWinnerText.text = $"★ VENCEDOR: {mm.WinnerName} ({mm.WinnerKills} Abates) ★";

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < entries.Count; i++)
            {
                ScoreboardEntry e = entries[i];
                string medal = i == 0 ? "<color=#E6B85C>#1</color>" : $"#{i + 1}";
                sb.AppendLine($"{medal}  <b>{e.DisplayName}</b>  —  {e.Kills} Abates  /  {e.Deaths} Mortes");
            }
            _victoryStandingsText.text = sb.ToString().TrimEnd();

            bool isHost = mm.HasStateAuthority;
            if (_playAgainBtn != null) _playAgainBtn.interactable = isHost;
            if (_playAgainBtnLabel != null)
                _playAgainBtnLabel.text = isHost ? "▶  Jogar Novamente" : "Aguardando Host...";
        }

        private void OnPlayAgainClicked()
        {
            if (NetworkMatchManager.Instance != null && NetworkMatchManager.Instance.HasStateAuthority)
            {
                NetworkMatchManager.Instance.RestartMatchOnHost();
            }
        }
    }
}
