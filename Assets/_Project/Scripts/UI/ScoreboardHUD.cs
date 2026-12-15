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

        // Hitmarker sincronizado (confirmação de dano pelo Host)
        private TMP_Text _hitmarkerText;
        private float _hitmarkerTimer;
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
        }

        private void UpdateScoreboardTabVisibility()
        {
            if (_topScoreBar == null) return;
            bool grimoireOpen = GrimoirePageController.Instance != null && GrimoirePageController.Instance.IsOpen;
            bool tabHeld = !grimoireOpen && Keyboard.current != null && Keyboard.current.tabKey.isPressed;
            bool show = tabHeld && !IsVictoryVisible;
            if (_topScoreBar.activeSelf != show)
            {
                _topScoreBar.SetActive(show);
                if (show) RefreshScoreboard();
            }
        }

        public void TriggerHitmarker(bool wasKill, float damageAmount)
        {
            if (_hitmarkerText == null) return;
            _hitmarkerTimer = wasKill ? 0.45f : 0.24f;
            _hitmarkerText.text = wasKill ? $"✕ ABATE! (-{Mathf.RoundToInt(damageAmount)})" : $"✕ -{Mathf.RoundToInt(damageAmount)}";
            _hitmarkerText.color = wasKill ? new Color(1f, 0.25f, 0.28f, 1f) : new Color(1f, 0.92f, 0.45f, 1f);
            _hitmarkerText.gameObject.SetActive(true);
        }

        private void UpdateHitmarker()
        {
            if (_hitmarkerText == null || !_hitmarkerText.gameObject.activeSelf) return;
            _hitmarkerTimer -= Time.deltaTime;
            if (_hitmarkerTimer <= 0f)
            {
                _hitmarkerText.gameObject.SetActive(false);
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

            // 4. HITMARKER CENTRAL (confirmação visual de acerto pelo Host)
            _hitmarkerText = MenuUIHelpers.CreateLabel(canvas.transform, "", 24f, new Color(1f, 0.92f, 0.45f),
                TextAlignmentOptions.Center, FontStyles.Bold, 40f);
            RectTransform hmRt = _hitmarkerText.GetComponent<RectTransform>();
            hmRt.anchorMin = new Vector2(0.42f, 0.515f);
            hmRt.anchorMax = new Vector2(0.58f, 0.575f);
            hmRt.offsetMin = Vector2.zero;
            hmRt.offsetMax = Vector2.zero;
            _hitmarkerText.raycastTarget = false;
            _hitmarkerText.gameObject.SetActive(false);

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
