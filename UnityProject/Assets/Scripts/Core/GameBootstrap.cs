using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] private Camera gameplayCamera;
        [SerializeField] private float worldSize = 220.8f;
        [SerializeField] private int seed = 32025;
        [SerializeField] private int enemyCount = 8;
        [SerializeField] private float enemySpawnRadius = 44f;
        // Stage two is opt-in; the existing first-stage city remains the default path.
        private bool stageTwoRequested;
        private int stageTwoLayoutVariant;
        private GameObject captiveVillageGirlRoot;
        private Vector3 captiveVillageGirlPosition;
        // Keep the blue beam at the house interior while Anahita waits just outside
        // its front entrance, so the player can free her before stepping into the beam.
        private Vector3 captiveVillageGirlBeaconPosition;

        public bool VillageGirlRescued { get; private set; }

        // Read-only geometry snapshots used by the Stage 2 tactical HUD map.
        // Every item is recorded at the moment the matching 3D world object is built.
        public bool HasStageOneMapData => !stageTwoRequested && IsWorldReady && androidBuildingCenters.Count > 0;
        public float StageOneMapWorldHalfExtent => worldSize * 0.5f;
        public IReadOnlyList<Vector3> StageOneMapBuildingCenters => androidBuildingCenters;
        public IReadOnlyList<Vector2> StageOneMapBuildingHalfExtents => androidBuildingHalfExtents;
        public IReadOnlyList<Vector3> StageOneMapRoadStarts => androidStageOneMapRoadStarts;
        public IReadOnlyList<Vector3> StageOneMapRoadEnds => androidStageOneMapRoadEnds;
        public IReadOnlyList<float> StageOneMapRoadWidths => androidStageOneMapRoadWidths;
        public IReadOnlyList<Vector3> StageOneMapTreePositions => androidStageOneMapTreePositions;
        public IReadOnlyList<Vector3> StageOneMapGreenCenters => androidStageOneMapGreenCenters;
        public IReadOnlyList<Vector3> StageOneMapGreenSizes => androidStageOneMapGreenSizes;
        public IReadOnlyList<Color> StageOneMapGreenColors => androidStageOneMapGreenColors;
        public IReadOnlyList<Vector3> StageOneMapPlazaCenters => androidStageOneMapPlazaCenters;
        public IReadOnlyList<Vector3> StageOneMapPlazaSizes => androidStageOneMapPlazaSizes;

        public bool HasStageTwoMapData => stageTwoRequested && IsWorldReady && androidBuildingCenters.Count > 0;
        public IReadOnlyList<Vector3> StageTwoMapBuildingCenters => androidBuildingCenters;
        public IReadOnlyList<Vector2> StageTwoMapBuildingHalfExtents => androidBuildingHalfExtents;
        public IReadOnlyList<Vector3> StageTwoMapRoadStarts => androidStageTwoMapRoadStarts;
        public IReadOnlyList<Vector3> StageTwoMapRoadEnds => androidStageTwoMapRoadEnds;
        public IReadOnlyList<float> StageTwoMapRoadWidths => androidStageTwoMapRoadWidths;
        public IReadOnlyList<Vector3> StageTwoMapGardenCenters => androidStageTwoMapGardenCenters;
        public IReadOnlyList<Vector3> StageTwoMapGardenSizes => androidStageTwoMapGardenSizes;
        public IReadOnlyList<Vector3> StageTwoMapFieldCenters => androidStageTwoMapFieldCenters;
        public IReadOnlyList<Vector3> StageTwoMapFieldSizes => androidStageTwoMapFieldSizes;
        public IReadOnlyList<Vector3> StageTwoMapTreePositions => androidStageTwoMapTreePositions;

        public bool IsWorldReady { get; private set; }
        public bool IsWorldPreparing { get; private set; }
        public bool WorldBuildFailed { get; private set; }
        public string WorldBuildError { get; private set; } = string.Empty;
        public string CurrentStage { get; private set; } = "Stage 0: waiting for battlefield preparation...";

        private Transform worldRoot;
        private Material roadMaterial;
        private Material buildingMaterial;
        private Material roofMaterial;
        private Material accentMaterial;
        private bool prepareRequested;
        // Reuse identical primitive meshes across the whole Android city. Creating a
        // separate Mesh asset for every window, road dash and facade piece was causing
        // unnecessary native/managed memory pressure during match startup.
        private Mesh androidUnitCubeMesh;
        private Mesh androidUnitQuadMesh;

        // Static city visuals are accumulated into a small number of baked meshes.
        // This keeps the same detail while dramatically reducing GameObjects/Renderers.
        private sealed class AndroidBoxBatch
        {
            public readonly Material Material;
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector3> Normals = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Triangles = new List<int>();

            public AndroidBoxBatch(Material material) => Material = material;
        }

        private readonly Dictionary<Material, AndroidBoxBatch> androidBoxBatches =
            new Dictionary<Material, AndroidBoxBatch>();
        private readonly Dictionary<int, Material> stageTwoLitMaterialCache =
            new Dictionary<int, Material>();
        private readonly Dictionary<int, Material> stageOnePbrMaterialCache =
            new Dictionary<int, Material>();
        private Shader stageTwoLitShader;
        // Each Android house owns its own batched renderers so the camera can fade
        // only the building that actually blocks the player, not every house at once.
        private Transform androidCurrentBuildingRoot;

        private void ReportStage(string message, string checkpoint)
        {
            CurrentStage = message;
            StartupCheckpoint.Set(checkpoint);
            Debug.Log("[PERSIA STARTUP] " + message);
        }

        private void OnEnable() => StartupCheckpoint.Set("GameBootstrapOnEnable");

        private void Awake()
        {
            IsWorldReady = false;
            StartupCheckpoint.Set("GameBootstrapAwakeEntered");
            StartupCheckpoint.Set("GameBootstrapAwake");
        }

        private void Start() => StartupCheckpoint.Set("GameBootstrapStartEntered");

        public void PrepareWorld()
        {
            if (prepareRequested || IsWorldReady || IsWorldPreparing) return;
            prepareRequested = true;
            StartCoroutine(BuildWorldAfterStartup());
        }

        /// <summary>For the temporary main-menu test entry, rebuilds a clean Stage 1 world.</summary>
        public void PrepareStageOneWorldForTest()
        {
            ExtractionBeacon.ClearForStageTransition();
            stageTwoRequested = false;
            stageTwoLayoutVariant = 0;
            prepareRequested = false;
            IsWorldReady = false;
            IsWorldPreparing = false;
            WorldBuildFailed = false;
            WorldBuildError = string.Empty;
            extractionBeaconShown = false;
            VillageGirlRescued = PlayerPrefs.GetInt("PW.AnahitaUnlocked", 0) != 0;
            captiveVillageGirlRoot = null;
            PrepareWorld();
        }

        /// <summary>Rebuilds the battlefield as the stage-two Iranian village.</summary>
        /// <remarks>Only called after stage one has been completed. The normal stage-one
        /// preparation path and layout are unchanged.</remarks>
        public void PrepareStageTwoVillage(int layoutVariant)
        {
            // Remove the blue extraction beam left by Stage 1; Stage 2 should not
            // begin with a persistent blue objective light.
            ExtractionBeacon.ClearForStageTransition();
            VillageGirlRescued = PlayerPrefs.GetInt("PW.AnahitaUnlocked", 0) != 0;
            stageTwoRequested = true;
            stageTwoLayoutVariant = Mathf.Clamp(layoutVariant, 0, 2);
            prepareRequested = false;
            IsWorldReady = false;
            IsWorldPreparing = false;
            WorldBuildFailed = false;
            WorldBuildError = string.Empty;
            PrepareWorld();
        }

        /// <summary>
        /// Releases the completed Stage 1/2 world before Stage 3 allocates its larger
        /// alien environment. The campaign keeps the same scene and the retained
        /// evacuation ship; only the previous battlefield and its runtime assets go.
        /// </summary>
        public void ReleaseWorldForStageTransition()
        {
            ExtractionBeacon.ClearForStageTransition();

            // The Stage 2 arena's combatants and projectiles are not children of
            // worldRoot. Destroy them explicitly or the large Stage 3 world is built
            // while their renderers, colliders and navigation buffers are still alive.
            int releasedEnemies = 0;
            EnemyChase[] oldEnemies = FindObjectsByType<EnemyChase>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < oldEnemies.Length; i++)
            {
                if (oldEnemies[i] == null) continue;
                Destroy(oldEnemies[i].gameObject);
                releasedEnemies++;
            }

            EnemyProjectile[] oldEnemyProjectiles = FindObjectsByType<EnemyProjectile>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < oldEnemyProjectiles.Length; i++)
            {
                if (oldEnemyProjectiles[i] != null)
                    Destroy(oldEnemyProjectiles[i].gameObject);
            }

            Projectile[] oldPlayerProjectiles = FindObjectsByType<Projectile>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < oldPlayerProjectiles.Length; i++)
            {
                if (oldPlayerProjectiles[i] != null)
                    Destroy(oldPlayerProjectiles[i].gameObject);
            }

            PickupItem[] oldPickups = FindObjectsByType<PickupItem>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < oldPickups.Length; i++)
            {
                if (oldPickups[i] != null)
                    Destroy(oldPickups[i].gameObject);
            }

            Debug.Log("PERSIA_TRANSITION: released Stage 2 enemies=" + releasedEnemies +
                ", enemy projectiles=" + oldEnemyProjectiles.Length +
                ", player projectiles=" + oldPlayerProjectiles.Length +
                ", pickups=" + oldPickups.Length + ".");

            // World renderers can reference RuntimeMaterialFactory and
            // stageTwoLitMaterialCache entries that are also used by the player,
            // weapons and projectiles. Destroy the world hierarchy only; never
            // destroy arbitrary sharedMaterials discovered through renderers.
            if (worldRoot != null)
            {
                worldRoot.gameObject.SetActive(false);
                Destroy(worldRoot.gameObject);
                worldRoot = null;
            }

            if (androidUnitCubeMesh != null)
            {
                Destroy(androidUnitCubeMesh);
                androidUnitCubeMesh = null;
            }
            if (androidUnitQuadMesh != null)
            {
                Destroy(androidUnitQuadMesh);
                androidUnitQuadMesh = null;
            }

            roadMaterial = null;
            buildingMaterial = null;
            roofMaterial = null;
            accentMaterial = null;
            stageTwoLitMaterialCache.Clear();
            stageOnePbrMaterialCache.Clear();
            androidBoxBatches.Clear();
            androidCurrentBuildingRoot = null;
            captiveVillageGirlRoot = null;
            VillageGirlRescued = PlayerPrefs.GetInt("PW.AnahitaUnlocked", 0) != 0;
            extractionBeaconShown = false;
            stageTwoRequested = false;
            stageTwoLayoutVariant = 0;
            prepareRequested = false;
            IsWorldReady = false;
            IsWorldPreparing = false;
            WorldBuildFailed = false;
            WorldBuildError = string.Empty;

            StartupCheckpoint.Set("PreviousStageWorldReleasedBeforeStage3");
            Debug.Log("PERSIA_TRANSITION: released previous battlefield assets before Stage 3.");
        }

        private IEnumerator BuildWorldAfterStartup()
        {
            IsWorldPreparing = true;
            IsWorldReady = false;
            WorldBuildFailed = false;
            WorldBuildError = string.Empty;
            yield return null;
            ReportStage("Stage 1: battlefield preparation started.", "WorldBuildStarted");

            System.Exception startupException = null;
            try
            {
                Application.targetFrameRate = Mathf.Max(60, GetHighestRefreshRate());
                QualitySettings.vSyncCount = 0;
                Random.InitState(seed);
                EnsureGameSession();
                RuntimeGameAudio.EnsureInstance();
                GameSession.Instance?.ResetMatch();
                ReportStage("Stage 2: creating game session...", "GameSessionReady");
                ConfigureCameraSafe();
                ConfigureLighting();
                ReportStage("Stage 3: building Android-safe battlefield base...", "BeforeWorldBaseBuilt");
                BuildWorldBase();
                ReportStage("Stage 4: battlefield base completed.", "WorldBaseBuilt");
            }
            catch (System.Exception ex)
            {
                startupException = ex;
            }

            if (startupException != null)
            {
                MarkWorldBuildFailed(startupException);
                yield break;
            }

#if UNITY_ANDROID
            if (stageTwoRequested)
            {
                ReportStage("Stage 5: building village houses in small batches...", "StageTwoVillageBuildStarted");
                yield return StartCoroutine(BuildAndroidVillagePresentationRoutine());
                if (WorldBuildFailed) yield break;

                yield return null;
                ReportStage("Stage 6: adding the village library and landmarks...", "StageTwoLibraryPropsStarted");
                if (!RunWorldBuildStep(BuildAndroidLibraryProps, "StageTwoLibraryPropsReady")) yield break;

                yield return null;
                ReportStage("Stage 7: placing parked vehicles...", "StageTwoVehiclesStarted");
                if (!RunWorldBuildStep(BuildAndroidVillageVehicles, "StageTwoVehiclesReady")) yield break;

                yield return null;
                ReportStage("Stage 8: placing street furniture...", "StageTwoStreetFurnitureStarted");
                if (!RunWorldBuildStep(BuildAndroidVillageStreetFurniture, "StageTwoStreetFurnitureReady")) yield break;

                StartupCheckpoint.Set("StageTwoVillageVehiclesReady");
                yield return null;
            }

            IsWorldReady = true;
            IsWorldPreparing = false;
            ReportStage("Stage 9: Android-safe battlefield ready.", "WorldBuildReady");
            yield break;
#else
            yield return null;
            ReportStage("Stage 5: painting road markings...", "BeforeRoadMarkings");
            if (!RunWorldBuildStep(() => BuildRoadMarkings(8f), "RoadMarkingsBuilt")) yield break;
            yield return null;
            ReportStage("Stage 6: creating city buildings and blocks...", "BeforeCityBlocks");
            if (!RunWorldBuildStep(() => BuildCityBlocks(8f), "CityBlocksBuilt")) yield break;
            yield return null;
            ReportStage("Stage 7: creating landmarks...", "BeforeLandmarks");
            if (!RunWorldBuildStep(BuildLandmarks, "LandmarksBuilt")) yield break;
            yield return null;
            ReportStage("Stage 8: placing trees and vehicles...", "BeforeStreetProps");
            if (!RunWorldBuildStep(BuildStreetProps, "StreetPropsBuilt")) yield break;
            yield return null;
            ReportStage("Stage 9: creating ruined quarter and debris...", "BeforeRuinedQuarter");
            if (!RunWorldBuildStep(BuildRuinedQuarter, "WorldBuildComplete")) yield break;
            IsWorldReady = true;
            IsWorldPreparing = false;
            ReportStage("Stage 10: battlefield completely ready.", "WorldBuildReady");
#endif
        }

        private bool RunWorldBuildStep(System.Action buildStep, string checkpoint)
        {
            try
            {
                buildStep();
                StartupCheckpoint.Set(checkpoint);
                return true;
            }
            catch (System.Exception ex)
            {
                MarkWorldBuildFailed(ex);
                return false;
            }
        }

        private void MarkWorldBuildFailed(System.Exception ex)
        {
            WorldBuildFailed = true;
            WorldBuildError = ex.Message;
            CurrentStage = "FAILED: " + ex.Message;
            IsWorldReady = false;
            IsWorldPreparing = false;
            StartupCheckpoint.Set("WorldBuildFailed");
            Debug.LogException(ex);
        }

        private void EnsureGameSession()
        {
            if (GameSession.Instance != null) return;
            GameObject sessionObject = new GameObject("GameSession");
            sessionObject.AddComponent<GameSession>();
        }

        private void ConfigureCameraSafe()
        {
            if (gameplayCamera == null)
            {
                StartupCheckpoint.Set("CameraMissingSafePath");
                return;
            }
            StartupCheckpoint.Set("CameraSafePathEntered");
        }

        private static int GetHighestRefreshRate()
        {
            int highest = 0;
            Resolution current = Screen.currentResolution;
            Resolution[] supported = Screen.resolutions;
            if (supported != null)
            {
                for (int i = 0; i < supported.Length; i++)
                {
                    Resolution mode = supported[i];
                    if (mode.width == current.width && mode.height == current.height)
                        highest = Mathf.Max(highest, mode.refreshRate);
                }
                if (highest == 0)
                {
                    for (int i = 0; i < supported.Length; i++)
                        highest = Mathf.Max(highest, supported[i].refreshRate);
                }
            }
            return highest > 0 ? highest : current.refreshRate;
        }

        private void ConfigureLighting()
        {
            GraphicsQualityProfile.ApplyQualitySettings();
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.24f, 0.27f, 0.30f);
            RenderSettings.fog = false;
            Light sun = FindFirstObjectByType<Light>();
            if (sun == null)
            {
                GameObject lightObject = new GameObject("Sun");
                sun = lightObject.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.type = LightType.Directional;
            sun.intensity = 1.15f;
            sun.color = new Color(1f, 0.93f, 0.82f);
#if UNITY_ANDROID
            sun.shadows = GraphicsQualityProfile.CurrentTier == GraphicsQualityProfile.QualityTier.High
                ? LightShadows.Soft
                : (GraphicsQualityProfile.CurrentTier == GraphicsQualityProfile.QualityTier.Medium
                    ? LightShadows.Hard : LightShadows.None);
            sun.shadowStrength = GraphicsQualityProfile.CurrentTier == GraphicsQualityProfile.QualityTier.High ? 0.82f : 0.68f;
#else
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.78f;
#endif
            sun.transform.rotation = Quaternion.Euler(48f, -32f, 0f);
        }

        private void BuildWorldBase()
        {
#if UNITY_ANDROID
            DisableLegacyWorldBuilderPath();
#endif
            GameObject legacyGround = GameObject.Find("Ground");
            if (legacyGround != null) legacyGround.SetActive(false);

            if (worldRoot != null) Destroy(worldRoot.gameObject);
            worldRoot = new GameObject("BattleRoyaleCity").transform;
            EnvironmentLightingProfile.Apply(transform, stageTwoRequested);

            // Mid-light neutral asphalt: the previous near-black tint made streets
            // too dark on Android and reduced contrast against buildings and sidewalks.
            roadMaterial = stageTwoRequested
                ? MakeStageTwoLitMaterial("Road", new Color(0.52f, 0.54f, 0.57f))
                : MakeMaterial("Road", new Color(0.45f, 0.47f, 0.49f));

#if UNITY_ANDROID
            // Android uses a lightweight real 3D terrain mesh rather than the old flat
            // green isolation floor. It keeps geometry/collider cost bounded while giving
            // the camera genuine height, slope and depth information.
            // The old CreateFlatMesh battlefield floor is intentionally not used here;
            // this path now owns the actual 3D terrain geometry.
            Material groundMaterial = stageTwoRequested
                ? MakeStageTwoLitMaterial("AndroidGround3D", new Color(0.88f, 0.80f, 0.66f))
                : GetStageOneGroundMaterial();
            buildingMaterial = stageTwoRequested
                ? MakeStageTwoLitMaterial("AndroidBuilding", new Color(0.54f, 0.40f, 0.28f))
                : MakeMaterial("AndroidBuilding", new Color(0.54f, 0.40f, 0.28f));
            roofMaterial = stageTwoRequested
                ? MakeStageTwoLitMaterial("AndroidRoof", new Color(0.47f, 0.17f, 0.10f))
                : GetStageOneRoofMaterial();
            accentMaterial = stageTwoRequested
                ? MakeStageTwoLitMaterial("AndroidAccent", new Color(0.86f, 0.66f, 0.22f))
                : MakeMaterial("AndroidAccent", new Color(0.86f, 0.66f, 0.22f));
            androidWindowMaterial = stageTwoRequested
                ? MakeStageTwoLitMaterial("AndroidWindow", new Color(0.08f, 0.24f, 0.32f))
                : MakeMaterial("AndroidWindow", new Color(0.08f, 0.24f, 0.32f));
            androidShadowMaterial = stageTwoRequested
                ? MakeStageTwoLitMaterial("AndroidFacadeShadow", new Color(0.24f, 0.19f, 0.16f))
                : MakeMaterial("AndroidFacadeShadow", new Color(0.24f, 0.19f, 0.16f));
            androidSidewalkMaterial = stageTwoRequested
                ? MakeStageTwoLitMaterial("AndroidSidewalk", new Color(0.58f, 0.54f, 0.47f))
                : GetStageOneSidewalkMaterial();
            if (!stageTwoRequested)
            {
                // Keep the authored Stage 1 ground base color for compatibility,
                // but grade its displayed tint so the grass is not fluorescent.
                // A softer olive-green grade replaces the previous highly saturated emerald
                // tint. The Grass001 microtexture remains visible instead of reading as
                // a single neon-green flat colour from the elevated camera.
                ApplyRuntimeMaterialTint(groundMaterial, new Color(0.23f, 0.32f, 0.17f));
                if (roadMaterial != null && roadMaterial.HasProperty("_MainTex"))
                {
                    roadMaterial.mainTexture = GetStageOneAsphaltTexture();
                    roadMaterial.mainTextureScale = Vector2.one;
                    if (roadMaterial.HasProperty("_Metallic")) roadMaterial.SetFloat("_Metallic", 0f);
                    if (roadMaterial.HasProperty("_Glossiness")) roadMaterial.SetFloat("_Glossiness", 0.16f);
                }
            }
            BuildAndroidTerrain3D(groundMaterial);
            // A continuous backing slab extends beyond the terrain bounds. Its top
            // stays below the lowest terrain vertices, preventing black pinholes
            // without z-fighting against the visible terrain surface.
            CreateAndroidBox(
                "AndroidContinuousGroundFoundation",
                new Vector3(0f, -0.26f, 0f),
                new Vector3(worldSize + 8f, 0.35f, worldSize + 8f),
                groundMaterial,
                false);
            if (stageTwoRequested)
                BuildAndroidVillagePaths();
            else
                BuildAndroidRoadGrid();
            BuildAndroidCityPresentation();
            // Stage 2's dense village assembly is intentionally deferred to the
            // coroutine below. Building all 27 courtyards, props and vehicles in one
            // Android frame caused long freezes on mid-range phones.
            if (!stageTwoRequested)
            {
                StageOneImportedWorldAssets.Build(worldRoot, this);
                StartupCheckpoint.Set("StageOneImportedWorldAssetsRequested");
            }
            if (!stageTwoRequested)
            {
                // Stage 1 gets a batched Persian skyline and ceremonial gates.
                // This layer is presentation-only: it adds no colliders and does not
                // change the rescue route, pickups, combat, or existing building layout.
                StageOneWorldArt.Build(worldRoot);
                StartupCheckpoint.Set("StageOneWorldArtReady");
            }
            SpawnRandomHouseLoot();
            RemoveAnyExtractionBeacon();
            return;
#else
            buildingMaterial = MakeMaterial("Building", new Color(0.88f, 0.76f, 0.30f));
            roofMaterial = MakeMaterial("Roof", new Color(0.24f, 0.28f, 0.34f));
            accentMaterial = MakeMaterial("Accent", new Color(1.00f, 0.46f, 0.12f));

            GameObject terrainObject = new GameObject("Terrain3D");
            terrainObject.transform.SetParent(worldRoot, true);
            Terrain3DBuilder terrain = terrainObject.AddComponent<Terrain3DBuilder>();
            terrain.Build();

            const float roadWidth = 8f;
            for (float x = -worldSize * 0.5f + roadWidth * 0.5f; x <= worldSize * 0.5f; x += 24f)
                CreateBox("RoadX", new Vector3(x, -0.05f, 0f), new Vector3(roadWidth, 0.18f, worldSize), roadMaterial, false);
            for (float z = -worldSize * 0.5f + roadWidth * 0.5f; z <= worldSize * 0.5f; z += 24f)
                CreateBox("RoadZ", new Vector3(0f, -0.04f, z), new Vector3(worldSize, 0.18f, roadWidth), roadMaterial, false);
#endif
        }

#if UNITY_ANDROID
        private void DisableLegacyWorldBuilderPath()
        {
            // The retired WorldBuilder path used gray-olive ground and nearly black roads.
            // Disable its generator and clean up its objects if it ran before this bootstrap.
            WorldBuilder[] legacyBuilders = FindObjectsByType<WorldBuilder>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < legacyBuilders.Length; i++)
            {
                if (legacyBuilders[i] != null)
                    legacyBuilders[i].enabled = false;
            }

            GameObject[] existingObjects = FindObjectsByType<GameObject>(FindObjectsSortMode.None);
            int removed = 0;
            for (int i = 0; i < existingObjects.Length; i++)
            {
                GameObject candidate = existingObjects[i];
                if (candidate == null)
                    continue;

                string objectName = candidate.name;
                bool legacySurface =
                    objectName == "World_Ground" ||
                    objectName.StartsWith("MainRoad_") ||
                    objectName.StartsWith("Alley_");

                if (legacySurface)
                {
                    candidate.SetActive(false);
                    removed++;
                }
            }

            Debug.Log("PERSIA_WORLD_CLEANUP: legacy builders=" + legacyBuilders.Length +
                      ", removed legacy ground/road objects=" + removed);
        }
