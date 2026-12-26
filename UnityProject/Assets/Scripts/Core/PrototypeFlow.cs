using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Front-end flow for the mobile prototype: hero selection -> drop map -> match.
    /// It is presentation/input gating only and leaves the existing combat systems intact.
    /// </summary>
    public sealed class PrototypeFlow : MonoBehaviour
    {
        private enum ScreenMode
        {
            MainMenu,
            LevelSelect,
            StageDetail,
            Profile,
            Store,
            Settings,
            HeroSelect,
            WeaponSelect,
            WeaponArmory,
            DropMap,
            Match
        }

        private ScreenMode mode = ScreenMode.MainMenu;
        private string profileNameInput = string.Empty;
        private string playerId = string.Empty;
        private int storeCoins;
        private int selectedProfileCosmetic;
        private int selectedStoreWeaponKind = (int)WeaponController.WeaponKind.AssaultRifle;
        private bool soundEnabled = true;
        private int gfxVersionTapCount;
        private float gfxVersionTapWindowStart;
        private float gfxStatusVisibleUntil;
        private static readonly string[] StoreCosmeticNames =
        {
            "ROYAL PROFILE FRAME",
            "GOLD NAMEPLATE",
            "AZURE BANNER",
            "VOID RIFLE",
            "ALIEN SWORD"
        };
        private static readonly int[] StoreCosmeticPrices = { 0, 250, 350, 450, 400 };
        private PlayerController player;
        private EnemySpawner enemySpawner;
        private MobileInputHub mobileInput;
        private RuntimeCombatHUD combatHud;
        private CameraFollow25D followCamera;
        private Camera activeCamera;
        private Camera androidRuntimeCamera;
        private const float AndroidCameraPitch = 46f;
        private const float AndroidCameraYaw = 30f;
        private const float AndroidCameraDistance = 14.0f;
        private const float AndroidCameraLookHeight = 1.12f;
        private const float AndroidCameraLookAhead = 2.6f;
        private EnemyChase[] minimapEnemies = new EnemyChase[0];
        private PickupItem[] minimapPickups = new PickupItem[0];
        private float nextMinimapRefresh;
        private Vector2 spawnWorld = new Vector2(0f, -4f);
        private bool spawnChosen;
        private int selectedHero;
        private int stageTwoOriginalHero;
        private bool stageTwoShopOpen;
        private float girlRescueNoticeUntil;
        private int stageNumber = 1;
        // 0 = random landing, 1 = manual map landing.
        private int stageTwoLandingMode;
        // 0 = village cluster, 1 = mirrored village, 2 = rotated village.
        private int stageTwoLayoutVariant;
        private bool startingMatch;
        private bool weaponSelectionConfirmedForNextMatch;
        private ScreenMode weaponSelectionReturnMode = ScreenMode.HeroSelect;
        private bool stageTwoLobbyRunning;
        private bool stageTwoLobbyReady;
        private int stageTwoLobbyPlayers = 1;
        private float stageTwoLobbyStartedAt;
        private bool matchInputArmed;
        private bool matchPaused;
        private bool stageThreeResultAcknowledged;
        private float resultOverlayStartTime = -1f;
        private StageTwoVictorySequence stageTwoVictorySequence;
        private StageThreeWorldBuilder stageThreeWorldBuilder;
        private StageFourWorldBuilder stageFourWorldBuilder;
        private bool forceStageOneWorldRebuildForTest;
        private bool stageTestRun;
        private bool stageThreeTransitionInProgress;
        private bool stageThreeEndingPending;
        private bool stageTransitionInProgress;
        private bool pendingSceneResume;
        private bool stageThreePreloadInProgress;
        private string stageThreePreloadStatus = string.Empty;
        private string transitionError = string.Empty;
        private int transitionRetryTargetStage = 1;
        private ScreenMode transitionRetryScreen = ScreenMode.HeroSelect;
        private bool transitionRetryStartsMatch;
        private bool stageChainTest;
        private int savedCampaignStageNumber = 1;
        private int savedCampaignStagePref = 1;
        private int savedStage3Unlocked;
        private int savedStage4Unlocked;
        private int savedStage4Completed;
        private string lobbyNotice = string.Empty;
        private float lobbyNoticeUntil;
        private string startupStatus = string.Empty;
        private GameObject mainCameraRoot;
        private GameObject playerRoot;
        private GameObject mobileInputRoot;
        private GameObject worldBoundsRoot;
        private GameObject gameRoot;
        private GameBootstrap gameBootstrap;
        private Texture2D pixel;
        private Texture2D mapTexture;
        private readonly Texture2D[] stagePreviewTextures = new Texture2D[4];
        private bool stagePreviewLoadAttempted;
        private int selectedLevelStage = 1;
        private static Texture2D heroPortraitDisc;
        private static readonly Color[] HeroPortraitOutfit =
        {
            new Color(0.09f, 0.19f, 0.39f),
            new Color(0.68f, 0.14f, 0.40f),
            new Color(0.10f, 0.35f, 0.40f),
            new Color(0.22f, 0.36f, 0.22f),
            new Color(0.31f, 0.15f, 0.39f),
            new Color(0.42f, 0.31f, 0.12f)
        };
        private static readonly Color[] HeroPortraitHeadwear =
        {
            new Color(0.34f, 0.39f, 0.46f),
            new Color(0.10f, 0.055f, 0.035f),
            new Color(0.13f, 0.18f, 0.17f),
            new Color(0.16f, 0.24f, 0.15f),
            new Color(0.18f, 0.08f, 0.22f),
            new Color(0.48f, 0.39f, 0.22f)
        };
        private GUIStyle titleStyle;
        private GUIStyle headerStyle;
        private GUIStyle bodyStyle;
        private GUIStyle buttonStyle;
        private GUIStyle smallStyle;
        private GUIStyle menuTitleStyle;
        private GUIStyle menuHeaderStyle;
        private GUIStyle menuBodyStyle;
        private GUIStyle menuSmallStyle;
        private GUIStyle menuButtonStyle;
        private GUIStyle objectiveStyle;
        private GUIStyle stageTwoFinalLeaderboardStyle;
        private int stageTwoFinalLeaderboardStyleScreenHeight = -1;
        private int menuStyleScreenHeight = -1;
        private int uiStyleScreenHeight = -1;
        private int suppressMenuButtonClicksFrame = -1;

        // These X/Z centers mirror GameBootstrap.BuildAndroidCityPresentation exactly.
        // Keep the minimap's house marks tied to the actual Android city layout.
        private static readonly Vector2[] AndroidMinimapBuildingPoints =
        {
            new Vector2(-79f, -79f), new Vector2(-55f, -79f), new Vector2(41f, -79f), new Vector2(65f, -79f),
            new Vector2(-79f, -55f), new Vector2(-31f, -55f), new Vector2(17f, -55f), new Vector2(65f, -55f),
            new Vector2(-55f, -31f), new Vector2(-7f, -31f), new Vector2(41f, -31f),
            new Vector2(-79f, -7f), new Vector2(-31f, -7f), new Vector2(41f, -7f), new Vector2(65f, -7f),
            new Vector2(-55f, 17f), new Vector2(-7f, 17f), new Vector2(41f, 17f),
            new Vector2(-79f, 41f), new Vector2(-31f, 41f), new Vector2(17f, 41f), new Vector2(65f, 41f),
            new Vector2(-55f, 65f), new Vector2(-7f, 65f), new Vector2(41f, 65f), new Vector2(65f, 65f),
            new Vector2(-79f, 89f), new Vector2(-31f, 89f), new Vector2(17f, 89f), new Vector2(65f, 89f)
        };

        // Center lines copied from BuildAndroidRoadGrid(): start at -91m, then every 24m.
        private static readonly float[] AndroidMinimapRoadCoordinates =
            { -91f, -67f, -43f, -19f, 5f, 29f, 53f, 77f };

        // Kept aligned with the 3D beacon created in GameBootstrap.
        private static readonly Vector2 AndroidSkyGuideBeaconPoint = new Vector2(5f, 5f);

        private static readonly string[] HeroNames =
        {
            "KING ARDESHIR",
            "ANAHITA",
            "PARS GUARD",
            "ROYAL SCOUT",
            "SILK WARRIOR",
            "DESERT KNIGHT"
        };

        private static readonly WeaponController.WeaponKind[] ArmoryWeapons =
        {
            WeaponController.WeaponKind.LightPistol,
            WeaponController.WeaponKind.AssaultRifle,
            WeaponController.WeaponKind.HeavyMachineGun,
            WeaponController.WeaponKind.Axe,
            WeaponController.WeaponKind.VoidRifle,
            WeaponController.WeaponKind.AlienSword
        };

        private static readonly ModelKind[] ArmoryModels =
        {
            ModelKind.Pistol, ModelKind.AssaultRifle, ModelKind.HeavyMachineGun,
            ModelKind.Axe, ModelKind.VoidRifle, ModelKind.AlienSword
        };

        private static readonly string[] ArmoryNames =
        {
            "PISTOL", "ASSAULT RIFLE", "HEAVY GUN",
            "BATTLE AXE", "VOID RIFLE", "ALIEN SWORD"
        };

        private static readonly string[] ArmoryRoles =
        {
            "SIDEARM", "PRIMARY", "HEAVY",
            "MELEE", "ENERGY", "MELEE"
        };

        private static readonly int[] ArmoryPrices = { 0, 0, 450, 550, 750, 850 };

        private void Awake()
        {
            // Keep scene activation as cheap as possible. Do not touch GUI skin/textures
            // or scan the scene during Awake: this method runs on the critical Unity
            // scene-activation path on Android.
            pendingSceneResume = !string.IsNullOrEmpty(PlayerPrefs.GetString("PW.PendingScreen", string.Empty));
            if (pendingSceneResume)
            {
                startingMatch = true;
                startupStatus = "Restoring next mission...";
            }
            StartupCheckpoint.Set("PrototypeFlowAwake");
            Debug.Log("PERSIA_FLOW: PrototypeFlow Awake");
        }

        private void OnDisable()
        {
            if (stageThreeWorldBuilder != null)
            {
                stageThreeWorldBuilder.OnEndingComplete -= HandleStageThreeEndingComplete;
                stageThreeWorldBuilder.OnBuildFailed -= HandleStageThreeBuildFailed;
            }
        }

        private void Start()
        {
            // Defer all menu initialization by one frame; This lets Unity finish
            // activating the gameplay scene and gives BootLoader a chance to complete
            // its LoadSceneAsync operation before any discovery/UI work runs.
            StartCoroutine(InitializeMenuAfterActivation());
        }

        private IEnumerator InitializeMenuAfterActivation()
        {
            yield return null;

            // IMGUI APIs such as GUI.skin and GUIStyle construction are only valid
            // during OnGUI. OnGUI initializes these lazily before drawing the menu.
            CacheGameplayRoots();

            // Resolve the known dormant roots directly instead of performing several
            // global FindFirstObjectByType(..., Include) scans during scene entry.
            player = playerRoot != null
                ? playerRoot.GetComponent<PlayerController>()
                : null;
            mobileInput = mobileInputRoot != null
                ? mobileInputRoot.GetComponent<MobileInputHub>()
                : null;

            gameBootstrap = gameRoot != null
                ? gameRoot.GetComponent<GameBootstrap>()
                : null;

            enemySpawner = gameRoot != null
                ? gameRoot.GetComponentInChildren<EnemySpawner>(true)
                : null;
            combatHud = gameRoot != null
                ? gameRoot.GetComponentInChildren<RuntimeCombatHUD>(true)
                : null;

            // Do not start procedural world generation while the front-end menu is opening.
            // GameRoot remains dormant until START MATCH so Android can finish scene
            // activation and render the menu without a large main-thread workload.
            GateGameplay(false);
            InitializeLocalProfile();
            selectedHero = Mathf.Clamp(PlayerPrefs.GetInt("PW.SelectedHero", selectedHero), 0, HeroNames.Length - 1);
            string pendingScreen = PlayerPrefs.GetString("PW.PendingScreen", string.Empty);
            if (!string.IsNullOrEmpty(pendingScreen))
            {
                // Scene reload has already activated the new gameplay scene and its
                // roots are dormant. Unload assets only now, then open the saved screen
                // directly so the Android main menu never flashes between missions.
                StartupCheckpoint.Set("PendingScreenSceneActivated_" + pendingScreen);
                AsyncOperation pendingUnload = Resources.UnloadUnusedAssets();
                while (pendingUnload != null && !pendingUnload.isDone) yield return null;
                System.GC.Collect();
                ScreenMode requestedMode;
                mode = System.Enum.TryParse(pendingScreen, out requestedMode)
                    ? requestedMode : ScreenMode.HeroSelect;
                PlayerPrefs.DeleteKey("PW.PendingScreen");
                PlayerPrefs.Save();
                StartupMemoryMonitor.SetLoading(false);
                pendingSceneResume = false;
                startingMatch = false;
                StartupCheckpoint.Set("PendingScreenOpened_" + mode);
                yield break;
            }
#if UNITY_ANDROID
            // Android production path: keep the real front-end interactive.
            // Do NOT auto-start the match. The previous isolation build skipped the
            // hero/drop-map screens and immediately activated the heaviest gameplay
            // systems, which made the app appear to "rush through" the choices.
            selectedHero = 0;
            spawnWorld = new Vector2(0f, -4f);
            spawnChosen = false;
            mode = ScreenMode.MainMenu;
            StartupCheckpoint.Set("PrototypeFlowMenuReady");
            Debug.Log("PERSIA_FLOW: Android menu ready; waiting for player selection");
            yield break;
#else
            StartupCheckpoint.Set("PrototypeFlowMenuReady");
            Debug.Log("PERSIA_FLOW: PrototypeFlow menu initialized");
#endif
        }

        private void CacheGameplayRoots()
        {
            GameObject[] roots = gameObject.scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;
                if (root.name == "Main Camera") mainCameraRoot = root;
                else if (root.name == "Player") playerRoot = root;
                else if (root.name == "MobileInput") mobileInputRoot = root;
                else if (root.name == "WorldBounds") worldBoundsRoot = root;
                else if (root.name == "GameRoot") gameRoot = root;
            }
        }

        private IEnumerator BeginMainGameAfterMenuFrame()
        {
            // One clean frame after scene activation keeps the transition deterministic
            // without showing the old green tactical-map screen on Android.
            yield return null;
            if (this == null || !isActiveAndEnabled)
                yield break;

            if (stageNumber <= 1 || stageNumber == 2)
                mode = ScreenMode.DropMap;
            StartMatch();
        }

        private void Update()
        {
            if (pendingSceneResume) return;
            if (stageThreeEndingPending && !stageThreeTransitionInProgress && !stageTransitionInProgress)
            {
                stageThreeEndingPending = false;
                StartCoroutine(StartStageFourOnNextFrame());
            }
            // During inter-stage cleanup the loading panel owns the screen and all taps are ignored.
            if (stageThreeTransitionInProgress || stageTransitionInProgress)
                return;
            if (!string.IsNullOrEmpty(transitionError))
            {
                HandleTransitionErrorTouches();
                return;
            }

            // Use direct Touch.fingerId input for front-end controls on Android.
            // GUI.Button still draws the visual surface, but must not be the only
            // path that can advance the menu if touch-to-mouse synthesis is missing.
            if (mode == ScreenMode.Match)
            {
                GameSession session = GameSession.Instance;
                if (session != null && session.IsFinished)
                {
                    if (stageNumber == 2 && session.PlayerWon)
                    {
                        // Start evacuation automatically as soon as the final result is ready.
                        // The standings remain visible during the entire ship reveal/boarding/ascent.
                        if (stageTwoVictorySequence == null)
                            StartStageTwoVictorySequence();
                        else if (stageTwoVictorySequence.IsComplete)
                            CompleteStageTwoVictoryTransition();
                    }
                    return;
                }

                CheckStageOneGirlRescue();
                if (HandleDebugStageButtonTouches()) return;
                HandleGfxVersionTouches();
                HandleAndroidPauseTouches();
                return;
            }
            if (mode == ScreenMode.MainMenu || mode == ScreenMode.LevelSelect ||
                mode == ScreenMode.StageDetail || mode == ScreenMode.Profile ||
                mode == ScreenMode.Store || mode == ScreenMode.Settings)
            {
                HandleLobbyTouches();
                return;
            }
            if (mode == ScreenMode.HeroSelect)
            {
                HandleHeroSelectTouches();
                return;
            }
            if (mode == ScreenMode.WeaponSelect)
            {
                HandleWeaponSelectTouches();
                return;
            }
            if (mode == ScreenMode.DropMap)
                HandleDropTouches();
        }

        private void HandleAndroidPauseTouches()
        {
            if (!Application.isMobilePlatform || Input.touchCount <= 0)
                return;

            float scale = GetUiScale();
            float size = 58f * scale;
            Rect safe = GetSafeGuiRect();
            Rect button = new Rect(
                safe.center.x - size * 0.5f,
                safe.y + 14f * scale,
                size,
                size);

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began)
                    continue;

                Vector2 gui = new Vector2(
                    touch.position.x,
                    Screen.height - touch.position.y);
                if (!button.Contains(gui))
                    continue;

                SetMatchPaused(!matchPaused);
                return;
            }
        }

        private void OnGUI()
        {
            EnsureUiInitialized();
            if (mode == ScreenMode.Match)
            {
                if (stageTwoVictorySequence != null && stageTwoVictorySequence.IsRunning)
                {
                    DrawStageTwoCinematicOverlay();
                    return;
                }
                if (stageNumber == 3 && StageThreeWorldBuilder.IsAnyCinematicActive)
                {
                    StageThreeWorldBuilder cinematicBuilder = StageThreeWorldBuilder.Instance;
                    if (cinematicBuilder != null && cinematicBuilder.IsIntroCinematic) DrawStageThreeIntroOverlay();
                    else DrawStageThreeCinematicOverlay();
                    return;
                }
                if (stageNumber == 4 && stageFourWorldBuilder != null && stageFourWorldBuilder.IsCinematic)
                {
                    DrawStageFourIntroOverlay();
                    return;
                }
                if (stageNumber == 4 && StageFourEscapeSequence.IsFinaleActive) return;
                DrawAndroidPresentationHUD();
                DrawGfxVersionLabel();
                if (stageNumber >= 3) DrawStageFourObjective();
                DrawAndroidPauseControl();
                if (stageTestRun || stageChainTest) DrawDebugStageButton();
                if (stageNumber != 3 && stageNumber != 4) DrawGirlRescueNotice();
                if (GameSession.Instance != null && GameSession.Instance.IsFinished)
                {
                    if (resultOverlayStartTime < 0f) resultOverlayStartTime = Time.unscaledTime;
                    DrawAndroidResultOverlay();
                }
                return;
            }
            DrawBackdrop();
            if (stageTwoLobbyRunning) { DrawStageTwoLobbyOverlay(); return; }
            if (startingMatch)
            {
                if (stageTransitionInProgress)
                    startupStatus = "Preparing next mission...";
                else if (stageThreePreloadInProgress && !string.IsNullOrEmpty(stageThreePreloadStatus))
                    startupStatus = stageThreePreloadStatus;
                else if (stageNumber == 3 && stageThreeWorldBuilder != null && !string.IsNullOrEmpty(stageThreeWorldBuilder.BuildStatus))
                    startupStatus = stageThreeWorldBuilder.BuildStatus;
                else if (gameBootstrap != null && gameBootstrap.IsWorldPreparing && !string.IsNullOrEmpty(gameBootstrap.CurrentStage))
                    startupStatus = gameBootstrap.CurrentStage;
                float scale = GetUiScale();
                float width = Mathf.Min(Screen.width - 48f * scale, 760f * scale);
                float height = 170f * scale;
                Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
                Fill(panel, new Color(0.04f, 0.07f, 0.11f, 0.96f));
                Fill(new Rect(panel.x, panel.y, panel.width, 6f * scale), new Color(0.92f, 0.66f, 0.18f, 1f));
                GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 30f * scale, panel.width - 36f * scale, 40f * scale), "PERSIA WAR", headerStyle);
                GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 76f * scale, panel.width - 36f * scale, 30f * scale), startupStatus, bodyStyle);
                GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 116f * scale, panel.width - 36f * scale, 28f * scale), "Preparing battlefield...", smallStyle);
                return;
            }
            if (!string.IsNullOrEmpty(transitionError))
            {
                DrawTransitionErrorPanel();
                return;
            }
            if (mode != ScreenMode.Match)
                DrawMenuBackdrop();
            switch (mode)
            {
                case ScreenMode.MainMenu: DrawMainMenu(); break;
                case ScreenMode.LevelSelect: DrawLevelSelectScreen(); break;
                case ScreenMode.StageDetail: DrawStageDetailScreen(); break;
                case ScreenMode.Profile: DrawProfileScreen(); break;
                case ScreenMode.Store: DrawStoreScreen(); break;
                case ScreenMode.WeaponArmory: DrawWeaponArmory(); break;
                case ScreenMode.Settings: DrawSettingsScreen(); break;
                case ScreenMode.HeroSelect:
                    if (stageNumber >= 2 && stageTwoShopOpen) DrawCharacterShop();
                    else DrawHeroSelect();
                    break;
                case ScreenMode.WeaponSelect: DrawWeaponSelect(); break;
                default: DrawDropMap(); break;
            }
        }
        private void DrawAndroidPresentationHUD()
        {
            float scale = GetUiScale();
            Rect safe = GetSafeGuiRect();
            float margin = 14f * scale;

            // This is the Android HUD actually rendered during a match.
            // Keep live player state here instead of relying on the dormant desktop HUD.
            TargetHealth playerHealth = player != null ? player.Health : null;
            int currentHealth = playerHealth != null ? playerHealth.CurrentHealth : 0;
            int maxHealth = playerHealth != null ? playerHealth.MaxHealth : 0;
            float healthRatio = maxHealth > 0 ? Mathf.Clamp01(currentHealth / (float)maxHealth) : 0f;
            int shieldAmount = player != null ? player.Shield : 0;
            float shieldRatio = Mathf.Clamp01(shieldAmount / 100f);

            WeaponController weapon = player != null ? player.Weapon : null;
            PlayerInventory inventory = player != null ? player.Inventory : null;
            int magazine = weapon != null ? weapon.Magazine : 0;
            int reserveAmmo = weapon != null ? weapon.Reserve : 0;
            int grenades = inventory != null ? inventory.Grenades : 0;
            int wave = enemySpawner != null ? enemySpawner.CurrentWave : 0;
            GameSession session = GameSession.Instance;
            int score = session != null ? session.Score : 0;

            if (Time.unscaledTime >= nextMinimapRefresh)
            {
                nextMinimapRefresh = Time.unscaledTime + 0.40f;
                minimapEnemies = FindObjectsByType<EnemyChase>(FindObjectsSortMode.None);
                minimapPickups = FindObjectsByType<PickupItem>(FindObjectsSortMode.None);
            }

            int survivorCount = player != null && !player.IsDefeated ? 1 : 0;
            for (int i = 0; i < minimapEnemies.Length; i++)
            {
                EnemyChase enemy = minimapEnemies[i];
                if (enemy != null && enemy.gameObject.activeInHierarchy)
                    survivorCount++;
            }

            float leftW = 340f * scale;
            float leftH = 100f * scale;
            Rect left = new Rect(safe.x + margin, safe.y + margin, leftW, leftH);
            Fill(left, new Color(0.03f, 0.06f, 0.08f, 0.90f));
            Fill(new Rect(left.x, left.y, 62f * scale, 62f * scale), new Color(0.94f, 0.62f, 0.18f, 1f));
            GUI.Label(new Rect(left.x + 10f * scale, left.y + 8f * scale, 42f * scale, 42f * scale),
                "P", headerStyle);
            GUI.Label(new Rect(left.x + 72f * scale, left.y + 3f * scale, left.width - 82f * scale, 27f * scale),
                "PERSIA WAR", headerStyle);

            float statusX = left.x + 72f * scale;
            float statusWidth = left.width - 82f * scale;
            GUI.Label(new Rect(statusX, left.y + 31f * scale, statusWidth, 20f * scale),
                "HP  " + currentHealth + " / " + maxHealth, smallStyle);
            DrawStatusBar(
                new Rect(statusX, left.y + 51f * scale, statusWidth, 9f * scale),
                healthRatio,
                new Color(0.25f, 0.90f, 0.36f, 1f));

            GUI.Label(new Rect(statusX, left.y + 63f * scale, statusWidth, 20f * scale),
                "SHIELD  " + shieldAmount + " / 100", smallStyle);
            DrawStatusBar(
                new Rect(statusX, left.y + 84f * scale, statusWidth, 9f * scale),
                shieldRatio,
                new Color(0.30f, 0.66f, 1f, 1f));

            // Preserve the useful ammo/grenade counters without stacking a second
            // player-health panel over this one.
            Rect loadout = new Rect(margin, left.yMax + 6f * scale, leftW, 28f * scale);
            Fill(loadout, new Color(0.03f, 0.06f, 0.08f, 0.86f));
            string weaponSummary = weapon != null
                ? weapon.CurrentWeaponName + " " + Mathf.RoundToInt(weapon.EffectiveRange) + "m"
                : "NO WEAPON";
            GUI.Label(new Rect(loadout.x + 8f * scale, loadout.y, loadout.width - 16f * scale, loadout.height),
                weaponSummary + "  AMMO " + magazine + "/" + reserveAmmo + "  G " + grenades, smallStyle);

            float rightW = 250f * scale;
            Rect right = new Rect(safe.xMax - rightW - margin, safe.y + margin, rightW, 58f * scale);
            Fill(right, new Color(0.03f, 0.06f, 0.08f, 0.88f));
            GUI.Label(new Rect(right.x + 12f * scale, right.y + 6f * scale, right.width - 24f * scale, 22f * scale),
                "SURVIVORS", smallStyle);
            GUI.Label(new Rect(right.x + 12f * scale, right.y + 27f * scale, right.width - 24f * scale, 24f * scale),
                survivorCount.ToString(), headerStyle);

            if (stageNumber <= 2)
            {
            // Tactical minimap remains see-through so the 3D battle stays visible.
            float mapSize = Mathf.Clamp(148f * scale * 1.38f * 1.15f * 1.20f, 180f, 314f);
            Rect map = new Rect(safe.xMax - mapSize - margin, safe.y + 84f * scale, mapSize, mapSize);
            if (stageNumber == 2)
                DrawStageTwoVillageMap(map);
            else
                Fill(map, new Color(0.12f, 0.28f, 0.12f, 0.42f));

            Color frameColor = new Color(0.92f, 0.95f, 0.98f, 0.46f);
            float frame = Mathf.Max(1f, 1.5f * scale);
            Fill(new Rect(map.x, map.y, map.width, frame), frameColor);
            Fill(new Rect(map.x, map.yMax - frame, map.width, frame), frameColor);
            Fill(new Rect(map.x, map.y, frame, map.height), frameColor);
            Fill(new Rect(map.xMax - frame, map.y, frame, map.height), frameColor);

            if (stageNumber == 1)
            {
                if (gameBootstrap == null)
                    gameBootstrap = FindFirstObjectByType<GameBootstrap>(FindObjectsInactive.Include);
                DrawStageOneCityMap(map, gameBootstrap);
            }

            for (int i = 0; i < minimapEnemies.Length; i++)
            {
                EnemyChase enemy = minimapEnemies[i];
                if (enemy == null || !enemy.gameObject.activeInHierarchy)
                    continue;

                Vector3 enemyPosition = enemy.transform.position;
                float mapHalfExtent = stageNumber == 1 ? GetStageOneMapHalfExtent() : 96f;
                if (Mathf.Abs(enemyPosition.x) > mapHalfExtent || Mathf.Abs(enemyPosition.z) > mapHalfExtent)
                    continue;

                Vector2 enemyPoint = stageNumber == 1
                    ? WorldToStageOneMap(new Vector2(enemyPosition.x, enemyPosition.z), map)
                    : WorldToMap(new Vector2(enemyPosition.x, enemyPosition.z), map);
                // The outer marker is twice the old full diameter; a navy center keeps
                // the requested enemy color while the brighter blue rim remains legible.
                enemyPoint.x = Mathf.Clamp(enemyPoint.x, map.x + 7f * scale, map.xMax - 7f * scale);
                enemyPoint.y = Mathf.Clamp(enemyPoint.y, map.y + 7f * scale, map.yMax - 7f * scale);
                DrawCircle(enemyPoint, 7f * scale, new Color(0.22f, 0.56f, 0.98f, 1f));
                DrawCircle(enemyPoint, 5f * scale, new Color(0.035f, 0.075f, 0.24f, 1f));
            }

            // Cyan squares show live collectible pickups/dropped supplies.
            for (int i = 0; i < minimapPickups.Length; i++)
            {
                PickupItem pickup = minimapPickups[i];
                if (pickup == null || !pickup.gameObject.activeInHierarchy)
                    continue;
                Vector3 pickupPosition = pickup.transform.position;
                float mapHalfExtent = stageNumber == 1 ? GetStageOneMapHalfExtent() : 96f;
                if (Mathf.Abs(pickupPosition.x) > mapHalfExtent || Mathf.Abs(pickupPosition.z) > mapHalfExtent)
                    continue;

                Vector2 pickupPoint = stageNumber == 1
                    ? WorldToStageOneMap(new Vector2(pickupPosition.x, pickupPosition.z), map)
                    : WorldToMap(new Vector2(pickupPosition.x, pickupPosition.z), map);
                float markerSize = 5f * scale;
                Fill(new Rect(pickupPoint.x - markerSize * 0.5f,
                    pickupPoint.y - markerSize * 0.5f, markerSize, markerSize),
                    new Color(0.20f, 0.95f, 1f, 1f));
            }

            if (stageNumber < 2 && ExtractionBeacon.IsActive)
            {
                Vector3 extractionWorld = ExtractionBeacon.WorldPosition;
                Vector2 extractionPoint = stageNumber == 1
                    ? WorldToStageOneMap(new Vector2(extractionWorld.x, extractionWorld.z), map)
                    : WorldToMap(new Vector2(extractionWorld.x, extractionWorld.z), map);
                DrawCircle(extractionPoint, 12f * scale, new Color(0.08f, 0.48f, 1f, 0.62f));
                DrawCircle(extractionPoint, 5.5f * scale, new Color(0.58f, 0.90f, 1f, 1f));
            }

            Vector2 playerPoint = new Vector2(map.center.x, map.center.y);
            if (player != null)
            {
                Vector3 pos = player.transform.position;
                playerPoint = stageNumber == 1
                    ? WorldToStageOneMap(new Vector2(pos.x, pos.z), map)
                    : WorldToMap(new Vector2(pos.x, pos.z), map);
            }
            DrawCircle(playerPoint, 6.5f * scale, new Color(0.95f, 0.86f, 0.20f, 1f));
            GUI.Label(new Rect(map.x + 7f * scale, map.y + 5f * scale, map.width - 12f * scale, 22f * scale),
                (stageNumber == 2 ? "VILLAGE  •  YOU  •  ALIENS" : "N ↑   MAP   P:YOU   E:ENEMY"), smallStyle);

            Rect legend = new Rect(
                map.x + 4f * scale,
                map.yMax - 27f * scale,
                map.width - 8f * scale,
                22f * scale);
            Fill(legend, new Color(0.02f, 0.035f, 0.055f, 0.84f));
            DrawCircle(new Vector2(legend.x + 10f * scale, legend.center.y),
                3f * scale, new Color(0.20f, 0.95f, 1f, 1f));
            GUI.Label(new Rect(legend.x + 18f * scale, legend.y, 118f * scale, legend.height),
                "L: LOOT", smallStyle);
            DrawCircle(new Vector2(legend.x + 148f * scale, legend.center.y),
                3.5f * scale, stageNumber >= 2 ? new Color(0.22f, 0.96f, 0.32f, 1f) : new Color(0.20f, 0.58f, 1f, 1f));
            GUI.Label(new Rect(legend.x + 157f * scale, legend.y, legend.width - 162f * scale, legend.height),
                stageNumber >= 2 ? "A: ALIEN" : "B: BEACON", smallStyle);

            Rect counters = new Rect(
                Screen.width - rightW - margin,
                map.yMax + 7f * scale,
                rightW,
                30f * scale);
            Fill(counters, new Color(0.03f, 0.06f, 0.08f, 0.86f));
            StageTwoArenaManager arenaManager = stageNumber >= 2 ? GetComponent<StageTwoArenaManager>() : null;
            string counterText = stageNumber >= 3
                ? "HOSTILES  " + (stageNumber == 3
                    ? (stageThreeWorldBuilder != null ? stageThreeWorldBuilder.RemainingHostiles : 0)
                    : (stageFourWorldBuilder != null ? stageFourWorldBuilder.RemainingHostiles : 0))
                : stageNumber == 2
                    ? "WAVE " + wave + "/5   KILLS " + (arenaManager != null ? arenaManager.LocalKills : 0)
                    : "WAVE  " + wave + "     SCORE  " + score;
            GUI.Label(new Rect(counters.x + 8f * scale, counters.y, counters.width - 16f * scale, counters.height),
                counterText, smallStyle);

            if (stageNumber == 2 && arenaManager != null)
            {
                // Put the winners/leaderboard panel to the LEFT of the map, not on
                // top of the tactical map markers. Keep it responsive on narrow phones.
                float leaderboardWidth = Mathf.Min(
                    154f * scale,
                    Mathf.Max(96f * scale, map.x - margin - 12f * scale));
                float leaderboardX = Mathf.Max(margin, map.x - leaderboardWidth - 12f * scale);
                Rect leaderboard = new Rect(leaderboardX, map.y + 30f * scale,
                    leaderboardWidth, 82f * scale);
                Fill(leaderboard, new Color(0.015f, 0.035f, 0.045f, 0.78f));
                Fill(new Rect(leaderboard.x, leaderboard.y, 3f * scale, leaderboard.height),
                    new Color(0.25f, 0.95f, 0.45f, 0.95f));
                GUI.Label(new Rect(leaderboard.x + 7f * scale, leaderboard.y + 2f * scale,
                    leaderboard.width - 12f * scale, leaderboard.height - 4f * scale),
                    "TOP 3\\n" + arenaManager.GetLeaderboardText(), smallStyle);
            }

            if (stageNumber < 2 && ExtractionBeacon.IsActive)
            {
                float objectiveWidth = 360f * scale;
                Rect objective = new Rect(
                    (Screen.width - objectiveWidth) * 0.5f,
                    Screen.height - 43f * scale,
                    objectiveWidth,
                    30f * scale);
                Fill(objective, new Color(0.02f, 0.20f, 0.48f, 0.92f));
                GUI.Label(
                    new Rect(objective.x + 8f * scale, objective.y, objective.width - 16f * scale, objective.height),
                    "EXTRACTION ACTIVE  -  REACH THE BLUE BEAM",
                    smallStyle);
            }
        }

            }

        private void DrawStatusBar(Rect rect, float ratio, Color fillColor)
        {
            Fill(rect, new Color(0f, 0f, 0f, 0.82f));
            float inset = Mathf.Min(1.5f, rect.height * 0.2f);
            Rect inner = new Rect(
                rect.x + inset,
                rect.y + inset,
                Mathf.Max(0f, rect.width - inset * 2f),
                Mathf.Max(0f, rect.height - inset * 2f));
            inner.width *= Mathf.Clamp01(ratio);
            Fill(inner, fillColor);
        }

        private void DrawPreviousRunDiagnostic()
        {
#if UNITY_ANDROID
            string previous = StartupCheckpoint.Previous;
            string exception = StartupCheckpoint.LastException;
            if ((string.IsNullOrEmpty(previous) || previous == "none") &&
                (string.IsNullOrEmpty(exception) || exception == "none")) return;

            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width * 0.62f, 470f * scale);
            float height = 174f * scale;
            Rect panel = new Rect(16f * scale,
                Screen.height - height - 12f * scale, width, height);
            Fill(panel, new Color(0.03f, 0.045f, 0.07f, 0.94f));
            Fill(new Rect(panel.x, panel.y, panel.width, 4f * scale), new Color(1f, 0.55f, 0.12f, 1f));
            GUI.Label(new Rect(panel.x + 8f * scale, panel.y + 5f * scale, panel.width - 16f * scale, 20f * scale),
                "LAST RUN", smallStyle);
            GUI.Label(new Rect(panel.x + 8f * scale, panel.y + 27f * scale, panel.width - 16f * scale, 24f * scale),
                "Checkpoint: " + previous, smallStyle);
            string compactException = exception.Length > 58 ? exception.Substring(0, 58) + "…" : exception;
            GUI.Label(new Rect(panel.x + 8f * scale, panel.y + 52f * scale, panel.width - 16f * scale, 24f * scale),
                "Last error: " + compactException, smallStyle);
            GUI.Label(new Rect(panel.x + 8f * scale, panel.y + 77f * scale, panel.width - 16f * scale, 22f * scale),
                "Exit: " + StartupCheckpoint.PreviousExitState, smallStyle);
            GUI.Label(new Rect(panel.x + 8f * scale, panel.y + 99f * scale, panel.width - 16f * scale, 22f * scale),
                StartupCheckpoint.PreviousMemorySummary, smallStyle);
            GUI.Label(new Rect(panel.x + 8f * scale, panel.y + 121f * scale, panel.width - 16f * scale, 22f * scale),
                StartupCheckpoint.PreviousTransitionPeakSummary, smallStyle);
            if (GUI.Button(new Rect(panel.x + 8f * scale, panel.y + 145f * scale,
                panel.width - 16f * scale, 24f * scale), "COPY REPORT"))
            {
                GUIUtility.systemCopyBuffer = StartupCheckpoint.BuildCopyReport();
                StartupCheckpoint.Set("LastRunReportCopied");
            }
