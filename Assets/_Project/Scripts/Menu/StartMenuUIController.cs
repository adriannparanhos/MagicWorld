using System.Collections.Generic;
using MagicWorld.Audio;
using MagicWorld.Core;
using MagicWorld.Lobby;
using MagicWorld.Networking;
using MagicWorld.Profile;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace MagicWorld.Menu
{
    /// <summary>
    /// Controlador completo da StartMenuScene com identidade visual Fantasia Anime / Grimório:
    /// Tela de Start compacta, Criador de Mago com 4 abas no topo (Identidade, Rosto & Cabelo, Chapéu, Cajado),
    /// Criar Sala, Sala de Espera 3x3 (regra 1x1/2x2/3x3), Buscar Sala (ID + senha) e Configurações.
    /// </summary>
    public sealed class StartMenuUIController : MonoBehaviour
    {
        [SerializeField] private MenuCameraRig cameraRig;
        [SerializeField] private MenuDioramaController diorama;

        private ILobbyService _lobbyService;
        private FusionLobbyService _fusionLobby;
        private MageProfileData _savedProfile;
        private MageProfileData _editingProfile;

        private GameObject _startPanel;
        private GameObject _creatorPanel;
        private GameObject _createRoomPanel;
        private GameObject _lobbyRoomPanel;
        private GameObject _searchRoomPanel;
        private GameObject _settingsPanel;
        private GameObject _passwordModal;

        // Creator Tabs
        private readonly List<GameObject> _creatorTabPages = new List<GameObject>();
        private readonly List<Image> _creatorTabBtnBgs = new List<Image>();
        private int _activeCreatorTab;

        // Creator Controls
        private TMP_InputField _mageNameInput;
        private Image _maleBtnBg;
        private Image _femaleBtnBg;
        private readonly List<Image> _skinSelectionBorders = new List<Image>();
        private readonly List<Image> _eyeSelectionBorders = new List<Image>();
        private readonly List<Image> _hairStyleBtns = new List<Image>();
        private readonly List<TMP_Text> _hairStyleLabels = new List<TMP_Text>();
        private readonly List<Image> _hairColorSelectionBorders = new List<Image>();
        private Image _noHatBtnBg;
        private readonly List<Image> _hatBtns = new List<Image>();
        private readonly List<Image> _staffBtns = new List<Image>();

        // Create Room UI
        private TMP_InputField _createPlayerNameInput;
        private TMP_InputField _createRoomNameInput;
        private TMP_InputField _createMaxKillsInput;
        private TMP_InputField _createRoomPassInput;

        // Lobby Room UI
        private TMP_Text _lobbyHeaderText;
        private TMP_Text _lobbyIdText;
        private TMP_Text _lobbyStatusText;
        private Button _startMatchBtn;
        private Transform _teamARow;
        private Transform _teamBRow;

        // Search Room UI
        private TMP_InputField _joinPlayerNameInput;
        private TMP_InputField _searchIdInput;
        private TMP_Text _searchFeedbackText;
        private Transform _roomListContainer;

        // Password Modal UI
        private TMP_Text _passModalTitle;
        private TMP_InputField _passModalInput;
        private TMP_Text _passModalError;
        private string _pendingJoinRoomId;

        // Settings UI
        private TMP_Text _volLabel;
        private TMP_Text _sensLabel;
        private TMP_Text _fullscreenBtnText;

        public ILobbyService LobbyService => _lobbyService;
        public int ActiveCreatorTab => _activeCreatorTab;

        private void Awake()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            ConfigureCanvasScaler();
            GameSettingsService.ApplyAll();
            if (ArenaMusicManager.Instance == null)
                new GameObject("ArenaMusicManager").AddComponent<ArenaMusicManager>();
            _fusionLobby = FusionLobbyService.GetOrCreate();
            _lobbyService = _fusionLobby;
            _savedProfile = MageProfileRepository.Load();
            _editingProfile = _savedProfile.Clone();

            _fusionLobby.OnLobbyUpdated += HandleFusionLobbyUpdated;
            _fusionLobby.OnSessionListChanged += HandleFusionSessionListChanged;
            _fusionLobby.OnLobbyError += HandleFusionLobbyError;

            if (cameraRig == null) cameraRig = FindAnyObjectByType<MenuCameraRig>();
            if (diorama == null) diorama = FindAnyObjectByType<MenuDioramaController>();
        }

        private void OnDestroy()
        {
            if (_fusionLobby != null)
            {
                _fusionLobby.OnLobbyUpdated -= HandleFusionLobbyUpdated;
                _fusionLobby.OnSessionListChanged -= HandleFusionSessionListChanged;
                _fusionLobby.OnLobbyError -= HandleFusionLobbyError;
            }
        }

        private void HandleFusionLobbyUpdated()
        {
            if (_lobbyRoomPanel != null && _lobbyRoomPanel.activeSelf)
                RefreshLobbyRoomUI();
        }

        private void HandleFusionSessionListChanged()
        {
            if (_searchRoomPanel != null && _searchRoomPanel.activeSelf)
                RefreshRoomListUI();
        }

        private void HandleFusionLobbyError(string err)
        {
            if (_searchFeedbackText != null && _searchRoomPanel != null && _searchRoomPanel.activeSelf)
                _searchFeedbackText.text = err;
            if (_lobbyStatusText != null && _lobbyRoomPanel != null && _lobbyRoomPanel.activeSelf)
                _lobbyStatusText.text = err;
        }

        private void ConfigureCanvasScaler()
        {
            CanvasScaler scaler = GetComponentInParent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
            }
        }

        private void Start()
        {
            if (diorama != null)
            {
                diorama.RefreshMagePreview(_savedProfile);
                if (cameraRig != null) cameraRig.SetMageTurnTable(diorama.MageTurnTable);
            }

            BuildAllPanels();
            ShowPanel(_startPanel, MenuCameraMode.Start);
        }

        private void BuildAllPanels()
        {
            Transform root = transform;
            BuildStartPanel(root);
            BuildCreatorPanel(root);
            BuildCreateRoomPanel(root);
            BuildLobbyRoomPanel(root);
            BuildSearchRoomPanel(root);
            BuildSettingsPanel(root);
            BuildPasswordModal(root);
        }

        // ==================== 1. TELA DE START (COMPACTA) ====================
        private void BuildStartPanel(Transform root)
        {
            _startPanel = MenuUIHelpers.CreateBorderedPanel(root, "StartPanel",
                new Vector2(0.045f, 0.5f), new Vector2(0.345f, 0.5f),
                MenuUIHelpers.PanelBg, MenuUIHelpers.GoldAccent, cornerOrnaments: true);

            RectTransform rt = _startPanel.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = Vector2.zero;

            MenuUIHelpers.AddVBox(_startPanel, spacing: 14f, padding: 30);
            ContentSizeFitter csf = _startPanel.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            MenuUIHelpers.CreateLabel(_startPanel.transform, "MAGIC WORLD", 42f, MenuUIHelpers.GoldAccent,
                TextAlignmentOptions.Center, FontStyles.Bold, 54f);
            MenuUIHelpers.CreateArcaneDivider(_startPanel.transform, MenuUIHelpers.GoldAccent, 18f);
            MenuUIHelpers.CreateLabel(_startPanel.transform, "ARENA DE MAGIA VOXEL 3v3", 18f, MenuUIHelpers.CyanBorder,
                TextAlignmentOptions.Center, FontStyles.Bold, 28f);

            MenuUIHelpers.CreateButton(_startPanel.transform, "✦  Criar Mago", MenuUIHelpers.BtnNormal, OpenMageCreator, 54f, 21f, out _, out _, MenuUIHelpers.GoldAccent);
            MenuUIHelpers.CreateButton(_startPanel.transform, "✦  Criar Sala", MenuUIHelpers.BtnPrimary, () => ShowPanel(_createRoomPanel, MenuCameraMode.Start), 54f, 21f, out _, out _, MenuUIHelpers.CyanBorder);
            MenuUIHelpers.CreateButton(_startPanel.transform, "✦  Buscar Sala", MenuUIHelpers.BtnNormal, OpenSearchRooms, 54f, 21f, out _, out _, MenuUIHelpers.CyanBorder);
            MenuUIHelpers.CreateButton(_startPanel.transform, "⚙  Configurações", MenuUIHelpers.BtnNormal, OpenSettings, 50f, 19f, out _, out _, MenuUIHelpers.CyanBorder);
            MenuUIHelpers.CreateButton(_startPanel.transform, "✕  Sair", MenuUIHelpers.BtnDanger, QuitGame, 50f, 19f, out _, out _, new Color(1f, 0.45f, 0.45f));
        }

        // ==================== 2. CRIADOR DE MAGO (4 ABAS + RODAPÉ FIXO) ====================
        private void BuildCreatorPanel(Transform root)
        {
            // Ocupa ~36.5% na esquerda, deixando ~61% livres à direita para o Mago 3D
            _creatorPanel = MenuUIHelpers.CreateBorderedPanel(root, "CreatorPanel",
                new Vector2(0.025f, 0.04f), new Vector2(0.39f, 0.96f),
                MenuUIHelpers.PanelBg, MenuUIHelpers.GoldAccent, cornerOrnaments: true);

            VerticalLayoutGroup mainVlg = MenuUIHelpers.AddVBox(_creatorPanel, spacing: 12f, padding: 22);
            mainVlg.childControlHeight = true;

            // Cabeçalho
            MenuUIHelpers.CreateLabel(_creatorPanel.transform, "CRIADOR DE MAGO", 32f, MenuUIHelpers.GoldAccent,
                TextAlignmentOptions.Center, FontStyles.Bold, 42f);
            MenuUIHelpers.CreateArcaneDivider(_creatorPanel.transform, MenuUIHelpers.GoldAccent, 16f);
            MenuUIHelpers.CreateLabel(_creatorPanel.transform, "Arraste na área à direita para girar o mago", 16f, MenuUIHelpers.CyanBorder,
                TextAlignmentOptions.Center, FontStyles.Italic, 24f);

            // Barra horizontal de 4 abas grandes no topo
            GameObject tabBar = MenuUIHelpers.CreateRow(_creatorPanel.transform, 46f, 6f);
            string[] tabTitles = { "Identidade", "Rosto & Cabelo", "Chapéu", "Cajado" };
            _creatorTabBtnBgs.Clear();
            _creatorTabPages.Clear();

            for (int i = 0; i < tabTitles.Length; i++)
            {
                int tabIdx = i;
                MenuUIHelpers.CreateButton(tabBar.transform, tabTitles[i], MenuUIHelpers.TabInactive,
                    () => SelectCreatorTab(tabIdx), 46f, 16f, out _, out Image tabBg, MenuUIHelpers.GoldAccent);
                _creatorTabBtnBgs.Add(tabBg);
            }

            // Container flexível do conteúdo da aba ativa
            GameObject contentHost = new GameObject("TabContentHost", typeof(RectTransform));
            contentHost.transform.SetParent(_creatorPanel.transform, false);
            LayoutElement hostLe = contentHost.AddComponent<LayoutElement>();
            hostLe.flexibleHeight = 1f;
            hostLe.minHeight = 260f;

            // Página 0: Identidade
            GameObject pIdentity = CreateCreatorTabPage(contentHost.transform, "Tab_Identidade");
            BuildIdentityTab(pIdentity.transform);
            _creatorTabPages.Add(pIdentity);

            // Página 1: Rosto & Cabelo
            GameObject pFaceHair = CreateCreatorTabPage(contentHost.transform, "Tab_RostoCabelo");
            BuildFaceAndHairTab(pFaceHair.transform);
            _creatorTabPages.Add(pFaceHair);

            // Página 2: Chapéu
            GameObject pHat = CreateCreatorTabPage(contentHost.transform, "Tab_Chapeu");
            BuildHatTab(pHat.transform);
            _creatorTabPages.Add(pHat);

            // Página 3: Cajado
            GameObject pStaff = CreateCreatorTabPage(contentHost.transform, "Tab_Cajado");
            BuildStaffTab(pStaff.transform);
            _creatorTabPages.Add(pStaff);

            // Rodapé fixo
            MenuUIHelpers.CreateArcaneDivider(_creatorPanel.transform, MenuUIHelpers.CyanBorder, 14f);
            GameObject actionRow = MenuUIHelpers.CreateRow(_creatorPanel.transform, 52f, 12f);
            MenuUIHelpers.CreateButton(actionRow.transform, "✦  Salvar Mago", MenuUIHelpers.BtnPrimary, SaveMageAndReturn, 52f, 20f, out _, out _, MenuUIHelpers.GoldAccent);
            MenuUIHelpers.CreateButton(actionRow.transform, "Voltar", MenuUIHelpers.BtnDanger, CancelMageAndReturn, 52f, 20f, out _, out _, new Color(1f, 0.45f, 0.45f));

            SelectCreatorTab(0);
        }

        private static GameObject CreateCreatorTabPage(Transform parent, string name)
        {
            GameObject page = new GameObject(name, typeof(RectTransform));
            page.transform.SetParent(parent, false);
            MenuUIHelpers.Stretch(page, 0f, 0f);
            MenuUIHelpers.AddVBox(page, spacing: 12f, padding: 6);
            return page;
        }

        private void BuildIdentityTab(Transform parent)
        {
            MenuUIHelpers.CreateLabel(parent, "Nome do Mago:", 20f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 30f);
            _mageNameInput = MenuUIHelpers.CreateInputField(parent, "Digite o nome do seu mago...", 48f, 20f);
            _mageNameInput.onValueChanged.AddListener(v => _editingProfile.mageName = v);

            MenuUIHelpers.CreateLabel(parent, "Gênero:", 20f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 30f);
            GameObject genderRow = MenuUIHelpers.CreateRow(parent, 48f, 12f);
            MenuUIHelpers.CreateButton(genderRow.transform, "Homem", MenuUIHelpers.BtnNormal, () =>
            {
                _editingProfile.gender = MageGender.Male;
                RefreshCreatorUI();
            }, 48f, 20f, out _, out _maleBtnBg, MenuUIHelpers.CyanBorder);
            MenuUIHelpers.CreateButton(genderRow.transform, "Mulher", MenuUIHelpers.BtnNormal, () =>
            {
                _editingProfile.gender = MageGender.Female;
                RefreshCreatorUI();
            }, 48f, 20f, out _, out _femaleBtnBg, MenuUIHelpers.CyanBorder);

            MenuUIHelpers.CreateLabel(parent, "Cor da Pele:", 20f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 30f);
            GameObject skinRow = MenuUIHelpers.CreateRow(parent, 46f, 8f);
            _skinSelectionBorders.Clear();
            for (int i = 0; i < MageProfileData.SkinPalette.Length; i++)
            {
                int idx = i;
                MenuUIHelpers.CreateSwatchButton(skinRow.transform, MageProfileData.SkinPalette[i], () =>
                {
                    _editingProfile.skinColorIndex = idx;
                    RefreshCreatorUI();
                }, 46f, out Image selBorder);
                _skinSelectionBorders.Add(selBorder);
            }
        }

        private void BuildFaceAndHairTab(Transform parent)
        {
            // Cor dos Olhos
            MenuUIHelpers.CreateLabel(parent, "Cor dos Olhos:", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 28f);
            GameObject eyeRow = MenuUIHelpers.CreateRow(parent, 40f, 7f);
            _eyeSelectionBorders.Clear();
            for (int i = 0; i < MageProfileData.EyePalette.Length; i++)
            {
                int idx = i;
                MenuUIHelpers.CreateSwatchButton(eyeRow.transform, MageProfileData.EyePalette[i], () =>
                {
                    _editingProfile.eyeColorIndex = idx;
                    RefreshCreatorUI();
                }, 40f, out Image selBorder);
                _eyeSelectionBorders.Add(selBorder);
            }

            // 5 Estilos de Cabelo (atualizados dinamicamente pelo gênero)
            MenuUIHelpers.CreateLabel(parent, "Estilo de Cabelo (5 estilos):", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 28f);
            GameObject hairRow1 = MenuUIHelpers.CreateRow(parent, 44f, 8f);
            GameObject hairRow2 = MenuUIHelpers.CreateRow(parent, 44f, 8f);
            GameObject hairRow3 = MenuUIHelpers.CreateRow(parent, 44f, 8f);

            _hairStyleBtns.Clear();
            _hairStyleLabels.Clear();
            string[] initialNames = _editingProfile.GetHairNamesForGender();
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                Transform row = i < 2 ? hairRow1.transform : (i < 4 ? hairRow2.transform : hairRow3.transform);
                MenuUIHelpers.CreateButton(row, initialNames[i], MenuUIHelpers.BtnNormal, () =>
                {
                    _editingProfile.hairStyleIndex = idx;
                    RefreshCreatorUI();
                }, 44f, 17f, out TMP_Text lbl, out Image bg, MenuUIHelpers.CyanBorder);
                _hairStyleBtns.Add(bg);
                _hairStyleLabels.Add(lbl);
            }

            // 8 Cores de Cabelo Anime (2 linhas de 4)
            MenuUIHelpers.CreateLabel(parent, "Cor do Cabelo:", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 28f);
            GameObject hairColRow1 = MenuUIHelpers.CreateRow(parent, 40f, 8f);
            GameObject hairColRow2 = MenuUIHelpers.CreateRow(parent, 40f, 8f);
            _hairColorSelectionBorders.Clear();
            for (int i = 0; i < MageProfileData.HairColorHexPalette.Length; i++)
            {
                string hex = MageProfileData.HairColorHexPalette[i];
                Color swatchCol = ColorUtility.TryParseHtmlString(hex, out Color parsed) ? parsed : Color.white;
                Transform row = i < 4 ? hairColRow1.transform : hairColRow2.transform;
                MenuUIHelpers.CreateSwatchButton(row, swatchCol, () =>
                {
                    _editingProfile.hairColorHex = hex;
                    RefreshCreatorUI();
                }, 40f, out Image selBorder);
                _hairColorSelectionBorders.Add(selBorder);
            }
        }

        private void BuildHatTab(Transform parent)
        {
            MenuUIHelpers.CreateLabel(parent, "Escolha o Chapéu ou deixe o cabelo livre:", 19f, MenuUIHelpers.SoftText,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, 28f);

            // Opção Sem Chapéu (-1)
            MenuUIHelpers.CreateButton(parent, "✦  Sem Chapéu (Mostrar Cabelo Livre)", MenuUIHelpers.BtnNormal, () =>
            {
                _editingProfile.hatIndex = -1;
                RefreshCreatorUI();
            }, 50f, 19f, out _, out _noHatBtnBg, MenuUIHelpers.GoldAccent);

            _hatBtns.Clear();
            for (int i = 0; i < MageProfileData.HatNames.Length; i++)
            {
                int idx = i;
                MenuUIHelpers.CreateButton(parent, MageProfileData.HatNames[i], MenuUIHelpers.BtnNormal, () =>
                {
                    _editingProfile.hatIndex = idx;
                    RefreshCreatorUI();
                }, 48f, 19f, out _, out Image bg, MenuUIHelpers.CyanBorder);
                _hatBtns.Add(bg);
            }
        }

        private void BuildStaffTab(Transform parent)
        {
            MenuUIHelpers.CreateLabel(parent, "Escolha o Cajado Arcano (5 modelos):", 19f, MenuUIHelpers.SoftText,
                TextAlignmentOptions.MidlineLeft, FontStyles.Normal, 28f);

            _staffBtns.Clear();
            for (int i = 0; i < MageProfileData.StaffNames.Length; i++)
            {
                int idx = i;
                MenuUIHelpers.CreateButton(parent, MageProfileData.StaffNames[i], MenuUIHelpers.BtnNormal, () =>
                {
                    _editingProfile.staffIndex = idx;
                    RefreshCreatorUI();
                }, 52f, 19f, out _, out Image bg, MenuUIHelpers.GoldAccent);
                _staffBtns.Add(bg);
            }
        }

        public void SelectCreatorTab(int tabIndex)
        {
            _activeCreatorTab = Mathf.Clamp(tabIndex, 0, _creatorTabPages.Count - 1);
            for (int i = 0; i < _creatorTabPages.Count; i++)
                _creatorTabPages[i].SetActive(i == _activeCreatorTab);

            for (int i = 0; i < _creatorTabBtnBgs.Count; i++)
                _creatorTabBtnBgs[i].color = i == _activeCreatorTab ? MenuUIHelpers.TabActive : MenuUIHelpers.TabInactive;
        }

        // ==================== 3. CRIAR SALA ====================
        private void BuildCreateRoomPanel(Transform root)
        {
            _createRoomPanel = MenuUIHelpers.CreateBorderedPanel(root, "CreateRoomPanel",
                new Vector2(0.05f, 0.5f), new Vector2(0.43f, 0.5f),
                MenuUIHelpers.PanelBg, MenuUIHelpers.CyanBorder, cornerOrnaments: true);

            RectTransform rt = _createRoomPanel.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = Vector2.zero;

            MenuUIHelpers.AddVBox(_createRoomPanel, spacing: 14f, padding: 28);
            _createRoomPanel.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            MenuUIHelpers.CreateLabel(_createRoomPanel.transform, "CRIAR NOVA SALA", 34f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold, 44f);
            MenuUIHelpers.CreateArcaneDivider(_createRoomPanel.transform, MenuUIHelpers.CyanBorder, 16f);

            MenuUIHelpers.CreateLabel(_createRoomPanel.transform, "Seu Nome (Mago):", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 26f);
            _createPlayerNameInput = MenuUIHelpers.CreateInputField(_createRoomPanel.transform, "Ex: Adriann", 44f, 18f);
            _createPlayerNameInput.text = _savedProfile != null ? _savedProfile.mageName : "Mago";

            MenuUIHelpers.CreateLabel(_createRoomPanel.transform, "Nome / Código da Sala:", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 26f);
            _createRoomNameInput = MenuUIHelpers.CreateInputField(_createRoomPanel.transform, "Ex: SALA1 (vazio = código aleatório)", 44f, 18f);

            MenuUIHelpers.CreateLabel(_createRoomPanel.transform, "Meta de Abates (MaxKills):", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 26f);
            _createMaxKillsInput = MenuUIHelpers.CreateInputField(_createRoomPanel.transform, "Padrão: 5 (ex: 3, 5, 10)", 44f, 18f);
            _createMaxKillsInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            _createMaxKillsInput.text = "5";

            MenuUIHelpers.CreateLabel(_createRoomPanel.transform, "Senha (opcional):", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 26f);
            _createRoomPassInput = MenuUIHelpers.CreateInputField(_createRoomPanel.transform, "Deixe vazio para sala aberta", 44f, 18f, isPassword: true);

            GameObject btnRow = MenuUIHelpers.CreateRow(_createRoomPanel.transform, 52f, 12f);
            MenuUIHelpers.CreateButton(btnRow.transform, "✦  Confirmar", MenuUIHelpers.BtnPrimary, ConfirmCreateRoom, 52f, 20f, out _, out _, MenuUIHelpers.GoldAccent);
            MenuUIHelpers.CreateButton(btnRow.transform, "Voltar", MenuUIHelpers.BtnDanger, () => ShowPanel(_startPanel, MenuCameraMode.Start), 52f, 20f, out _, out _, new Color(1f, 0.45f, 0.45f));
        }

        // ==================== 4. SALA DE ESPERA (LOBBY 3x3) ====================
        private void BuildLobbyRoomPanel(Transform root)
        {
            _lobbyRoomPanel = MenuUIHelpers.CreateBorderedPanel(root, "LobbyRoomPanel",
                new Vector2(0.03f, 0.06f), new Vector2(0.61f, 0.94f),
                MenuUIHelpers.PanelBg, MenuUIHelpers.CyanBorder, cornerOrnaments: true);

            MenuUIHelpers.AddVBox(_lobbyRoomPanel, spacing: 12f, padding: 24);

            _lobbyHeaderText = MenuUIHelpers.CreateLabel(_lobbyRoomPanel.transform, "SALA", 32f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 42f);
            MenuUIHelpers.CreateArcaneDivider(_lobbyRoomPanel.transform, MenuUIHelpers.GoldAccent, 14f);

            GameObject idRow = MenuUIHelpers.CreateRow(_lobbyRoomPanel.transform, 44f, 10f);
            _lobbyIdText = MenuUIHelpers.CreateLabel(idRow.transform, "ID: MW-0000", 20f, MenuUIHelpers.CyanBorder, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 44f);
            MenuUIHelpers.CreateButton(idRow.transform, "Copiar ID", MenuUIHelpers.BtnNormal, CopyCurrentRoomId, 44f, 18f, out _, out _, MenuUIHelpers.CyanBorder);
            MenuUIHelpers.CreateButton(idRow.transform, "Trocar Time", MenuUIHelpers.BtnActive, () => { _lobbyService.SwitchTeam(); RefreshLobbyRoomUI(); }, 44f, 18f, out _, out _, MenuUIHelpers.GoldAccent);

            MenuUIHelpers.CreateLabel(_lobbyRoomPanel.transform, "TIME A — AZUL (3 Slots)", 19f, new Color(0.42f, 0.80f, 1f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 28f);
            _teamARow = MenuUIHelpers.CreateRow(_lobbyRoomPanel.transform, 138f, 12f).transform;

            MenuUIHelpers.CreateLabel(_lobbyRoomPanel.transform, "TIME B — VERMELHO (3 Slots)", 19f, new Color(1f, 0.45f, 0.48f), TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 28f);
            _teamBRow = MenuUIHelpers.CreateRow(_lobbyRoomPanel.transform, 138f, 12f).transform;

            _lobbyStatusText = MenuUIHelpers.CreateLabel(_lobbyRoomPanel.transform, "", 18f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold, 36f);

            GameObject footRow = MenuUIHelpers.CreateRow(_lobbyRoomPanel.transform, 54f, 14f);
            _startMatchBtn = MenuUIHelpers.CreateButton(footRow.transform, "▶  Iniciar Partida", MenuUIHelpers.BtnPrimary, StartMatchClicked, 54f, 21f, out _, out _, MenuUIHelpers.GoldAccent);
            MenuUIHelpers.CreateButton(footRow.transform, "Sair da Sala", MenuUIHelpers.BtnDanger, () => { _lobbyService.LeaveRoom(); ShowPanel(_startPanel, MenuCameraMode.Start); }, 54f, 20f, out _, out _, new Color(1f, 0.45f, 0.45f));
        }

        // ==================== 5. BUSCAR SALA ====================
        private void BuildSearchRoomPanel(Transform root)
        {
            _searchRoomPanel = MenuUIHelpers.CreateBorderedPanel(root, "SearchRoomPanel",
                new Vector2(0.04f, 0.07f), new Vector2(0.62f, 0.93f),
                MenuUIHelpers.PanelBg, MenuUIHelpers.CyanBorder, cornerOrnaments: true);

            VerticalLayoutGroup vlg = MenuUIHelpers.AddVBox(_searchRoomPanel, spacing: 12f, padding: 24);
            vlg.childControlHeight = true;

            MenuUIHelpers.CreateLabel(_searchRoomPanel.transform, "BUSCAR SALA", 34f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold, 44f);
            MenuUIHelpers.CreateArcaneDivider(_searchRoomPanel.transform, MenuUIHelpers.CyanBorder, 14f);

            GameObject nameRow = MenuUIHelpers.CreateRow(_searchRoomPanel.transform, 44f, 10f);
            MenuUIHelpers.CreateLabel(nameRow.transform, "Seu Nome:", 18f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 44f).GetComponent<LayoutElement>().preferredWidth = 110f;
            _joinPlayerNameInput = MenuUIHelpers.CreateInputField(nameRow.transform, "Digite seu nome de Mago", 44f, 18f);
            _joinPlayerNameInput.text = _savedProfile != null ? _savedProfile.mageName : "Mago";

            GameObject joinIdRow = MenuUIHelpers.CreateRow(_searchRoomPanel.transform, 48f, 10f);
            _searchIdInput = MenuUIHelpers.CreateInputField(joinIdRow.transform, "Digite o Código/Nome da sala (ex: SALA1)", 48f, 19f);
            MenuUIHelpers.CreateButton(joinIdRow.transform, "Entrar na Sala", MenuUIHelpers.BtnPrimary, TryJoinByTypedId, 48f, 19f, out _, out _, MenuUIHelpers.GoldAccent);

            _searchFeedbackText = MenuUIHelpers.CreateLabel(_searchRoomPanel.transform, "", 17f, new Color(1f, 0.55f, 0.45f), TextAlignmentOptions.Center, FontStyles.Bold, 26f);

            // ScrollRect da lista de salas
            GameObject scrollGo = new GameObject("RoomScroll", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect));
            scrollGo.transform.SetParent(_searchRoomPanel.transform, false);
            LayoutElement scrollLe = scrollGo.AddComponent<LayoutElement>();
            scrollLe.flexibleHeight = 1f;
            scrollLe.minHeight = 260f;
            Image scrollBg = scrollGo.GetComponent<Image>();
            scrollBg.sprite = MenuUIHelpers.GetPanelFrameSprite(MenuUIHelpers.PanelBgDeep, new Color(0.22f, 0.91f, 1f, 0.4f), false);
            scrollBg.type = Image.Type.Sliced;
            scrollBg.color = Color.white;
            scrollGo.GetComponent<Mask>().showMaskGraphic = true;

            GameObject content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(scrollGo.transform, false);
            RectTransform cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0f, 1f); cRt.anchorMax = new Vector2(1f, 1f);
            cRt.pivot = new Vector2(0.5f, 1f);
            MenuUIHelpers.AddVBox(content, spacing: 10f, padding: 12);
            content.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect sr = scrollGo.GetComponent<ScrollRect>();
            sr.content = cRt;
            sr.horizontal = false;
            sr.vertical = true;
            _roomListContainer = content.transform;

            GameObject footRow = MenuUIHelpers.CreateRow(_searchRoomPanel.transform, 50f, 12f);
            MenuUIHelpers.CreateButton(footRow.transform, "Atualizar Lista", MenuUIHelpers.BtnActive, () => { _fusionLobby?.ConnectToSessionLobbyAsync(); RefreshRoomListUI(); }, 50f, 19f, out _, out _, MenuUIHelpers.CyanBorder);
            MenuUIHelpers.CreateButton(footRow.transform, "Voltar", MenuUIHelpers.BtnDanger, () => ShowPanel(_startPanel, MenuCameraMode.Start), 50f, 19f, out _, out _, new Color(1f, 0.45f, 0.45f));
        }

        // ==================== 6. CONFIGURAÇÕES ====================
        private void BuildSettingsPanel(Transform root)
        {
            _settingsPanel = MenuUIHelpers.CreateBorderedPanel(root, "SettingsPanel",
                new Vector2(0.05f, 0.5f), new Vector2(0.45f, 0.5f),
                MenuUIHelpers.PanelBg, MenuUIHelpers.CyanBorder, cornerOrnaments: true);

            RectTransform rt = _settingsPanel.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = Vector2.zero;

            MenuUIHelpers.AddVBox(_settingsPanel, spacing: 14f, padding: 28);
            _settingsPanel.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            MenuUIHelpers.CreateLabel(_settingsPanel.transform, "CONFIGURAÇÕES", 34f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold, 44f);
            MenuUIHelpers.CreateArcaneDivider(_settingsPanel.transform, MenuUIHelpers.CyanBorder, 16f);

            _volLabel = MenuUIHelpers.CreateLabel(_settingsPanel.transform, "", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 28f);
            MenuUIHelpers.CreateSlider(_settingsPanel.transform, 0f, 1f, GameSettingsService.MasterVolume, v =>
            {
                GameSettingsService.MasterVolume = v;
                _volLabel.text = $"Volume Geral: {Mathf.RoundToInt(v * 100f)}%";
            });

            _sensLabel = MenuUIHelpers.CreateLabel(_settingsPanel.transform, "", 19f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 28f);
            MenuUIHelpers.CreateSlider(_settingsPanel.transform, 0.04f, 0.45f, GameSettingsService.MouseSensitivity, v =>
            {
                GameSettingsService.MouseSensitivity = v;
                _sensLabel.text = $"Sensibilidade do Mouse: {v:0.00}";
            });

            MenuUIHelpers.CreateButton(_settingsPanel.transform, "Tela Cheia: ATIVADA", MenuUIHelpers.BtnNormal, () =>
            {
                GameSettingsService.IsFullscreen = !GameSettingsService.IsFullscreen;
                RefreshSettingsLabels();
            }, 48f, 19f, out _fullscreenBtnText, out _, MenuUIHelpers.CyanBorder);

            MenuUIHelpers.CreateButton(_settingsPanel.transform, "✦  Salvar e Voltar", MenuUIHelpers.BtnPrimary, () =>
            {
                GameSettingsService.Save();
                ShowPanel(_startPanel, MenuCameraMode.Start);
            }, 52f, 20f, out _, out _, MenuUIHelpers.GoldAccent);
        }

        // ==================== POP-UP DE SENHA ====================
        private void BuildPasswordModal(Transform root)
        {
            _passwordModal = MenuUIHelpers.CreateBorderedPanel(root, "PasswordModal",
                new Vector2(0.30f, 0.5f), new Vector2(0.70f, 0.5f),
                MenuUIHelpers.PanelBgDeep, MenuUIHelpers.GoldAccent, cornerOrnaments: true);

            RectTransform rt = _passwordModal.GetComponent<RectTransform>();
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;

            MenuUIHelpers.AddVBox(_passwordModal, spacing: 12f, padding: 26);
            _passwordModal.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _passModalTitle = MenuUIHelpers.CreateLabel(_passwordModal.transform, "Sala Privada", 26f, MenuUIHelpers.GoldAccent, TextAlignmentOptions.Center, FontStyles.Bold, 36f);
            MenuUIHelpers.CreateArcaneDivider(_passwordModal.transform, MenuUIHelpers.GoldAccent, 14f);
            _passModalInput = MenuUIHelpers.CreateInputField(_passwordModal.transform, "Digite a senha...", 46f, 19f, isPassword: true);
            _passModalError = MenuUIHelpers.CreateLabel(_passwordModal.transform, "", 17f, new Color(1f, 0.45f, 0.45f), TextAlignmentOptions.Center, FontStyles.Bold, 24f);

            GameObject row = MenuUIHelpers.CreateRow(_passwordModal.transform, 48f, 12f);
            MenuUIHelpers.CreateButton(row.transform, "Entrar", MenuUIHelpers.BtnPrimary, ConfirmPasswordJoin, 48f, 19f, out _, out _, MenuUIHelpers.GoldAccent);
            MenuUIHelpers.CreateButton(row.transform, "Cancelar", MenuUIHelpers.BtnDanger, () => _passwordModal.SetActive(false), 48f, 19f, out _, out _, new Color(1f, 0.45f, 0.45f));
            _passwordModal.SetActive(false);
        }

        // ==================== NAVEGAÇÃO E AÇÕES ====================
        private void ShowPanel(GameObject target, MenuCameraMode camMode)
        {
            _startPanel.SetActive(target == _startPanel);
            _creatorPanel.SetActive(target == _creatorPanel);
            _createRoomPanel.SetActive(target == _createRoomPanel);
            _lobbyRoomPanel.SetActive(target == _lobbyRoomPanel);
            _searchRoomPanel.SetActive(target == _searchRoomPanel);
            _settingsPanel.SetActive(target == _settingsPanel);
            _passwordModal.SetActive(false);

            cameraRig?.SetMode(camMode);
        }

        public void OpenMageCreator()
        {
            _editingProfile = _savedProfile.Clone();
            _mageNameInput.text = _editingProfile.mageName;
            ShowPanel(_creatorPanel, MenuCameraMode.Creator);
            SelectCreatorTab(0);
            RefreshCreatorUI();
        }

        private void RefreshCreatorUI()
        {
            _maleBtnBg.color = _editingProfile.gender == MageGender.Male ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;
            _femaleBtnBg.color = _editingProfile.gender == MageGender.Female ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;

            for (int i = 0; i < _skinSelectionBorders.Count; i++)
                _skinSelectionBorders[i].color = i == _editingProfile.skinColorIndex ? MenuUIHelpers.GoldAccent : Color.clear;

            for (int i = 0; i < _eyeSelectionBorders.Count; i++)
                _eyeSelectionBorders[i].color = i == _editingProfile.eyeColorIndex ? MenuUIHelpers.GoldAccent : Color.clear;

            // Atualiza os nomes e destaques dos 5 estilos de cabelo conforme gênero
            string[] hairNames = _editingProfile.GetHairNamesForGender();
            for (int i = 0; i < _hairStyleBtns.Count; i++)
            {
                _hairStyleBtns[i].color = i == _editingProfile.hairStyleIndex ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;
                if (i < _hairStyleLabels.Count && i < hairNames.Length)
                    _hairStyleLabels[i].text = hairNames[i];
            }

            for (int i = 0; i < _hairColorSelectionBorders.Count; i++)
            {
                bool match = string.Equals(_editingProfile.hairColorHex, MageProfileData.HairColorHexPalette[i], System.StringComparison.OrdinalIgnoreCase);
                _hairColorSelectionBorders[i].color = match ? MenuUIHelpers.GoldAccent : Color.clear;
            }

            if (_noHatBtnBg != null)
                _noHatBtnBg.color = _editingProfile.hatIndex < 0 ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;

            for (int i = 0; i < _hatBtns.Count; i++)
                _hatBtns[i].color = i == _editingProfile.hatIndex ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;

            for (int i = 0; i < _staffBtns.Count; i++)
                _staffBtns[i].color = i == _editingProfile.staffIndex ? MenuUIHelpers.BtnActive : MenuUIHelpers.BtnNormal;

            diorama?.RefreshMagePreview(_editingProfile);
        }

        private void SaveMageAndReturn()
        {
            _editingProfile.Sanitize();
            _savedProfile = _editingProfile.Clone();
            MageProfileRepository.Save(_savedProfile);
            LocalPlayerProfile.SetFromMenu(_savedProfile);
            diorama?.RefreshMagePreview(_savedProfile);
            ShowPanel(_startPanel, MenuCameraMode.Start);
        }

        private void CancelMageAndReturn()
        {
            diorama?.RefreshMagePreview(_savedProfile);
            ShowPanel(_startPanel, MenuCameraMode.Start);
        }

        private void ConfirmCreateRoom()
        {
            if (_createPlayerNameInput != null && !string.IsNullOrWhiteSpace(_createPlayerNameInput.text))
            {
                _savedProfile.mageName = _createPlayerNameInput.text.Trim();
                _savedProfile.Sanitize();
                MageProfileRepository.Save(_savedProfile);
            }
            LocalPlayerProfile.SetFromMenu(_savedProfile);

            int maxKills = 5;
            if (_createMaxKillsInput != null && int.TryParse(_createMaxKillsInput.text, out int parsedKills))
                maxKills = Mathf.Clamp(parsedKills, 1, 50);

            if (_fusionLobby != null)
                _fusionLobby.CreateRoom(_createRoomNameInput.text, _createRoomPassInput.text, _savedProfile, maxKills);
            else
                _lobbyService.CreateRoom(_createRoomNameInput.text, _createRoomPassInput.text, _savedProfile);

            ShowPanel(_lobbyRoomPanel, MenuCameraMode.Lobby);
            RefreshLobbyRoomUI();
        }

        private void CopyCurrentRoomId()
        {
            if (_lobbyService.CurrentRoom == null) return;
            GUIUtility.systemCopyBuffer = _lobbyService.CurrentRoom.roomId;
            _lobbyStatusText.text = $"ID {_lobbyService.CurrentRoom.roomId} copiado para a área de transferência!";
        }

        private void RefreshLobbyRoomUI()
        {
            LobbyRoomData room = _lobbyService.CurrentRoom;
            if (room == null)
            {
                _lobbyHeaderText.text = "CONECTANDO À SALA...";
                _lobbyIdText.text = "ID: ------";
                _startMatchBtn.interactable = false;
                _lobbyStatusText.text = "Sincronizando com o servidor Photon Fusion 2...";
                _lobbyStatusText.color = MenuUIHelpers.CyanBorder;
                return;
            }

            string lockTag = room.hasPassword ? "  [PRIVADA]" : "  [ABERTA]";
            _lobbyHeaderText.text = $"{room.roomName}{lockTag}  |  Meta: {room.maxKills} Abates";
            _lobbyIdText.text = $"Código: {room.roomId}  ({room.TotalPlayers}/6)";

            RebuildTeamSlots(_teamARow, room.teamASlots, TeamId.TeamA, new Color(0.11f, 0.25f, 0.48f, 0.94f));
            RebuildTeamSlots(_teamBRow, room.teamBSlots, TeamId.TeamB, new Color(0.46f, 0.14f, 0.20f, 0.94f));

            bool canStart = _lobbyService.CanStartMatch(out string reason);
            _startMatchBtn.interactable = canStart;
            _lobbyStatusText.text = reason;
            _lobbyStatusText.color = canStart ? new Color(0.35f, 0.96f, 0.55f) : MenuUIHelpers.GoldAccent;
        }

        private void RebuildTeamSlots(Transform container, LobbySlotData[] slots, TeamId team, Color filledCol)
        {
            for (int i = container.childCount - 1; i >= 0; i--)
                Destroy(container.GetChild(i).gameObject);

            for (int i = 0; i < 3; i++)
            {
                int slotIdx = i;
                LobbySlotData slot = slots[i];
                GameObject card = new GameObject($"Slot_{team}_{i}", typeof(RectTransform));
                card.transform.SetParent(container, false);
                Image bg = card.AddComponent<Image>();
                Color border = slot.isLocalPlayer ? MenuUIHelpers.GoldAccent : MenuUIHelpers.CyanBorder;
                bg.sprite = MenuUIHelpers.GetPanelFrameSprite(slot.isOccupied ? filledCol : MenuUIHelpers.CardBg, border, false);
                bg.type = Image.Type.Sliced;
                bg.color = Color.white;
                MenuUIHelpers.AddVBox(card, spacing: 6f, padding: 10);

                string tag = slot.isLocalPlayer ? "★ VOCÊ" : (slot.isOccupied ? (slot.isBot ? "BOT" : "JOGADOR") : "VAZIO");
                MenuUIHelpers.CreateLabel(card.transform, tag, 15f, slot.isLocalPlayer ? MenuUIHelpers.GoldAccent : MenuUIHelpers.CyanBorder, TextAlignmentOptions.Center, FontStyles.Bold, 22f);
                MenuUIHelpers.CreateLabel(card.transform, slot.isOccupied ? slot.playerName : "---", 18f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, 32f);

                bool isHost = _fusionLobby == null || _fusionLobby.IsHost;
                if (!slot.isOccupied && isHost)
                {
                    MenuUIHelpers.CreateButton(card.transform, "+ Bot", MenuUIHelpers.BtnNormal, () => { _lobbyService.AddMockBot(team, slotIdx); RefreshLobbyRoomUI(); }, 34f, 16f, out _, out _, MenuUIHelpers.CyanBorder);
                }
                else if (slot.isBot && isHost)
                {
                    MenuUIHelpers.CreateButton(card.transform, "Remover", MenuUIHelpers.BtnDanger, () => { _lobbyService.RemoveMockBot(team, slotIdx); RefreshLobbyRoomUI(); }, 34f, 16f, out _, out _, new Color(1f, 0.45f, 0.45f));
                }
            }
        }

        private void StartMatchClicked()
        {
            LocalPlayerProfile.SetFromMenu(_savedProfile);
            if (!_lobbyService.StartMatch(_savedProfile, out string err))
                _lobbyStatusText.text = err;
        }

        private void OpenSearchRooms()
        {
            if (_joinPlayerNameInput != null && _savedProfile != null)
                _joinPlayerNameInput.text = _savedProfile.mageName;
            _searchFeedbackText.text = "Buscando salas online...";
            ShowPanel(_searchRoomPanel, MenuCameraMode.Start);
            _fusionLobby?.ConnectToSessionLobbyAsync();
            RefreshRoomListUI();
        }

        private void RefreshRoomListUI()
        {
            for (int i = _roomListContainer.childCount - 1; i >= 0; i--)
                Destroy(_roomListContainer.GetChild(i).gameObject);

            IReadOnlyList<LobbyRoomData> rooms = _lobbyService.GetAvailableRooms();
            if (rooms.Count == 0)
            {
                MenuUIHelpers.CreateLabel(_roomListContainer, "Nenhuma sala online encontrada. Crie uma sala ou digite o ID acima!", 18f, MenuUIHelpers.SoftText, TextAlignmentOptions.Center, FontStyles.Italic, 52f);
                return;
            }
            _searchFeedbackText.text = string.Empty;
            for (int i = 0; i < rooms.Count; i++)
            {
                LobbyRoomData r = rooms[i];
                GameObject row = MenuUIHelpers.CreateRow(_roomListContainer, 54f, 10f);
                HorizontalLayoutGroup hlg = row.GetComponent<HorizontalLayoutGroup>();
                hlg.padding = new RectOffset(12, 12, 6, 6);
                Image bg = row.AddComponent<Image>();
                bg.sprite = MenuUIHelpers.GetPanelFrameSprite(MenuUIHelpers.CardBg, new Color(0.22f, 0.91f, 1f, 0.55f), false);
                bg.type = Image.Type.Sliced;
                bg.color = Color.white;

                string lockIcon = r.hasPassword ? "[PRIVADA] " : "[ABERTA] ";
                TMP_Text info = MenuUIHelpers.CreateLabel(row.transform, $"{lockIcon}{r.roomName}  [{r.roomId}]  ({r.TotalPlayers}/6)", 18f, Color.white, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, 42f);
                info.GetComponent<LayoutElement>().flexibleWidth = 1f;

                Button joinBtn = MenuUIHelpers.CreateButton(row.transform, "Entrar", MenuUIHelpers.BtnPrimary, () => RequestJoinRoom(r), 40f, 18f, out _, out _, MenuUIHelpers.GoldAccent);
                LayoutElement btnLe = joinBtn.GetComponent<LayoutElement>();
                btnLe.preferredWidth = 130f;
                btnLe.flexibleWidth = 0f;
            }
        }

        private void TryJoinByTypedId()
        {
            if (_joinPlayerNameInput != null && !string.IsNullOrWhiteSpace(_joinPlayerNameInput.text))
            {
                _savedProfile.mageName = _joinPlayerNameInput.text.Trim();
                _savedProfile.Sanitize();
                MageProfileRepository.Save(_savedProfile);
            }
            LocalPlayerProfile.SetFromMenu(_savedProfile);

            string id = _searchIdInput.text?.Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(id)) { _searchFeedbackText.text = "Digite o Código/Nome da sala."; return; }

            _searchFeedbackText.text = string.Empty;
            IReadOnlyList<LobbyRoomData> rooms = _lobbyService.GetAvailableRooms();
            LobbyRoomData found = null;
            for (int i = 0; i < rooms.Count; i++)
                if (string.Equals(rooms[i].roomId, id, System.StringComparison.OrdinalIgnoreCase)) { found = rooms[i]; break; }

            if (found != null)
            {
                RequestJoinRoom(found);
                return;
            }

            // Permite entrar diretamente pelo Código/Nome da sala mesmo se a lista ainda não atualizou
            if (_lobbyService.JoinRoomById(id, string.Empty, _savedProfile, out string err))
            {
                ShowPanel(_lobbyRoomPanel, MenuCameraMode.Lobby);
                RefreshLobbyRoomUI();
            }
            else
            {
                _searchFeedbackText.text = err;
            }
        }

        private void RequestJoinRoom(LobbyRoomData room)
        {
            if (room.hasPassword)
            {
                _pendingJoinRoomId = room.roomId;
                _passModalTitle.text = $"Senha para {room.roomName}";
                _passModalInput.text = string.Empty;
                _passModalError.text = string.Empty;
                _passwordModal.SetActive(true);
                return;
            }

            if (_lobbyService.JoinRoomById(room.roomId, string.Empty, _savedProfile, out string err))
            {
                ShowPanel(_lobbyRoomPanel, MenuCameraMode.Lobby);
                RefreshLobbyRoomUI();
            }
            else
            {
                _searchFeedbackText.text = err;
            }
        }

        private void ConfirmPasswordJoin()
        {
            if (_lobbyService.JoinRoomById(_pendingJoinRoomId, _passModalInput.text, _savedProfile, out string err))
            {
                _passwordModal.SetActive(false);
                ShowPanel(_lobbyRoomPanel, MenuCameraMode.Lobby);
                RefreshLobbyRoomUI();
            }
            else
            {
                _passModalError.text = err;
            }
        }

        private void OpenSettings()
        {
            RefreshSettingsLabels();
            ShowPanel(_settingsPanel, MenuCameraMode.Start);
        }

        private void RefreshSettingsLabels()
        {
            _volLabel.text = $"Volume Geral: {Mathf.RoundToInt(GameSettingsService.MasterVolume * 100f)}%";
            _sensLabel.text = $"Sensibilidade do Mouse: {GameSettingsService.MouseSensitivity:0.00}";
            _fullscreenBtnText.text = GameSettingsService.IsFullscreen ? "Tela Cheia: ATIVADA" : "Tela Cheia: JANELA";
        }

        private static void QuitGame()
        {
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