#endif

        private void BuildAndroidTerrain3D(Material material)
        {
            const int grid = 65;
            float half = worldSize * 0.5f;
            float step = worldSize / (grid - 1);

            GameObject obj = new GameObject("AndroidTerrain3D");
            obj.transform.SetParent(worldRoot, true);

            Mesh mesh = new Mesh { name = "AndroidTerrain3DMesh" };
            Vector3[] vertices = new Vector3[grid * grid];
            Vector2[] uv = new Vector2[vertices.Length];
            int[] triangles = new int[(grid - 1) * (grid - 1) * 6];

            for (int z = 0; z < grid; z++)
            {
                float worldZ = -half + z * step;
                for (int x = 0; x < grid; x++)
                {
                    float worldX = -half + x * step;
                    float y = CalculateAndroidTerrainHeight(worldX, worldZ);
                    vertices[z * grid + x] = new Vector3(worldX, y, worldZ);
                    float uvX = (float)x / (grid - 1);
                    float uvZ = (float)z / (grid - 1);
                    uv[z * grid + x] = new Vector2(uvX * (stageTwoRequested ? 26f : 1f),
                        uvZ * (stageTwoRequested ? 26f : 1f));
                }
            }

            int t = 0;
            for (int z = 0; z < grid - 1; z++)
            {
                for (int x = 0; x < grid - 1; x++)
                {
                    int i = z * grid + x;
                    triangles[t++] = i;
                    triangles[t++] = i + grid;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + grid;
                    triangles[t++] = i + grid + 1;
                }
            }

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            MeshFilter filter = obj.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (stageTwoRequested)
            {
                Texture2D dirtTexture = CreateStageTwoDirtTexture();
                if (renderer.sharedMaterial != null)
                {
                    if (renderer.sharedMaterial.HasProperty("_MainTex"))
                        renderer.sharedMaterial.mainTexture = dirtTexture;
                    if (renderer.sharedMaterial.HasProperty("_BaseMap"))
                        renderer.sharedMaterial.SetTexture("_BaseMap", dirtTexture);
                }
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }

            MeshCollider collider = obj.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
        }

        private Texture2D CreateStageTwoDirtTexture()
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
            texture.name = "PW_StageTwo_DetailedEarth";
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
            texture.anisoLevel = 4;
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float broad = Mathf.Sin(x * 0.13f + Mathf.Sin(y * 0.07f) * 2f) * 2.8f +
                        Mathf.Cos(y * 0.11f + Mathf.Sin(x * 0.05f)) * 2.2f;
                    float fine = ((x * 37 + y * 19 + (x * y) % 23) % 17) - 8f;
                    bool pebble = ((x * 13 + y * 29) % 97) < 4;
                    float value = broad + fine;
                    Color color = pebble
                        ? new Color(0.52f, 0.43f, 0.31f, 1f)
                        : new Color(
                            Mathf.Clamp01((198f + value) / 255f),
                            Mathf.Clamp01((172f + value * 0.82f) / 255f),
                            Mathf.Clamp01((132f + value * 0.62f) / 255f), 1f);
                    pixels[y * size + x] = color;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        public float GetStageOneVisualGroundHeight(float worldX, float worldZ)
        {
            return CalculateAndroidTerrainHeight(worldX, worldZ);
        }

        private float CalculateAndroidTerrainHeight(float worldX, float worldZ)
        {
            // Stage 1 is a dense urban battlefield. Its old coarse radial height field
            // caused the city floor to look warped and made long roads appear kinked.
            // Keep the city slab planar while retaining Stage 2's existing village relief.
            if (!stageTwoRequested)
                return 0f;

            float half = worldSize * 0.5f;
            float radial = Vector2.Distance(new Vector2(worldX, worldZ), Vector2.zero) / half;
            float edge = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((radial - 0.52f) / 0.48f));
            float undulation =
                Mathf.Sin(worldX * 0.075f) * 0.045f +
                Mathf.Cos(worldZ * 0.065f) * 0.04f +
                Mathf.Sin((worldX + worldZ) * 0.035f) * 0.025f;
            return edge * 0.18f + undulation * 0.35f;
        }

        private void AddAndroidTerrainFollowingQuad(
            List<Vector3> vertices,
            List<int> triangles,
            Vector3 center,
            Vector2 size,
            float heightOffset)
        {
            // Long roads and sidewalks use short terrain-sampled segments rather
            // than one large quad. This prevents the road mesh from floating above
            // or sinking below the radial terrain profile between its endpoints.
            const float maxSegmentLength = 8f;
            int xSegments = Mathf.Max(1, Mathf.CeilToInt(size.x / maxSegmentLength));
            int zSegments = Mathf.Max(1, Mathf.CeilToInt(size.y / maxSegmentLength));
            int start = vertices.Count;
            float halfX = size.x * 0.5f;
            float halfZ = size.y * 0.5f;

            for (int z = 0; z <= zSegments; z++)
            {
                float worldZ = center.z - halfZ + size.y * z / zSegments;
                for (int x = 0; x <= xSegments; x++)
                {
                    float worldX = center.x - halfX + size.x * x / xSegments;
                    vertices.Add(new Vector3(
                        worldX,
                        CalculateAndroidTerrainHeight(worldX, worldZ) + heightOffset,
                        worldZ));
                }
            }

            for (int z = 0; z < zSegments; z++)
            {
                for (int x = 0; x < xSegments; x++)
                {
                    int a = start + z * (xSegments + 1) + x;
                    int b = a + 1;
                    int d = a + xSegments + 1;
                    int c = d + 1;
                    // Same upward-facing winding as AddAndroidQuad.
                    triangles.Add(a);
                    triangles.Add(c);
                    triangles.Add(b);
                    triangles.Add(a);
                    triangles.Add(d);
                    triangles.Add(c);
                }
            }
        }

        private void BuildAndroidRoadGrid()
        {
            const float roadWidth = 10f;
            const float sidewalkWidth = 1.0f;
            float half = worldSize * 0.5f;

            List<float> roadCenters = new List<float>();
            for (float center = -half + roadWidth * 0.5f; center <= half; center += 24f)
                roadCenters.Add(center);

            // Preserve the actual center lines and width of the same roads being
            // tessellated below. The Stage 1 map consumes this geometry directly.
            androidStageOneMapRoadStarts.Clear();
            androidStageOneMapRoadEnds.Clear();
            androidStageOneMapRoadWidths.Clear();
            for (int i = 0; i < roadCenters.Count; i++)
            {
                float center = roadCenters[i];
                androidStageOneMapRoadStarts.Add(new Vector3(center, 0f, -half));
                androidStageOneMapRoadEnds.Add(new Vector3(center, 0f, half));
                androidStageOneMapRoadWidths.Add(roadWidth);
                androidStageOneMapRoadStarts.Add(new Vector3(-half, 0f, center));
                androidStageOneMapRoadEnds.Add(new Vector3(half, 0f, center));
                androidStageOneMapRoadWidths.Add(roadWidth);
            }

            List<Vector3> roadVertices = new List<Vector3>();
            List<int> roadTriangles = new List<int>();
            List<Vector3> sidewalkVertices = new List<Vector3>();
            List<int> sidewalkTriangles = new List<int>();

            // Build north/south road runs without drawing through crossing roads.
            // Every junction is represented once below, preventing coplanar asphalt
            // overlap and the old fragmented/z-fighting road surface.
            for (int xRoad = 0; xRoad < roadCenters.Count; xRoad++)
            {
                float x = roadCenters[xRoad];
                float cursor = -half;
                for (int zRoad = 0; zRoad < roadCenters.Count; zRoad++)
                {
                    float crossing = roadCenters[zRoad];
                    float end = crossing - roadWidth * 0.5f;
                    if (end > cursor + 0.01f)
                    {
                        float length = end - cursor;
                        AddAndroidTerrainFollowingQuad(roadVertices, roadTriangles,
                            new Vector3(x, 0f, cursor + length * 0.5f),
                            new Vector2(roadWidth, length), 0.035f);
                    }
                    cursor = crossing + roadWidth * 0.5f;
                }
                if (half > cursor + 0.01f)
                {
                    float length = half - cursor;
                    AddAndroidTerrainFollowingQuad(roadVertices, roadTriangles,
                        new Vector3(x, 0f, cursor + length * 0.5f),
                        new Vector2(roadWidth, length), 0.035f);
                }
            }

            // East/west runs stop at the north/south road edges.
            for (int zRoad = 0; zRoad < roadCenters.Count; zRoad++)
            {
                float z = roadCenters[zRoad];
                float cursor = -half;
                for (int xRoad = 0; xRoad < roadCenters.Count; xRoad++)
                {
                    float crossing = roadCenters[xRoad];
                    float end = crossing - roadWidth * 0.5f;
                    if (end > cursor + 0.01f)
                    {
                        float length = end - cursor;
                        AddAndroidTerrainFollowingQuad(roadVertices, roadTriangles,
                            new Vector3(cursor + length * 0.5f, 0f, z),
                            new Vector2(length, roadWidth), 0.035f);
                    }
                    cursor = crossing + roadWidth * 0.5f;
                }
                if (half > cursor + 0.01f)
                {
                    float length = half - cursor;
                    AddAndroidTerrainFollowingQuad(roadVertices, roadTriangles,
                        new Vector3(cursor + length * 0.5f, 0f, z),
                        new Vector2(length, roadWidth), 0.035f);
                }
            }

            // One asphalt square fills each intersection.
            for (int xRoad = 0; xRoad < roadCenters.Count; xRoad++)
            {
                for (int zRoad = 0; zRoad < roadCenters.Count; zRoad++)
                {
                    AddAndroidTerrainFollowingQuad(roadVertices, roadTriangles,
                        new Vector3(roadCenters[xRoad], 0f, roadCenters[zRoad]),
                        new Vector2(roadWidth, roadWidth), 0.035f);
                }
            }

            // Sidewalk runs use the same crossing gaps. Their ends meet the crossing
            // road edge without placing two pavement surfaces over one another.
            for (int xRoad = 0; xRoad < roadCenters.Count; xRoad++)
            {
                float x = roadCenters[xRoad];
                for (int side = -1; side <= 1; side += 2)
                {
                    float sidewalkX = x + side * (roadWidth * 0.5f + sidewalkWidth * 0.5f);
                    float cursor = -half;
                    for (int zRoad = 0; zRoad < roadCenters.Count; zRoad++)
                    {
                        float crossing = roadCenters[zRoad];
                        float end = crossing - roadWidth * 0.5f;
                        if (end > cursor + 0.01f)
                        {
                            float length = end - cursor;
                            AddAndroidTerrainFollowingQuad(sidewalkVertices, sidewalkTriangles,
                                new Vector3(sidewalkX, 0f, cursor + length * 0.5f),
                                new Vector2(sidewalkWidth, length), 0.045f);
                        }
                        cursor = crossing + roadWidth * 0.5f;
                    }
                    if (half > cursor + 0.01f)
                    {
                        float length = half - cursor;
                        AddAndroidTerrainFollowingQuad(sidewalkVertices, sidewalkTriangles,
                            new Vector3(sidewalkX, 0f, cursor + length * 0.5f),
                            new Vector2(sidewalkWidth, length), 0.045f);
                    }
                }
            }

            for (int zRoad = 0; zRoad < roadCenters.Count; zRoad++)
            {
                float z = roadCenters[zRoad];
                for (int side = -1; side <= 1; side += 2)
                {
                    float sidewalkZ = z + side * (roadWidth * 0.5f + sidewalkWidth * 0.5f);
                    float cursor = -half;
                    for (int xRoad = 0; xRoad < roadCenters.Count; xRoad++)
                    {
                        float crossing = roadCenters[xRoad];
                        float end = crossing - roadWidth * 0.5f;
                        if (end > cursor + 0.01f)
                        {
                            float length = end - cursor;
                            AddAndroidTerrainFollowingQuad(sidewalkVertices, sidewalkTriangles,
                                new Vector3(cursor + length * 0.5f, 0f, sidewalkZ),
                                new Vector2(length, sidewalkWidth), 0.045f);
                        }
                        cursor = crossing + roadWidth * 0.5f;
                    }
                    if (half > cursor + 0.01f)
                    {
                        float length = half - cursor;
                        AddAndroidTerrainFollowingQuad(sidewalkVertices, sidewalkTriangles,
                            new Vector3(cursor + length * 0.5f, 0f, sidewalkZ),
                            new Vector2(length, sidewalkWidth), 0.045f);
                    }
                }
            }

            CreateAndroidQuadBatch("AndroidRoadGrid", roadVertices, roadTriangles, roadMaterial);
            CreateAndroidQuadBatch("AndroidSidewalkGrid", sidewalkVertices, sidewalkTriangles, androidSidewalkMaterial);
            BuildAndroidIntersectionsAndLaneMarks(roadWidth);
            BuildAndroidCrosswalks(roadWidth);
        }



        private bool extractionBeaconShown;

        private void RemoveAnyExtractionBeacon()
        {
            string[] names = { "BlueSkyGuideBeamOuter", "BlueSkyGuideBeamCore", "BlueSkyGuideGroundRing", "BlueSkyGuideGroundLight" };
            GameObject[] existing = FindObjectsByType<GameObject>(FindObjectsSortMode.None);
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] == null) continue;
                for (int n = 0; n < names.Length; n++)
                    if (existing[i].name == names[n]) Destroy(existing[i]);
            }
            extractionBeaconShown = false;
        }

        public void ShowRandomExtractionBeacon()
        {
            if (extractionBeaconShown || worldRoot == null) return;
            RemoveAnyExtractionBeacon();
            extractionBeaconShown = true;

            // Stage 1: when the final opponent is eliminated, light the house holding
            // Anahita. Re-select a residential house at that moment if needed so it is
            // at least 50 metres from the player. Stage 2 keeps its previous road beacon.
            float[] roads = { -67f, -43f, -19f, 5f, 29f, 53f, 77f };
            float beaconX = roads[Random.Range(0, roads.Length)];
            float beaconZ = roads[Random.Range(0, roads.Length)];
            if (!stageTwoRequested && !VillageGirlRescued && captiveVillageGirlRoot != null)
            {
                PlayerController currentPlayer = FindFirstObjectByType<PlayerController>();
                if (currentPlayer != null)
                    MoveCaptiveGirlAtLeast50mFrom(currentPlayer.transform.position);
                beaconX = captiveVillageGirlBeaconPosition.x;
                beaconZ = captiveVillageGirlBeaconPosition.z;
            }
            Vector3 ground = new Vector3(beaconX, CalculateAndroidTerrainHeight(beaconX, beaconZ) + 0.08f, beaconZ);

            CreateAndroidSkyGuideCylinder("BlueSkyGuideBeamOuter", ground + Vector3.up * 19f,
                new Vector3(3.4f, 19f, 3.4f), new Color(0.04f, 0.25f, 1f, 0.20f), true);
            CreateAndroidSkyGuideCylinder("BlueSkyGuideBeamCore", ground + Vector3.up * 19f,
                new Vector3(1.15f, 19f, 1.15f), new Color(0.20f, 0.66f, 1f, 0.48f), true);
            CreateAndroidSkyGuideCylinder("BlueSkyGuideGroundRing", ground + Vector3.up * 0.06f,
                new Vector3(4.6f, 0.06f, 4.6f), new Color(0.12f, 0.60f, 1f, 0.96f), false);

            GameObject lightObject = new GameObject("BlueSkyGuideGroundLight");
            lightObject.transform.SetParent(worldRoot, false);
            lightObject.transform.position = ground + Vector3.up * 0.45f;
            Light blueLight = lightObject.AddComponent<Light>();
            blueLight.type = LightType.Point;
            blueLight.color = new Color(0.12f, 0.42f, 1f);
            blueLight.intensity = 1.25f;
            blueLight.range = 7f;
            blueLight.shadows = LightShadows.None;
            Debug.Log("PERSIA_GUIDE: Random extraction beacon activated at " + beaconX + "," + beaconZ);
        }

        private void SpawnRandomHouseLoot()
        {
            if (androidBuildingCenters.Count == 0) return;

            // Stage one intentionally preserves the exact original loot behavior:
            // 8 of each item type, placed INSIDE generated houses. No stage-two
            // cleanup, counts, or courtyard placement rules are allowed on this path.
            if (!stageTwoRequested)
            {
                const int stageOneCountPerType = 8;
                for (int i = 0; i < stageOneCountPerType * 4; i++)
                {
                    int houseIndex = Random.Range(0, androidBuildingCenters.Count);
                    Vector3 center = androidBuildingCenters[houseIndex];
                    Vector2 half = androidBuildingHalfExtents[houseIndex];
                    float x = center.x + Random.Range(-half.x * 0.42f, half.x * 0.42f);
                    float z = center.z + Random.Range(-half.y * 0.42f, half.y * 0.42f);
                    float y = CalculateAndroidTerrainHeight(x, z) + 0.38f;
                    PickupItem.PickupType type = i < stageOneCountPerType ? PickupItem.PickupType.Weapon
                        : (i < stageOneCountPerType * 2 ? PickupItem.PickupType.Shield
                        : (i < stageOneCountPerType * 3 ? PickupItem.PickupType.Grenade : PickupItem.PickupType.QuickDash));
                    Color color = type == PickupItem.PickupType.Weapon ? new Color(0.95f, 0.72f, 0.18f)
                        : (type == PickupItem.PickupType.Shield ? new Color(0.12f, 0.55f, 1f)
                        : (type == PickupItem.PickupType.Grenade ? new Color(0.95f, 0.28f, 0.12f) : new Color(0.94f, 0.08f, 0.92f)));
                    GameObject item = GameObject.CreatePrimitive(type == PickupItem.PickupType.Weapon ? PrimitiveType.Cube : (type == PickupItem.PickupType.QuickDash ? PrimitiveType.Quad : PrimitiveType.Sphere));
                    item.name = "HouseLoot_" + type + "_" + i;
                    item.transform.SetParent(worldRoot, true);
                    item.transform.position = new Vector3(x, y, z);
                    item.transform.localScale = type == PickupItem.PickupType.Weapon ? new Vector3(0.72f, 0.18f, 0.24f) : (type == PickupItem.PickupType.QuickDash ? new Vector3(0.72f, 0.72f, 1f) : Vector3.one * 0.48f);
                    if (type == PickupItem.PickupType.QuickDash) { MeshFilter mf = item.GetComponent<MeshFilter>(); if (mf != null) { Mesh triangle = new Mesh { name = "QuickDashTriangle" }; triangle.vertices = new[] { new Vector3(0f, 0.58f, 0f), new Vector3(-0.5f, -0.34f, 0f), new Vector3(0.5f, -0.34f, 0f) }; triangle.triangles = new[] { 0, 1, 2 }; triangle.RecalculateNormals(); mf.sharedMesh = triangle; } item.transform.rotation = Quaternion.Euler(90f, 0f, 0f); }
                    Renderer renderer = item.GetComponent<Renderer>();
                    if (renderer != null) renderer.sharedMaterial = MakeMaterial("HouseLootMaterial_" + type + "_" + i, color);
                    Collider collider = item.GetComponent<Collider>();
                    if (collider != null) collider.isTrigger = true;
                    Rigidbody body = item.AddComponent<Rigidbody>();
                    body.isKinematic = true;
                    body.useGravity = false;
                    PickupItem pickup = item.AddComponent<PickupItem>();
                    if (type == PickupItem.PickupType.Weapon)
                        pickup.ConfigureWeapon((WeaponController.WeaponKind)Random.Range(0, 3), 30);
                    else
                        pickup.Configure(type, type == PickupItem.PickupType.Shield ? 35 : 2);
                }
                Debug.Log("PERSIA_LOOT: spawned 8 weapons, 8 shields, 8 grenades and 8 magenta triangular quick-dash pickups inside houses");
                return;
            }

            // Stage two starts with a clean loot field so no first-stage drops remain.
            PickupItem[] oldPickups = FindObjectsByType<PickupItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < oldPickups.Length; i++)
                if (oldPickups[i] != null)
                    Destroy(oldPickups[i].gameObject);

            // Six of each useful pickup type is intentionally sparse. Place them around
            // house footprints/courtyard lanes, never carpet the ground with loot.
            const int countPerType = 6;
            const int supplyTypeCount = 6;
            for (int i = 0; i < countPerType * supplyTypeCount; i++)
            {
                int typeIndex = i / countPerType;
                int houseIndex = Random.Range(0, androidBuildingCenters.Count);
                Vector3 center = androidBuildingCenters[houseIndex];
                Vector2 half = androidBuildingHalfExtents[houseIndex];
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Mathf.Max(half.x, half.y) + Random.Range(1.8f, 5.0f);
                float x = Mathf.Clamp(center.x + Mathf.Cos(angle) * radius, -91f, 91f);
                float z = Mathf.Clamp(center.z + Mathf.Sin(angle) * radius, -91f, 91f);
                Vector3 position = new Vector3(x, CalculateAndroidTerrainHeight(x, z) + 0.16f, z);
                PickupItem.PickupType type = typeIndex == 0 ? PickupItem.PickupType.Weapon
                    : typeIndex == 1 ? PickupItem.PickupType.Shield
                    : typeIndex == 2 ? PickupItem.PickupType.Grenade
                    : typeIndex == 3 ? PickupItem.PickupType.QuickDash
                    : typeIndex == 4 ? PickupItem.PickupType.Ammo
                    : PickupItem.PickupType.Medkit;

                GameObject item = new GameObject("StageTwoLoot_" + type + "_" + i);
                item.transform.SetParent(worldRoot, true);
                item.transform.position = position;
                item.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                if (type == PickupItem.PickupType.Weapon)
                {
                    WeaponController.WeaponKind kind = (WeaponController.WeaponKind)Random.Range(0, 3);
                    CreateVillageWeaponPickupModel(item.transform, kind);
                    Rigidbody weaponBody = item.AddComponent<Rigidbody>();
                    weaponBody.isKinematic = true;
                    weaponBody.useGravity = false;
                    PickupItem weaponPickup = item.AddComponent<PickupItem>();
                    weaponPickup.ConfigureWeapon(kind, 30);
                    continue;
                }

                switch (type)
                {
                    case PickupItem.PickupType.Grenade:
                        CreateVillagePickupPart(item.transform, "GrenadeBody", PrimitiveType.Capsule,
                            new Vector3(0f, 0.16f, 0f), new Vector3(0.24f, 0.31f, 0.24f), new Color(0.22f, 0.30f, 0.18f), Vector3.zero);
                        CreateVillagePickupPart(item.transform, "GrenadeCap", PrimitiveType.Cylinder,
                            new Vector3(0f, 0.34f, 0f), new Vector3(0.13f, 0.055f, 0.13f), new Color(0.48f, 0.50f, 0.44f), Vector3.zero);
                        CreateVillagePickupPart(item.transform, "GrenadePin", PrimitiveType.Cube,
                            new Vector3(0.10f, 0.37f, 0f), new Vector3(0.13f, 0.035f, 0.07f), new Color(0.58f, 0.60f, 0.54f), new Vector3(0f, 0f, 25f));
                        break;
                    case PickupItem.PickupType.Shield:
                        CreateVillagePickupPart(item.transform, "ShieldDisc", PrimitiveType.Cylinder,
                            new Vector3(0f, 0.075f, 0f), new Vector3(0.46f, 0.075f, 0.46f), new Color(0.12f, 0.48f, 0.87f), Vector3.zero);
                        CreateVillagePickupPart(item.transform, "ShieldCenter", PrimitiveType.Cylinder,
                            new Vector3(0f, 0.12f, 0f), new Vector3(0.17f, 0.025f, 0.17f), new Color(0.76f, 0.68f, 0.28f), Vector3.zero);
                        break;
                    case PickupItem.PickupType.Ammo:
                        CreateVillagePickupPart(item.transform, "AmmoCrate", PrimitiveType.Cube,
                            new Vector3(0f, 0.12f, 0f), new Vector3(0.38f, 0.24f, 0.32f), new Color(0.38f, 0.34f, 0.18f), Vector3.zero);
                        CreateVillagePickupPart(item.transform, "AmmoCrateBand", PrimitiveType.Cube,
                            new Vector3(0f, 0.13f, 0f), new Vector3(0.40f, 0.06f, 0.34f), new Color(0.87f, 0.70f, 0.22f), Vector3.zero);
                        break;
                    case PickupItem.PickupType.Medkit:
                        CreateVillagePickupPart(item.transform, "MedkitBox", PrimitiveType.Cube,
                            new Vector3(0f, 0.13f, 0f), new Vector3(0.34f, 0.25f, 0.32f), new Color(0.88f, 0.86f, 0.78f), Vector3.zero);
                        CreateVillagePickupPart(item.transform, "MedkitCrossVertical", PrimitiveType.Cube,
                            new Vector3(0f, 0.265f, 0f), new Vector3(0.075f, 0.025f, 0.24f), new Color(0.80f, 0.10f, 0.09f), Vector3.zero);
                        CreateVillagePickupPart(item.transform, "MedkitCrossHorizontal", PrimitiveType.Cube,
                            new Vector3(0f, 0.267f, 0f), new Vector3(0.22f, 0.026f, 0.075f), new Color(0.80f, 0.10f, 0.09f), Vector3.zero);
                        break;
                    case PickupItem.PickupType.QuickDash:
                        CreateVillagePickupPart(item.transform, "DashCrystal", PrimitiveType.Cube,
                            new Vector3(0f, 0.22f, 0f), new Vector3(0.22f, 0.30f, 0.22f), new Color(0.18f, 0.69f, 0.76f), new Vector3(0f, 0f, 45f));
                        CreateVillagePickupPart(item.transform, "DashCrystalCore", PrimitiveType.Cube,
                            new Vector3(0f, 0.22f, 0f), new Vector3(0.09f, 0.20f, 0.09f), new Color(0.86f, 0.91f, 0.94f), new Vector3(0f, 0f, 45f));
                        break;
                }

                Rigidbody body = item.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                PickupItem pickup = item.AddComponent<PickupItem>();
                int amount = type == PickupItem.PickupType.Shield ? 35
                    : type == PickupItem.PickupType.Medkit ? 30
                    : type == PickupItem.PickupType.Ammo ? 45 : 2;
                pickup.Configure(type, amount);
            }

            SpawnVillageAxePickups(6);
            Debug.Log("PERSIA_LOOT: stage two has six pickups per supply category and six axes; stage-one loot rules preserved");
        }

        private void CreateVillageWeaponPickupModel(Transform parent, WeaponController.WeaponKind kind)
        {
            bool pistol = kind == WeaponController.WeaponKind.LightPistol;
            bool heavy = kind == WeaponController.WeaponKind.HeavyMachineGun;
            Color steel = new Color(0.14f, 0.16f, 0.17f);
            Color metal = new Color(0.32f, 0.35f, 0.36f);
            Color stock = new Color(0.28f, 0.17f, 0.09f);
            float bodyLength = pistol ? 0.34f : (heavy ? 0.78f : 0.62f);
            CreateVillagePickupPart(parent, "WeaponReceiver", PrimitiveType.Cube,
                new Vector3(0f, 0.10f, 0f), new Vector3(0.17f, 0.13f, bodyLength), steel, Vector3.zero, true);
            CreateVillagePickupPart(parent, "WeaponBarrel", PrimitiveType.Cube,
                new Vector3(0f, 0.12f, bodyLength * 0.5f + 0.17f), new Vector3(0.055f, 0.055f, pistol ? 0.20f : (heavy ? 0.38f : 0.30f)), metal, Vector3.zero, true);
            CreateVillagePickupPart(parent, "WeaponStock", PrimitiveType.Cube,
                new Vector3(0f, 0.10f, -bodyLength * 0.5f - 0.12f), new Vector3(pistol ? 0.09f : 0.14f, 0.10f, pistol ? 0.10f : 0.28f), stock, Vector3.zero, true);
            CreateVillagePickupPart(parent, "WeaponMagazine", PrimitiveType.Cube,
                new Vector3(0f, -0.035f, -0.02f), new Vector3(0.10f, 0.19f, 0.15f), metal, Vector3.zero, true);
            CreateVillagePickupPart(parent, "WeaponGrip", PrimitiveType.Cube,
                new Vector3(0f, -0.06f, -bodyLength * 0.12f), new Vector3(0.08f, 0.15f, 0.09f), stock, new Vector3(15f, 0f, 0f), true);
            if (heavy)
                CreateVillagePickupPart(parent, "WeaponForeGrip", PrimitiveType.Cube,
                    new Vector3(0f, -0.04f, bodyLength * 0.25f), new Vector3(0.09f, 0.15f, 0.10f), stock, Vector3.zero, true);
            CreateVillagePickupPart(parent, "WeaponSight", PrimitiveType.Cube,
                new Vector3(0f, 0.185f, -0.02f), new Vector3(0.07f, 0.045f, 0.10f), metal, Vector3.zero, true);
        }

        private GameObject CreateVillagePickupPart(
            Transform parent,
            string partName,
            PrimitiveType primitive,
            Vector3 localPosition,
            Vector3 localScale,
            Color color,
            Vector3 localEuler,
            bool preScaledForWeapon = false)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.name = partName;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            part.transform.localScale = preScaledForWeapon ? localScale * 0.5f : localScale;
            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = MakeStageTwoLitMaterial("StageTwoPickup_" + partName, color);
            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
            return part;
        }

        private void SpawnVillageAxePickups(int count)
        {
            Material wood = MakeStageTwoLitMaterial("VillageAxePickupWood", new Color(0.30f, 0.17f, 0.08f));
            Material steel = MakeStageTwoLitMaterial("VillageAxePickupSteel", new Color(0.55f, 0.60f, 0.63f));
            for (int i = 0; i < count; i++)
            {
                int houseIndex = Random.Range(0, androidBuildingCenters.Count);
                Vector3 center = androidBuildingCenters[houseIndex];
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(3.5f, 9.5f);
                float x = Mathf.Clamp(center.x + Mathf.Cos(angle) * radius, -91f, 91f);
                float z = Mathf.Clamp(center.z + Mathf.Sin(angle) * radius, -91f, 91f);
                float y = CalculateAndroidTerrainHeight(x, z) + 0.24f;

                GameObject pickupRoot = new GameObject("VillageLoot_Axe_" + i);
                pickupRoot.transform.SetParent(worldRoot, true);
                pickupRoot.transform.position = new Vector3(x, y, z);
                pickupRoot.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
                handle.name = "AxeWoodHandle";
                handle.transform.SetParent(pickupRoot.transform, false);
                handle.transform.localPosition = Vector3.zero;
                handle.transform.localScale = new Vector3(0.10f, 0.10f, 0.80f);
                handle.GetComponent<Renderer>().sharedMaterial = wood;
                Collider handleCollider = handle.GetComponent<Collider>();
                if (handleCollider != null) Destroy(handleCollider);

                GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
                head.name = "AxeSteelHead";
                head.transform.SetParent(pickupRoot.transform, false);
                head.transform.localPosition = new Vector3(0f, 0.13f, 0.28f);
                head.transform.localScale = new Vector3(0.16f, 0.34f, 0.26f);
                head.GetComponent<Renderer>().sharedMaterial = steel;
                Collider headCollider = head.GetComponent<Collider>();
                if (headCollider != null) Destroy(headCollider);

                SphereCollider trigger = pickupRoot.AddComponent<SphereCollider>();
                trigger.isTrigger = true;
                trigger.radius = 0.85f;
                Rigidbody body = pickupRoot.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                PickupItem pickup = pickupRoot.AddComponent<PickupItem>();
                pickup.ConfigureWeapon(WeaponController.WeaponKind.Axe, 0);
            }
        }

        private void CreateAndroidSkyGuideCylinder(
            string objectName,
            Vector3 position,
            Vector3 scale,
            Color color,
            bool transparent)
        {
            GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = objectName;
            cylinder.transform.SetParent(worldRoot, false);
            cylinder.transform.position = position;
            cylinder.transform.localScale = scale;

            Collider collider = cylinder.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);

            Shader shader = transparent
                ? (Resources.Load<Shader>("PersiaWarAndroidFade") ??
                   Shader.Find("PersiaWar/AndroidFade") ??
                   Shader.Find("Unlit/Transparent") ??
                   Shader.Find("Sprites/Default"))
                : (Resources.Load<Shader>("PersiaWarAndroidFlat") ??
                   Shader.Find("PersiaWar/AndroidFlat") ??
                   Shader.Find("Unlit/Color"));
            if (shader == null)
            {
                Debug.LogWarning("PERSIA_GUIDE: no supported shader for " + objectName);
                Destroy(cylinder);
                return;
            }

            Material material = new Material(shader)
            {
                name = objectName + "Material",
                color = color
            };
            if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_FadeAlpha"))
                material.SetFloat("_FadeAlpha", 1f);
            if (transparent)
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            Renderer renderer = cylinder.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = stageTwoRequested
                    ? UnityEngine.Rendering.ShadowCastingMode.On
                    : UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = stageTwoRequested;
            }
        }

        /// <summary>
        /// Builds the main Stage 1 Persian villa as a true walk-in shell. The imported
        /// Kenney placeholder at this block is intentionally replaced: its single
        /// closed mesh and whole-house collider made it impossible to enter.
        /// </summary>
        public void CreateStageOneEnterableHouse(Vector3 position, int variant)
        {
            if (stageTwoRequested || worldRoot == null)
                return;

            position.y = CalculateAndroidTerrainHeight(position.x, position.z);

            const float width = 12.8f;
            const float depth = 11.6f;
            const float wallHeight = 6.8f;
            const float wallThickness = 0.42f;
            const float doorWidth = 3.40f;
            const float doorHeight = 3.10f;
            float frontZ = -depth * 0.5f + wallThickness * 0.5f;
            float backZ = depth * 0.5f - wallThickness * 0.5f;
            float sideWidth = (width - doorWidth) * 0.5f;

            Transform previousBuildingRoot = androidCurrentBuildingRoot;
            androidCurrentBuildingRoot = new GameObject("Building_House_Enterable_PersianVilla").transform;
            androidCurrentBuildingRoot.SetParent(worldRoot, true);

            // Keep the walk-in rescue villa consistent with the surrounding city:
            // light limestone/sandstone walls, turquoise Persian tilework and dark roof.
            // The previous strong orange terracotta made this single house look like
            // an unrelated placeholder dropped into the urban block.
            Material facade = MakeStageOneMobilePbrMaterial("EnterableVilla_LimestoneFacade",
                new Color(0.78f, 0.72f, 0.60f), 0.03f, 0.24f);
            Material upperFacade = MakeStageOneMobilePbrMaterial("EnterableVilla_IvorySandstoneUpper",
                new Color(0.91f, 0.84f, 0.70f), 0.02f, 0.22f);
            Material tile = MakeStageOneMobilePbrMaterial("EnterableVilla_TurquoiseTile",
                new Color(0.08f, 0.48f, 0.49f), 0.18f, 0.46f);
            Material tileLight = MakeStageOneMobilePbrMaterial("EnterableVilla_GlazedTileHighlight",
                new Color(0.23f, 0.70f, 0.66f), 0.12f, 0.52f);
            Material roof = MakeStageOneMobilePbrMaterial("EnterableVilla_RedClayRoof",
                new Color(0.43f, 0.12f, 0.10f), 0.05f, 0.30f);
            Material roofTrim = MakeStageOneMobilePbrMaterial("EnterableVilla_RoofRidge",
                new Color(0.22f, 0.16f, 0.15f), 0.34f, 0.56f);
            Material stone = MakeStageOneMobilePbrMaterial("EnterableVilla_BaseStone",
                new Color(0.31f, 0.30f, 0.27f), 0.08f, 0.26f);
            Material glass = MakeStageOneMobilePbrMaterial("EnterableVilla_TealGlass",
                new Color(0.035f, 0.17f, 0.22f), 0.22f, 0.84f);
            Material wood = MakeStageOneMobilePbrMaterial("EnterableVilla_DarkWalnut",
                new Color(0.20f, 0.095f, 0.045f), 0.04f, 0.24f);
            Material metal = MakeStageOneMobilePbrMaterial("EnterableVilla_BrushedBronze",
                new Color(0.62f, 0.39f, 0.16f), 0.88f, 0.78f);
            Material interior = MakeStageOneMobilePbrMaterial("EnterableVilla_InteriorPlaster",
                new Color(0.69f, 0.58f, 0.43f), 0.01f, 0.18f);
            Material floor = MakeStageOneMobilePbrMaterial("EnterableVilla_InteriorStoneFloor",
                new Color(0.49f, 0.42f, 0.32f), 0.04f, 0.22f);
            Material rug = MakeStageOneMobilePbrMaterial("EnterableVilla_Rug",
                new Color(0.44f, 0.075f, 0.065f), 0.01f, 0.16f);
            Material sofa = MakeStageOneMobilePbrMaterial("EnterableVilla_Sofa",
                new Color(0.045f, 0.24f, 0.22f), 0.02f, 0.2f);
            Material woodFurniture = MakeStageOneMobilePbrMaterial("EnterableVilla_FurnitureWood",
                new Color(0.33f, 0.17f, 0.085f), 0.04f, 0.25f);

            // Foundation and walkable interior floor.
            QueueAndroidBox("EnterableVilla_StoneFoundation",
                position + Vector3.up * 0.03f,
                new Vector3(width + 0.55f, 0.06f, depth + 0.55f), stone);
            QueueAndroidBox("EnterableVilla_InteriorFloor",
                position + Vector3.up * 0.055f,
                new Vector3(width - wallThickness * 2f, 0.05f, depth - wallThickness * 2f), floor);

            // Four exterior walls are built as separate visual sections. The front
            // wall leaves a 2.85m x 3m opening, and the matching colliders leave the
            // exact same opening clear for the mobile player controller.
            QueueAndroidBox("EnterableVilla_LeftWall",
                position + new Vector3(-width * 0.5f + wallThickness * 0.5f, wallHeight * 0.5f, 0f),
                new Vector3(wallThickness, wallHeight, depth), facade);
            QueueAndroidBox("EnterableVilla_RightWall",
                position + new Vector3(width * 0.5f - wallThickness * 0.5f, wallHeight * 0.5f, 0f),
                new Vector3(wallThickness, wallHeight, depth), facade);
            QueueAndroidBox("EnterableVilla_BackWall",
                position + new Vector3(0f, wallHeight * 0.5f, backZ),
                new Vector3(width, wallHeight, wallThickness), upperFacade);
            QueueAndroidBox("EnterableVilla_FrontLeftWall",
                position + new Vector3(-doorWidth * 0.5f - sideWidth * 0.5f, wallHeight * 0.5f, frontZ),
                new Vector3(sideWidth, wallHeight, wallThickness), facade);
            QueueAndroidBox("EnterableVilla_FrontRightWall",
                position + new Vector3(doorWidth * 0.5f + sideWidth * 0.5f, wallHeight * 0.5f, frontZ),
                new Vector3(sideWidth, wallHeight, wallThickness), facade);
            float headerHeight = wallHeight - doorHeight;
            QueueAndroidBox("EnterableVilla_DoorHeader",
                position + new Vector3(0f, doorHeight + headerHeight * 0.5f, frontZ),
                new Vector3(doorWidth, headerHeight, wallThickness), upperFacade);

            CreateAndroidCollider("EnterableVilla_LeftWallCollider",
                position + new Vector3(-width * 0.5f + wallThickness * 0.5f, 0f, 0f),
                new Vector3(wallThickness, wallHeight, depth));
            CreateAndroidCollider("EnterableVilla_RightWallCollider",
                position + new Vector3(width * 0.5f - wallThickness * 0.5f, 0f, 0f),
                new Vector3(wallThickness, wallHeight, depth));
            CreateAndroidCollider("EnterableVilla_BackWallCollider",
                position + new Vector3(0f, 0f, backZ),
                new Vector3(width, wallHeight, wallThickness));
            CreateAndroidCollider("EnterableVilla_FrontLeftCollider",
                position + new Vector3(-doorWidth * 0.5f - sideWidth * 0.5f, 0f, frontZ),
                new Vector3(sideWidth, wallHeight, wallThickness));
            CreateAndroidCollider("EnterableVilla_FrontRightCollider",
                position + new Vector3(doorWidth * 0.5f + sideWidth * 0.5f, 0f, frontZ),
                new Vector3(sideWidth, wallHeight, wallThickness));
            CreateAndroidCollider("EnterableVilla_DoorHeaderCollider",
                position + new Vector3(0f, doorHeight, frontZ),
                new Vector3(doorWidth, headerHeight, wallThickness));

            // A visible open door is hinged to the left jamb; it does not block the
            // entrance. Bronze handle, raised stone step and tiled portal frame it.
            QueueAndroidBox("EnterableVilla_DoorFrame_Left",
                position + new Vector3(-doorWidth * 0.5f - 0.13f, doorHeight * 0.5f, frontZ - 0.12f),
                new Vector3(0.22f, doorHeight + 0.18f, 0.20f), tile);
            QueueAndroidBox("EnterableVilla_DoorFrame_Right",
                position + new Vector3(doorWidth * 0.5f + 0.13f, doorHeight * 0.5f, frontZ - 0.12f),
                new Vector3(0.22f, doorHeight + 0.18f, 0.20f), tile);
            QueueAndroidBox("EnterableVilla_DoorHeaderTrim",
                position + new Vector3(0f, doorHeight + 0.13f, frontZ - 0.12f),
                new Vector3(doorWidth + 0.48f, 0.24f, 0.20f), tileLight);
            QueueAndroidBox("EnterableVilla_Threshold",
                position + new Vector3(0f, 0.055f, frontZ - 0.32f),
                new Vector3(doorWidth + 0.30f, 0.10f, 0.75f), stone);
            QueueAndroidBox("EnterableVilla_EntranceWalkway",
                position + new Vector3(0f, 0.035f, frontZ - 1.05f),
                new Vector3(doorWidth + 0.85f, 0.07f, 1.90f), stone);

            GameObject openDoor = CreateAndroidBox("EnterableVilla_OpenDoorLeaf",
                position + new Vector3(-doorWidth * 0.5f + 0.28f, doorHeight * 0.5f, frontZ + 0.48f),
                new Vector3(doorWidth * 0.66f, doorHeight, 0.13f), wood, false);
            if (openDoor != null)
                openDoor.transform.rotation = Quaternion.Euler(0f, 82f, 0f);
            QueueAndroidBox("EnterableVilla_DoorHandle",
                position + new Vector3(-doorWidth * 0.5f + 0.30f, 1.45f, frontZ + 0.38f),
                new Vector3(0.11f, 0.11f, 0.08f), metal);

            // Front windows with turquoise surrounds and bronze mullions.
            float[] windowX = { -4.25f, 4.25f };
            float[] windowY = { 1.65f, 4.75f };
            for (int row = 0; row < windowY.Length; row++)
            {
                for (int col = 0; col < windowX.Length; col++)
                {
                    Vector3 center = position + new Vector3(windowX[col], windowY[row], -depth * 0.5f - 0.06f);
                    QueueAndroidBox("EnterableVilla_FrontWindowGlass",
                        center, new Vector3(1.75f, 1.15f, 0.10f), glass);
                    QueueAndroidBox("EnterableVilla_FrontWindowLeftFrame",
                        center + Vector3.left * 0.94f, new Vector3(0.12f, 1.36f, 0.17f), tile);
                    QueueAndroidBox("EnterableVilla_FrontWindowRightFrame",
                        center + Vector3.right * 0.94f, new Vector3(0.12f, 1.36f, 0.17f), tile);
                    QueueAndroidBox("EnterableVilla_FrontWindowTopFrame",
                        center + Vector3.up * 0.68f, new Vector3(2.0f, 0.12f, 0.17f), tile);
                    QueueAndroidBox("EnterableVilla_FrontWindowBottomFrame",
                        center + Vector3.down * 0.68f, new Vector3(2.0f, 0.12f, 0.17f), tile);
                    QueueAndroidBox("EnterableVilla_FrontWindowMullion",
                        center, new Vector3(0.065f, 1.14f, 0.19f), metal);
                }
            }

            // Persian glazed-tile bands, pilasters, cornices and parapet details.
            QueueAndroidBox("EnterableVilla_LowerTileBand",
                position + new Vector3(0f, 0.47f, -depth * 0.5f - 0.10f),
                new Vector3(width + 0.1f, 0.20f, 0.18f), tile);
            QueueAndroidBox("EnterableVilla_UpperTileBand",
                position + new Vector3(0f, 3.75f, -depth * 0.5f - 0.10f),
                new Vector3(width + 0.1f, 0.16f, 0.18f), tile);
            for (int side = -1; side <= 1; side += 2)
            {
                QueueAndroidBox("EnterableVilla_TilePilaster_" + side,
                    position + new Vector3(side * (width * 0.5f - 0.45f), wallHeight * 0.5f, -depth * 0.5f - 0.09f),
                    new Vector3(0.24f, wallHeight - 0.22f, 0.18f), tile);
                QueueAndroidBox("EnterableVilla_BalconyRail_" + side,
                    position + new Vector3(side * 2.55f, 4.02f, -depth * 0.5f - 0.48f),
                    new Vector3(0.10f, 0.85f, 0.10f), metal);
            }
            QueueAndroidBox("EnterableVilla_BalconySlab",
                position + new Vector3(0f, 3.72f, -depth * 0.5f - 0.52f),
                new Vector3(5.5f, 0.16f, 0.95f), stone);
            QueueAndroidBox("EnterableVilla_BalconyRailTop",
                position + new Vector3(0f, 4.45f, -depth * 0.5f - 0.48f),
                new Vector3(5.2f, 0.10f, 0.10f), metal);
            for (int x = -2; x <= 2; x++)
                QueueAndroidBox("EnterableVilla_BalconySpindle_" + x,
                    position + new Vector3(x * 1.0f, 4.15f, -depth * 0.5f - 0.48f),
                    new Vector3(0.055f, 0.55f, 0.055f), metal);

            // Visible interior dressing makes the doorway a real destination, not
            // an empty hollow box: rug, couch, table, media console and back counter.
            QueueAndroidBox("EnterableVilla_InteriorBackWallAccent",
                position + new Vector3(0f, 2.7f, backZ - 0.25f),
                new Vector3(5.5f, 4.9f, 0.10f), interior);
            QueueAndroidBox("EnterableVilla_InteriorRug",
                position + new Vector3(-1.35f, 0.10f, 1.0f),
                new Vector3(4.0f, 0.025f, 2.8f), rug);
            QueueAndroidBox("EnterableVilla_SofaBase",
                position + new Vector3(0f, 0.50f, 3.55f),
                new Vector3(3.35f, 0.60f, 0.84f), sofa);
            QueueAndroidBox("EnterableVilla_SofaBack",
                position + new Vector3(0f, 1.10f, 3.90f),
                new Vector3(3.35f, 0.82f, 0.20f), sofa);
            for (int side = -1; side <= 1; side += 2)
                QueueAndroidBox("EnterableVilla_SofaArm_" + side,
                    position + new Vector3(side * 1.58f, 0.84f, 3.54f),
                    new Vector3(0.22f, 0.60f, 0.82f), sofa);
            QueueAndroidBox("EnterableVilla_CoffeeTableTop",
                position + new Vector3(2.50f, 0.50f, 0.55f),
                new Vector3(1.65f, 0.12f, 0.78f), woodFurniture);
            for (int x = -1; x <= 1; x += 2)
                for (int z = -1; z <= 1; z += 2)
                    QueueAndroidBox("EnterableVilla_CoffeeTableLeg",
                        position + new Vector3(2.50f + x * 0.62f, 0.29f, 0.55f + z * 0.28f),
                        new Vector3(0.10f, 0.40f, 0.10f), metal);
            QueueAndroidBox("EnterableVilla_BackCounter",
                position + new Vector3(-3.8f, 0.56f, 3.4f),
                new Vector3(2.0f, 0.95f, 0.72f), woodFurniture);
            QueueAndroidBox("EnterableVilla_CounterTop",
                position + new Vector3(-3.8f, 1.06f, 3.4f),
                new Vector3(2.12f, 0.10f, 0.78f), stone);
            QueueAndroidBox("EnterableVilla_MediaConsole",
                position + new Vector3(3.8f, 0.48f, 3.95f),
                new Vector3(1.8f, 0.72f, 0.58f), woodFurniture);
            QueueAndroidBox("EnterableVilla_InteriorCeilingLamp",
                position + new Vector3(0f, 5.65f, 0.5f),
                new Vector3(0.60f, 0.14f, 0.60f), metal);

            // Gabled roof with warm clay panels and dark ridge cap.
            float roofSpan = width + 0.75f;
            float halfSpan = roofSpan * 0.5f;
            float roofRise = 1.35f;
            float slopedLength = Mathf.Sqrt(halfSpan * halfSpan + roofRise * roofRise);
            float roofAngle = Mathf.Atan2(roofRise, halfSpan) * Mathf.Rad2Deg;
            GameObject roofLeft = CreateAndroidBox("EnterableVilla_PitchedRoof_Left",
                position + new Vector3(-roofSpan * 0.25f, wallHeight + roofRise * 0.5f, 0f),
                new Vector3(slopedLength, 0.24f, depth + 0.75f), roof, false);
            GameObject roofRight = CreateAndroidBox("EnterableVilla_PitchedRoof_Right",
                position + new Vector3(roofSpan * 0.25f, wallHeight + roofRise * 0.5f, 0f),
                new Vector3(slopedLength, 0.24f, depth + 0.75f), roof, false);
            if (roofLeft != null) roofLeft.transform.rotation = Quaternion.Euler(0f, 0f, roofAngle);
            if (roofRight != null) roofRight.transform.rotation = Quaternion.Euler(0f, 0f, -roofAngle);
            QueueAndroidBox("EnterableVilla_RoofRidge",
                position + Vector3.up * (wallHeight + roofRise),
                new Vector3(0.42f, 0.28f, depth + 0.85f), roofTrim);

            // Roof collider is deliberately high above the player; a camera ray hit
            // on it resolves the named house root and fades the roof together with the
            // walls, revealing the furnished interior when the player enters.
            CreateAndroidCollider("EnterableVilla_RoofOcclusionCollider",
                position + Vector3.up * (wallHeight + 0.55f),
                new Vector3(width + 0.7f, 0.25f, depth + 0.7f));

            FlushAndroidBoxBatches();
            androidCurrentBuildingRoot = previousBuildingRoot;
            StartupCheckpoint.Set("StageOneEnterablePersianVillaReady");
            StartupCheckpoint.Set("StageOneVillaGroundLevelEntryReady");
            StartupCheckpoint.Set("StageOneVillaDoorwayClear_3_4m");
            Debug.Log("PERSIA_STAGE1: enterable Persian villa built at " + position +
                " size=" + width + "x" + depth + " door=" + doorWidth + "m");
        }

        private void BuildAndroidCityPresentation()
        {
            if (stageTwoRequested)
            {
                // Stage 2 village content is constructed incrementally by
                // BuildAndroidVillagePresentationRoutine after the base terrain is ready.
                return;
            }

            // Dense, readable 2.5D city layout: buildings hug the streets so the
            // gameplay camera never opens onto a large empty floor.
            androidBoxBatches.Clear();
            androidBuildingCenters.Clear();
            androidBuildingHalfExtents.Clear();
            androidStageOneMapTreePositions.Clear();
            androidStageOneMapGreenCenters.Clear();
            androidStageOneMapGreenSizes.Clear();
            androidStageOneMapGreenColors.Clear();
            androidStageOneMapPlazaCenters.Clear();
            androidStageOneMapPlazaSizes.Clear();
            // Spread buildings across the playable map, including outer blocks.
            // Coordinates sit between the 24m road lanes so streets and intersections stay open.
            Vector3[] buildingPoints =
            {
                new Vector3(-79f, 0f, -79f), new Vector3(-55f, 0f, -79f), new Vector3(41f, 0f, -79f), new Vector3(65f, 0f, -79f),
                new Vector3(-79f, 0f, -55f), new Vector3(-31f, 0f, -55f), new Vector3(17f, 0f, -55f), new Vector3(65f, 0f, -55f),
                new Vector3(-55f, 0f, -31f), new Vector3(-7f, 0f, -31f), new Vector3(41f, 0f, -31f),
                new Vector3(-79f, 0f, -7f), new Vector3(-31f, 0f, -7f), new Vector3(41f, 0f, -7f), new Vector3(65f, 0f, -7f),
                new Vector3(-55f, 0f, 17f), new Vector3(-7f, 0f, 17f), new Vector3(41f, 0f, 17f),
                new Vector3(-79f, 0f, 41f), new Vector3(-31f, 0f, 41f), new Vector3(17f, 0f, 41f), new Vector3(65f, 0f, 41f),
                new Vector3(-55f, 0f, 65f), new Vector3(-7f, 0f, 65f), new Vector3(41f, 0f, 65f), new Vector3(65f, 0f, 65f),
                new Vector3(-79f, 0f, 89f), new Vector3(-31f, 0f, 89f), new Vector3(17f, 0f, 89f), new Vector3(65f, 0f, 89f)
            };

            for (int i = 0; i < buildingPoints.Length; i++)
            {
                StartupCheckpoint.Set("CITY_BUILDING_" + (i + 1) + "_START");

                // The Android match is built here, not by EnvironmentSpawner. Use
                // stable per-building variation so silhouettes do not repeat in a
                // small set of modulo-based sizes between builds.
                float widthRoll = Mathf.Abs(Mathf.Sin((i + 1) * 12.9898f));
                float heightRoll = Mathf.Abs(Mathf.Sin((i + 1) * 78.233f));
                float depthRoll = Mathf.Abs(Mathf.Sin((i + 1) * 39.425f));

                bool isWarehouse = i == 4 || i == 9 || i == 11 || i == 16;
                // Residential blocks have distinct porch-villa, balcony-home and gabled-roof silhouettes.
                bool isVilla = !isWarehouse && (i % 5 == 1 || i % 7 == 4);
                bool isPitchedRoof = !isWarehouse && (i % 3 != 0 || i == 0);

                // Keep the full footprint (including facade trim) within the
                // sidewalk-to-sidewalk block so roads never run under house walls.
                float footprint = Mathf.Lerp(7.2f, 10.2f, widthRoll);
                float depth = Mathf.Lerp(6.8f, 9.8f, depthRoll);
                bool twoStorey = heightRoll > 0.52f;
                float height = twoStorey
                    ? Mathf.Lerp(5.4f, 6.4f, Mathf.InverseLerp(0.52f, 1f, heightRoll))
                    : Mathf.Lerp(3.25f, 3.95f, Mathf.InverseLerp(0f, 0.52f, heightRoll));

                // Inner homes keep smaller footprints so the spawn lanes and alleys
                // remain open. All ordinary houses are only one or two storeys.
                if (i >= 22)
                {
                    footprint = Mathf.Lerp(6.5f, 8.2f, widthRoll);
                    height = twoStorey ? 5.4f : 3.55f;
                    depth = Mathf.Lerp(6.0f, 7.8f, depthRoll);
                }
                else if (i >= 18 && i <= 21)
                {
                    footprint = Mathf.Lerp(7.5f, 9.8f, widthRoll);
                    depth = Mathf.Lerp(6.8f, 9.2f, depthRoll);
                }

                if (isVilla)
                {
                    footprint = Mathf.Lerp(7.8f, 9.4f, widthRoll);
                    depth = Mathf.Lerp(7.0f, 8.5f, depthRoll);
                    height = 3.45f;
                    isPitchedRoof = i % 2 == 0;
                }

                // A few wider corner homes become landmarks without becoming towers.
                // Four dedicated low, deep industrial buildings are warehouses.
                if (i == 0 || i == 7 || i == 13)
                    footprint = Mathf.Max(footprint, 10.2f);

                if (isWarehouse)
                {
                    footprint = Mathf.Lerp(9.4f, 10.4f, widthRoll);
                    depth = Mathf.Lerp(8.2f, 10.0f, depthRoll);
                    height = Mathf.Lerp(3.55f, 4.45f, heightRoll);
                }

                buildingPoints[i].y = CalculateAndroidTerrainHeight(buildingPoints[i].x, buildingPoints[i].z);
                androidBuildingCenters.Add(buildingPoints[i]);
                androidBuildingHalfExtents.Add(new Vector2(footprint * 0.5f, depth * 0.5f));

                androidCurrentBuildingRoot = new GameObject("Building_House_" + (i + 1)).transform;
                androidCurrentBuildingRoot.SetParent(worldRoot, true);
                CreateAndroidBuilding(
                    buildingPoints[i], footprint, height, depth, i, isWarehouse, isPitchedRoof, isVilla);
                // Flush per house into material-group meshes parented beneath this house.
                // This preserves most batching while making per-house transparency possible.
                FlushAndroidBoxBatches();
                androidCurrentBuildingRoot = null;
                StartupCheckpoint.Set("CITY_BUILDING_" + (i + 1) + "_DONE");
            }

            StartupCheckpoint.Set("CITY_BUILDINGS_ALL_DONE");
            StartupCheckpoint.Set("CITY_FLUSH_START");

            // One renderer per material group replaces hundreds of tiny facade/window
            // renderers while preserving the exact box-based visual language.
            FlushAndroidBoxBatches();
            StartupCheckpoint.Set("CITY_FLUSH_DONE");

            Vector3[] treePoints =
            {
                new Vector3(-30f, 0f, -30f), new Vector3(30f, 0f, 30f),
                new Vector3(-30f, 0f, 30f),  new Vector3(30f, 0f, -30f),
                new Vector3(-66f, 0f, 0f),   new Vector3(66f, 0f, 0f),
                new Vector3(0f, 0f, 66f),    new Vector3(0f, 0f, -66f)
            };

            StartupCheckpoint.Set("CITY_TREES_START");
            for (int i = 0; i < treePoints.Length; i++)
            {
                StartupCheckpoint.Set("CITY_TREE_" + (i + 1) + "_START");
                CreateAndroidTree(treePoints[i], 2.9f + (i % 2) * 0.35f);
                StartupCheckpoint.Set("CITY_TREE_" + (i + 1) + "_DONE");
            }
            StartupCheckpoint.Set("CITY_TREES_DONE");

            // Keep a small number of landmarks so Android remains light, but give
            // the camera more of the readable street-furniture language from the reference.
            Vector3[] plazaPillars =
            {
                new Vector3(-7f, 0f, 7f), new Vector3(7f, 0f, 7f),
                new Vector3(-7f, 0f, -7f), new Vector3(7f, 0f, -7f),
                new Vector3(-36f, 0f, -10f), new Vector3(36f, 0f, 10f),
                new Vector3(-60f, 0f, 48f), new Vector3(60f, 0f, -48f)
            };

            StartupCheckpoint.Set("CITY_LAMPS_START");
            for (int i = 0; i < plazaPillars.Length; i++)
            {
                StartupCheckpoint.Set("CITY_LAMP_" + (i + 1) + "_START");
                CreateAndroidStreetLamp(plazaPillars[i]);
                StartupCheckpoint.Set("CITY_LAMP_" + (i + 1) + "_DONE");
            }
            StartupCheckpoint.Set("CITY_LAMPS_DONE");

            BuildAndroidParkAndSquare();

            StartupCheckpoint.Set("CITY_ALLEYS_VEHICLES_START");
            BuildAndroidAlleysAndVehicles();
            StartupCheckpoint.Set("CITY_ALLEYS_VEHICLES_DONE");
            // This rescue encounter belongs only to the original city/Stage 1.
            // It is intentionally not created in the second-stage village rebuild.
            if (!stageTwoRequested)
                CreateAndroidCaptiveVillageGirl();

            StartupCheckpoint.Set("CITY_PRESENTATION_DONE");
            BuildAndroidLibraryProps();
        }

        private void BuildAndroidParkAndSquare()
        {
            if (stageTwoRequested || worldRoot == null)
                return;

            Material parkGrass = MakeStageOneMobilePbrMaterial("PW_CityPark_Grass",
                new Color(0.22f, 0.36f, 0.20f), 0.02f, 0.18f);
            Material parkStone = MakeStageOneMobilePbrMaterial("PW_CityPark_Stone",
                new Color(0.62f, 0.58f, 0.49f), 0.08f, 0.28f);
            Material parkTrim = MakeStageOneMobilePbrMaterial("PW_CityPark_TurquoiseTrim",
                new Color(0.12f, 0.47f, 0.48f), 0.30f, 0.50f);
            Material parkWood = MakeStageOneMobilePbrMaterial("PW_CityPark_BenchWood",
                new Color(0.34f, 0.19f, 0.10f), 0.04f, 0.22f);
            Material parkMetal = MakeStageOneMobilePbrMaterial("PW_CityPark_Metal",
                new Color(0.17f, 0.23f, 0.27f), 0.78f, 0.62f);
            Material parkWater = MakeStageOneMobilePbrMaterial("PW_CityPark_Water",
                new Color(0.10f, 0.43f, 0.58f), 0.46f, 0.82f);
            Material parkHedge = MakeStageOneMobilePbrMaterial("PW_CityPark_Hedge",
                new Color(0.14f, 0.31f, 0.16f), 0.0f, 0.16f);

            // The park occupies a vacant 24m city block between the existing roads
            // and houses; all decorative meshes are render-only so the combat lanes
            // and player collision layout remain unchanged.
            Vector3 park = new Vector3(17f, 0f, -7f);
            park.y = CalculateAndroidTerrainHeight(park.x, park.z);
            Vector3 parkLawnSize = new Vector3(15.0f, 0.16f, 15.0f);
            androidStageOneMapGreenCenters.Add(park);
            androidStageOneMapGreenSizes.Add(parkLawnSize);
            androidStageOneMapGreenColors.Add(new Color(0.22f, 0.36f, 0.20f, 1f));
            QueueAndroidBox("PW_CityPark_Lawn",
                park + Vector3.up * 0.08f, parkLawnSize, parkGrass);
            QueueAndroidBox("PW_CityPark_Path_NS",
                park + Vector3.up * 0.18f, new Vector3(1.65f, 0.06f, 14.8f), parkStone);
            QueueAndroidBox("PW_CityPark_Path_EW",
                park + Vector3.up * 0.19f, new Vector3(14.8f, 0.06f, 1.65f), parkStone);
            QueueAndroidBox("PW_CityPark_Path_Edge_N",
                park + new Vector3(0f, 0.19f, 6.95f), new Vector3(14.2f, 0.06f, 0.20f), parkTrim);
            QueueAndroidBox("PW_CityPark_Path_Edge_S",
                park + new Vector3(0f, 0.19f, -6.95f), new Vector3(14.2f, 0.06f, 0.20f), parkTrim);
            // Split each hedge line around the cross-path entrances so the park
            // reads as an open public space rather than a fenced garden.
            for (int side = -1; side <= 1; side += 2)
            {
                QueueAndroidBox("PW_CityPark_Hedge_W",
                    park + new Vector3(-7.1f, 0.48f, side * 4.1f), new Vector3(0.55f, 0.80f, 4.0f), parkHedge);
                QueueAndroidBox("PW_CityPark_Hedge_E",
                    park + new Vector3(7.1f, 0.48f, side * 4.1f), new Vector3(0.55f, 0.80f, 4.0f), parkHedge);
                QueueAndroidBox("PW_CityPark_Hedge_N",
                    park + new Vector3(side * 4.1f, 0.48f, 7.1f), new Vector3(4.0f, 0.80f, 0.55f), parkHedge);
                QueueAndroidBox("PW_CityPark_Hedge_S",
                    park + new Vector3(side * 4.1f, 0.48f, -7.1f), new Vector3(4.0f, 0.80f, 0.55f), parkHedge);
            }

            QueueAndroidBox("PW_CityPark_Fountain_Base",
                park + Vector3.up * 0.32f, new Vector3(2.6f, 0.32f, 2.6f), parkStone);
            QueueAndroidBox("PW_CityPark_Fountain_Rim",
                park + Vector3.up * 0.54f, new Vector3(2.25f, 0.16f, 2.25f), parkTrim);
            QueueAndroidBox("PW_CityPark_Fountain_Water",
                park + Vector3.up * 0.64f, new Vector3(1.72f, 0.045f, 1.72f), parkWater);
            QueueAndroidBox("PW_CityPark_Fountain_Jet",
                park + Vector3.up * 0.88f, new Vector3(0.12f, 0.48f, 0.12f), parkWater);

            Vector3[] parkBenches =
            {
                park + new Vector3(-4.3f, 0f, 0f),
                park + new Vector3(4.3f, 0f, 0f),
                park + new Vector3(0f, 0f, 4.3f)
            };
            for (int i = 0; i < parkBenches.Length; i++)
            {
                Vector3 p = parkBenches[i];
                p.y = CalculateAndroidTerrainHeight(p.x, p.z);
                QueueAndroidBox("PW_CityPark_BenchSeat",
                    p + Vector3.up * 0.54f, new Vector3(1.75f, 0.12f, 0.52f), parkWood);
                QueueAndroidBox("PW_CityPark_BenchBack",
                    p + new Vector3(0f, 0.86f, 0.22f), new Vector3(1.75f, 0.58f, 0.10f), parkWood);
                QueueAndroidBox("PW_CityPark_BenchLeg_L",
                    p + new Vector3(-0.65f, 0.25f, 0f), new Vector3(0.10f, 0.50f, 0.34f), parkMetal);
                QueueAndroidBox("PW_CityPark_BenchLeg_R",
                    p + new Vector3(0.65f, 0.25f, 0f), new Vector3(0.10f, 0.50f, 0.34f), parkMetal);
            }
            FlushAndroidBoxBatches();
            CreateAndroidTree(new Vector3(11.5f, 0f, -2.0f), 1.55f);
            CreateAndroidTree(new Vector3(22.5f, 0f, -2.0f), 1.55f);

            // A separate civic square gives the city a second landmark space:
            // patterned paving, turquoise border, a small Persian-inspired monument
            // and seating. It is also placed in an otherwise empty block.
            Vector3 square = new Vector3(-7f, 0f, 41f);
            square.y = CalculateAndroidTerrainHeight(square.x, square.z);
            Vector3 squarePavingSize = new Vector3(15.0f, 0.16f, 15.0f);
            androidStageOneMapPlazaCenters.Add(square);
            androidStageOneMapPlazaSizes.Add(squarePavingSize);
            QueueAndroidBox("PW_CitySquare_Paving",
                square + Vector3.up * 0.08f, squarePavingSize, parkStone);
            QueueAndroidBox("PW_CitySquare_Border_N",
                square + new Vector3(0f, 0.18f, 7.15f), new Vector3(14.8f, 0.10f, 0.24f), parkTrim);
            QueueAndroidBox("PW_CitySquare_Border_S",
                square + new Vector3(0f, 0.18f, -7.15f), new Vector3(14.8f, 0.10f, 0.24f), parkTrim);
            QueueAndroidBox("PW_CitySquare_Border_E",
                square + new Vector3(7.15f, 0.18f, 0f), new Vector3(0.24f, 0.10f, 14.8f), parkTrim);
            QueueAndroidBox("PW_CitySquare_Border_W",
                square + new Vector3(-7.15f, 0.18f, 0f), new Vector3(0.24f, 0.10f, 14.8f), parkTrim);
            QueueAndroidBox("PW_CitySquare_Monument_Base",
                square + Vector3.up * 0.34f, new Vector3(2.6f, 0.42f, 2.6f), parkMetal);
            QueueAndroidBox("PW_CitySquare_Monument_Shaft",
                square + Vector3.up * 1.18f, new Vector3(1.05f, 1.55f, 1.05f), parkTrim);
            QueueAndroidBox("PW_CitySquare_Monument_Cap",
                square + Vector3.up * 2.05f, new Vector3(1.55f, 0.24f, 1.55f), parkStone);
            QueueAndroidBox("PW_CitySquare_Monument_Crest",
                square + Vector3.up * 2.50f, new Vector3(0.36f, 0.72f, 0.36f), parkTrim);
            QueueAndroidBox("PW_CitySquare_Bench_Seat",
                square + new Vector3(-4.6f, 0.54f, -4.7f), new Vector3(1.8f, 0.12f, 0.52f), parkWood);
            QueueAndroidBox("PW_CitySquare_Bench_Back",
                square + new Vector3(-4.6f, 0.86f, -4.48f), new Vector3(1.8f, 0.58f, 0.10f), parkWood);
            FlushAndroidBoxBatches();

            CreateAndroidStreetLamp(new Vector3(-12f, 0f, 36f));
            CreateAndroidStreetLamp(new Vector3(-2f, 0f, 46f));
            StartupCheckpoint.Set("StageOneParkAndCivicSquareReady");
        }

        private void BuildAndroidLibraryProps()
        {
            if (worldRoot == null) return;

            ModelKind[] kinds =
            {
                ModelKind.Barrel, ModelKind.Crate, ModelKind.Sandbags,
                ModelKind.Rock, ModelKind.Bush
            };
            Vector3[] positions =
            {
                new Vector3(-96f, 0f, -72f), new Vector3(96f, 0f, -72f),
                new Vector3(-96f, 0f, -24f), new Vector3(96f, 0f, 24f),
                new Vector3(-96f, 0f, 72f)
            };
            Vector3[] colliderSizes =
            {
                new Vector3(0.72f, 0.95f, 0.72f), new Vector3(0.9f, 0.85f, 0.9f),
                new Vector3(2.0f, 0.8f, 0.65f), new Vector3(1.1f, 0.65f, 0.9f),
                new Vector3(1.0f, 0.9f, 0.9f)
            };
            float[] scales = { 1f, 1f, 1f, 1f, 1f };

            for (int i = 0; i < kinds.Length; i++)
            {
                Vector3 point = positions[i];
                GameObject propRoot = new GameObject("PW_PropCollider_" + kinds[i]);
                propRoot.transform.SetParent(worldRoot, false);
                propRoot.transform.position = new Vector3(point.x,
                    CalculateAndroidTerrainHeight(point.x, point.z), point.z);
                propRoot.transform.rotation = Quaternion.Euler(0f, (i * 47f) % 360f, 0f);

                BoxCollider collider = propRoot.AddComponent<BoxCollider>();
                collider.size = colliderSizes[i];
                collider.center = new Vector3(0f, colliderSizes[i].y * 0.5f, 0f);

                ModelLibrary.Spawn(kinds[i], propRoot.transform, Vector3.zero,
                    Quaternion.identity, scales[i]);
            }

            // The village branch has no legacy street-lamp meshes to replace.
            if (stageTwoRequested)
            {
                Vector3[] lampPositions =
                {
                    new Vector3(-88f, 0f, -88f), new Vector3(88f, 0f, 88f)
                };
                for (int i = 0; i < lampPositions.Length; i++)
                {
                    Vector3 point = lampPositions[i];
                    GameObject lampRoot = new GameObject("PW_VillageStreetLampCollider_" + i);
                    lampRoot.transform.SetParent(worldRoot, false);
                    lampRoot.transform.position = new Vector3(point.x,
                        CalculateAndroidTerrainHeight(point.x, point.z), point.z);
                    BoxCollider lampCollider = lampRoot.AddComponent<BoxCollider>();
                    lampCollider.center = new Vector3(0f, 1.75f, 0f);
                    lampCollider.size = new Vector3(0.65f, 3.5f, 0.65f);
                    ModelLibrary.Spawn(ModelKind.StreetLamp, lampRoot.transform,
                        Vector3.zero, Quaternion.identity, 1f);
                }
            }
            StartupCheckpoint.Set("AndroidSharedModelLibraryPropsReady");
        }

        public bool TryRescueVillageGirl(Vector3 playerPosition)
        {
            if (stageTwoRequested || VillageGirlRescued || captiveVillageGirlRoot == null)
                return false;

            Vector2 playerXZ = new Vector2(playerPosition.x, playerPosition.z);
            Vector2 girlXZ = new Vector2(captiveVillageGirlPosition.x, captiveVillageGirlPosition.z);
            // The trigger is deliberately inside the chosen house, not on the street:
            // this only fires after the player reaches the interior.
            if (Vector2.Distance(playerXZ, girlXZ) > 3.35f)
                return false;

            VillageGirlRescued = true;
            PlayerPrefs.SetInt("PW.AnahitaUnlocked", 1);
            PlayerPrefs.Save();
            captiveVillageGirlRoot.SetActive(false);
            StartupCheckpoint.Set("VillageGirlRescuedInsideHouse");
            Debug.Log("PERSIA_RESCUE: Anahita rescued inside the Stage 1 house");
            return true;
        }

        private bool IsStageOneResidentialHouseIndex(int index)
        {
            // These four footprints were authored as warehouses, not homes.
            return index >= 0 && index < androidBuildingCenters.Count &&
                index != 4 && index != 9 && index != 11 && index != 16;
        }

        private int ChooseRandomResidentialHouseIndex()
        {
            List<int> candidates = new List<int>();
            for (int i = 0; i < androidBuildingCenters.Count; i++)
                if (IsStageOneResidentialHouseIndex(i))
                    candidates.Add(i);
            return candidates.Count > 0 ? candidates[Random.Range(0, candidates.Count)] : -1;
        }

        public bool RequiresStageOneGirlRescue =>
            !stageTwoRequested && !VillageGirlRescued && captiveVillageGirlRoot != null;

        public bool TryGetStageOneGirlBeacon(Vector3 playerPosition, out Vector3 beaconPosition)
        {
            beaconPosition = Vector3.zero;
            if (!RequiresStageOneGirlRescue)
                return false;

            MoveCaptiveGirlAtLeast50mFrom(playerPosition);
            Vector2 playerXZ = new Vector2(playerPosition.x, playerPosition.z);
            Vector2 girlXZ = new Vector2(captiveVillageGirlPosition.x, captiveVillageGirlPosition.z);
            float distance = Vector2.Distance(playerXZ, girlXZ);
            if (distance < 50f)
            {
                Debug.LogWarning("PERSIA_RESCUE: unable to guarantee the 50m captive distance; using normal extraction point.");
                return false;
            }

            beaconPosition = captiveVillageGirlBeaconPosition;
            Debug.Log("PERSIA_RESCUE: extraction beam placed on Anahita's house " +
                distance.ToString("F1") + "m from player when final enemy was eliminated.");
            return true;
        }

        private void MoveCaptiveGirlAtLeast50mFrom(Vector3 playerPosition)
        {
            if (stageTwoRequested || VillageGirlRescued || captiveVillageGirlRoot == null ||
                androidBuildingCenters.Count == 0)
                return;

            List<int> candidates = new List<int>();
            int farthestIndex = -1;
            float farthestDistanceSq = -1f;
            const float minimumDistanceSq = 58f * 58f;

            for (int i = 0; i < androidBuildingCenters.Count; i++)
            {
                if (!IsStageOneResidentialHouseIndex(i))
                    continue;

                Vector3 house = androidBuildingCenters[i];
                float dx = house.x - playerPosition.x;
                float dz = house.z - playerPosition.z;
                float distanceSq = dx * dx + dz * dz;
                if (distanceSq > farthestDistanceSq)
                {
                    farthestDistanceSq = distanceSq;
                    farthestIndex = i;
                }
                if (distanceSq >= minimumDistanceSq)
                    candidates.Add(i);
            }

            // The map has enough spread for this constraint under normal play. If an
            // unusual spawn puts every house within 50m, choose the farthest home.
            int selected = candidates.Count > 0
                ? candidates[Random.Range(0, candidates.Count)]
                : farthestIndex;
            if (selected < 0)
                return;

            Vector3 targetHouse = androidBuildingCenters[selected];
            captiveVillageGirlBeaconPosition = new Vector3(
                targetHouse.x,
                CalculateAndroidTerrainHeight(targetHouse.x, targetHouse.z) + 0.08f,
                targetHouse.z);

            // House entrances face the negative-Z side. Put the captive outside the
            // entrance, in front of the blue beam inside the house, not in the room.
            float halfDepth = selected < androidBuildingHalfExtents.Count
                ? androidBuildingHalfExtents[selected].y
                : 3.5f;
            float frontOffset = Mathf.Max(halfDepth + 3.1f, 6.0f);
            captiveVillageGirlPosition = new Vector3(
                targetHouse.x,
                CalculateAndroidTerrainHeight(targetHouse.x, targetHouse.z - frontOffset),
                targetHouse.z - frontOffset);
            captiveVillageGirlRoot.transform.position = captiveVillageGirlPosition;
            captiveVillageGirlRoot.SetActive(true);
            float actualDistance = Vector2.Distance(
                new Vector2(playerPosition.x, playerPosition.z),
                new Vector2(captiveVillageGirlPosition.x, captiveVillageGirlPosition.z));
            Debug.Log("PERSIA_RESCUE: captive house selected " + selected +
                ", distance from player at final elimination=" + actualDistance.ToString("F1") + "m");
        }

        private void CreateAndroidCaptiveVillageGirl()
        {
            VillageGirlRescued = PlayerPrefs.GetInt("PW.AnahitaUnlocked", 0) != 0;
            if (VillageGirlRescued)
            {
                // A saved rescue is a permanent campaign reward. Do not respawn the
                // captive or revoke the hero unlock when a player returns to Stage 1.
                captiveVillageGirlRoot = null;
                StartupCheckpoint.Set("StageOneAnahitaAlreadyUnlocked");
                return;
            }

            // Pick a random existing residential house. Do not alter the city layout
            // or create extra houses; the captive's visual stays inside that house.
            int houseIndex = ChooseRandomResidentialHouseIndex();
            if (houseIndex >= 0 && houseIndex < androidBuildingCenters.Count)
            {
                Vector3 house = androidBuildingCenters[houseIndex];
                captiveVillageGirlBeaconPosition = new Vector3(
                    house.x, CalculateAndroidTerrainHeight(house.x, house.z) + 0.08f, house.z);
                float halfDepth = houseIndex < androidBuildingHalfExtents.Count
                    ? androidBuildingHalfExtents[houseIndex].y
                    : 3.5f;
                float frontOffset = Mathf.Max(halfDepth + 3.1f, 6.0f);
                captiveVillageGirlPosition = new Vector3(
                    house.x,
                    CalculateAndroidTerrainHeight(house.x, house.z - frontOffset),
                    house.z - frontOffset);
            }
            else
            {
                captiveVillageGirlBeaconPosition = new Vector3(
                    -7f, CalculateAndroidTerrainHeight(-7f, 17f) + 0.08f, 17f);
                captiveVillageGirlPosition = new Vector3(
                    -7f, CalculateAndroidTerrainHeight(-7f, 9f), 9f);
            }

            captiveVillageGirlRoot = new GameObject("CaptiveVillageGirl_Anahita");
            captiveVillageGirlRoot.transform.SetParent(worldRoot, true);
            captiveVillageGirlRoot.transform.position = captiveVillageGirlPosition;

            Material bars = MakeMaterial("RescueGirlCageBars", new Color(0.30f, 0.31f, 0.29f));
            Material sparkle = MakeMaterial("RescueGirlRescueMarker", new Color(1f, 0.78f, 0.18f));

            // Use the same complete Anahita model and face as the playable hero.
            // Only the existing cage and rescue marker remain separate encounter props.
            CharacterRig anahitaRig = CharacterModelFactory.Create(
                CharacterStyle.HeroAnahita, captiveVillageGirlRoot.transform, Vector3.zero, 1f, true, true);
            if (anahitaRig != null)
            {
                anahitaRig.moveSpeed01 = 0f;
                anahitaRig.aiming = false;
            }

            // A small iron cage makes the captive state clear but does not block
            // movement or bullets; rescue is intentionally tied to entering the room.
            for (int i = 0; i < 4; i++)
            {
                float x = -0.54f + i * 0.36f;
                CreateRescueGirlPart(captiveVillageGirlRoot.transform, "CageFrontBar_" + i,
                    PrimitiveType.Cube, new Vector3(x, 0.92f, -0.48f),
                    new Vector3(0.035f, 1.55f, 0.035f), bars, Vector3.zero);
            }
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -0.61f : 0.61f;
                CreateRescueGirlPart(captiveVillageGirlRoot.transform, "CageSideBar_" + i,
                    PrimitiveType.Cube, new Vector3(x, 0.92f, 0f),
                    new Vector3(0.035f, 1.55f, 1.0f), bars, Vector3.zero);
            }
            CreateRescueGirlPart(captiveVillageGirlRoot.transform, "CageTop",
                PrimitiveType.Cube, new Vector3(0f, 1.72f, -0.02f),
                new Vector3(1.25f, 0.045f, 1.0f), bars, Vector3.zero);
            CreateRescueGirlPart(captiveVillageGirlRoot.transform, "CageBottom",
                PrimitiveType.Cube, new Vector3(0f, 0.15f, -0.02f),
                new Vector3(1.25f, 0.045f, 1.0f), bars, Vector3.zero);
            CreateRescueGirlPart(captiveVillageGirlRoot.transform, "RescueMarker",
                PrimitiveType.Sphere, new Vector3(0f, 2.10f, 0f),
                new Vector3(0.18f, 0.18f, 0.18f), sparkle, Vector3.zero);

            Debug.Log("PERSIA_RESCUE: Anahita captive placed inside Stage 1 house (-7, 17)");
        }

        private void CreateRescueGirlPart(
            Transform parent, string partName, PrimitiveType primitive,
            Vector3 localPosition, Vector3 localScale, Material material, Vector3 localEuler)
        {
            GameObject part = GameObject.CreatePrimitive(primitive);
            part.name = partName;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);
        }

        private readonly List<Vector3> androidBuildingCenters = new List<Vector3>();
        private readonly List<Vector2> androidBuildingHalfExtents = new List<Vector2>();
        private readonly List<Vector3> androidStageOneMapRoadStarts = new List<Vector3>();
        private readonly List<Vector3> androidStageOneMapRoadEnds = new List<Vector3>();
        private readonly List<float> androidStageOneMapRoadWidths = new List<float>();
        private readonly List<Vector3> androidStageOneMapTreePositions = new List<Vector3>();
        private readonly List<Vector3> androidStageOneMapGreenCenters = new List<Vector3>();
        private readonly List<Vector3> androidStageOneMapGreenSizes = new List<Vector3>();
        private readonly List<Color> androidStageOneMapGreenColors = new List<Color>();
        private readonly List<Vector3> androidStageOneMapPlazaCenters = new List<Vector3>();
        private readonly List<Vector3> androidStageOneMapPlazaSizes = new List<Vector3>();
        private readonly List<Vector3> androidStageTwoMapRoadStarts = new List<Vector3>();
        private readonly List<Vector3> androidStageTwoMapRoadEnds = new List<Vector3>();
        private readonly List<float> androidStageTwoMapRoadWidths = new List<float>();
        private readonly List<Vector3> androidStageTwoMapGardenCenters = new List<Vector3>();
        private readonly List<Vector3> androidStageTwoMapGardenSizes = new List<Vector3>();
        private readonly List<Vector3> androidStageTwoMapFieldCenters = new List<Vector3>();
        private readonly List<Vector3> androidStageTwoMapFieldSizes = new List<Vector3>();
        private readonly List<Vector3> androidStageTwoMapTreePositions = new List<Vector3>();

        private void BuildAndroidAlleysAndVehicles()
        {
            StartupCheckpoint.Set("CITY_ALLEYS_START");
            const float alleyWidth = 3.2f;
            const float alleySpacing = 12f;
            const int alleyCountPerAxis = 15;
            float half = worldSize * 0.5f;

            // Build narrow 12m alleys as clear segments. Each segment stops before
            // the actual house footprint (including a small safety margin), rather
            // than drawing an infinite road strip through house interiors.
            List<Vector3> alleyVertices = new List<Vector3>();
            List<int> alleyTriangles = new List<int>();
            for (int i = 0; i < alleyCountPerAxis; i++)
            {
                float offset = -half + alleySpacing + i * alleySpacing;
                AddClearAndroidAlleySegments(alleyVertices, alleyTriangles, offset, true, half, alleyWidth);
                AddClearAndroidAlleySegments(alleyVertices, alleyTriangles, offset, false, half, alleyWidth);
            }
            CreateAndroidQuadBatch("AndroidSecondaryAlleys", alleyVertices, alleyTriangles, roadMaterial);
            StartupCheckpoint.Set("CITY_ALLEYS_DONE");

            Material[] vehicleMaterials =
            {
                MakeStageOneMobilePbrMaterial("VehicleSandPaint", new Color(0.66f, 0.39f, 0.18f), 0.58f, 0.62f),
                MakeStageOneMobilePbrMaterial("VehicleNavyPaint", new Color(0.10f, 0.24f, 0.48f), 0.62f, 0.68f),
                MakeStageOneMobilePbrMaterial("VehicleIvoryPaint", new Color(0.72f, 0.76f, 0.69f), 0.48f, 0.58f),
                MakeStageOneMobilePbrMaterial("VehicleRedPaint", new Color(0.52f, 0.12f, 0.10f), 0.62f, 0.64f),
                MakeStageOneMobilePbrMaterial("VehicleForestPaint", new Color(0.10f, 0.34f, 0.25f), 0.58f, 0.64f)
            };

            // Keep the eight authored vehicle locations and their obstacle colliders,
            // but give each parked car a distinct body style and a real metallic finish.
            Vector3[] vehiclePoints =
            {
                // Put two parked cars within the opening camera area around the
                // default spawn (0,-4); the other six keep the wider city distribution.
                new Vector3(10f, 0f, 9f), new Vector3(-12f, 0f, -12f),
                new Vector3(-67f, 0f, 53f),  new Vector3(77f, 0f, -67f),
                new Vector3(-19f, 0f, 53f),  new Vector3(5f, 0f, -67f),
                new Vector3(-67f, 0f, 29f),  new Vector3(77f, 0f, -19f)
            };

            for (int i = 0; i < vehiclePoints.Length; i++)
            {
                StartupCheckpoint.Set("CITY_VEHICLE_" + (i + 1) + "_START");
                CreateAndroidVehicle(vehiclePoints[i], vehicleMaterials[i % vehicleMaterials.Length],
                    i % 2 == 0, i % 5);
                StartupCheckpoint.Set("CITY_VEHICLE_" + (i + 1) + "_DONE");
            }
            // One material-group mesh per vehicle finish/detail material keeps the
            // upgraded cars inexpensive on Android instead of creating many renderers.
            FlushAndroidBoxBatches();
            BuildAndroidStreetFurniture();
            StartupCheckpoint.Set("CITY_VEHICLES_DONE");
        }

        private void AddClearAndroidAlleySegments(
            List<Vector3> vertices,
            List<int> triangles,
            float fixedOffset,
            bool vertical,
            float half,
            float alleyWidth)
        {
            const float safetyMargin = 0.55f;
            List<Vector2> blockedIntervals = new List<Vector2>();

            for (int i = 0; i < androidBuildingCenters.Count; i++)
            {
                Vector3 center = androidBuildingCenters[i];
                Vector2 extents = androidBuildingHalfExtents[i];
                float perpendicularDistance = vertical
                    ? Mathf.Abs(center.x - fixedOffset)
                    : Mathf.Abs(center.z - fixedOffset);
                float perpendicularExtent = vertical ? extents.x : extents.y;
                if (perpendicularDistance >= perpendicularExtent + alleyWidth * 0.5f + safetyMargin)
                    continue;

                float alongCenter = vertical ? center.z : center.x;
                float alongExtent = vertical ? extents.y : extents.x;
                blockedIntervals.Add(new Vector2(
                    Mathf.Max(-half, alongCenter - alongExtent - safetyMargin),
                    Mathf.Min(half, alongCenter + alongExtent + safetyMargin)));
            }

            blockedIntervals.Sort((a, b) => a.x.CompareTo(b.x));
            float cursor = -half;
            for (int i = 0; i < blockedIntervals.Count; i++)
            {
                Vector2 interval = blockedIntervals[i];
                if (interval.x > cursor + 1f)
                {
                    Vector3 alleyStart = vertical
                        ? new Vector3(fixedOffset, 0f, cursor)
                        : new Vector3(cursor, 0f, fixedOffset);
                    Vector3 alleyEnd = vertical
                        ? new Vector3(fixedOffset, 0f, interval.x)
                        : new Vector3(interval.x, 0f, fixedOffset);
                    if (!stageTwoRequested)
                    {
                        androidStageOneMapRoadStarts.Add(alleyStart);
                        androidStageOneMapRoadEnds.Add(alleyEnd);
                        androidStageOneMapRoadWidths.Add(alleyWidth);
                    }

                    AddAndroidTerrainFollowingQuad(
                        vertices,
                        triangles,
                        vertical
                            ? new Vector3(fixedOffset, 0f, (cursor + interval.x) * 0.5f)
                            : new Vector3((cursor + interval.x) * 0.5f, 0f, fixedOffset),
                        vertical
                            ? new Vector2(alleyWidth, interval.x - cursor)
                            : new Vector2(interval.x - cursor, alleyWidth),
                        0.035f);
                }

                cursor = Mathf.Max(cursor, interval.y);
                if (cursor >= half)
                    break;
            }

            if (cursor < half - 1f)
            {
                Vector3 alleyStart = vertical
                    ? new Vector3(fixedOffset, 0f, cursor)
                    : new Vector3(cursor, 0f, fixedOffset);
                Vector3 alleyEnd = vertical
                    ? new Vector3(fixedOffset, 0f, half)
                    : new Vector3(half, 0f, fixedOffset);
                if (!stageTwoRequested)
                {
                    androidStageOneMapRoadStarts.Add(alleyStart);
                    androidStageOneMapRoadEnds.Add(alleyEnd);
                    androidStageOneMapRoadWidths.Add(alleyWidth);
                }

                AddAndroidTerrainFollowingQuad(
                    vertices,
                    triangles,
                    vertical
                        ? new Vector3(fixedOffset, 0f, (cursor + half) * 0.5f)
                        : new Vector3((cursor + half) * 0.5f, 0f, fixedOffset),
                    vertical
                        ? new Vector2(alleyWidth, half - cursor)
                        : new Vector2(half - cursor, alleyWidth),
                    0.035f);
            }
        }

        private static bool HasVisibleVehicleRenderers(GameObject sceneRoot)
        {
            if (sceneRoot == null) return false;
            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0) return false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer != null && renderer.enabled &&
                    renderer.gameObject.activeInHierarchy &&
                    renderer.bounds.size.sqrMagnitude > 0.0001f)
                    return true;
            }
            return false;
        }

        private void CreateAndroidVehicle(Vector3 position, Material body, bool longAxisZ, int vehicleStyle)
        {
            // Mint CC0 realistic vehicle GLBs are bundled locally in StreamingAssets.
            // Each is a standard textured glTF 2.0 mesh, loaded offline through glTFast.
            position.y = CalculateAndroidTerrainHeight(position.x, position.z);

            string assetKey;
            switch (vehicleStyle % 5)
            {
                case 1: assetKey = "VehicleElectricPickup"; break;
                case 2: assetKey = "VehicleSilverSUV"; break;
                case 3: assetKey = "VehicleDeliveryVan"; break;
                case 4: assetKey = "VehicleSupercar"; break;
                default: assetKey = "VehicleFamilySedan"; break;
            }

            Vector3 forward = longAxisZ ? Vector3.forward : Vector3.right;
            Transform parent = worldRoot != null ? worldRoot : transform;
            GameObject vehicleAnchor = new GameObject("PW_ImportedVehicleAnchor_" + assetKey);
            vehicleAnchor.transform.SetParent(parent, false);
            vehicleAnchor.transform.position = position;
            vehicleAnchor.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            // Mint vehicle meshes are authored at roughly 1.9m longitudinal length.
            // A uniform 2.55 scale brings the parked prop close to a real 4.8m car.
            vehicleAnchor.transform.localScale = Vector3.one * 2.68f;

            Vector3 colliderSize = longAxisZ
                ? new Vector3(2.26f, 1.66f, 5.09f)
                : new Vector3(5.09f, 1.66f, 2.26f);
            CreateAndroidCollider("CityVehicleCollider", position, colliderSize);

            StageOneGltfRuntime runtime = StageOneGltfRuntime.Ensure(parent);
            runtime.RequestModel(
                assetKey,
                vehicleAnchor.transform,
                (sceneRoot, animation) =>
                {
                    if (sceneRoot == null || !HasVisibleVehicleRenderers(sceneRoot))
                    {
                        Debug.LogWarning("PERSIA_VEHICLES: " + assetKey +
                            " imported without visible mesh renderers; using the procedural vehicle.");
                        if (vehicleAnchor != null)
                            Destroy(vehicleAnchor);
                        CreateAndroidVehicleProceduralVisual(position, body, longAxisZ, vehicleStyle);
                        FlushAndroidBoxBatches();
                        StartupCheckpoint.Set("StageOneVehicleProceduralFallback_" + assetKey);
                        return;
                    }

                    sceneRoot.name = "PW_MintCC0_" + assetKey;
                    ApplyImportedVehicleFinish(sceneRoot, vehicleStyle, assetKey);
                    LiftImportedVehicleAboveGround(sceneRoot, position.y, assetKey);
                    Debug.Log("PERSIA_VEHICLES: local CC0 GLB ready: " + assetKey);
                    StartupCheckpoint.Set("StageOneVehicleModelReady_" + assetKey);
                },
                reason =>
                {
                    Debug.LogWarning("PERSIA_VEHICLES: " + assetKey + " import failed; preserving the procedural fallback. " + reason);
                    if (vehicleAnchor != null)
                        Destroy(vehicleAnchor);
                    CreateAndroidVehicleProceduralVisual(position, body, longAxisZ, vehicleStyle);
                    FlushAndroidBoxBatches();
                    StartupCheckpoint.Set("StageOneVehicleProceduralFallback_" + assetKey);
                });
        }

        private void ApplyImportedVehicleFinish(GameObject sceneRoot, int vehicleStyle, string assetKey)
        {
            if (sceneRoot == null)
                return;

            Color[] bodyPaints =
            {
                new Color(0.10f, 0.29f, 0.58f, 1f), // executive blue sedan
                new Color(0.82f, 0.30f, 0.10f, 1f), // metallic copper pickup
                new Color(0.62f, 0.69f, 0.74f, 1f), // silver SUV
                new Color(0.82f, 0.84f, 0.78f, 1f), // ivory delivery van
                new Color(0.62f, 0.055f, 0.075f, 1f) // performance red supercar
            };
            Color bodyPaint = bodyPaints[Mathf.Abs(vehicleStyle) % bodyPaints.Length];
            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            int materialCount = 0;
            bool hasRubberSurface = false;
            bool hasGlassSurface = false;
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer renderer = renderers[r];
                if (renderer == null)
                    continue;

                // GLTF exporters often put the mesh renderer on a generic child
                // (for example "Object_14") while semantic names such as "Windows"
                // live on its parent. Inspect the complete node path, not only the
                // leaf renderer name, when classifying glass, tyres and trim.
                string nodeName = string.Empty;
                Transform node = renderer.transform;
                while (node != null)
                {
                    nodeName += "/" + node.name.ToLowerInvariant();
                    if (node == sceneRoot.transform) break;
                    node = node.parent;
                }
                bool wheelNode = nodeName.Contains("wheel") || nodeName.Contains("tire") ||
                    nodeName.Contains("tyre") || nodeName.Contains("rubber");
                bool glassNode = nodeName.Contains("glass") || nodeName.Contains("window") ||
                    nodeName.Contains("windshield") || nodeName.Contains("windscreen") ||
                    nodeName.Contains("glazing") || nodeName.Contains("frontglass") ||
                    nodeName.Contains("sideglass");
                if (glassNode)
                {
                    renderer.enabled = false;
                    continue;
                }
                Material[] materials = renderer.materials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material material = materials[m];
                    if (material == null)
                        continue;

                    string materialName = material.name.ToLowerInvariant();
                    bool namedRubber = materialName.Contains("tire") ||
                        materialName.Contains("tyre") || materialName.Contains("rubber");
                    bool alloy = materialName.Contains("rim") || materialName.Contains("alloy") ||
                        materialName.Contains("chrome");
                    bool rubber = namedRubber || (wheelNode && !alloy);
                    bool glass = glassNode || materialName.Contains("glass") ||
                        materialName.Contains("window") || materialName.Contains("windshield") ||
                        materialName.Contains("windscreen") || materialName.Contains("glazing") ||
                        materialName.Contains("visor");
                    bool darkTrim = materialName.Contains("trim") || materialName.Contains("grille") ||
                        materialName.Contains("grill") || materialName.Contains("bumper");

                    if (rubber)
                        hasRubberSurface = true;
                    if (glass)
                        hasGlassSurface = true;

                    Color tint = rubber
                        ? new Color(0.045f, 0.052f, 0.062f, 1f)
                        : glass
                            ? bodyPaint
                            : darkTrim
                                ? new Color(0.10f, 0.12f, 0.14f, 1f)
                                : alloy
                                    ? new Color(0.62f, 0.68f, 0.73f, 1f)
                                    : bodyPaint;

                    // Keep source textures for paint grain and glass reflections, but
                    // write explicit colour/surface values for the bundled mobile shader.
                    if (material.HasProperty("_BaseColor"))
                        material.SetColor("_BaseColor", tint);
                    if (material.HasProperty("_Color"))
                        material.SetColor("_Color", tint);
                    if (material.HasProperty("_BaseColorFactor"))
                        material.SetColor("_BaseColorFactor", tint);
                    if (material.HasProperty("_Metallic"))
                        material.SetFloat("_Metallic", rubber ? 0.01f : (alloy ? 0.78f : 0.62f));
                    if (material.HasProperty("_Glossiness"))
                        material.SetFloat("_Glossiness", rubber ? 0.16f : (alloy ? 0.76f : 0.68f));
                    materialCount++;
                }
                renderers[r].materials = materials;
            }

            // Several free CC0 cars arrive with a single combined body material and
            // no separately named tyre slots. Add four correctly placed black rubber
            // tyres and alloy hubs so the finish is visible even for those GLBs.
            if (!hasRubberSurface)
                AddProceduralVehicleRubberWheels(sceneRoot, assetKey);
            // No procedural glass panes are generated for imported vehicles.

            Debug.Log("PERSIA_VEHICLES: applied coloured body, black rubber and dark glass finish " + assetKey +
                " | materials=" + materialCount + " | namedRubber=" + hasRubberSurface +
                " | glassRemoved=true | paint=" + bodyPaint);
        }

        private void AddProceduralVehicleRubberWheels(GameObject sceneRoot, string assetKey)
        {
            if (sceneRoot == null)
                return;

            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds bounds = new Bounds();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled)
                    continue;
                if (!hasBounds)
                {
                    bounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }
            if (!hasBounds)
                return;

            bool forwardIsZ = bounds.size.z >= bounds.size.x;
            Vector3 forward = forwardIsZ ? Vector3.forward : Vector3.right;
            Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
            float halfWidth = forwardIsZ ? bounds.extents.x : bounds.extents.z;
            float halfLength = forwardIsZ ? bounds.extents.z : bounds.extents.x;
            float radius = Mathf.Clamp(bounds.size.y * 0.21f, 0.27f, 0.40f);
            float wheelWidth = Mathf.Clamp(halfWidth * 0.24f, 0.18f, 0.28f);
            float sideOffset = Mathf.Max(radius + 0.08f, halfWidth * 0.82f);
            float axleOffset = Mathf.Max(radius * 1.45f, halfLength * 0.61f);
            float wheelY = bounds.min.y + radius;
            Quaternion axleRotation = Quaternion.FromToRotation(Vector3.up, side);

            Material rubber = RuntimeMaterialFactory.Create(
                "PW_VehicleRubber_" + assetKey, new Color(0.035f, 0.042f, 0.052f));
            Material alloy = RuntimeMaterialFactory.Create(
                "PW_VehicleWheelAlloy_" + assetKey, new Color(0.62f, 0.68f, 0.74f));

            for (int axle = -1; axle <= 1; axle += 2)
            {
                for (int lateral = -1; lateral <= 1; lateral += 2)
                {
                    Vector3 centre = bounds.center + side * (sideOffset * lateral) +
                        forward * (axleOffset * axle);
                    centre.y = wheelY;

                    GameObject tyre = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    tyre.name = "PW_BlackRubberTyre_" + assetKey + "_" + axle + "_" + lateral;
                    tyre.transform.position = centre;
                    tyre.transform.rotation = axleRotation;
                    tyre.transform.localScale = new Vector3(radius * 2f, wheelWidth * 0.5f, radius * 2f);
                    tyre.transform.SetParent(sceneRoot.transform, true);
                    Collider tyreCollider = tyre.GetComponent<Collider>();
                    if (tyreCollider != null) Destroy(tyreCollider);
                    Renderer tyreRenderer = tyre.GetComponent<Renderer>();
                    if (tyreRenderer != null)
                    {
                        tyreRenderer.sharedMaterial = rubber;
                        tyreRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        tyreRenderer.receiveShadows = false;
                    }

                    for (int face = -1; face <= 1; face += 2)
                    {
                        GameObject hub = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        hub.name = "PW_AlloyWheelHub_" + assetKey + "_" + axle + "_" + lateral + "_" + face;
                        hub.transform.position = centre + side * (lateral * face * wheelWidth * 0.34f);
                        hub.transform.rotation = axleRotation;
                        hub.transform.localScale = new Vector3(radius * 1.02f, wheelWidth * 0.10f, radius * 1.02f);
                        hub.transform.SetParent(sceneRoot.transform, true);
                        Collider hubCollider = hub.GetComponent<Collider>();
                        if (hubCollider != null) Destroy(hubCollider);
                        Renderer hubRenderer = hub.GetComponent<Renderer>();
                        if (hubRenderer != null)
                        {
                            hubRenderer.sharedMaterial = alloy;
                            hubRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                            hubRenderer.receiveShadows = false;
                        }
                    }
                }
            }

            Debug.Log("PERSIA_VEHICLES: added four black rubber tyres and alloy hubs to " + assetKey);
        }

        private void LiftImportedVehicleAboveGround(GameObject sceneRoot, float groundY, string assetKey)
        {
            if (sceneRoot == null)
                return;

            Renderer[] renderers = sceneRoot.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds worldBounds = new Bounds();
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled)
                    continue;

                if (!hasBounds)
                {
                    worldBounds = renderer.bounds;
                    hasBounds = true;
                }
                else
                {
                    worldBounds.Encapsulate(renderer.bounds);
                }
            }

            if (!hasBounds)
            {
                Debug.LogWarning("PERSIA_VEHICLES: cannot ground-fit imported model without renderers: " + assetKey);
                return;
            }

            // GLB origins are not guaranteed to sit at the tyre contact plane. Align
            // the lowest rendered point (after parent scale/rotation) to the sampled
            // terrain height, rather than assuming every source model uses the same pivot.
            const float groundClearance = 0.055f;
            float lift = groundY + groundClearance - worldBounds.min.y;
            if (Mathf.Abs(lift) > 0.005f)
                sceneRoot.transform.position += Vector3.up * lift;

            Debug.Log("PERSIA_VEHICLES: ground fit " + assetKey +
                " | lift=" + lift.ToString("F2") +
                " | bottom=" + (worldBounds.min.y + lift).ToString("F2") +
                " | ground=" + groundY.ToString("F2"));
        }

        private void CreateAndroidVehicleProceduralVisual(Vector3 position, Material body, bool longAxisZ, int vehicleStyle)
        {
            position.y = CalculateAndroidTerrainHeight(position.x, position.z);
            const float length = 5.2f;
            const float width = 2.8f;
            Vector3 forward = longAxisZ ? Vector3.forward : Vector3.right;
            Vector3 side = longAxisZ ? Vector3.right : Vector3.forward;

            Material trim = MakeStageOneMobilePbrMaterial("VehicleGunmetalTrim",
                new Color(0.12f, 0.16f, 0.19f), 0.92f, 0.82f);
            Material rubber = MakeStageOneMobilePbrMaterial("VehicleRubber",
                new Color(0.035f, 0.045f, 0.055f), 0.02f, 0.14f);
            Material rim = MakeStageOneMobilePbrMaterial("VehicleBrushedAlloy",
                new Color(0.54f, 0.62f, 0.67f), 0.94f, 0.86f);
            Material glass = MakeStageOneMobilePbrMaterial("VehicleBlueGlass",
                new Color(0.035f, 0.17f, 0.23f), 0.32f, 0.88f);
            Material headlamp = MakeStageOneMobilePbrMaterial("VehicleHeadlamp",
                new Color(1.0f, 0.78f, 0.38f), 0.04f, 0.92f);
            Material tailLamp = MakeStageOneMobilePbrMaterial("VehicleTailLamp",
                new Color(0.72f, 0.035f, 0.025f), 0.02f, 0.76f);
            Material grille = MakeStageOneMobilePbrMaterial("VehicleGrille",
                new Color(0.075f, 0.09f, 0.11f), 0.82f, 0.70f);

            // Lower chassis, sculpted hood and rear deck.
            QueueAndroidVehicleBox("VehicleChassis", position + Vector3.up * 0.25f,
                length * 0.86f, width * 0.84f, 0.20f, longAxisZ, trim);
            QueueAndroidVehicleBox("CityVehicleBody", position + Vector3.up * 0.49f,
                length, width, 0.78f, longAxisZ, body);
            QueueAndroidVehicleBox("VehicleHood", position + Vector3.up * 0.84f + forward * (length * 0.31f),
                length * 0.28f, width * 0.90f, 0.13f, longAxisZ, body);
            QueueAndroidVehicleBox("VehicleRearDeck", position + Vector3.up * 0.82f - forward * (length * 0.34f),
                length * 0.22f, width * 0.88f, 0.12f, longAxisZ, body);

            float cabinHeight = vehicleStyle == 2 || vehicleStyle == 3 ? 0.66f : 0.52f;
            float cabinY = vehicleStyle == 2 || vehicleStyle == 3 ? 1.10f : 1.04f;
            float cabinLength = vehicleStyle == 1 ? length * 0.34f : length * 0.50f;
            Vector3 cabinOffset = vehicleStyle == 1 ? forward * (length * 0.19f) : Vector3.zero;
            QueueAndroidVehicleBox("CityVehicleCabin", position + Vector3.up * cabinY + cabinOffset,
                cabinLength, width * 0.70f, cabinHeight, longAxisZ, body);
            QueueAndroidVehicleBox("VehicleRoof", position + Vector3.up * (cabinY + cabinHeight * 0.5f - 0.03f) + cabinOffset,
                cabinLength * 0.74f, width * 0.68f, 0.10f, longAxisZ, trim);

            // Front/rear windscreens and four side windows preserve dark glass contrast.
            QueueAndroidVehicleBox("VehicleFrontWindshield",
                position + Vector3.up * (cabinY + 0.02f) + cabinOffset + forward * (cabinLength * 0.32f),
                0.10f, width * 0.59f, 0.28f, longAxisZ, glass);
            QueueAndroidVehicleBox("VehicleRearWindshield",
                position + Vector3.up * (cabinY + 0.02f) + cabinOffset - forward * (cabinLength * 0.32f),
                0.10f, width * 0.59f, 0.28f, longAxisZ, glass);
            for (int s = -1; s <= 1; s += 2)
            {
                for (int w = 0; w < 2; w++)
                {
                    float longitudinal = (w == 0 ? -1f : 1f) * cabinLength * 0.17f;
                    Vector3 windowCenter = position + Vector3.up * cabinY + cabinOffset +
                        side * (s * width * 0.355f) + forward * longitudinal;
                    QueueAndroidVehicleBox("VehicleSideGlass_" + s + "_" + w,
                        windowCenter, cabinLength * 0.22f, 0.055f, 0.27f,
                        longAxisZ, glass);
                    QueueAndroidVehicleBox("VehicleWindowPillar_" + s + "_" + w,
                        windowCenter + forward * (cabinLength * 0.13f),
                        0.055f, 0.07f, 0.39f, longAxisZ, trim);
                }
                QueueAndroidVehicleBox("VehicleDoorHandle_" + s,
                    position + Vector3.up * 0.78f + side * (s * width * 0.505f),
                    0.24f, 0.035f, 0.045f, longAxisZ, rim);
                QueueAndroidVehicleBox("VehicleSideMirror_" + s,
                    position + Vector3.up * 1.18f + side * (s * width * 0.42f) + forward * (length * 0.17f),
                    0.18f, 0.16f, 0.14f, longAxisZ, trim);
            }

            // Pickup variant receives a separate cargo bed and metal side rails.
            if (vehicleStyle == 1)
            {
                Vector3 bedCenter = position + Vector3.up * 0.94f - forward * (length * 0.31f);
                QueueAndroidVehicleBox("PickupCargoBed", bedCenter,
                    length * 0.31f, width * 0.62f, 0.11f, longAxisZ, trim);
                for (int s = -1; s <= 1; s += 2)
                    QueueAndroidVehicleBox("PickupBedRail_" + s,
                        bedCenter + side * (s * width * 0.34f) + Vector3.up * 0.20f,
                        length * 0.32f, 0.055f, 0.30f, longAxisZ, rim);
            }
            else if (vehicleStyle == 3)
            {
                QueueAndroidVehicleBox("VanCargoPanel",
                    position + Vector3.up * 0.98f - forward * (length * 0.29f),
                    length * 0.25f, width * 0.63f, 0.36f, longAxisZ, body);
                for (int s = -1; s <= 1; s += 2)
                    QueueAndroidVehicleBox("VanRoofRail_" + s,
                        position + Vector3.up * 1.47f + side * (s * width * 0.28f),
                        length * 0.36f, 0.055f, 0.045f, longAxisZ, rim);
            }

            // Four wheels with alloy hubs, plus front grille, bumper and separate lamps.
            for (int s = -1; s <= 1; s += 2)
            {
                for (int f = -1; f <= 1; f += 2)
                {
                    Vector3 wheelCenter = position + Vector3.up * 0.34f +
                        side * (s * width * 0.49f) + forward * (f * length * 0.31f);
                    QueueAndroidVehicleBox("VehicleTyre",
                        wheelCenter, 0.72f, 0.24f, 0.46f, longAxisZ, rubber);
                    QueueAndroidVehicleBox("VehicleAlloyHub",
                        wheelCenter + side * (s * 0.13f),
                        0.30f, 0.045f, 0.30f, longAxisZ, rim);
                }

                QueueAndroidVehicleBox("VehicleFrontHeadlamp_" + s,
                    position + Vector3.up * 0.60f + side * (s * width * 0.29f) + forward * (length * 0.49f),
                    0.28f, 0.10f, 0.18f, longAxisZ, headlamp);
                QueueAndroidVehicleBox("VehicleRearLamp_" + s,
                    position + Vector3.up * 0.60f + side * (s * width * 0.29f) - forward * (length * 0.49f),
                    0.22f, 0.09f, 0.12f, longAxisZ, tailLamp);
            }
            QueueAndroidVehicleBox("VehicleFrontBumper",
                position + Vector3.up * 0.31f + forward * (length * 0.51f),
                0.18f, width * 0.90f, 0.18f, longAxisZ, rim);
            QueueAndroidVehicleBox("VehicleRearBumper",
                position + Vector3.up * 0.31f - forward * (length * 0.51f),
                0.18f, width * 0.90f, 0.18f, longAxisZ, rim);
            QueueAndroidVehicleBox("VehicleFrontGrille",
                position + Vector3.up * 0.53f + forward * (length * 0.505f),
                0.045f, width * 0.36f, 0.22f, longAxisZ, grille);
            QueueAndroidVehicleBox("VehicleNumberPlateFront",
                position + Vector3.up * 0.39f + forward * (length * 0.515f),
                0.035f, width * 0.22f, 0.09f, longAxisZ, rim);
            QueueAndroidVehicleBox("VehicleNumberPlateRear",
                position + Vector3.up * 0.39f - forward * (length * 0.515f),
                0.035f, width * 0.22f, 0.09f, longAxisZ, rim);
            QueueAndroidVehicleBox("VehicleRearReflectorBar",
                position + Vector3.up * 0.54f - forward * (length * 0.505f),
                0.045f, width * 0.44f, 0.07f, longAxisZ, tailLamp);

            // Continuous rocker trim and raised wheel-arch lips add a clearer
            // silhouette from the elevated third-person camera.
            for (int sideSign = -1; sideSign <= 1; sideSign += 2)
            {
                QueueAndroidVehicleBox("VehicleSideRockerTrim_" + sideSign,
                    position + Vector3.up * 0.43f + side * (sideSign * width * 0.505f),
                    length * 0.48f, 0.10f, 0.10f, longAxisZ, trim);
                for (int wheelEnd = -1; wheelEnd <= 1; wheelEnd += 2)
                {
                    Vector3 wheelArch = position + Vector3.up * 0.64f +
                        side * (sideSign * width * 0.505f) +
                        forward * (wheelEnd * length * 0.31f);
                    QueueAndroidVehicleBox("VehicleWheelArchLip_" + sideSign + "_" + wheelEnd,
                        wheelArch, 0.98f, 0.11f, 0.09f, longAxisZ, trim);
                }
            }

            // Compact roof details make civilian cars read differently from one another.
            if (vehicleStyle == 0)
            {
                QueueAndroidVehicleBox("VehicleRoofCrossbar_Front",
                    position + Vector3.up * (cabinY + cabinHeight * 0.5f + 0.08f) + cabinOffset + forward * (cabinLength * 0.22f),
                    0.10f, width * 0.56f, 0.045f, longAxisZ, rim);
                QueueAndroidVehicleBox("VehicleRoofCrossbar_Rear",
                    position + Vector3.up * (cabinY + cabinHeight * 0.5f + 0.08f) + cabinOffset - forward * (cabinLength * 0.22f),
                    0.10f, width * 0.56f, 0.045f, longAxisZ, rim);
            }
            else if (vehicleStyle == 3)
            {
                QueueAndroidVehicleBox("VehicleVanRearDoorHandle",
                    position + Vector3.up * 0.98f - forward * (length * 0.505f),
                    0.10f, width * 0.20f, 0.12f, longAxisZ, rim);
            }

        }

        private void QueueAndroidVehicleBox(string objectName, Vector3 center, float longitudinalLength,
            float lateralWidth, float height, bool longAxisZ, Material material)
        {
            Vector3 size = longAxisZ
                ? new Vector3(lateralWidth, height, longitudinalLength)
                : new Vector3(longitudinalLength, height, lateralWidth);
            QueueAndroidBox(objectName, center, size, material);
        }

        private Material MakeStageOneMobilePbrMaterial(string name, Color color, float metallic, float smoothness)
        {
            Shader shader = Resources.Load<Shader>("PersiaWarMobileLit");
            if (shader == null || !shader.isSupported)
                shader = Shader.Find("PersiaWar/MobileLit");
            if (shader == null || !shader.isSupported)
                shader = Shader.Find("Standard");
            if (shader == null || !shader.isSupported)
                return MakeMaterial(name, color);

            unchecked
            {
                int key = shader.GetInstanceID();
                key = key * 31 + Mathf.RoundToInt(color.r * 255f);
                key = key * 31 + Mathf.RoundToInt(color.g * 255f);
                key = key * 31 + Mathf.RoundToInt(color.b * 255f);
                key = key * 31 + Mathf.RoundToInt(metallic * 255f);
                key = key * 31 + Mathf.RoundToInt(smoothness * 255f);
                if (stageOnePbrMaterialCache.TryGetValue(key, out Material cached) && cached != null)
                    return cached;

                Material material = new Material(shader)
                {
                    name = name,
                    color = color,
                    enableInstancing = true
                };
                if (material.HasProperty("_Color"))
                    material.SetColor("_Color", color);
                if (material.HasProperty("_MainTex"))
                    material.SetTexture("_MainTex", Texture2D.whiteTexture);
                if (material.HasProperty("_Metallic"))
                    material.SetFloat("_Metallic", Mathf.Clamp01(metallic));
                if (material.HasProperty("_Glossiness"))
                    material.SetFloat("_Glossiness", Mathf.Clamp01(smoothness));
                stageOnePbrMaterialCache[key] = material;
                return material;
            }
        }

        private void BuildAndroidStreetFurniture()
        {
            Material pole = MakeStageOneMobilePbrMaterial("StreetFurniturePole",
                new Color(0.20f, 0.24f, 0.27f), 0.84f, 0.72f);
            Material sign = MakeStageOneMobilePbrMaterial("StreetSignFace",
                new Color(0.08f, 0.31f, 0.42f), 0.22f, 0.55f);
            Material seat = MakeStageOneMobilePbrMaterial("StreetBenchWood",
                new Color(0.40f, 0.24f, 0.12f), 0.06f, 0.20f);
            Material bin = MakeStageOneMobilePbrMaterial("StreetBin",
                new Color(0.14f, 0.27f, 0.28f), 0.55f, 0.50f);
            Material binInset = MakeStageOneMobilePbrMaterial("StreetBin_Inset",
                new Color(0.025f, 0.045f, 0.05f), 0.35f, 0.25f);

            // Compact street furniture is placed on block corners away from the rescue
            // route and building collision footprints. The meshes are render-only.
            Vector3[] signPosts =
            {
                new Vector3(-13.0f, 0f, -83.5f),
                new Vector3(35.0f, 0f, -35.5f),
                new Vector3(-61.0f, 0f, 36.0f),
                new Vector3(83.5f, 0f, 60.0f)
            };
            for (int i = 0; i < signPosts.Length; i++)
            {
                Vector3 p = signPosts[i];
                p.y = CalculateAndroidTerrainHeight(p.x, p.z);
                QueueAndroidBox("PW_TrafficSignPole", p + Vector3.up * 1.25f,
                    new Vector3(0.11f, 2.5f, 0.11f), pole);
                QueueAndroidBox("PW_TrafficSignPanel", p + Vector3.up * 2.35f,
                    new Vector3(0.78f, 0.58f, 0.11f), sign);
                QueueAndroidBox("PW_TrafficSignReflector", p + new Vector3(0f, 2.35f, -0.07f),
                    new Vector3(0.56f, 0.07f, 0.02f), pole);
            }

            Vector3[] benchPoints =
            {
                new Vector3(-13f, 0f, 35f),
                new Vector3(59f, 0f, -35f),
                new Vector3(-83f, 0f, -11f)
            };
            for (int i = 0; i < benchPoints.Length; i++)
            {
                Vector3 p = benchPoints[i];
                p.y = CalculateAndroidTerrainHeight(p.x, p.z);
                QueueAndroidBox("PW_BenchSeat", p + Vector3.up * 0.54f,
                    new Vector3(1.65f, 0.12f, 0.55f), seat);
                QueueAndroidBox("PW_BenchBack", p + new Vector3(0f, 0.88f, 0.23f),
                    new Vector3(1.65f, 0.65f, 0.11f), seat);
                QueueAndroidBox("PW_BenchLegL", p + new Vector3(-0.65f, 0.25f, 0f),
                    new Vector3(0.10f, 0.50f, 0.35f), pole);
                QueueAndroidBox("PW_BenchLegR", p + new Vector3(0.65f, 0.25f, 0f),
                    new Vector3(0.10f, 0.50f, 0.35f), pole);
            }

            Vector3[] binPoints =
            {
                new Vector3(11f, 0f, -83f),
                new Vector3(-59f, 0f, 84f),
                new Vector3(83f, 0f, -11f)
            };
            for (int i = 0; i < binPoints.Length; i++)
            {
                Vector3 p = binPoints[i];
                p.y = CalculateAndroidTerrainHeight(p.x, p.z);
                QueueAndroidStreetBin(p, bin, pole, binInset, "PW_StreetBin");
            }

            FlushAndroidBoxBatches();
            StartupCheckpoint.Set("StageOneStreetFurnitureReady");
        }

        private void BuildAndroidVillageStreetFurniture()
        {
            if (!stageTwoRequested || worldRoot == null)
                return;

            Material shell = MakeStageTwoLitMaterial("VillageStreetBinShell",
                new Color(0.10f, 0.23f, 0.28f));
            Material lid = MakeStageTwoLitMaterial("VillageStreetBinLid",
                new Color(0.24f, 0.31f, 0.32f));
            Material inset = MakeStageTwoLitMaterial("VillageStreetBinInset",
                new Color(0.025f, 0.045f, 0.052f));

            Vector3[] points =
            {
                new Vector3(-102f, 0f, -42f),
                new Vector3(-102f, 0f, 46f),
                new Vector3(102f, 0f, -43f),
                new Vector3(102f, 0f, 47f),
                new Vector3(-39f, 0f, 101f),
                new Vector3(56f, 0f, -101f)
            };
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 p = points[i];
                p.y = CalculateAndroidTerrainHeight(p.x, p.z);
                QueueAndroidStreetBin(p, shell, lid, inset, "VillageStreetBin_" + i);
            }

            FlushAndroidBoxBatches();
            StartupCheckpoint.Set("StageTwoStreetFurnitureReady");
        }

        private void QueueAndroidStreetBin(
            Vector3 position, Material shell, Material lid, Material inset, string prefix)
        {
            string bodyObjectName = prefix == "PW_StreetBin" ? "PW_StreetBinBody" : prefix + "_Body";
            QueueAndroidBox(bodyObjectName, position + Vector3.up * 0.51f,
                new Vector3(0.58f, 1.02f, 0.52f), shell);
            QueueAndroidBox(prefix + "_Base", position + Vector3.up * 0.09f,
                new Vector3(0.62f, 0.16f, 0.56f), lid);
            QueueAndroidBox(prefix + "_Lid", position + Vector3.up * 1.06f,
                new Vector3(0.66f, 0.12f, 0.58f), lid);
            QueueAndroidBox(prefix + "_FrontRecess", position + new Vector3(0f, 0.75f, -0.267f),
                new Vector3(0.34f, 0.13f, 0.025f), inset);
            QueueAndroidBox(prefix + "_SlotLip", position + new Vector3(0f, 0.83f, -0.284f),
                new Vector3(0.42f, 0.045f, 0.035f), lid);
            QueueAndroidBox(prefix + "_FrontBadge", position + new Vector3(0f, 0.39f, -0.267f),
                new Vector3(0.24f, 0.08f, 0.025f), lid);
            for (int side = -1; side <= 1; side += 2)
            {
                QueueAndroidBox(prefix + "_SideGrip_" + side,
                    position + new Vector3(side * 0.32f, 0.73f, 0f),
                    new Vector3(0.07f, 0.22f, 0.15f), lid);
                QueueAndroidBox(prefix + "_LidHinge_" + side,
                    position + new Vector3(side * 0.22f, 1.01f, 0.20f),
                    new Vector3(0.08f, 0.10f, 0.12f), shell);
            }
            QueueAndroidBox(prefix + "_FrontRib_Left",
                position + new Vector3(-0.22f, 0.51f, -0.273f),
                new Vector3(0.035f, 0.72f, 0.025f), lid);
            QueueAndroidBox(prefix + "_FrontRib_Right",
                position + new Vector3(0.22f, 0.51f, -0.273f),
                new Vector3(0.035f, 0.72f, 0.025f), lid);
        }

        private void BuildAndroidIntersectionsAndLaneMarks(float roadWidth)
        {
            Material lane = MakeMaterial("AndroidLane", new Color(0.72f, 0.66f, 0.43f));
            Material curb = MakeMaterial("AndroidCurb", new Color(0.52f, 0.50f, 0.45f));
            float half = worldSize * 0.5f;

            // Keep mobile road markings above the pavement with enough screen-space
            // coverage to avoid thin, rapidly flickering sub-pixel dashes during camera motion.
            const float dashWidth = 0.42f;
            const float dashLength = 3.4f;
            const float dashSpacing = 12f;
            const float laneMarkHeight = 0.090f;

            List<Vector3> verticalVertices = new List<Vector3>(768);
            List<int> verticalTriangles = new List<int>(1152);
            List<Vector3> horizontalVertices = new List<Vector3>(768);
            List<int> horizontalTriangles = new List<int>(1152);
            List<Vector3> curbVertices = new List<Vector3>(256);
            List<int> curbTriangles = new List<int>(384);

            for (float x = -half + dashSpacing * 0.5f; x < half; x += dashSpacing)
            {
                for (float z = -half + roadWidth * 0.5f; z <= half; z += 24f)
                {
                    if (IsInsideAndroidCrosswalkExclusion(x, z))
                        continue;
                    AddAndroidTerrainFollowingQuad(verticalVertices, verticalTriangles,
                        new Vector3(x, 0f, z), new Vector2(dashWidth, dashLength), laneMarkHeight);
                }
            }

            for (float z = -half + dashSpacing * 0.5f; z < half; z += dashSpacing)
            {
                for (float x = -half + roadWidth * 0.5f; x <= half; x += 24f)
                {
                    if (IsInsideAndroidCrosswalkExclusion(x, z))
                        continue;
                    AddAndroidTerrainFollowingQuad(horizontalVertices, horizontalTriangles,
                        new Vector3(x, 0f, z), new Vector2(dashLength, dashWidth), laneMarkHeight);
                }
            }

            // Curb edges are widened slightly so they remain stable at oblique mobile
            // camera angles instead of collapsing into a one-pixel shimmer.
            const float curbWidth = 0.14f;
            for (float roadCenter = -half + roadWidth * 0.5f; roadCenter <= half; roadCenter += 24f)
            {
                AddAndroidTerrainFollowingQuad(curbVertices, curbTriangles,
                    new Vector3(roadCenter - roadWidth * 0.5f, 0f, 0f),
                    new Vector2(curbWidth, worldSize), 0.065f);
                AddAndroidTerrainFollowingQuad(curbVertices, curbTriangles,
                    new Vector3(roadCenter + roadWidth * 0.5f, 0f, 0f),
                    new Vector2(curbWidth, worldSize), 0.065f);
                AddAndroidTerrainFollowingQuad(curbVertices, curbTriangles,
                    new Vector3(0f, 0f, roadCenter - roadWidth * 0.5f),
                    new Vector2(worldSize, curbWidth), 0.065f);
                AddAndroidTerrainFollowingQuad(curbVertices, curbTriangles,
                    new Vector3(0f, 0f, roadCenter + roadWidth * 0.5f),
                    new Vector2(worldSize, curbWidth), 0.065f);
            }

            CreateAndroidQuadBatch("AndroidLaneDashV", verticalVertices, verticalTriangles, lane);
            CreateAndroidQuadBatch("AndroidLaneDashH", horizontalVertices, horizontalTriangles, lane);
            CreateAndroidQuadBatch("AndroidCurbs", curbVertices, curbTriangles, curb);
        }

        private static bool IsInsideAndroidCrosswalkExclusion(float x, float z)
        {
            // Crosswalk bars own the full intersection approach. Suppress lane dashes
            // inside those approach boxes so two high-contrast meshes never overlap.
            for (int ix = 0; ix < 2; ix++)
            {
                float centerX = ix == 0 ? -9f : 15f;
                for (int iz = 0; iz < 2; iz++)
                {
                    float centerZ = iz == 0 ? -9f : 15f;
                    if (Mathf.Abs(x - centerX) <= 10.5f &&
                        Mathf.Abs(z - centerZ) <= 10.5f)
                        return true;
                }
            }
            return false;
        }

        private void BuildAndroidCrosswalks(float roadWidth)
        {
            Material crosswalkMaterial = MakeMaterial(
                "AndroidCrosswalk",
                new Color(0.72f, 0.72f, 0.67f));
            List<Vector3> vertices = new List<Vector3>(384);
            List<int> triangles = new List<int>(576);
            float[] intersectionCenters = { -9f, 15f };

            for (int ix = 0; ix < intersectionCenters.Length; ix++)
            {
                for (int iz = 0; iz < intersectionCenters.Length; iz++)
                {
                    float centerX = intersectionCenters[ix];
                    float centerZ = intersectionCenters[iz];
                    for (int side = -1; side <= 1; side += 2)
                    {
                        // Four broad, evenly spaced bars retain the zebra-crossing
                        // read while avoiding the dense thin pattern that shimmers at distance.
                        for (int stripe = 0; stripe < 4; stripe++)
                        {
                            float offset = roadWidth * 0.5f + 1.45f + stripe * 1.05f;
                            AddAndroidTerrainFollowingQuad(
                                vertices, triangles,
                                new Vector3(centerX, 0f, centerZ + side * offset),
                                new Vector2(roadWidth * 0.76f, 0.48f), 0.075f);
                            AddAndroidTerrainFollowingQuad(
                                vertices, triangles,
                                new Vector3(centerX + side * offset, 0f, centerZ),
                                new Vector2(0.48f, roadWidth * 0.76f), 0.076f);
                        }
                    }
                }
            }

            CreateAndroidQuadBatch("AndroidCrosswalks", vertices, triangles, crosswalkMaterial);
        }

        private static void AddAndroidQuad(List<Vector3> vertices, List<int> triangles, Vector3 center, Vector2 size)
        {
            int start = vertices.Count;
            float hx = size.x * 0.5f;
            float hz = size.y * 0.5f;
            vertices.Add(center + new Vector3(-hx, 0f, -hz));
            vertices.Add(center + new Vector3(hx, 0f, -hz));
            vertices.Add(center + new Vector3(hx, 0f, hz));
            vertices.Add(center + new Vector3(-hx, 0f, hz));
            triangles.Add(start + 0);
            triangles.Add(start + 2);
            triangles.Add(start + 1);
            triangles.Add(start + 0);
            triangles.Add(start + 3);
            triangles.Add(start + 2);
        }

        private static void ApplyRuntimeMaterialTint(Material material, Color tint)
        {
            if (material == null) return;
            if (material.HasProperty("_Color")) material.SetColor("_Color", tint);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", tint);
            material.color = tint;
        }

        private static Texture2D cachedStageOneAsphaltTexture;
        private static Texture2D cachedStageOneFacadeTexture;
        private static Texture2D cachedStageOneSidewalkTexture;
        private static Texture2D cachedStageOneGrassTexture;
        private static Texture2D cachedStageOneRoofTexture;
        private static Material cachedStageOneGroundMaterial;
        private static Material cachedStageOneSidewalkMaterial;
        private static Material cachedStageOneRoofMaterial;
        private static readonly Dictionary<int, Material> stageOneFacadeMaterialCache =
            new Dictionary<int, Material>();

        // Sums of integer-frequency waves form continuous periodic fields. They
        // produce deterministic, seam-safe texture detail without importing a
        // heavyweight texture package or allocating noise buffers at runtime.
        private static float StageOnePeriodicNoise(float u, float v, float phase)
        {
            const float tau = Mathf.PI * 2f;
            float broad = Mathf.Sin(tau * (u * 3f + v * 2f) + phase) *
                          Mathf.Cos(tau * (u * 2f - v * 5f) + phase * 1.71f);
            float medium = Mathf.Sin(tau * (u * 13f - v * 9f) + phase * 2.13f) *
                           Mathf.Cos(tau * (u * 7f + v * 17f) + phase * 0.73f);
            float fine = Mathf.Sin(tau * (u * 47f + v * 31f) + phase * 1.37f) *
                         Mathf.Cos(tau * (u * 29f - v * 53f) + phase * 2.41f);
            return broad * 0.48f + medium * 0.34f + fine * 0.18f;
        }

        private static Texture2D GetStageOneAsphaltTexture()
        {
            if (cachedStageOneAsphaltTexture != null)
                return cachedStageOneAsphaltTexture;

            Texture2D importedAsphalt = Resources.Load<Texture2D>(
                "StageOneAssets/Textures/Asphalt003_1K");
            if (importedAsphalt != null)
            {
                importedAsphalt.wrapMode = TextureWrapMode.Repeat;
                importedAsphalt.filterMode = FilterMode.Trilinear;
                importedAsphalt.anisoLevel = 8;
                cachedStageOneAsphaltTexture = importedAsphalt;
                return cachedStageOneAsphaltTexture;
            }

            const int size = 256;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGB24, true)
            {
                name = "PersiaWar_StageOne_AsphaltGrain_256",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8
            };

            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float broad = StageOnePeriodicNoise(u, v, 0.61f);
                    float aggregate = StageOnePeriodicNoise(u, v, 2.17f);
                    float grain = StageOnePeriodicNoise(u, v, 4.83f);
                    float fine = Mathf.Sin(Mathf.PI * 2f * (u * 113f + v * 79f) + 1.21f) *
                                 Mathf.Cos(Mathf.PI * 2f * (u * 67f - v * 127f) + 2.43f);
                    float value = Mathf.Clamp(0.385f + broad * 0.040f + aggregate * 0.035f +
                        grain * 0.024f + fine * 0.012f, 0.27f, 0.53f);
                    pixels[y * size + x] = new Color(value, value * 1.012f, value * 1.020f, 1f);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true, true);
            cachedStageOneAsphaltTexture = texture;
            return cachedStageOneAsphaltTexture;
        }

        private static Texture2D GetStageOneFacadeTexture()
        {
            if (cachedStageOneFacadeTexture != null)
                return cachedStageOneFacadeTexture;

            const int size = 256;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGB24, true)
            {
                name = "PersiaWar_StageOne_FacadePlaster_256",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float broad = StageOnePeriodicNoise(u, v, 1.27f);
                    float grain = StageOnePeriodicNoise(u, v, 3.46f);
                    float fine = Mathf.Sin(Mathf.PI * 2f * (u * 71f + v * 43f) + 0.8f) *
                                 Mathf.Cos(Mathf.PI * 2f * (u * 37f - v * 83f) + 2.0f);
                    float value = Mathf.Clamp(0.925f + broad * 0.025f + grain * 0.018f +
                        fine * 0.009f, 0.84f, 0.99f);
                    pixels[y * size + x] = new Color(value, value * 0.995f, value * 0.975f, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            cachedStageOneFacadeTexture = texture;
            return cachedStageOneFacadeTexture;
        }

        private static Texture2D GetStageOneSidewalkTexture()
        {
            if (cachedStageOneSidewalkTexture != null)
                return cachedStageOneSidewalkTexture;

            Texture2D importedConcrete = Resources.Load<Texture2D>("StageOneAssets/Textures/Concrete047A");
            if (importedConcrete != null)
            {
                importedConcrete.wrapMode = TextureWrapMode.Repeat;
                importedConcrete.filterMode = FilterMode.Trilinear;
                importedConcrete.anisoLevel = 4;
                cachedStageOneSidewalkTexture = importedConcrete;
                return cachedStageOneSidewalkTexture;
            }

            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGB24, true)
            {
                name = "PersiaWar_StageOne_ConcretePavement_128",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float broad = StageOnePeriodicNoise(u, v, 2.61f);
                    float grain = StageOnePeriodicNoise(u, v, 5.19f);
                    float value = Mathf.Clamp(0.88f + broad * 0.035f + grain * 0.025f, 0.76f, 0.96f);
                    pixels[y * size + x] = new Color(value, value * 0.995f, value * 0.97f, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            cachedStageOneSidewalkTexture = texture;
            return cachedStageOneSidewalkTexture;
        }

        private static Texture2D GetStageOneGrassTexture()
        {
            if (cachedStageOneGrassTexture != null)
                return cachedStageOneGrassTexture;

            Texture2D importedGrass = Resources.Load<Texture2D>("StageOneAssets/Textures/Grass001");
            if (importedGrass != null)
            {
                importedGrass.wrapMode = TextureWrapMode.Repeat;
                importedGrass.filterMode = FilterMode.Trilinear;
                importedGrass.anisoLevel = 4;
                cachedStageOneGrassTexture = importedGrass;
                return cachedStageOneGrassTexture;
            }

            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGB24, true)
            {
                name = "PersiaWar_StageOne_GrassVariation_128",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float broad = StageOnePeriodicNoise(u, v, 0.49f);
                    float detail = StageOnePeriodicNoise(u, v, 3.91f);
                    float fine = StageOnePeriodicNoise(u, v, 6.27f);
                    float value = Mathf.Clamp(0.91f + broad * 0.045f + detail * 0.025f +
                        fine * 0.015f, 0.79f, 0.99f);
                    pixels[y * size + x] = new Color(value, value * 1.025f, value * 0.91f, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            cachedStageOneGrassTexture = texture;
            return cachedStageOneGrassTexture;
        }

        private static Texture2D GetStageOneRoofTexture()
        {
            if (cachedStageOneRoofTexture != null)
                return cachedStageOneRoofTexture;

            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGB24, true)
            {
                name = "PersiaWar_StageOne_SlateRoofTiles_128",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                int row = Mathf.FloorToInt(v * 8f);
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float stagger = (row & 1) == 0 ? 0f : 0.5f;
                    float tileU = Mathf.Repeat(u * 8f + stagger, 1f);
                    float tileV = Mathf.Repeat(v * 8f, 1f);
                    float edge = Mathf.Min(Mathf.Min(tileU, 1f - tileU), Mathf.Min(tileV, 1f - tileV));
                    float grout = edge < 0.035f ? 0.60f : 1f;
                    float variation = StageOnePeriodicNoise(u, v, 1.83f) * 0.045f;
                    float value = Mathf.Clamp(0.90f * grout + variation, 0.52f, 0.98f);
                    pixels[y * size + x] = new Color(value * 0.96f, value * 0.98f, value, 1f);
                }
            }
            texture.SetPixels(pixels);
            texture.Apply(true, true);
            cachedStageOneRoofTexture = texture;
            return cachedStageOneRoofTexture;
        }

        private static Material ConfigureStageOneSurface(Material material, float metallic, float smoothness)
        {
            if (material == null)
                return null;
            if (material.HasProperty("_Metallic"))
                material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Glossiness"))
                material.SetFloat("_Glossiness", smoothness);
            return material;
        }

        private static Material GetStageOneGroundMaterial()
        {
            if (cachedStageOneGroundMaterial != null)
                return cachedStageOneGroundMaterial;
            // Retain the original authored Stage 1 grass base tint; the runtime
            // grade below still mutes the displayed green to match the established look.
            cachedStageOneGroundMaterial = RuntimeMaterialFactory.CreateTextured(
                "PW_StageOne_GrassGround", new Color(0.23f, 0.34f, 0.17f),
                GetStageOneGrassTexture(), 22f);
            if (cachedStageOneGroundMaterial == null)
                cachedStageOneGroundMaterial = RuntimeMaterialFactory.Create(
                    "PW_StageOne_GrassGroundFallback", new Color(0.23f, 0.34f, 0.17f));
            return ConfigureStageOneSurface(cachedStageOneGroundMaterial, 0f, 0.06f);
        }

        private static Material GetStageOneSidewalkMaterial()
        {
            if (cachedStageOneSidewalkMaterial != null)
                return cachedStageOneSidewalkMaterial;
            cachedStageOneSidewalkMaterial = RuntimeMaterialFactory.CreateTextured(
                "PW_StageOne_ConcreteSidewalk", new Color(0.43f, 0.42f, 0.39f),
                GetStageOneSidewalkTexture(), 1f);
            if (cachedStageOneSidewalkMaterial == null)
                cachedStageOneSidewalkMaterial = RuntimeMaterialFactory.Create(
                    "PW_StageOne_ConcreteSidewalkFallback", new Color(0.43f, 0.42f, 0.39f));
            return ConfigureStageOneSurface(cachedStageOneSidewalkMaterial, 0f, 0.08f);
        }

        private static Material GetStageOneRoofMaterial()
        {
            if (cachedStageOneRoofMaterial != null)
                return cachedStageOneRoofMaterial;
            cachedStageOneRoofMaterial = RuntimeMaterialFactory.CreateTextured(
                "PW_StageOne_SlateRoof", new Color(0.095f, 0.115f, 0.145f),
                GetStageOneRoofTexture(), 0.42f);
            if (cachedStageOneRoofMaterial == null)
                cachedStageOneRoofMaterial = RuntimeMaterialFactory.Create(
                    "PW_StageOne_SlateRoofFallback", new Color(0.095f, 0.115f, 0.145f));
            return ConfigureStageOneSurface(cachedStageOneRoofMaterial, 0.12f, 0.28f);
        }

        private static Material GetStageOneFacadeMaterial(int paletteIndex, Color tint)
        {
            if (stageOneFacadeMaterialCache.TryGetValue(paletteIndex, out Material cached) && cached != null)
                return cached;
            Material material = RuntimeMaterialFactory.CreateTextured(
                "PW_StageOne_Facade_" + paletteIndex, tint, GetStageOneFacadeTexture(), 0.48f);
            if (material == null)
                material = RuntimeMaterialFactory.Create("PW_StageOne_FacadeFallback_" + paletteIndex, tint);
            material = ConfigureStageOneSurface(material, 0f, 0.12f);
            stageOneFacadeMaterialCache[paletteIndex] = material;
            return material;
        }

        private GameObject CreateAndroidQuadBatch(string objectName, List<Vector3> vertices, List<int> triangles, Material material)
        {
            if (vertices == null || vertices.Count == 0)
                return null;

            GameObject obj = new GameObject(objectName);
            obj.transform.SetParent(worldRoot, true);
            obj.transform.position = Vector3.zero;

            Mesh mesh = new Mesh { name = objectName + "Mesh" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0, true);
            if (!stageTwoRequested &&
                (objectName == "AndroidRoadGrid" ||
                 objectName == "AndroidSecondaryAlleys" ||
                 objectName == "AndroidSidewalkGrid"))
            {
                Vector2[] surfaceUvs = new Vector2[vertices.Count];
                float uvScale = objectName == "AndroidSidewalkGrid" ? 0.22f : 0.28f;
                for (int i = 0; i < vertices.Count; i++)
                    surfaceUvs[i] = new Vector2(vertices[i].x * uvScale, vertices[i].z * uvScale);
                mesh.uv = surfaceUvs;
            }
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);

            MeshFilter filter = obj.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (stageTwoRequested)
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
            return obj;
        }

        private void AddAndroidOrientedTerrainPath(
            List<Vector3> vertices,
            List<int> triangles,
            Vector3 start,
            Vector3 end,
            float width,
            float heightOffset)
        {
            Vector2 delta = new Vector2(end.x - start.x, end.z - start.z);
            float length = delta.magnitude;
            if (length < 0.1f || width <= 0f)
                return;

            Vector2 perpendicular = new Vector2(-delta.y, delta.x) / length * (width * 0.5f);
            int segments = Mathf.Max(1, Mathf.CeilToInt(length / 4f));
            int baseVertex = vertices.Count;

            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float x = Mathf.Lerp(start.x, end.x, t);
                float z = Mathf.Lerp(start.z, end.z, t);

                float leftX = x + perpendicular.x;
                float leftZ = z + perpendicular.y;
                float rightX = x - perpendicular.x;
                float rightZ = z - perpendicular.y;
                vertices.Add(new Vector3(leftX,
                    CalculateAndroidTerrainHeight(leftX, leftZ) + heightOffset, leftZ));
                vertices.Add(new Vector3(rightX,
                    CalculateAndroidTerrainHeight(rightX, rightZ) + heightOffset, rightZ));
            }

            // Each lane segment is a non-overlapping strip. Adjacent strips meet at
            // endpoints instead of using wide overlapping axis-aligned rectangles,
            // preventing the black z-fighting bands on the village ground.
            for (int i = 0; i < segments; i++)
            {
                int leftA = baseVertex + i * 2;
                int rightA = leftA + 1;
                int leftB = leftA + 2;
                int rightB = leftA + 3;
                triangles.Add(leftA);
                triangles.Add(leftB);
                triangles.Add(rightA);
                triangles.Add(rightA);
                triangles.Add(leftB);
                triangles.Add(rightB);
            }
        }

        private void BuildAndroidVillagePaths()
        {
            // Stage-two paths are deliberately irregular, with short connectors and
            // wider clearings rather than the first-stage straight road grid.
            androidStageTwoMapRoadStarts.Clear();
            androidStageTwoMapRoadEnds.Clear();
            androidStageTwoMapRoadWidths.Clear();
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            Vector3[] pathCenters =
            {
                new Vector3(-78f, 0f, -58f), new Vector3(-56f, 0f, -46f),
                new Vector3(-34f, 0f, -28f), new Vector3(-10f, 0f, -8f),
                new Vector3(14f, 0f, 12f), new Vector3(36f, 0f, 34f),
                new Vector3(58f, 0f, 52f), new Vector3(78f, 0f, 68f)
            };
            for (int i = 0; i < pathCenters.Length - 1; i++)
            {
                Vector3 a = pathCenters[i];
                Vector3 b = pathCenters[i + 1];
                androidStageTwoMapRoadStarts.Add(a);
                androidStageTwoMapRoadEnds.Add(b);
                androidStageTwoMapRoadWidths.Add(6.2f);
                AddAndroidOrientedTerrainPath(vertices, triangles, a, b, 6.2f, 0.045f);
            }

            // Two cross-lanes link house clusters and leave playable open courtyards.
            Vector3[] crossCenters =
            {
                new Vector3(-58f, 0f, 8f), new Vector3(-30f, 0f, 18f),
                new Vector3(0f, 0f, 30f), new Vector3(28f, 0f, 38f),
                new Vector3(54f, 0f, 42f)
            };
            for (int i = 0; i < crossCenters.Length - 1; i++)
            {
                Vector3 a = crossCenters[i];
                Vector3 b = crossCenters[i + 1];
                androidStageTwoMapRoadStarts.Add(a);
                androidStageTwoMapRoadEnds.Add(b);
                androidStageTwoMapRoadWidths.Add(5.2f);
                AddAndroidOrientedTerrainPath(vertices, triangles, a, b, 5.2f, 0.047f);
            }

            CreateAndroidQuadBatch("StageTwoVillageDirtLanes", vertices, triangles,
                MakeStageTwoLitMaterial("VillageDirtPath", new Color(0.66f, 0.55f, 0.39f)));
        }

        private IEnumerator BuildAndroidVillagePresentationRoutine()
        {
            androidBoxBatches.Clear();
            androidBuildingCenters.Clear();
            androidBuildingHalfExtents.Clear();
            androidStageTwoMapGardenCenters.Clear();
            androidStageTwoMapGardenSizes.Clear();
            androidStageTwoMapFieldCenters.Clear();
            androidStageTwoMapFieldSizes.Clear();
            androidStageTwoMapTreePositions.Clear();

            // The village is denser than the first pass. Homes form connected clusters,
            // but each plot uses a different courtyard plan and house placement.
            Vector2[] plots =
            {
                new Vector2(-72f, -68f), new Vector2(-57f, -68f), new Vector2(-72f, -52f), new Vector2(-57f, -52f),
                new Vector2(-27f, -68f), new Vector2(-12f, -68f), new Vector2(-27f, -52f), new Vector2(-12f, -52f),
                new Vector2(25f, -70f), new Vector2(40f, -70f), new Vector2(55f, -55f), new Vector2(70f, -55f),
                new Vector2(-70f, -8f), new Vector2(-55f, -8f), new Vector2(-40f, 5f),
                new Vector2(-12f, -5f), new Vector2(4f, -5f), new Vector2(20f, 8f), new Vector2(36f, 8f),
                new Vector2(62f, 8f), new Vector2(76f, 22f),
                new Vector2(-62f, 54f), new Vector2(-47f, 69f), new Vector2(-5f, 60f),
                new Vector2(12f, 74f), new Vector2(48f, 60f), new Vector2(64f, 74f)
            };

            Material[] wallMaterials =
            {
                MakeStageTwoLitMaterial("VillageCourtyardWall_Sand", new Color(0.62f, 0.47f, 0.32f)),
                MakeStageTwoLitMaterial("VillageCourtyardWall_LightAdobe", new Color(0.70f, 0.54f, 0.38f)),
                MakeStageTwoLitMaterial("VillageCourtyardWall_DarkAdobe", new Color(0.53f, 0.39f, 0.27f))
            };
            Material gateMaterial = MakeStageTwoLitMaterial("VillageWoodGate", new Color(0.22f, 0.13f, 0.07f));
            Material gardenMaterial = MakeStageTwoLitMaterial("VillageGardenGreen", new Color(0.19f, 0.39f, 0.13f));
            Material hedgeMaterial = MakeStageTwoLitMaterial("VillageDenseBoxwood", new Color(0.12f, 0.29f, 0.10f));
            Material bareSoilMaterial = MakeStageTwoLitMaterial("VillageGardenSoil", new Color(0.48f, 0.38f, 0.25f));

            int windcatchers = 0;
            for (int i = 0; i < plots.Length; i++)
            {
                System.Exception plotError = null;
                try
                {
                StartupCheckpoint.Set("StageTwoVillagePlot_" + (i + 1) + "_Started");
                Vector2 p = plots[i];
                if (stageTwoLayoutVariant == 1) p.x = -p.x;
                else if (stageTwoLayoutVariant == 2) { float ox = p.x; p.x = p.y; p.y = -ox; }
                Vector3 plot = new Vector3(p.x + Mathf.Sin((i + 1) * 4.17f) * 0.8f, 0f,
                    p.y + Mathf.Cos((i + 1) * 2.93f) * 0.75f);

                // North of the screen (positive Z): the player meets the house first
                // and the private courtyard/garden is behind it. Southern plots open
                // into the courtyard first, as requested.
                bool northPlot = plot.z > 0f;
                int style = i % 4; // front yard, central garden, corner house, side garden
                float wallHeight = 1.42f + (i % 3) * 0.12f;
                float wallThickness = 0.38f;
                // Closely adjoining plots give the village a compact lived-in texture.
                float lotWidth = 12.8f;
                float lotDepth = 12.8f;
                Material adobeWall = wallMaterials[i % wallMaterials.Length];

                androidCurrentBuildingRoot = new GameObject("Building_VillageHouse_" + (i + 1)).transform;
                androidCurrentBuildingRoot.SetParent(worldRoot, true);

                // Every courtyard has its own planting bed and bare-soil patch.
                // The south-side houses put the garden toward the village center;
                // the north-side houses reverse that order so the house comes first.
                Vector3 house;
                float footprint;
                float depth;
                // Stage 1 gets a more varied skyline: a meaningful share of
                // two-storey homes, with the original compact village dimensions
                // retained for Stage 2.
                float houseHeight = stageTwoRequested
                    ? (i % 7 == 0 ? 6.0f : 5.1f)
                    : (i % 5 == 0 ? 5.8f : (i % 3 == 0 ? 4.8f : 4.0f));

                if (style == 1)
                {
                    // A real central-courtyard compound: two side wings and a rear
                    // wing form a U around a garden, instead of a single box beside it.
                    const float wingWidth = 4.4f;
                    const float wingDepth = 7.4f;
                    const float wingOffsetX = 4.25f;
                    Vector3 leftWing = plot + new Vector3(-wingOffsetX, 0f, 0f);
                    Vector3 rightWing = plot + new Vector3(wingOffsetX, 0f, 0f);
                    // Gate entry is on the south side for every plot; the rear wing
                    // always sits north of the courtyard so it cannot seal the entrance.
                    Vector3 rearWing = plot + new Vector3(0f, 0f, 4.15f);

                    androidBuildingCenters.Add(leftWing);
                    androidBuildingHalfExtents.Add(new Vector2(wingWidth * 0.5f, wingDepth * 0.5f));
                    CreateAndroidBuilding(leftWing, wingWidth, houseHeight, wingDepth,
                        i * 3, false, false, false);

                    androidBuildingCenters.Add(rightWing);
                    androidBuildingHalfExtents.Add(new Vector2(wingWidth * 0.5f, wingDepth * 0.5f));
                    CreateAndroidBuilding(rightWing, wingWidth, houseHeight, wingDepth,
                        i * 3 + 1, false, false, false);

                    footprint = 4.6f;
                    depth = 3.0f;
                    house = rearWing;
                    androidBuildingCenters.Add(rearWing);
                    androidBuildingHalfExtents.Add(new Vector2(footprint * 0.5f, depth * 0.5f));
                    CreateAndroidBuilding(rearWing, footprint, houseHeight, depth,
                        i * 3 + 2, false, false, false);
                }
                else
                {
                    if (style == 0)
                    {
                        house = plot + new Vector3(0f, 0f, northPlot ? -2.35f : 2.35f);
                        footprint = stageTwoRequested ? 8.0f + (i % 3) * 0.28f : 6.8f + (i % 3) * 0.32f;
                        depth = stageTwoRequested ? 6.0f + (i % 2) * 0.35f : 4.9f + (i % 2) * 0.38f;
                    }
                    else if (style == 2)
                    {
                        // Corner plot: offset house leaves an L-shaped yard.
                        house = plot + new Vector3(-2.25f, 0f, northPlot ? -2.55f : 2.55f);
                        footprint = stageTwoRequested ? 7.1f : 5.9f;
                        depth = stageTwoRequested ? 6.3f : 5.3f;
                    }
                    else
                    {
                        // Long side-facing house with a garden strip along one edge.
                        house = plot + new Vector3(0f, 0f, northPlot ? -2.35f : 2.35f);
                        footprint = stageTwoRequested ? 8.2f : 7.2f;
                        depth = stageTwoRequested ? 6.1f : 5.1f;
                    }

                    androidBuildingCenters.Add(house);
                    androidBuildingHalfExtents.Add(new Vector2(footprint * 0.5f, depth * 0.5f));
                    CreateAndroidBuilding(house, footprint, houseHeight, depth, i,
                        false,
                        stageTwoRequested ? i % 3 == 0 : i % 4 == 2,
                        !stageTwoRequested && i % 9 == 4);
                }

                if (i == 0 || i == 13 || i == 24)
                {
                    CreateAndroidVillageWindcatcher(house, footprint, houseHeight, depth, i);
                    windcatchers++;
                }

                // Fully close every yard on three sides and add a single real gate
                // opening on the side facing the village lane. This also applies to
                // central-garden plots; none of them should have wide, unexplained gaps.
                float left = -lotWidth * 0.5f + wallThickness * 0.5f;
                float right = lotWidth * 0.5f - wallThickness * 0.5f;
                float gateZ = -lotDepth * 0.5f;
                float backZ = lotDepth * 0.5f;
                const float gateOpening = 2.6f;
                float gateSideWidth = Mathf.Max(0.5f, (lotWidth - gateOpening) * 0.5f);

                CreateAndroidBox("VillageCourtyardLeftWall",
                    plot + new Vector3(left, wallHeight * 0.5f, 0f),
                    new Vector3(wallThickness, wallHeight, lotDepth), adobeWall, true);
                CreateAndroidBox("VillageCourtyardRightWall",
                    plot + new Vector3(right, wallHeight * 0.5f, 0f),
                    new Vector3(wallThickness, wallHeight, lotDepth), adobeWall, true);
                CreateAndroidBox("VillageCourtyardBackWall",
                    plot + new Vector3(0f, wallHeight * 0.5f, backZ),
                    new Vector3(lotWidth, wallHeight, wallThickness), adobeWall, true);
                CreateAndroidBox("VillageCourtyardGateSideLeft",
                    plot + new Vector3(-(gateOpening * 0.5f + gateSideWidth * 0.5f),
                        wallHeight * 0.5f, gateZ),
                    new Vector3(gateSideWidth, wallHeight, wallThickness), adobeWall, true);
                CreateAndroidBox("VillageCourtyardGateSideRight",
                    plot + new Vector3(gateOpening * 0.5f + gateSideWidth * 0.5f,
                        wallHeight * 0.5f, gateZ),
                    new Vector3(gateSideWidth, wallHeight, wallThickness), adobeWall, true);
                // Gate panels are hinged open to the sides, leaving the full
                // central opening visually and physically traversable.
                GameObject leftGateLeaf = CreateAndroidBox("VillageWoodGate_LeftOpen",
                    plot + new Vector3(-gateOpening * 0.5f + 0.18f, wallHeight * 0.46f, gateZ + 0.22f),
                    new Vector3(0.82f, wallHeight * 0.92f, 0.14f), gateMaterial, false);
                leftGateLeaf.transform.rotation = Quaternion.Euler(0f, -72f, 0f);
                GameObject rightGateLeaf = CreateAndroidBox("VillageWoodGate_RightOpen",
                    plot + new Vector3(gateOpening * 0.5f - 0.18f, wallHeight * 0.46f, gateZ + 0.22f),
                    new Vector3(0.82f, wallHeight * 0.92f, 0.14f), gateMaterial, false);
                rightGateLeaf.transform.rotation = Quaternion.Euler(0f, 72f, 0f);

                // Larger planted beds increase green coverage inside the yards while
                // the open lanes and surrounding terrain keep their dry-earth palette.
                float gardenX = style == 1 ? 0f : (style == 2 ? 2.8f : (i % 2 == 0 ? -2.2f : 2.2f));
                float gardenZ = style == 1 ? 0f : (northPlot ? 4.0f : -4.0f);
                Vector3 gardenCenter = plot + new Vector3(gardenX, 0.10f, gardenZ);
                Vector3 gardenSize = new Vector3(style == 1 ? 5.8f : 5.0f, 0.16f,
                    style == 2 ? 4.0f : 3.8f);
                androidStageTwoMapGardenCenters.Add(gardenCenter);
                androidStageTwoMapGardenSizes.Add(gardenSize);
                QueueAndroidBox("VillageGardenBed", gardenCenter, gardenSize, gardenMaterial);
                QueueAndroidBox("VillageBareSoilBed", plot + new Vector3(-gardenX * 0.55f, 0.055f, gardenZ * 0.55f),
                    new Vector3(2.2f, 0.09f, 2.4f), bareSoilMaterial);

                // Boxwood hedges partition shared yards and village lanes without sealing paths.
                if (i % 2 == 0)
                {
                    float hedgeZ = 0.8f;
                    QueueAndroidBox("VillageBoxwoodDivider", plot + new Vector3(0f, 0.42f, hedgeZ),
                        new Vector3(4.2f + (i % 3), 0.84f, 0.72f), hedgeMaterial);
                }
                if (i % 5 == 0)
                {
                    QueueAndroidBox("VillageBoxwoodDividerSide", plot + new Vector3(4.7f, 0.38f, 1.5f),
                        new Vector3(0.72f, 0.76f, 3.8f), hedgeMaterial);
                }

                // Complete this house's mesh batch under its own root so the existing
                // occlusion/fade logic can fade the actual obstructing house.
                FlushAndroidBoxBatches();
                androidCurrentBuildingRoot = null;
                }
                catch (System.Exception ex)
                {
                    plotError = ex;
                }

                if (plotError != null)
                {
                    MarkWorldBuildFailed(plotError);
                    yield break;
                }

                // Give Unity a render frame between courtyard plots so Android never
                // has to instantiate the complete village in a single frame.
                yield return null;
            }

            // Sparse garden trees and irregular green patches: the village is primarily
            // dirt, not a continuous green carpet. Keep doorways and central lanes clear.
            // The village stays predominantly dry earth but gains a much fuller
            // planted perimeter and field beds instead of only a few scattered green spots.
            Vector3[] trees =
            {
                new Vector3(-86f, 0f, -36f), new Vector3(-44f, 0f, -84f),
                new Vector3(-32f, 0f, -38f), new Vector3(7f, 0f, -43f),
                new Vector3(83f, 0f, -15f), new Vector3(-86f, 0f, 38f),
                new Vector3(-20f, 0f, 47f), new Vector3(44f, 0f, 53f),
                new Vector3(84f, 0f, 82f), new Vector3(43f, 0f, -1f),
                new Vector3(-96f, 0f, -78f), new Vector3(-5f, 0f, -94f),
                new Vector3(92f, 0f, -72f), new Vector3(-96f, 0f, -4f),
                new Vector3(-92f, 0f, 80f), new Vector3(-46f, 0f, 94f),
                new Vector3(12f, 0f, 96f), new Vector3(92f, 0f, 96f),
                new Vector3(93f, 0f, 34f), new Vector3(-42f, 0f, 30f),
                new Vector3(10f, 0f, 32f), new Vector3(48f, 0f, -92f)
            };
            int greenPatches = 0;
            for (int i = 0; i < trees.Length; i++)
            {
                Vector3 treePosition = trees[i];
                if (stageTwoLayoutVariant == 1) treePosition.x = -treePosition.x;
                else if (stageTwoLayoutVariant == 2) { float ox = treePosition.x; treePosition.x = treePosition.z; treePosition.z = -ox; }
                androidStageTwoMapTreePositions.Add(treePosition);
                CreateAndroidTree(treePosition, 2.0f + (i % 3) * 0.40f);

                Vector3 patchOffset = i % 2 == 0
                    ? new Vector3(2.8f, 0.07f, 1.9f)
                    : new Vector3(-2.6f, 0.07f, 2.1f);
                Vector3 patchSize = i % 2 == 0
                    ? new Vector3(7.2f, 0.12f, 4.8f)
                    : new Vector3(5.8f, 0.12f, 4.2f);
                Vector3 fieldCenter = treePosition + patchOffset;
                androidStageTwoMapFieldCenters.Add(fieldCenter);
                androidStageTwoMapFieldSizes.Add(patchSize);
                QueueAndroidBox("VillageFieldGreenPatch", fieldCenter, patchSize, gardenMaterial);
                greenPatches++;
                if (i % 5 == 0)
                {
                    Vector3 secondaryFieldCenter = treePosition + new Vector3(-2.4f, 0.055f, -2.8f);
                    Vector3 secondaryFieldSize = new Vector3(4.8f, 0.10f, 3.4f);
                    androidStageTwoMapFieldCenters.Add(secondaryFieldCenter);
                    androidStageTwoMapFieldSizes.Add(secondaryFieldSize);
                    QueueAndroidBox("VillageFieldGreenPatchSecondary",
                        secondaryFieldCenter, secondaryFieldSize, gardenMaterial);
                    greenPatches++;
                }
                yield return null;
            }
            FlushAndroidBoxBatches();
            Debug.Log("PERSIA_STAGE2: fuller Iranian village greenery built; houses=" + plots.Length +
                ", trees=" + trees.Length + ", grassPatches=" + greenPatches +
                ", windcatchers=" + windcatchers + ", courtyard plans=4");
        }

        private void BuildAndroidVillageVehicles()
        {
            // Park one vehicle beside every second residential plot (14 of 27 homes),
            // using the same plot coordinates and layout variant as the house builder.
            // Cars sit outside the side courtyard wall on a compacted-earth bay: they
            // are visibly next to the correct house, do not occupy the gate opening,
            // and keep the centre village lanes clear.
            Material[] paints =
            {
                MakeStageOneMobilePbrMaterial("VillageVehicleIvory", new Color(0.78f, 0.80f, 0.75f), 0.52f, 0.62f),
                MakeStageOneMobilePbrMaterial("VillageVehicleTeal", new Color(0.08f, 0.36f, 0.34f), 0.58f, 0.68f),
                MakeStageOneMobilePbrMaterial("VillageVehicleRust", new Color(0.58f, 0.19f, 0.11f), 0.62f, 0.64f),
                MakeStageOneMobilePbrMaterial("VillageVehicleSand", new Color(0.70f, 0.49f, 0.25f), 0.56f, 0.60f),
                MakeStageOneMobilePbrMaterial("VillageVehicleBlue", new Color(0.13f, 0.28f, 0.52f), 0.60f, 0.70f)
            };
            Material parking = MakeStageTwoLitMaterial("VillageParkingCompactedEarth", new Color(0.55f, 0.46f, 0.34f));
            Material line = MakeStageTwoLitMaterial("VillageParkingBayLine", new Color(0.86f, 0.76f, 0.57f));
            Vector2[] plots =
            {
                new Vector2(-72f, -68f), new Vector2(-57f, -68f), new Vector2(-72f, -52f), new Vector2(-57f, -52f),
                new Vector2(-27f, -68f), new Vector2(-12f, -68f), new Vector2(-27f, -52f), new Vector2(-12f, -52f),
                new Vector2(25f, -70f), new Vector2(40f, -70f), new Vector2(55f, -55f), new Vector2(70f, -55f),
                new Vector2(-70f, -8f), new Vector2(-55f, -8f), new Vector2(-40f, 5f),
                new Vector2(-12f, -5f), new Vector2(4f, -5f), new Vector2(20f, 8f), new Vector2(36f, 8f),
                new Vector2(62f, 8f), new Vector2(76f, 22f),
                new Vector2(-62f, 54f), new Vector2(-47f, 69f), new Vector2(-5f, 60f),
                new Vector2(12f, 74f), new Vector2(48f, 60f), new Vector2(64f, 74f)
            };

            int parkedCars = 0;
            for (int plotIndex = 0; plotIndex < plots.Length; plotIndex += 2)
            {
                Vector2 plotPoint = plots[plotIndex];
                if (stageTwoLayoutVariant == 1) plotPoint.x = -plotPoint.x;
                else if (stageTwoLayoutVariant == 2)
                {
                    float originalX = plotPoint.x;
                    plotPoint.x = plotPoint.y;
                    plotPoint.y = -originalX;
                }

                Vector3 plot = new Vector3(
                    plotPoint.x + Mathf.Sin((plotIndex + 1) * 4.17f) * 0.8f,
                    0f,
                    plotPoint.y + Mathf.Cos((plotIndex + 1) * 2.93f) * 0.75f);

                // Test either side of the current plot and progressively wider offsets.
                // Imported car GLBs can have different bounding-box conventions, so a
                // conservative clearance envelope prevents overlap with adjacent houses.
                float[] parkingOffsets = { 10.8f, 11.6f, 12.4f, 13.2f };
                float bestParkingScore = float.PositiveInfinity;
                float bestSideSign = 1f;
                float bestParkingOffset = parkingOffsets[0];
                for (int offsetIndex = 0; offsetIndex < parkingOffsets.Length; offsetIndex++)
                {
                    for (int sideIndex = 0; sideIndex < 2; sideIndex++)
                    {
                        float candidateSide = sideIndex == 0 ? 1f : -1f;
                        Vector3 candidate = plot + new Vector3(candidateSide * parkingOffsets[offsetIndex], 0f, 0f);
                        float overlapScore = ScoreVillageParkingOverlap(candidate, plots);
                        float score = overlapScore * 1000f +
                            (parkingOffsets[offsetIndex] - parkingOffsets[0]) * 0.05f;
                        if (score < bestParkingScore)
                        {
                            bestParkingScore = score;
                            bestSideSign = candidateSide;
                            bestParkingOffset = parkingOffsets[offsetIndex];
                        }
                    }
                }
                Vector3 p = plot + new Vector3(bestSideSign * bestParkingOffset, 0f, 0f);
                p.y = CalculateAndroidTerrainHeight(p.x, p.z) + 0.02f;
                StartupCheckpoint.Set("StageTwoVehicleParkingClearance_" + (plotIndex + 1));

                // The long side of the car follows the courtyard side wall, with a
                // clear gap from both the house footprint and the wall collider.
                CreateAndroidBox("VillageHouseSideParkingBay_" + (plotIndex + 1),
                    p + Vector3.down * 0.055f,
                    new Vector3(6.40f, 0.08f, 7.80f), parking, false);
                CreateAndroidBox("VillageParkingBayLineA_" + (plotIndex + 1),
                    p + Vector3.left * 2.90f + Vector3.up * 0.015f,
                    new Vector3(0.12f, 0.025f, 7.00f), line, false);
                CreateAndroidBox("VillageParkingBayLineB_" + (plotIndex + 1),
                    p + Vector3.right * 2.90f + Vector3.up * 0.015f,
                    new Vector3(0.12f, 0.025f, 7.00f), line, false);

                StartupCheckpoint.Set("StageTwoVehicleNearHouse_" + (plotIndex + 1) + "_Requested");
                CreateAndroidVehicle(p, paints[parkedCars % paints.Length], true, parkedCars % 5);
                parkedCars++;
            }

            StartupCheckpoint.Set("StageTwoVehicleHouseCoverage_" + parkedCars + "_of_" + plots.Length);
            Debug.Log("PERSIA_STAGE2: " + parkedCars + " detailed civilian vehicles parked beside " +
                parkedCars + " of " + plots.Length + " village house plots (at least half coverage).");
        }

        private float ScoreVillageParkingOverlap(Vector3 candidate, Vector2[] plots)
        {
            // Conservative square envelope: all residential plots and vehicle centres
            // use the same transform/layout jitter, independent of imported GLB bounds.
            const float lotHalfExtent = 6.4f;
            const float vehicleHalfExtent = 3.2f;
            const float safetyMargin = 0.85f;
            float minimumSeparation = lotHalfExtent + vehicleHalfExtent + safetyMargin;
            float overlapScore = 0f;

            for (int i = 0; i < plots.Length; i++)
            {
                Vector2 point = plots[i];
                if (stageTwoLayoutVariant == 1) point.x = -point.x;
                else if (stageTwoLayoutVariant == 2)
                {
                    float originalX = point.x;
                    point.x = point.y;
                    point.y = -originalX;
                }

                Vector3 lot = new Vector3(
                    point.x + Mathf.Sin((i + 1) * 4.17f) * 0.8f,
                    0f,
                    point.y + Mathf.Cos((i + 1) * 2.93f) * 0.75f);

                float overlapX = minimumSeparation - Mathf.Abs(candidate.x - lot.x);
                float overlapZ = minimumSeparation - Mathf.Abs(candidate.z - lot.z);
                if (overlapX > 0f && overlapZ > 0f)
                    overlapScore += overlapX * overlapZ;
            }

            return overlapScore;
        }

        private void CreateAndroidVillageWindcatcher(Vector3 house, float footprint, float bodyHeight, float depth, int index)
        {
            Material adobe = MakeStageTwoLitMaterial("VillageWindcatcherAdobe_" + index, new Color(0.68f, 0.52f, 0.35f));
            Material shadow = MakeStageTwoLitMaterial("VillageWindcatcherOpening_" + index, new Color(0.22f, 0.25f, 0.23f));
            float x = Mathf.Max(1.0f, footprint * 0.20f);
            float z = Mathf.Max(1.0f, depth * 0.20f);
            float h = 2.6f;
            Vector3 basePoint = house + Vector3.up * (bodyHeight + h * 0.5f + 0.12f) + Vector3.right * (footprint * 0.22f);
            QueueAndroidBox("PersianWindcatcherFront", basePoint + Vector3.forward * (z * 0.5f),
                new Vector3(x, h, 0.28f), adobe);
            QueueAndroidBox("PersianWindcatcherBack", basePoint - Vector3.forward * (z * 0.5f),
                new Vector3(x, h, 0.28f), adobe);
            QueueAndroidBox("PersianWindcatcherLeft", basePoint - Vector3.right * (x * 0.5f),
                new Vector3(0.28f, h, z), adobe);
            QueueAndroidBox("PersianWindcatcherRight", basePoint + Vector3.right * (x * 0.5f),
                new Vector3(0.28f, h, z), adobe);
            QueueAndroidBox("PersianWindcatcherDarkOpening",
                basePoint + Vector3.forward * 0.16f,
                new Vector3(x * 0.55f, h * 0.64f, 0.08f), shadow);
            QueueAndroidBox("PersianWindcatcherTopCap",
                basePoint + Vector3.up * (h * 0.5f),
                new Vector3(x + 0.35f, 0.22f, z + 0.35f), adobe);
        }

        private void CreateAndroidBuilding(
            Vector3 position,
            float footprint,
            float height,
            float depth,
            int buildingIndex,
            bool isWarehouse,
            bool isPitchedRoof,
            bool isVilla)
        {
            // Residential bodies are limited to one or two storeys. A pitched roof
            // adds roof height, not a third occupied floor.
            float bodyHeight = Mathf.Clamp(height, 3.2f, 6.5f);

            // Brighter, clean stylized-realism palette inspired by the free city
            // reference, while staying fully procedural and Android-light.
            Color[] palette = stageTwoRequested
                ? new Color[]
                {
                    new Color(0.82f, 0.70f, 0.54f), // warm limestone
                    new Color(0.25f, 0.58f, 0.58f), // turquoise plaster
                    new Color(0.75f, 0.34f, 0.23f), // terracotta
                    new Color(0.47f, 0.61f, 0.72f), // dusty lapis blue
                    new Color(0.69f, 0.72f, 0.54f)  // sage limewash
                }
                : new Color[]
                {
                    // Persian residential palette: warm lime plaster, glazed turquoise,
                    // sun-baked terracotta, muted lapis blue and olive-toned stone.
                    new Color(0.76f, 0.56f, 0.38f),
                    new Color(0.27f, 0.53f, 0.50f),
                    new Color(0.72f, 0.39f, 0.28f),
                    new Color(0.39f, 0.52f, 0.65f),
                    new Color(0.65f, 0.66f, 0.48f)
                };
            int paletteIndex = Mathf.Abs(Mathf.RoundToInt(position.x + position.z)) % palette.Length;
            Material facade = stageTwoRequested
                ? MakeStageTwoLitMaterial("CityFacade_" + paletteIndex, palette[paletteIndex])
                : GetStageOneFacadeMaterial(paletteIndex, palette[paletteIndex]);
            Material trim = stageTwoRequested ? MakeStageTwoLitMaterial("CityTrim_" + paletteIndex, Color.Lerp(palette[paletteIndex], Color.white, 0.28f)) : MakeMaterial("CityTrim_" + paletteIndex, Color.Lerp(palette[paletteIndex], Color.white, 0.28f));
            Material tileAccent = stageTwoRequested
                ? MakeStageTwoLitMaterial("VillagePersianTile_" + paletteIndex,
                    new Color(0.07f, 0.34f, 0.43f))
                : GetStageOneFacadeMaterial((paletteIndex + 2) % palette.Length,
                    palette[(paletteIndex + 2) % palette.Length]);
            Material goldAccent = stageTwoRequested
                ? MakeStageTwoLitMaterial("VillagePersianGold_" + paletteIndex,
                    new Color(0.78f, 0.57f, 0.25f))
                : trim;
            Material darkWindow = androidWindowMaterial != null
                ? androidWindowMaterial
                : (stageTwoRequested ? MakeStageTwoLitMaterial("CityGlass", new Color(0.09f, 0.20f, 0.25f)) : MakeMaterial("CityGlass", new Color(0.09f, 0.20f, 0.25f)));
            Material door = stageTwoRequested ? MakeStageTwoLitMaterial("CityDoor_" + paletteIndex, new Color(0.16f, 0.12f, 0.10f)) : MakeMaterial("CityDoor_" + paletteIndex, new Color(0.16f, 0.12f, 0.10f));
            Material rooftop = stageTwoRequested ? MakeStageTwoLitMaterial("RooftopEquipment_" + paletteIndex, new Color(0.31f, 0.33f, 0.34f)) : MakeMaterial("RooftopEquipment_" + paletteIndex, new Color(0.31f, 0.33f, 0.34f));
            Material planter = stageTwoRequested ? MakeStageTwoLitMaterial("Planter", new Color(0.25f, 0.20f, 0.13f)) : MakeMaterial("Planter", new Color(0.25f, 0.20f, 0.13f));
            Material hedge = stageTwoRequested ? MakeStageTwoLitMaterial("Hedge", new Color(0.18f, 0.42f, 0.18f)) : MakeMaterial("Hedge", new Color(0.18f, 0.42f, 0.18f));

            float doorWidth = isWarehouse
                ? Mathf.Min(3.4f, footprint * 0.32f)
                : (stageTwoRequested
                    ? Mathf.Min(1.90f, footprint * 0.30f)
                    : Mathf.Min(2.80f, footprint * 0.42f));
            // Stage 1's rescue house needs a genuinely traversable doorway on
            // touch controls; keep the rendered opening and matching wall colliders
            // in sync by passing these dimensions to both existing build paths.
            float doorHeight = isWarehouse ? 2.35f : (stageTwoRequested ? 2.15f : 2.65f);
            if (stageTwoRequested)
            {
                // Stage two uses one collider + one renderer for each physical wall
                // section. The camera can fade only the wall actually between it and
                // the player; the roof and rest of the house stay opaque.
                CreateAndroidBuildingFacadeParts(position, footprint, bodyHeight, depth,
                    doorWidth, doorHeight, facade);
            }
            else
            {
                // Keep stage one's original batched facade/collider path unchanged.
                QueueAndroidBuildingFacade(position, footprint, bodyHeight, depth, doorWidth, doorHeight, facade);
                float collisionHeight = bodyHeight + (isPitchedRoof ? 1.6f : 0.65f);
                CreateAndroidBuildingColliders(
                    position, footprint, depth, collisionHeight, doorWidth, doorHeight);
            }

            if (isPitchedRoof)
            {
                CreateAndroidPitchedRoof(position, footprint, bodyHeight, depth, buildingIndex);
            }
            else
            {
                if (stageTwoRequested)
                    CreateAndroidBox(
                        "VillageFadeableFlatRoof",
                        position + Vector3.up * (bodyHeight + 0.22f),
                        new Vector3(footprint + 0.55f, 0.45f, depth + 0.55f),
                        trim, true);
                else
                    QueueAndroidBox(
                        "CityRoof",
                        position + Vector3.up * (bodyHeight + 0.22f),
                        new Vector3(footprint + 0.55f, 0.45f, depth + 0.55f),
                        trim);
            }

            int facadeBandCount = bodyHeight >= 5.0f && !isWarehouse ? 2 : 1;
            for (int row = 0; row < facadeBandCount; row++)
            {
                float y = row == 0 ? 0.30f : 3.15f;
                if (y >= bodyHeight - 0.15f) continue;
                QueueAndroidBox(
                    "FacadeBand",
                    position + new Vector3(0f, y, -depth * 0.515f),
                    new Vector3(footprint * 0.92f, 0.13f, 0.10f),
                    trim);
            }

            int columns = isWarehouse
                ? Mathf.Clamp(Mathf.FloorToInt(footprint / 2.6f), 3, 4)
                : Mathf.Clamp(Mathf.FloorToInt(footprint / 2.5f), 2, 4);
            float spacing = footprint / (columns + 1);
            int windowRows = isWarehouse ? 1 : (bodyHeight >= 5.0f ? 2 : 1);
            for (int row = 0; row < windowRows; row++)
            {
                float y = isWarehouse
                    ? bodyHeight * 0.54f
                    : (windowRows == 1 ? 1.65f : 1.65f + row * 2.65f);
                for (int col = 0; col < columns; col++)
                {
                    float x = -footprint * 0.5f + spacing * (col + 1);
                    float windowWidth = Mathf.Min(1.15f, spacing * 0.48f);
                    QueueAndroidBox(
                        "Window",
                        position + new Vector3(x, y, -depth * 0.522f),
                        new Vector3(windowWidth, 0.72f, 0.11f),
                        darkWindow);

                    if (!stageTwoRequested)
                    {
                        float frameZ = -depth * 0.555f;
                        QueueAndroidBox("CityWindowFrame_Left",
                            position + new Vector3(x - windowWidth * 0.5f - 0.045f, y, frameZ),
                            new Vector3(0.09f, 0.84f, 0.13f), trim);
                        QueueAndroidBox("CityWindowFrame_Right",
                            position + new Vector3(x + windowWidth * 0.5f + 0.045f, y, frameZ),
                            new Vector3(0.09f, 0.84f, 0.13f), trim);
                        QueueAndroidBox("CityWindowFrame_Top",
                            position + new Vector3(x, y + 0.42f, frameZ),
                            new Vector3(windowWidth + 0.18f, 0.09f, 0.13f), trim);
                        QueueAndroidBox("CityWindowMullion",
                            position + new Vector3(x, y, frameZ - 0.008f),
                            new Vector3(0.045f, 0.72f, 0.135f), rooftop);
                    }

                    QueueAndroidBox(
                        "WindowSill",
                        position + new Vector3(x, y - 0.46f, -depth * 0.53f),
                        new Vector3(Mathf.Min(1.32f, spacing * 0.56f), 0.10f, 0.16f),
                        trim);

                    if (stageTwoRequested && !isWarehouse)
                    {
                        float tileFrameZ = -depth * 0.565f;
                        float tileFrameWidth = windowWidth + 0.20f;
                        QueueAndroidBox("VillagePersianWindowFrame_Left",
                            position + new Vector3(x - tileFrameWidth * 0.5f, y, tileFrameZ),
                            new Vector3(0.10f, 0.88f, 0.14f), tileAccent);
                        QueueAndroidBox("VillagePersianWindowFrame_Right",
                            position + new Vector3(x + tileFrameWidth * 0.5f, y, tileFrameZ),
                            new Vector3(0.10f, 0.88f, 0.14f), tileAccent);
                        QueueAndroidBox("VillagePersianWindowFrame_Top",
                            position + new Vector3(x, y + 0.44f, tileFrameZ),
                            new Vector3(tileFrameWidth, 0.10f, 0.14f), goldAccent);
                        QueueAndroidBox("VillagePersianWindowAwning",
                            position + new Vector3(x, y + 0.56f, -depth * 0.62f),
                            new Vector3(windowWidth + 0.34f, 0.10f, 0.34f), tileAccent);
                        QueueAndroidBox("VillagePersianWindowLattice_V",
                            position + new Vector3(x, y, tileFrameZ - 0.025f),
                            new Vector3(0.055f, 0.66f, 0.05f), goldAccent);
                        QueueAndroidBox("VillagePersianWindowLattice_H",
                            position + new Vector3(x, y, tileFrameZ - 0.030f),
                            new Vector3(windowWidth * 0.78f, 0.055f, 0.05f), goldAccent);
                    }

                    if (!stageTwoRequested && !isWarehouse && row == 0)
                    {
                        // Shallow turquoise awnings and dark brackets give residential
                        // windows a stronger silhouette and stop the facades reading flat.
                        QueueAndroidBox("CityWindowAwning",
                            position + new Vector3(x, y + 0.54f, -depth * 0.62f),
                            new Vector3(windowWidth + 0.28f, 0.10f, 0.34f), tileAccent);
                        QueueAndroidBox("CityWindowAwningBracket_Left",
                            position + new Vector3(x - windowWidth * 0.40f, y + 0.42f, -depth * 0.60f),
                            new Vector3(0.06f, 0.16f, 0.24f), rooftop);
                        QueueAndroidBox("CityWindowAwningBracket_Right",
                            position + new Vector3(x + windowWidth * 0.40f, y + 0.42f, -depth * 0.60f),
                            new Vector3(0.06f, 0.16f, 0.24f), rooftop);
                    }
                }
            }

            if (!stageTwoRequested)
            {
                float frontZ = -depth * 0.555f;
                float cornerX = footprint * 0.5f - 0.10f;
                QueueAndroidBox("CityFacadeCorner_Left",
                    position + new Vector3(-cornerX, bodyHeight * 0.5f, frontZ),
                    new Vector3(0.20f, bodyHeight, 0.16f), trim);
                QueueAndroidBox("CityFacadeCorner_Right",
                    position + new Vector3(cornerX, bodyHeight * 0.5f, frontZ),
                    new Vector3(0.20f, bodyHeight, 0.16f), trim);
                QueueAndroidBox("CityFacadeCornice",
                    position + new Vector3(0f, bodyHeight - 0.12f, frontZ),
                    new Vector3(footprint + 0.18f, 0.16f, 0.20f), trim);

                // Persian tile pilasters break up the large flat plaster panels.
                // They are batched with the existing facade mesh and add no colliders.
                float tileX = footprint * 0.34f;
                QueueAndroidBox("PersianFacadeTile_Left",
                    position + new Vector3(-tileX, bodyHeight * 0.52f, frontZ - 0.035f),
                    new Vector3(0.18f, Mathf.Max(1.6f, bodyHeight - 0.85f), 0.12f), tileAccent);
                QueueAndroidBox("PersianFacadeTile_Right",
                    position + new Vector3(tileX, bodyHeight * 0.52f, frontZ - 0.035f),
                    new Vector3(0.18f, Mathf.Max(1.6f, bodyHeight - 0.85f), 0.12f), tileAccent);

                int sideWindows = bodyHeight >= 5f ? 2 : 1;
                for (int sideWindow = 0; sideWindow < sideWindows; sideWindow++)
                {
                    float sideZ = sideWindows == 1
                        ? 0f
                        : Mathf.Lerp(-depth * 0.22f, depth * 0.22f, sideWindow);
                    float sideY = bodyHeight >= 5f && sideWindow == 1 ? 4.15f : 1.65f;
                    float sideX = footprint * 0.5f + 0.055f;
                    float sideWindowDepth = Mathf.Min(0.92f, depth * 0.22f);
                    QueueAndroidBox("CitySideWindow",
                        position + new Vector3(sideX, sideY, sideZ),
                        new Vector3(0.11f, 0.78f, sideWindowDepth), darkWindow);
                    QueueAndroidBox("CitySideWindowFrame_Top",
                        position + new Vector3(sideX + 0.012f, sideY + 0.43f, sideZ),
                        new Vector3(0.14f, 0.09f, sideWindowDepth + 0.16f), trim);
                    QueueAndroidBox("CitySideWindowFrame_Bottom",
                        position + new Vector3(sideX + 0.012f, sideY - 0.43f, sideZ),
                        new Vector3(0.14f, 0.09f, sideWindowDepth + 0.16f), trim);
                    QueueAndroidBox("CitySideWindowFrame_Left",
                        position + new Vector3(sideX + 0.012f, sideY, sideZ - sideWindowDepth * 0.5f - 0.045f),
                        new Vector3(0.14f, 0.78f, 0.09f), trim);
                    QueueAndroidBox("CitySideWindowFrame_Right",
                        position + new Vector3(sideX + 0.012f, sideY, sideZ + sideWindowDepth * 0.5f + 0.045f),
                        new Vector3(0.14f, 0.78f, 0.09f), trim);
                }

                QueueAndroidBox("CityDoorFrame_Left",
                    position + new Vector3(-doorWidth * 0.5f - 0.075f, doorHeight * 0.5f, frontZ - 0.025f),
                    new Vector3(0.15f, doorHeight, 0.18f), trim);
                QueueAndroidBox("CityDoorFrame_Right",
                    position + new Vector3(doorWidth * 0.5f + 0.075f, doorHeight * 0.5f, frontZ - 0.025f),
                    new Vector3(0.15f, doorHeight, 0.18f), trim);
                QueueAndroidBox("CityDoorFrame_Header",
                    position + new Vector3(0f, doorHeight + 0.075f, frontZ - 0.025f),
                    new Vector3(doorWidth + 0.30f, 0.15f, 0.18f), trim);
                QueueAndroidBox("CityDoorThreshold",
                    position + new Vector3(0f, 0.06f, frontZ - 0.10f),
                    new Vector3(doorWidth + 0.18f, 0.12f, 0.30f), rooftop);
                if (!isWarehouse)
                {
                    float lanternX = doorWidth * 0.5f + 0.42f;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        QueueAndroidBox("CityEntryLanternMount",
                            position + new Vector3(side * lanternX, 2.05f, frontZ - 0.16f),
                            new Vector3(0.10f, 0.36f, 0.12f), rooftop);
                        QueueAndroidBox("CityEntryLanternGlass",
                            position + new Vector3(side * lanternX, 2.05f, frontZ - 0.25f),
                            new Vector3(0.16f, 0.20f, 0.12f), accentMaterial);
                        QueueAndroidBox("CityEntryLanternCap",
                            position + new Vector3(side * lanternX, 2.25f, frontZ - 0.24f),
                            new Vector3(0.22f, 0.06f, 0.16f), tileAccent);
                    }
                }

                if (!isWarehouse && !isVilla && bodyHeight >= 5f &&
                    (buildingIndex % 3 == 0 || buildingIndex % 7 == 2))
                {
                    float balconyWidth = Mathf.Min(2.55f, footprint * 0.38f);
                    float balconyX = -footprint * 0.19f;
                    float balconyZ = -depth * 0.62f;
                    QueueAndroidBox("CityBalconySlab",
                        position + new Vector3(balconyX, 3.05f, balconyZ),
                        new Vector3(balconyWidth, 0.16f, 0.82f), rooftop);
                    QueueAndroidBox("CityBalconyRailTop",
                        position + new Vector3(balconyX, 3.55f, balconyZ - 0.37f),
                        new Vector3(balconyWidth, 0.09f, 0.09f), trim);
                    QueueAndroidBox("CityBalconyRailLeft",
                        position + new Vector3(balconyX - balconyWidth * 0.5f, 3.32f, balconyZ - 0.37f),
                        new Vector3(0.09f, 0.48f, 0.09f), trim);
                    QueueAndroidBox("CityBalconyRailRight",
                        position + new Vector3(balconyX + balconyWidth * 0.5f, 3.32f, balconyZ - 0.37f),
                        new Vector3(0.09f, 0.48f, 0.09f), trim);
                }

                if (isVilla)
                {
                    float porchWidth = Mathf.Min(3.8f, footprint * 0.56f);
                    float porchDepth = 1.05f;
                    float porchZ = -depth * 0.5f - porchDepth * 0.43f;
                    float postX = porchWidth * 0.44f;
                    QueueAndroidBox("VillaPorchDeck",
                        position + new Vector3(0f, 0.15f, porchZ),
                        new Vector3(porchWidth, 0.20f, porchDepth), rooftop);
                    QueueAndroidBox("VillaPorchRoof",
                        position + new Vector3(0f, 2.62f, porchZ),
                        new Vector3(porchWidth + 0.24f, 0.16f, porchDepth + 0.16f), trim);
                    QueueAndroidBox("VillaPorchPost_Left",
                        position + new Vector3(-postX, 1.36f, porchZ - porchDepth * 0.38f),
                        new Vector3(0.14f, 2.35f, 0.14f), trim);
                    QueueAndroidBox("VillaPorchPost_Right",
                        position + new Vector3(postX, 1.36f, porchZ - porchDepth * 0.38f),
                        new Vector3(0.14f, 2.35f, 0.14f), trim);
                }
            }

            if (stageTwoRequested && !isWarehouse)
            {
                // The village doors are shown ajar so the entrance reads as walkable.
                // There is no door collider; collision is owned by the wall sections,
                // which leave a 1.9m opening for the player.
                QueueAndroidBox(
                    "VillageOpenDoorLeaf",
                    position + new Vector3(-doorWidth * 0.43f, doorHeight * 0.50f,
                        -depth * 0.5f - doorWidth * 0.22f),
                    new Vector3(0.13f, doorHeight, doorWidth * 0.68f),
                    door);
            }
            else
            {
                QueueAndroidBox(
                    isWarehouse ? "WarehouseLoadingDoor" : "Door",
                    position + new Vector3(0f, 1.12f, -depth * 0.54f),
                    new Vector3(doorWidth, isWarehouse ? 2.35f : 2.15f, 0.14f),
                    door);
            }

            if (isWarehouse)
            {
                QueueAndroidBox(
                    "WarehouseFacadeSign",
                    position + new Vector3(0f, bodyHeight - 0.48f, -depth * 0.535f),
                    new Vector3(Mathf.Min(3.4f, footprint * 0.40f), 0.30f, 0.10f),
                    accentMaterial);
            }
            else if (!isVilla)
            {
                QueueAndroidBox(
                    "DoorCanopy",
                    position + new Vector3(0f, 2.30f, -depth * 0.56f),
                    new Vector3(Mathf.Min(2.4f, footprint * 0.30f), 0.18f, 0.72f),
                    trim);
            }

            if (stageTwoRequested && !isWarehouse)
                BuildAndroidPersianVillageFacadeDetails(
                    position, footprint, bodyHeight, depth, doorWidth, doorHeight,
                    tileAccent, goldAccent, trim, buildingIndex);

            // Flat roofs get small utility vents; the pitched roofs stay clean.
            if (!isPitchedRoof)
            {
                int rooftopUnits = isWarehouse ? 2 : 1;
                for (int i = 0; i < rooftopUnits; i++)
                {
                    float side = rooftopUnits == 1 ? 0f : (i == 0 ? -0.28f : 0.28f);
                    Vector3 offset = new Vector3(
                        side * footprint,
                        bodyHeight + 0.48f,
                        (i == 0 ? -0.20f : 0.22f) * depth);

                    QueueAndroidBox(
                        "RooftopUnit",
                        position + offset,
                        new Vector3(isWarehouse ? 1.25f : 0.90f, 0.38f, 0.75f),
                        rooftop);
                }
            }

            QueueAndroidBox(
                "Planter",
                position + new Vector3(-footprint * 0.30f, 0.34f, -depth * 0.66f),
                new Vector3(Mathf.Min(2.6f, footprint * 0.22f), 0.68f, 0.55f),
                planter);

            QueueAndroidBox(
                "Hedge",
                position + new Vector3(footprint * 0.30f, 0.55f, -depth * 0.66f),
                new Vector3(Mathf.Min(3.0f, footprint * 0.26f), 1.10f, 0.65f),
                hedge);
        }

        private void BuildAndroidPersianVillageFacadeDetails(
            Vector3 position,
            float footprint,
            float bodyHeight,
            float depth,
            float doorWidth,
            float doorHeight,
            Material tile,
            Material gold,
            Material stone,
            int buildingIndex)
        {
            float frontZ = -depth * 0.56f - 0.09f;
            float jambX = doorWidth * 0.5f + 0.18f;

            for (int side = -1; side <= 1; side += 2)
            {
                QueueAndroidBox("VillagePersianPortalJamb_" + side,
                    position + new Vector3(side * jambX, doorHeight * 0.49f, frontZ),
                    new Vector3(0.16f, doorHeight + 0.12f, 0.20f), tile);
                QueueAndroidBox("VillagePersianPortalBase_" + side,
                    position + new Vector3(side * jambX, 0.16f, frontZ - 0.025f),
                    new Vector3(0.30f, 0.28f, 0.28f), stone);
                QueueAndroidBox("VillagePersianPortalCapital_" + side,
                    position + new Vector3(side * jambX, doorHeight + 0.13f, frontZ),
                    new Vector3(0.32f, 0.18f, 0.25f), gold);
            }

            float archRadiusX = (doorWidth + 0.38f) * 0.5f;
            const float archRadiusY = 0.48f;
            const int archSegments = 7;
            for (int i = 0; i < archSegments; i++)
            {
                float angle = Mathf.PI - (i / (float)(archSegments - 1)) * Mathf.PI;
                float x = Mathf.Cos(angle) * archRadiusX;
                float y = doorHeight + Mathf.Sin(angle) * archRadiusY + 0.12f;
                float tangent = angle * Mathf.Rad2Deg + 90f;
                GameObject voussoir = CreateAndroidBox(
                    "VillagePersianPortalArch_" + buildingIndex + "_" + i,
                    position + new Vector3(x, y, frontZ - 0.02f),
                    new Vector3(0.42f, 0.23f, 0.20f),
                    i == archSegments / 2 ? gold : tile,
                    false);
                voussoir.transform.rotation = Quaternion.Euler(0f, 0f, tangent);
            }

            float bandY = Mathf.Max(doorHeight + 0.95f, bodyHeight - 0.56f);
            QueueAndroidBox("VillagePersianFacadeFrieze",
                position + new Vector3(0f, bandY, frontZ),
                new Vector3(footprint * 0.88f, 0.22f, 0.18f), tile);
            QueueAndroidBox("VillagePersianFriezeGoldLine",
                position + new Vector3(0f, bandY - 0.15f, frontZ - 0.018f),
                new Vector3(footprint * 0.88f, 0.055f, 0.20f), gold);

            QueueAndroidBox("VillagePersianRosetteBase",
                position + new Vector3(0f, bandY + 0.02f, frontZ - 0.12f),
                new Vector3(0.42f, 0.42f, 0.08f), gold);
            GameObject rosette = CreateAndroidBox(
                "VillagePersianRosetteDiamond",
                position + new Vector3(0f, bandY + 0.02f, frontZ - 0.17f),
                new Vector3(0.24f, 0.24f, 0.06f), tile, false);
            rosette.transform.rotation = Quaternion.Euler(0f, 0f, 45f);

            float pilasterX = footprint * 0.43f;
            for (int side = -1; side <= 1; side += 2)
            {
                QueueAndroidBox("VillagePersianFacadePilaster_" + side,
                    position + new Vector3(side * pilasterX, bodyHeight * 0.50f, frontZ),
                    new Vector3(0.18f, bodyHeight - 0.35f, 0.18f), tile);
                QueueAndroidBox("VillagePersianFacadePilasterCap_" + side,
                    position + new Vector3(side * pilasterX, bodyHeight - 0.12f, frontZ - 0.02f),
                    new Vector3(0.34f, 0.18f, 0.22f), gold);
            }

            float lanternX = doorWidth * 0.5f + 0.52f;
            for (int side = -1; side <= 1; side += 2)
            {
                QueueAndroidBox("VillagePersianLanternMount_" + side,
                    position + new Vector3(side * lanternX, 2.16f, frontZ - 0.17f),
                    new Vector3(0.12f, 0.38f, 0.12f), gold);
                QueueAndroidBox("VillagePersianLanternGlass_" + side,
                    position + new Vector3(side * lanternX, 2.16f, frontZ - 0.25f),
                    new Vector3(0.17f, 0.22f, 0.13f), stone);
            }
        }

        private void CreateAndroidPitchedRoof(
            Vector3 position,
            float footprint,
            float bodyHeight,
            float depth,
            int buildingIndex)
        {
            // Two shallow, sloped box panels form a small gable. They use the cached
            // Android cube mesh and have no colliders, so the detail stays inexpensive.
            float span = footprint + 0.55f;
            float halfSpan = span * 0.5f;
            float rise = Mathf.Clamp(footprint * 0.095f, 0.82f, 1.18f);
            float slopedLength = Mathf.Sqrt(halfSpan * halfSpan + rise * rise);
            float angle = Mathf.Atan2(rise, halfSpan) * Mathf.Rad2Deg;
            float roofDepth = depth + 0.55f;

            GameObject leftPanel = CreateAndroidBox(
                "PitchedRoof_Left_" + buildingIndex,
                position + new Vector3(-span * 0.25f, bodyHeight + rise * 0.5f, 0f),
                new Vector3(slopedLength, 0.20f, roofDepth),
                roofMaterial,
                stageTwoRequested);
            leftPanel.transform.rotation = Quaternion.Euler(0f, 0f, angle);

            GameObject rightPanel = CreateAndroidBox(
                "PitchedRoof_Right_" + buildingIndex,
                position + new Vector3(span * 0.25f, bodyHeight + rise * 0.5f, 0f),
                new Vector3(slopedLength, 0.20f, roofDepth),
                roofMaterial,
                stageTwoRequested);
            rightPanel.transform.rotation = Quaternion.Euler(0f, 0f, -angle);
        }

        private Material androidTreeTrunkMaterial;
        private Material androidTreeCrownMaterial;
        private Material androidLampMaterial;
        private static Mesh androidTreeCanopyMesh;
        private static Material androidTreeCanopyMaterial;

        private static Mesh GetAndroidTreeCanopyMesh()
        {
            if (androidTreeCanopyMesh != null)
                return androidTreeCanopyMesh;

            MeshKit kit = new MeshKit();
            kit.AddEllipsoid(
                new Vector3(0f, 1.72f, 0f),
                new Vector3(0.72f, 0.48f, 0.70f),
                8, 4,
                MeshKit.C(0.16f, 0.38f, 0.13f, MeshKit.Matte),
                Quaternion.identity);
            kit.AddEllipsoid(
                new Vector3(-0.38f, 1.70f, 0.03f),
                new Vector3(0.43f, 0.34f, 0.43f),
                7, 4,
                MeshKit.C(0.19f, 0.43f, 0.15f, MeshKit.Matte),
                Quaternion.identity);
            kit.AddEllipsoid(
                new Vector3(0.39f, 1.72f, -0.04f),
                new Vector3(0.42f, 0.35f, 0.44f),
                7, 4,
                MeshKit.C(0.22f, 0.47f, 0.16f, MeshKit.Matte),
                Quaternion.identity);
            kit.AddEllipsoid(
                new Vector3(0f, 2.12f, 0f),
                new Vector3(0.48f, 0.34f, 0.47f),
                8, 4,
                MeshKit.C(0.25f, 0.50f, 0.18f, MeshKit.Matte),
                Quaternion.identity);
            androidTreeCanopyMesh = kit.Build("PersiaWar_LowPolyCityTreeCanopy");
            return androidTreeCanopyMesh;
        }

        private static Material GetAndroidTreeCanopyMaterial()
        {
            if (androidTreeCanopyMaterial != null)
                return androidTreeCanopyMaterial;

            Shader shader = Resources.Load<Shader>("PersiaWarVertexLit");
            if (shader == null || !shader.isSupported)
                shader = Shader.Find("PersiaWar/VertexLit");
            if (shader == null || !shader.isSupported)
                return null;

            androidTreeCanopyMaterial = new Material(shader)
            {
                name = "PersiaWar_LowPolyCityTreeCanopy",
                color = Color.white,
                enableInstancing = true
            };
            if (androidTreeCanopyMaterial.HasProperty("_Color"))
                androidTreeCanopyMaterial.SetColor("_Color", Color.white);
            if (androidTreeCanopyMaterial.HasProperty("_RimStrength"))
                androidTreeCanopyMaterial.SetFloat("_RimStrength", 0.12f);
            if (androidTreeCanopyMaterial.HasProperty("_SpecStrength"))
                androidTreeCanopyMaterial.SetFloat("_SpecStrength", 0.04f);
            if (androidTreeCanopyMaterial.HasProperty("_Gloss"))
                androidTreeCanopyMaterial.SetFloat("_Gloss", 0.18f);
            return androidTreeCanopyMaterial;
        }
        private Material androidLampGlowMaterial;
        private Material androidWindowMaterial;
        private Material androidShadowMaterial;
        private Material androidSidewalkMaterial;

        private void CreateAndroidTree(Vector3 position, float scale)
        {
            position.y = CalculateAndroidTerrainHeight(position.x, position.z);
            if (!stageTwoRequested)
                androidStageOneMapTreePositions.Add(position);

            // Keep the trunk colliders, hidden crown colliders and visible canopy mesh
            // beneath one per-tree root in every stage. The camera fader needs this
            // shared hierarchy to fade the foliage when any part of the tree blocks sight.
            Transform previousBuildingRoot = androidCurrentBuildingRoot;
            androidCurrentBuildingRoot = new GameObject("Tree_OcclusionRoot").transform;
            androidCurrentBuildingRoot.SetParent(worldRoot, true);

            if (androidTreeTrunkMaterial == null)
                androidTreeTrunkMaterial = stageTwoRequested
                    ? MakeStageTwoLitMaterial("AndroidTreeTrunk", new Color(0.25f, 0.16f, 0.09f))
                    : MakeMaterial("AndroidTreeTrunk", new Color(0.25f, 0.16f, 0.09f));
            if (androidTreeCrownMaterial == null)
                androidTreeCrownMaterial = stageTwoRequested
                    ? MakeStageTwoLitMaterial("AndroidTreeCrown", new Color(0.17f, 0.40f, 0.14f))
                    : MakeMaterial("AndroidTreeCrown", new Color(0.17f, 0.40f, 0.14f));

            CreateAndroidBox(
                "TreeTrunk",
                position + Vector3.up * (scale * 0.8f),
                new Vector3(scale * 0.22f, scale * 1.6f, scale * 0.22f),
                androidTreeTrunkMaterial,
                true);

            GameObject lowerCrownCollider = CreateAndroidBox(
                "TreeCrownLower",
                position + Vector3.up * (scale * 1.75f),
                new Vector3(scale * 1.55f, scale * 0.92f, scale * 1.55f),
                androidTreeCrownMaterial,
                true);

            GameObject upperCrownCollider = CreateAndroidBox(
                "TreeCrownUpper",
                position + Vector3.up * (scale * 2.30f),
                new Vector3(scale * 1.02f, scale * 0.78f, scale * 1.02f),
                androidTreeCrownMaterial,
                true);

            Mesh canopyMesh = GetAndroidTreeCanopyMesh();
            Material canopyMaterial = GetAndroidTreeCanopyMaterial();
            if (canopyMesh != null && canopyMaterial != null)
            {
                // Retain original crown colliders for movement/occlusion while
                // replacing their cuboid renderers with one faceted mesh.
                Renderer lowerRenderer = lowerCrownCollider.GetComponent<Renderer>();
                Renderer upperRenderer = upperCrownCollider.GetComponent<Renderer>();
                if (lowerRenderer != null) lowerRenderer.enabled = false;
                if (upperRenderer != null) upperRenderer.enabled = false;

                Transform visualParent = androidCurrentBuildingRoot != null
                    ? androidCurrentBuildingRoot
                    : worldRoot;
                GameObject foliage = new GameObject("TreeCanopy_MeshKit");
                foliage.transform.SetParent(visualParent, true);
                foliage.transform.position = position;
                foliage.transform.localScale = Vector3.one * scale;
                MeshFilter filter = foliage.AddComponent<MeshFilter>();
                filter.sharedMesh = canopyMesh;
                MeshRenderer renderer = foliage.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = canopyMaterial;
                renderer.shadowCastingMode = Application.isMobilePlatform
                    ? UnityEngine.Rendering.ShadowCastingMode.Off
                    : UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = !Application.isMobilePlatform;
            }

            androidCurrentBuildingRoot = previousBuildingRoot;
        }

        private void CreateAndroidStreetLamp(Vector3 position)
        {
            position.y = CalculateAndroidTerrainHeight(position.x, position.z);
            if (androidLampMaterial == null)
                androidLampMaterial = MakeMaterial("AndroidLamp", new Color(0.10f, 0.12f, 0.14f));
            if (androidLampGlowMaterial == null)
                androidLampGlowMaterial = MakeMaterial("AndroidLampGlow", new Color(0.95f, 0.78f, 0.30f));

            GameObject oldPost = CreateAndroidBox(
                "LampPost",
                position + Vector3.up * 2.0f,
                new Vector3(0.16f, 4.0f, 0.16f),
                androidLampMaterial,
                false);

            GameObject oldHead = CreateAndroidBox(
                "LampHead",
                position + Vector3.up * 4.0f,
                new Vector3(0.65f, 0.18f, 0.38f),
                androidLampGlowMaterial,
                false);

            // Preserve any legacy colliders; replace only the old visible mesh renderers.
            Renderer oldPostRenderer = oldPost != null ? oldPost.GetComponent<Renderer>() : null;
            Renderer oldHeadRenderer = oldHead != null ? oldHead.GetComponent<Renderer>() : null;
            if (oldPostRenderer != null) oldPostRenderer.enabled = false;
            if (oldHeadRenderer != null) oldHeadRenderer.enabled = false;

            GameObject lampRoot = new GameObject("PW_StreetLampCollider");
            lampRoot.transform.SetParent(worldRoot, true);
            lampRoot.transform.position = position;
            BoxCollider lampCollider = lampRoot.AddComponent<BoxCollider>();
            lampCollider.center = new Vector3(0f, 1.75f, 0f);
            lampCollider.size = new Vector3(0.65f, 3.5f, 0.65f);
            ModelLibrary.Spawn(ModelKind.StreetLamp, lampRoot.transform, Vector3.zero,
                Quaternion.identity, 1f);
        }

        private void QueueAndroidBox(string objectName, Vector3 position, Vector3 size, Material material)
        {
            if (material == null)
                return;

            if (!androidBoxBatches.TryGetValue(material, out AndroidBoxBatch batch))
            {
                batch = new AndroidBoxBatch(material);
                androidBoxBatches.Add(material, batch);
            }

            AddAndroidBoxGeometry(batch.Vertices, batch.Normals, batch.Uvs, batch.Triangles, position, size);
        }

        private void AddAndroidBoxGeometry(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles,
            Vector3 center,
            Vector3 size)
        {
            Vector3 h = size * 0.5f;

            AddAndroidBoxFace(vertices, normals, uvs, triangles,
                new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z), Vector3.down, center);

            AddAndroidBoxFace(vertices, normals, uvs, triangles,
                new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, h.y, h.z),
                new Vector3(h.x, h.y, h.z), new Vector3(h.x, h.y, -h.z), Vector3.up, center);

            AddAndroidBoxFace(vertices, normals, uvs, triangles,
                new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, h.y, -h.z),
                new Vector3(h.x, h.y, -h.z), new Vector3(h.x, -h.y, -h.z), Vector3.back, center);

            AddAndroidBoxFace(vertices, normals, uvs, triangles,
                new Vector3(h.x, -h.y, -h.z), new Vector3(h.x, h.y, -h.z),
                new Vector3(h.x, h.y, h.z), new Vector3(h.x, -h.y, h.z), Vector3.right, center);

            AddAndroidBoxFace(vertices, normals, uvs, triangles,
                new Vector3(h.x, -h.y, h.z), new Vector3(h.x, h.y, h.z),
                new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, -h.y, h.z), Vector3.forward, center);

            AddAndroidBoxFace(vertices, normals, uvs, triangles,
                new Vector3(-h.x, -h.y, h.z), new Vector3(-h.x, h.y, h.z),
                new Vector3(-h.x, h.y, -h.z), new Vector3(-h.x, -h.y, -h.z), Vector3.left, center);
        }

        private static Vector2 ProjectAndroidBoxUv(Vector3 point, Vector3 normal)
        {
            // One UV unit represents one world metre. Every face receives a stable
            // planar projection, so tileable facade/roof materials repeat cleanly.
            if (Mathf.Abs(normal.y) > 0.5f)
                return new Vector2(point.x, point.z);
            if (Mathf.Abs(normal.x) > 0.5f)
                return new Vector2(point.z, point.y);
            return new Vector2(point.x, point.y);
        }

        private void AddAndroidBoxFace(
            List<Vector3> vertices,
            List<Vector3> normals,
            List<Vector2> uvs,
            List<int> triangles,
            Vector3 a,
            Vector3 b,
            Vector3 c,
            Vector3 d,
            Vector3 normal,
            Vector3 center)
        {
            int start = vertices.Count;
            vertices.Add(center + a);
            vertices.Add(center + b);
            vertices.Add(center + c);
            vertices.Add(center + d);
            normals.Add(normal);
            normals.Add(normal);
            normals.Add(normal);
            normals.Add(normal);
            uvs.Add(ProjectAndroidBoxUv(a, normal));
            uvs.Add(ProjectAndroidBoxUv(b, normal));
            uvs.Add(ProjectAndroidBoxUv(c, normal));
            uvs.Add(ProjectAndroidBoxUv(d, normal));
            triangles.Add(start + 0);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start + 0);
            triangles.Add(start + 2);
            triangles.Add(start + 3);
        }

        private void QueueAndroidBuildingFacade(
            Vector3 position,
            float footprint,
            float bodyHeight,
            float depth,
            float doorWidth,
            float doorHeight,
            Material facade)
        {
            float thickness = Mathf.Clamp(Mathf.Min(footprint, depth) * 0.08f, 0.35f, 0.60f);
            float frontZ = -depth * 0.5f + thickness * 0.5f;
            float backZ = depth * 0.5f - thickness * 0.5f;
            float sideWidth = Mathf.Max(0.35f, (footprint - doorWidth) * 0.5f);

            // Build a hollow wall shell so the doorway is a visible opening rather
            // than a collision gap hidden behind a solid facade cube.
            QueueAndroidBox("CityBuildingSideWall",
                position + new Vector3(-footprint * 0.5f + thickness * 0.5f, bodyHeight * 0.5f, 0f),
                new Vector3(thickness, bodyHeight, depth), facade);
            QueueAndroidBox("CityBuildingSideWall",
                position + new Vector3(footprint * 0.5f - thickness * 0.5f, bodyHeight * 0.5f, 0f),
                new Vector3(thickness, bodyHeight, depth), facade);
            QueueAndroidBox("CityBuildingRearWall",
                position + new Vector3(0f, bodyHeight * 0.5f, backZ),
                new Vector3(footprint, bodyHeight, thickness), facade);

            QueueAndroidBox("CityBuildingFrontWall",
                position + new Vector3(-doorWidth * 0.5f - sideWidth * 0.5f, bodyHeight * 0.5f, frontZ),
                new Vector3(sideWidth, bodyHeight, thickness), facade);
            QueueAndroidBox("CityBuildingFrontWall",
                position + new Vector3(doorWidth * 0.5f + sideWidth * 0.5f, bodyHeight * 0.5f, frontZ),
                new Vector3(sideWidth, bodyHeight, thickness), facade);

            float headerHeight = Mathf.Max(0.1f, bodyHeight - doorHeight);
            QueueAndroidBox("CityBuildingDoorHeader",
                position + new Vector3(0f, doorHeight + headerHeight * 0.5f, frontZ),
                new Vector3(doorWidth, headerHeight, thickness), facade);
        }

        private void CreateAndroidBuildingFacadeParts(
            Vector3 position,
            float footprint,
            float bodyHeight,
            float depth,
            float doorWidth,
            float doorHeight,
            Material facade)
        {
            float thickness = Mathf.Clamp(Mathf.Min(footprint, depth) * 0.08f, 0.35f, 0.60f);
            float frontZ = -depth * 0.5f + thickness * 0.5f;
            float backZ = depth * 0.5f - thickness * 0.5f;
            float sideWidth = Mathf.Max(0.35f, (footprint - doorWidth) * 0.5f);

            CreateAndroidBox("VillageFadeableHouseWall_Left",
                position + new Vector3(-footprint * 0.5f + thickness * 0.5f, bodyHeight * 0.5f, 0f),
                new Vector3(thickness, bodyHeight, depth), facade, true);
            CreateAndroidBox("VillageFadeableHouseWall_Right",
                position + new Vector3(footprint * 0.5f - thickness * 0.5f, bodyHeight * 0.5f, 0f),
                new Vector3(thickness, bodyHeight, depth), facade, true);
            CreateAndroidBox("VillageFadeableHouseWall_Rear",
                position + new Vector3(0f, bodyHeight * 0.5f, backZ),
                new Vector3(footprint, bodyHeight, thickness), facade, true);
            CreateAndroidBox("VillageFadeableHouseWall_FrontLeft",
                position + new Vector3(-doorWidth * 0.5f - sideWidth * 0.5f, bodyHeight * 0.5f, frontZ),
                new Vector3(sideWidth, bodyHeight, thickness), facade, true);
            CreateAndroidBox("VillageFadeableHouseWall_FrontRight",
                position + new Vector3(doorWidth * 0.5f + sideWidth * 0.5f, bodyHeight * 0.5f, frontZ),
                new Vector3(sideWidth, bodyHeight, thickness), facade, true);

            float headerHeight = Mathf.Max(0.1f, bodyHeight - doorHeight);
            CreateAndroidBox("VillageFadeableHouseWall_DoorHeader",
                position + new Vector3(0f, doorHeight + headerHeight * 0.5f, frontZ),
                new Vector3(doorWidth, headerHeight, thickness), facade, true);
        }

        private void CreateAndroidBuildingColliders(
            Vector3 position,
            float footprint,
            float depth,
            float totalHeight,
            float doorWidth,
            float doorHeight)
        {
            float thickness = Mathf.Clamp(Mathf.Min(footprint, depth) * 0.08f, 0.35f, 0.60f);
            float frontZ = -depth * 0.5f + thickness * 0.5f;
            float backZ = depth * 0.5f - thickness * 0.5f;
            float sideWidth = Mathf.Max(0.35f, (footprint - doorWidth) * 0.5f);

            // Side and rear walls stay fully solid.
            CreateAndroidCollider("CityBuildingSideCollider",
                position + Vector3.left * (footprint * 0.5f - thickness * 0.5f),
                new Vector3(thickness, totalHeight, depth));
            CreateAndroidCollider("CityBuildingSideCollider",
                position + Vector3.right * (footprint * 0.5f - thickness * 0.5f),
                new Vector3(thickness, totalHeight, depth));
            CreateAndroidCollider("CityBuildingRearCollider",
                position + Vector3.forward * backZ,
                new Vector3(footprint, totalHeight, thickness));

            // The two front sections leave a gap only as wide as the door.
            CreateAndroidCollider("CityBuildingFrontCollider",
                position + new Vector3(-(doorWidth * 0.5f + sideWidth * 0.5f), 0f, frontZ),
                new Vector3(sideWidth, totalHeight, thickness));
            CreateAndroidCollider("CityBuildingFrontCollider",
                position + new Vector3(doorWidth * 0.5f + sideWidth * 0.5f, 0f, frontZ),
                new Vector3(sideWidth, totalHeight, thickness));

            // The wall above the door is still solid.
            float headerHeight = Mathf.Max(0.1f, totalHeight - doorHeight);
            CreateAndroidCollider("CityBuildingDoorHeaderCollider",
                position + new Vector3(0f, doorHeight, frontZ),
                new Vector3(doorWidth, headerHeight, thickness));
        }

        private void CreateAndroidCollider(string objectName, Vector3 position, Vector3 size)
        {
            GameObject obj = new GameObject(objectName);
            Transform parent = androidCurrentBuildingRoot != null ? androidCurrentBuildingRoot : worldRoot;
            obj.transform.SetParent(parent, true);
            obj.transform.position = position + Vector3.up * (size.y * 0.5f);
            BoxCollider box = obj.AddComponent<BoxCollider>();
            box.center = Vector3.zero;
            box.size = size;
        }

        private void FlushAndroidBoxBatches()
        {
            foreach (AndroidBoxBatch batch in androidBoxBatches.Values)
            {
                if (batch.Vertices.Count == 0)
                    continue;

                GameObject obj = new GameObject(
                    androidCurrentBuildingRoot != null ? "BuildingFacadeBatch_" + batch.Material.name : "AndroidCityBatch");
                Transform batchParent = androidCurrentBuildingRoot != null ? androidCurrentBuildingRoot : worldRoot;
                obj.transform.SetParent(batchParent, true);

                Mesh mesh = new Mesh { name = "AndroidCityBatchMesh" };
                if (batch.Vertices.Count > 65000)
                    mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

                mesh.SetVertices(batch.Vertices);
                mesh.SetNormals(batch.Normals);
                mesh.SetUVs(0, batch.Uvs);
                mesh.SetTriangles(batch.Triangles, 0, true);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);

                MeshFilter filter = obj.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;

                MeshRenderer renderer = obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = batch.Material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            androidBoxBatches.Clear();
        }

        private GameObject CreateAndroidBox(string objectName, Vector3 position, Vector3 size, Material material, bool collider)
        {
            EnsureAndroidPrimitiveMeshes();

            GameObject obj = new GameObject(objectName);
            // Stage-two courtyard walls/gate-side sections are independent occluders.
            // Do not parent them to the house root: the fader must be able to fade a
            // wall between camera and player without making the actual house disappear.
            bool separateCourtyardSegment = stageTwoRequested &&
                (objectName.IndexOf("VillageCourtyard", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 objectName.StartsWith("VillageWoodGate", System.StringComparison.OrdinalIgnoreCase));
            Transform parent = separateCourtyardSegment
                ? worldRoot
                : (androidCurrentBuildingRoot != null ? androidCurrentBuildingRoot : worldRoot);
            obj.transform.SetParent(parent, true);
            obj.transform.position = position;
            obj.transform.localScale = size;

            MeshFilter filter = obj.AddComponent<MeshFilter>();
            filter.sharedMesh = androidUnitCubeMesh;

            MeshRenderer renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;

            if (collider)
            {
                BoxCollider box = obj.AddComponent<BoxCollider>();
                box.center = Vector3.zero;
                box.size = Vector3.one;
            }

            return obj;
        }

        private GameObject CreateFlatMesh(string objectName, Vector3 position, Vector2 size, Material material)
        {
            EnsureAndroidPrimitiveMeshes();

            GameObject obj = new GameObject(objectName);
            obj.transform.SetParent(worldRoot, true);
            obj.transform.position = position;
            obj.transform.localScale = new Vector3(size.x, 1f, size.y);

            MeshFilter filter = obj.AddComponent<MeshFilter>();
            filter.sharedMesh = androidUnitQuadMesh;

            MeshRenderer renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return obj;
        }

        private void EnsureAndroidPrimitiveMeshes()
        {
            if (androidUnitCubeMesh == null)
            {
                androidUnitCubeMesh = new Mesh { name = "AndroidSharedCube" };
                androidUnitCubeMesh.vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, -0.5f), new Vector3(0.5f, -0.5f, -0.5f),
                    new Vector3(0.5f, -0.5f, 0.5f), new Vector3(-0.5f, -0.5f, 0.5f),
                    new Vector3(-0.5f, 0.5f, -0.5f), new Vector3(0.5f, 0.5f, -0.5f),
                    new Vector3(0.5f, 0.5f, 0.5f), new Vector3(-0.5f, 0.5f, 0.5f)
                };
                androidUnitCubeMesh.triangles = new[]
                {
                    0, 2, 1, 0, 3, 2,
                    4, 5, 6, 4, 6, 7,
                    0, 1, 5, 0, 5, 4,
                    1, 2, 6, 1, 6, 5,
                    2, 3, 7, 2, 7, 6,
                    3, 0, 4, 3, 4, 7
                };
                androidUnitCubeMesh.RecalculateNormals();
                androidUnitCubeMesh.RecalculateBounds();
                androidUnitCubeMesh.UploadMeshData(true);
            }

            if (androidUnitQuadMesh == null)
            {
                androidUnitQuadMesh = new Mesh { name = "AndroidSharedQuad" };
                androidUnitQuadMesh.vertices = new[]
                {
                    new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                    new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f)
                };
                androidUnitQuadMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                androidUnitQuadMesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
                androidUnitQuadMesh.uv = new[]
                {
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(1f, 1f), new Vector2(0f, 1f)
                };
                androidUnitQuadMesh.RecalculateBounds();
                androidUnitQuadMesh.UploadMeshData(true);
            }
        }

        private void BuildRoadMarkings(float roadWidth)
        {
            Material marking = MakeMaterial("RoadMarking", new Color(0.95f, 0.88f, 0.45f));
            float half = worldSize * 0.5f;
            for (float x = -half + roadWidth * 0.5f; x <= half; x += 24f)
                for (float z = -half + 3f; z < half; z += 8f)
                    CreateBox("RoadMark", new Vector3(x, 0.08f, z), new Vector3(0.32f, 0.04f, 3f), marking, false);
            for (float z = -half + roadWidth * 0.5f; z <= half; z += 24f)
                for (float x = -half + 3f; x < half; x += 8f)
                    CreateBox("RoadMark", new Vector3(x, 0.081f, z), new Vector3(3f, 0.04f, 0.32f), marking, false);
        }

        private void BuildCityBlocks(float roadWidth)
        {
            float half = worldSize * 0.5f - 5f;
            for (float x = -half; x <= half; x += 24f)
            for (float z = -half; z <= half; z += 24f)
            {
                if (Vector2.Distance(new Vector2(x, z), new Vector2(0f, -4f)) < 16f) continue;
                if (Random.value < 0.12f) continue;
                int count = Random.Range(1, 3);
                for (int i = 0; i < count; i++)
                {
                    float px = x + Random.Range(-6.5f, 6.5f);
                    float pz = z + Random.Range(-6.5f, 6.5f);
                    CreateBuilding(new Vector3(px, 0f, pz), new Vector3(Random.Range(5.5f, 9.5f), Random.Range(2.8f, 6.5f), Random.Range(5.5f, 9.5f)));
                }
            }
        }

        private void CreateBuilding(Vector3 position, Vector3 size)
        {
            GameObject building = CreateBox("Building", position + Vector3.up * (size.y * 0.5f), size, buildingMaterial, true);
            CreateBox("Roof", position + Vector3.up * (size.y + 0.18f), new Vector3(size.x + 0.25f, 0.35f, size.z + 0.25f), roofMaterial, true);
            if (Random.value > 0.35f)
                CreateBox("Door", position + new Vector3(0f, 0.9f, -size.z * 0.51f), new Vector3(1f, 1.8f, 0.12f), accentMaterial, false);
        }

        private void BuildLandmarks() { }
        private void BuildStreetProps() { }
        private void BuildRuinedQuarter() { }
        private GameObject CreateBox(string objectName, Vector3 position, Vector3 scale, Material material, bool collider)
        {
            GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = objectName;
            obj.transform.SetParent(worldRoot, true);
            obj.transform.position = position;
            obj.transform.localScale = scale;
            Renderer renderer = obj.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
            if (!collider)
            {
                Collider c = obj.GetComponent<Collider>();
                if (c != null) Destroy(c);
            }
            return obj;
        }

        private Material MakeStageTwoLitMaterial(string name, Color color)
        {
            Shader shader = stageTwoLitShader;
            if (shader == null || !shader.isSupported)
            {
                shader = Resources.Load<Shader>("PersiaWarLit");
                if (shader == null || !shader.isSupported)
                    shader = Shader.Find("PersiaWar/Lit");
                if (shader == null || !shader.isSupported)
                    shader = Shader.Find("Standard");

                // Never keep an unsupported shader: Unity displays those materials pink.
                if (shader == null || !shader.isSupported)
                    shader = Resources.Load<Shader>("PersiaWarAndroidFlat");
                if (shader == null || !shader.isSupported)
                    shader = RuntimeMaterialFactory.GetShader();
                stageTwoLitShader = shader;
            }
            if (shader == null || !shader.isSupported)
                return MakeMaterial(name, color);

            unchecked
            {
                int key = shader.GetInstanceID();
                key = key * 31 + Mathf.RoundToInt(color.r * 255f);
                key = key * 31 + Mathf.RoundToInt(color.g * 255f);
                key = key * 31 + Mathf.RoundToInt(color.b * 255f);
                key = key * 31 + Mathf.RoundToInt(color.a * 255f);
                if (stageTwoLitMaterialCache.TryGetValue(key, out Material cached) && cached != null)
                    return cached;

                Material material = new Material(shader)
                {
                    name = name,
                    color = color,
                    enableInstancing = true
                };
                if (material.HasProperty("_Color")) material.SetColor("_Color", color);
                if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
                if (material.HasProperty("_MainTex") && material.mainTexture == null)
                    material.mainTexture = Texture2D.whiteTexture;
                if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
                if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.08f);
                stageTwoLitMaterialCache[key] = material;
                return material;
            }
        }

        private Material MakeMaterial(string name, Color color)
        {
            return RuntimeMaterialFactory.Create(name, color);
        }
    }
}