#endif
        }

        private float GetUiScale()
        {
            return Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) / 720f, 0.75f, 1.35f);
        }

        private Rect GetSafeGuiRect()
        {
            Rect safe = Screen.safeArea;
            return new Rect(safe.xMin, Screen.height - safe.yMax, safe.width, safe.height);
        }

        private Rect GetHeaderRect()
        {
            Rect safe = GetSafeGuiRect();
            float scale = GetUiScale();
            float margin = 14f * scale;
            return new Rect(safe.x + margin, safe.y + 6f * scale,
                Mathf.Max(0f, safe.width - margin * 2f), 72f * scale);
        }

        private void DrawBackdrop()
        {
            // Bright blue lobby palette inspired by the supplied battle-royale waiting screen.
            Color old = GUI.color;
            GUI.color = new Color(0.14f, 0.49f, 0.70f, 1f);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), pixel);
            GUI.color = old;
            for (int band = 0; band < 8; band++)
            {
                float t = band / 7f;
                Fill(new Rect(0f, band * Screen.height / 8f, Screen.width, Screen.height / 8f + 1f),
                    Color.Lerp(new Color(0.10f, 0.38f, 0.61f, 0.30f),
                               new Color(0.37f, 0.72f, 0.83f, 0.22f), t));
            }
            float scale = GetUiScale();
            Rect header = GetHeaderRect();
            Fill(new Rect(0f, header.y - 6f * scale, Screen.width,
                header.height + 12f * scale), new Color(0.02f, 0.035f, 0.06f, 0.48f));
            GUI.Label(new Rect(header.x, header.y, header.width, 42f * scale), "♛  PERSIA WAR", menuTitleStyle);
            GUI.Label(new Rect(header.x + 2f * scale, header.y + 40f * scale,
                header.width, 26f * scale), "CLASSIC BATTLE ROYALE", menuSmallStyle);
        }

        private void InitializeLocalProfile()
        {
            playerId = PlayerPrefs.GetString("PW.PlayerId", string.Empty);
            if (string.IsNullOrEmpty(playerId))
            {
                playerId = System.Guid.NewGuid().ToString("N").Substring(0, 12).ToUpperInvariant();
                PlayerPrefs.SetString("PW.PlayerId", playerId);
            }

            // CampaignStage is the authoritative progression checkpoint. Unlock flags
            // only describe availability; using them to overwrite the checkpoint can
            // skip earlier stages after relaunch or after a test-stage run.
            stageNumber = Mathf.Clamp(PlayerPrefs.GetInt("PW.CampaignStage", 1), 1, 5);
            if (PlayerPrefs.GetInt("PW.Stage4Completed", 0) != 0) stageNumber = 5;
            profileNameInput = PlayerPrefs.GetString("PW.PlayerName", string.Empty);
            if (string.IsNullOrWhiteSpace(profileNameInput))
                profileNameInput = "Persian Warrior";

            storeCoins = PlayerPrefs.GetInt("PW.StoreCoins", 500);
            selectedProfileCosmetic = PlayerPrefs.GetInt("PW.ProfileCosmetic", 0);
            selectedStoreWeaponKind = PlayerPrefs.GetInt("PW.SelectedWeaponKind", (int)WeaponController.WeaponKind.AssaultRifle);
            if (!IsArmoryWeaponOwned(GetArmoryIndex((WeaponController.WeaponKind)selectedStoreWeaponKind)))
                selectedStoreWeaponKind = (int)WeaponController.WeaponKind.AssaultRifle;
            soundEnabled = PlayerPrefs.GetInt("PW.SoundEnabled", 1) != 0;
            AudioListener.volume = soundEnabled ? 1f : 0f;
            if (!PlayerPrefs.HasKey("PW.CosmeticOwned.0"))
                PlayerPrefs.SetInt("PW.CosmeticOwned.0", 1);
            PlayerPrefs.Save();
        }

        private Rect GetLobbyButtonRect(int index)
        {
            float scale = GetUiScale();
            bool portrait = Screen.height > Screen.width;
            const int buttonCount = 6;
            float width = portrait
                ? Mathf.Min(Screen.width * 0.88f, 560f * scale)
                : Mathf.Min(Screen.width * 0.37f, 520f * scale);
            float gap = Mathf.Min(8f * scale, portrait ? 10f : 7f);
            float reservedTop = portrait ? Screen.height * 0.315f : 76f * scale;
            float reservedBottom = 42f * scale;
            float heightLimit = Mathf.Max(30f,
                (Screen.height - reservedTop - reservedBottom - gap * (buttonCount - 1)) / buttonCount);
            float height = Mathf.Min(56f * scale, heightLimit);
            float totalHeight = height * buttonCount + gap * (buttonCount - 1);
            float top = portrait
                ? reservedTop
                : Mathf.Max(54f * scale, (Screen.height - totalHeight) * 0.47f);
            float left = portrait
                ? (Screen.width - width) * 0.5f
                : Mathf.Min(Screen.width - width - 18f, Mathf.Max(Screen.width * 0.52f, Screen.width - width - 28f));
            return new Rect(left, top + index * (height + gap), width, height);
        }

        private Rect GetLobbyBackRect()
        {
            float scale = GetUiScale();
            float width = Mathf.Min(300f * scale, Screen.width - 36f);
            return new Rect((Screen.width - width) * 0.5f, Screen.height - 86f * scale, width, 54f * scale);
        }

        private void HandleLobbyTouches()
        {
            if (!Application.isMobilePlatform || Input.touchCount <= 0)
                return;

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began)
                    continue;

                Vector2 point = new Vector2(touch.position.x, Screen.height - touch.position.y);
                if (mode == ScreenMode.MainMenu)
                {
                    // Native touch hit-testing mirrors the five visible command-menu actions.
                    for (int button = 0; button < 6; button++)
                    {
                        if (!GetLobbyButtonRect(button).Contains(point)) continue;
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        ActivateLobbyButton(button);
                        return;
                    }
                }
                else if (mode == ScreenMode.LevelSelect)
                {
                    if (GetLevelSelectBackRect().Contains(point))
                    {
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        mode = ScreenMode.MainMenu;
                        return;
                    }
                    for (int stage = 0; stage < 4; stage++)
                    {
                        if (!GetStageCardRect(stage).Contains(point)) continue;
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        selectedLevelStage = stage + 1;
                        mode = ScreenMode.StageDetail;
                        return;
                    }
                    return;
                }
                else if (mode == ScreenMode.StageDetail)
                {
                    if (GetStageDetailBackRect().Contains(point))
                    {
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        mode = ScreenMode.LevelSelect;
                        return;
                    }
                    if (GetStageDetailPlayRect().Contains(point))
                    {
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        StartSelectedCampaignStage();
                        return;
                    }
                    return;
                }
                else if (mode == ScreenMode.WeaponArmory)
                {
                    if (GetLobbyBackRect().Contains(point))
                    {
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        ModelPreview.ReleaseAll();
                        mode = ScreenMode.MainMenu;
                        return;
                    }
                    for (int weapon = 0; weapon < ArmoryWeapons.Length; weapon++)
                    {
                        if (!GetWeaponArmoryActionRect(weapon).Contains(point)) continue;
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        PurchaseOrEquipArmoryWeapon(weapon);
                        return;
                    }
                }
                else if (GetLobbyBackRect().Contains(point))
                {
                    suppressMenuButtonClicksFrame = Time.frameCount;
                    if (mode == ScreenMode.Profile)
                        SaveProfileAndContinue();
                    else
                        mode = ScreenMode.MainMenu;
                    return;
                }

                if (mode == ScreenMode.Store)
                {
                    for (int item = 0; item < StoreCosmeticNames.Length; item++)
                    {
                        if (!GetStoreActionRect(item).Contains(point)) continue;
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        PurchaseOrEquipCosmetic(item);
                        return;
                    }
                }
                else if (mode == ScreenMode.Settings && GetSettingsQualityRect().Contains(point))
                {
                    suppressMenuButtonClicksFrame = Time.frameCount;
                    CycleGraphicsQuality();
                    return;
                }
                else if (mode == ScreenMode.Settings && GetSettingsSoundRect().Contains(point))
                {
                    suppressMenuButtonClicksFrame = Time.frameCount;
                    soundEnabled = !soundEnabled;
                    PlayerPrefs.SetInt("PW.SoundEnabled", soundEnabled ? 1 : 0);
                    AudioListener.volume = soundEnabled ? 1f : 0f;
                    PlayerPrefs.Save();
                    return;
                }
                else if (mode == ScreenMode.Settings && GetSettingsViolenceRect().Contains(point))
                {
                    suppressMenuButtonClicksFrame = Time.frameCount;
                    CycleViolenceLevel();
                    return;
                }
                else if (mode == ScreenMode.Match && GetGfxVersionRect().Contains(point))
                {
                    RegisterGfxVersionTap();
                    return;
                }
            }
        }

        private void DrawMenuBackdrop()
        {
            float scale = GetUiScale();
            Rect screen = new Rect(0f, 0f, Screen.width, Screen.height);
            Fill(screen, new Color(0.012f, 0.035f, 0.060f, 1f));

            // Restrained navy/teal panels and a narrow warm-metal horizon create
            // a consistent command-centre identity across every lobby screen.
            Fill(new Rect(0f, 0f, Screen.width, Screen.height * 0.16f),
                new Color(0.035f, 0.105f, 0.16f, 0.92f));
            Fill(new Rect(0f, Screen.height * 0.16f, Screen.width, 2f * scale),
                new Color(0.80f, 0.59f, 0.25f, 0.85f));
            Fill(new Rect(0f, Screen.height * 0.16f + 2f * scale,
                Screen.width, Screen.height * 0.003f),
                new Color(0.20f, 0.62f, 0.76f, 0.24f));

            float sideWidth = Mathf.Max(10f * scale, Screen.width * 0.018f);
            Fill(new Rect(0f, Screen.height * 0.16f, sideWidth, Screen.height * 0.72f),
                new Color(0.10f, 0.34f, 0.48f, 0.12f));
            Fill(new Rect(Screen.width - sideWidth, Screen.height * 0.16f,
                sideWidth, Screen.height * 0.72f), new Color(0.10f, 0.34f, 0.48f, 0.12f));

            float footerY = Screen.height * 0.88f;
            Fill(new Rect(0f, footerY, Screen.width, Screen.height - footerY),
                new Color(0.018f, 0.055f, 0.085f, 0.94f));
            Fill(new Rect(Screen.width * 0.08f, footerY,
                Screen.width * 0.84f, 1.5f * scale),
                new Color(0.24f, 0.62f, 0.72f, 0.42f));
        }

        private void DrawMainMenu()
        {
            string displayName = PlayerPrefs.GetString("PW.PlayerName", "Persian Warrior");
            int coins = PlayerPrefs.GetInt("PW.StoreCoins", 500);
            bool portrait = Screen.height > Screen.width;
            Rect card = portrait
                ? new Rect(Screen.width * 0.06f, Screen.height * 0.075f, Screen.width * 0.88f, Screen.height * 0.205f)
                : new Rect(Screen.width * 0.07f, Screen.height * 0.19f, Screen.width * 0.28f, Screen.height * 0.60f);
            Fill(card, new Color(0.025f, 0.055f, 0.085f, 0.91f));
            Fill(new Rect(card.x, card.y, 5f, card.height), new Color(0.95f, 0.69f, 0.20f, 1f));

            if (portrait)
            {
                GUI.Label(new Rect(card.x + 14f, card.y + 8f, card.width - 28f, 30f), "PERSIA WAR  •  FIELD COMMAND", menuHeaderStyle);
                GUI.Label(new Rect(card.x + 14f, card.y + 43f, card.width - 28f, 36f), displayName, menuBodyStyle);
                GUI.Label(new Rect(card.x + 14f, card.y + 82f, card.width - 28f, 30f),
                    "STAGE " + Mathf.Clamp(stageNumber, 1, 4) + "     •     " + coins + " COINS", menuSmallStyle);
                GUI.Label(new Rect(card.x + 14f, card.y + 112f, card.width - 28f, 28f),
                    "RANK  " + PlayerRankProgression.RankName + "   •   " +
                    PlayerRankProgression.Experience + " XP", menuSmallStyle);
            }
            else
            {
                GUI.Label(new Rect(card.x + 18f, card.y + 18f, card.width - 36f, 42f), "PLAYER", menuHeaderStyle);
                GUI.Label(new Rect(card.x + 18f, card.y + 76f, card.width - 36f, 48f), displayName, menuBodyStyle);
                GUI.Label(new Rect(card.x + 18f, card.y + 132f, card.width - 36f, 32f), "ID  " + playerId, menuSmallStyle);
                GUI.Label(new Rect(card.x + 18f, card.y + 184f, card.width - 36f, 38f), "COINS  " + coins, menuBodyStyle);
                GUI.Label(new Rect(card.x + 18f, card.y + card.height - 68f, card.width - 36f, 48f),
                    "RANK  " + PlayerRankProgression.RankName + "  •  " +
                    PlayerRankProgression.Experience + " XP", menuSmallStyle);
                GUI.Label(new Rect(Screen.width * 0.40f, Screen.height * 0.055f, Screen.width * 0.54f, 46f),
                    "FIELD COMMAND  •  PERSIAN WAR", menuBodyStyle);
            }

            if (!portrait) DrawCommandHeroPanel(card);

            string[] labels =
            {
                "CONTINUE CAMPAIGN",
                "SELECT STAGE  /  REPLAY",
                "CHARACTER SELECT",
                "WEAPON ARMORY",
                "PLAYER PROFILE",
                "SETTINGS"
            };
            for (int i = 0; i < labels.Length; i++)
            {
                Rect button = GetLobbyButtonRect(i);
                if (DrawFantasyButton(button, labels[i], i == 0 || i == 2))
                    ActivateLobbyButton(i);
            }

            if (!string.IsNullOrEmpty(lobbyNotice) && Time.unscaledTime < lobbyNoticeUntil)
            {
                Rect lastButton = GetLobbyButtonRect(5);
                float scale = GetUiScale();
                float noticeHeight = 34f * scale;
                float noticeY = Mathf.Min(lastButton.yMax + 6f * scale, Screen.height - 48f * scale - noticeHeight);
                Rect notice = new Rect(lastButton.x, noticeY, lastButton.width, noticeHeight);
                Fill(notice, new Color(0.025f, 0.06f, 0.09f, 0.95f));
                GUI.Label(notice, lobbyNotice, menuSmallStyle);
            }

            GUI.Label(new Rect(12f, Screen.height - 34f, Screen.width - 24f, 24f),
                "PERSIA WAR  •  CAMPAIGN COMMAND", menuSmallStyle);
        }


        private Rect GetStageCardRect(int index)
        {
            float scale = GetUiScale();
            bool portrait = Screen.height > Screen.width;
            int columns = portrait ? 2 : 4;
            int rows = portrait ? 2 : 1;
            int column = index % columns;
            int row = index / columns;
            float margin = 16f * scale;
            float gap = 11f * scale;
            float top = portrait ? Screen.height * 0.292f : Screen.height * 0.275f;
            float bottom = portrait ? Screen.height * 0.12f : Screen.height * 0.18f;
            float availableHeight = Mathf.Max(90f * scale, Screen.height - top - bottom);
            float cardHeight = (availableHeight - gap * (rows - 1)) / rows;
            float cardWidth = (Screen.width - margin * 2f - gap * (columns - 1)) / columns;
            return new Rect(margin + column * (cardWidth + gap),
                top + row * (cardHeight + gap), cardWidth, cardHeight);
        }

        private Rect GetLevelSelectBackRect()
        {
            float scale = GetUiScale();
            float width = Mathf.Min(300f * scale, Screen.width - 36f * scale);
            return new Rect((Screen.width - width) * 0.5f,
                Screen.height - 70f * scale, width, 44f * scale);
        }

        private Rect GetStageDetailPlayRect()
        {
            float scale = GetUiScale();
            bool portrait = Screen.height > Screen.width;
            return portrait
                ? new Rect(Screen.width * 0.08f, Screen.height * 0.785f, Screen.width * 0.84f, 48f * scale)
                : new Rect(Screen.width * 0.55f, Screen.height * 0.74f, Screen.width * 0.37f, 46f * scale);
        }

        private Rect GetStageDetailBackRect()
        {
            float scale = GetUiScale();
            bool portrait = Screen.height > Screen.width;
            return portrait
                ? new Rect(Screen.width * 0.08f, Screen.height * 0.855f, Screen.width * 0.84f, 42f * scale)
                : new Rect(Screen.width * 0.55f, Screen.height * 0.855f, Screen.width * 0.37f, 42f * scale);
        }

        private static string GetCampaignStageTitle(int stage)
        {
            switch (stage)
            {
                case 1: return "THE CITY FRONT";
                case 2: return "IRANIAN VILLAGE";
                case 3: return "ALIEN FORTRESS";
                default: return "ORBITAL MOTHERSHIP";
            }
        }

        private static string GetCampaignStageSubtitle(int stage)
        {
            switch (stage)
            {
                case 1: return "URBAN WARZONE  •  STREETS AND BUILDINGS";
                case 2: return "VILLAGE EVACUATION  •  DIRT ROADS";
                case 3: return "HOSTILE FORTRESS  •  ALIEN TERRITORY";
                default: return "FINAL ASSAULT  •  MOTHERSHIP CORE";
            }
        }

        private bool IsCampaignStageUnlocked(int stage)
        {
            int checkpoint = Mathf.Clamp(PlayerPrefs.GetInt("PW.CampaignStage", stageNumber), 1, 5);
            if (stage <= 1) return true;
            if (stage == 2)
                return checkpoint >= 2 || PlayerPrefs.GetInt("PW.Stage1Completed", 0) != 0 ||
                    PlayerPrefs.GetInt("PW.Stage2Unlocked", 0) != 0;
            if (stage == 3)
                return checkpoint >= 3 || PlayerPrefs.GetInt("PW.Stage3Unlocked", 0) != 0;
            return checkpoint >= 4 || PlayerPrefs.GetInt("PW.Stage4Unlocked", 0) != 0 ||
                PlayerPrefs.GetInt("PW.Stage4Completed", 0) != 0;
        }

        private bool IsCampaignStageCompleted(int stage)
        {
            int checkpoint = Mathf.Clamp(PlayerPrefs.GetInt("PW.CampaignStage", stageNumber), 1, 5);
            if (stage == 1)
                return PlayerPrefs.GetInt("PW.Stage1Completed", 0) != 0 || checkpoint >= 2;
            if (stage == 2)
                return PlayerPrefs.GetInt("PW.Stage2Completed", 0) != 0 || checkpoint >= 3;
            if (stage == 3)
                return PlayerPrefs.GetInt("PW.Stage3Completed", 0) != 0 || checkpoint >= 4;
            return PlayerPrefs.GetInt("PW.Stage4Completed", 0) != 0;
        }

        private string GetStagePreviewPath(int stage)
        {
            return Path.Combine(Application.persistentDataPath, "pw_stage_preview_" + stage + ".png");
        }

        private void LoadStagePreviewTextures()
        {
            if (stagePreviewLoadAttempted) return;
            stagePreviewLoadAttempted = true;
            for (int i = 0; i < stagePreviewTextures.Length; i++)
            {
                if (stagePreviewTextures[i] != null) continue;
                string path = GetStagePreviewPath(i + 1);
                if (!File.Exists(path)) continue;
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    Texture2D texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    if (texture.LoadImage(bytes, false))
                        stagePreviewTextures[i] = texture;
                    else
                        Destroy(texture);
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("PERSIA_LEVEL_PREVIEW: Could not load Stage " + (i + 1) +
                        " thumbnail: " + ex.Message);
                }
            }
        }

        private void DrawStagePreviewFallback(Rect rect, int stage)
        {
            Color baseColor = stage == 1 ? new Color(0.10f, 0.20f, 0.27f, 1f)
                : stage == 2 ? new Color(0.39f, 0.29f, 0.17f, 1f)
                : stage == 3 ? new Color(0.17f, 0.10f, 0.19f, 1f)
                : new Color(0.055f, 0.11f, 0.20f, 1f);
            Fill(rect, baseColor);

            if (stage == 1)
            {
                // Stage 1 is the urban city: block buildings, asphalt and intersecting roads.
                Fill(new Rect(rect.x, rect.y + rect.height * 0.42f, rect.width, rect.height * 0.13f),
                    new Color(0.12f, 0.15f, 0.17f, 1f));
                Fill(new Rect(rect.x + rect.width * 0.43f, rect.y, rect.width * 0.13f, rect.height),
                    new Color(0.12f, 0.15f, 0.17f, 1f));
                for (int row = 0; row < 3; row++)
                    for (int col = 0; col < 4; col++)
                    {
                        if (col == 1 || (row == 1 && col == 2)) continue;
                        Rect building = new Rect(rect.x + rect.width * (0.035f + col * 0.245f),
                            rect.y + rect.height * (0.045f + row * 0.315f),
                            rect.width * 0.18f, rect.height * 0.22f);
                        Fill(building, new Color(0.50f, 0.55f, 0.56f, 1f));
                        Fill(new Rect(building.x, building.y, building.width, building.height * 0.16f),
                            new Color(0.80f, 0.72f, 0.54f, 1f));
                    }
            }
            else if (stage == 2)
            {
                Fill(new Rect(rect.x, rect.y + rect.height * 0.45f,
                    rect.width, rect.height * 0.11f), new Color(0.55f, 0.39f, 0.20f, 1f));
                for (int i = 0; i < 8; i++)
                {
                    float x = rect.x + rect.width * (0.08f + (i % 4) * 0.23f);
                    float y = rect.y + rect.height * (i < 4 ? 0.13f : 0.66f);
                    Rect house = new Rect(x, y, rect.width * 0.13f, rect.height * 0.20f);
                    Fill(house, new Color(0.70f, 0.60f, 0.43f, 1f));
                    Fill(new Rect(house.x - 2f, house.y, house.width + 4f, house.height * 0.20f),
                        new Color(0.35f, 0.19f, 0.12f, 1f));
                }
            }
            else if (stage == 3)
            {
                for (int i = 0; i < 5; i++)
                {
                    Rect tower = new Rect(rect.x + rect.width * (0.06f + i * 0.19f),
                        rect.y + rect.height * (i % 2 == 0 ? 0.16f : 0.28f),
                        rect.width * 0.13f, rect.height * 0.58f);
                    Fill(tower, new Color(0.37f, 0.29f, 0.42f, 1f));
                }
                Fill(new Rect(rect.x + rect.width * 0.34f, rect.y + rect.height * 0.66f,
                    rect.width * 0.32f, rect.height * 0.10f), new Color(0.44f, 0.20f, 0.53f, 1f));
            }
            else
            {
                Fill(new Rect(rect.x + rect.width * 0.16f, rect.y + rect.height * 0.34f,
                    rect.width * 0.68f, rect.height * 0.34f), new Color(0.32f, 0.43f, 0.57f, 1f));
                Fill(new Rect(rect.x + rect.width * 0.04f, rect.y + rect.height * 0.43f,
                    rect.width * 0.92f, rect.height * 0.15f), new Color(0.17f, 0.28f, 0.43f, 1f));
                DrawCircle(rect.center, Mathf.Min(rect.width, rect.height) * 0.09f,
                    new Color(0.24f, 0.79f, 0.93f, 0.95f));
            }
        }

        private void DrawStagePreviewArtwork(Rect rect, int stage)
        {
            LoadStagePreviewTextures();
            Texture2D texture = stagePreviewTextures[Mathf.Clamp(stage - 1, 0, 3)];
            if (texture != null)
            {
                GUI.DrawTexture(rect, texture, ScaleMode.ScaleAndCrop, false);
                return;
            }
            DrawStagePreviewFallback(rect, stage);
            GUI.Label(new Rect(rect.x + 5f, rect.y + 4f, rect.width - 10f, 20f),
                "MISSION MAP PREVIEW", menuSmallStyle);
        }

        private void DrawLevelSelectScreen()
        {
            float scale = GetUiScale();
            Rect safe = GetSafeGuiRect();
            GUI.Label(new Rect(safe.x + 10f * scale, Screen.height * 0.177f,
                safe.width - 20f * scale, 38f * scale), "SELECT MISSION", menuHeaderStyle);
            GUI.Label(new Rect(safe.x + 10f * scale, Screen.height * 0.221f,
                safe.width - 20f * scale, 26f * scale),
                "UNLOCKED MISSIONS CAN BE REPLAYED WITHOUT LIMIT", menuSmallStyle);

            for (int stage = 1; stage <= 4; stage++)
            {
                Rect card = GetStageCardRect(stage - 1);
                bool unlocked = IsCampaignStageUnlocked(stage);
                bool completed = IsCampaignStageCompleted(stage);
                Fill(new Rect(card.x + 3f * scale, card.y + 4f * scale,
                    card.width, card.height), new Color(0f, 0f, 0f, 0.32f));
                Fill(card, unlocked
                    ? new Color(0.035f, 0.095f, 0.135f, 0.98f)
                    : new Color(0.025f, 0.045f, 0.065f, 0.94f));
                Fill(new Rect(card.x, card.y, card.width, 3f * scale),
                    completed ? new Color(0.25f, 0.82f, 0.54f, 1f)
                    : unlocked ? new Color(0.28f, 0.78f, 0.88f, 1f)
                    : new Color(0.28f, 0.34f, 0.40f, 1f));

                Rect art = new Rect(card.x + 6f * scale, card.y + 7f * scale,
                    card.width - 12f * scale, card.height * 0.56f);
                DrawStagePreviewArtwork(art, stage);
                if (!unlocked) Fill(art, new Color(0.01f, 0.02f, 0.035f, 0.58f));

                GUI.Label(new Rect(card.x + 8f * scale, art.yMax + 6f * scale,
                    card.width - 16f * scale, 26f * scale),
                    stage.ToString("00") + "  /  " + GetCampaignStageTitle(stage), menuSmallStyle);
                string status = !unlocked ? "LOCKED  •  CLEAR PREVIOUS STAGE"
                    : completed ? "COMPLETED  •  REPLAY ANYTIME"
                    : "AVAILABLE  •  CONTINUE CAMPAIGN";
                GUI.Label(new Rect(card.x + 8f * scale, art.yMax + 33f * scale,
                    card.width - 16f * scale, 24f * scale), status, menuSmallStyle);

                if (GUI.Button(card, GUIContent.none, GUIStyle.none) &&
                    Time.frameCount != suppressMenuButtonClicksFrame)
                {
                    selectedLevelStage = stage;
                    mode = ScreenMode.StageDetail;
                }
            }

            if (DrawFantasyButton(GetLevelSelectBackRect(), "BACK TO COMMAND"))
                mode = ScreenMode.MainMenu;
        }

        private void DrawStageDetailScreen()
        {
            float scale = GetUiScale();
            int stage = Mathf.Clamp(selectedLevelStage, 1, 4);
            bool portrait = Screen.height > Screen.width;
            bool unlocked = IsCampaignStageUnlocked(stage);
            bool completed = IsCampaignStageCompleted(stage);
            Rect safe = GetSafeGuiRect();

            GUI.Label(new Rect(safe.x + 8f * scale, Screen.height * 0.177f,
                safe.width - 16f * scale, 40f * scale), "MISSION INTEL  /  " + stage.ToString("00"),
                menuHeaderStyle);
            GUI.Label(new Rect(safe.x + 8f * scale, Screen.height * 0.222f,
                safe.width - 16f * scale, 30f * scale), GetCampaignStageTitle(stage), menuBodyStyle);

            Rect art = portrait
                ? new Rect(Screen.width * 0.08f, Screen.height * 0.275f,
                    Screen.width * 0.84f, Screen.height * 0.33f)
                : new Rect(Screen.width * 0.055f, Screen.height * 0.25f,
                    Screen.width * 0.44f, Screen.height * 0.53f);
            Fill(new Rect(art.x - 3f * scale, art.y - 3f * scale,
                art.width + 6f * scale, art.height + 6f * scale),
                new Color(0.25f, 0.72f, 0.84f, 0.9f));
            DrawStagePreviewArtwork(art, stage);

            Rect info = portrait
                ? new Rect(Screen.width * 0.08f, Screen.height * 0.625f,
                    Screen.width * 0.84f, Screen.height * 0.12f)
                : new Rect(Screen.width * 0.55f, Screen.height * 0.30f,
                    Screen.width * 0.37f, Screen.height * 0.32f);
            Fill(info, new Color(0.025f, 0.065f, 0.10f, 0.95f));
            Fill(new Rect(info.x, info.y, info.width, 3f * scale),
                new Color(0.82f, 0.60f, 0.24f, 0.95f));
            GUI.Label(new Rect(info.x + 10f * scale, info.y + 8f * scale,
                info.width - 20f * scale, 28f * scale), GetCampaignStageSubtitle(stage),
                menuSmallStyle);
            string state = !unlocked ? "MISSION LOCKED"
                : completed ? "MISSION CLEARED  •  UNLIMITED REPLAY"
                : "CURRENT CAMPAIGN MISSION";
            GUI.Label(new Rect(info.x + 10f * scale, info.y + 39f * scale,
                info.width - 20f * scale, 28f * scale), state, menuSmallStyle);

            string action = !unlocked ? "MISSION LOCKED"
                : completed ? "REPLAY STAGE  " + stage.ToString("00")
                : "ENTER STAGE  " + stage.ToString("00");
            if (DrawFantasyButton(GetStageDetailPlayRect(), action, unlocked) && unlocked)
                StartSelectedCampaignStage();
            if (DrawFantasyButton(GetStageDetailBackRect(), "BACK TO STAGE MAP"))
                mode = ScreenMode.LevelSelect;
        }

        private void StartSelectedCampaignStage()
        {
            int targetStage = Mathf.Clamp(selectedLevelStage, 1, 4);
            if (!IsCampaignStageUnlocked(targetStage))
            {
                ShowLobbyNotice("MISSION LOCKED  •  COMPLETE THE PREVIOUS STAGE");
                return;
            }

            if (targetStage == stageNumber && !IsCampaignStageCompleted(targetStage))
            {
                if (targetStage == 2 && PlayerPrefs.GetInt("PW.RegistrationPending", 0) != 0)
                {
                    mode = ScreenMode.Profile;
                    return;
                }
                stageTestRun = false;
                mode = ScreenMode.HeroSelect;
                stageTwoShopOpen = false;
                spawnChosen = false;
                StartupCheckpoint.Set("LevelSelect_ContinueCampaignStage_" + targetStage);
                return;
            }

            BeginStageTestEntry(targetStage);
        }

        private void DrawCommandHeroPanel(Rect playerCard)
        {
            float scale = GetUiScale();
            Rect firstButton = GetLobbyButtonRect(0);
            float left = playerCard.xMax + 14f * scale;
            float right = firstButton.xMin - 14f * scale;
            float width = Mathf.Max(150f * scale, right - left);
            Rect panel = new Rect(left, Screen.height * 0.19f, width, Screen.height * 0.60f);

            Fill(new Rect(panel.x + 5f * scale, panel.y + 7f * scale, panel.width, panel.height),
                new Color(0f, 0f, 0f, 0.28f));
            Fill(panel, new Color(0.025f, 0.075f, 0.105f, 0.94f));
            Fill(new Rect(panel.x, panel.y, panel.width, 4f * scale),
                new Color(0.18f, 0.84f, 0.91f, 0.96f));
            Fill(new Rect(panel.x, panel.y + 4f * scale, 2f * scale, panel.height - 4f * scale),
                new Color(0.78f, 0.58f, 0.24f, 0.78f));

            GUI.Label(new Rect(panel.x + 10f * scale, panel.y + 9f * scale,
                panel.width - 20f * scale, 26f * scale), "ACTIVE OPERATOR", menuSmallStyle);

            float portraitHeight = panel.height * 0.43f;
            Rect portrait = new Rect(panel.x + 8f * scale, panel.y + 32f * scale,
                panel.width - 16f * scale, portraitHeight);
            Fill(portrait, new Color(0.055f, 0.13f, 0.17f, 0.88f));
            ModelPreview.DrawHero(portrait, selectedHero);
            GUI.Label(new Rect(panel.x + 10f * scale, portrait.yMax + 2f * scale,
                panel.width - 20f * scale, 30f * scale), HeroNames[Mathf.Clamp(selectedHero, 0, HeroNames.Length - 1)],
                menuBodyStyle);

            float rankY = portrait.yMax + 34f * scale;
            GUI.Label(new Rect(panel.x + 10f * scale, rankY, panel.width - 20f * scale,
                24f * scale), "RANK  " + PlayerRankProgression.RankName, menuSmallStyle);

            Rect xpTrack = new Rect(panel.x + 10f * scale, rankY + 25f * scale,
                panel.width - 20f * scale, 8f * scale);
            Fill(xpTrack, new Color(0.10f, 0.16f, 0.20f, 1f));
            Fill(new Rect(xpTrack.x, xpTrack.y, xpTrack.width * PlayerRankProgression.RankProgress,
                xpTrack.height), new Color(0.22f, 0.84f, 0.88f, 1f));
            GUI.Label(new Rect(panel.x + 10f * scale, xpTrack.yMax + 5f * scale,
                panel.width - 20f * scale, 22f * scale),
                PlayerRankProgression.Experience + " XP  /  " +
                (PlayerRankProgression.RankIndex >= 7 ? "MAX RANK" : PlayerRankProgression.NextRankThreshold + " XP"),
                menuSmallStyle);

            float stageY = panel.yMax - 62f * scale;
            Fill(new Rect(panel.x + 10f * scale, stageY - 7f * scale,
                panel.width - 20f * scale, 1f * scale), new Color(0.26f, 0.48f, 0.56f, 0.55f));
            GUI.Label(new Rect(panel.x + 10f * scale, stageY, panel.width - 20f * scale,
                22f * scale), "CAMPAIGN PROGRESS", menuSmallStyle);
            float pipGap = 7f * scale;
            float pipWidth = (panel.width - 20f * scale - pipGap * 3f) / 4f;
            for (int stage = 1; stage <= 4; stage++)
            {
                Rect pip = new Rect(panel.x + 10f * scale + (stage - 1) * (pipWidth + pipGap),
                    stageY + 25f * scale, pipWidth, 7f * scale);
                Fill(pip, stage <= Mathf.Clamp(stageNumber, 1, 4)
                    ? new Color(0.82f, 0.61f, 0.25f, 1f)
                    : new Color(0.16f, 0.25f, 0.30f, 1f));
            }
        }

        private void ActivateLobbyButton(int index)
        {
            if (index == 0)
            {
                StartCampaignFromMenu();
                return;
            }
            if (index == 1)
            {
                selectedLevelStage = Mathf.Clamp(stageNumber, 1, 4);
                mode = ScreenMode.LevelSelect;
                return;
            }
            if (index == 2)
            {
                mode = ScreenMode.HeroSelect;
                stageTwoShopOpen = false;
            }
            else if (index == 3)
                mode = ScreenMode.WeaponArmory;
            else if (index == 4)
                mode = ScreenMode.Profile;
            else if (index == 5)
                mode = ScreenMode.Settings;

            StartupCheckpoint.Set("LobbyNavigation_" + mode);
        }

        private void BeginStageChainTest()
        {
            stageChainTest = true;
            BeginStageTestEntry(2);
            ShowLobbyNotice("CHAIN TEST: use DEBUG COMPLETE THIS STAGE in Stage 2, then Stage 3.");
            StartupCheckpoint.Set("StageChainTestStarted_Stage2");
        }

        private void DebugCompleteCurrentStage()
        {
            if (stageNumber == 1)
            {
                BeginStageTwoSelection();
                return;
            }
            if (stageNumber == 2)
            {
                if (GameSession.Instance != null) GameSession.Instance.EndMission(true);
                if (stageTwoVictorySequence == null) StartStageTwoVictorySequence();
                StartupCheckpoint.Set("DebugCompleteStage2_RealEvacuationSequence");
                return;
            }
            if (stageNumber == 3)
            {
                StageThreeWorldBuilder builder = StageThreeWorldBuilder.Instance;
                if (builder != null) builder.DebugCompleteEnding();
                else ShowTransitionError(3, ScreenMode.HeroSelect, true, "Stage 3 builder is missing. Retry Stage 3 construction.");
                return;
            }
            if (stageNumber == 4)
            {
                CompleteStageFourEscapeToMainMenu();
                return;
            }
            ShowLobbyNotice("NO ACTIVE STAGE TO COMPLETE.");
        }

        private void StartCampaignFromMenu()
        {
            if (stageTestRun)
                RestoreCampaignProgressAfterTest();

            // If the app was closed during the required Stage 1 registration screen,
            // resume that screen before allowing the Stage 2 hero choice.
            if (PlayerPrefs.GetInt("PW.RegistrationPending", 0) != 0)
            {
                mode = ScreenMode.Profile;
                StartupCheckpoint.Set("StageOneRegistrationPending_OpenProfile");
                return;
            }

            if (stageNumber > 4)
            {
                ShowLobbyNotice("NO FURTHER STAGE IS AVAILABLE YET.");
                return;
            }

            // If Stage 2 was tested last, don't accidentally reuse its generated
            // village when the real campaign resumes at Stage 1.
            forceStageOneWorldRebuildForTest = stageNumber == 1;
            mode = ScreenMode.HeroSelect;
            spawnChosen = false;
            StartupCheckpoint.Set("CampaignContinue_Stage" + stageNumber);
        }

        private void CaptureCampaignProgressBeforeTest()
        {
            if (stageTestRun) return;
            savedCampaignStageNumber = stageNumber;
            savedCampaignStagePref = PlayerPrefs.GetInt("PW.CampaignStage", stageNumber);
            savedStage3Unlocked = PlayerPrefs.GetInt("PW.Stage3Unlocked", 0);
            savedStage4Unlocked = PlayerPrefs.GetInt("PW.Stage4Unlocked", 0);
            savedStage4Completed = PlayerPrefs.GetInt("PW.Stage4Completed", 0);
            stageTestRun = true;
        }

        private void RestoreCampaignProgressAfterTest()
        {
            if (!stageTestRun) return;
            stageNumber = Mathf.Clamp(savedCampaignStageNumber, 1, 5);
            PlayerPrefs.SetInt("PW.CampaignStage", savedCampaignStagePref);
            PlayerPrefs.SetInt("PW.Stage3Unlocked", savedStage3Unlocked);
            PlayerPrefs.SetInt("PW.Stage4Unlocked", savedStage4Unlocked);
            PlayerPrefs.SetInt("PW.Stage4Completed", savedStage4Completed);
            PlayerPrefs.Save();
            stageTestRun = false;
            forceStageOneWorldRebuildForTest = stageNumber == 1;
            StartupCheckpoint.Set("TestMode_CampaignProgressRestored_Stage" + stageNumber);
        }

        private void BeginStageTestEntry(int targetStage)
        {
            CaptureCampaignProgressBeforeTest();
            StageThreeWorldBuilder.ClearExistingWorld();
            StageTwoArenaManager.Instance?.ResetForStageChange();
            Time.timeScale = 1f;
            lobbyNotice = string.Empty;
            lobbyNoticeUntil = 0f;
            matchPaused = false;
            startingMatch = false;
            spawnChosen = false;
            resultOverlayStartTime = -1f;

            if (stageTwoVictorySequence != null)
            {
                stageTwoVictorySequence.FinishAndCleanup();
                Destroy(stageTwoVictorySequence);
                stageTwoVictorySequence = null;
            }

            if (targetStage == 1)
            {
                stageNumber = 1;
                selectedHero = 0;
                stageTwoOriginalHero = 0;
                stageTwoLandingMode = 0;
                stageTwoLayoutVariant = 0;
                stageTwoShopOpen = false;
                stageTwoLobbyRunning = false;
                stageTwoLobbyReady = false;
                stageTwoLobbyPlayers = 1;
                forceStageOneWorldRebuildForTest = true;
                ExtractionBeacon.ClearForStageTransition();
                if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
                if (activeCamera != null) activeCamera.enabled = false;
                if (androidRuntimeCamera != null) androidRuntimeCamera.enabled = false;
                GateGameplay(false);
                mode = ScreenMode.HeroSelect;
                StartupCheckpoint.Set("DirectStageTestEntry_1");
                return;
            }

            if (targetStage == 2)
            {
                stageTwoLobbyRunning = false;
                stageTwoLobbyReady = false;
                stageTwoLobbyPlayers = 1;
                forceStageOneWorldRebuildForTest = false;
                if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
                BeginStageTwoSelection();
                StartupCheckpoint.Set("DirectStageTestEntry_2");
                return;
            }

            if (targetStage == 3 || targetStage == 4)
            {
                stageNumber = targetStage;
                selectedHero = 0;
                stageTwoOriginalHero = 0;
                stageTwoLandingMode = 0;
                stageTwoLayoutVariant = 0;
                stageTwoShopOpen = false;
                stageTwoLobbyRunning = false;
                stageTwoLobbyReady = false;
                stageTwoLobbyPlayers = 1;
                forceStageOneWorldRebuildForTest = false;
                spawnWorld = targetStage == 3 ? new Vector2(0f, -97f) : Vector2.zero;
                spawnChosen = true;
                if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
                if (activeCamera != null) activeCamera.enabled = false;
                if (androidRuntimeCamera != null) androidRuntimeCamera.enabled = false;
                GateGameplay(false);
                // Stages 3 and 4 have authored transport/uplink arrival sequences.
                // Their fixed entry points do not need the city/village landing map.
                mode = ScreenMode.MainMenu;
                StartCoroutine(BeginMainGameAfterMenuFrame());
                StartupCheckpoint.Set("DirectStageTestEntry_" + targetStage + "_FixedEntry");
            }
        }

        private void ShowLobbyNotice(string message)
        {
            lobbyNotice = message ?? string.Empty;
            lobbyNoticeUntil = Time.unscaledTime + 8f;
            StartupCheckpoint.Set("LobbyNoticeShown");
        }

        private void StartStageTwoVictorySequence()
        {
            if (stageTwoVictorySequence != null) return;

            // Commit campaign progress as soon as the Stage 2 victory is confirmed.
            // Android may terminate the process during world teardown; saving only
            // after teardown caused a relaunch to replay Stage 2 instead of resuming Stage 3.
            if (!stageTestRun || stageChainTest)
            {
                PlayerPrefs.SetInt("PW.Stage2Completed", 1);
                PlayerPrefs.SetInt("PW.Stage3Unlocked", 1);
                PlayerPrefs.SetInt("PW.CampaignStage", 3);
                PlayerPrefs.Save();
                StartupCheckpoint.Set("StageTwoVictory_Stage3ProgressSavedBeforeCleanup");
                Debug.Log("PERSIA_TRANSITION: Stage 3 checkpoint saved before Stage 2 cleanup.");
            }

            GateGameplay(false);
            if (followCamera != null) followCamera.enabled = false;
            stageTwoVictorySequence = gameObject.AddComponent<StageTwoVictorySequence>();
            Transform localRoot = playerRoot != null ? playerRoot.transform
                : (player != null ? player.transform : null);
            Camera cinematicCamera = androidRuntimeCamera != null && androidRuntimeCamera.isActiveAndEnabled
                ? androidRuntimeCamera
                : (activeCamera != null && activeCamera.isActiveAndEnabled ? activeCamera : Camera.main);
            stageTwoVictorySequence.Begin(localRoot, cinematicCamera);
        }

        private void DrawStageFourIntroOverlay()
        {
            float scale = GetUiScale();
            Rect panel = new Rect(Screen.width * 0.08f, Screen.height * 0.08f, Screen.width * 0.84f, 72f * scale);
            Fill(panel, new Color(0.005f, 0.025f, 0.035f, 0.88f));
            Fill(new Rect(panel.x, panel.y + panel.height - 4f * scale, panel.width, 4f * scale), new Color(0.10f, 1f, 0.42f, 0.95f));
            GUI.Label(new Rect(panel.x + 12f * scale, panel.y + 6f * scale, panel.width - 24f * scale, 26f * scale),
                "STAGE 4  •  ORBITAL MOTHERSHIP", menuSmallStyle);
            GUI.Label(new Rect(panel.x + 12f * scale, panel.y + 31f * scale, panel.width - 24f * scale, 34f * scale),
                stageFourWorldBuilder != null ? stageFourWorldBuilder.IntroMessage : "ENTERING THE MEGABASE", menuHeaderStyle);
        }

        private void DrawStageFourObjective()
        {
            if (stageNumber < 3) return;
            float scale = GetUiScale();
            // Shared objective row sits below the shared player/loadout panel.
            Rect panel = new Rect(14f * scale, 154f * scale, 340f * scale, 48f * scale);
            Fill(panel, new Color(0.015f, 0.035f, 0.055f, 0.82f));
            Fill(new Rect(panel.x, panel.y, 3.5f * scale, panel.height),
                new Color(0.10f, 1f, 0.42f, 0.95f));

            StageThreeWorldBuilder stageThree = StageThreeWorldBuilder.Instance;
            int remaining = stageNumber == 3
                ? (stageThree != null ? stageThree.RemainingHostiles : -1)
                : (stageFourWorldBuilder != null ? stageFourWorldBuilder.RemainingHostiles : -1);
            int total = stageNumber == 3
                ? (stageThree != null ? stageThree.TotalHostiles : 0)
                : (stageFourWorldBuilder != null ? stageFourWorldBuilder.TotalHostiles : 0);
            string objective;
            if (stageNumber == 3 && (stageThree == null || total <= 0))
                objective = "STAGE 3 INITIALIZING...";
            else if (total > 0 && remaining > 0)
                objective = "HOSTILES  " + remaining + " / " + total;
            else if (stageNumber == 3 && total > 0 && remaining == 0)
                objective = "ALIENS CLEARED — REACH THE CENTRAL LIFT";
            else if (stageNumber == 4 && stageFourWorldBuilder == null)
                objective = "STAGE 4 INITIALIZING...";
            else
                objective = "MOTHERSHIP SECURED";

            if (objectiveStyle == null)
                objectiveStyle = new GUIStyle(smallStyle) { wordWrap = true, alignment = TextAnchor.MiddleLeft };
            objectiveStyle.fontSize = Mathf.RoundToInt(16f * scale);
            GUI.Label(new Rect(panel.x + 10f * scale, panel.y + 2f * scale,
                panel.width - 16f * scale, panel.height - 4f * scale),
                objective, objectiveStyle);
        }
        
        private void DrawStageThreeIntroOverlay()
        {
            float scale = GetUiScale();
            float width = Screen.width * 0.76f;
            float height = 62f * scale;
            Rect panel = new Rect(Screen.width * 0.12f, Screen.height * 0.83f - height, width, height);
            Fill(panel, new Color(0.012f, 0.035f, 0.055f, 0.72f));
            Fill(new Rect(panel.x, panel.y, 4f * scale, panel.height), new Color(0.20f, 0.95f, 1f, 0.95f));
            GUI.Label(new Rect(panel.x + 12f * scale, panel.y + 4f * scale, panel.width - 22f * scale, 25f * scale),
                "STAGE 3  •  THE ALIEN FORTRESS", menuSmallStyle);
            string introMessage = stageThreeWorldBuilder != null &&
                !string.IsNullOrEmpty(stageThreeWorldBuilder.IntroMessage)
                    ? stageThreeWorldBuilder.IntroMessage
                    : "CLEAR ALL HOSTILES TO UNLOCK THE UPLINK";
            GUI.Label(new Rect(panel.x + 12f * scale, panel.y + 31f * scale, panel.width - 22f * scale, 24f * scale),
                introMessage, menuSmallStyle);
        }

        private void DrawStageThreeCinematicOverlay()
        {
            float scale = GetUiScale();
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.01f, 0.025f, 0.045f, 0.12f));
            Rect panel = new Rect(Screen.width * 0.12f, Screen.height * 0.76f, Screen.width * 0.76f, 66f * scale);
            Fill(panel, new Color(0.015f, 0.05f, 0.075f, 0.88f));
            Fill(new Rect(panel.x, panel.y, 4f * scale, panel.height), new Color(0.20f, 1f, 0.68f, 1f));
            GUI.Label(new Rect(panel.x + 14f * scale, panel.y + 7f * scale, panel.width - 24f * scale, 28f * scale),
                "CENTRAL UPLINK ACTIVATED", menuHeaderStyle);
            GUI.Label(new Rect(panel.x + 14f * scale, panel.y + 35f * scale, panel.width - 24f * scale, 22f * scale),
                "THE SIGNAL IS TAKING YOU UP...", menuSmallStyle);
        }

        private void DrawStageTwoCinematicOverlay()
        {
            if (stageTwoVictorySequence == null) return;

            Rect fullScreen = new Rect(0f, 0f, Screen.width, Screen.height);
            float flash = stageTwoVictorySequence.FlashAlpha;
            if (flash > 0f)
            {
                // A fast white hit and green energy tint signal the stealth field
                // collapse; the ship itself materializes in place behind this flash.
                Fill(fullScreen, new Color(1f, 1f, 1f, Mathf.Clamp01(flash * 0.86f)));
                Fill(fullScreen, new Color(0.48f, 1f, 0.62f, Mathf.Clamp01(flash * 0.40f)));
            }

            float decloakGlow = stageTwoVictorySequence.DecloakGlowAlpha;
            if (decloakGlow > 0.001f)
                Fill(fullScreen, new Color(0.38f, 1f, 0.54f, decloakGlow * 0.09f));

            string caption = stageTwoVictorySequence.GetCaption();
            if (!string.IsNullOrEmpty(caption) && flash < 0.05f)
            {
                float scale = GetUiScale();
                Rect captionRect = new Rect(0f, Screen.height * 0.13f, Screen.width, 56f * scale);
                Fill(new Rect(Screen.width * 0.12f, captionRect.y, Screen.width * 0.76f, captionRect.height),
                    new Color(0.015f, 0.035f, 0.055f, 0.78f));
                GUI.Label(captionRect, caption, menuHeaderStyle);
            }

            // Keep every competitor's final position visible while the ship appears,
            // boards the hero, ascends and the departure loading bar fills.
            DrawStageTwoFinalResultsOverlay();
            if (stageTwoVictorySequence.Phase == StageTwoVictorySequence.SequencePhase.DepartureWait)
                DrawStageTwoDepartureWaitProgress(stageTwoVictorySequence.DepartureWaitProgress);
        }

        private void DrawStageTwoDepartureWaitProgress(float progress)
        {
            float scale = Mathf.Clamp(GetUiScale(), 0.72f, 1.15f);
            float width = Mathf.Min(Screen.width * 0.70f, 520f * scale);
            float height = 54f * scale;
            Rect panel = new Rect((Screen.width - width) * 0.5f,
                Screen.height * 0.79f, width, height);
            Fill(panel, new Color(0.012f, 0.035f, 0.055f, 0.94f));
            GUI.Label(new Rect(panel.x + 12f * scale, panel.y + 4f * scale,
                panel.width - 24f * scale, 20f * scale),
                "PREPARING NEXT MISSION...", menuSmallStyle);
            Rect bar = new Rect(panel.x + 12f * scale, panel.y + 27f * scale,
                panel.width - 24f * scale, 13f * scale);
            Fill(bar, new Color(0.12f, 0.20f, 0.24f, 1f));
            Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(progress), bar.height),
                new Color(0.20f, 1f, 0.56f, 1f));
            GUI.Label(new Rect(panel.x, panel.y + 39f * scale, panel.width, 13f * scale),
                Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f) + "%", menuSmallStyle);
        }

        private GUIStyle GetStageTwoFinalLeaderboardStyle(float scale)
        {
            if (stageTwoFinalLeaderboardStyle == null ||
                stageTwoFinalLeaderboardStyleScreenHeight != Screen.height)
            {
                stageTwoFinalLeaderboardStyle = new GUIStyle(menuSmallStyle);
                stageTwoFinalLeaderboardStyle.alignment = TextAnchor.UpperLeft;
                stageTwoFinalLeaderboardStyle.wordWrap = false;
                stageTwoFinalLeaderboardStyle.clipping = TextClipping.Clip;
                stageTwoFinalLeaderboardStyle.fontSize =
                    Mathf.Clamp(Mathf.RoundToInt(14f * scale), 12, 18);
                stageTwoFinalLeaderboardStyle.padding = new RectOffset(8, 4, 2, 2);
                stageTwoFinalLeaderboardStyle.normal.textColor = new Color(0.94f, 0.98f, 1f, 1f);
                stageTwoFinalLeaderboardStyleScreenHeight = Screen.height;
            }
            return stageTwoFinalLeaderboardStyle;
        }

        private void DrawStageTwoFinalResultsOverlay()
        {
            StageTwoArenaManager arena = StageTwoArenaManager.Instance;
            string standings = arena != null
                ? arena.GetFullLeaderboardText()
                : "1. YOU   0";

            float scale = Mathf.Clamp(GetUiScale(), 0.72f, 1.15f);
            float width = Mathf.Min(Screen.width * 0.47f, 390f * scale);
            float height = Mathf.Min(270f * scale, Screen.height * 0.66f);
            Rect panel = new Rect(8f * scale, Screen.height * 0.27f, width, height);

            Fill(panel, new Color(0.012f, 0.035f, 0.055f, 0.90f));
            Fill(new Rect(panel.x, panel.y, 4f * scale, panel.height),
                new Color(0.24f, 0.96f, 0.49f, 0.98f));
            GUI.Label(new Rect(panel.x + 10f * scale, panel.y + 5f * scale,
                panel.width - 18f * scale, 30f * scale),
                "FINAL RANKING  •  ALL PLAYERS", menuSmallStyle);
            GUI.Label(new Rect(panel.x + 8f * scale, panel.y + 34f * scale,
                panel.width - 14f * scale, panel.height - 39f * scale),
                standings, GetStageTwoFinalLeaderboardStyle(scale));
        }

        private void CompleteStageTwoVictoryTransition()
        {
            if (stageTwoVictorySequence == null) return;
            string result = GetStageTwoResultMessage();
            if (!stageTestRun || stageChainTest) stageTwoVictorySequence.PreserveShipForStageThree();
            stageTwoVictorySequence.FinishAndCleanup();
            Destroy(stageTwoVictorySequence);
            stageTwoVictorySequence = null;
            StageTwoArenaManager.Instance?.ResetForStageChange();
            GateGameplay(false);
            if (activeCamera != null) activeCamera.enabled = false;
            if (androidRuntimeCamera != null) androidRuntimeCamera.enabled = false;
            if (followCamera != null) followCamera.enabled = false;
            if (playerRoot != null) playerRoot.SetActive(false);
            if (gameRoot != null) gameRoot.SetActive(false);
            Time.timeScale = 1f;
            stageTwoLobbyRunning = false;
            stageTwoLobbyReady = false;
            stageTwoLobbyPlayers = 1;
            matchPaused = false;
            spawnChosen = false;
            resultOverlayStartTime = -1f;

            if (stageTestRun && !stageChainTest)
            {
                RestoreCampaignProgressAfterTest();
                mode = ScreenMode.MainMenu;
                ShowLobbyNotice("STAGE 2 TEST COMPLETE  •  CAMPAIGN PROGRESS PRESERVED");
                StartupCheckpoint.Set("StageTwoTestComplete_CampaignUnchanged_" + result);
                return;
            }

            // Release of the previous battlefield is deliberately deferred to the
            // transition coroutine, after its loading panel has rendered for one frame.
            // The campaign checkpoint has already been committed before any teardown.
            stageNumber = 3;
            PlayerPrefs.SetInt("PW.Stage3Unlocked", 1);
            PlayerPrefs.SetInt("PW.CampaignStage", 3);
            PlayerPrefs.Save();
            spawnWorld = new Vector2(0f, -97f);
            spawnChosen = false;
            if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
            StartupCheckpoint.Set("StageTwoCutsceneComplete_AutoStartStage3Transport_" + result);
            BeginStageTransition(3, ScreenMode.HeroSelect);
        }

        private void BeginStageTransition(int targetStage, ScreenMode nextScreen)
        {
            if (stageTransitionInProgress) return;
            transitionError = string.Empty;
            transitionRetryTargetStage = Mathf.Clamp(targetStage, 1, 4);
            transitionRetryScreen = nextScreen;
            transitionRetryStartsMatch = false;
            stageTransitionInProgress = true;
            StartupMemoryMonitor.SetLoading(true, "TransitionToStage" + targetStage);
            startingMatch = true;
            startupStatus = "Preparing next mission...";
            matchInputArmed = false;
            mode = ScreenMode.MainMenu;
            stageNumber = transitionRetryTargetStage;
            PlayerPrefs.SetInt("PW.SelectedHero", Mathf.Clamp(selectedHero, 0, HeroNames.Length - 1));
            PlayerPrefs.SetInt("PW.SelectedWeaponKind", selectedStoreWeaponKind);
            if (!stageTestRun && targetStage >= 2 && targetStage <= 4)
            {
                PlayerPrefs.SetInt("PW.CampaignStage", targetStage);
                PlayerPrefs.SetString("PW.PendingScreen", nextScreen.ToString());
                PlayerPrefs.Save();
                StartupCheckpoint.Set("StageTransitionPendingScreenPersistedBeforeLoading_Stage" + targetStage);
            }
            Time.timeScale = 1f;
            matchPaused = false;
            BloodFX.ClearAll();
            ModelPreview.ReleaseAll();
            CharacterModelFactory.ReleaseAll();
            GateGameplay(false);
            if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
            if (targetStage == 4)
            {
                PlayerPrefs.SetInt("PW.Stage4Unlocked", 1);
                PlayerPrefs.SetInt("PW.CampaignStage", 4);
                PlayerPrefs.Save();
            }
            StartupCheckpoint.Set("BeginStageTransition_" + targetStage + "_" + nextScreen);
            StartCoroutine(RunStageTransitionCleanup(targetStage, nextScreen));
        }

        private IEnumerator TransitionResourceCleanupRoutine(int targetStage, ScreenMode nextScreen)
        {
            // Always render the loading panel before doing expensive scene/resource work.
            yield return null;
            if (!stageTestRun && targetStage >= 2 && targetStage <= 4)
            {
                PlayerPrefs.SetInt("PW.CampaignStage", targetStage);
                PlayerPrefs.SetInt("PW.SelectedHero", Mathf.Clamp(selectedHero, 0, HeroNames.Length - 1));
                PlayerPrefs.SetInt("PW.SelectedWeaponKind", selectedStoreWeaponKind);
                PlayerPrefs.SetString("PW.PendingScreen", nextScreen.ToString());
                PlayerPrefs.Save();
                StartupCheckpoint.Set("StageTransitionSceneReloadPersisted_Stage" + targetStage + "_" + nextScreen);

                // Clear scene-bound/static services that could otherwise keep references
                // to the outgoing arena. Scene reload itself releases scene-owned meshes
                // and materials without destroying RuntimeMaterialFactory's cached assets.
                StageTwoArenaManager.Instance?.ResetForStageChange();
                if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
                StageTwoVictorySequence.DiscardRetainedShipForSceneReload();
                if (stageTwoVictorySequence != null)
                {
                    stageTwoVictorySequence.FinishAndCleanup();
                    Destroy(stageTwoVictorySequence);
                    stageTwoVictorySequence = null;
                }
                if (stageThreeWorldBuilder != null)
                {
                    stageThreeWorldBuilder.OnEndingComplete -= HandleStageThreeEndingComplete;
                    stageThreeWorldBuilder.OnBuildFailed -= HandleStageThreeBuildFailed;
                }
                GraphicsQualityProfile.ReleaseStageEffects();
                StartupCheckpoint.Set("StageTransitionSceneReloadBegin_Stage" + targetStage);
                AsyncOperation sceneReload = SceneManager.LoadSceneAsync(gameObject.scene.name, LoadSceneMode.Single);
                if (sceneReload == null)
                    throw new System.InvalidOperationException("LoadSceneAsync returned null for gameplay scene.");
                while (!sceneReload.isDone) yield return null;
                yield break;
            }

            if (targetStage == 2)
            {
                ReleaseCompletedWorldBeforeStageTwo();
                // Let deferred Destroy calls be processed before requesting asset unload.
                yield return null;
            }
            else if (targetStage == 3)
            {
                // Stage 3 already has its own loading-screen asset-unload phase in
                // BeginMatchSafely. Avoid performing the same expensive global unload
                // during the short handoff to character selection.
                ReleaseCompletedWorldBeforeStageThree();
                yield return null;
                StartupCheckpoint.Set("StageThreeOldWorldReleased_AssetUnloadDeferredUntilMatchStart");
                yield break;
            }
            else if (targetStage == 4)
            {
                // Stage 3 owns a large generated world. Never destroy all of its
                // geometry synchronously inside the ending callback: render the
                // transition/loading screen first, then dispose it here.
                ReleaseCompletedWorldBeforeStageFour();
                yield return null;
                StartupCheckpoint.Set("StageFourOldWorldReleased_AfterLoadingFrame");
                // Unlike Stage 3, Stage 4 has no separate pre-build unload phase.
                // Finish reclaiming the old fortress assets here before constructing
                // the much larger mothership, reducing peak Android memory use.
            }

            AsyncOperation unload = Resources.UnloadUnusedAssets();
            while (unload != null && !unload.isDone) yield return null;
            // Do not force a full managed GC on the handoff frame; Android can stall or
            // be killed while both the previous arena and the next mission are in memory.
            yield return null;
        }

        private IEnumerator RunCoroutineSafely(System.Collections.IEnumerator routine,
            System.Action<System.Exception> onFailure, System.Action onComplete)
        {
            while (true)
            {
                bool moved = false;
                object current = null;
                System.Exception failure = null;
                try
                {
                    moved = routine.MoveNext();
                    if (moved) current = routine.Current;
                }
                catch (System.Exception ex) { failure = ex; }
                if (failure != null)
                {
                    onFailure?.Invoke(failure);
                    yield break;
                }
                if (!moved)
                {
                    onComplete?.Invoke();
                    yield break;
                }
                yield return current;
            }
        }

        private IEnumerator RunStageTransitionCleanup(int targetStage, ScreenMode nextScreen)
        {
            System.Exception cleanupError = null;
            bool cleanupComplete = false;
            Coroutine cleanupCoroutine = null;
            float startedAt = Time.realtimeSinceStartup;
            try
            {
                cleanupCoroutine = StartCoroutine(RunCoroutineSafely(
                    TransitionResourceCleanupRoutine(targetStage, nextScreen),
                    ex => cleanupError = ex,
                    () => cleanupComplete = true));
                while (!cleanupComplete && cleanupError == null &&
                    Time.realtimeSinceStartup - startedAt < 20f)
                    yield return null;
                if (!cleanupComplete && cleanupError == null)
                {
                    cleanupError = new System.TimeoutException("Stage transition cleanup exceeded 20 seconds.");
                    if (cleanupCoroutine != null) StopCoroutine(cleanupCoroutine);
                }
            }
            finally
            {
                Time.timeScale = 1f;
                startingMatch = false;
                matchInputArmed = false;
                stageTransitionInProgress = false;
                StartupMemoryMonitor.SetLoading(false);
                stageThreeTransitionInProgress = false;
                mode = nextScreen;
                if (cleanupError != null)
                {
                    string message = "Transition to Stage " + targetStage + " failed: " + cleanupError.Message;
                    Debug.LogError("PERSIA_TRANSITION: " + message + "\n" + cleanupError);
                    ShowTransitionError(targetStage, nextScreen, false, message);
                }
                else
                {
                    transitionError = string.Empty;
                    StartupCheckpoint.Set("StageTransitionCleanupComplete_Stage" + targetStage);
                }
            }
        }

        private void ShowTransitionError(int targetStage, ScreenMode retryScreen, bool retryStartsMatch, string message)
        {
            transitionRetryTargetStage = Mathf.Clamp(targetStage, 1, 4);
            transitionRetryScreen = retryScreen;
            transitionRetryStartsMatch = retryStartsMatch;
            transitionError = string.IsNullOrEmpty(message) ? "An unexpected transition error occurred." : message;
            startingMatch = false;
            stageTransitionInProgress = false;
            stageThreeTransitionInProgress = false;
            matchInputArmed = false;
            Time.timeScale = 1f;
            GateGameplay(false);
            mode = retryScreen;
            Debug.LogError("PERSIA_TRANSITION_ERROR: " + transitionError);
            StartupCheckpoint.Set("StageTransitionFailed_Stage" + targetStage);
        }

        private Rect GetTransitionErrorButtonRect()
        {
            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width - 56f * scale, 380f * scale);
            float height = Mathf.Min(Screen.height - 40f * scale, 300f * scale);
            float top = (Screen.height - height) * 0.5f;
            return new Rect((Screen.width - width) * 0.5f, top + height - 58f * scale, width, 48f * scale);
        }

        private void HandleTransitionErrorTouches()
        {
            if (!Application.isMobilePlatform || Input.touchCount <= 0) return;
            Rect button = GetTransitionErrorButtonRect();
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began) continue;
                Vector2 point = new Vector2(touch.position.x, Screen.height - touch.position.y);
                if (button.Contains(point))
                {
                    RetryFailedTransition();
                    return;
                }
            }
        }

        private void DrawTransitionErrorPanel()
        {
            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width - 40f * scale, 700f * scale);
            float height = Mathf.Min(Screen.height - 40f * scale, 300f * scale);
            Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
            Fill(panel, new Color(0.045f, 0.025f, 0.03f, 0.98f));
            Fill(new Rect(panel.x, panel.y, panel.width, 5f * scale), new Color(1f, 0.20f, 0.16f, 1f));
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 18f * scale,
                panel.width - 36f * scale, 44f * scale), "MISSION TRANSITION FAILED", menuHeaderStyle);
            GUIStyle wrapped = new GUIStyle(menuSmallStyle)
            {
                wordWrap = true,
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.RoundToInt(15f * scale)
            };
            GUI.Label(new Rect(panel.x + 20f * scale, panel.y + 72f * scale,
                panel.width - 40f * scale, 88f * scale), transitionError, wrapped);
            if (GUI.Button(GetTransitionErrorButtonRect(), "RETRY", buttonStyle)) RetryFailedTransition();
        }

        private void RetryFailedTransition()
        {
            int target = transitionRetryTargetStage;
            ScreenMode next = transitionRetryScreen;
            bool retryBuild = transitionRetryStartsMatch;
            transitionError = string.Empty;
            if (retryBuild)
            {
                stageNumber = target;
                spawnChosen = true;
                mode = ScreenMode.MainMenu;
                StartMatch();
            }
            else BeginStageTransition(target, next);
        }

        private void GoToMainMenu()
        {
            StageTwoArenaManager.Instance?.ResetForStageChange();
            Time.timeScale = 1f;
            if (stageTwoVictorySequence != null)
            {
                stageTwoVictorySequence.FinishAndCleanup();
                Destroy(stageTwoVictorySequence);
                stageTwoVictorySequence = null;
            }
            if (mobileInput != null) mobileInput.DeactivateMatch();
            GateGameplay(false);
            if (activeCamera != null) activeCamera.enabled = false;
            if (androidRuntimeCamera != null) androidRuntimeCamera.enabled = false;
            if (followCamera != null) followCamera.enabled = false;
            if (playerRoot != null) playerRoot.SetActive(false);
            if (gameRoot != null) gameRoot.SetActive(false);
            startingMatch = false;
            matchPaused = false;
            resultOverlayStartTime = -1f;
            spawnChosen = false;
            if (stageTestRun) RestoreCampaignProgressAfterTest();
            mode = ScreenMode.MainMenu;
            Time.timeScale = 1f;
            StartupCheckpoint.Set("GoToMainMenu_NoProgression");
        }

        private void HandleStageThreeEndingComplete()
        {
            // This callback is raised inside StageThreeWorldBuilder's own coroutine.
            // Never deactivate/destroy that coroutine owner from inside its callback.
            if (stageNumber != 3) return;
            stageThreeEndingPending = true;
            StartupCheckpoint.Set("StageThreeEndingEventQueuedForFlowCoroutine");
        }

        private IEnumerator StartStageFourOnNextFrame()
        {
            yield return null;
            if (this == null || !isActiveAndEnabled) yield break;
            StartStageFourAfterStageThree();
        }

        private void HandleStageThreeBuildFailed(string message)
        {
            if (stageNumber == 3)
                ShowTransitionError(3, ScreenMode.HeroSelect, true, message);
        }

        private void StartStageFourAfterStageThree()
        {
            if (stageThreeTransitionInProgress || stageTransitionInProgress) return;
            stageThreeTransitionInProgress = true;
            try
            {
                StageTwoArenaManager.Instance?.ResetForStageChange();
                Time.timeScale = 1f;
                if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
                if (stageTwoVictorySequence != null)
                {
                    stageTwoVictorySequence.FinishAndCleanup();
                    Destroy(stageTwoVictorySequence);
                    stageTwoVictorySequence = null;
                }
                GateGameplay(false);
                if (activeCamera != null) activeCamera.enabled = false;
                if (androidRuntimeCamera != null) androidRuntimeCamera.enabled = false;
                if (followCamera != null) followCamera.enabled = false;
                if (playerRoot != null) playerRoot.SetActive(false);
                if (gameRoot != null) gameRoot.SetActive(false);

                if (stageTestRun && !stageChainTest)
                {
                    RestoreCampaignProgressAfterTest();
                    mode = ScreenMode.MainMenu;
                    ShowLobbyNotice("STAGE 3 TEST COMPLETE  •  CAMPAIGN PROGRESS PRESERVED");
                    StartupCheckpoint.Set("StageThreeTestComplete_ReturnToMenu");
                    return;
                }

                // Persist the next stage before any deferred world teardown. If
                // Android reclaims the process during cleanup, Continue resumes Stage 4.
                stageNumber = 4;
                PlayerPrefs.SetInt("PW.Stage3Completed", 1);
                PlayerPrefs.SetInt("PW.Stage4Unlocked", 1);
                PlayerPrefs.SetInt("PW.CampaignStage", 4);
                PlayerPrefs.Save();
                StartupCheckpoint.Set("StageThreeVictory_Stage4ProgressSavedBeforeCleanup");
                stageTwoOriginalHero = selectedHero;
                stageTwoShopOpen = false;
                stageTwoLobbyRunning = false;
                stageTwoLobbyReady = false;
                stageTwoLobbyPlayers = 1;
                selectedStoreWeaponKind = PlayerPrefs.GetInt("PW.SelectedWeaponKind",
                    (int)WeaponController.WeaponKind.AssaultRifle);
                if (!IsCampaignWeaponAvailable((WeaponController.WeaponKind)selectedStoreWeaponKind))
                    selectedStoreWeaponKind = (int)WeaponController.WeaponKind.AssaultRifle;
                spawnWorld = Vector2.zero;
                spawnChosen = false;
                BeginStageTransition(4, ScreenMode.HeroSelect);
            }
            catch (System.Exception ex)
            {
                ShowTransitionError(4, ScreenMode.HeroSelect, false, ex.ToString());
            }
            finally
            {
                stageThreeTransitionInProgress = false;
            }
        }

        public void CompleteStageFourEscapeToMainMenu()
        {
            Time.timeScale = 1f;
            GraphicsQualityProfile.ReleaseStageEffects();
            BloodFX.ClearAll();
            ModelPreview.ReleaseAll();
            CharacterModelFactory.ReleaseAll();
            StageTwoArenaManager.Instance?.ResetForStageChange();

            if (stageTwoVictorySequence != null)
            {
                stageTwoVictorySequence.FinishAndCleanup();
                Destroy(stageTwoVictorySequence);
                stageTwoVictorySequence = null;
            }

            if (mobileInput != null) mobileInput.DeactivateMatch();
            GateGameplay(false);
            if (activeCamera != null) activeCamera.enabled = false;
            if (androidRuntimeCamera != null) androidRuntimeCamera.enabled = false;
            if (followCamera != null) followCamera.enabled = false;

            StageFourEscapeSequence escape = gameRoot != null
                ? gameRoot.GetComponent<StageFourEscapeSequence>() : null;
            if (escape != null) Destroy(escape);

            StageFourWorldBuilder.ClearExistingWorld();
            if (stageFourWorldBuilder != null)
            {
                Destroy(stageFourWorldBuilder);
                stageFourWorldBuilder = null;
            }

            if (playerRoot != null) playerRoot.SetActive(false);
            if (gameRoot != null) gameRoot.SetActive(false);

            startingMatch = false;
            matchPaused = false;
            resultOverlayStartTime = -1f;
            stageTwoLobbyRunning = false;
            spawnChosen = false;

            if (stageTestRun)
            {
                RestoreCampaignProgressAfterTest();
                stageChainTest = false;
                mode = ScreenMode.MainMenu;
                ShowLobbyNotice("STAGE 4 TEST COMPLETE  •  CAMPAIGN PROGRESS PRESERVED");
                StartupCheckpoint.Set("StageFourTestComplete_ReturnToMainMenu");
                return;
            }

            stageNumber = 5;
            PlayerPrefs.SetInt("PW.Stage4Unlocked", 1);
            PlayerPrefs.SetInt("PW.Stage4Completed", 1);
            PlayerPrefs.SetInt("PW.CampaignStage", 5);
            PlayerPrefs.Save();
            mode = ScreenMode.MainMenu;
            ShowLobbyNotice("STAGE 4 COMPLETE  •  MOTHERSHIP DESTROYED");
            StartupCheckpoint.Set("StageFourCampaignComplete_ReturnToMainMenu");
        }

        private void SaveProfileAndContinue()
        {
            string cleanName = string.IsNullOrWhiteSpace(profileNameInput)
                ? "Persian Warrior" : profileNameInput.Trim();
            profileNameInput = cleanName.Length > 20 ? cleanName.Substring(0, 20) : cleanName;
            PlayerPrefs.SetString("PW.PlayerName", profileNameInput);
            PlayerPrefs.SetInt("PW.ProfileCreated", 1);

            bool continueToStageTwo = PlayerPrefs.GetInt("PW.RegistrationPending", 0) != 0 &&
                stageNumber == 2;
            PlayerPrefs.SetInt("PW.RegistrationPending", 0);
            PlayerPrefs.Save();

            if (continueToStageTwo)
            {
                stageTwoOriginalHero = selectedHero;
                stageTwoShopOpen = false;
                stageTwoLobbyRunning = false;
                stageTwoLobbyReady = false;
                stageTwoLobbyPlayers = 1;
                spawnChosen = false;
                mode = ScreenMode.HeroSelect;
                StartupCheckpoint.Set("PlayerProfileSaved_StageTwoHeroSelectionOpened");
            }
            else
            {
                mode = ScreenMode.MainMenu;
                StartupCheckpoint.Set("PlayerProfileSaved_ReturnToMainMenu");
            }
        }

        private void DrawProfileScreen()
        {
            bool registrationPending = PlayerPrefs.GetInt("PW.RegistrationPending", 0) != 0;
            float scale = GetUiScale();
            Rect safe = GetSafeGuiRect();
            float width = Mathf.Min(safe.width - 48f * scale, 900f * scale);
            float height = Mathf.Min(safe.height * 0.60f, 430f * scale);
            float top = Mathf.Max(Screen.height * 0.16f, GetHeaderRect().yMax + 12f * scale);
            top = Mathf.Min(top, safe.yMax - height - GetLobbyBackRect().height - 12f * scale);
            Rect panel = new Rect(safe.x + (safe.width - width) * 0.5f, top, width, height);

            Fill(panel, new Color(0.025f, 0.055f, 0.085f, 0.96f));
            Fill(new Rect(panel.x, panel.y, panel.width, 5f * scale), new Color(0.95f, 0.69f, 0.20f, 1f));

            // Keep each profile line on one row. The former 42px/24px menu styles
            // wrapped at Android's high-DPI scale and clipped inside fixed-height labels.
            GUI.Label(new Rect(panel.x + 22f * scale, panel.y + 16f * scale,
                panel.width - 44f * scale, 42f * scale),
                registrationPending ? "CREATE PLAYER PROFILE" : "PLAYER PROFILE", menuHeaderStyle);

            GUI.Label(new Rect(panel.x + 32f * scale, panel.y + 76f * scale,
                panel.width - 64f * scale, 26f * scale), "DISPLAY NAME  •  MAX 20 CHARACTERS", menuSmallStyle);

            profileNameInput = GUI.TextField(new Rect(panel.x + 36f * scale, panel.y + 110f * scale,
                panel.width - 72f * scale, 48f * scale), profileNameInput, 20);

            GUI.Label(new Rect(panel.x + 32f * scale, panel.y + 172f * scale,
                panel.width - 64f * scale, 28f * scale), "PLAYER ID  •  " + playerId, menuSmallStyle);

            string outfitName = StoreCosmeticNames[Mathf.Clamp(selectedProfileCosmetic, 0, StoreCosmeticNames.Length - 1)];
            GUI.Label(new Rect(panel.x + 32f * scale, panel.y + 208f * scale,
                panel.width - 64f * scale, 28f * scale), "OUTFIT  •  " + outfitName, menuSmallStyle);

            Rect rankCard = new Rect(panel.x + 26f * scale, panel.y + 246f * scale,
                panel.width - 52f * scale, 104f * scale);
            Fill(rankCard, new Color(0.045f, 0.105f, 0.145f, 0.98f));
            Fill(new Rect(rankCard.x, rankCard.y, 4f * scale, rankCard.height),
                new Color(0.96f, 0.70f, 0.22f, 1f));
            GUI.Label(new Rect(rankCard.x + 16f * scale, rankCard.y + 8f * scale,
                rankCard.width - 32f * scale, 26f * scale),
                "PLAYER RANK  •  " + PlayerRankProgression.RankName, menuHeaderStyle);
            GUI.Label(new Rect(rankCard.x + 16f * scale, rankCard.y + 38f * scale,
                rankCard.width - 32f * scale, 22f * scale),
                PlayerRankProgression.Experience + " XP   •   " +
                PlayerRankProgression.TotalKills + " KILLS   •   " +
                PlayerRankProgression.MatchesWon + "/" + PlayerRankProgression.MatchesPlayed + " WINS", menuSmallStyle);
            Rect rankBar = new Rect(rankCard.x + 16f * scale, rankCard.y + 70f * scale,
                rankCard.width - 32f * scale, 9f * scale);
            Fill(rankBar, new Color(0.12f, 0.18f, 0.22f, 1f));
            Fill(new Rect(rankBar.x, rankBar.y, rankBar.width * PlayerRankProgression.RankProgress, rankBar.height),
                new Color(0.96f, 0.70f, 0.22f, 1f));
            GUI.Label(new Rect(rankCard.x + 16f * scale, rankCard.y + 82f * scale,
                rankCard.width - 32f * scale, 18f * scale),
                PlayerRankProgression.ExperienceRemaining + " XP TO " + PlayerRankProgression.NextRankName, menuSmallStyle);

            if (DrawFantasyButton(GetLobbyBackRect(),
                registrationPending ? "SAVE PROFILE & CONTINUE" : "SAVE & BACK"))
                SaveProfileAndContinue();
        }

        private Rect GetStoreItemRect(int index)
        {
            const int columns = 3;
            float gap = 12f;
            float totalWidth = Mathf.Min(Screen.width - 44f, 1050f);
            float cardWidth = (totalWidth - gap * (columns - 1)) / columns;
            float cardHeight = Mathf.Min(220f, Screen.height * 0.27f);
            float left = (Screen.width - totalWidth) * 0.5f;
            int column = index % columns;
            int row = index / columns;
            float top = Screen.height * 0.25f;
            return new Rect(left + column * (cardWidth + gap), top + row * (cardHeight + gap), cardWidth, cardHeight);
        }

        private Rect GetStoreActionRect(int index)
        {
            Rect card = GetStoreItemRect(index);
            return new Rect(card.x + 10f, card.yMax - 44f, card.width - 20f, 34f);
        }

        private bool IsStoreItemOwned(int index)
        {
            if (index < 3)
                return PlayerPrefs.GetInt("PW.CosmeticOwned." + index, index == 0 ? 1 : 0) != 0;
            string rewardKey = index == 3 ? "PW.Reward.VoidRifle" : "PW.Reward.AlienSword";
            return PlayerPrefs.GetInt(rewardKey, 0) != 0;
        }

        private bool IsStoreItemEquipped(int index)
        {
            if (index < 3) return selectedProfileCosmetic == index;
            int kind = index == 3 ? (int)WeaponController.WeaponKind.VoidRifle : (int)WeaponController.WeaponKind.AlienSword;
            return selectedStoreWeaponKind == kind;
        }

        private void PurchaseOrEquipCosmetic(int index)
        {
            if (index >= 3)
            {
                string rewardKey = index == 3 ? "PW.Reward.VoidRifle" : "PW.Reward.AlienSword";
                bool ownedWeapon = PlayerPrefs.GetInt(rewardKey, 0) != 0;
                if (!ownedWeapon)
                {
                    int price = StoreCosmeticPrices[index];
                    if (storeCoins < price) return;
                    storeCoins -= price;
                    PlayerPrefs.SetInt("PW.StoreCoins", storeCoins);
                    PlayerPrefs.SetInt(rewardKey, 1);
                }
                selectedStoreWeaponKind = index == 3
                    ? (int)WeaponController.WeaponKind.VoidRifle
                    : (int)WeaponController.WeaponKind.AlienSword;
                PlayerPrefs.SetInt("PW.SelectedWeaponKind", selectedStoreWeaponKind);
                PlayerPrefs.Save();
                return;
            }

            string ownedKey = "PW.CosmeticOwned." + index;
            bool owned = IsStoreItemOwned(index);
            if (!owned)
            {
                int price = StoreCosmeticPrices[index];
                if (storeCoins < price) return;
                storeCoins -= price;
                PlayerPrefs.SetInt("PW.StoreCoins", storeCoins);
                PlayerPrefs.SetInt(ownedKey, 1);
            }
            selectedProfileCosmetic = index;
            PlayerPrefs.SetInt("PW.ProfileCosmetic", index);
            PlayerPrefs.Save();
        }

        private void DrawStoreScreen()
        {
            storeCoins = PlayerPrefs.GetInt("PW.StoreCoins", 500);
            GUI.Label(new Rect(0f, 118f, Screen.width, 54f), "PERSIA STORE", menuHeaderStyle);
            GUI.Label(new Rect(0f, 166f, Screen.width, 36f), "OFFLINE DEMO STORE  •  NO REAL-MONEY PAYMENTS", menuSmallStyle);
            GUI.Label(new Rect(Screen.width - 300f, 24f, 270f, 42f), "COINS  " + storeCoins, menuBodyStyle);

            for (int i = 0; i < StoreCosmeticNames.Length; i++)
            {
                Rect card = GetStoreItemRect(i);
                bool owned = IsStoreItemOwned(i);
                bool equipped = IsStoreItemEquipped(i);
                Fill(card, new Color(0.025f, 0.055f, 0.085f, 0.78f));
                Fill(new Rect(card.x, card.y, card.width, 4f), equipped
                    ? new Color(0.24f, 0.92f, 0.98f, 0.95f) : new Color(0.38f, 0.50f, 0.60f, 0.72f));
                Rect emblem = new Rect(card.center.x - 29f, card.y + 14f, 58f, 58f);
                Color emblemColor = i == 0 ? new Color(0.83f, 0.57f, 0.16f)
                    : i == 1 ? new Color(0.89f, 0.73f, 0.25f)
                    : i == 2 ? new Color(0.14f, 0.52f, 0.79f)
                    : i == 3 ? new Color(0.08f, 0.72f, 0.98f) : new Color(0.20f, 0.95f, 0.58f);
                if (i == 3)
                    ModelPreview.Draw(emblem, ModelKind.VoidRifle);
                else if (i == 4)
                    ModelPreview.Draw(emblem, ModelKind.AlienSword);
                else
                    Fill(emblem, emblemColor);
                GUI.Label(new Rect(card.x + 6f, card.y + 76f, card.width - 12f, 34f), StoreCosmeticNames[i], menuSmallStyle);
                GUI.Label(new Rect(card.x + 6f, card.y + 110f, card.width - 12f, 26f),
                    owned ? (equipped ? "EQUIPPED" : "OWNED") : (StoreCosmeticPrices[i] + " COINS"),
                    menuBodyStyle);
                Rect action = GetStoreActionRect(i);
                if (DrawFantasyButton(action, owned ? (equipped ? "EQUIPPED" : (i >= 3 ? "EQUIP WEAPON" : "EQUIP")) : "UNLOCK"))
                    PurchaseOrEquipCosmetic(i);
            }
            if (DrawFantasyButton(GetLobbyBackRect(), "BACK TO MENU"))
            {
                ModelPreview.ReleaseAll();
                mode = ScreenMode.MainMenu;
            }
        }

        private Rect GetWeaponArmoryPanelRect()
        {
            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width - 24f * scale, 1080f * scale);
            float height = Mathf.Min(Screen.height - 24f * scale, 720f * scale);
            return new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
        }

        private Rect GetWeaponArmoryCardRect(int index)
        {
            Rect panel = GetWeaponArmoryPanelRect();
            float scale = GetUiScale();
            float pad = 14f * scale;
            float gapX = 9f * scale;
            float gapY = 10f * scale;
            float cardWidth = (panel.width - pad * 2f - gapX * 2f) / 3f;
            float gridTop = panel.y + 92f * scale;
            float footerTop = panel.yMax - 66f * scale;
            float cardHeight = (footerTop - gridTop - gapY) * 0.5f;
            return new Rect(panel.x + pad + (index % 3) * (cardWidth + gapX),
                gridTop + (index / 3) * (cardHeight + gapY), cardWidth, cardHeight);
        }

        private Rect GetWeaponArmoryActionRect(int index)
        {
            Rect card = GetWeaponArmoryCardRect(index);
            float scale = GetUiScale();
            float height = Mathf.Min(32f * scale, card.height * 0.18f);
            return new Rect(card.x + 7f * scale, card.yMax - height - 7f * scale,
                card.width - 14f * scale, height);
        }

        private int GetArmoryIndex(WeaponController.WeaponKind kind)
        {
            for (int i = 0; i < ArmoryWeapons.Length; i++)
                if (ArmoryWeapons[i] == kind) return i;
            return 1;
        }

        private bool IsArmoryWeaponOwned(int index)
        {
            if (index < 2) return true;
            if (PlayerPrefs.GetInt("PW.WeaponOwned." + index, 0) != 0) return true;
            if (index == 4 && PlayerPrefs.GetInt("PW.Reward.VoidRifle", 0) != 0) return true;
            if (index == 5 && PlayerPrefs.GetInt("PW.Reward.AlienSword", 0) != 0) return true;
            return false;
        }

        private void PurchaseOrEquipArmoryWeapon(int index)
        {
            if (index < 0 || index >= ArmoryWeapons.Length) return;
            bool owned = IsArmoryWeaponOwned(index);
            if (!owned)
            {
                int price = ArmoryPrices[index];
                storeCoins = PlayerPrefs.GetInt("PW.StoreCoins", 500);
                if (storeCoins < price)
                {
                    ShowLobbyNotice("NOT ENOUGH COINS  •  PLAY CAMPAIGN TO EARN MORE");
                    return;
                }
                storeCoins -= price;
                PlayerPrefs.SetInt("PW.StoreCoins", storeCoins);
                PlayerPrefs.SetInt("PW.WeaponOwned." + index, 1);
                if (index == 4) PlayerPrefs.SetInt("PW.Reward.VoidRifle", 1);
                if (index == 5) PlayerPrefs.SetInt("PW.Reward.AlienSword", 1);
            }

            selectedStoreWeaponKind = (int)ArmoryWeapons[index];
            PlayerPrefs.SetInt("PW.SelectedWeaponKind", selectedStoreWeaponKind);
            PlayerPrefs.Save();
            ShowLobbyNotice(owned ? (ArmoryNames[index] + " EQUIPPED") : (ArmoryNames[index] + " UNLOCKED"));
        }

        private void DrawWeaponArmory()
        {
            Rect panel = GetWeaponArmoryPanelRect();
            float scale = GetUiScale();
            storeCoins = PlayerPrefs.GetInt("PW.StoreCoins", 500);
            int selectedIndex = Mathf.Clamp(GetArmoryIndex((WeaponController.WeaponKind)selectedStoreWeaponKind), 0, ArmoryWeapons.Length - 1);
            bool owned = IsArmoryWeaponOwned(selectedIndex);
            bool equipped = selectedStoreWeaponKind == (int)ArmoryWeapons[selectedIndex];
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.004f, 0.012f, 0.025f, 0.88f));
            Fill(new Rect(panel.x + 5f * scale, panel.y + 7f * scale, panel.width, panel.height), new Color(0f, 0f, 0f, 0.38f));
            Fill(panel, new Color(0.025f, 0.055f, 0.085f, 0.98f));
            Fill(new Rect(panel.x, panel.y, panel.width, 5f * scale), new Color(0.20f, 0.86f, 0.94f, 1f));
            GUI.Label(new Rect(panel.x + 16f * scale, panel.y + 8f * scale,
                panel.width - 32f * scale, 42f * scale), "WEAPON ARMORY", menuHeaderStyle);
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 48f * scale,
                panel.width - 36f * scale, 26f * scale), "SELECT • INSPECT • EQUIP", menuSmallStyle);
            GUI.Label(new Rect(panel.xMax - 180f * scale, panel.y + 10f * scale,
                164f * scale, 30f * scale), "COINS  " + storeCoins, menuBodyStyle);

            bool landscape = Screen.width >= Screen.height;
            float bodyTop = panel.y + 84f * scale;
            float bodyBottom = panel.yMax - 76f * scale;
            float bodyHeight = bodyBottom - bodyTop;
            float previewWidth = landscape ? panel.width * 0.53f : panel.width * 0.88f;
            float previewHeight = landscape ? bodyHeight * 0.92f : bodyHeight * 0.48f;
            float previewX = landscape ? panel.x + 18f * scale : panel.x + (panel.width - previewWidth) * 0.5f;
            float previewY = landscape ? bodyTop + (bodyHeight - previewHeight) * 0.5f : bodyTop + 2f * scale;
            Rect previewPanel = new Rect(previewX, previewY, previewWidth, previewHeight);
            Fill(previewPanel, new Color(0.045f, 0.11f, 0.15f, 0.94f));
            Fill(new Rect(previewPanel.x, previewPanel.y, previewPanel.width, 4f * scale),
                new Color(0.23f, 0.89f, 0.92f, 1f));
            Rect modelRect = new Rect(previewPanel.x + 18f * scale, previewPanel.y + 14f * scale,
                previewPanel.width - 36f * scale, previewPanel.height - 28f * scale);
            ModelPreview.Draw(modelRect, ArmoryModels[selectedIndex]);

            float arrowSize = Mathf.Clamp(58f * scale, 46f, 76f);
            Rect prev = new Rect(previewPanel.x - arrowSize * 0.48f, previewPanel.center.y - arrowSize * 0.5f,
                arrowSize, arrowSize);
            Rect next = new Rect(previewPanel.xMax - arrowSize * 0.52f, previewPanel.center.y - arrowSize * 0.5f,
                arrowSize, arrowSize);
            if (DrawCarouselArrow(prev, "‹"))
                selectedStoreWeaponKind = (int)ArmoryWeapons[(selectedIndex - 1 + ArmoryWeapons.Length) % ArmoryWeapons.Length];
            if (DrawCarouselArrow(next, "›"))
                selectedStoreWeaponKind = (int)ArmoryWeapons[(selectedIndex + 1) % ArmoryWeapons.Length];

            float infoWidth = landscape ? panel.width * 0.34f : panel.width * 0.90f;
            float infoHeight = landscape ? bodyHeight * 0.88f : bodyHeight * 0.40f;
            float infoX = landscape ? panel.xMax - infoWidth - 18f * scale : panel.x + (panel.width - infoWidth) * 0.5f;
            float infoY = landscape ? bodyTop + (bodyHeight - infoHeight) * 0.5f : previewPanel.yMax + 8f * scale;
            Rect info = new Rect(infoX, infoY, infoWidth, infoHeight);
            Fill(info, new Color(0.035f, 0.075f, 0.11f, 0.96f));
            Fill(new Rect(info.x, info.y, info.width, 3f * scale), new Color(0.82f, 0.61f, 0.25f, 1f));
            GUI.Label(new Rect(info.x + 12f * scale, info.y + 8f * scale, info.width - 24f * scale, 32f * scale),
                ArmoryNames[selectedIndex], menuHeaderStyle);
            GUI.Label(new Rect(info.x + 12f * scale, info.y + 42f * scale, info.width - 24f * scale, 22f * scale),
                ArmoryRoles[selectedIndex] + "  •  " + (owned ? (equipped ? "EQUIPPED" : "OWNED") : "LOCKED"),
                menuSmallStyle);

            string[] statLabels = { "DAMAGE", "FIRE RATE", "MAGAZINE", "RANGE" };
            int[][] weaponStats =
            {
                new[] { 38, 42, 12, 48 }, new[] { 76, 78, 60, 82 },
                new[] { 92, 54, 92, 86 }, new[] { 96, 18, 0, 12 },
                new[] { 88, 72, 66, 94 }, new[] { 100, 12, 0, 8 }
            };
            float[] statY = { 78f, 118f, 158f, 198f };
            for (int i = 0; i < statLabels.Length; i++)
            {
                float y = info.y + statY[i] * scale;
                if (y + 20f * scale > info.yMax - 44f * scale) break;
                GUI.Label(new Rect(info.x + 12f * scale, y, info.width * 0.36f, 20f * scale), statLabels[i], menuSmallStyle);
                Rect track = new Rect(info.x + info.width * 0.40f, y + 6f * scale, info.width * 0.42f, 8f * scale);
                Fill(track, new Color(0.10f, 0.17f, 0.21f, 1f));
                Fill(new Rect(track.x, track.y, track.width * weaponStats[selectedIndex][i] / 100f, track.height),
                    new Color(0.22f, 0.82f, 0.88f, 1f));
            }
            string price = owned ? (equipped ? "CURRENTLY EQUIPPED" : "AVAILABLE TO EQUIP") : ("UNLOCK FOR " + ArmoryPrices[selectedIndex] + " COINS");
            GUI.Label(new Rect(info.x + 12f * scale, info.yMax - 32f * scale, info.width - 24f * scale, 24f * scale),
                price, menuSmallStyle);

            float actionWidth = landscape ? info.width : Mathf.Min(panel.width - 44f * scale, 420f * scale);
            Rect actionRect = new Rect(landscape ? info.center.x - actionWidth * 0.5f : panel.center.x - actionWidth * 0.5f,
                panel.yMax - 66f * scale, actionWidth, 42f * scale);
            string action = equipped ? "EQUIPPED" : (owned ? "EQUIP WEAPON" : "UNLOCK WEAPON");
            if (DrawFantasyButton(actionRect, action, equipped))
                PurchaseOrEquipArmoryWeapon(selectedIndex);

            if (!string.IsNullOrEmpty(lobbyNotice) && Time.unscaledTime < lobbyNoticeUntil)
                GUI.Label(new Rect(panel.x + 12f * scale, panel.yMax - 24f * scale, panel.width - 24f * scale, 20f * scale),
                    lobbyNotice, menuSmallStyle);
            if (DrawFantasyButton(GetLobbyBackRect(), "BACK TO COMMAND", false))
            {
                ModelPreview.ReleaseAll();
                mode = ScreenMode.MainMenu;
            }
        }

        private Rect GetSettingsQualityRect()
        {
            float width = Mathf.Min(Screen.width - 64f, 640f);
            return new Rect((Screen.width - width) * 0.5f, Screen.height * 0.315f, width, 62f);
        }

        private Rect GetSettingsSoundRect()
        {
            float width = Mathf.Min(Screen.width - 64f, 640f);
            return new Rect((Screen.width - width) * 0.5f, Screen.height * 0.425f, width, 62f);
        }

        private Rect GetSettingsViolenceRect()
        {
            float width = Mathf.Min(Screen.width - 64f, 640f);
            return new Rect((Screen.width - width) * 0.5f, Screen.height * 0.535f, width, 62f);
        }

        private void DrawSettingsScreen()
        {
            float width = Mathf.Min(Screen.width - 64f, 700f);
            Rect panel = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.20f, width, Screen.height * 0.58f);
            Fill(panel, new Color(0.025f, 0.055f, 0.085f, 0.94f));
            Fill(new Rect(panel.x, panel.y, panel.width, 6f), new Color(0.95f, 0.69f, 0.20f, 1f));
            GUI.Label(new Rect(panel.x + 20f, panel.y + 12f, panel.width - 40f, 52f), "SETTINGS", menuHeaderStyle);

            GraphicsQualityProfile.QualityTier tier = GraphicsQualityProfile.CurrentTier;
            string qualityLabel = "QUALITY  •  " + tier.ToString().ToUpperInvariant();
            if (DrawFantasyButton(GetSettingsQualityRect(), qualityLabel, tier == GraphicsQualityProfile.QualityTier.High))
                CycleGraphicsQuality();

            if (DrawFantasyButton(GetSettingsSoundRect(), soundEnabled ? "SOUND  •  ON" : "SOUND  •  OFF", soundEnabled))
            {
                soundEnabled = !soundEnabled;
                AudioListener.volume = soundEnabled ? 1f : 0f;
                PlayerPrefs.SetInt("PW.SoundEnabled", soundEnabled ? 1 : 0);
                PlayerPrefs.Save();
            }

            int violenceLevel = BloodFX.Level;
            string violenceLabel = violenceLevel == 0 ? "VIOLENCE  •  OFF"
                : (violenceLevel == 1 ? "VIOLENCE  •  NORMAL" : "VIOLENCE  •  HIGH");
            if (DrawFantasyButton(GetSettingsViolenceRect(), violenceLabel, violenceLevel > 0))
                CycleViolenceLevel();

            GUI.Label(new Rect(panel.x + 24f, panel.y + panel.height - 52f, panel.width - 48f, 34f),
                "QUALITY IS MANUAL • HIGH IS THE DEFAULT", menuSmallStyle);
            if (DrawFantasyButton(GetLobbyBackRect(), "BACK TO MENU")) mode = ScreenMode.MainMenu;
        }

        private void CycleGraphicsQuality()
        {
            int next = ((int)GraphicsQualityProfile.CurrentTier + 1) % 3;
            GraphicsQualityProfile.SetTier((GraphicsQualityProfile.QualityTier)next);
        }

        private void CycleViolenceLevel()
        {
            BloodFX.Level = (BloodFX.Level + 1) % 3;
            PlayerPrefs.SetInt("PW_BLOOD_LEVEL", BloodFX.Level);
            PlayerPrefs.Save();
        }

        private Rect GetGfxVersionRect()
        {
            float scale = GetUiScale();
            Rect safe = GetSafeGuiRect();
            return new Rect(safe.x + 12f * scale, safe.yMax - 30f * scale,
                150f * scale, 24f * scale);
        }

        private void HandleGfxVersionTouches()
        {
            if (!Application.isMobilePlatform || Input.touchCount <= 0) return;
            Rect hitRect = GetGfxVersionRect();
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began) continue;
                Vector2 point = new Vector2(touch.position.x, Screen.height - touch.position.y);
                if (!hitRect.Contains(point)) continue;
                RegisterGfxVersionTap();
                return;
            }
        }

        private void RegisterGfxVersionTap()
        {
            if (Time.unscaledTime - gfxVersionTapWindowStart > 2.5f)
            {
                gfxVersionTapWindowStart = Time.unscaledTime;
                gfxVersionTapCount = 0;
            }
            gfxVersionTapCount++;
            if (gfxVersionTapCount >= 5)
            {
                gfxVersionTapCount = 0;
                gfxStatusVisibleUntil = Time.unscaledTime + 12f;
                StartupCheckpoint.AppendDiagnosticLine(GraphicsQualityProfile.BuildGfxStatusLine());
            }
        }

        private void DrawGfxVersionLabel()
        {
            Rect rect = GetGfxVersionRect();
            bool pressed = GUI.Button(rect, "VERSION  •  2.0", smallStyle);
            if (pressed && !Application.isMobilePlatform) RegisterGfxVersionTap();
            if (Time.unscaledTime < gfxStatusVisibleUntil)
            {
                string status = GraphicsQualityProfile.BuildGfxStatusLine();
                GUI.Label(new Rect(rect.x, rect.y - 48f * GetUiScale(),
                    Mathf.Min(Screen.width - rect.x - 12f, 500f), 46f * GetUiScale()), status, smallStyle);
            }
        }

        private void ContinueFromHeroSelection()
        {
            stageTwoShopOpen = false;

            if (stageNumber == 3)
            {
                // Stage 3 keeps its authored transport arrival and landing point.
                spawnWorld = new Vector2(0f, -97f);
                spawnChosen = true;
                StartupCheckpoint.Set("StageThreeHeroSelection_FixedTransportEntry");
                OpenCampaignWeaponSelection(ScreenMode.HeroSelect);
                return;
            }

            if (stageNumber == 4)
            {
                // Stage 4 keeps its authored mothership landing; only the loadout step
                // is shared with the other campaign stages.
                spawnWorld = Vector2.zero;
                spawnChosen = false;
                OpenCampaignWeaponSelection(ScreenMode.HeroSelect);
                return;
            }

            EnterDropMap();
        }

        private void OpenCampaignWeaponSelection(ScreenMode returnMode)
        {
            selectedStoreWeaponKind = PlayerPrefs.GetInt(
                "PW.SelectedWeaponKind", (int)WeaponController.WeaponKind.AssaultRifle);
            WeaponController.WeaponKind savedKind =
                (WeaponController.WeaponKind)selectedStoreWeaponKind;
            if (!IsCampaignWeaponAvailable(savedKind))
                selectedStoreWeaponKind = (int)WeaponController.WeaponKind.AssaultRifle;

            weaponSelectionReturnMode = returnMode;
            weaponSelectionConfirmedForNextMatch = false;
            mode = ScreenMode.WeaponSelect;
            StartupCheckpoint.Set("Stage" + stageNumber + "_OpenCampaignWeaponSelection");
        }

        private static readonly WeaponController.WeaponKind[] CampaignWeaponChoices =
        {
            WeaponController.WeaponKind.LightPistol,
            WeaponController.WeaponKind.AssaultRifle,
            WeaponController.WeaponKind.HeavyMachineGun,
            WeaponController.WeaponKind.Axe,
            WeaponController.WeaponKind.VoidRifle,
            WeaponController.WeaponKind.AlienSword
        };

        private static readonly string[] CampaignWeaponLabels =
        {
            "LIGHT PISTOL",
            "ASSAULT RIFLE",
            "HEAVY MACHINE GUN",
            "AXE",
            "VOID RIFLE",
            "ALIEN SWORD"
        };

        private bool IsCampaignWeaponAvailable(WeaponController.WeaponKind kind)
        {
            // Stage 4's first interior encounter requires a ranged loadout. Keep
            // melee cards visible but locked there so the selector cannot promise
            // an axe/sword that the match setup would later replace with a rifle.
            if (stageNumber == 4 &&
                (kind == WeaponController.WeaponKind.Axe || kind == WeaponController.WeaponKind.AlienSword))
                return false;

            // The story grants the axe during Stages 2-3. Outside that grant,
            // premium weapons must pass the same ownership check as WeaponController.
            if (kind == WeaponController.WeaponKind.Axe && stageNumber >= 2)
                return true;

            return IsArmoryWeaponOwned(GetArmoryIndex(kind));
        }

        private Rect GetWeaponSelectPanelRect()
        {
            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width - 28f * scale, 900f * scale);
            float height = Mathf.Min(Screen.height - 24f * scale, 580f * scale);
            return new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f,
                width, height);
        }

        private Rect GetWeaponSelectCardRect(int index)
        {
            Rect panel = GetWeaponSelectPanelRect();
            float scale = GetUiScale();
            float pad = 22f * scale;
            float gapX = 9f * scale;
            float gapY = 9f * scale;
            float cardWidth = (panel.width - pad * 2f - gapX * 2f) / 3f;
            float gridTop = panel.y + 118f * scale;
            float footerTop = panel.y + panel.height - 82f * scale;
            float cardHeight = (footerTop - gridTop - gapY) / 2f;
            return new Rect(panel.x + pad + (index % 3) * (cardWidth + gapX),
                gridTop + (index / 3) * (cardHeight + gapY), cardWidth, cardHeight);
        }

        private Rect GetWeaponSelectStartRect()
        {
            Rect panel = GetWeaponSelectPanelRect();
            float scale = GetUiScale();
            float gap = 10f * scale;
            float buttonHeight = 52f * scale;
            float contentWidth = panel.width - 44f * scale - gap;
            float buttonWidth = contentWidth * 0.62f;
            float groupWidth = contentWidth + gap;
            float left = panel.center.x - groupWidth * 0.5f;
            return new Rect(left, panel.yMax - buttonHeight - 12f * scale,
                buttonWidth, buttonHeight);
        }

        private Rect GetWeaponSelectBackRect()
        {
            Rect panel = GetWeaponSelectPanelRect();
            float scale = GetUiScale();
            float gap = 10f * scale;
            float buttonHeight = 52f * scale;
            float contentWidth = panel.width - 44f * scale - gap;
            float startWidth = contentWidth * 0.62f;
            return new Rect(GetWeaponSelectStartRect().xMax + gap,
                panel.yMax - buttonHeight - 12f * scale, contentWidth - startWidth, buttonHeight);
        }

        private void SelectCampaignWeapon(int index)
        {
            if (index < 0 || index >= CampaignWeaponChoices.Length) return;
            WeaponController.WeaponKind kind = CampaignWeaponChoices[index];
            if (!IsCampaignWeaponAvailable(kind)) return;
            // Selection is accepted only when the same ownership/stage rule used
            // by match activation can equip the exact chosen weapon.
            selectedStoreWeaponKind = (int)kind;
            StartupCheckpoint.Set("CampaignWeaponSelected_" + kind);
        }

        private void StartStageFourWithSelectedLoadout()
        {
            // This is now the shared loadout confirmation path for every campaign
            // stage. Keep the existing method name so older menu callbacks remain valid.
            if (startingMatch || weaponSelectionConfirmedForNextMatch) return;
            WeaponController.WeaponKind kind =
                (WeaponController.WeaponKind)selectedStoreWeaponKind;
            if (!IsCampaignWeaponAvailable(kind))
                kind = WeaponController.WeaponKind.AssaultRifle;

            selectedStoreWeaponKind = (int)kind;
            PlayerPrefs.SetInt("PW.SelectedWeaponKind", (int)kind);
            PlayerPrefs.Save();

            // Only Stage 4 overrides the spawn point; every other stage preserves
            // the authored landing/drop point already selected by its own flow.
            if (stageNumber == 4)
            {
                spawnWorld = Vector2.zero;
                spawnChosen = true;
            }

            weaponSelectionConfirmedForNextMatch = true;
            mode = ScreenMode.MainMenu;
            StartupCheckpoint.Set(stageNumber == 4
                ? "StageFourLoadoutConfirmed_StartAtAuthoredEntry"
                : "Stage" + stageNumber + "_LoadoutConfirmed_StartMatch");
            StartMatch();
        }

        private void HandleWeaponSelectTouches()
        {
            if (!Application.isMobilePlatform || Input.touchCount <= 0) return;
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began) continue;
                Vector2 gui = new Vector2(touch.position.x, Screen.height - touch.position.y);
                if (GetWeaponSelectStartRect().Contains(gui))
                {
                    suppressMenuButtonClicksFrame = Time.frameCount;
                    StartStageFourWithSelectedLoadout();
                    return;
                }
                if (GetWeaponSelectBackRect().Contains(gui))
                {
                    suppressMenuButtonClicksFrame = Time.frameCount;
                    mode = weaponSelectionReturnMode;
                    StartupCheckpoint.Set("Stage" + stageNumber + "_WeaponSelection_Back");
                    return;
                }
                for (int weapon = 0; weapon < CampaignWeaponChoices.Length; weapon++)
                {
                    if (!GetWeaponSelectCardRect(weapon).Contains(gui)) continue;
                    suppressMenuButtonClicksFrame = Time.frameCount;
                    SelectCampaignWeapon(weapon);
                    return;
                }
            }
        }

        private void DrawWeaponSelect()
        {
            Rect panel = GetWeaponSelectPanelRect();
            float scale = GetUiScale();
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.005f, 0.015f, 0.03f, 0.88f));
            Fill(new Rect(panel.x + 4f * scale, panel.y + 7f * scale, panel.width, panel.height),
                new Color(0f, 0f, 0f, 0.36f));
            Fill(panel, new Color(0.025f, 0.055f, 0.085f, 0.98f));
            Fill(new Rect(panel.x, panel.y, panel.width, 5f * scale), new Color(0.25f, 0.92f, 0.45f, 1f));
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 12f * scale,
                panel.width - 36f * scale, 42f * scale),
                "STAGE " + stageNumber + "  •  SELECT YOUR WEAPON", menuHeaderStyle);
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 54f * scale,
                panel.width - 36f * scale, 28f * scale),
                "Choose an owned weapon. It will be equipped when this mission begins.", menuSmallStyle);

            for (int i = 0; i < CampaignWeaponChoices.Length; i++)
            {
                Rect card = GetWeaponSelectCardRect(i);
                WeaponController.WeaponKind kind = CampaignWeaponChoices[i];
                bool available = IsCampaignWeaponAvailable(kind);
                bool selected = selectedStoreWeaponKind == (int)kind;
                Fill(card, selected
                    ? new Color(0.08f, 0.28f, 0.24f, 0.98f)
                    : new Color(0.055f, 0.085f, 0.12f, 0.96f));
                Fill(new Rect(card.x, card.y, 4f * scale, card.height),
                    selected ? new Color(0.25f, 0.94f, 0.49f, 1f)
                    : new Color(0.36f, 0.46f, 0.52f, 0.8f));
                GUI.Label(new Rect(card.x + 8f * scale, card.y + 6f * scale,
                    card.width - 16f * scale, 30f * scale), CampaignWeaponLabels[i], menuBodyStyle);

                // The Stage 4 selector previously rendered text-only cards. Draw the
                // same cached 3D weapon models used by the Armory so every choice has
                // a visible, consistent preview, including locked reward weapons.
                Rect modelRect = new Rect(card.x + 14f * scale, card.y + 35f * scale,
                    card.width - 28f * scale, Mathf.Max(36f * scale, card.height - 75f * scale));
                ModelPreview.Draw(modelRect, ArmoryModels[i]);

                string status = !available ? "LOCKED"
                    : selected ? "SELECTED" : "TAP TO SELECT";
                GUI.Label(new Rect(card.x + 8f * scale, card.yMax - 27f * scale,
                    card.width - 16f * scale, 22f * scale), status, menuSmallStyle);
                if (GUI.Button(card, GUIContent.none, GUIStyle.none) && available)
                    SelectCampaignWeapon(i);
            }

            GUI.Label(new Rect(panel.x + 18f * scale, panel.yMax - 88f * scale,
                panel.width - 36f * scale, 24f * scale),
                "CURRENT LOADOUT  •  " + CampaignWeaponLabels[Mathf.Clamp(
                    System.Array.IndexOf(CampaignWeaponChoices, (WeaponController.WeaponKind)selectedStoreWeaponKind),
                    0, CampaignWeaponLabels.Length - 1)], menuSmallStyle);

            if (DrawFantasyButton(GetWeaponSelectStartRect(), "START STAGE " + stageNumber + "  ⚔", true))
                StartStageFourWithSelectedLoadout();
            if (DrawFantasyButton(GetWeaponSelectBackRect(), "BACK", false))
                mode = weaponSelectionReturnMode;
        }

        private void HandleHeroSelectTouches()
        {
            if (!Application.isMobilePlatform || Input.touchCount <= 0)
                return;

            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began)
                    continue;

                Vector2 gui = new Vector2(touch.position.x, Screen.height - touch.position.y);
                Rect safe = GetSafeGuiRect();
                float carouselSize = Mathf.Clamp(58f * GetUiScale(), 46f, 76f);
                float contentTop = GetHeroSelectCardsTop() - 8f * GetUiScale();
                float contentBottom = safe.yMax - 68f * GetUiScale();
                float previewWidth = Screen.width >= Screen.height ? safe.width * 0.46f : safe.width * 0.86f;
                float previewX = Screen.width >= Screen.height ? safe.x + safe.width * 0.20f : safe.x + (safe.width - previewWidth) * 0.5f;
                float previewHeight = Screen.width >= Screen.height ? (contentBottom - contentTop) * 0.94f : (contentBottom - contentTop) * 0.58f;
                float previewY = Screen.width >= Screen.height ? contentTop + ((contentBottom - contentTop) - previewHeight) * 0.5f : contentTop + 4f * GetUiScale();
                Rect previewPanel = new Rect(previewX, previewY, previewWidth, previewHeight);
                Rect prevHero = new Rect(previewPanel.x - carouselSize * 0.52f, previewPanel.center.y - carouselSize * 0.5f, carouselSize, carouselSize);
                Rect nextHero = new Rect(previewPanel.xMax - carouselSize * 0.48f, previewPanel.center.y - carouselSize * 0.5f, carouselSize, carouselSize);
                if (prevHero.Contains(gui))
                {
                    selectedHero = (selectedHero - 1 + HeroNames.Length) % HeroNames.Length;
                    return;
                }
                if (nextHero.Contains(gui))
                {
                    selectedHero = (selectedHero + 1) % HeroNames.Length;
                    return;
                }
                if (stageNumber >= 2 && stageTwoShopOpen)
                {
                    Rect shopBack = new Rect(Screen.width * 0.5f - 160f, Screen.height - 104f, 320f, 62f);
                    if (shopBack.Contains(gui))
                    {
                        stageTwoShopOpen = false;
                        suppressMenuButtonClicksFrame = Time.frameCount;
                    }
                    return;
                }

                for (int hero = 0; hero < HeroNames.Length; hero++)
                {
                    Rect card = GetHeroCardRect(hero);
                    if (!card.Contains(gui))
                        continue;

                    if (IsHeroUnlocked(hero))
                    {
                        selectedHero = hero;
                        StartupCheckpoint.Set("HeroSelectedByTouch");
                    }
                    else
                    {
                        StartupCheckpoint.Set("LockedHeroTouchIgnored_" + hero);
                    }
                    return;
                }

                if (stageNumber >= 2)
                {
                    float gapButtons = 12f;
                    float shopWidth = Mathf.Clamp(Screen.width * 0.16f, 150f, 230f);
                    float continueWidth = Mathf.Min(420f, Screen.width - 64f - shopWidth - gapButtons);
                    float groupWidth = continueWidth + gapButtons + shopWidth;
                    float left = (Screen.width - groupWidth) * 0.5f;
                    Rect continueRect = new Rect(left, Screen.height - 82f, continueWidth, 64f);
                    Rect shopRect = new Rect(continueRect.xMax + gapButtons, continueRect.y, shopWidth, continueRect.height);
                    if (continueRect.Contains(gui))
                    {
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        ContinueFromHeroSelection();
                        StartupCheckpoint.Set("HeroSelectionContinuedByTouch");
                        return;
                    }
                    if (shopRect.Contains(gui))
                    {
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        stageTwoShopOpen = true;
                        StartupCheckpoint.Set("StageTwoCharacterShopOpened");
                        return;
                    }
                }
                else
                {
                    Rect continueRect = new Rect(Screen.width * 0.5f - 210f, Screen.height - 82f, 420f, 64f);
                    if (continueRect.Contains(gui))
                    {
                        suppressMenuButtonClicksFrame = Time.frameCount;
                        EnterDropMap();
                        StartupCheckpoint.Set("HeroSelectionContinuedByTouch");
                        return;
                    }
                }
            }
        }

        private bool DrawCarouselArrow(Rect rect, string glyph)
        {
            float scale = GetUiScale();
            Fill(new Rect(rect.x + 3f * scale, rect.y + 4f * scale, rect.width, rect.height),
                new Color(0f, 0f, 0f, 0.32f));
            Fill(rect, new Color(0.045f, 0.15f, 0.19f, 0.96f));
            Fill(new Rect(rect.x, rect.y, rect.width, 3f * scale),
                new Color(0.22f, 0.86f, 0.92f, 1f));
            return GUI.Button(rect, glyph, menuHeaderStyle);
        }

        private void DrawHeroSelect()
        {
            bool landscape = Screen.width >= Screen.height;
            float scale = GetUiScale();
            Rect safe = GetSafeGuiRect();
            Rect header = GetHeaderRect();
            float top = header.yMax + 8f * scale;
            GUI.Label(new Rect(safe.x + 8f * scale, top, safe.width - 16f * scale, 42f * scale),
                stageNumber >= 2 ? "STAGE " + stageNumber + "  •  SELECT YOUR OPERATOR" : "SELECT YOUR OPERATOR",
                menuHeaderStyle);

            int count = HeroNames.Length;
            selectedHero = Mathf.Clamp(selectedHero, 0, count - 1);
            bool unlocked = IsHeroUnlocked(selectedHero);
            float footerHeight = (landscape ? 54f : 66f) * scale;
            float footerY = safe.yMax - footerHeight - 8f * scale;
            float contentTop = top + 48f * scale;
            float contentBottom = footerY - 12f * scale;
            float contentHeight = Mathf.Max(150f * scale, contentBottom - contentTop);

            // Premium full-body operator stage: the character owns the visual focus.
            float previewWidth = landscape ? safe.width * 0.46f : safe.width * 0.86f;
            float previewHeight = landscape ? contentHeight * 0.94f : contentHeight * 0.58f;
            float previewX = landscape ? safe.x + safe.width * 0.20f : safe.x + (safe.width - previewWidth) * 0.5f;
            float previewY = landscape ? contentTop + (contentHeight - previewHeight) * 0.5f : contentTop + 4f * scale;
            Rect previewPanel = new Rect(previewX, previewY, previewWidth, previewHeight);
            Fill(new Rect(previewPanel.x + 5f * scale, previewPanel.y + 7f * scale,
                previewPanel.width, previewPanel.height), new Color(0f, 0f, 0f, 0.35f));
            Fill(previewPanel, new Color(0.025f, 0.075f, 0.11f, 0.94f));
            Fill(new Rect(previewPanel.x, previewPanel.y, previewPanel.width, 4f * scale),
                new Color(0.22f, 0.88f, 0.93f, 1f));
            Fill(new Rect(previewPanel.x, previewPanel.yMax - 3f * scale, previewPanel.width, 3f * scale),
                new Color(0.82f, 0.61f, 0.25f, 0.9f));

            float arrowSize = Mathf.Clamp(58f * scale, 46f, 76f);
            Rect prev = new Rect(previewPanel.x - arrowSize * 0.52f,
                previewPanel.center.y - arrowSize * 0.5f, arrowSize, arrowSize);
            Rect next = new Rect(previewPanel.xMax - arrowSize * 0.48f,
                previewPanel.center.y - arrowSize * 0.5f, arrowSize, arrowSize);
            if (DrawCarouselArrow(prev, "‹") && count > 0)
                selectedHero = (selectedHero - 1 + count) % count;
            if (DrawCarouselArrow(next, "›") && count > 0)
                selectedHero = (selectedHero + 1) % count;

            Rect figure = new Rect(previewPanel.x + 18f * scale, previewPanel.y + 12f * scale,
                previewPanel.width - 36f * scale, previewPanel.height - 24f * scale);
            DrawHeroPortrait(figure, selectedHero);

            // Operator intel panel.
            float infoWidth = landscape ? safe.width * 0.27f : safe.width * 0.92f;
            float infoHeight = landscape ? contentHeight * 0.82f : contentHeight * 0.30f;
            float infoX = landscape ? safe.xMax - infoWidth - 12f * scale : safe.x + (safe.width - infoWidth) * 0.5f;
            float infoY = landscape ? contentTop + (contentHeight - infoHeight) * 0.5f : previewPanel.yMax + 7f * scale;
            Rect info = new Rect(infoX, infoY, infoWidth, infoHeight);
            Fill(info, new Color(0.025f, 0.06f, 0.09f, 0.96f));
            Fill(new Rect(info.x, info.y, info.width, 3f * scale), new Color(0.82f, 0.61f, 0.25f, 1f));
            GUI.Label(new Rect(info.x + 12f * scale, info.y + 8f * scale,
                info.width - 24f * scale, 24f * scale), "OPERATOR DOSSIER", menuSmallStyle);
            GUI.Label(new Rect(info.x + 12f * scale, info.y + 34f * scale,
                info.width - 24f * scale, 34f * scale), HeroNames[selectedHero], menuHeaderStyle);
            GUI.Label(new Rect(info.x + 12f * scale, info.y + 69f * scale,
                info.width - 24f * scale, 22f * scale),
                unlocked ? (selectedHero == 0 ? "ROYAL COMMAND  •  ACTIVE" : "FIELD OPERATIVE  •  AVAILABLE") : "RESTRICTED OPERATIVE",
                menuSmallStyle);

            string[] statNames = { "POWER", "SPEED", "ARMOR", "TACTICS" };
            int[][] statValues =
            {
                new[] { 92, 72, 88, 90 }, new[] { 66, 88, 58, 86 },
                new[] { 82, 70, 84, 74 }, new[] { 68, 96, 62, 91 },
                new[] { 78, 84, 70, 88 }, new[] { 94, 64, 96, 68 }
            };
            float statTop = info.y + 102f * scale;
            float statGap = Mathf.Max(18f * scale, (info.height - 150f * scale) / 4f);
            for (int i = 0; i < 4; i++)
            {
                float y = statTop + i * statGap;
                GUI.Label(new Rect(info.x + 12f * scale, y, info.width * 0.34f, 20f * scale),
                    statNames[i], menuSmallStyle);
                Rect track = new Rect(info.x + info.width * 0.38f, y + 6f * scale,
                    info.width * 0.50f, 8f * scale);
                Fill(track, new Color(0.10f, 0.17f, 0.21f, 1f));
                Fill(new Rect(track.x, track.y, track.width * statValues[selectedHero][i] / 100f, track.height),
                    i == 0 ? new Color(0.91f, 0.61f, 0.23f, 1f) : new Color(0.20f, 0.82f, 0.88f, 1f));
                GUI.Label(new Rect(track.xMax + 4f * scale, y, 28f * scale, 20f * scale),
                    statValues[selectedHero][i].ToString(), menuSmallStyle);
            }

            string unlockState = unlocked ? "STATUS  •  READY FOR DEPLOYMENT"
                : (selectedHero == 1 ? "UNLOCK  •  RESCUE IN STAGE 1" : "STATUS  •  LOCKED");
            GUI.Label(new Rect(info.x + 12f * scale, info.yMax - 28f * scale,
                info.width - 24f * scale, 22f * scale), unlockState, menuSmallStyle);

            GUI.Label(new Rect(safe.x + 8f * scale, footerY - 24f * scale, safe.width - 16f * scale, 20f * scale),
                (selectedHero + 1) + " / " + count + "   •   TAP ARROWS TO BROWSE OPERATORS",
                menuSmallStyle);
            string continueLabel = stageNumber >= 2
                ? (stageNumber == 3 ? "CONTINUE TO TRANSPORT"
                    : stageNumber == 4 ? "CONTINUE TO WEAPON SELECT"
                    : (selectedHero == stageTwoOriginalHero ? "KEEP CURRENT HERO  •  CONTINUE" : "USE SELECTED HERO  •  CONTINUE"))
                : "SELECT SPAWN POINT";
            if (stageNumber >= 2)
            {
                float gap = 10f * scale;
                float shopWidth = Mathf.Clamp(safe.width * 0.18f, 138f * scale, 220f * scale);
                float continueWidth = Mathf.Max(150f * scale, safe.width - shopWidth - gap - 36f * scale);
                float total = continueWidth + gap + shopWidth;
                float x = safe.x + (safe.width - total) * 0.5f;
                if (DrawFantasyButton(new Rect(x, footerY, continueWidth, footerHeight),
                    unlocked ? continueLabel : "OPERATIVE LOCKED  •  COMPLETE REQUIRED OBJECTIVE", unlocked) && unlocked)
                    ContinueFromHeroSelection();
                if (DrawFantasyButton(new Rect(x + continueWidth + gap, footerY, shopWidth, footerHeight), "HERO SHOP", false))
                    stageTwoShopOpen = true;
            }
            else
            {
                float buttonWidth = Mathf.Min(380f * scale, safe.width - 36f * scale);
                if (DrawFantasyButton(new Rect(safe.center.x - buttonWidth * 0.5f, footerY, buttonWidth, footerHeight),
                    unlocked ? continueLabel : "OPERATIVE LOCKED  •  COMPLETE REQUIRED OBJECTIVE", unlocked) && unlocked)
                    EnterDropMap();
            }
        }
        private void DrawCharacterShop()
        {
            Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.01f, 0.025f, 0.05f, 0.86f));
            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width - 48f, 780f);
            float height = Mathf.Min(Screen.height - 56f, 430f);
            Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
            Fill(panel, new Color(0.04f, 0.07f, 0.11f, 0.98f));
            Fill(new Rect(panel.x, panel.y, panel.width, 6f * scale), new Color(0.96f, 0.70f, 0.20f, 1f));
            GUI.Label(new Rect(panel.x + 20f, panel.y + 24f, panel.width - 40f, 58f),
                "✦  HERO ARMORY  ✦", menuHeaderStyle);
            GUI.Label(new Rect(panel.x + 30f, panel.y + 102f, panel.width - 60f, 68f),
                "Premium characters will appear here.", menuBodyStyle);
            GUI.Label(new Rect(panel.x + 30f, panel.y + 174f, panel.width - 60f, 94f),
                "PURCHASES ARE NOT CONNECTED IN THIS BUILD\nNo payment will be attempted and no character will be charged or unlocked.", menuSmallStyle);
            Fill(new Rect(panel.x + 28f, panel.y + height - 88f, panel.width - 56f, 1.5f * scale),
                new Color(0.86f, 0.68f, 0.30f, 0.72f));
            Rect back = new Rect(Screen.width * 0.5f - 160f, Screen.height - 104f, 320f, 62f);
            if (DrawFantasyButton(back, "BACK TO HERO SELECTION", true))
                stageTwoShopOpen = false;
        }

        private bool IsAnahitaUnlocked()
        {
            // PlayerPrefs is the durable unlock state; GameBootstrap's runtime flag is
            // retained as a same-session fallback for existing in-flight rescues.
            return PlayerPrefs.GetInt("PW.AnahitaUnlocked", 0) != 0 ||
                (gameBootstrap != null && gameBootstrap.VillageGirlRescued);
        }

        private bool IsHeroUnlocked(int index)
        {
            if (index == 0)
                return true;
            // Anahita remains a story rescue reward. Three additional 3D hero
            // archetypes are now selectable from the start: Pars Guard, Royal Scout
            // and Silk Warrior. Desert Knight remains a later unlock.
            if (index >= 2 && index <= 4)
                return true;
            return index == 1 && stageNumber >= 2 && IsAnahitaUnlocked();
        }

        private void CheckStageOneGirlRescue()
        {
            if (stageNumber != 1 || player == null || gameBootstrap == null ||
                gameBootstrap.VillageGirlRescued || player.IsDefeated)
                return;

            if (gameBootstrap.TryRescueVillageGirl(player.transform.position))
            {
                PlayerRankProgression.AddExperienceOnce("PW.StageOneRescueRankReward", 100);
                girlRescueNoticeUntil = Time.unscaledTime + 4.5f;
            }
        }

        private void DrawGirlRescueNotice()
        {
            if (Time.unscaledTime >= girlRescueNoticeUntil)
                return;

            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width - 36f, 720f);
            float height = 86f * scale;
            Rect notice = new Rect((Screen.width - width) * 0.5f, Screen.height * 0.28f, width, height);
            Fill(notice, new Color(0.025f, 0.045f, 0.065f, 0.94f));
            Fill(new Rect(notice.x, notice.y, notice.width, 4f * scale), new Color(0.98f, 0.72f, 0.22f, 1f));
            GUI.Label(new Rect(notice.x + 12f, notice.y + 5f * scale, notice.width - 24f, 38f * scale),
                "ANAHITA RESCUED!", menuButtonStyle);
            GUI.Label(new Rect(notice.x + 12f, notice.y + 45f * scale, notice.width - 24f, 31f * scale),
                "SHE WILL BE AVAILABLE FOR STAGE 2", menuSmallStyle);
        }

        private void DrawHeroCard(Rect rect, int index, bool selected, bool unlocked)
        {
            float scale = GetUiScale();
            Color panel = selected
                ? new Color(0.16f, 0.31f, 0.43f, 0.98f)
                : new Color(0.045f, 0.09f, 0.14f, 0.96f);
            Fill(rect, selected ? new Color(1f, 0.75f, 0.22f, 1f) : new Color(0.36f, 0.48f, 0.58f, 1f));
            Fill(new Rect(rect.x + 3f * scale, rect.y + 3f * scale,
                rect.width - 6f * scale, rect.height - 6f * scale), panel);
            Fill(new Rect(rect.x + 3f * scale, rect.y + 3f * scale,
                rect.width - 6f * scale, 5f * scale),
                selected ? new Color(0.98f, 0.70f, 0.16f) : new Color(0.30f, 0.43f, 0.55f));

            bool compact = rect.height < 160f * scale;
            float nameOffset = (compact ? 36f : 58f) * scale;
            float stateOffset = (compact ? 18f : 30f) * scale;
            Rect figure = new Rect(rect.x + rect.width * 0.04f, rect.y + 6f * scale,
                rect.width * 0.92f, Mathf.Max(38f * scale, rect.height - nameOffset - 12f * scale));
            DrawHeroPortrait(figure, index);

            float nameHeight = (compact ? 17f : 25f) * scale;
            float stateHeight = (compact ? 16f : 23f) * scale;
            GUI.Label(new Rect(rect.x + 5f * scale, rect.yMax - nameOffset,
                rect.width - 10f * scale, nameHeight), HeroNames[index], menuSmallStyle);

            string state = selected && unlocked ? "✦ SELECTED ✦" : (unlocked ? "TAP TO SELECT" : "LOCKED");
            GUI.Label(new Rect(rect.x + 5f * scale, rect.yMax - stateOffset,
                rect.width - 10f * scale, stateHeight), state, menuSmallStyle);

            if (!unlocked)
            {
                Fill(rect, new Color(0.015f, 0.025f, 0.04f, 0.18f));
                GUI.Label(new Rect(rect.x + 6f * scale, rect.center.y - 12f * scale,
                    rect.width - 12f * scale, 28f * scale), "LOCKED", menuButtonStyle);
                string hint = index == 5 ? "RESCUE IN STAGE 1" : "COMING SOON";
                GUI.Label(new Rect(rect.x + 6f * scale, rect.center.y + 18f * scale,
                    rect.width - 12f * scale, 24f * scale), hint, menuSmallStyle);
            }
        }

        private Rect GetHeroCardRect(int index)
        {
            bool portrait = Screen.height > Screen.width * 1.18f;
            int columns = portrait ? 2 : 3;
            int rows = portrait ? 3 : 2;
            float scale = GetUiScale();
            Rect safe = GetSafeGuiRect();
            float gap = (portrait ? 12f : 10f) * scale;
            float sideMargin = (portrait ? 22f : 18f) * scale;

            float top = GetHeroSelectCardsTop();
            float footerHeight = (portrait ? 62f : 48f) * scale;
            float footerBottom = 10f * scale;
            float bottom = safe.yMax - footerHeight - footerBottom;
            float totalWidth = Mathf.Max(0f, safe.width - sideMargin * 2f);
            float cardWidth = (totalWidth - gap * (columns - 1)) / columns;
            float cardHeight = Mathf.Max(82f * scale,
                (bottom - top - gap * (rows - 1)) / rows);
            float startX = safe.x + (safe.width - totalWidth) * 0.5f;
            return new Rect(
                startX + (index % columns) * (cardWidth + gap),
                top + (index / columns) * (cardHeight + gap),
                cardWidth,
                cardHeight);
        }

        private float GetHeroSelectCardsTop()
        {
            float scale = GetUiScale();
            Rect header = GetHeaderRect();
            float titleTop = header.yMax + 8f * scale;
            float titleHeight = 40f * scale;
            float hintTop = titleTop + titleHeight + 2f * scale;
            float hintHeight = 26f * scale;
            return hintTop + hintHeight + 8f * scale;
        }

        private void EnsureHeroPortraitDisc()
        {
            if (heroPortraitDisc != null)
                return;

            const int size = 64;
            Color32[] pixels = new Color32[size * size];
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
            float radius = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), center);
                    float alpha = Mathf.Clamp01((radius - distance) * 1.5f + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255,
                        (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }

            heroPortraitDisc = new Texture2D(size, size, TextureFormat.RGBA32, false);
            heroPortraitDisc.name = "PersiaWarHeroPortraitDisc";
            heroPortraitDisc.hideFlags = HideFlags.HideAndDontSave;
            heroPortraitDisc.wrapMode = TextureWrapMode.Clamp;
            heroPortraitDisc.filterMode = FilterMode.Bilinear;
            heroPortraitDisc.SetPixels32(pixels);
            heroPortraitDisc.Apply(false, true);
        }

        private void DrawPortraitOval(Rect rect, Color color)
        {
            EnsureHeroPortraitDisc();
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, heroPortraitDisc, ScaleMode.StretchToFill, true);
            GUI.color = old;
        }

        private void DrawHeroPortrait(Rect rect, int index)
        {
            // Show a live render of the same 3D character archetype used by gameplay,
            // rather than the old flat hand-drawn face that did not match the player.
            ModelPreview.DrawHero(rect, index);
            return;

            float faceWidth = Mathf.Min(rect.width * 0.56f, rect.height * 0.74f);
            float faceHeight = faceWidth * 1.16f;
            Vector2 faceCenter = new Vector2(rect.center.x, rect.y + rect.height * 0.43f);
            float shoulders = Mathf.Min(rect.width * 0.92f, faceWidth * 1.75f);
            float shoulderHeight = Mathf.Max(12f, rect.height * 0.31f);

            // Chest and neck silhouette, then hair/helmet, then the face itself.
            DrawPortraitOval(new Rect(faceCenter.x - shoulders * 0.56f,
                faceCenter.y + faceHeight * 0.38f, shoulders * 0.62f, shoulderHeight), HeroPortraitOutfit[index]);
            DrawPortraitOval(new Rect(faceCenter.x - shoulders * 0.06f,
                faceCenter.y + faceHeight * 0.38f, shoulders * 0.62f, shoulderHeight), HeroPortraitOutfit[index]);
            Fill(new Rect(faceCenter.x - faceWidth * 0.15f, faceCenter.y + faceHeight * 0.24f,
                faceWidth * 0.30f, faceHeight * 0.38f), new Color(0.66f, 0.43f, 0.31f));
            Fill(new Rect(faceCenter.x - faceWidth * 0.48f, faceCenter.y + faceHeight * 0.50f,
                faceWidth * 0.96f, Mathf.Max(3f, faceHeight * 0.055f)), new Color(0.82f, 0.63f, 0.24f));

            DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.59f,
                faceCenter.y - faceHeight * 0.56f, faceWidth * 1.18f, faceHeight * 1.18f),
                HeroPortraitHeadwear[index]);
            Color skin = new Color(0.78f, 0.54f, 0.40f);
            DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.43f,
                faceCenter.y - faceHeight * 0.43f, faceWidth * 0.86f, faceHeight * 0.94f), skin);

            // Ears.
            DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.51f,
                faceCenter.y - faceHeight * 0.02f, faceWidth * 0.17f, faceHeight * 0.24f), skin);
            DrawPortraitOval(new Rect(faceCenter.x + faceWidth * 0.34f,
                faceCenter.y - faceHeight * 0.02f, faceWidth * 0.17f, faceHeight * 0.24f), skin);

            // Eyes, brows, nose and mouth.
            float eyeY = faceCenter.y - faceHeight * 0.04f;
            for (int side = -1; side <= 1; side += 2)
            {
                float eyeX = faceCenter.x + side * faceWidth * 0.17f;
                DrawPortraitOval(new Rect(eyeX - faceWidth * 0.055f, eyeY,
                    faceWidth * 0.11f, faceHeight * 0.085f), Color.white);
                DrawPortraitOval(new Rect(eyeX - faceWidth * 0.025f, eyeY + faceHeight * 0.018f,
                    faceWidth * 0.05f, faceHeight * 0.055f), new Color(0.07f, 0.09f, 0.10f));
                Fill(new Rect(eyeX - faceWidth * 0.075f, eyeY - faceHeight * 0.055f,
                    faceWidth * 0.15f, Mathf.Max(1.5f, faceHeight * 0.025f)), HeroPortraitHeadwear[index] * 0.7f);
            }
            Fill(new Rect(faceCenter.x - faceWidth * 0.018f, faceCenter.y + faceHeight * 0.02f,
                faceWidth * 0.036f, faceHeight * 0.13f), new Color(0.60f, 0.37f, 0.28f));
            Fill(new Rect(faceCenter.x - faceWidth * 0.08f, faceCenter.y + faceHeight * 0.20f,
                faceWidth * 0.16f, Mathf.Max(1.5f, faceHeight * 0.025f)), new Color(0.36f, 0.15f, 0.13f));

            if (index == 0)
            {
                // Ardeshir: beard, steel helmet, gold brow trim and crest.
                DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.31f,
                    faceCenter.y + faceHeight * 0.15f, faceWidth * 0.62f, faceHeight * 0.34f),
                    new Color(0.12f, 0.075f, 0.055f));
                DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.61f,
                    faceCenter.y - faceHeight * 0.66f, faceWidth * 1.22f, faceHeight * 0.36f), HeroPortraitHeadwear[index]);
                Fill(new Rect(faceCenter.x - faceWidth * 0.57f, faceCenter.y - faceHeight * 0.43f,
                    faceWidth * 1.14f, Mathf.Max(2f, faceHeight * 0.055f)), new Color(0.94f, 0.70f, 0.22f));
                Fill(new Rect(faceCenter.x - faceWidth * 0.035f, faceCenter.y - faceHeight * 0.79f,
                    faceWidth * 0.07f, faceHeight * 0.22f), new Color(0.73f, 0.12f, 0.15f));
            }
            else if (index == 1)
            {
                // Anahita: long dark hair, a forehead diadem and a magenta jewel.
                DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.58f,
                    faceCenter.y - faceHeight * 0.06f, faceWidth * 0.22f, faceHeight * 0.62f), HeroPortraitHeadwear[index]);
                DrawPortraitOval(new Rect(faceCenter.x + faceWidth * 0.36f,
                    faceCenter.y - faceHeight * 0.06f, faceWidth * 0.22f, faceHeight * 0.62f), HeroPortraitHeadwear[index]);
                Fill(new Rect(faceCenter.x - faceWidth * 0.44f, faceCenter.y - faceHeight * 0.46f,
                    faceWidth * 0.88f, Mathf.Max(2f, faceHeight * 0.045f)), new Color(0.91f, 0.69f, 0.25f));
                DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.07f,
                    faceCenter.y - faceHeight * 0.49f, faceWidth * 0.14f, faceHeight * 0.13f),
                    new Color(0.83f, 0.18f, 0.48f));
            }
            else if (index == 2)
            {
                // Pars Guard: olive steel helmet and dark visor.
                DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.58f,
                    faceCenter.y - faceHeight * 0.64f, faceWidth * 1.16f, faceHeight * 0.40f), HeroPortraitHeadwear[index]);
                Fill(new Rect(faceCenter.x - faceWidth * 0.51f, eyeY + faceHeight * 0.08f,
                    faceWidth * 1.02f, faceHeight * 0.09f), new Color(0.07f, 0.09f, 0.10f));
            }
            else if (index == 3)
            {
                // Royal Scout: hood-like wrap and scarf across the lower face.
                Fill(new Rect(faceCenter.x - faceWidth * 0.48f, faceCenter.y + faceHeight * 0.18f,
                    faceWidth * 0.96f, faceHeight * 0.18f), new Color(0.67f, 0.55f, 0.34f));
                Fill(new Rect(faceCenter.x - faceWidth * 0.47f, faceCenter.y - faceHeight * 0.46f,
                    faceWidth * 0.94f, Mathf.Max(2f, faceHeight * 0.045f)), new Color(0.73f, 0.60f, 0.36f));
            }
            else if (index == 4)
            {
                // Silk Warrior: violet head wrap, gold edge and a red side sash.
                Fill(new Rect(faceCenter.x - faceWidth * 0.47f, faceCenter.y - faceHeight * 0.43f,
                    faceWidth * 0.94f, Mathf.Max(2f, faceHeight * 0.06f)), new Color(0.88f, 0.67f, 0.24f));
                Fill(new Rect(faceCenter.x + faceWidth * 0.25f, faceCenter.y - faceHeight * 0.26f,
                    faceWidth * 0.24f, faceHeight * 0.46f), new Color(0.64f, 0.11f, 0.18f));
            }
            else
            {
                // Desert Knight: khaki helmet and olive face guard.
                DrawPortraitOval(new Rect(faceCenter.x - faceWidth * 0.58f,
                    faceCenter.y - faceHeight * 0.65f, faceWidth * 1.16f, faceHeight * 0.40f), HeroPortraitHeadwear[index]);
                Fill(new Rect(faceCenter.x - faceWidth * 0.46f, faceCenter.y + faceHeight * 0.15f,
                    faceWidth * 0.92f, faceHeight * 0.21f), new Color(0.20f, 0.25f, 0.15f));
                Fill(new Rect(faceCenter.x - faceWidth * 0.49f, faceCenter.y - faceHeight * 0.45f,
                    faceWidth * 0.98f, Mathf.Max(2f, faceHeight * 0.055f)), new Color(0.86f, 0.66f, 0.23f));
            }
        }

                private void DrawDropMap()
        {
            if (stageNumber >= 2)
            {
                DrawStageTwoDropMap();
                return;
            }
            GUI.Label(new Rect(0f, 121f, Screen.width, 58f), "DROP INTO THE CITY", menuHeaderStyle);
            GUI.Label(new Rect(24f, 176f, Screen.width - 48f, 36f), "TAP ANY OPEN LOCATION TO CHOOSE WHERE YOU START", menuSmallStyle);

            float size = Mathf.Min(Screen.width - 70f, Screen.height - 330f);
            Rect mapRect = new Rect((Screen.width - size) * 0.5f, 220f, size, size);
            const float mapTiltDegrees = 7f;
            GUIUtility.RotateAroundPivot(mapTiltDegrees, mapRect.center);
            DrawTacticalMap(mapRect);
            if (spawnChosen)
            {
                Vector2 point = WorldToMap(spawnWorld, mapRect);
                DrawCircle(point, 16f, new Color(1f, 0.82f, 0.18f, 0.95f));
                GUI.Label(new Rect(point.x - 65f, point.y + 18f, 130f, 28f), "YOU START HERE", smallStyle);
            }
            GUIUtility.RotateAroundPivot(-mapTiltDegrees, mapRect.center);

            // Inverse-rotate taps so the selected world point stays aligned with the tilted map.
            GUIStyle mapTouchStyle = GUIStyle.none;
            if (GUI.Button(mapRect, GUIContent.none, mapTouchStyle))
            {
                Vector2 p = InverseRotateMapPoint(Event.current.mousePosition, mapRect, mapTiltDegrees);
                spawnWorld = MapPointToWorld(p, mapRect);
                spawnChosen = true;
                Debug.Log("PERSIA_FLOW: Spawn selected on real-city map " + spawnWorld);
            }

            Rect hint = new Rect(24f, Screen.height - 100f, Screen.width - 48f, 34f);
            GUI.Label(hint, spawnChosen ? "SPAWN POINT LOCKED  •  PRESS START MATCH" : "CHOOSE AN OPEN LOCATION TO START", menuSmallStyle);

            Rect start = new Rect(Screen.width * 0.5f - 180f, Screen.height - 64f, 360f, 52f);
            GUI.enabled = spawnChosen;
            if (DrawFantasyButton(start, "START MATCH  ⚔", true))
                StartMatch();
            GUI.enabled = true;
        }

        private void DrawTacticalMap(Rect rect)
        {
            if (gameBootstrap == null)
                gameBootstrap = FindFirstObjectByType<GameBootstrap>(FindObjectsInactive.Include);
            DrawStageOneCityMap(rect, gameBootstrap);
        }

        private float GetStageOneMapHalfExtent()
        {
            if (gameBootstrap == null)
                gameBootstrap = FindFirstObjectByType<GameBootstrap>(FindObjectsInactive.Include);
            return gameBootstrap != null
                ? Mathf.Max(96f, gameBootstrap.StageOneMapWorldHalfExtent)
                : 110.4f;
        }

        private Vector2 WorldToStageOneMap(Vector2 world, Rect rect)
        {
            float half = GetStageOneMapHalfExtent();
            float x = Mathf.InverseLerp(-half, half, world.x);
            float y = Mathf.InverseLerp(half, -half, world.y);
            return new Vector2(rect.x + x * rect.width, rect.y + y * rect.height);
        }

        private Vector2 StageOneMapPointToWorld(Vector2 point, Rect rect)
        {
            float half = GetStageOneMapHalfExtent();
            float u = Mathf.Clamp01((point.x - rect.x) / rect.width);
            float v = Mathf.Clamp01((point.y - rect.y) / rect.height);
            return new Vector2(Mathf.Lerp(-half, half, u), Mathf.Lerp(half, -half, v));
        }

        private void DrawStageOneCityMap(Rect rect, GameBootstrap world)
        {
            bool hasLiveGeometry = world != null && world.HasStageOneMapData;
            float half = hasLiveGeometry ? world.StageOneMapWorldHalfExtent : 110.4f;
            Fill(rect, new Color(0.43f, 0.49f, 0.39f, 1f));

            // Main roads and local alleys share their exact center-line geometry
            // with the 3D city. Broad arterial roads receive sidewalks; narrow
            // residential alleys remain compact asphalt/dirt connectors.
            int roadCount = hasLiveGeometry
                ? Mathf.Min(world.StageOneMapRoadStarts.Count,
                    Mathf.Min(world.StageOneMapRoadEnds.Count, world.StageOneMapRoadWidths.Count))
                : 0;
            if (hasLiveGeometry)
            {
                for (int i = 0; i < roadCount; i++)
                {
                    Vector3 start = world.StageOneMapRoadStarts[i];
                    Vector3 end = world.StageOneMapRoadEnds[i];
                    float width = world.StageOneMapRoadWidths[i];
                    if (width >= 8f)
                    {
                        DrawStageOneMapSegment(rect, half, start, end, width + 2f,
                            new Color(0.72f, 0.69f, 0.59f, 1f));
                        DrawStageOneMapSegment(rect, half, start, end, width,
                            new Color(0.25f, 0.29f, 0.31f, 1f));
                    }
                    else
                    {
                        DrawStageOneMapSegment(rect, half, start, end, width + 0.7f,
                            new Color(0.39f, 0.34f, 0.27f, 1f));
                        DrawStageOneMapSegment(rect, half, start, end, width,
                            new Color(0.55f, 0.47f, 0.36f, 1f));
                    }
                }
            }
            else
            {
                const float worldSize = 220.8f;
                const float roadWidth = 10f;
                for (float road = -worldSize * 0.5f + roadWidth * 0.5f;
                     road <= worldSize * 0.5f; road += 24f)
                {
                    DrawStageOneMapSegment(rect, half, new Vector3(road, 0f, -half),
                        new Vector3(road, 0f, half), roadWidth + 2f,
                        new Color(0.72f, 0.69f, 0.59f, 1f));
                    DrawStageOneMapSegment(rect, half, new Vector3(road, 0f, -half),
                        new Vector3(road, 0f, half), roadWidth,
                        new Color(0.25f, 0.29f, 0.31f, 1f));
                    DrawStageOneMapSegment(rect, half, new Vector3(-half, 0f, road),
                        new Vector3(half, 0f, road), roadWidth + 2f,
                        new Color(0.72f, 0.69f, 0.59f, 1f));
                    DrawStageOneMapSegment(rect, half, new Vector3(-half, 0f, road),
                        new Vector3(half, 0f, road), roadWidth,
                        new Color(0.25f, 0.29f, 0.31f, 1f));
                }
            }

            // Parks and the civic square are placed at the exact coordinates and
            // dimensions used by GameBootstrap.BuildAndroidParkAndSquare.
            if (hasLiveGeometry)
            {
                for (int i = 0; i < world.StageOneMapGreenCenters.Count &&
                     i < world.StageOneMapGreenSizes.Count; i++)
                    DrawStageOneMapPatch(rect, half, world.StageOneMapGreenCenters[i],
                        world.StageOneMapGreenSizes[i],
                        world.StageOneMapGreenColors[i], new Color(0.13f, 0.24f, 0.12f, 1f));

                for (int i = 0; i < world.StageOneMapPlazaCenters.Count &&
                     i < world.StageOneMapPlazaSizes.Count; i++)
                    DrawStageOneMapPatch(rect, half, world.StageOneMapPlazaCenters[i],
                        world.StageOneMapPlazaSizes[i], new Color(0.65f, 0.61f, 0.52f, 1f),
                        new Color(0.31f, 0.26f, 0.19f, 1f));
            }
            else
            {
                DrawStageOneMapPatch(rect, half, new Vector3(17f, 0f, -7f),
                    new Vector3(15f, 0.16f, 15f), new Color(0.22f, 0.36f, 0.20f, 1f),
                    new Color(0.13f, 0.24f, 0.12f, 1f));
                DrawStageOneMapPatch(rect, half, new Vector3(-7f, 0f, 41f),
                    new Vector3(15f, 0.16f, 15f), new Color(0.65f, 0.61f, 0.52f, 1f),
                    new Color(0.31f, 0.26f, 0.19f, 1f));
            }

            // The live map uses actual building centers and footprint half-extents.
            // A deterministic builder-matched fallback is available before world boot.
            int buildingCount = hasLiveGeometry
                ? Mathf.Min(world.StageOneMapBuildingCenters.Count, world.StageOneMapBuildingHalfExtents.Count)
                : AndroidMinimapBuildingPoints.Length;
            for (int i = 0; i < buildingCount; i++)
            {
                Vector3 center;
                Vector2 halfSize;
                if (hasLiveGeometry)
                {
                    center = world.StageOneMapBuildingCenters[i];
                    halfSize = world.StageOneMapBuildingHalfExtents[i];
                }
                else
                {
                    float wr = Mathf.Abs(Mathf.Sin((i + 1) * 12.9898f));
                    float hr = Mathf.Abs(Mathf.Sin((i + 1) * 78.233f));
                    float dr = Mathf.Abs(Mathf.Sin((i + 1) * 39.425f));
                    bool warehouse = i == 4 || i == 9 || i == 11 || i == 16;
                    bool villa = !warehouse && (i % 5 == 1 || i % 7 == 4);
                    float footprint = Mathf.Lerp(7.2f, 10.2f, wr);
                    float depth = Mathf.Lerp(6.8f, 9.8f, dr);
                    if (i >= 22)
                    {
                        footprint = Mathf.Lerp(6.5f, 8.2f, wr);
                        depth = Mathf.Lerp(6.0f, 7.8f, dr);
                    }
                    else if (i >= 18 && i <= 21)
                    {
                        footprint = Mathf.Lerp(7.5f, 9.8f, wr);
                        depth = Mathf.Lerp(6.8f, 9.2f, dr);
                    }
                    if (villa)
                    {
                        footprint = Mathf.Lerp(7.8f, 9.4f, wr);
                        depth = Mathf.Lerp(7.0f, 8.5f, dr);
                    }
                    if (i == 0 || i == 7 || i == 13)
                        footprint = Mathf.Max(footprint, 10.2f);
                    if (warehouse)
                    {
                        footprint = Mathf.Lerp(9.4f, 10.4f, wr);
                        depth = Mathf.Lerp(8.2f, 10.0f, dr);
                    }
                    center = new Vector3(AndroidMinimapBuildingPoints[i].x, 0f,
                        AndroidMinimapBuildingPoints[i].y);
                    halfSize = new Vector2(footprint * 0.5f, depth * 0.5f);
                }

                Vector2 point = WorldToStageOneMap(new Vector2(center.x, center.z), rect);
                float w = halfSize.x * rect.width / (half * 2f);
                float h = halfSize.y * rect.height / (half * 2f);
                Rect footprintRect = new Rect(point.x - w, point.y - h, w * 2f, h * 2f);
                Fill(new Rect(footprintRect.x - 1.5f, footprintRect.y - 1.5f,
                    footprintRect.width + 3f, footprintRect.height + 3f),
                    new Color(0.15f, 0.09f, 0.045f, 1f));
                Color wall = i == 4 || i == 9 || i == 11 || i == 16
                    ? new Color(0.58f, 0.48f, 0.36f, 1f)
                    : (i % 3 == 0 ? new Color(0.78f, 0.60f, 0.39f, 1f)
                    : new Color(0.86f, 0.68f, 0.46f, 1f));
                Fill(footprintRect, wall);
                Fill(new Rect(footprintRect.x + footprintRect.width * 0.12f,
                    footprintRect.y + footprintRect.height * 0.10f,
                    footprintRect.width * 0.76f, Mathf.Max(1f, footprintRect.height * 0.10f)),
                    new Color(0.94f, 0.77f, 0.54f, 1f));
            }

            if (hasLiveGeometry)
            {
                for (int i = 0; i < world.StageOneMapTreePositions.Count; i++)
                    DrawStageOneMapTree(rect, half, world.StageOneMapTreePositions[i]);
            }
            else
            {
                Vector2[] treePoints =
                {
                    new Vector2(-30f, -30f), new Vector2(30f, 30f),
                    new Vector2(-30f, 30f), new Vector2(30f, -30f),
                    new Vector2(-66f, 0f), new Vector2(66f, 0f),
                    new Vector2(0f, 66f), new Vector2(0f, -66f),
                    new Vector2(11.5f, -2f), new Vector2(22.5f, -2f)
                };
                for (int i = 0; i < treePoints.Length; i++)
                    DrawStageOneMapTree(rect, half, new Vector3(treePoints[i].x, 0f, treePoints[i].y));
            }

            GUI.Label(new Rect(rect.x + 8f, rect.y + 7f, rect.width - 16f, 24f),
                "PERSIA WAR  •  CITY STREETS  •  PARK  •  HOUSES", smallStyle);
        }

        private void DrawStageOneMapPatch(Rect rect, float half, Vector3 center, Vector3 size,
            Color fill, Color outline)
        {
            Vector2 point = WorldToStageOneMap(new Vector2(center.x, center.z), rect);
            float width = Mathf.Max(1f, size.x * rect.width / (half * 2f));
            float height = Mathf.Max(1f, size.z * rect.height / (half * 2f));
            Rect patch = new Rect(point.x - width * 0.5f, point.y - height * 0.5f, width, height);
            Fill(new Rect(patch.x - 1.1f, patch.y - 1.1f,
                patch.width + 2.2f, patch.height + 2.2f), outline);
            Fill(patch, fill);
        }

        private void DrawStageOneMapTree(Rect rect, float half, Vector3 tree)
        {
            Vector2 point = WorldToStageOneMap(new Vector2(tree.x, tree.z), rect);
            DrawCircle(point, Mathf.Max(2.4f, rect.width * 0.012f),
                new Color(0.08f, 0.20f, 0.07f, 1f));
            DrawCircle(point, Mathf.Max(1.6f, rect.width * 0.008f),
                new Color(0.44f, 0.70f, 0.28f, 1f));
        }

        private void DrawStageOneMapSegment(Rect rect, float half, Vector3 worldStart,
            Vector3 worldEnd, float worldWidth, Color color)
        {
            Vector2 start = WorldToStageOneMap(new Vector2(worldStart.x, worldStart.z), rect);
            Vector2 end = WorldToStageOneMap(new Vector2(worldEnd.x, worldEnd.z), rect);
            Vector2 delta = end - start;
            float length = delta.magnitude;
            if (length < 0.5f) return;
            Vector2 center = (start + end) * 0.5f;
            float width = Mathf.Max(1f, worldWidth * rect.width / (half * 2f));
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            GUIUtility.RotateAroundPivot(angle, center);
            Fill(new Rect(center.x - length * 0.5f, center.y - width * 0.5f,
                length, width), color);
            GUIUtility.RotateAroundPivot(-angle, center);
        }

        private Vector2 InverseRotateMapPoint(Vector2 point, Rect mapRect, float degrees)
        {
            float radians = -degrees * Mathf.Deg2Rad;
            Vector2 delta = point - mapRect.center;
            float cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
            return mapRect.center + new Vector2(delta.x * cos - delta.y * sin, delta.x * sin + delta.y * cos);
        }

        private Vector2 MapPointToWorld(Vector2 point, Rect mapRect)
        {
            if (stageNumber == 1)
                return StageOneMapPointToWorld(point, mapRect);
            float u = Mathf.Clamp01((point.x - mapRect.x) / mapRect.width);
            float v = Mathf.Clamp01((point.y - mapRect.y) / mapRect.height);
            return new Vector2(Mathf.Lerp(-96f, 96f, u), Mathf.Lerp(96f, -96f, v));
        }

        private void HandleDropTouches()
        {
            if (stageNumber >= 2)
            {
                HandleStageTwoDropTouches();
                return;
            }
            if (!Application.isMobilePlatform && !Input.GetMouseButtonDown(0)) return;

            Vector2 screen;
            if (Application.isMobilePlatform)
            {
                if (Input.touchCount == 0 || Input.GetTouch(0).phase != TouchPhase.Began) return;
                screen = Input.GetTouch(0).position;
            }
            else
            {
                screen = Input.mousePosition;
            }

            screen.y = Screen.height - screen.y;

            // Handle START MATCH through real touch coordinates as well as IMGUI.
            // Some Android configurations do not synthesize MouseUp for GUI.Button.
            Rect startRect = new Rect(Screen.width * 0.5f - 210f, Screen.height - 66f, 420f, 54f);
            if (spawnChosen && startRect.Contains(screen))
            {
                StartMatch();
                return;
            }

            float size = Mathf.Min(Screen.width - 70f, Screen.height - 330f);
            Rect mapRect = new Rect((Screen.width - size) * 0.5f, 220f, size, size);
            if (!mapRect.Contains(screen)) return;

            Vector2 unrotatedScreen = InverseRotateMapPoint(screen, mapRect, 7f);
            spawnWorld = MapPointToWorld(unrotatedScreen, mapRect);
            spawnChosen = true;
        }

        private void BeginStageTwoSelection()
        {
            ExtractionBeacon.ClearForStageTransition();
            if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
            Time.timeScale = 1f;
            stageNumber = 2;
            stageThreeResultAcknowledged = false;

            bool registrationRequired = !stageTestRun;
            if (registrationRequired) PlayerPrefs.SetInt("PW.RegistrationPending", 1);
            if (IsAnahitaUnlocked()) PlayerPrefs.SetInt("PW.AnahitaUnlocked", 1);
            if (!stageTestRun || stageChainTest)
            {
                PlayerPrefs.SetInt("PW.Stage1Completed", 1);
                PlayerPrefs.SetInt("PW.Stage2Unlocked", 1);
                PlayerPrefs.SetInt("PW.CampaignStage", 2);
            }
            PlayerPrefs.Save();

            stageTwoOriginalHero = selectedHero;
            stageTwoShopOpen = false;
            stageTwoLobbyRunning = false;
            stageTwoLobbyReady = false;
            stageTwoLobbyPlayers = 1;
            stageTwoLandingMode = 1;
            stageTwoLayoutVariant = 0;
            spawnChosen = false;
            matchPaused = false;
            resultOverlayStartTime = -1f;
            if (activeCamera != null) activeCamera.enabled = false;
            if (androidRuntimeCamera != null) androidRuntimeCamera.enabled = false;
            GateGameplay(false);
            // World disposal runs after the transition loading panel has had a frame to render.
            BeginStageTransition(2, registrationRequired ? ScreenMode.Profile : ScreenMode.HeroSelect);
            StartupCheckpoint.Set(registrationRequired
                ? "StageOneComplete_OpenRegistrationBeforeStageTwoHeroSelection"
                : "StageTwoHeroSelectionOpened");
        }

        private void ReleaseCompletedWorldBeforeStageFour()
        {
            // Detach callbacks first so cleanup cannot re-enter the progression flow.
            if (stageThreeWorldBuilder != null)
            {
                stageThreeWorldBuilder.OnEndingComplete -= HandleStageThreeEndingComplete;
                stageThreeWorldBuilder.OnBuildFailed -= HandleStageThreeBuildFailed;
            }

            try
            {
                StageThreeWorldBuilder.ClearExistingWorld(false);
                if (stageThreeWorldBuilder != null)
                {
                    Destroy(stageThreeWorldBuilder);
                    stageThreeWorldBuilder = null;
                }
                StartupCheckpoint.Set("CompletedStageThreeWorldReleasedBeforeStageFour");
            }
            catch (System.Exception ex)
            {
                // The transition must remain recoverable. A cleanup failure is logged
                // and surfaced rather than silently relaunching Stage 3.
                Debug.LogError("PERSIA_TRANSITION: Stage 3 world cleanup failed before Stage 4.\n" + ex);
                StartupCheckpoint.Set("CompletedStageThreeWorldReleaseFailed_" + ex.GetType().Name);
                throw;
            }
        }

        private void ReleaseCompletedWorldBeforeStageThree()
        {
            GameBootstrap completedBootstrap = gameBootstrap != null
                ? gameBootstrap
                : (gameRoot != null ? gameRoot.GetComponent<GameBootstrap>() : null);
            if (completedBootstrap == null)
            {
                StartupCheckpoint.Set("StageThreeWorldReleaseSkipped_NoBootstrap");
                Debug.LogWarning("PERSIA_TRANSITION: GameBootstrap was missing while releasing the completed world before Stage 3.");
                return;
            }

            try
            {
                completedBootstrap.ReleaseWorldForStageTransition();
                StartupCheckpoint.Set("CompletedWorldReleasedBeforeStageThree");
            }
            catch (System.Exception ex)
            {
                // Keep the campaign handoff recoverable if a device-specific cleanup
                // failure occurs. Stage 3 has its own guarded pre-build asset unload.
                Debug.LogError("PERSIA_TRANSITION: completed-world release failed before Stage 3. Continuing to player selection.\n" + ex);
                StartupCheckpoint.Set("CompletedWorldReleaseFailedBeforeStageThree_" + ex.GetType().Name);
            }
        }

        private void ReleaseCompletedWorldBeforeStageTwo()
        {
            GameBootstrap completedBootstrap = gameBootstrap != null
                ? gameBootstrap
                : (gameRoot != null ? gameRoot.GetComponent<GameBootstrap>() : null);
            if (completedBootstrap == null)
            {
                StartupCheckpoint.Set("CompletedWorldReleaseSkipped_NoBootstrap");
                Debug.LogWarning("PERSIA_TRANSITION: GameBootstrap was missing while releasing the completed world before Stage 2.");
                return;
            }

            try
            {
                completedBootstrap.ReleaseWorldForStageTransition();
                StartupCheckpoint.Set("CompletedWorldReleasedBeforeStageTwo");
            }
            catch (System.Exception ex)
            {
                // The selection flow must still recover if a device-specific cleanup error occurs.
                Debug.LogError("PERSIA_TRANSITION: completed-world release failed before Stage 2. Continuing to player selection.\n" + ex);
                StartupCheckpoint.Set("CompletedWorldReleaseFailed_" + ex.GetType().Name);
            }
        }

        private void EnterDropMap()
        {
            mode = ScreenMode.DropMap;
            if (stageNumber >= 2)
            {
                // Keep the village layout fixed. The player chooses only a landing
                // point on this one map; no random landing or alternate layouts.
                stageTwoLayoutVariant = 0;
                stageTwoLandingMode = 1;
                spawnChosen = false;
            }
            else
            {
                spawnChosen = false;
            }
        }

        private void ChooseRandomStageTwoSpawn()
        {
            // Authored safe points distributed around the village; none sit inside a
            // courtyard footprint. Randomness changes the landing each time without
            // placing the player inside geometry or directly on an enemy.
            Vector2[] safePoints =
            {
                new Vector2(-91f, -42f), new Vector2(-42f, -88f), new Vector2(4f, -86f),
                new Vector2(83f, -32f), new Vector2(87f, 48f), new Vector2(43f, 89f),
                new Vector2(-12f, 87f), new Vector2(-89f, 43f), new Vector2(4f, 42f),
                new Vector2(49f, -15f), new Vector2(-38f, 32f), new Vector2(82f, 4f)
            };
            spawnWorld = safePoints[Random.Range(0, safePoints.Length)];
            // Keep authored landing zones aligned with mirrored/rotated village layouts.
            if (stageTwoLayoutVariant == 1)
                spawnWorld.x = -spawnWorld.x;
            else if (stageTwoLayoutVariant == 2)
                spawnWorld = new Vector2(spawnWorld.y, -spawnWorld.x);
            spawnChosen = true;
            Debug.Log("PERSIA_STAGE2: random safe landing selected " + spawnWorld);
        }

        private Rect GetStageTwoMapRect()
        {
            float top = Mathf.Clamp(Screen.height * 0.23f, 130f, 165f);
            float size = Mathf.Min(Screen.height - top - 68f, Screen.width * 0.48f);
            size = Mathf.Clamp(size, 180f, 520f);
            return new Rect(18f, top, size, size);
        }

        private Rect GetStageTwoControlPanel()
        {
            Rect map = GetStageTwoMapRect();
            float x = map.xMax + 26f;
            float width = Mathf.Max(140f, Screen.width - x - 18f);
            return new Rect(x, map.y, width, Screen.height - map.y - 10f);
        }

        private Rect GetStageTwoModeButtonRect(int index)
        {
            Rect panel = GetStageTwoControlPanel();
            return new Rect(panel.x, panel.y + 42f + index * 64f, panel.width, 56f);
        }

        private Rect GetStageTwoLayoutButtonRect(int index)
        {
            Rect panel = GetStageTwoControlPanel();
            const float gap = 10f;
            float width = (panel.width - gap * 2f) / 3f;
            return new Rect(panel.x + index * (width + gap), panel.y + 202f, width, 48f);
        }

        private Rect GetStageTwoStartRect()
        {
            Rect panel = GetStageTwoControlPanel();
            return new Rect(panel.x, Screen.height - 68f, panel.width, 54f);
        }

        private void DrawStageTwoDropMap()
        {
            GUI.Label(new Rect(0f, 121f, Screen.width, 48f),
                "STAGE 2  •  OLD IRANIAN VILLAGE", menuHeaderStyle);
            GUI.Label(new Rect(24f, 168f, Screen.width - 48f, 30f),
                "CHOOSE YOUR LANDING POINT", menuSmallStyle);

            Rect mapRect = GetStageTwoMapRect();
            Rect panel = GetStageTwoControlPanel();

            Fill(panel, new Color(0.02f, 0.045f, 0.07f, 0.46f));
            Fill(new Rect(panel.x, panel.y, panel.width, 4f),
                new Color(0.98f, 0.72f, 0.22f, 0.92f));
            GUI.Label(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, 36f),
                "LANDING POINT", menuButtonStyle);
            GUI.Label(new Rect(panel.x + 10f, panel.y + 48f, panel.width - 20f, 74f),
                "Tap an open area on the map. The village houses, trees and paths stay in the same places.",
                menuSmallStyle);

            DrawStageTwoVillageMap(mapRect);
            if (spawnChosen)
            {
                Vector2 point = WorldToMap(spawnWorld, mapRect);
                point.x = Mathf.Clamp(point.x, mapRect.x + 44f, mapRect.xMax - 44f);
                point.y = Mathf.Clamp(point.y, mapRect.y + 45f, mapRect.yMax - 45f);
                DrawCircle(point, 15f, new Color(1f, 0.83f, 0.16f, 0.98f));
                Rect markerLabel = new Rect(
                    Mathf.Clamp(point.x - 74f, mapRect.x + 4f, mapRect.xMax - 152f),
                    Mathf.Clamp(point.y + 18f, mapRect.y + 32f, mapRect.yMax - 34f),
                    148f, 26f);
                Fill(markerLabel, new Color(0.02f, 0.035f, 0.045f, 0.88f));
                GUI.Label(markerLabel, "LANDING POINT", menuSmallStyle);
            }

            Rect hint = new Rect(panel.x + 8f, Screen.height - 119f, panel.width - 16f, 30f);
            GUI.Label(hint,
                spawnChosen ? "LANDING POINT SELECTED" : "TAP THE MAP TO CHOOSE",
                menuSmallStyle);

            GUI.enabled = spawnChosen;
            if (DrawFantasyButton(GetStageTwoStartRect(), "ENTER VILLAGE  ⚔", true))
                StartMatch();
            GUI.enabled = true;
        }

        private void HandleStageTwoDropTouches()
        {
            if (!Application.isMobilePlatform && !Input.GetMouseButtonDown(0))
                return;

            Vector2 screen;
            if (Application.isMobilePlatform)
            {
                if (Input.touchCount == 0 || Input.GetTouch(0).phase != TouchPhase.Began)
                    return;
                screen = Input.GetTouch(0).position;
            }
            else
            {
                screen = Input.mousePosition;
            }
            screen.y = Screen.height - screen.y;

            Rect startRect = GetStageTwoStartRect();
            if (spawnChosen && startRect.Contains(screen))
            {
                suppressMenuButtonClicksFrame = Time.frameCount;
                StartMatch();
                return;
            }

            Rect mapRect = GetStageTwoMapRect();
            if (mapRect.Contains(screen))
            {
                suppressMenuButtonClicksFrame = Time.frameCount;
                // Ignore taps on the decorative map title; all other map taps pick
                // the actual spawn point. Stage 2 has one immutable world layout.
                if (screen.y < mapRect.y + 36f)
                    return;
                spawnWorld = MapPointToWorld(screen, mapRect);
                spawnChosen = true;
            }
        }

        private void DrawStageTwoVillageMap(Rect rect)
        {
            if (gameBootstrap == null)
                gameBootstrap = FindFirstObjectByType<GameBootstrap>(FindObjectsInactive.Include);

            // During the live match, draw the geometry snapshots emitted by the
            // actual village builder. The schematic below remains only as a safe
            // landing-screen fallback before the Stage 2 world has been generated.
            if (gameBootstrap != null && gameBootstrap.HasStageTwoMapData)
            {
                DrawStageTwoVillageWorldMap(rect, gameBootstrap);
                return;
            }

            DrawStageTwoVillageFallbackMap(rect);
        }

        private void DrawStageTwoVillageWorldMap(Rect rect, GameBootstrap world)
        {
            const float worldToMapScale = 1f / 192f;
            Fill(rect, new Color(0.52f, 0.42f, 0.30f, 1f));

            // The lane map is drawn from the same start/end/width records used to
            // generate the real dirt path mesh; no guessed waypoints or square dots.
            int roadCount = Mathf.Min(world.StageTwoMapRoadStarts.Count,
                Mathf.Min(world.StageTwoMapRoadEnds.Count, world.StageTwoMapRoadWidths.Count));
            for (int i = 0; i < roadCount; i++)
            {
                Vector3 start = world.StageTwoMapRoadStarts[i];
                Vector3 end = world.StageTwoMapRoadEnds[i];
                float width = world.StageTwoMapRoadWidths[i];
                DrawStageTwoMapSegment(rect, start, end, width + 0.7f,
                    new Color(0.27f, 0.20f, 0.13f, 0.96f));
                DrawStageTwoMapSegment(rect, start, end, width,
                    new Color(0.66f, 0.53f, 0.37f, 1f));
            }

            // Plot the dirt lanes first, then the gardens/fields that sit above them in the generated world.
            for (int i = 0; i < world.StageTwoMapFieldCenters.Count &&
                 i < world.StageTwoMapFieldSizes.Count; i++)
            {
                Vector3 center = world.StageTwoMapFieldCenters[i];
                Vector3 size = world.StageTwoMapFieldSizes[i];
                DrawStageTwoMapGroundPatch(rect, center, size,
                    new Color(0.23f, 0.43f, 0.16f, 1f),
                    new Color(0.31f, 0.52f, 0.20f, 1f));
            }

            for (int i = 0; i < world.StageTwoMapGardenCenters.Count &&
                 i < world.StageTwoMapGardenSizes.Count; i++)
            {
                Vector3 center = world.StageTwoMapGardenCenters[i];
                Vector3 size = world.StageTwoMapGardenSizes[i];
                DrawStageTwoMapGroundPatch(rect, center, size,
                    new Color(0.16f, 0.36f, 0.13f, 1f),
                    new Color(0.28f, 0.48f, 0.18f, 1f));
            }

            // The actual building centers and half extents are populated by each
            // CreateAndroidBuilding call, including all three wings of courtyard homes.
            int buildingCount = Mathf.Min(world.StageTwoMapBuildingCenters.Count,
                world.StageTwoMapBuildingHalfExtents.Count);
            for (int i = 0; i < buildingCount; i++)
            {
                Vector3 center = world.StageTwoMapBuildingCenters[i];
                Vector2 half = world.StageTwoMapBuildingHalfExtents[i];
                Vector2 mapCenter = WorldToMap(new Vector2(center.x, center.z), rect);
                float width = Mathf.Max(1f, half.x * 2f * rect.width * worldToMapScale);
                float height = Mathf.Max(1f, half.y * 2f * rect.height * worldToMapScale);
                Rect footprint = new Rect(mapCenter.x - width * 0.5f,
                    mapCenter.y - height * 0.5f, width, height);
                Fill(new Rect(footprint.x - 1.4f, footprint.y - 1.4f,
                    footprint.width + 2.8f, footprint.height + 2.8f),
                    new Color(0.19f, 0.12f, 0.07f, 1f));
                Fill(footprint, new Color(0.78f, 0.60f, 0.39f, 1f));
                Fill(new Rect(footprint.x + footprint.width * 0.14f,
                    footprint.y + footprint.height * 0.14f,
                    footprint.width * 0.72f, Mathf.Max(1f, footprint.height * 0.10f)),
                    new Color(0.89f, 0.72f, 0.48f, 1f));
            }

            // Trees are plotted from the exact transformed coordinates used by
            // CreateAndroidTree; their green rings remain distinct from ground beds.
            for (int i = 0; i < world.StageTwoMapTreePositions.Count; i++)
            {
                Vector3 tree = world.StageTwoMapTreePositions[i];
                Vector2 point = WorldToMap(new Vector2(tree.x, tree.z), rect);
                DrawCircle(point, Mathf.Max(2.2f, rect.width * 0.012f),
                    new Color(0.07f, 0.23f, 0.08f, 1f));
                DrawCircle(point, Mathf.Max(1.4f, rect.width * 0.0075f),
                    new Color(0.43f, 0.72f, 0.27f, 1f));
            }

            GUI.Label(new Rect(rect.x + 7f, rect.y + 6f, rect.width - 14f, 30f),
                "VILLAGE  •  LIVE WORLD LAYOUT", menuSmallStyle);
        }

        private void DrawStageTwoMapGroundPatch(Rect rect, Vector3 center, Vector3 size,
            Color border, Color fill)
        {
            Vector2 mapCenter = WorldToMap(new Vector2(center.x, center.z), rect);
            float width = Mathf.Max(1f, size.x * rect.width / 192f);
            float height = Mathf.Max(1f, size.z * rect.height / 192f);
            Rect patch = new Rect(mapCenter.x - width * 0.5f,
                mapCenter.y - height * 0.5f, width, height);
            Fill(new Rect(patch.x - 0.9f, patch.y - 0.9f,
                patch.width + 1.8f, patch.height + 1.8f), border);
            Fill(patch, fill);
        }

        private void DrawStageTwoMapSegment(Rect rect, Vector3 worldStart, Vector3 worldEnd,
            float worldWidth, Color color)
        {
            Vector2 start = WorldToMap(new Vector2(worldStart.x, worldStart.z), rect);
            Vector2 end = WorldToMap(new Vector2(worldEnd.x, worldEnd.z), rect);
            Vector2 delta = end - start;
            float length = delta.magnitude;
            if (length < 0.5f) return;

            Vector2 center = (start + end) * 0.5f;
            float width = Mathf.Max(1f, worldWidth * rect.width / 192f);
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            GUIUtility.RotateAroundPivot(angle, center);
            Fill(new Rect(center.x - length * 0.5f, center.y - width * 0.5f,
                length, width), color);
            GUIUtility.RotateAroundPivot(-angle, center);
        }

        private void DrawStageTwoVillageFallbackMap(Rect rect)
        {
            Fill(rect, new Color(0.27f, 0.43f, 0.20f, 1f));
            // Gardens and cultivated patches.
            Fill(new Rect(rect.x + rect.width * 0.03f, rect.y + rect.height * 0.08f, rect.width * 0.23f, rect.height * 0.19f), new Color(0.35f, 0.53f, 0.24f, 1f));
            Fill(new Rect(rect.x + rect.width * 0.66f, rect.y + rect.height * 0.62f, rect.width * 0.29f, rect.height * 0.25f), new Color(0.37f, 0.55f, 0.25f, 1f));
            Color lane = new Color(0.49f, 0.38f, 0.26f, 1f);
            Vector2[] path = { new Vector2(-78f, -58f), new Vector2(-56f, -46f), new Vector2(-34f, -28f), new Vector2(-10f, -8f), new Vector2(14f, 12f), new Vector2(36f, 34f), new Vector2(58f, 52f), new Vector2(78f, 68f) };
            for (int i = 0; i < path.Length; i++)
            {
                Vector2 p = WorldToMap(path[i], rect);
                Fill(new Rect(p.x - rect.width * 0.018f, p.y - rect.height * 0.018f, rect.width * 0.036f, rect.height * 0.036f), lane);
            }
            Vector2[] houses =
            {
                new Vector2(-78f,-72f),new Vector2(-62f,-72f),new Vector2(-78f,-56f),new Vector2(-62f,-56f),
                new Vector2(-24f,-70f),new Vector2(-8f,-70f),new Vector2(-24f,-54f),
                new Vector2(34f,-72f),new Vector2(50f,-72f),new Vector2(66f,-56f),
                new Vector2(-72f,-8f),new Vector2(-56f,8f),new Vector2(-40f,8f),
                new Vector2(-4f,0f),new Vector2(12f,0f),new Vector2(28f,16f),
                new Vector2(62f,12f),new Vector2(78f,28f),new Vector2(-60f,58f),
                new Vector2(-44f,74f),new Vector2(12f,62f),new Vector2(28f,78f),new Vector2(62f,70f)
            };
            for (int i = 0; i < houses.Length; i++)
            {
                Vector2 center = houses[i];
                Vector2 p = WorldToMap(center, rect);
                float w = rect.width * 0.045f;
                float h = rect.height * 0.038f;
                Fill(new Rect(p.x - w * 0.5f - 2f, p.y - h * 0.5f - 2f, w + 4f, h + 4f), new Color(0.20f, 0.13f, 0.08f, 1f));
                Fill(new Rect(p.x - w * 0.5f, p.y - h * 0.5f, w, h), i == 0 || i == 13 || i == 20 ? new Color(0.84f, 0.64f, 0.40f, 1f) : new Color(0.68f, 0.48f, 0.31f, 1f));
                if (i == 0 || i == 13 || i == 20)
                    Fill(new Rect(p.x - 2f, p.y - h * 0.5f - 4f, 4f, 6f), new Color(0.85f, 0.76f, 0.54f, 1f));
            }
            GUI.Label(new Rect(rect.x + 7f, rect.y + 6f, rect.width - 14f, 30f), "VILLAGE • COURTYARDS • GARDENS", menuSmallStyle);
        }

        private void StartMatch()
        {
            if (!spawnChosen || startingMatch || stageTwoLobbyRunning)
                return;
            if (stageNumber > 4)
            {
                ShowLobbyNotice("NO FURTHER STAGE IS AVAILABLE YET.");
                mode = ScreenMode.MainMenu;
                return;
            }

            // Every campaign deployment now passes through the same loadout picker
            // used successfully at Stage 4. A confirmed Stage 2 selection survives
            // the simulated lobby and is consumed only when the match actually starts.
            if (!weaponSelectionConfirmedForNextMatch)
            {
                OpenCampaignWeaponSelection(mode);
                return;
            }

            matchPaused = false;
            Time.timeScale = 1f;
            if (stageNumber == 2 && !stageTwoLobbyReady)
            {
                StartCoroutine(RunStageTwoLobby());
                return;
            }

            weaponSelectionConfirmedForNextMatch = false;
            StartCoroutine(BeginMatchSafely());
        }

        private IEnumerator RunStageTwoLobby()
        {
            stageTwoLobbyRunning = true;
            stageTwoLobbyPlayers = 1;
            stageTwoLobbyStartedAt = Time.unscaledTime;
            StartupCheckpoint.Set("StageTwoLobbyStarted");

            // This project has no online-session backend yet. Be explicit: the first
            // slot is the local player and remaining slots are local AI competitors.
            // A real human online count requires a server/networking service.
            // Show the roster animation, but do not hold the player in a
            // sixteen-second artificial lobby before the offline match can begin.
            yield return new WaitForSecondsRealtime(1.5f);
            while (stageTwoLobbyPlayers < 10)
            {
                stageTwoLobbyPlayers++;
                StartupCheckpoint.Set("StageTwoLobbyRoster_" + stageTwoLobbyPlayers);
                yield return new WaitForSecondsRealtime(0.25f);
            }

            stageTwoLobbyReady = true;
            stageTwoLobbyRunning = false;
            StartupCheckpoint.Set("StageTwoLobbyReady");
            StartMatch();
        }

        private void DrawStageTwoLobbyOverlay()
        {
            float scale = GetUiScale();
            Rect shade = new Rect(0f, 0f, Screen.width, Screen.height);
            Fill(shade, new Color(0.015f, 0.025f, 0.045f, 0.72f));

            // Use a larger, responsive panel and keep every row inside its bounds.
            // The previous fixed pixel offsets overlapped/clipped labels on phone aspect ratios.
            float width = Mathf.Min(Screen.width - 28f * scale, 900f * scale);
            float height = Mathf.Min(Screen.height - 24f * scale, 560f * scale);
            Rect panel = new Rect((Screen.width - width) * 0.5f, (Screen.height - height) * 0.5f, width, height);
            Fill(new Rect(panel.x + 5f * scale, panel.y + 8f * scale, panel.width, panel.height), new Color(0f, 0f, 0f, 0.40f));
            Fill(panel, new Color(0.035f, 0.075f, 0.12f, 0.97f));
            Fill(new Rect(panel.x, panel.y, panel.width, 5f * scale), new Color(0.25f, 0.92f, 0.45f, 0.95f));

            float pad = 24f * scale;
            GUI.Label(new Rect(panel.x + pad, panel.y + 14f * scale, panel.width - pad * 2f, 48f * scale),
                "STAGE 2  •  ARENA LOBBY", menuHeaderStyle);
            GUI.Label(new Rect(panel.x + pad, panel.y + 64f * scale, panel.width - pad * 2f, 38f * scale),
                "COMPETITORS  " + stageTwoLobbyPlayers + " / 10", menuBodyStyle);

            Rect track = new Rect(panel.x + pad, panel.y + 106f * scale, panel.width - pad * 2f, 13f * scale);
            Fill(track, new Color(0.10f, 0.16f, 0.20f, 0.95f));
            Fill(new Rect(track.x, track.y, track.width * (stageTwoLobbyPlayers / 10f), track.height),
                new Color(0.20f, 0.92f, 0.42f, 0.95f));

            float elapsed = Time.unscaledTime - stageTwoLobbyStartedAt;
            string status = elapsed < 7f
                ? "WAITING FOR PLAYERS  •  " + Mathf.CeilToInt(7f - elapsed) + "s"
                : "FILLING REMAINING SLOTS WITH LOCAL AI  •  +1 / SECOND";
            GUI.Label(new Rect(panel.x + pad, panel.y + 124f * scale, panel.width - pad * 2f, 34f * scale),
                status, menuSmallStyle);

            float slotGap = 8f * scale;
            float slotWidth = (panel.width - pad * 2f - slotGap * 4f) / 5f;
            float slotTop = panel.y + 164f * scale;
            float slotHeight = 42f * scale;
            float rowGap = 8f * scale;
            for (int slot = 0; slot < 10; slot++)
            {
                int column = slot % 5;
                int row = slot / 5;
                Rect slotRect = new Rect(panel.x + pad + column * (slotWidth + slotGap),
                    slotTop + row * (slotHeight + rowGap), slotWidth, slotHeight);
                bool present = slot < stageTwoLobbyPlayers;
                Fill(slotRect, present ? new Color(0.08f, 0.32f, 0.22f, 0.92f) : new Color(0.08f, 0.12f, 0.16f, 0.82f));
                Fill(new Rect(slotRect.x, slotRect.y, 3f * scale, slotRect.height),
                    present ? new Color(0.25f, 0.92f, 0.45f, 0.95f) : new Color(0.38f, 0.45f, 0.50f, 0.55f));
                string slotName = present ? (slot == 0 ? "YOU" : "AI-" + slot.ToString("00")) : "WAITING";
                GUI.Label(new Rect(slotRect.x + 8f * scale, slotRect.y + 2f * scale,
                    slotRect.width - 14f * scale, slotRect.height - 4f * scale), slotName, menuSmallStyle);
            }

            float footerY = panel.y + panel.height - 76f * scale;
            GUI.Label(new Rect(panel.x + pad, footerY, panel.width - pad * 2f, 30f * scale),
                "100 ALIENS  •  5 WAVES  •  NEXT WAVE AT 6 REMAINING", menuSmallStyle);
            GUI.Label(new Rect(panel.x + pad, footerY + 30f * scale, panel.width - pad * 2f, 28f * scale),
                "OFFLINE TEST: AI FILLS THE LOBBY; ONLINE SERVER NOT CONNECTED", menuSmallStyle);
        }

        private void SetMatchPaused(bool paused)
        {
            matchPaused = paused;
            Time.timeScale = paused ? 0f : 1f;
            if (mobileInput != null) mobileInput.SetPaused(paused);
            StartupCheckpoint.Set(paused ? "MatchPausedByNativeTouch" : "MatchResumedByNativeTouch");
        }

        private Rect GetDebugStageButtonRect()
        {
            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width - 40f * scale, 300f * scale);
            return new Rect((Screen.width - width) * 0.5f, Screen.height - 82f * scale, width, 42f * scale);
        }

        private bool HandleDebugStageButtonTouches()
        {
            if (!(stageTestRun || stageChainTest) || !Application.isMobilePlatform || Input.touchCount <= 0)
                return false;
            Rect button = GetDebugStageButtonRect();
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began) continue;
                Vector2 point = new Vector2(touch.position.x, Screen.height - touch.position.y);
                if (!button.Contains(point)) continue;
                DebugCompleteCurrentStage();
                return true;
            }
            return false;
        }

        private void DrawDebugStageButton()
        {
            Rect button = GetDebugStageButtonRect();
            if (GUI.Button(button, "DEBUG: COMPLETE THIS STAGE", buttonStyle))
                DebugCompleteCurrentStage();
        }

        private void DrawAndroidPauseControl()
        {
            EnsureUiInitialized();

            float scale = GetUiScale();
            float size = 58f * scale;

            if (matchPaused)
            {
                Fill(new Rect(0f, 0f, Screen.width, Screen.height),
                    new Color(0f, 0f, 0f, 0.28f));

                float panelW = Mathf.Min(Screen.width - 64f, 420f);
                float panelH = 170f;
                Rect panel = new Rect(
                    (Screen.width - panelW) * 0.5f,
                    (Screen.height - panelH) * 0.5f,
                    panelW,
                    panelH);

                Fill(panel, new Color(0.03f, 0.055f, 0.08f, 0.96f));
                Fill(new Rect(panel.x, panel.y, panel.width, 5f),
                    new Color(0.94f, 0.66f, 0.18f, 1f));

                GUI.Label(
                    new Rect(panel.x + 20f, panel.y + 24f, panel.width - 40f, 40f),
                    "PAUSED",
                    headerStyle);

                float gap = 8f * scale;
                float buttonY = panel.y + panel.height - 54f * scale;
                float buttonW = (panel.width - 32f * scale - gap * 2f) / 3f;
                if (GUI.Button(new Rect(panel.x + 16f * scale, buttonY, buttonW, 38f * scale), "RESUME", buttonStyle))
                    SetMatchPaused(false);
                if (GUI.Button(new Rect(panel.x + 16f * scale + buttonW + gap, buttonY, buttonW, 38f * scale), "RESTART STAGE", buttonStyle))
                    RestartCurrentStageInPlace();
                if (GUI.Button(new Rect(panel.x + 16f * scale + (buttonW + gap) * 2f, buttonY, buttonW, 38f * scale), "MAIN MENU", buttonStyle))
                    GoToMainMenu();
            }

            // Draw the control last so the pause overlay can never cover it.
            Rect safe = GetSafeGuiRect();
            Rect button = new Rect(
                safe.center.x - size * 0.5f,
                safe.y + 14f * scale,
                size,
                size);

            // Always render the pause/resume button on every platform. Android
            // activates it through HandleAndroidPauseTouches() using native finger IDs;
            // GUI.Button remains the visible control and is only the click owner on desktop.
            bool pauseButtonPressed = GUI.Button(
                button,
                matchPaused ? "▶" : "Ⅱ",
                buttonStyle);
            if (!Application.isMobilePlatform && pauseButtonPressed)
            {
                SetMatchPaused(!matchPaused);
            }
        }

        private IEnumerator BeginMatchSafely()
        {
            startingMatch = true;
            matchInputArmed = false;
            startupStatus = "starting battlefield preparation...";

            StartupCheckpoint.Set("MatchActivationStarted");

            if (stageNumber == 3)
            {
                stageThreePreloadInProgress = true;
                stageThreePreloadStatus = "Stage 3: reading saved mission data...";
                float stageThreePreloadStartedAt = Time.realtimeSinceStartup;
                const float stageThreeMinimumLoadingSeconds = 1.8f;
                const float stageThreePreloadTimeoutSeconds = 20f;
                StartupCheckpoint.Set("StageThreePreloadStarted_BeforeWorldActivation");

                // Let the loading panel render before releasing the previous arena.
                yield return null;
                stageThreePreloadStatus = "Stage 3: releasing Stage 2 memory...";
                AsyncOperation stageThreeAssetUnload = Resources.UnloadUnusedAssets();
                while (stageThreeAssetUnload != null && !stageThreeAssetUnload.isDone &&
                    Time.realtimeSinceStartup - stageThreePreloadStartedAt < stageThreePreloadTimeoutSeconds)
                {
                    startupStatus = stageThreePreloadStatus;
                    yield return null;
                }

                if (stageThreeAssetUnload != null && !stageThreeAssetUnload.isDone)
                {
                    stageThreePreloadInProgress = false;
                    stageThreePreloadStatus = string.Empty;
                    StartupCheckpoint.Set("StageThreePreloadTimedOut_20Seconds");
                    ShowTransitionError(3, ScreenMode.HeroSelect, true,
                        "Stage 3 resource loading exceeded 20 seconds. Retry after the previous arena is released.");
                    yield break;
                }

                stageThreePreloadStatus = "Stage 3: preparing graphics and mission resources...";
                // Resources.UnloadUnusedAssets already performs Unity's unused-asset
                // sweep. Avoid an immediate forced full managed GC on memory-constrained
                // Android devices; let Unity schedule collection across subsequent frames.
                yield return null;
                yield return null;
                while (Time.realtimeSinceStartup - stageThreePreloadStartedAt < stageThreeMinimumLoadingSeconds)
                {
                    yield return null;
                }

                stageThreePreloadInProgress = false;
                stageThreePreloadStatus = string.Empty;
                StartupCheckpoint.Set("StageThreePreloadCompleted_BeforeWorldActivation");
            }

            // GameBootstrap lives under the dormant GameRoot. A disabled/inactive
            // MonoBehaviour cannot own a running coroutine, so wake the root first,
            // then explicitly re-gate gameplay components before building the world.
            if (gameRoot != null && !gameRoot.activeSelf)
            {
                startupStatus = "activating battlefield systems...";
                gameRoot.SetActive(true);
                yield return null;

                EnsureRuntimeGameplayServices();
                CacheGameplayRoots();
                gameBootstrap = gameRoot.GetComponent<GameBootstrap>();
                player = playerRoot != null ? playerRoot.GetComponent<PlayerController>() : player;
                mobileInput = mobileInputRoot != null ? mobileInputRoot.GetComponent<MobileInputHub>() : mobileInput;
                enemySpawner = gameRoot.GetComponentInChildren<EnemySpawner>(true);
                combatHud = gameRoot.GetComponentInChildren<RuntimeCombatHUD>(true);
                GateGameplay(false);
            }

            StageThreeWorldBuilder.ClearExistingWorld();
            StageFourWorldBuilder.ClearExistingWorld();
            if (stageNumber == 3)
            {
                stageThreeWorldBuilder = gameRoot.GetComponent<StageThreeWorldBuilder>();
                if (stageThreeWorldBuilder == null)
                    stageThreeWorldBuilder = gameRoot.AddComponent<StageThreeWorldBuilder>();
                stageThreeWorldBuilder.OnEndingComplete -= HandleStageThreeEndingComplete;
                stageThreeWorldBuilder.OnEndingComplete += HandleStageThreeEndingComplete;
                stageThreeWorldBuilder.OnBuildFailed -= HandleStageThreeBuildFailed;
                stageThreeWorldBuilder.OnBuildFailed += HandleStageThreeBuildFailed;
                if (GameSession.Instance != null) GameSession.Instance.ResetMatch();

                startupStatus = "Stage 3: preparing the alien fortress...";
                StartupCheckpoint.Set("StageThreeWorldBuildStarted");
                bool buildCompleted = false;
                bool buildSucceeded = false;
                float buildStartedAt = Time.realtimeSinceStartup;
                const float buildTimeoutSeconds = 60f;
                Coroutine buildCoroutine = StartCoroutine(stageThreeWorldBuilder.BuildWorldRoutine(success =>
                {
                    buildSucceeded = success;
                    buildCompleted = true;
                }));
                if (buildCoroutine == null)
                {
                    buildCompleted = true;
                    buildSucceeded = false;
                    StartupCheckpoint.Set("StageThreeBuildCoroutineFailedToStart");
                }
                while (!buildCompleted)
                {
                    if (stageThreeWorldBuilder == null)
                    {
                        buildCompleted = true;
                        buildSucceeded = false;
                        startupStatus = "Stage 3 builder stopped unexpectedly.";
                        break;
                    }
                    startupStatus = stageThreeWorldBuilder.BuildStatus;
                    if (Time.realtimeSinceStartup - buildStartedAt >= buildTimeoutSeconds)
                    {
                        if (buildCoroutine != null) StopCoroutine(buildCoroutine);
                        if (stageThreeWorldBuilder != null)
                            stageThreeWorldBuilder.AbortBuild("Stage 3 world construction exceeded 60 seconds.");
                        buildCompleted = true;
                        buildSucceeded = false;
                        startupStatus = stageThreeWorldBuilder != null
                            ? stageThreeWorldBuilder.BuildStatus : "Stage 3 construction timed out.";
                        StartupCheckpoint.Set("StageThreeBuildTimedOut_60Seconds");
                        break;
                    }
                    yield return null;
                }
                if (!buildSucceeded)
                {
                    string error = stageThreeWorldBuilder != null
                        ? stageThreeWorldBuilder.BuildStatus : startupStatus;
                    ShowTransitionError(3, ScreenMode.HeroSelect, true, error);
                    yield break;
                }
                StartupCheckpoint.Set("StageThreeWorldBuildCompleted");
            }
            else if (stageNumber == 4)
            {
                stageFourWorldBuilder = gameRoot.GetComponent<StageFourWorldBuilder>();
                if (stageFourWorldBuilder == null)
                    stageFourWorldBuilder = gameRoot.AddComponent<StageFourWorldBuilder>();
                if (GameSession.Instance != null)
                    GameSession.Instance.ResetMatch();
                startupStatus = "starting orbital megabase construction...";
                StartupCheckpoint.Set("StageFourWorldBuildStarted");
                bool stageFourBuildCompleted = false;
                bool stageFourBuildSucceeded = false;
                float stageFourBuildStartedAt = Time.realtimeSinceStartup;
                const float stageFourBuildTimeoutSeconds = 60f;
                Coroutine stageFourBuildCoroutine = StartCoroutine(stageFourWorldBuilder.BuildWorldRoutine(success =>
                {
                    stageFourBuildSucceeded = success;
                    stageFourBuildCompleted = true;
                }));

                // Keep the loading presentation responsive while the megabase is
                // generated in batches. Never wait forever if Unity stops the child
                // coroutine or a device-specific runtime exception interrupts it.
                if (stageFourBuildCoroutine == null)
                {
                    stageFourBuildCompleted = true;
                    stageFourBuildSucceeded = false;
                    StartupCheckpoint.Set("StageFourBuildCoroutineFailedToStart");
                }

                while (!stageFourBuildCompleted)
                {
                    if (stageFourWorldBuilder == null)
                    {
                        stageFourBuildCompleted = true;
                        stageFourBuildSucceeded = false;
                        StartupCheckpoint.Set("StageFourBuilderLostDuringBuild");
                        break;
                    }

                    startupStatus = stageFourWorldBuilder.BuildStatus;
                    if (Time.realtimeSinceStartup - stageFourBuildStartedAt >= stageFourBuildTimeoutSeconds)
                    {
                        StopCoroutine(stageFourBuildCoroutine);
                        stageFourWorldBuilder.AbortBuild("Stage 4 world construction exceeded 60 seconds.");
                        stageFourBuildCompleted = true;
                        stageFourBuildSucceeded = false;
                        StartupCheckpoint.Set("StageFourBuildTimedOut_60Seconds");
                        break;
                    }
                    yield return null;
                }

                if (!stageFourBuildSucceeded)
                {
                    startupStatus = stageFourWorldBuilder != null
                        ? stageFourWorldBuilder.BuildStatus
                        : "Stage 4 builder stopped unexpectedly.";
                    StartupCheckpoint.Set("StageFourWorldBuildFailed");
                    string stageFourFailureCode = stageFourWorldBuilder != null &&
                        !string.IsNullOrEmpty(stageFourWorldBuilder.BuildFailureCode)
                        ? stageFourWorldBuilder.BuildFailureCode
                        : "UNKNOWN";
                    ShowTransitionError(4, ScreenMode.HeroSelect, true,
                        startupStatus + " (error " + stageFourFailureCode + ").");
                    yield break;
                }
                StartupCheckpoint.Set("StageFourWorldBuildCompleted");
            }
            else
            {
                if (gameBootstrap == null)
                    gameBootstrap = gameRoot != null ? gameRoot.GetComponent<GameBootstrap>() : FindFirstObjectByType<GameBootstrap>(FindObjectsInactive.Include);
                if (gameBootstrap == null)
                {
                    startupStatus = "Battlefield bootstrap is missing.";
                    StartupCheckpoint.Set("GameBootstrapMissing");
                    ShowTransitionError(stageNumber, ScreenMode.HeroSelect, true, startupStatus);
                    yield break;
                }

                if (stageNumber == 2)
                {
                    startupStatus = "preparing Iranian village stage...";
                    gameBootstrap.PrepareStageTwoVillage(stageTwoLayoutVariant);
                }
                else if (stageNumber == 1 && forceStageOneWorldRebuildForTest)
                {
                    startupStatus = "rebuilding a clean test world...";
                    forceStageOneWorldRebuildForTest = false;
                    gameBootstrap.PrepareStageOneWorldForTest();
                }
                else if (stageNumber == 1 && !gameBootstrap.IsWorldReady &&
                    !gameBootstrap.IsWorldPreparing && !gameBootstrap.WorldBuildFailed)
                {
                    startupStatus = "requesting battlefield build...";
                    gameBootstrap.PrepareWorld();
                }

                while (gameBootstrap.IsWorldPreparing)
                {
                    startupStatus = gameBootstrap.CurrentStage;
                    yield return null;
                }

                if (gameBootstrap.WorldBuildFailed || !gameBootstrap.IsWorldReady)
                {
                    startupStatus = "Battlefield preparation failed: " + gameBootstrap.WorldBuildError;
                    StartupCheckpoint.Set("MatchActivationFailed");
                    ShowTransitionError(stageNumber, ScreenMode.HeroSelect, true, startupStatus);
                    yield break;
                }
            }

            startupStatus = "Activating player...";
            yield return ActivateRoot(playerRoot, "Player");

            player = playerRoot != null
                ? playerRoot.GetComponent<PlayerController>()
                : player;

            if (player == null)
            {
                startupStatus = "Player initialization failed.";
                StartupCheckpoint.Set("PlayerInitializationFailed");
                ShowTransitionError(stageNumber, ScreenMode.HeroSelect, true, startupStatus);
                yield break;
            }

            // GateGameplay(false) previously disabled PlayerController before Start could
            // build its combat dependencies. That created a lifecycle race at match entry.
            // Explicitly prepare the player, then wait until its full dependency graph exists.
            player.enabled = true;
            player.PrepareForMatch(selectedHero);
            for (int frame = 0; frame < 30 && !player.IsGameplayReady; frame++)
                yield return null;

            if (!player.IsGameplayReady)
            {
                startupStatus = "Player systems did not finish initializing.";
                StartupCheckpoint.Set("PlayerInitializationFailed");
                ShowTransitionError(stageNumber, ScreenMode.HeroSelect, true, startupStatus);
                yield break;
            }

            // The armory selection is applied in every campaign stage. Stage two's
            // progression still temporarily enables all six models; in Stage 1 the
            // WeaponController checks the local ownership flags before equipping premium gear.
            player.Weapon?.SetAxeEnabledForMatch(stageNumber >= 2);
            if (player.Weapon != null)
            {
                WeaponController.WeaponKind selectedKind = (WeaponController.WeaponKind)
                    PlayerPrefs.GetInt("PW.SelectedWeaponKind", (int)WeaponController.WeaponKind.AssaultRifle);
                if (!IsCampaignWeaponAvailable(selectedKind))
                    selectedKind = WeaponController.WeaponKind.AssaultRifle;

                player.Weapon.SelectWeapon(selectedKind);
                if (player.Weapon.CurrentWeapon == selectedKind)
                    StartupCheckpoint.Set("CampaignWeaponEquipVerified_" + player.Weapon.CurrentWeaponName);
                else
                    StartupCheckpoint.Set("CampaignWeaponEquipMismatch_Selected_" + selectedKind +
                        "_Actual_" + player.Weapon.CurrentWeapon);
            }

            StartupCheckpoint.Set("PlayerPreparedForMatch");

            StartupCheckpoint.Set("MobileInputActivationDeferred");
            if (combatHud != null)
                combatHud.ConfigurePlayer(player);

            startupStatus = "deferring mobile input...";
            yield return null;

            startupStatus = "activating world bounds...";
            yield return ActivateRoot(worldBoundsRoot, "WorldBounds");
            startupStatus = "preparing main camera...";

            // Set the player position before touching any camera lifecycle. On Android,
            // the scene camera root is intentionally left dormant: activating that
            // serialized GameObject can invoke camera-side OnEnable callbacks during
            // the same critical frame as match startup.
            player.SetGroundedPosition(new Vector3(spawnWorld.x, 0f, spawnWorld.y));
            player.LockMovementFor(0.50f);
            ApplyHeroStyle(selectedHero);

#if UNITY_ANDROID
            // Use a completely isolated runtime camera for Android. It has no
            // CameraFollow component and therefore cannot trigger the previous
            // target/lifecycle race when the scene camera is activated.
            if (androidRuntimeCamera != null)
            {
                if (mobileInput != null) mobileInput.SetGameplayCamera(null);
                Destroy(androidRuntimeCamera.gameObject);
                androidRuntimeCamera = null;
            }
            androidRuntimeCamera = CreateAndroidRuntimeCamera(player.transform);
            activeCamera = androidRuntimeCamera;
            GraphicsQualityProfile.ApplyToCamera(activeCamera);
            followCamera = null;

            if (mobileInput != null)
                mobileInput.SetGameplayCamera(activeCamera);
#else
            activeCamera = mainCameraRoot != null
                ? mainCameraRoot.GetComponent<Camera>()
                : null;
            followCamera = activeCamera != null
                ? activeCamera.GetComponent<CameraFollow25D>()
                : null;

            if (activeCamera != null)
                activeCamera.enabled = false;
            if (followCamera != null)
                followCamera.enabled = false;

            yield return ActivateRoot(mainCameraRoot, "Main Camera");

            if (followCamera != null)
                followCamera.SetTarget(player.transform);
            if (followCamera != null)
                followCamera.enabled = true;
            if (activeCamera != null)
                activeCamera.enabled = true;
#endif

            if (stageNumber == 3 && stageThreeWorldBuilder != null)
                stageThreeWorldBuilder.ConfigurePlayer(player, activeCamera);
            if (stageNumber == 4 && stageFourWorldBuilder != null)
                stageFourWorldBuilder.ConfigurePlayer(player, activeCamera);

            if (activeCamera != null)
                activeCamera.enabled = false;
            if (followCamera != null)
                followCamera.enabled = false;

            // Android diagnostic gate: keep every optional subsystem disabled while the
            // first post-match frames are proven stable. We then enable camera, input,
            // enemies and HUD one at a time so the exact crashing subsystem is isolated.
            GateGameplay(false);
            if (enemySpawner != null) enemySpawner.enabled = false;            if (combatHud != null) combatHud.enabled = false;
            if (mobileInput != null) mobileInput.enabled = false;
            if (activeCamera != null) activeCamera.enabled = false;
            if (followCamera != null) followCamera.enabled = false;

            startupStatus = "Preparing gameplay...";
            StartupCheckpoint.Set("MatchCoreReady");
            mode = ScreenMode.Match;
            startingMatch = false;
#if UNITY_ANDROID
            startupStatus = "Preparing camera and controls...";
            StartCoroutine(InitializeMatchServices());
#else
            startupStatus = string.Empty;
            StartupCheckpoint.Set("MatchStarted");
            StartCoroutine(InitializeMatchServices());
#endif
        }

        private Camera CreateAndroidRuntimeCamera(Transform target)
        {
            GameObject cameraObject = new GameObject("AndroidGameplayCamera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.15f, 0.16f, 0.17f, 1f);
            camera.fieldOfView = 52f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 240f;
            camera.allowHDR = false;
            camera.allowMSAA = false;

            if (target != null)
            {
                Quaternion orbit = Quaternion.Euler(AndroidCameraPitch, AndroidCameraYaw, 0f);
                cameraObject.transform.position = target.position + orbit * Vector3.back * AndroidCameraDistance;
                cameraObject.transform.rotation = Quaternion.LookRotation(
                    (target.position + Vector3.up * AndroidCameraLookHeight) - cameraObject.transform.position,
                    Vector3.up);
            }

            CameraOcclusionFader occlusionFader = cameraObject.AddComponent<CameraOcclusionFader>();
            occlusionFader.SetTarget(target);
            camera.enabled = false;
            return camera;
        }

        private CameraOcclusionFader cameraOcclusionFader;

        private void LateUpdate()
        {
            // Hold the camera where the fight ended during the evacuation. If the
            // camera kept tracking the player as the ship ascends, the ship would
            // stay centred instead of visibly leaving the frame in two seconds.
            if (stageTwoVictorySequence != null && stageTwoVictorySequence.IsRunning)
                return;
            if (stageNumber == 3 && StageThreeWorldBuilder.IsAnyCinematicActive)
                return;
            if (stageNumber == 4 && stageFourWorldBuilder != null && stageFourWorldBuilder.IsCinematic)
                return;

#if UNITY_ANDROID
            if (androidRuntimeCamera == null || player == null)
                return;

            if (cameraOcclusionFader == null)
                cameraOcclusionFader = androidRuntimeCamera.GetComponent<CameraOcclusionFader>();
            if (cameraOcclusionFader != null)
            {
                cameraOcclusionFader.SetTarget(player.transform);
                cameraOcclusionFader.SetStageTwoMode(stageNumber >= 2);
            }

            Quaternion orbit = Quaternion.Euler(AndroidCameraPitch, AndroidCameraYaw, 0f);
            Vector3 desired = player.transform.position + orbit * Vector3.back * AndroidCameraDistance;
            androidRuntimeCamera.transform.position = Vector3.Lerp(
                androidRuntimeCamera.transform.position,
                desired,
                1f - Mathf.Exp(-12f * Time.deltaTime));

            Vector3 cameraForward = Quaternion.Euler(0f, AndroidCameraYaw, 0f) * Vector3.forward;
            Vector3 lookTarget = player.transform.position
                + cameraForward * AndroidCameraLookAhead
                + Vector3.up * AndroidCameraLookHeight;
            Vector3 direction = lookTarget - androidRuntimeCamera.transform.position;
            if (direction.sqrMagnitude > 0.001f)
                androidRuntimeCamera.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
#endif
        }

        private IEnumerator EnableCameraAfterSafeFrames(Camera activeCamera, CameraFollow25D followCamera)
        {
#if UNITY_ANDROID
            // Deliberately hold rendering off for a long clean interval. If the process
            // exits before this point, the camera/render hand-off is not the cause.
            for (int i = 0; i < 120; i++)
                yield return null;

            if (this == null || !isActiveAndEnabled)
                yield break;

            if (followCamera != null)
            {
                followCamera.SetTarget(player != null ? player.transform : null);
                followCamera.enabled = true;
            }

            yield return null;

            if (activeCamera != null)
                activeCamera.enabled = true;

            StartupCheckpoint.Set("AndroidCameraActivatedAfterIsolation");
#else
            if (followCamera != null)
                followCamera.enabled = true;
            if (activeCamera != null)
                activeCamera.enabled = true;
#endif
        }


        private IEnumerator InitializeMatchServices()
        {
#if UNITY_ANDROID
            // DIAGNOSTIC PASS: after MatchCoreReady, enable exactly one subsystem at a time.
            // This build enables ONLY the Android camera, then waits for a long clean render
            // window. If it crashes, the last checkpoint tells us the camera/render boundary.
            Camera activeCamera = androidRuntimeCamera != null
                ? androidRuntimeCamera
                : (mainCameraRoot != null ? mainCameraRoot.GetComponent<Camera>() : null);
            CameraFollow25D follow = androidRuntimeCamera != null
                ? null
                : (activeCamera != null ? activeCamera.GetComponent<CameraFollow25D>() : null);

            StartupCheckpoint.Set("AndroidPostCoreEntered");
            StartupCheckpoint.Set("AndroidCameraActivationStarted");

            if (follow != null)
            {
                StartupCheckpoint.Set("AndroidCameraFollowAboutToEnable");
                follow.SetTarget(player != null ? player.transform : null);
                follow.enabled = true;
                StartupCheckpoint.Set("AndroidCameraFollowEnabled");
            }

            yield return null;
            StartupCheckpoint.Set("AndroidCameraEnableAboutToHappen");

            if (activeCamera != null)
                activeCamera.enabled = true;

            StartupCheckpoint.Set("AndroidCameraEnabled");

            if (player != null)
                player.LockMovementFor(0.20f);

            // Keep a short camera settling window while preserving the diagnostic checkpoint.
            for (int i = 0; i < 8; i++)
                yield return null;

            StartupCheckpoint.Set("AndroidCameraStable120Frames");

            // DIAGNOSTIC PASS 2: camera is proven stable. Now enable ONLY the mobile
            // input/UI layer. HUD, minimap rendering and enemies remain disabled.
            StartupCheckpoint.Set("AndroidPlayerActivationStarted");

            // GateGameplay(false) deliberately disabled the player during the
            // crash-isolation phase. Re-enable it before arming touch input so
            // SetMoveInput/Weapon/Aim can actually drive the live player.
            if (player != null)
            {
                player.enabled = true;
                player.SetMovementEnabled(true);
                StartupCheckpoint.Set("AndroidPlayerActivated");
            }

            StartupCheckpoint.Set("AndroidInputActivationStarted");

            // MobileInputHub is now the single Android touch owner. Movement and all
            // combat buttons share one dispatcher so multi-touch cannot overwrite movement.
            if (mobileInput != null)
            {
                mobileInput.ActivateForMatch(player, activeCamera);
                mobileInput.enabled = true;
            }

            StartupCheckpoint.Set("AndroidInputActivated");

            // Let joystick/buttons settle briefly before enabling the HUD.
            for (int i = 0; i < 8; i++)
                yield return null;

            StartupCheckpoint.Set("AndroidInputStable120Frames");
            startupStatus = "INPUT STABLE — enabling gameplay services one at a time";

            // PASS 3: enable only the lightweight HUD, then prove it is stable.
            StartupCheckpoint.Set("AndroidHudActivationStarted");
            if (combatHud == null)
                combatHud = FindFirstObjectByType<RuntimeCombatHUD>(FindObjectsInactive.Include);
            if (combatHud != null)
            {
                combatHud.ConfigurePlayer(player);
                // PrototypeFlow.DrawAndroidPresentationHUD now owns the Android HUD.
                // Keep this overlapping secondary panel off on Android.
                combatHud.enabled = false;
            }

            for (int i = 0; i < 8; i++)
                yield return null;

            StartupCheckpoint.Set("AndroidHudStable120Frames");

            // Production Android path: the core, camera, touch input and HUD have
            // each survived a clean 120-frame window. Keep the lightweight schematic
            // minimap in PrototypeFlow (no extra RenderTexture camera), then release
            // the existing enemy service in a delayed, bounded configuration.
            StartupCheckpoint.Set("AndroidGameplayServicesActivationStarted");
            startupStatus = "GAMEPLAY STABLE — preparing city activity";

            if (enemySpawner == null)
                enemySpawner = gameRoot != null
                    ? gameRoot.GetComponentInChildren<EnemySpawner>(true)
                    : FindFirstObjectByType<EnemySpawner>(FindObjectsInactive.Include);

            yield return new WaitForSecondsRealtime(0.15f);

            if (enemySpawner != null && player != null)
            {
                if (stageNumber == 3 || stageNumber == 4)
                {
                    enemySpawner.enabled = false;
                }
                else
                {
                    if (stageNumber == 2)
                    {
                        StageTwoArenaManager arena = GetComponent<StageTwoArenaManager>();
                        if (arena == null) arena = gameObject.AddComponent<StageTwoArenaManager>();
                        arena.BeginArena(player.transform, 9);
                        enemySpawner.ConfigureStageTwoArena(player.transform);
                    }
                    else
                    {
                        enemySpawner.Configure(player.transform, 24, 84f, 0f);
                    }
                    enemySpawner.enabled = true;
                }
                StartupCheckpoint.Set("AndroidEnemyServiceEnabled");
            }

            // Do not create the secondary minimap RenderTexture on Android. The
            // presentation minimap above is intentionally GPU-light and stable.
            StartupCheckpoint.Set("AndroidGameplayServicesReady");
            startupStatus = "MATCH READY";
            matchInputArmed = true;
            StartCoroutine(CaptureStagePreviewOnce(stageNumber));
            yield break;
#else
            yield return null;

            // The desktop/editor branch uses the same explicit activation contract as
            // Android. Enabling the MonoBehaviour alone leaves matchActive false, so
            // MobileInputHub.Update would return before reading keyboard/mouse input.
            if (mobileInput != null)
            {
                mobileInput.ActivateForMatch(player, activeCamera);
                mobileInput.EnableMinimap();
                mobileInput.enabled = true;
            }

            matchInputArmed = true;
            if (player == null) yield break;

            if (enemySpawner == null)
                enemySpawner = FindFirstObjectByType<EnemySpawner>(FindObjectsInactive.Include);

            if (enemySpawner != null)
            {
                if (stageNumber == 3 || stageNumber == 4)
                {
                    enemySpawner.enabled = false;
                }
                else
                {
                    if (stageNumber == 2)
                    {
                        StageTwoArenaManager arena = GetComponent<StageTwoArenaManager>();
                        if (arena == null) arena = gameObject.AddComponent<StageTwoArenaManager>();
                        arena.BeginArena(player.transform, 9);
                        enemySpawner.ConfigureStageTwoArena(player.transform);
                    }
                    else
                    {
                        enemySpawner.Configure(player.transform, 24, 84f, 0f);
                    }
                    enemySpawner.enabled = true;
                }
            }

            if (combatHud == null)
                combatHud = FindFirstObjectByType<RuntimeCombatHUD>(FindObjectsInactive.Include);

            if (combatHud != null)
            {
                combatHud.ConfigurePlayer(player);
                combatHud.enabled = true;
            }

            StartupCheckpoint.Set("MatchServicesReady");
            StartCoroutine(CaptureStagePreviewOnce(stageNumber));
#endif
        }

        private IEnumerator CaptureStagePreviewOnce(int targetStage)
        {
            targetStage = Mathf.Clamp(targetStage, 1, 4);
            string path = GetStagePreviewPath(targetStage);
            if (File.Exists(path)) yield break;

            float cinematicWaitStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - cinematicWaitStart < 20f)
            {
                bool cinematic = targetStage == 3 && StageThreeWorldBuilder.IsAnyCinematicActive;
                cinematic |= targetStage == 4 && stageFourWorldBuilder != null && stageFourWorldBuilder.IsCinematic;
                if (!cinematic) break;
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.85f);
            yield return new WaitForEndOfFrame();

            Texture2D source = null;
            Texture2D preview = null;
            RenderTexture renderTexture = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                int captureY = Mathf.RoundToInt(Screen.height * 0.10f);
                int captureHeight = Mathf.Max(1, Mathf.RoundToInt(Screen.height * 0.80f));
                int targetWidth = Screen.width >= Screen.height ? 320 : 180;
                int targetHeight = Screen.width >= Screen.height ? 180 : 320;
                source = new Texture2D(Screen.width, captureHeight, TextureFormat.RGB24, false);
                source.ReadPixels(new Rect(0, captureY, Screen.width, captureHeight), 0, 0, false);
                source.Apply(false, false);

                renderTexture = RenderTexture.GetTemporary(targetWidth, targetHeight, 0,
                    RenderTextureFormat.ARGB32);
                Graphics.Blit(source, renderTexture);
                RenderTexture.active = renderTexture;
                preview = new Texture2D(targetWidth, targetHeight, TextureFormat.RGB24, false);
                preview.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0, false);
                preview.Apply(false, false);

                Directory.CreateDirectory(Application.persistentDataPath);
                File.WriteAllBytes(path, preview.EncodeToPNG());
                stagePreviewLoadAttempted = false;
                StartupCheckpoint.Set("StagePreviewCaptured_Stage" + targetStage);
                Debug.Log("PERSIA_LEVEL_PREVIEW: saved actual Stage " + targetStage + " view to " + path);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("PERSIA_LEVEL_PREVIEW: Stage " + targetStage + " capture failed: " + ex.Message);
            }
            finally
            {
                RenderTexture.active = previous;
                if (renderTexture != null) RenderTexture.ReleaseTemporary(renderTexture);
                if (source != null) Destroy(source);
                if (preview != null) Destroy(preview);
            }
        }

        private void EnsureRuntimeGameplayServices()
        {
            if (gameRoot == null)
                return;

            if (enemySpawner == null)
            {
                enemySpawner = gameRoot.GetComponentInChildren<EnemySpawner>(true);
                if (enemySpawner == null)
                    enemySpawner = gameRoot.AddComponent<EnemySpawner>();

                enemySpawner.enabled = false;
            }

            if (combatHud == null)
            {
                combatHud = gameRoot.GetComponentInChildren<RuntimeCombatHUD>(true);
                if (combatHud == null)
                    combatHud = gameRoot.AddComponent<RuntimeCombatHUD>();

                combatHud.enabled = false;
            }

            if (combatHud != null && player != null)
                combatHud.ConfigurePlayer(player);
        }

        private IEnumerator ActivateRoot(GameObject root, string rootName)
        {
            if (root == null)
                yield break;

            if (!root.activeSelf)
            {
                startupStatus = "Starting " + rootName + "...";
                root.SetActive(true);
                yield return null;
            }
        }

        private void GateGameplay(bool enabled)
        {
            if (player != null) player.enabled = enabled;
#if !UNITY_ANDROID
            if (mobileInput != null) mobileInput.enabled = enabled && (matchInputArmed || !Application.isMobilePlatform);
#endif
            if (combatHud != null) combatHud.enabled = enabled;
            if (enemySpawner != null) enemySpawner.enabled = enabled;
            if (!enabled)
                matchInputArmed = false;
        }

        private void ApplyHeroStyle(int heroIndex)
        {
            if (player == null) return;

            Color body = heroIndex == 0 ? new Color(0.48f, 0.16f, 0.08f)
                : heroIndex == 1 ? new Color(0.07f, 0.34f, 0.44f)
                : heroIndex == 2 ? new Color(0.12f, 0.36f, 0.20f)
                : heroIndex == 3 ? new Color(0.34f, 0.12f, 0.40f)
                : new Color(0.40f, 0.28f, 0.08f);
            Color accent = heroIndex == 0 ? new Color(0.91f, 0.65f, 0.10f)
                : heroIndex == 1 ? new Color(0.78f, 0.86f, 0.88f)
                : heroIndex == 2 ? new Color(0.70f, 0.84f, 0.20f)
                : new Color(0.92f, 0.28f, 0.22f);

            StylizedCharacterVisual visual = player.GetComponentInChildren<StylizedCharacterVisual>(true);
            if (visual != null)
            {
                visual.ConfigurePlayerHero(heroIndex);
                return;
            }
        }

        private Vector2 WorldToMap(Vector2 world, Rect rect)
        {
            float x = Mathf.InverseLerp(-96f, 96f, world.x);
            float y = Mathf.InverseLerp(96f, -96f, world.y);
            return new Vector2(rect.x + x * rect.width, rect.y + y * rect.height);
        }

        
        private string GetStageTwoResultMessage()
        {
            StageTwoArenaManager arena = GetComponent<StageTwoArenaManager>();
            int rank = arena != null ? arena.LastLocalRank : 0;
            if (rank == 1) return "1ST PLACE  •  NEXT STAGE UNLOCKED  •  +300 COINS";
            if (rank == 2) return "2ND PLACE  •  VOID RIFLE REWARD IN STORE";
            if (rank == 3) return "3RD PLACE  •  ALIEN SWORD REWARD IN STORE";
            return "ARENA CLEARED  •  FINAL RANK #" + rank + "  •  CHECK THE STORE";
        }

        private void DrawPreEvacuationResultPanel(GameSession session, string resultText,
            string continueLabel, System.Action onContinue)
        {
            float scale = GetUiScale();
            float width = Mathf.Min(Screen.width - 40f * scale, 680f * scale);
            float height = Mathf.Min(Screen.height - 40f * scale, 260f * scale);
            Rect panel = new Rect((Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f, width, height);
            Fill(panel, new Color(0.025f, 0.05f, 0.08f, 0.97f));
            Fill(new Rect(panel.x, panel.y, panel.width, 5f * scale),
                new Color(0.22f, 0.78f, 0.34f, 1f));
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 20f * scale,
                panel.width - 36f * scale, 42f * scale), "VICTORY", headerStyle);
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 70f * scale,
                panel.width - 36f * scale, 36f * scale), resultText, bodyStyle);
            GUI.Label(new Rect(panel.x + 18f * scale, panel.y + 112f * scale,
                panel.width - 36f * scale, 28f * scale),
                "SCORE " + session.Score + "   •   HOSTILES " + session.EnemiesDefeated, smallStyle);
            float buttonWidth = Mathf.Min(width - 36f * scale, 440f * scale);
            Rect button = new Rect(panel.center.x - buttonWidth * 0.5f,
                panel.yMax - 58f * scale, buttonWidth, 42f * scale);
            if (GUI.Button(button, continueLabel, buttonStyle))
            {
                onContinue?.Invoke();
                StartupCheckpoint.Set("VictoryResultAcknowledged_Stage" + stageNumber);
            }
        }

        private void RestartCurrentStageInPlace()
        {
            int restartStage = Mathf.Clamp(stageNumber, 1, 4);
            Time.timeScale = 1f;
            if (mobileInput != null) mobileInput.DeactivateMatch();
            GateGameplay(false);
            if (activeCamera != null) activeCamera.enabled = false;
            if (androidRuntimeCamera != null)
            {
                Destroy(androidRuntimeCamera.gameObject);
                androidRuntimeCamera = null;
            }
            activeCamera = null;
            followCamera = null;
            if (playerRoot != null) playerRoot.SetActive(false);
            if (gameRoot != null) gameRoot.SetActive(false);
            StageThreeWorldBuilder.ClearExistingWorld();
            StageFourWorldBuilder.ClearExistingWorld();
            if (stageThreeWorldBuilder != null) { Destroy(stageThreeWorldBuilder); stageThreeWorldBuilder = null; }
            if (stageFourWorldBuilder != null) { Destroy(stageFourWorldBuilder); stageFourWorldBuilder = null; }
            if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
            stageNumber = restartStage;
            forceStageOneWorldRebuildForTest = restartStage == 1;
            stageTwoLobbyReady = restartStage != 2;
            StageFourEscapeSequence oldEscape = gameRoot != null ? gameRoot.GetComponent<StageFourEscapeSequence>() : null;
            if (oldEscape != null) Destroy(oldEscape);
            stageThreeResultAcknowledged = false;
            spawnChosen = true;
            spawnWorld = restartStage == 3 ? new Vector2(0f, -97f) : restartStage == 4 ? Vector2.zero : spawnWorld;
            matchPaused = false;
            resultOverlayStartTime = -1f;
            stageThreePreloadInProgress = false;
            stageThreePreloadStatus = string.Empty;
            startingMatch = false;
            mode = ScreenMode.MainMenu;
            startupStatus = "Restarting current mission...";
            StartCoroutine(BeginMainGameAfterMenuFrame());
        }

        private void DrawAndroidResultOverlay()
        {
            EnsureUiInitialized();

            GameSession session = GameSession.Instance;
            if (session == null || !session.IsFinished)
                return;
            // Stage 2 victory is a separate evacuation sequence, triggered by
            // EnemySpawner only after the final wave has spawned and every alien is dead.
            if (session.PlayerWon && stageNumber == 2)
            {
                // The final standings are informational, not a confirmation step.
                // Update() starts the evacuation automatically; until it starts,
                // keep the results on screen and do not expose PLAY AGAIN/MAIN MENU.
                DrawStageTwoFinalResultsOverlay();
                return;
            }
            if (session.PlayerWon && stageNumber == 3 && !stageThreeResultAcknowledged)
            {
                DrawPreEvacuationResultPanel(session,
                    "STAGE 3 COMPLETE  •  CAMPAIGN REWARD SECURED",
                    "CONTINUE TO STAGE 4", () => stageThreeResultAcknowledged = true);
                return;
            }

            // The blue extraction gate is reserved for Stage 1's final opponent.
            if (session.PlayerWon && stageNumber == 1)
            {
                float elapsed = Mathf.Max(0f, Time.unscaledTime - resultOverlayStartTime);
                if (elapsed < 1.65f)
                {
                    float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 8f);
                    float beamWidth = Mathf.Max(18f, Screen.width * 0.055f);
                    float beamX = Screen.width * 0.5f;
                    Fill(new Rect(beamX - beamWidth * 1.8f, 0f, beamWidth * 3.6f, Screen.height), new Color(0.10f, 0.44f, 1f, 0.12f * pulse));
                    Fill(new Rect(beamX - beamWidth * 0.55f, 0f, beamWidth * 1.1f, Screen.height), new Color(0.18f, 0.58f, 1f, 0.24f * pulse));
                    Fill(new Rect(beamX - beamWidth * 0.12f, 0f, beamWidth * 0.24f, Screen.height), new Color(0.72f, 0.91f, 1f, 0.52f * pulse));
                    DrawCircle(new Vector2(beamX, Screen.height * 0.82f), Screen.width * (0.08f + 0.02f * pulse), new Color(0.14f, 0.60f, 1f, 0.75f * pulse));
                    GUI.Label(new Rect(0f, Screen.height * 0.20f, Screen.width, 70f), "✦  BLUE EXTRACTION GATE  ✦", menuHeaderStyle);
                    GUI.Label(new Rect(0f, Screen.height * 0.30f, Screen.width, 42f), "PREPARING NEXT STAGE...", menuBodyStyle);
                    return;
                }
                if (stageNumber == 1)
                {
                    // Replaying Stage 1 must not advance or overwrite the saved campaign.
                    if (stageTestRun && !stageChainTest)
                    {
                        GoToMainMenu();
                        ShowLobbyNotice("STAGE 1 REPLAY COMPLETE  •  CAMPAIGN PROGRESS PRESERVED");
                        return;
                    }

                    // The mission only becomes a win after the player enters the
                    // captive-house extraction beam, which has already rescued Anahita.
                    BeginStageTwoSelection();
                    return;
                }
            }
            float width = Mathf.Min(Screen.width - 64f, 720f);
            float height = Mathf.Min(Screen.height - 80f, 340f);
            Rect panel = new Rect(
                (Screen.width - width) * 0.5f,
                (Screen.height - height) * 0.5f,
                width,
                height);

            Fill(panel, new Color(0.025f, 0.05f, 0.08f, 0.97f));
            Fill(new Rect(panel.x, panel.y, panel.width, 6f),
                session.PlayerWon
                    ? new Color(0.22f, 0.78f, 0.34f, 1f)
                    : new Color(0.84f, 0.24f, 0.20f, 1f));

            GUI.Label(
                new Rect(panel.x + 20f, panel.y + 36f, panel.width - 40f, 60f),
                session.PlayerWon ? "VICTORY" : "GAME OVER",
                headerStyle);

            GUI.Label(
                new Rect(panel.x + 20f, panel.y + 106f, panel.width - 40f, 34f),
                session.PlayerWon
                    ? (stageNumber == 2 ? GetStageTwoResultMessage()
                        : stageNumber >= 3 ? "MISSION COMPLETE  •  CAMPAIGN REWARD SECURED"
                        : "Extraction reached. Mission complete.")
                    : "Your fighter was defeated.",
                bodyStyle);

            GUI.Label(
                new Rect(panel.x + 20f, panel.y + 146f, panel.width - 40f, 28f),
                "SCORE  " + session.Score + "    ENEMIES  " + session.EnemiesDefeated,
                smallStyle);

            float buttonGap = 14f;
            float buttonWidth = (panel.width - 64f - buttonGap) * 0.5f;
            float buttonY = panel.y + panel.height - 82f;
            if (GUI.Button(
                new Rect(panel.x + 32f, buttonY, buttonWidth, 54f),
                "PLAY AGAIN",
                buttonStyle))
            {
                if (stageTestRun)
                {
                    // Keep the saved campaign stage while restarting the requested test;
                    // reloading the scene here would lose this temporary test-mode state.
                    BeginStageTestEntry(stageNumber);
                }
                else if (stageNumber == 2)
                {
                    Time.timeScale = 1f;
                    if (GameSession.Instance != null) GameSession.Instance.ResetMatch();
                    BeginStageTwoSelection();
                }
                else
                {
                    RestartCurrentStageInPlace();
                }
            }

            if (GUI.Button(
                new Rect(panel.x + 32f + buttonWidth + buttonGap, buttonY, buttonWidth, 54f),
                "MAIN MENU",
                buttonStyle))
            {
                GoToMainMenu();
            }
        }

        // Dedicated shortcut so Stage 3 can be entered from the Stage 2 result
        // screen without replaying Stage 1. Stage 3 world construction is added
        // separately; this only establishes the independent test entry point.
        
        private void EnsureUiInitialized()
        {
            if (pixel == null)
                CreateTextures();
            if (titleStyle == null || uiStyleScreenHeight != Screen.height)
                BuildStyles();
            if (menuTitleStyle == null || menuStyleScreenHeight != Screen.height)
                BuildMenuStyles();
        }

        private void CreateTextures()
        {
            pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            pixel.SetPixel(0, 0, Color.white);
            pixel.Apply();
            mapTexture = pixel;
        }

        private void BuildStyles()
        {
            float scale = GetUiScale();
            uiStyleScreenHeight = Screen.height;
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(34f * scale), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            headerStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(32f * scale), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20f * scale), alignment = TextAnchor.MiddleCenter };
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(19f * scale), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            objectiveStyle = new GUIStyle(smallStyle) { fontSize = Mathf.RoundToInt(16f * scale), wordWrap = true, alignment = TextAnchor.MiddleLeft };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(20f * scale), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }
        private void BuildMenuStyles()
        {
            float scale = GetUiScale();
            menuStyleScreenHeight = Screen.height;

            menuTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(44f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
            menuTitleStyle.normal.textColor = new Color(1f, 0.84f, 0.42f, 1f);

            menuHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(32f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            menuHeaderStyle.normal.textColor = new Color(1f, 0.88f, 0.58f, 1f);

            menuBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(22f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
            menuBodyStyle.normal.textColor = Color.white;

            menuSmallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(18f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            menuSmallStyle.normal.textColor = new Color(0.91f, 0.94f, 0.98f, 1f);

            menuButtonStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(24f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                padding = new RectOffset(8, 8, 4, 4)
            };
            menuButtonStyle.normal.textColor = new Color(1f, 0.92f, 0.72f, 1f);
        }

        private bool DrawFantasyButton(Rect rect, string label, bool selected = false)
        {
            float scale = GetUiScale();
            bool hovered = Event.current != null && rect.Contains(Event.current.mousePosition);
            Color edge = selected || hovered
                ? new Color(0.30f, 0.94f, 0.98f, 0.92f)
                : new Color(0.35f, 0.66f, 0.78f, 0.68f);

            // Layered translucent glass with a lower shadow and top bevel gives
            // menu controls a raised, readable appearance without changing layout.
            Fill(new Rect(rect.x + 3f * scale, rect.y + 5f * scale, rect.width, rect.height),
                new Color(0f, 0f, 0f, 0.36f));
            Fill(rect, edge);
            float inset = Mathf.Max(2f, 2.5f * scale);
            Rect inner = new Rect(rect.x + inset, rect.y + inset,
                Mathf.Max(0f, rect.width - inset * 2f), Mathf.Max(0f, rect.height - inset * 2f));
            Fill(inner, new Color(0.025f, 0.075f, 0.12f, 0.78f));
            Fill(new Rect(inner.x + 2f * scale, inner.y + 2f * scale,
                Mathf.Max(0f, inner.width - 4f * scale), Mathf.Max(1f, rect.height * 0.20f)),
                new Color(0.52f, 0.86f, 0.98f, selected || hovered ? 0.25f : 0.13f));
            Fill(new Rect(inner.x + 2f * scale, inner.yMax - 3f * scale,
                Mathf.Max(0f, inner.width - 4f * scale), 2f * scale),
                new Color(0f, 0f, 0f, 0.30f));
            Fill(new Rect(inner.x + 2f * scale, inner.y + 2f * scale,
                2f * scale, Mathf.Max(0f, inner.height - 4f * scale)),
                new Color(0.65f, 0.94f, 1f, 0.34f));

            bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
            GUI.Label(rect, label, menuButtonStyle);
            // Native Android menu touch handling can change screens in Update before
            // the synthesized IMGUI mouse event is processed. Suppress that same-frame
            // click so the new screen cannot accidentally activate a second button.
            if (Time.frameCount == suppressMenuButtonClicksFrame)
                return false;
            return clicked;
        }

        private void Fill(Rect rect, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, pixel);
            GUI.color = old;
        }

        private void DrawCircle(Vector2 center, float radius, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}