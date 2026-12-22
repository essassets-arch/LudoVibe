using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LudoVibe
{
    /// <summary>
    /// Single top-level owner of Ludo Vibe runtime state, screens, modals, timers, audio settings, and UGS live services.
    /// </summary>
    public sealed class LudoVibeApp : MonoBehaviour
    {
        public static LudoVibeApp Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            // Runs once at the start of every Play session (before any test SetUp), so test-only flags can never
            // leak into a normal Play session even when domain reload is disabled.
            SuppressLiveServicesForTests = false;
            PersistenceFrozenForTests = false;
        }

        /// <summary>
        /// When true, OnApplicationPause/OnApplicationQuit skip saving. Set ONLY by PlayMode test teardown after it
        /// has restored the developer's original PlayerPrefs, so exiting Play Mode cannot overwrite them with test state.
        /// </summary>
        public static bool PersistenceFrozenForTests { get; set; }

        [SerializeField] private Canvas rootCanvas;
        [SerializeField] private RectTransform portraitViewport;
        public RectTransform PortraitViewport => portraitViewport;
        [SerializeField] private GameObject screenLobby;
        [SerializeField] private GameObject screenInventory;
        [SerializeField] private GameObject screenShop;
        [SerializeField] private GameObject screenLudo;
        [SerializeField] private GameObject screenSnake;
        [SerializeField] private LobbyScreenView lobbyView;
        [SerializeField] private InventoryScreenView inventoryView;
        [SerializeField] private ShopScreenView shopView;
        [SerializeField] private LudoBoardView ludoView;
        [SerializeField] private SnakeBoardView snakeView;
        [SerializeField] private ModalManager modals;
        [SerializeField] private ScreenTransitionOverlay transitions;

        public GameStateManager State { get; private set; }
        public MatchTransactionManager Transactions { get; private set; }
        public MatchRecoveryManager Recovery { get; private set; }
        public MatchEventDispatcher Events { get; private set; }
        public GameplayAnalytics Analytics { get; private set; }
        public FirebaseAnalyticsService CloudAnalytics { get; private set; }
        public PrivacyConsentManager PrivacyConsent { get; private set; }
        public UgsAuthenticationService Auth { get; private set; }
        public OnlineMatchCoordinator Online { get; private set; }
        public OnlineRoomOverlay OnlineOverlay => _onlineOverlay;
        public AuthLoginOverlay AuthOverlay => _authOverlay;
        public PrivacyConsentOverlay PrivacyOverlay => _privacyOverlay;
        public ForceUpdateService ForceUpdate { get; private set; }
        public ForceUpdateOverlay ForceUpdateOverlay => _forceUpdateOverlay;
        public bool IsForceUpdateRequired => _forceUpdateRequired;
        public LudoraMonetizationConfig MonetizationConfig { get; private set; }
        public AdManager AdManager { get; private set; }
        public NoAdsEntitlementService NoAds => AdManager?.NoAds;
        public bool HasConfiguredFacebookGroupUrl =>
            MonetizationConfig != null && !string.IsNullOrWhiteSpace(MonetizationConfig.FacebookGroupUrl);

        private IAdService _adsService;
        private bool _mobileAdsInitStarted;

        public IAdService Ads
        {
            get => _adsService;
            set
            {
                _adsService = value;
                AdManager?.SetServiceOverride(value);
            }
        }
        public IIapService Iap { get; set; }

        public bool IsAdsEnabled => AdManager != null
            ? AdManager.IsAdsEnabled
            : (_adsService != null && _adsService.Availability != ProviderAvailabilityStatus.Unavailable);
        public bool IsIapEnabled => Iap != null && Iap.Availability != ProviderAvailabilityStatus.Unavailable;
        public bool IsMonetizationEnabled => IsAdsEnabled || IsIapEnabled;

        /// <summary>
        /// True ONLY when a real native mobile AdMob/Unity Banner View occupies the bottom strip
        /// (mobile build + live ads + No-Ads inactive). Otherwise the Bottom Navigation Bar docks
        /// flush at the bottom with zero empty floating gap.
        /// </summary>
        public bool ShouldReserveNativeBannerSpace => AdManager != null && AdManager.ShouldReserveNativeBannerSpace;

        public GameRunState RunState { get; private set; } = GameRunState.Title;
        public ScreenId ActiveScreen { get; private set; } = ScreenId.Lobby;
        public GameMode ActiveMatchMode { get; private set; } = GameMode.VsComputer;
        public string ActiveMatchId { get; private set; } = string.Empty;

        public LobbyScreenView LobbyView => lobbyView;
        public InventoryScreenView InventoryView => inventoryView;
        public ShopScreenView ShopView => shopView;
        public LudoBoardView LudoView => ludoView;
        public SnakeBoardView SnakeView => snakeView;
        public ModalManager Modals => modals;
        public ScreenTransitionOverlay Transitions => transitions;

        public bool HasBakedUi =>
            portraitViewport != null &&
            screenLobby != null &&
            screenInventory != null &&
            screenShop != null &&
            screenLudo != null &&
            screenSnake != null &&
            lobbyView != null &&
            inventoryView != null &&
            shopView != null &&
            ludoView != null &&
            snakeView != null &&
            modals != null &&
            transitions != null;

        private readonly Dictionary<ScreenId, GameObject> _screens = new Dictionary<ScreenId, GameObject>();
        private readonly MatchSetupConfig _setupConfig = new MatchSetupConfig();
        private OnlineRoomOverlay _onlineOverlay;
        private AuthLoginOverlay _authOverlay;
        private PrivacyConsentOverlay _privacyOverlay;
        private ForceUpdateOverlay _forceUpdateOverlay;
        private PlayStoreUpdateChecker _playUpdateChecker;
        private bool _forceUpdateRequired;
        private bool _pendingWelcomeAuthAfterPrivacy;

        private float _timerShort = 10540f;  // 02:55:40
        private float _timerLong  = 43194f;  // 11h 59m 54s
        private float _timerDiwali = 88210f; // 24h 30m 10s
        private float _timerUiAccum;
        private bool _matchSetupBonusInFlight;
        private bool _googleLinkInFlight;

        public event Action<GameRunState> OnRunStateChanged;

        /// <summary>
        /// When true, startup and focus never contact UGS (no sign-in-dependent Cloud Save load/merge/sync and no
        /// Remote Config refresh). Set ONLY by automated PlayMode tests so they never read from or write to a real
        /// player's cloud save slot. Defaults to false; production behavior is unchanged.
        /// </summary>
        public static bool SuppressLiveServicesForTests { get; set; }

        private void Awake()
        {
            Instance = this;
            ApplyFrameRatePolicy();
            CrashDiagnosticsService.Initialize(SuppressLiveServicesForTests);
            State = new GameStateManager();
            LocalizationManager.LoadSavedOrDefault(State.CurrentLanguageCode);
            UiKit.EnsureMultiScriptFallbacksLoaded();
            Transactions = new MatchTransactionManager(State);
            Recovery = new MatchRecoveryManager();
            Events = new MatchEventDispatcher();
            Analytics = new GameplayAnalytics();
            Auth = new UgsAuthenticationService();
            Online = new OnlineMatchCoordinator(this, Auth);
            ForceUpdate = new ForceUpdateService();
            MonetizationConfig = LudoraMonetizationConfig.LoadOrDefault();
#if UNITY_IOS && !UNITY_EDITOR
            bool allowAdConsentFlags = MonetizationConfig.CanRunRealIosAds(Debug.isDebugBuild);
#else
            bool allowAdConsentFlags = MonetizationConfig.CanRunRealAds(Debug.isDebugBuild);
#endif
            CloudAnalytics = new FirebaseAnalyticsService(MonetizationConfig.EnableGoogleAnalytics, null, allowAdConsentFlags);
            CloudAnalytics.Attach(Analytics);
            PrivacyConsent = new PrivacyConsentManager();
            PrivacyConsent.BindAnalyticsService(CloudAnalytics, logAppOpenIfGranted: !SuppressLiveServicesForTests);

            IAdService initialAdService = ServiceProviderFactory.CreateDefaultAdService();
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            // On mobile, start fail-closed until UMP consent resolves (sequenced cleanly after first-launch privacy prompt).
            if (allowAdConsentFlags)
                initialAdService = new UnavailableAdService();
#endif
            _adsService = initialAdService;
            AdManager = new AdManager(
                MonetizationConfig,
                State,
                Analytics,
                new BasicAdServiceAdapter(initialAdService),
                Debug.isDebugBuild,
                getScreen: () => ActiveScreen,
                getRunState: () => RunState,
                getForceUpdate: () => _forceUpdateRequired,
                getLiveOpsEnabled: () => State != null && State.LiveOpsEnabled,
                getAnonymousUserId: () => Auth != null ? Auth.PlayerId : string.Empty);

            Iap = ServiceProviderFactory.CreateDefaultIapService();
            Debug.Log($"[LudoVibe] Providers initialized: Ads={AdManager.ProviderName} ({AdManager.Availability}), Iap={Iap.ProviderName} ({Iap.Availability})");

            // Refund any PendingEntry transaction if a prior run crashed during fade-in before gameplay started
            int refunded = Transactions.RecoverInterruptedPendingEntries();
            if (refunded > 0)
                Debug.Log($"[LudoVibe] Recovered and refunded {refunded} interrupted pending match entry.");

            var sfx = EnsureAudioManager();
            sfx?.SetMusicStyle(State.CurrentMusicStyle, immediate: true);
            sfx?.ApplySettings(State.Data.SoundOn, State.Data.MusicVolume, State.Data.SfxVolume);

            if (!HasBakedUi)
            {
                if (rootCanvas == null)
                    rootCanvas = FindAnyObjectByType<Canvas>();
                BuildBakedUiHierarchy(rootCanvas);
            }

            BindBakedUiRuntime();
        }

        private async void Start()
        {
            bool matchRecovered = TryRecoverInterruptedActiveMatch();
            if (!matchRecovered)
            {
                ShowScreenImmediate(ScreenId.Lobby);
            }
            RefreshAllViews();
            if (SuppressLiveServicesForTests) return;

            // Block immediately on frame 1 if a previous session already learned this build is outdated,
            // and query Google Play Store directly for any newly published update.
            ApplyForceUpdateEvaluation(ForceUpdate.EvaluateCachedOnly());
            TriggerPlayStoreUpdateCheck();
            if (_forceUpdateRequired)
            {
                // Still wait for services so an admin rollback on Remote Config can unlock the build.
                await PlayerAuthentication.ServicesReady;
                if (this == null) return;
                if (Auth.IsSignedIn)
                {
                    await State.RefreshAppConfigAsync();
                    if (this == null) return;
                    ApplyForceUpdateFromAppConfig(State.LastAppConfig);
                }
                if (_forceUpdateRequired) return;
            }

            bool openedPrivacy = false;
            if (!matchRecovered)
            {
                openedPrivacy = TryOpenFirstLaunchPrivacyPrompt();
            }
            if (!openedPrivacy)
            {
                InitializeMobileAdsWithConsentIfNeeded();
            }

            await PlayerAuthentication.ServicesReady;
            if (this == null) return;

            if (Auth.IsSignedIn)
            {
                await Auth.RefreshAccountKindAsync();
            }
            else if (Auth.NeedsWelcomeChoice)
            {
                if (_privacyOverlay != null && _privacyOverlay.IsOpen)
                    _pendingWelcomeAuthAfterPrivacy = true;
                else
                    OpenAuthLogin(isWelcomeMode: true);
            }

            await State.InitializeLiveServicesAsync();
            if (this == null) return; // Scene may have been unloaded while awaiting network
            LocalizationManager.LoadSavedOrDefault(State.CurrentLanguageCode);
            SfxManager.Instance?.SetMusicStyle(State.CurrentMusicStyle, immediate: false);
            ApplyForceUpdateFromAppConfig(State.LastAppConfig);
            if (_forceUpdateRequired) return;
            await Auth.RefreshAccountKindAsync();
            EnforceLiveOpsModalGate();
            RefreshAllViews();
        }

        /// <summary>
        /// Safely evaluates any persisted active match snapshot against MatchTransactionManager on startup.
        /// - Resumes a valid Active match in-place WITHOUT deducting the entry fee again.
        /// - Refunds PendingEntry once (never also resuming).
        /// - Ignores and clears already Settled/Refunded/Abandoned matches.
        /// - Safely abandons &amp; clears corrupt/incompatible Active snapshots without duplicating coins.
        /// Idempotent across repeated calls / launches.
        /// </summary>
        public bool TryRecoverInterruptedActiveMatch()
        {
            if (Recovery == null || Transactions == null) return false;
            if (!Recovery.TryLoad(out var record)) return false;

            bool validSnap = MatchRecoveryManager.ValidateRecord(record, out string validationError);
            var disposition = Transactions.EvaluateMatchRecovery(record.MatchId, validSnap);

            switch (disposition)
            {
                case RecoveryDisposition.ResumeActive:
                {
                    if (!Transactions.AttachResumedActiveMatch(record.MatchId))
                    {
                        Recovery.Clear();
                        return false;
                    }

                    bool restored;
                    if (record.Mode == GameMode.SnakeLadder)
                    {
                        ActiveMatchMode = GameMode.SnakeLadder;
                        ActiveMatchId = record.MatchId;
                        ShowScreenImmediate(ScreenId.SnakeLadder);
                        restored = SnakeView.RestoreMatch(record.SnakeSnapshot);
                    }
                    else
                    {
                        ActiveMatchMode = record.Mode;
                        ActiveMatchId = record.MatchId;
                        ShowScreenImmediate(ScreenId.Ludo);
                        restored = LudoView.RestoreMatch(record.LudoSnapshot);
                    }

                    if (!restored)
                    {
                        Transactions.MarkMatchAbandoned(record.MatchId);
                        ActiveMatchId = string.Empty;
                        Recovery.Clear();
                        ShowScreenImmediate(ScreenId.Lobby);
                        ShowToast("Previous match could not be restored.");
                        return false;
                    }

                    Analytics?.Track("match_recovered", record.MatchId, new Dictionary<string, object>
                    {
                        ["mode"] = record.Mode.ToString()
                    });
                    ShowToast("Resumed your previous match!");
                    return true;
                }

                case RecoveryDisposition.RefundPendingAndClear:
                    Transactions.RefundPendingMatch(record.MatchId);
                    Recovery.Clear();
                    return false;

                case RecoveryDisposition.AbandonCorruptActive:
                    Debug.LogWarning($"[LudoVibe] Corrupt active recovery snapshot for MatchId={record.MatchId}: {validationError}. Safely marking abandoned.");
                    Transactions.MarkMatchAbandoned(record.MatchId);
                    Recovery.Clear();
                    ShowToast("Previous match could not be restored.");
                    return false;

                default:
                    // Settled, refunded, abandoned, or unknown MatchId -> clear stale snapshot cleanly
                    Recovery.Clear();
                    return false;
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && State != null && !SuppressLiveServicesForTests)
            {
                if (ForceUpdate != null)
                {
                    ApplyForceUpdateEvaluation(ForceUpdate.EvaluateCachedOnly());
                    TriggerPlayStoreUpdateCheck();
                }
                AdManager?.OnApplicationFocus(true);
                _ = RefreshLiveOpsAndViewsAsync();
            }
        }

        private void TriggerPlayStoreUpdateCheck()
        {
            if (SuppressLiveServicesForTests) return;
            if (_playUpdateChecker == null)
            {
                _playUpdateChecker = PlayStoreUpdateChecker.Create(ApplyPlayStoreUpdateResult);
            }
            _playUpdateChecker.CheckNow();
        }

        public void ApplyPlayStoreUpdateResult(bool updateAvailable, long availableVersionCode, bool checkedAuthoritatively)
        {
            if (this == null || ForceUpdate == null) return;
            ForceUpdateEvaluation eval = ForceUpdate.EvaluatePlayStoreUpdate(
                updateAvailable,
                availableVersionCode,
                checkedAuthoritatively);
            ApplyForceUpdateEvaluation(eval);
        }

        public async System.Threading.Tasks.Task RefreshAppConfigAndForceUpdateAsync()
        {
            if (State == null || SuppressLiveServicesForTests) return;
            LiveOpsAppConfig cfg = await State.RefreshAppConfigAsync();
            if (this == null) return;
            ApplyForceUpdateFromAppConfig(cfg);
            if (_forceUpdateRequired) return;
            EnforceLiveOpsModalGate();
            RefreshAllViews();
        }

        private async System.Threading.Tasks.Task RefreshLiveOpsAndViewsAsync()
        {
            await RefreshAppConfigAndForceUpdateAsync();
        }

        public void ApplyForceUpdateFromAppConfig(LiveOpsAppConfig cfg)
        {
            if (ForceUpdate == null) return;
            ForceUpdateEvaluation eval = ForceUpdate.EvaluateRemotePolicy(
                ForceUpdatePolicy.FromLiveOps(cfg),
                cfg.FromRemote);
            ApplyForceUpdateEvaluation(eval);
        }

        public void ApplyForceUpdateEvaluation(ForceUpdateEvaluation eval)
        {
            bool required = eval != null && eval.IsUpdateRequired;
            _forceUpdateRequired = required;
            EnsureForceUpdateOverlay();

            if (required)
            {
                Time.timeScale = 0f;
                SfxManager.Instance?.SetPausedMellow(true);
                _privacyOverlay?.Hide();
                SyncBannerForCurrentScreen();
                _forceUpdateOverlay?.Show(eval);
                _forceUpdateOverlay?.EnsureOnTop();
            }
            else
            {
                _forceUpdateOverlay?.Hide();
                Time.timeScale = RunState == GameRunState.Paused ? 0f : 1f;
                SfxManager.Instance?.SetPausedMellow(RunState == GameRunState.Paused);
                SyncBannerForCurrentScreen();
            }
        }

        public static bool IsLiveOpsModal(ModalId id) =>
            id == ModalId.RewardRush ||
            id == ModalId.DailyRewards ||
            id == ModalId.DiwaliSpecial ||
            id == ModalId.DailySpin;

        public void EnforceLiveOpsModalGate()
        {
            if (State != null && !State.LiveOpsEnabled && Modals != null && IsLiveOpsModal(Modals.ActiveModal))
                Modals.Close(true);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus && !PersistenceFrozenForTests)
            {
                PersistActiveMatchSnapshot();
                State?.Save();
            }
            Online?.OnApplicationPause(pauseStatus);
        }

        private void OnDestroy()
        {
            CloudAnalytics?.Dispose();
            if (_playUpdateChecker != null)
            {
                Destroy(_playUpdateChecker.gameObject);
                _playUpdateChecker = null;
            }
        }

        private void OnApplicationQuit()
        {
            if (PersistenceFrozenForTests) return;
            PersistActiveMatchSnapshot();
            State?.Save();
            MultiplayerBootstrap.ShutdownNetwork();
        }

        public void PersistActiveMatchSnapshot()
        {
            if (Recovery == null) return;
            if (ActiveScreen == ScreenId.Ludo && ludoView != null && !ludoView.IsOnlineMatch && ludoView.Engine.IsActive)
                Recovery.SaveLudoSnapshot(ludoView.Engine);
            else if (ActiveScreen == ScreenId.SnakeLadder && snakeView != null && snakeView.Engine.IsActive)
                Recovery.SaveSnakeSnapshot(snakeView.Engine);
        }

        public static void ApplyFrameRatePolicy()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            Screen.fullScreen = true;
#endif
        }

        private SfxManager EnsureAudioManager()
        {
            if (SfxManager.Instance != null) return SfxManager.Instance;
            var existing = FindAnyObjectByType<SfxManager>();
            if (existing != null) return existing;
            var go = new GameObject("SfxManager");
            return go.AddComponent<SfxManager>();
        }

        /// <summary>
        /// Builds the complete portrait UI hierarchy under <paramref name="canvas"/> using persisted baked sprites
        /// and fonts. Invoked in Edit Mode by LudoVibeSceneBuilder (so Main.unity renders & is editable in Scene/Game View),
        /// and used as a runtime fallback if an unbaked scene is ever loaded.
        /// </summary>
        public void BuildBakedUiHierarchy(Canvas canvas)
        {
            rootCanvas = canvas != null ? canvas : FindAnyObjectByType<Canvas>();
            if (rootCanvas == null) return;

            Transform canvasTf = rootCanvas.transform;
            for (int i = canvasTf.childCount - 1; i >= 0; i--)
                UiKit.SafeDestroy(canvasTf.GetChild(i).gameObject);

            // Outer desktop stage backdrop (clean radial navy gradient on 16:9 around portrait chassis, matching ludo.html)
            var stageBg = UiKit.CreateImage("DesktopStageBg", canvasTf,
                LudoArtFactory.GetRadialBgSprite("bg_stage", Palette.Hex("#15347A"), Palette.Hex("#071638"), Palette.StageDark),
                Color.white);
            UiKit.StretchFill(stageBg.rectTransform);

            // Portrait 1080x1920 Phone Chassis centered over the Expand-scaled Canvas
            // (fills 100% on 9:16 phones, sits cleanly framed on 16:9 desktop with zero layout squashing)
            var chassisBorder = UiKit.CreatePanel("PortraitFrameShadow", canvasTf, "navy", false);
            UiKit.SetAnchor(chassisBorder.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1108f, 1948f));

            portraitViewport = UiKit.CreateRect("PortraitViewport", canvasTf);
            UiKit.SetAnchor(portraitViewport, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1080f, 1920f));

            var chassisFrame = portraitViewport.gameObject.AddComponent<UnityEngine.UI.Image>();
            chassisFrame.color = Palette.DeepNavy;
            chassisFrame.raycastTarget = false;
            portraitViewport.gameObject.AddComponent<UnityEngine.UI.RectMask2D>();

            RectTransform MakeScreenHost(string name)
            {
                var rt = UiKit.CreateRect(name, portraitViewport);
                UiKit.StretchFill(rt);
                return rt;
            }

            var lobbyRt = MakeScreenHost("Screen_Lobby");
            screenLobby = lobbyRt.gameObject;
            lobbyView = screenLobby.AddComponent<LobbyScreenView>();
            lobbyView.Build(lobbyRt);

            var invRt = MakeScreenHost("Screen_Inventory");
            screenInventory = invRt.gameObject;
            inventoryView = screenInventory.AddComponent<InventoryScreenView>();
            inventoryView.Build(invRt);

            var shopRt = MakeScreenHost("Screen_Shop");
            screenShop = shopRt.gameObject;
            shopView = screenShop.AddComponent<ShopScreenView>();
            shopView.Build(shopRt);

            var ludoRt = MakeScreenHost("Screen_Ludo");
            screenLudo = ludoRt.gameObject;
            ludoView = screenLudo.AddComponent<LudoBoardView>();
            ludoView.Build(ludoRt);

            var snakeRt = MakeScreenHost("Screen_SnakeLadder");
            screenSnake = snakeRt.gameObject;
            snakeView = screenSnake.AddComponent<SnakeBoardView>();
            snakeView.Build(snakeRt);

            // Modals Layer
            var modalHost = UiKit.CreateRect("ModalsLayer", portraitViewport);
            UiKit.StretchFill(modalHost);
            modals = modalHost.gameObject.AddComponent<ModalManager>();
            modals.Build(modalHost);

            // Screen Transitions, Milestone Flash, and Toast Layer
            var fxHost = UiKit.CreateRect("TransitionsLayer", portraitViewport);
            UiKit.StretchFill(fxHost);
            transitions = fxHost.gameObject.AddComponent<ScreenTransitionOverlay>();
            transitions.Build(fxHost);

            // Show Lobby by default in Edit Mode; user can toggle any other Screen_* active to edit it
            screenLobby.SetActive(true);
            screenInventory.SetActive(false);
            screenShop.SetActive(false);
            screenLudo.SetActive(false);
            screenSnake.SetActive(false);
        }

        private void BindBakedUiRuntime()
        {
            _screens.Clear();
            _screens[ScreenId.Lobby]       = screenLobby;
            _screens[ScreenId.Inventory]   = screenInventory;
            _screens[ScreenId.Shop]        = screenShop;
            _screens[ScreenId.Ludo]        = screenLudo;
            _screens[ScreenId.SnakeLadder] = screenSnake;

            lobbyView.BindRuntime(this);
            inventoryView.BindRuntime(this);
            shopView.BindRuntime(this);
            ludoView.BindRuntime(this);
            snakeView.BindRuntime(this);
            modals.BindRuntime(this);

            EnsureOnlineOverlay();
            EnsureSafeAreaFitter();
        }

        private void EnsureSafeAreaFitter()
        {
            if (portraitViewport == null) return;
            var fitter = portraitViewport.GetComponent<SafeAreaViewportFitter>();
            if (fitter == null)
                fitter = portraitViewport.gameObject.AddComponent<SafeAreaViewportFitter>();
            RectTransform shadowRt = rootCanvas != null
                ? rootCanvas.transform.Find("PortraitFrameShadow") as RectTransform
                : null;
            fitter.Bind(portraitViewport, shadowRt);
        }

        private void EnsureOnlineOverlay()
        {
            if (_onlineOverlay == null && portraitViewport != null)
            {
                var go = new GameObject("OnlineRoomOverlay", typeof(RectTransform));
                go.transform.SetParent(portraitViewport, false);
                var rt = go.GetComponent<RectTransform>();
                UiKit.StretchFill(rt);
                _onlineOverlay = go.AddComponent<OnlineRoomOverlay>();
                _onlineOverlay.Build(rt);
                _onlineOverlay.BindRuntime(this, Online);
            }
            EnsureAuthOverlay();
            EnsurePrivacyOverlay();
            EnsureForceUpdateOverlay();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            EnsureDiagnosticsOverlay();
#endif
        }

        private void EnsurePrivacyOverlay()
        {
            if (_privacyOverlay != null || portraitViewport == null) return;
            var go = new GameObject("PrivacyConsentOverlay", typeof(RectTransform));
            go.transform.SetParent(portraitViewport, false);
            var rt = go.GetComponent<RectTransform>();
            UiKit.StretchFill(rt);
            _privacyOverlay = go.AddComponent<PrivacyConsentOverlay>();
            _privacyOverlay.Build(rt);
            _privacyOverlay.BindRuntime(this, PrivacyConsent, HandlePrivacyOverlayClosed);
        }

        public bool TryOpenFirstLaunchPrivacyPrompt()
        {
            if (_forceUpdateRequired || PrivacyConsent == null || !PrivacyConsent.NeedsUserDecision)
                return false;
            OpenPrivacyConsentPrompt();
            return true;
        }

        public void OpenPrivacyConsentPrompt()
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            EnsurePrivacyOverlay();
            _privacyOverlay?.Open();
        }

        public void SetAnalyticsConsentFromUi(bool granted, bool showToast = true)
        {
            if (PrivacyConsent == null) return;
            PrivacyConsent.SetAnalyticsConsent(granted, logAppOpen: !SuppressLiveServicesForTests);
            if (showToast)
            {
                ShowToast(granted
                    ? "Gameplay analytics turned on."
                    : "Gameplay analytics turned off.");
            }
        }

        private void HandlePrivacyOverlayClosed()
        {
            InitializeMobileAdsWithConsentIfNeeded();
            bool openWelcome = _pendingWelcomeAuthAfterPrivacy;
            _pendingWelcomeAuthAfterPrivacy = false;
            if (openWelcome && !_forceUpdateRequired && Auth != null && !Auth.IsSignedIn && Auth.NeedsWelcomeChoice)
            {
                OpenAuthLogin(isWelcomeMode: true);
            }
        }

        private void InitializeMobileAdsWithConsentIfNeeded()
        {
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
            if (_mobileAdsInitStarted || SuppressLiveServicesForTests || MonetizationConfig == null || AdManager == null) return;
#if UNITY_IOS
            bool allowMobileAds = MonetizationConfig.CanRunRealIosAds(Debug.isDebugBuild);
#else
            bool allowMobileAds = MonetizationConfig.CanRunRealAds(Debug.isDebugBuild);
#endif
            if (!allowMobileAds) return;
            _mobileAdsInitStarted = true;

            var admobSvc = AdMobMediatedAdService.CreateAndInitialize(
                MonetizationConfig,
                () => AdManager != null ? AdManager.NoAds.IsActive : (State != null && State.IsNoAdsActive),
                (canRequestAds, adStorageGranted, adPersonalizationGranted) =>
                {
                    // UMP manages advertising consent ONLY — never mutates independent analytics consent.
                    CloudAnalytics?.ApplyAdConsent(adStorageGranted, adPersonalizationGranted);
                    SyncBannerForCurrentScreen();
                },
                null,
                Debug.isDebugBuild,
                onSdkReady: () =>
                {
                    SyncBannerForCurrentScreen();
                    RefreshAllViews();
                });
            admobSvc.BindAnalytics(AdManager.Analytics);
            Ads = admobSvc;
#endif
        }

        private void EnsureForceUpdateOverlay()
        {
            if (_forceUpdateOverlay != null || portraitViewport == null) return;
            var go = new GameObject("ForceUpdateOverlay", typeof(RectTransform));
            go.transform.SetParent(portraitViewport, false);
            var rt = go.GetComponent<RectTransform>();
            UiKit.StretchFill(rt);
            _forceUpdateOverlay = go.AddComponent<ForceUpdateOverlay>();
            _forceUpdateOverlay.Build(rt);
            _forceUpdateOverlay.BindCallbacks(
                eval => ForceUpdateService.OpenPlayStore(eval?.PlayStoreMarketUrl, eval?.PlayStoreHttpsUrl),
                ForceUpdateService.ExitAppImmediately);
        }

        private void EnsureAuthOverlay()
        {
            if (_authOverlay != null || portraitViewport == null) return;
            var go = new GameObject("AuthLoginOverlay", typeof(RectTransform));
            go.transform.SetParent(portraitViewport, false);
            var rt = go.GetComponent<RectTransform>();
            UiKit.StretchFill(rt);
            _authOverlay = go.AddComponent<AuthLoginOverlay>();
            _authOverlay.Build(rt);
            _authOverlay.BindRuntime(this, Auth);
        }

        public bool IsAdPrivacyOptionsRequired => AdManager != null && AdManager.PrivacyOptionsRequired;

        public void ShowAdPrivacyOptions()
        {
            AdManager?.ShowPrivacyOptionsForm();
        }

        private static bool IsBannerAllowedScreen(ScreenId screenId) =>
            screenId == ScreenId.Lobby || screenId == ScreenId.Inventory || screenId == ScreenId.Shop;

        public void SyncBannerForCurrentScreen()
        {
            AdManager?.SyncBannerForCurrentState();
        }

        public void TryShowInterstitial(string placementId, Action onCompleted = null)
        {
            if (AdManager != null && !_forceUpdateRequired)
            {
                AdManager.TryShowInterstitial(placementId, onCompleted);
                return;
            }
            onCompleted?.Invoke();
        }

        public void TryShowModalExitInterstitial(Action onCompleted = null) =>
            TryShowInterstitial(AdPlacementRegistry.InterPostMatchExit, onCompleted);

        private void WarmupPostMatchInterstitial()
        {
            if (!_forceUpdateRequired)
                AdManager?.WarmupInterstitialForGameplay();
        }

        public void OpenAuthLogin(bool isWelcomeMode = false)
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            EnsureAuthOverlay();
            _authOverlay?.Open(isWelcomeMode);
        }

        public async void StartLinkOrSignInWithGoogle()
        {
            if (_googleLinkInFlight) return;
            EnsureAuthOverlay();
            if (Auth == null) return;
            if (!Auth.IsSignedIn)
            {
                _authOverlay?.Open(isWelcomeMode: false);
                return;
            }
            _googleLinkInFlight = true;
            try
            {
                ShowToast("Opening Google sign-in...");
                var res = await Auth.LinkGuestWithGoogleAsync();
                if (this == null) return;
                if (res.Succeeded)
                {
                    if (!string.IsNullOrWhiteSpace(res.SuggestedDisplayName) &&
                        string.Equals(State.Data.PlayerName, "SUPER PLAYER", StringComparison.OrdinalIgnoreCase))
                        State.SetProfile(res.SuggestedDisplayName, State.Data.AvatarIndex);
                    if (!SuppressLiveServicesForTests)
                        await State.PullAndMergeCloudSaveAsync();
                    ShowToast(res.UserMessage);
                    RefreshAllViews();
                }
                else if (res.AccountAlreadyLinked)
                {
                    _authOverlay?.ShowAccountAlreadyLinkedPrompt(res.PendingGoogleIdToken, res.SuggestedDisplayName, res.Email);
                }
                else
                {
                    ShowToast(res.UserMessage);
                }
            }
            finally
            {
                _googleLinkInFlight = false;
            }
        }

        public void RequestSignOut()
        {
            if (Auth == null) return;
            EnsureAuthOverlay();
            if (Auth.IsGuest)
            {
                _authOverlay?.ShowConfirmSignOutGuestPrompt();
                return;
            }
            if (Auth.SignOut(allowGuestCredentialClear: false))
            {
                ShowToast("Signed out of Google.");
                RefreshAllViews();
                _authOverlay?.Open(isWelcomeMode: true);
            }
        }

        public void RequestDeleteAccount()
        {
            EnsureAuthOverlay();
            _authOverlay?.ShowConfirmDeleteAccountPrompt();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private OnlineDiagnosticsOverlay _diagnosticsOverlay;
        public OnlineDiagnosticsOverlay DiagnosticsOverlay => _diagnosticsOverlay;

        private void EnsureDiagnosticsOverlay()
        {
            if (_diagnosticsOverlay != null || portraitViewport == null) return;
            var go = new GameObject("OnlineDiagnosticsOverlay", typeof(RectTransform));
            go.transform.SetParent(portraitViewport, false);
            var rt = go.GetComponent<RectTransform>();
            UiKit.StretchFill(rt);
            _diagnosticsOverlay = go.AddComponent<OnlineDiagnosticsOverlay>();
            _diagnosticsOverlay.Build(rt, Online);
        }
#endif

        private bool _buttonAdInFlight;

        private void RunWithButtonClickInterstitial(string placementId, Action onProceed)
        {
            if (_buttonAdInFlight) return;
            _buttonAdInFlight = true;
            TryShowInterstitial(placementId, () =>
            {
                _buttonAdInFlight = false;
                if (this == null || _forceUpdateRequired) return;
                onProceed?.Invoke();
            });
        }

        public void OpenOnlineLobby()
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            RunWithButtonClickInterstitial(AdPlacementRegistry.InterModeLaunch, () =>
            {
                EnsureOnlineOverlay();
                _onlineOverlay?.OpenHome();
            });
        }

        public void StartQuickMatchBotFallback(int playerCount)
        {
            _onlineOverlay?.Close();
            if (Modals != null && Modals.ActiveModal != ModalId.None) Modals.Close(true);
            var cfg = new MatchSetupConfig
            {
                Mode = GameMode.VsComputer,
                PlayerCount = Mathf.Clamp(playerCount, 2, 4),
                HumanColor = PlayerColor.Red,
                FeeIndex = 0,
                IsPractice = true
            };
            StartConfiguredMatch(cfg);
            ShowToast("No online players joined yet — playing Free Practice vs AI!");
        }

        public void EnterOnlineLudoMatch(NetworkMatchManager netMgr, PlayerColor localColor)
        {
            _onlineOverlay?.Close();
            if (Modals != null && Modals.ActiveModal != ModalId.None) Modals.Close(true);
            ActiveMatchMode = GameMode.LocalMultiplayer;
            ActiveMatchId = netMgr != null ? netMgr.ActiveMatchId : string.Empty;
            ShowScreenImmediate(ScreenId.Ludo);
            ludoView.StartOnlineMatch(netMgr, localColor);
            RefreshAllViews();
        }

        public void OnOnlineMatchFinished(string matchId, List<MatchRankingEntry> rankings)
        {
            if (ActiveScreen != ScreenId.Ludo) return;
            SetRunState(GameRunState.Ended);
            SfxManager.Instance?.Play(SfxId.Win);
            Transitions.FlashAccent(Palette.GoldBright, 0.5f, 0.25f);
            Analytics?.Track("online_match_completed", matchId, new Dictionary<string, object>
            {
                ["players"] = rankings != null ? rankings.Count : 0,
                ["zero_economy"] = true
            });
            // Friendly online matches never modify coins, wins, or offline streaks
            Modals.OpenVictory(GameMode.LocalMultiplayer, rankings, 0, matchId, isOnlineFriendly: true);
            RefreshAllViews();
        }

        public void OnOnlineMatchAborted(string reason)
        {
            LudoView?.StopMatch();
            EnsureOnlineOverlay();
            if (ActiveScreen == ScreenId.Ludo)
            {
                SetRunState(GameRunState.Ended);
                _onlineOverlay?.ShowAbortModal(reason);
            }
            else
            {
                ShowToast(string.IsNullOrEmpty(reason) ? "Online room closed." : reason);
            }
        }

        private void SetRunState(GameRunState next)
        {
            if (RunState == next) return;
            RunState = next;
            Time.timeScale = next == GameRunState.Paused ? 0f : 1f;
            SfxManager.Instance?.SetPausedMellow(next == GameRunState.Paused);
            OnRunStateChanged?.Invoke(next);
        }

        public void GoScreen(ScreenId screenId)
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            if (Transitions != null && Transitions.IsTransitioning) return;

            bool showNavAd = screenId != ActiveScreen && !IsInGameplayScreen() && IsBannerAllowedScreen(screenId);
            if (showNavAd)
            {
                RunWithButtonClickInterstitial(AdPlacementRegistry.InterMenuNav, () => PerformGoScreen(screenId));
                return;
            }
            PerformGoScreen(screenId);
        }

        private void PerformGoScreen(ScreenId screenId)
        {
            if (Transitions != null && Transitions.IsTransitioning) return;
            if (Modals.ActiveModal != ModalId.None) Modals.Close(true);
            Transitions.CrossFade(() =>
            {
                ShowScreenImmediate(screenId);
                RefreshAllViews();
            });
        }

        public void ShowScreenImmediate(ScreenId screenId)
        {
            Transitions?.CancelTransition();
            ActiveScreen = screenId;
            foreach (var kv in _screens)
                kv.Value.SetActive(kv.Key == screenId);

            if (IsBannerAllowedScreen(screenId))
            {
                SetRunState(GameRunState.Title);
                SfxManager.Instance?.SetMusicTrack(MusicTrack.Lobby);
                SyncBannerForCurrentScreen();
            }
            else
            {
                SetRunState(GameRunState.Playing);
                SfxManager.Instance?.SetMusicTrack(MusicTrack.Gameplay);
                SyncBannerForCurrentScreen();
                WarmupPostMatchInterstitial();
            }

            string authKind = Auth != null ? Auth.AccountKind.ToString() : "None";
            string onlineState = Online != null ? Online.State.ToString() : "Idle";
            CrashDiagnosticsService.SetContext(screenId.ToString(), ActiveMatchMode.ToString(), authKind, onlineState);
        }

        private bool _practiceAutoSelected;

        public MatchSetupConfig SetupConfig => _setupConfig;

        public void OpenSetup(GameMode mode)
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            RunWithButtonClickInterstitial(AdPlacementRegistry.InterModeLaunch, () =>
            {
                _setupConfig.Mode = mode;
                PrepareSetupConfig();
                Modals.OpenMatchSetup(_setupConfig);
            });
        }

        /// <summary>
        /// A player who cannot afford the cheapest paid match is defaulted to Free Practice so they are never
        /// stuck. If Practice was only auto-selected and they can now afford a paid match, it is switched back.
        /// A Practice choice the player made manually is always left alone.
        /// </summary>
        private void PrepareSetupConfig()
        {
            bool canAffordPaid = State.Data.Coins >= GameCatalog.MinimumEntryFee;
            if (!canAffordPaid && !_setupConfig.IsPractice)
            {
                _setupConfig.IsPractice = true;
                _practiceAutoSelected = true;
            }
            else if (canAffordPaid && _practiceAutoSelected)
            {
                _setupConfig.IsPractice = false;
                _practiceAutoSelected = false;
            }
        }

        /// <summary>Called by the setup modal when the player changes the fee by hand.</summary>
        public void NotifySetupFeeChangedManually() => _practiceAutoSelected = false;

        public void OpenModal(ModalId id)
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            if (IsLiveOpsModal(id) && State != null && !State.LiveOpsEnabled)
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Live events are currently unavailable.");
                return;
            }
            if (id == ModalId.RewardRush && !IsAdsEnabled)
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Reward videos are not active in Free Play mode.");
                return;
            }
            if (id == ModalId.RenewNoAds && !IsAdsEnabled && !IsIapEnabled)
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Store offers are not active in Free Play mode.");
                return;
            }
            if (id == ModalId.DiwaliSpecial && !IsAdsEnabled && !IsIapEnabled)
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Store offers are not active in Free Play mode.");
                return;
            }
            if (id == ModalId.CoinOffer && !IsAdsEnabled && !IsIapEnabled)
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Store offers are not active in Free Play mode.");
                return;
            }

            // Trigger a policy-governed Interstitial on non-rewarded menu popup opens only —
            // never before Rewarded-focused modals (RewardRush, ChristmasSale, RenewNoAds, CoinOffer)
            // and never during active gameplay (Pause/Settings) or internal modal-to-modal navigation.
            bool isRewardedFocusedModal =
                id == ModalId.RewardRush ||
                id == ModalId.DiwaliSpecial ||
                id == ModalId.RenewNoAds ||
                id == ModalId.CoinOffer;

            bool shouldShowOpenAd =
                !IsInGameplayScreen() &&
                (Modals == null || Modals.ActiveModal == ModalId.None) &&
                !isRewardedFocusedModal &&
                id != ModalId.PrivacyLegal &&
                id != ModalId.LanguagePicker &&
                id != ModalId.Settings &&
                id != ModalId.Profile;

            if (shouldShowOpenAd)
            {
                RunWithButtonClickInterstitial(AdPlacementRegistry.InterPopupOpen, () => OpenModalCore(id));
                return;
            }
            OpenModalCore(id);
        }

        private void OpenModalCore(ModalId id)
        {
            switch (id)
            {
                case ModalId.MatchSetup:    PrepareSetupConfig(); Modals.OpenMatchSetup(_setupConfig); break;
                case ModalId.RewardRush:    Modals.OpenRewardRush(); break;
                case ModalId.DailyRewards:  Modals.OpenDailyRewards(); break;
                case ModalId.DiwaliSpecial: Modals.OpenDiwaliSpecial(); break;
                case ModalId.RenewNoAds:    Modals.OpenRenewNoAds(); break;
                case ModalId.FacebookGroup: Modals.OpenFacebookGroup(); break;
                case ModalId.CoinOffer:     Modals.OpenCoinOffer(); break;
                case ModalId.DailySpin:     Modals.OpenDailySpin(); break;
                case ModalId.Profile:       Modals.OpenProfile(); break;
                case ModalId.Settings:       OpenPauseSettings(); break;
                case ModalId.PrivacyLegal:   Modals.OpenPrivacyLegal(); break;
                case ModalId.LanguagePicker: Modals.OpenLanguagePicker(IsInGameplayScreen()); break;
            }
        }

        public void OpenPauseSettings()
        {
            bool inMatch = IsInGameplayScreen();
            bool isOnline = inMatch && ludoView != null && ludoView.IsOnlineMatch;
            if (inMatch && !isOnline) SetRunState(GameRunState.Paused);
            Modals.OpenSettings(inMatch);
        }

        public void OnModalClosed()
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            if (RunState == GameRunState.Paused && IsInGameplayScreen())
                SetRunState(GameRunState.Playing);
            RefreshAllViews();
        }

        public void OpenItemPreview(bool isDice, string id)
        {
            Modals.OpenItemPreview(isDice, id);
        }

        public void StartConfiguredMatch(MatchSetupConfig cfg)
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            if (Transitions != null && Transitions.IsTransitioning) return;

            int fee = cfg.EntryFee;
            if (!Transactions.BeginMatchEntry(cfg.Mode, cfg.PlayerCount, fee, out var tx, out string err, null, cfg.IsPractice))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                string fallback = IsAdsEnabled
                    ? "Not enough coins! Tap GET +500 or lower Entry Fee."
                    : "Not enough coins! Lower Entry Fee or try Free Practice.";
                ShowToast(err ?? fallback);
                return;
            }

            ActiveMatchMode = cfg.Mode;
            ActiveMatchId = tx.MatchId;
            Modals.Close(true);

            var capturedCfg = new MatchSetupConfig
            {
                Mode = cfg.Mode,
                PlayerCount = cfg.PlayerCount,
                HumanColor = cfg.HumanColor,
                FeeIndex = cfg.FeeIndex,
                SkinOffset = cfg.SkinOffset,
                IsPractice = cfg.IsPractice,
                SnakeVsAi = cfg.SnakeVsAi
            };

            Transitions.CrossFade(() =>
            {
                Transactions.MarkMatchActive(tx.MatchId);
                if (capturedCfg.Mode == GameMode.SnakeLadder)
                {
                    ShowScreenImmediate(ScreenId.SnakeLadder);
                    SnakeView.StartMatch(capturedCfg.PlayerCount, capturedCfg.SnakeVsAi, fee, capturedCfg.HumanColor, tx.MatchId, null, capturedCfg.IsPractice);
                }
                else
                {
                    ShowScreenImmediate(ScreenId.Ludo);
                    LudoView.StartMatch(capturedCfg, tx.MatchId);
                }
                PersistActiveMatchSnapshot();
                Analytics.Track("match_started", tx.MatchId, new Dictionary<string, object>
                {
                    ["mode"] = capturedCfg.Mode.ToString(),
                    ["players"] = capturedCfg.PlayerCount,
                    ["entry_fee"] = fee,
                    ["practice"] = capturedCfg.IsPractice
                });
                if (capturedCfg.IsPractice)
                    ShowToast("Practice match: no coins won or lost.");
                RefreshAllViews();
            }, blockInput: true);
        }

        public void QuickStartLudo(int players = 4, GameMode mode = GameMode.VsComputer)
        {
            var cfg = new MatchSetupConfig
            {
                Mode = mode,
                PlayerCount = players,
                HumanColor = PlayerColor.Red,
                FeeIndex = 0
            };
            if (!Transactions.BeginMatchEntry(mode, players, 0, out var tx, out _)) return;
            Transactions.MarkMatchActive(tx.MatchId);
            ActiveMatchMode = mode;
            ActiveMatchId = tx.MatchId;
            Modals.Close(true);
            ShowScreenImmediate(ScreenId.Ludo);
            LudoView.StartMatch(cfg, tx.MatchId);
            PersistActiveMatchSnapshot();
            RefreshAllViews();
        }

        public void QuickStartSnake(int players = 2)
        {
            if (!Transactions.BeginMatchEntry(GameMode.SnakeLadder, players, 0, out var tx, out _)) return;
            Transactions.MarkMatchActive(tx.MatchId);
            ActiveMatchMode = GameMode.SnakeLadder;
            ActiveMatchId = tx.MatchId;
            Modals.Close(true);
            ShowScreenImmediate(ScreenId.SnakeLadder);
            SnakeView.StartMatch(players, true, 0, PlayerColor.Red, tx.MatchId);
            PersistActiveMatchSnapshot();
            RefreshAllViews();
        }

        /// <summary>
        /// Rematch / Restart safely charges EntryFee through MatchTransactionManager before starting a fresh
        /// MatchId — eliminating the free-coin rematch exploit while keeping UI buttons identical.
        /// </summary>
        public void RestartActiveMatch()
        {
            if (_forceUpdateRequired) { _forceUpdateOverlay?.EnsureOnTop(); return; }
            if (Transitions != null && Transitions.IsTransitioning) return;

            bool wasPostMatchRematch = RunState == GameRunState.Ended;

            // Mark any still-running match abandoned before opening a fresh paid match
            if (!string.IsNullOrEmpty(ActiveMatchId))
            {
                Transactions.MarkMatchAbandoned(ActiveMatchId);
                Recovery.Clear();
            }

            if (wasPostMatchRematch)
            {
                TryShowInterstitial(AdPlacementRegistry.InterPostMatchRematch, () => BeginRestartedMatchCore());
                return;
            }

            BeginRestartedMatchCore();
        }

        private void BeginRestartedMatchCore()
        {
            if (this == null || _forceUpdateRequired) return;

            if (ActiveMatchMode == GameMode.SnakeLadder)
            {
                int players = SnakeView.Engine.LastPlayerCount;
                int fee = SnakeView.Engine.LastEntryFee;
                bool vsAi = SnakeView.Engine.LastVsAi;
                var hCol = SnakeView.Engine.LastHumanColor;
                bool practice = SnakeView.Engine.LastIsPractice;

                if (!Transactions.BeginMatchEntry(GameMode.SnakeLadder, players, fee, out var tx, out string err, null, practice))
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(err ?? "Not enough coins for rematch!");
                    LeaveActiveMatchToLobby();
                    return;
                }

                Transactions.MarkMatchActive(tx.MatchId);
                ActiveMatchId = tx.MatchId;
                SetRunState(GameRunState.Playing);
                ShowScreenImmediate(ScreenId.SnakeLadder);
                SnakeView.StartMatch(players, vsAi, fee, hCol, tx.MatchId, null, practice);
            }
            else
            {
                var cfg = LudoView.Engine.LastConfig ?? _setupConfig;
                int fee = cfg.EntryFee;
                if (!Transactions.BeginMatchEntry(cfg.Mode, cfg.PlayerCount, fee, out var tx, out string err, null, cfg.IsPractice))
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(err ?? "Not enough coins for rematch!");
                    LeaveActiveMatchToLobby();
                    return;
                }

                Transactions.MarkMatchActive(tx.MatchId);
                ActiveMatchId = tx.MatchId;
                SetRunState(GameRunState.Playing);
                ShowScreenImmediate(ScreenId.Ludo);
                LudoView.StartMatch(cfg, tx.MatchId);
            }

            PersistActiveMatchSnapshot();
            RefreshAllViews();
        }

        public void LeaveActiveMatchToLobby()
        {
            bool wasOnline = LudoView != null && LudoView.IsOnlineMatch;
            if (wasOnline)
            {
                ActiveMatchId = string.Empty;
                _onlineOverlay?.Close();
                _ = Online?.LeaveOnlineAsync();
            }
            else if (!string.IsNullOrEmpty(ActiveMatchId))
            {
                Transactions.MarkMatchAbandoned(ActiveMatchId);
                Analytics.Track("match_abandoned", ActiveMatchId);
                ActiveMatchId = string.Empty;
            }
            Recovery.Clear();
            LudoView.StopMatch();
            SnakeView.StopMatch();
            SetRunState(GameRunState.Title);
            TryShowInterstitial(AdPlacementRegistry.InterPostMatchExit, () =>
            {
                if (this != null) GoScreen(ScreenId.Lobby);
            });
        }

        public void OnMatchFinished(string matchId, GameMode mode, List<MatchRankingEntry> rankings)
        {
            string resolvedId = !string.IsNullOrEmpty(matchId) ? matchId : ActiveMatchId;
            SetRunState(GameRunState.Ended);
            Recovery.Clear();

            bool localOwnerWon = rankings != null && rankings.Count > 0 && rankings[0].IsLocalOwner;
            int awardedPrize = 0;

            if (!string.IsNullOrEmpty(resolvedId))
            {
                // Idempotent settlement: returns false if OnMatchFinished is accidentally invoked twice!
                if (!Transactions.SettleMatch(resolvedId, localOwnerWon, out awardedPrize))
                {
                    Debug.LogWarning($"[LudoVibe] Duplicate or unknown match settlement ignored for MatchId={resolvedId}");
                    return;
                }
            }

            if (ActiveMatchId == resolvedId) ActiveMatchId = string.Empty;

            SfxManager.Instance?.Play(SfxId.Win);
            Transitions.FlashAccent(Palette.GoldBright, 0.5f, 0.25f);
            Analytics.Track("match_completed", resolvedId, new Dictionary<string, object>
            {
                ["mode"] = mode.ToString(),
                ["local_owner_won"] = localOwnerWon,
                ["awarded_coins"] = awardedPrize
            });
            Modals.OpenVictory(mode, rankings, awardedPrize, resolvedId);
            RefreshAllViews();
        }

        // Backward-compatible overload (ignores client-supplied humanPrize and delegates to idempotent settlement)
        public void OnMatchFinished(GameMode mode, List<MatchRankingEntry> rankings, int _ignoredClientPrize)
        {
            OnMatchFinished(ActiveMatchId, mode, rankings);
        }

        public void GrantCoins(int amount, string toastMsg, string idempotencyTxId = null)
        {
            State.AddCoins(amount, idempotencyTxId);
            SfxManager.Instance?.Play(SfxId.Coin);
            if (!string.IsNullOrEmpty(toastMsg)) ShowToast(toastMsg);
            RefreshAllViews();
        }

        public void BuyPack(string packName, int coins, int noAdsDays, string congratsLabel)
        {
            if (Iap == null || !Iap.IsStoreAvailable)
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("In-app purchases are currently unavailable.");
                return;
            }

            Iap.PurchaseProductVerified(packName, res =>
            {
                if (!res.Succeeded || string.IsNullOrEmpty(res.VerifiedReceiptId))
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(res.FailureReason) ? "Purchase cancelled or unavailable." : res.FailureReason);
                    return;
                }
                string txId = res.VerifiedReceiptId;
                if (coins > 0) State.AddCoins(coins, $"{txId}_coins");
                if (noAdsDays > 0)
                {
                    AdManager.NoAds.GrantHours(noAdsDays * 24.0, "iap_pack", $"{txId}_noads");
                }
                Analytics.Track("iap_completed", txId, new Dictionary<string, object>
                {
                    ["pack"] = packName,
                    ["coins"] = coins,
                    ["no_ads_days"] = noAdsDays
                });
                RefreshAllViews();
                Modals.OpenCongrats("YOU PURCHASED", congratsLabel, coins <= 0 && noAdsDays > 0);
            });
        }

        public void ClaimMatchSetupBonusCoins(Action onGranted = null)
        {
            if (_matchSetupBonusInFlight) return;
            if (!State.CanClaimMatchSetupBonus(out TimeSpan rem))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast($"Next +500 Bonus ready in {(int)rem.TotalMinutes}m {rem.Seconds:00}s!");
                return;
            }
            if (AdManager == null || !AdManager.IsRewardedReady(AdPlacementRegistry.RewMatchSetup500))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Rewarded ads are currently unavailable.");
                return;
            }

            _matchSetupBonusInFlight = true;
            AdManager.RequestRewarded(AdPlacementRegistry.RewMatchSetup500, outcome =>
            {
                _matchSetupBonusInFlight = false;
                if (!outcome.Verified)
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(outcome.FailureReason) ? "Watch full ad to claim +500 coins." : outcome.FailureReason);
                    return;
                }

                if (!State.TryConsumeMatchSetupBonus(outcome.TransactionId, 500, out string reason))
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(reason ?? "Bonus reward unavailable.");
                    return;
                }

                AdManager.RecordRewardGranted(AdPlacementRegistry.RewMatchSetup500, outcome.Network, "coins_500");
                SfxManager.Instance?.Play(SfxId.Coin);
                ShowToast("+500 Bonus Coins Collected!");
                RefreshAllViews();
                onGranted?.Invoke();
            });
        }

        public void ClaimFreeShopCoins(int amount)
        {
            if (!State.CanClaimFreeShopCoins(out TimeSpan rem))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast($"Next Free Coins ready in {(int)rem.TotalMinutes}m {rem.Seconds:00}s!");
                return;
            }
            if (AdManager == null || !AdManager.IsRewardedReady(AdPlacementRegistry.RewShopFreeCoins))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Rewarded ads are currently unavailable.");
                return;
            }

            AdManager.RequestRewarded(AdPlacementRegistry.RewShopFreeCoins, outcome =>
            {
                if (!outcome.Verified)
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(outcome.FailureReason) ? "Watch full ad to claim coins!" : outcome.FailureReason);
                    return;
                }
                State.MarkFreeShopCoinsClaimedNow();
                State.AddCoins(amount, $"{outcome.TransactionId}_coins");
                AdManager.RecordRewardGranted(AdPlacementRegistry.RewShopFreeCoins, outcome.Network, $"coins_{amount}");
                RefreshAllViews();
                Modals.OpenCongrats("FREE REWARD", $"+{amount:N0} COINS", false, showInterstitialOnCollect: false);
            });
        }

        public const int CoinPack6kRequiredAds = 5;
        public const int CoinPack15kRequiredAds = 10;
        public const int CoinPack50kRequiredAds = 20;
        public const int StarterPackRequiredAds = 15;
        public const int CoinChest50kRequiredAds = 15;
        public const string CoinPack6kProgressKey = "coin_pack_6k";
        public const string CoinPack15kProgressKey = "coin_pack_15k";
        public const string CoinPack50kProgressKey = "coin_pack_50k";
        public const string StarterPackProgressKey = "starter_pack";
        public const string CoinChest50kProgressKey = "coin_chest_50k";

        public void WatchCoinPack6kProgress() =>
            WatchCoinPackTierProgress(CoinPack6kProgressKey, CoinPack6kRequiredAds, 9000, "+9,000 COINS", AdPlacementRegistry.RewShopPack6k);

        public void WatchCoinPack15kProgress() =>
            WatchCoinPackTierProgress(CoinPack15kProgressKey, CoinPack15kRequiredAds, 22500, "+22,500 COINS", AdPlacementRegistry.RewShopPack15k);

        public void WatchCoinPack50kProgress() =>
            WatchCoinPackTierProgress(CoinPack50kProgressKey, CoinPack50kRequiredAds, 75000, "+75,000 COINS", AdPlacementRegistry.RewShopPack50k);

        public void WatchStarterPackProgress()
        {
            if (AdManager == null || !AdManager.IsRewardedReady(AdPlacementRegistry.RewShopStarterPack))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Rewarded ads are currently unavailable.");
                return;
            }

            AdManager.RequestRewarded(AdPlacementRegistry.RewShopStarterPack, outcome =>
            {
                if (!outcome.Verified)
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(outcome.FailureReason) ? "Watch full ad for Starter Pack progress!" : outcome.FailureReason);
                    return;
                }

                int count = State.IncrementAdProgress(StarterPackProgressKey);
                if (count >= StarterPackRequiredAds)
                {
                    State.ResetAdProgress(StarterPackProgressKey);
                    State.AddCoins(20000, $"{outcome.TransactionId}_coins");
                    AdManager.NoAds.GrantHours(72.0, AdPlacementRegistry.RewShopStarterPack, $"{outcome.TransactionId}_noads");
                    AdManager.RecordRewardGranted(AdPlacementRegistry.RewShopStarterPack, outcome.Network, "starter_pack_20k_3d");
                    RefreshAllViews();
                    Modals.OpenCongrats("STARTER PACK UNLOCKED", "20K + 3D NO ADS", false, showInterstitialOnCollect: false);
                }
                else
                {
                    AdManager.RecordRewardGranted(AdPlacementRegistry.RewShopStarterPack, outcome.Network, "starter_pack_step");
                    SfxManager.Instance?.Play(SfxId.Coin);
                    ShowToast($"Starter Pack Progress: {count}/{StarterPackRequiredAds} Ads");
                    RefreshAllViews();
                }
            });
        }

        public void WatchCoinChest50kProgress()
        {
            if (AdManager == null || !AdManager.IsRewardedReady(AdPlacementRegistry.RewShopCoinChest50k))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Rewarded ads are currently unavailable.");
                return;
            }

            AdManager.RequestRewarded(AdPlacementRegistry.RewShopCoinChest50k, outcome =>
            {
                if (!outcome.Verified)
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(outcome.FailureReason) ? "Watch full ad for 50K Chest progress!" : outcome.FailureReason);
                    return;
                }

                int count = State.IncrementAdProgress(CoinChest50kProgressKey);
                if (count >= CoinChest50kRequiredAds)
                {
                    State.ResetAdProgress(CoinChest50kProgressKey);
                    State.AddCoins(50000, $"{outcome.TransactionId}_coins");
                    AdManager.RecordRewardGranted(AdPlacementRegistry.RewShopCoinChest50k, outcome.Network, "coins_50000");
                    RefreshAllViews();
                    Modals.OpenCongrats("CHEST UNLOCKED!", "+50,000 COINS", false, showInterstitialOnCollect: false);
                }
                else
                {
                    AdManager.RecordRewardGranted(AdPlacementRegistry.RewShopCoinChest50k, outcome.Network, "chest_50k_step");
                    SfxManager.Instance?.Play(SfxId.Coin);
                    ShowToast($"50K Chest Progress: {count}/{CoinChest50kRequiredAds} Ads");
                    RefreshAllViews();
                    if (Modals != null && Modals.ActiveModal == ModalId.CoinOffer)
                        Modals.OpenCoinOffer();
                }
            });
        }

        public void WatchCoinPackTierProgress(string progressKey, int requiredAds, int rewardCoins, string rewardLabel, string placement)
        {
            if (AdManager == null || !AdManager.IsRewardedReady(placement))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Rewarded ads are currently unavailable.");
                return;
            }

            AdManager.RequestRewarded(placement, outcome =>
            {
                if (!outcome.Verified)
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(outcome.FailureReason) ? "Watch full ad for Coin Pack progress!" : outcome.FailureReason);
                    return;
                }

                int count = State.IncrementAdProgress(progressKey);
                if (count >= requiredAds)
                {
                    State.ResetAdProgress(progressKey);
                    State.AddCoins(rewardCoins, $"{outcome.TransactionId}_coins");
                    AdManager.RecordRewardGranted(placement, outcome.Network, $"coins_{rewardCoins}");
                    RefreshAllViews();
                    Modals.OpenCongrats("COIN PACK UNLOCKED", rewardLabel, false, showInterstitialOnCollect: false);
                }
                else
                {
                    AdManager.RecordRewardGranted(placement, outcome.Network, "coin_pack_step");
                    SfxManager.Instance?.Play(SfxId.Coin);
                    ShowToast($"Coin Pack Progress: {count}/{requiredAds} Ads");
                    RefreshAllViews();
                }
            });
        }

        public void WatchNoAdsProgress()
        {
            if (AdManager == null || !AdManager.IsRewardedReady(AdPlacementRegistry.RewRemoveAds16h))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Rewarded ads are currently unavailable.");
                return;
            }

            AdManager.RequestRewarded(AdPlacementRegistry.RewRemoveAds16h, outcome =>
            {
                if (!outcome.Verified)
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(outcome.FailureReason) ? "Watch full ad for No-Ads progress!" : outcome.FailureReason);
                    return;
                }

                State.Data.NoAdsAdProgress++;
                if (State.Data.NoAdsAdProgress >= 5)
                {
                    State.Data.NoAdsAdProgress = 0;
                    AdManager.NoAds.GrantHours(16.0, AdPlacementRegistry.RewRemoveAds16h, $"{outcome.TransactionId}_noads");
                    AdManager.RecordRewardGranted(AdPlacementRegistry.RewRemoveAds16h, outcome.Network, "noads_16h");
                    RefreshAllViews();
                    Modals.OpenCongrats("AD FREE UNLOCKED", "16 HOURS NO ADS", true, showInterstitialOnCollect: false);
                }
                else
                {
                    State.Save();
                    AdManager.RecordRewardGranted(AdPlacementRegistry.RewRemoveAds16h, outcome.Network, "noads_16h_step");
                    SfxManager.Instance?.Play(SfxId.Coin);
                    ShowToast($"No-Ads Progress: {State.Data.NoAdsAdProgress}/5 Ads");
                    RefreshAllViews();
                }
            });
        }

        public const int NoAds5DaysRequiredAds = 15;
        public const int NoAds15DaysRequiredAds = 30;
        public const string NoAds5DaysProgressKey = "noads_5d";
        public const string NoAds15DaysProgressKey = "noads_15d";

        public void WatchNoAds5DaysProgress() =>
            WatchNoAdsTierProgress(NoAds5DaysProgressKey, NoAds5DaysRequiredAds, 120.0, "5 DAYS NO ADS", AdPlacementRegistry.RewRemoveAds5d);

        public void WatchNoAds15DaysProgress() =>
            WatchNoAdsTierProgress(NoAds15DaysProgressKey, NoAds15DaysRequiredAds, 360.0, "15 DAYS NO ADS", AdPlacementRegistry.RewRemoveAds15d);

        public void WatchNoAdsTierProgress(string progressKey, int requiredAds, double grantHours, string rewardLabel, string placement)
        {
            if (AdManager == null || !AdManager.IsRewardedReady(placement))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Rewarded ads are currently unavailable.");
                return;
            }

            AdManager.RequestRewarded(placement, outcome =>
            {
                if (!outcome.Verified)
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(outcome.FailureReason) ? "Watch full ad for No-Ads progress!" : outcome.FailureReason);
                    return;
                }

                int count = State.IncrementAdProgress(progressKey);
                if (count >= requiredAds)
                {
                    State.ResetAdProgress(progressKey);
                    AdManager.NoAds.GrantHours(grantHours, placement, $"{outcome.TransactionId}_noads");
                    AdManager.RecordRewardGranted(placement, outcome.Network, $"noads_{grantHours}h");
                    RefreshAllViews();
                    Modals.OpenCongrats("AD FREE UNLOCKED", rewardLabel, true, showInterstitialOnCollect: false);
                }
                else
                {
                    AdManager.RecordRewardGranted(placement, outcome.Network, "noads_step");
                    SfxManager.Instance?.Play(SfxId.Coin);
                    ShowToast($"No-Ads Progress: {count}/{requiredAds} Ads");
                    RefreshAllViews();
                    if (Modals != null && Modals.ActiveModal == ModalId.RenewNoAds)
                        Modals.OpenRenewNoAds();
                }
            });
        }

        public const int ChristmasSaleRequiredAds = 10;
        public const string ChristmasSaleProgressKey = "christmas_sale";

        public void WatchChristmasSaleProgress()
        {
            if (State == null || !State.LiveOpsEnabled)
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Live events are currently unavailable.");
                Modals?.Close(true);
                return;
            }
            if (AdManager == null || !AdManager.IsRewardedReady(AdPlacementRegistry.RewChristmasSale))
            {
                SfxManager.Instance?.Play(SfxId.Invalid);
                ShowToast("Rewarded ads are currently unavailable.");
                return;
            }

            AdManager.RequestRewarded(AdPlacementRegistry.RewChristmasSale, outcome =>
            {
                if (!State.LiveOpsEnabled) { Modals?.Close(true); return; }
                if (!outcome.Verified)
                {
                    SfxManager.Instance?.Play(SfxId.Invalid);
                    ShowToast(string.IsNullOrEmpty(outcome.FailureReason) ? "Watch full ad for Christmas Sale progress!" : outcome.FailureReason);
                    return;
                }

                int count = State.IncrementAdProgress(ChristmasSaleProgressKey);
                if (count >= ChristmasSaleRequiredAds)
                {
                    State.ResetAdProgress(ChristmasSaleProgressKey);
                    if (!State.Data.OwnedTokens.Contains("lantern")) State.Data.OwnedTokens.Add("lantern");
                    if (!State.Data.OwnedTokens.Contains("diya")) State.Data.OwnedTokens.Add("diya");
                    if (!State.Data.OwnedDice.Contains("diwali")) State.Data.OwnedDice.Add("diwali");
                    State.Data.EquippedToken = "diya";
                    State.Data.EquippedDice = "diwali";
                    AdManager.NoAds.GrantHours(72.0, AdPlacementRegistry.RewChristmasSale, $"{outcome.TransactionId}_noads");
                    State.AddCoins(6000, $"{outcome.TransactionId}_coins");
                    AdManager.RecordRewardGranted(AdPlacementRegistry.RewChristmasSale, outcome.Network, "christmas_bundle");
                    RefreshAllViews();
                    Modals.OpenCongrats("CHRISTMAS SALE!", "CHRISTMAS SET + 6,000", false, showInterstitialOnCollect: false);
                }
                else
                {
                    AdManager.RecordRewardGranted(AdPlacementRegistry.RewChristmasSale, outcome.Network, "christmas_step");
                    SfxManager.Instance?.Play(SfxId.Coin);
                    ShowToast($"Christmas Sale Progress: {count}/{ChristmasSaleRequiredAds} Ads");
                    RefreshAllViews();
                    if (Modals != null && Modals.ActiveModal == ModalId.DiwaliSpecial)
                        Modals.OpenDiwaliSpecial();
                }
            });
        }

        public void ToggleSound()
        {
            State.Data.SoundOn = !State.Data.SoundOn;
            State.Save();
            SfxManager.Instance?.ApplySettings(State.Data.SoundOn, State.Data.MusicVolume, State.Data.SfxVolume);
            SfxManager.Instance?.Play(SfxId.Click);
        }

        public void SetMusicVolume(float v)
        {
            State.Data.MusicVolume = Mathf.Clamp01(v);
            SfxManager.Instance?.ApplySettings(State.Data.SoundOn, State.Data.MusicVolume, State.Data.SfxVolume);
            State.Save();
        }

        public void SetSfxVolume(float v)
        {
            State.Data.SfxVolume = Mathf.Clamp01(v);
            SfxManager.Instance?.ApplySettings(State.Data.SoundOn, State.Data.MusicVolume, State.Data.SfxVolume);
            State.Save();
        }

        public void SetArenaTheme(ArenaTheme theme)
        {
            State.SetArenaTheme(theme);
            LudoView.ApplyTheme(theme);
            SfxManager.Instance?.Play(SfxId.Equip);
            ShowToast($"Arena Theme: {theme}");
        }

        public void SetMusicStyle(MusicStyle style)
        {
            State.SetMusicStyle(style);
            SfxManager.Instance?.SetMusicStyle(style, immediate: false);
            SfxManager.Instance?.Play(SfxId.Equip);
            ShowToast($"{LocalizationManager.T("settings.music_style", "Music Theme")}: {LocalizationManager.GetMusicStyleName(style)}");
        }

        public void CycleMusicStyle(int delta)
        {
            int count = 3;
            int next = (((int)State.CurrentMusicStyle + delta) % count + count) % count;
            SetMusicStyle((MusicStyle)next);
        }

        public void SetLanguage(string languageCode)
        {
            var entry = LocalizationManager.FindByCode(languageCode);
            LocalizationManager.SetLanguage(entry.Code, persistPrefs: true, notify: true);
            State.SetLanguageCode(entry.Code);
            SfxManager.Instance?.Play(SfxId.Equip);
            RefreshAllViews();
            ShowToast(LocalizationManager.TF("lang.applied_toast", "Language: {0}", $"{entry.CountryName} - {entry.NativeName}"));
        }

        public void MarkSpinClaimed() => State?.MarkDailySpinClaimedNow();
        public void ShowToast(string msg) => Transitions?.ShowToast(msg);
        public void FlashAccent(Color col) => Transitions?.FlashAccent(col);

        public void RefreshAllViews()
        {
            TimeSpan spinRem = TimeSpan.Zero;
            bool spinReady = State != null && State.CanSpinDailyNow(out spinRem);
            string shortStr = spinReady ? FormatHms(_timerShort) : FormatHms((float)spinRem.TotalSeconds);
            LobbyView?.Refresh(State, shortStr, !spinReady);
            InventoryView?.Refresh(State);
            ShopView?.Refresh(State);
            LudoView?.RefreshVisuals();
            SnakeView?.RefreshVisuals();
        }

        private bool IsInGameplayScreen() => ActiveScreen == ScreenId.Ludo || ActiveScreen == ScreenId.SnakeLadder;

        private static string FormatHms(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{s / 3600:00}:{(s % 3600) / 60:00}:{s % 60:00}";
        }

        private static string FormatLongHms(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{s / 3600:00}h {(s % 3600) / 60:00}m {s % 60:00}s";
        }

        private static string FormatDiwaliHms(float seconds)
        {
            int s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{s / 3600:00}h : {(s % 3600) / 60:00}m : {s % 60:00}s";
        }

        private void Update()
        {
            if (State == null) return;

            // Live countdown timers
            float dt = Time.unscaledDeltaTime;
            Online?.Tick(dt);
            _timerShort  = _timerShort  > 1f ? _timerShort  - dt : 10800f;
            _timerLong   = _timerLong   > 1f ? _timerLong   - dt : 43200f;
            _timerDiwali = _timerDiwali > 1f ? _timerDiwali - dt : 86400f;

            _timerUiAccum += dt;
            if (_timerUiAccum >= 1f)
            {
                _timerUiAccum = 0f;
                if (AdManager != null && AdManager.Tick())
                    RefreshAllViews();
                bool spinReady = State.CanSpinDailyNow(out TimeSpan spinRem);
                string shortStr = spinReady ? FormatHms(_timerShort) : FormatHms((float)spinRem.TotalSeconds);
                if (LobbyView != null) LobbyView.Refresh(State, shortStr, !spinReady);
                bool rrReset = State.RefreshRewardRushWindowIfNeeded(out TimeSpan rrRem);
                if (rrReset && Modals != null && Modals.ActiveModal == ModalId.RewardRush)
                    Modals.OpenRewardRush();
                if (Modals != null) Modals.UpdateTimers(FormatLongHms((float)rrRem.TotalSeconds), FormatDiwaliHms(_timerDiwali));
            }

            // Escape / Android Back via Input System
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                HandleBackPress();
            }
        }

        public void HandleBackPress()
        {
            if (_forceUpdateRequired || (_forceUpdateOverlay != null && _forceUpdateOverlay.IsOpen))
            {
                _forceUpdateOverlay?.HandleBackPress();
                return;
            }
            if (_privacyOverlay != null && _privacyOverlay.IsOpen)
            {
                _privacyOverlay.HandleBackPress();
                return;
            }
            if (_authOverlay != null && _authOverlay.IsOpen)
            {
                _authOverlay.HandleBackPress();
                return;
            }
            if (_onlineOverlay != null && _onlineOverlay.IsOpen)
            {
                _onlineOverlay.HandleBackPress();
                return;
            }
            if (Modals.ActiveModal != ModalId.None)
            {
                if (Modals.ActiveModal == ModalId.Victory) { Modals.Close(true); LeaveActiveMatchToLobby(); }
                else Modals.Close();
                return;
            }
            if (IsInGameplayScreen())
            {
                OpenPauseSettings();
                return;
            }
            if (ActiveScreen != ScreenId.Lobby)
            {
                GoScreen(ScreenId.Lobby);
            }
        }
    }
}
