using System.Collections.Generic;
using UnityEngine;

namespace PersiaWar.Unity2D5D
{
    /// <summary>
    /// Presentation-only character layer.
    /// Gameplay scripts keep owning movement, aiming, health and combat; this component
    /// only selects a character texture, billboards it toward the camera and provides
    /// a stable weapon muzzle transform.
    /// </summary>
    public sealed class StylizedCharacterVisual : MonoBehaviour
    {
        private const string HeroResource = "PersianCharacters/Hero";
        private static readonly string[] HeroModelFiles =
        {
            "InfantrySoldier.glb", "CombatMedic.glb", "TankCrewman.glb",
            "JungleScout.glb", "NavySailor.glb", "DesertSoldier.glb"
        };
        private static readonly Dictionary<string, Sprite> SpriteCache = new Dictionary<string, Sprite>();

        private Transform artRoot;
        private Transform muzzle;
        private SpriteRenderer sprite;
        private SpriteRenderer shadowSprite;
        private ParticleSystem muzzleFlash;

        private bool moving;
        private float moveIntensity = 1f;
        private bool combatWalkMode = true;
        private bool aiming;
        private bool playerCharacter;
        private int archetype = 1;
        private float phase;
        private float fireUntil;
        private Vector3 lastFacing = Vector3.forward;
        private Vector3 baseLocalPosition;

        private Transform mobileModelRoot;
        private CharacterRig mobileCharacterRig;
        private TacticalSoldierRuntimeModel importedTacticalSoldier;
        private bool proceduralHeroFallbackAttempted;
        private int mobileHeroIndex = -1;
        private Transform mobileLeftArmPivot;
        private Transform mobileRightArmPivot;
        private Transform mobileLeftLegPivot;
        private Transform mobileRightLegPivot;
        private Renderer mobileBody;
        private Renderer mobileHead;
        private Renderer mobileHair;
        private Renderer mobileShirt;
        private Renderer mobilePants;
        private Renderer mobileShoes;
        private Renderer mobileArmor;
        private Renderer mobileLeftArm;
        private Renderer mobileRightArm;
        private Renderer mobileLeftLeg;
        private Renderer mobileRightLeg;
        private Renderer mobilePack;
        private Renderer mobileHelmet;
        private Renderer mobileVisor;
        private Renderer mobileFemaleHairLeft;
        private Renderer mobileFemaleHairRight;
        private Renderer mobileFemaleHairCap;
        private Renderer mobileChestBadge;
        private Renderer mobileChestStripe;
        private Renderer mobileBelt;
        private Renderer mobileBeltBuckle;
        private Renderer mobileLeftShoulderPlate;
        private Renderer mobileRightShoulderPlate;
        private Renderer mobileLeftForearmGuard;
        private Renderer mobileRightForearmGuard;
        private Renderer mobileLeftKneeGuard;
        private Renderer mobileRightKneeGuard;
        private Renderer mobilePackPouchLeft;
        private Renderer mobilePackPouchRight;

        public Transform Muzzle => muzzle;
        public Transform WeaponMount => importedTacticalSoldier != null && importedTacticalSoldier.IsReady &&
            importedTacticalSoldier.WeaponMount != null
                ? importedTacticalSoldier.WeaponMount
                : (mobileCharacterRig != null && mobileCharacterRig.weaponMount != null
                    ? mobileCharacterRig.weaponMount
                    : (mobileModelRoot != null ? mobileModelRoot : transform));
        public bool UsesImportedCharacterModel => importedTacticalSoldier != null && importedTacticalSoldier.IsReady;

        public static StylizedCharacterVisual Attach(Transform owner, bool isPlayer, int characterArchetype)
        {
            string objectName = isPlayer ? "PlayerVisual" : "EnemyVisual";
            Transform existing = owner.Find(objectName);
            StylizedCharacterVisual visual = existing != null
                ? existing.GetComponent<StylizedCharacterVisual>()
                : null;

            if (visual == null)
            {
                GameObject root = new GameObject(objectName);
                root.transform.SetParent(owner, false);
                visual = root.AddComponent<StylizedCharacterVisual>();
            }

            visual.Configure(isPlayer, characterArchetype);
            return visual;
        }

        public void Configure(bool isPlayer, int characterArchetype)
        {
            playerCharacter = isPlayer;
            archetype = Mathf.Clamp(characterArchetype, 1, 3);

            EnsurePresentation();
            LoadCharacterSprite();
            ApplyScale();
            if (Application.isMobilePlatform)
            {
                if (playerCharacter)
                    EnsureDetailedMobilePlayerCharacter(PlayerPrefs.GetInt("PW.SelectedHero", 0));
                else
                    EnsureMobile3DCharacter();
            }
        }

        public void ConfigurePlayerHero(int heroIndex)
        {
            playerCharacter = true;
            archetype = 1;

            EnsurePresentation();
            LoadCharacterSprite();

            int index = Mathf.Clamp(heroIndex, 0, 5);
            Color[] variants =
            {
                new Color(1.00f, 1.00f, 1.00f, 1.00f),
                new Color(1.00f, 0.87f, 0.95f, 1.00f),
                new Color(0.86f, 0.95f, 1.00f, 1.00f),
                new Color(0.86f, 1.00f, 0.90f, 1.00f),
                new Color(1.00f, 0.89f, 0.93f, 1.00f),
                new Color(1.00f, 0.96f, 0.84f, 1.00f)
            };

            if (sprite != null)
                sprite.color = variants[index];

            if (Application.isMobilePlatform)
                EnsureDetailedMobilePlayerCharacter(index);
        }

        public void NotifyImportedCharacterReady()
        {
            if (sprite != null)
                sprite.enabled = false;
            if (shadowSprite != null)
                shadowSprite.enabled = false;

            // Keep the coloured rig visible until the imported hierarchy is valid.
            if (mobileCharacterRig != null)
                mobileCharacterRig.gameObject.SetActive(false);

            // The weapon component is created before the asynchronous soldier GLB
            // finishes importing. Rebind immediately when the real hand bone exists
            // instead of leaving the rifle attached to the player root.
            WeaponController weaponController = GetComponentInParent<WeaponController>();
            if (weaponController != null)
                weaponController.RebindCharacterWeaponMount();

            StartupCheckpoint.Set("PlayerImportedModelReady_WeaponMountRebound");
        }

        public void SetFacing(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0005f)
                return;

            lastFacing = worldDirection.normalized;
            Quaternion target = Quaternion.LookRotation(lastFacing, Vector3.up);
            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                target,
                1f - Mathf.Exp(-18f * Time.deltaTime));
        }

        public void SetMoving(bool value, float intensity = 1f, bool combatWalk = true)
        {
            moving = value;
            moveIntensity = Mathf.Clamp01(intensity);
            combatWalkMode = combatWalk;
            if (mobileCharacterRig != null)
                mobileCharacterRig.SetLocomotion(moving ? moveIntensity : 0f, combatWalkMode);
            if (importedTacticalSoldier != null)
                importedTacticalSoldier.SetLocomotion(moving, aiming || Time.time < fireUntil, moveIntensity, combatWalkMode);
        }

        public void SetAiming(bool value)
        {
            aiming = value;
            if (mobileCharacterRig != null)
                mobileCharacterRig.aiming = value || Time.time < fireUntil;
            if (importedTacticalSoldier != null)
                importedTacticalSoldier.SetLocomotion(moving, aiming || Time.time < fireUntil, moveIntensity, combatWalkMode);
        }

        public void PlayReload()
        {
            if (importedTacticalSoldier != null)
                importedTacticalSoldier.PlayReload();
        }

        public void PlayMelee()
        {
            if (importedTacticalSoldier != null)
                importedTacticalSoldier.PlayMelee();
        }

        public void PlayFire(float fireInterval)
        {
            // Keep the firing pose active through the weapon's shot cadence. A fixed
            // 70 ms window ended well before the next rifle round and caused visible
            // idle/fire/idle popping during automatic fire.
            float interval = Mathf.Max(0.01f, fireInterval);
            fireUntil = Mathf.Max(fireUntil, Time.time + Mathf.Max(0.22f, interval * 1.35f));
            if (mobileCharacterRig != null)
                mobileCharacterRig.Kick(0.55f);
            if (importedTacticalSoldier != null)
                importedTacticalSoldier.PlayShot();
            // The muzzle flash is a presentation effect, not a dependency for entering
            // the match. Allocate it only when the first shot is actually fired.
            if (muzzleFlash == null)
                muzzleFlash = CreateMuzzleFlash();
            if (muzzleFlash == null)
                return;

            muzzleFlash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            muzzleFlash.Play();
        }

        private void Awake()
        {
            EnsurePresentation();
        }

        private void Update()
        {
            if (sprite == null)
                return;

            Camera cam = Camera.main;
            if (artRoot != null)
            {
                if (mobileModelRoot != null)
                {
                    // The detailed Android model must inherit the owning character's yaw.
                    // Billboard rotation here used to cancel PlayerController rotation every frame.
                    artRoot.localRotation = Quaternion.identity;
                }
                else if (cam != null)
                {
                    // Keep the lightweight sprite presentation camera-facing on non-mobile builds.
                    Vector3 toCamera = cam.transform.position - artRoot.position;
                    toCamera.y = 0f;
                    if (toCamera.sqrMagnitude > 0.001f)
                        artRoot.rotation = Quaternion.LookRotation(toCamera.normalized, Vector3.up);
                }
            }

            float t = Time.time + phase;
            float bob = moving ? Mathf.Abs(Mathf.Sin(t * 11f)) * 0.045f : Mathf.Sin(t * 2.2f) * 0.015f;
            sprite.transform.localPosition = new Vector3(0f, bob, 0f);

            float squash = moving
                ? 1f + Mathf.Sin(t * 11f) * 0.018f
                : 1f + Mathf.Sin(t * 2.2f) * 0.008f;

            sprite.transform.localScale = new Vector3(
                transform.localScale.x * squash,
                transform.localScale.y * (2f - squash),
                1f);

            if (mobileModelRoot != null)
            {
                mobileModelRoot.localPosition = new Vector3(0f, bob, 0f);

                if (importedTacticalSoldier != null)
                {
                    if (importedTacticalSoldier.IsReady)
                    {
                        if (sprite != null) sprite.enabled = false;
                        if (shadowSprite != null) shadowSprite.enabled = false;
                    }
                    importedTacticalSoldier.SetLocomotion(moving, aiming || Time.time < fireUntil, moveIntensity, combatWalkMode);
                    if (importedTacticalSoldier.Failed && !proceduralHeroFallbackAttempted)
                        ReplaceFailedImportedHeroWithProcedural();
                }
                else if (mobileCharacterRig != null)
                {
                    mobileCharacterRig.SetLocomotion(moving ? moveIntensity : 0f, combatWalkMode);
                    mobileCharacterRig.aiming = aiming || Time.time < fireUntil;
                }
                else
                {
                    // Lightweight procedural gait for the reduced enemy silhouette.
                    float gait = moving ? Mathf.Sin(t * 11f) * 0.42f : Mathf.Sin(t * 1.8f) * 0.025f;
                    if (mobileLeftArmPivot != null)
                        mobileLeftArmPivot.localRotation = Quaternion.Euler(gait * Mathf.Rad2Deg, 0f, 0f);
                    if (mobileRightArmPivot != null)
                        mobileRightArmPivot.localRotation = Quaternion.Euler(-gait * Mathf.Rad2Deg, 0f, 0f);
                    if (mobileLeftLegPivot != null)
                        mobileLeftLegPivot.localRotation = Quaternion.Euler(-gait * 0.85f * Mathf.Rad2Deg, 0f, 0f);
                    if (mobileRightLegPivot != null)
                        mobileRightLegPivot.localRotation = Quaternion.Euler(gait * 0.85f * Mathf.Rad2Deg, 0f, 0f);
                }
            }

            if (muzzle != null && Time.time < fireUntil)
                muzzle.localPosition = new Vector3(0.42f, 1.05f, 0.62f);
            else if (muzzle != null)
                muzzle.localPosition = new Vector3(0.42f, 1.05f, 0.56f);
        }


        private static CharacterStyle HeroFallbackStyle(int heroIndex)
        {
            switch (Mathf.Clamp(heroIndex, 0, 5))
            {
                case 1: return CharacterStyle.HeroAnahita;
                case 2: return CharacterStyle.Soldier;
                case 3: return CharacterStyle.RoyalScout;
                case 4: return CharacterStyle.SilkWarrior;
                case 5: return CharacterStyle.DesertKnight;
                default: return CharacterStyle.HeroArdeshir;
            }
        }

        private void EnsureImportedTacticalSoldier()
        {
            if (mobileHeroIndex == 0 && mobileModelRoot != null &&
                importedTacticalSoldier != null && !importedTacticalSoldier.Failed)
                return;
            if (mobileModelRoot != null)
            {
                mobileModelRoot.gameObject.SetActive(false);
                Destroy(mobileModelRoot.gameObject);
            }
            mobileCharacterRig = null;
            mobileLeftArmPivot = mobileRightArmPivot = null;
            mobileLeftLegPivot = mobileRightLegPivot = null;
            mobileModelRoot = new GameObject("MobilePlayerHero_0").transform;
            mobileModelRoot.SetParent(artRoot, false);
            mobileModelRoot.localPosition = Vector3.zero;
            mobileModelRoot.localRotation = Quaternion.identity;
            mobileModelRoot.localScale = Vector3.one;
            mobileHeroIndex = 0;
            proceduralHeroFallbackAttempted = false;
            mobileCharacterRig = CharacterModelFactory.Create(
                HeroFallbackStyle(0), mobileModelRoot, Vector3.zero, 1f);
            if (mobileCharacterRig != null)
            {
                mobileCharacterRig.moveSpeed01 = 0f;
                mobileCharacterRig.aiming = false;
            }
            importedTacticalSoldier = mobileModelRoot.gameObject.AddComponent<TacticalSoldierRuntimeModel>();
            importedTacticalSoldier.BeginLoad(mobileModelRoot, HeroModelFiles[0]);
            StartupCheckpoint.Set("AndroidSelectedHeroGLBRequested_" + HeroModelFiles[0]);
            if (sprite != null) sprite.enabled = mobileCharacterRig == null;
            if (shadowSprite != null) shadowSprite.enabled = mobileCharacterRig == null;
            StartupCheckpoint.Set("AndroidTacticalSoldierRequested");
        }

        private void ReplaceFailedImportedHeroWithProcedural()
        {
            int failedIndex = Mathf.Clamp(mobileHeroIndex, 0, 5);
            proceduralHeroFallbackAttempted = true;
            if (importedTacticalSoldier != null)
            {
                Destroy(importedTacticalSoldier);
                importedTacticalSoldier = null;
            }
            if (mobileCharacterRig != null)
            {
                mobileCharacterRig.gameObject.SetActive(true);
                mobileCharacterRig.moveSpeed01 = 0f;
                mobileCharacterRig.aiming = false;
                if (sprite != null) sprite.enabled = false;
                if (shadowSprite != null) shadowSprite.enabled = false;
                StartupCheckpoint.Set("AndroidProceduralOperatorFallbackReady_" + failedIndex);
                return;
            }
            if (mobileModelRoot != null)
            {
                mobileModelRoot.gameObject.SetActive(false);
                Destroy(mobileModelRoot.gameObject);
            }
            mobileModelRoot = null;
            mobileCharacterRig = CharacterModelFactory.Create(
                HeroFallbackStyle(failedIndex), artRoot, Vector3.zero, 1f);
            if (mobileCharacterRig == null)
            {
                Debug.LogError("PersiaWar: imported operator failed and procedural fallback could not be created.");
                if (sprite != null) sprite.enabled = true;
                if (shadowSprite != null) shadowSprite.enabled = true;
                return;
            }
            mobileModelRoot = mobileCharacterRig.transform;
            mobileModelRoot.localPosition = Vector3.zero;
            mobileHeroIndex = failedIndex;
            mobileCharacterRig.moveSpeed01 = 0f;
            mobileCharacterRig.aiming = false;
            if (sprite != null) sprite.enabled = false;
            if (shadowSprite != null) shadowSprite.enabled = false;
            StartupCheckpoint.Set("AndroidProceduralOperatorFallbackReady_" + failedIndex);
        }

        private void EnsureDetailedMobilePlayerCharacter(int heroIndex)
        {
            heroIndex = Mathf.Clamp(heroIndex, 0, 5);
            if (mobileModelRoot != null && mobileHeroIndex == heroIndex &&
                (mobileCharacterRig != null || importedTacticalSoldier != null))
                return;
            if (heroIndex == 0)
            {
                if (proceduralHeroFallbackAttempted && mobileCharacterRig != null && mobileHeroIndex == 0)
                    return;
                EnsureImportedTacticalSoldier();
                return;
            }
            if (mobileModelRoot != null)
            {
                mobileModelRoot.gameObject.SetActive(false);
                Destroy(mobileModelRoot.gameObject);
            }
            mobileModelRoot = new GameObject("MobilePlayerHero_" + heroIndex).transform;
            mobileModelRoot.SetParent(artRoot, false);
            mobileModelRoot.localPosition = Vector3.zero;
            mobileModelRoot.localRotation = Quaternion.identity;
            mobileModelRoot.localScale = Vector3.one;
            mobileCharacterRig = null;
            importedTacticalSoldier = null;
            proceduralHeroFallbackAttempted = false;
            mobileHeroIndex = heroIndex;
            mobileLeftArmPivot = mobileRightArmPivot = null;
            mobileLeftLegPivot = mobileRightLegPivot = null;

            CharacterStyle style = HeroFallbackStyle(heroIndex);
            mobileCharacterRig = CharacterModelFactory.Create(style, mobileModelRoot, Vector3.zero, 1f);
            if (mobileCharacterRig != null)
            {
                mobileCharacterRig.moveSpeed01 = 0f;
                mobileCharacterRig.aiming = false;
            }
            if (heroIndex < HeroModelFiles.Length)
            {
                importedTacticalSoldier = mobileModelRoot.gameObject.AddComponent<TacticalSoldierRuntimeModel>();
                importedTacticalSoldier.BeginLoad(mobileModelRoot, HeroModelFiles[heroIndex]);
                StartupCheckpoint.Set("AndroidSelectedHeroGLBRequested_" + HeroModelFiles[heroIndex]);
            }
            if (sprite != null) sprite.enabled = mobileCharacterRig == null;
            if (shadowSprite != null) shadowSprite.enabled = mobileCharacterRig == null;
            StartupCheckpoint.Set("AndroidDetailedHeroRequested_" + style);
        }

        private void EnsureMobile3DCharacter()
        {
            if (playerCharacter)
            {
                EnsureDetailedMobilePlayerCharacter(PlayerPrefs.GetInt("PW.SelectedHero", 0));
                return;
            }
            if (mobileModelRoot != null)
            {
                if (sprite != null) sprite.enabled = false;
                return;
            }

            mobileModelRoot = new GameObject("Mobile3DModel").transform;
            mobileModelRoot.SetParent(artRoot, false);
            mobileModelRoot.localPosition = Vector3.zero;
            mobileModelRoot.localRotation = Quaternion.identity;
            mobileModelRoot.localScale = Vector3.one;

            if (!playerCharacter)
            {
                // Android enemy silhouettes use a reduced primitive set to avoid a native
                // allocation spike when a wave is created. The player keeps the full model.
                mobileHead = CreateMobilePrimitive(PrimitiveType.Sphere, "Head", mobileModelRoot,
                    new Vector3(0f, 1.35f, 0f), new Vector3(0.62f, 0.62f, 0.62f));
                mobileBody = CreateMobilePrimitive(PrimitiveType.Capsule, "Body", mobileModelRoot,
                    new Vector3(0f, 0.72f, 0f), new Vector3(0.72f, 0.82f, 0.52f));
                mobileShirt = CreateMobilePrimitive(PrimitiveType.Cube, "Shirt", mobileModelRoot,
                    new Vector3(0f, 0.78f, 0f), new Vector3(0.78f, 0.42f, 0.56f));
                mobilePants = CreateMobilePrimitive(PrimitiveType.Cube, "Pants", mobileModelRoot,
                    new Vector3(0f, 0.28f, 0f), new Vector3(0.62f, 0.28f, 0.48f));
                mobileShoes = null;
                mobileHair = null;
                mobileArmor = null;
                mobileLeftArm = CreateMobileLimb("LeftArm", mobileModelRoot,
                    new Vector3(-0.47f, 0.76f, 0.03f), new Vector3(0.20f, 0.50f, 0.20f), out mobileLeftArmPivot);
                mobileRightArm = CreateMobileLimb("RightArm", mobileModelRoot,
                    new Vector3(0.47f, 0.76f, 0.03f), new Vector3(0.20f, 0.50f, 0.20f), out mobileRightArmPivot);
                mobileLeftLeg = CreateMobileLimb("LeftLeg", mobileModelRoot,
                    new Vector3(-0.18f, 0.27f, 0f), new Vector3(0.22f, 0.48f, 0.23f), out mobileLeftLegPivot);
                mobileRightLeg = CreateMobileLimb("RightLeg", mobileModelRoot,
                    new Vector3(0.18f, 0.27f, 0f), new Vector3(0.22f, 0.48f, 0.23f), out mobileRightLegPivot);
                mobilePack = null;
                mobileHelmet = CreateMobilePrimitive(PrimitiveType.Sphere, "Helmet", mobileModelRoot,
                    new Vector3(0f, 1.57f, 0.01f), new Vector3(0.70f, 0.38f, 0.66f));
                mobileVisor = null;
            }
            else
            {
                mobileHead = CreateMobilePrimitive(PrimitiveType.Sphere, "Head", mobileModelRoot,
                    new Vector3(0f, 1.35f, 0f), new Vector3(0.62f, 0.62f, 0.62f));
                mobileBody = CreateMobilePrimitive(PrimitiveType.Capsule, "Body", mobileModelRoot,
                    new Vector3(0f, 0.72f, 0f), new Vector3(0.72f, 0.82f, 0.52f));
                mobileShirt = CreateMobilePrimitive(PrimitiveType.Cube, "Shirt", mobileModelRoot,
                    new Vector3(0f, 0.78f, 0f), new Vector3(0.78f, 0.42f, 0.56f));
                mobilePants = CreateMobilePrimitive(PrimitiveType.Cube, "Pants", mobileModelRoot,
                    new Vector3(0f, 0.28f, 0f), new Vector3(0.62f, 0.28f, 0.48f));
                mobileShoes = CreateMobilePrimitive(PrimitiveType.Cube, "Shoes", mobileModelRoot,
                    new Vector3(0f, 0.05f, 0f), new Vector3(0.78f, 0.14f, 0.56f));
                mobileHair = CreateMobilePrimitive(PrimitiveType.Cylinder, "Hair", mobileModelRoot,
                    new Vector3(0f, 1.67f, 0f), new Vector3(0.48f, 0.16f, 0.48f));
                mobileArmor = CreateMobilePrimitive(PrimitiveType.Cube, "Armor", mobileModelRoot,
                    new Vector3(0f, 0.92f, 0.10f), new Vector3(0.66f, 0.48f, 0.20f));
                mobileLeftArm = CreateMobileLimb("LeftArm", mobileModelRoot,
                    new Vector3(-0.47f, 0.76f, 0.03f), new Vector3(0.20f, 0.50f, 0.20f), out mobileLeftArmPivot);
                mobileRightArm = CreateMobileLimb("RightArm", mobileModelRoot,
                    new Vector3(0.47f, 0.76f, 0.03f), new Vector3(0.20f, 0.50f, 0.20f), out mobileRightArmPivot);
                mobileLeftLeg = CreateMobileLimb("LeftLeg", mobileModelRoot,
                    new Vector3(-0.18f, 0.27f, 0f), new Vector3(0.22f, 0.48f, 0.23f), out mobileLeftLegPivot);
                mobileRightLeg = CreateMobileLimb("RightLeg", mobileModelRoot,
                    new Vector3(0.18f, 0.27f, 0f), new Vector3(0.22f, 0.48f, 0.23f), out mobileRightLegPivot);
                mobilePack = CreateMobilePrimitive(PrimitiveType.Cube, "Backpack", mobileModelRoot,
                    new Vector3(0f, 0.88f, -0.30f), new Vector3(0.46f, 0.55f, 0.20f));
                mobileHelmet = CreateMobilePrimitive(PrimitiveType.Sphere, "Helmet", mobileModelRoot,
                    new Vector3(0f, 1.57f, 0.01f), new Vector3(0.70f, 0.38f, 0.66f));
                mobileVisor = CreateMobilePrimitive(PrimitiveType.Cube, "Visor", mobileModelRoot,
                    new Vector3(0f, 1.49f, 0.31f), new Vector3(0.44f, 0.15f, 0.10f));
                mobileFemaleHairLeft = CreateMobilePrimitive(PrimitiveType.Capsule, "AnahitaLongHairLeft", mobileModelRoot,
                    new Vector3(-0.25f, 1.16f, -0.06f), new Vector3(0.14f, 0.32f, 0.16f));
                mobileFemaleHairRight = CreateMobilePrimitive(PrimitiveType.Capsule, "AnahitaLongHairRight", mobileModelRoot,
                    new Vector3(0.25f, 1.16f, -0.06f), new Vector3(0.14f, 0.32f, 0.16f));
                mobileFemaleHairCap = CreateMobilePrimitive(PrimitiveType.Sphere, "AnahitaHairCap", mobileModelRoot,
                    new Vector3(0f, 1.60f, -0.015f), new Vector3(0.37f, 0.23f, 0.34f));
                mobileFemaleHairLeft.enabled = false;
                mobileFemaleHairRight.enabled = false;
                mobileFemaleHairCap.enabled = false;

                // A light fantasy field-armor layer adds readable shape at the
                // isometric camera distance. These are render-only children of the
                // existing rig; collision and movement remain unchanged.
                mobileChestBadge = CreateMobilePrimitive(PrimitiveType.Cube, "ChestBadge",
                    mobileModelRoot, new Vector3(0f, 0.96f, 0.315f), new Vector3(0.16f, 0.16f, 0.035f));
                mobileChestBadge.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                mobileChestStripe = CreateMobilePrimitive(PrimitiveType.Cube, "ChestStripe",
                    mobileModelRoot, new Vector3(0f, 0.77f, 0.302f), new Vector3(0.42f, 0.055f, 0.035f));
                mobileBelt = CreateMobilePrimitive(PrimitiveType.Cube, "UtilityBelt",
                    mobileModelRoot, new Vector3(0f, 0.48f, 0.015f), new Vector3(0.66f, 0.105f, 0.57f));
                mobileBeltBuckle = CreateMobilePrimitive(PrimitiveType.Cube, "BeltBuckle",
                    mobileModelRoot, new Vector3(0f, 0.48f, 0.315f), new Vector3(0.13f, 0.105f, 0.045f));

                mobileLeftShoulderPlate = CreateMobilePrimitive(PrimitiveType.Cube, "LeftShoulderPlate",
                    mobileLeftArm.transform, new Vector3(0f, 0.30f, 0f), new Vector3(1.20f, 0.42f, 1.12f));
                mobileRightShoulderPlate = CreateMobilePrimitive(PrimitiveType.Cube, "RightShoulderPlate",
                    mobileRightArm.transform, new Vector3(0f, 0.30f, 0f), new Vector3(1.20f, 0.42f, 1.12f));
                mobileLeftForearmGuard = CreateMobilePrimitive(PrimitiveType.Cube, "LeftForearmGuard",
                    mobileLeftArm.transform, new Vector3(0f, -0.30f, 0.12f), new Vector3(1.08f, 0.25f, 1.05f));
                mobileRightForearmGuard = CreateMobilePrimitive(PrimitiveType.Cube, "RightForearmGuard",
                    mobileRightArm.transform, new Vector3(0f, -0.30f, 0.12f), new Vector3(1.08f, 0.25f, 1.05f));

                mobileLeftKneeGuard = CreateMobilePrimitive(PrimitiveType.Cube, "LeftKneeGuard",
                    mobileLeftLeg.transform, new Vector3(0f, 0.10f, 0.72f), new Vector3(0.94f, 0.34f, 0.34f));
                mobileRightKneeGuard = CreateMobilePrimitive(PrimitiveType.Cube, "RightKneeGuard",
                    mobileRightLeg.transform, new Vector3(0f, 0.10f, 0.72f), new Vector3(0.94f, 0.34f, 0.34f));

                mobilePackPouchLeft = CreateMobilePrimitive(PrimitiveType.Cube, "PackPouchLeft",
                    mobilePack.transform, new Vector3(-0.56f, 0.02f, 0.18f), new Vector3(0.42f, 0.55f, 0.82f));
                mobilePackPouchRight = CreateMobilePrimitive(PrimitiveType.Cube, "PackPouchRight",
                    mobilePack.transform, new Vector3(0.56f, 0.02f, 0.18f), new Vector3(0.42f, 0.55f, 0.82f));
            }

            // Art's transparent sprite was rendered over the opaque 3D model.
            // Hide only that sprite on mobile so head, torso, both arms, both legs,
            // boots, armor, backpack and character-specific details are visible.
            if (sprite != null)
                sprite.enabled = false;

            Renderer[] parts =
            {
                mobileHead, mobileBody, mobileShirt, mobilePants, mobileShoes, mobileHair,
                mobileArmor, mobileLeftArm, mobileRightArm, mobileLeftLeg, mobileRightLeg,
                mobilePack, mobileHelmet, mobileVisor,
                mobileFemaleHairLeft, mobileFemaleHairRight, mobileFemaleHairCap,
                mobileChestBadge, mobileChestStripe, mobileBelt, mobileBeltBuckle,
                mobileLeftShoulderPlate, mobileRightShoulderPlate,
                mobileLeftForearmGuard, mobileRightForearmGuard,
                mobileLeftKneeGuard, mobileRightKneeGuard,
                mobilePackPouchLeft, mobilePackPouchRight
            };
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                parts[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                parts[i].receiveShadows = false;
            }

            if (sprite != null)
                sprite.enabled = false;
            if (shadowSprite != null)
                shadowSprite.enabled = false;

            if (playerCharacter)
                ApplyMobilePlayerColors(0);
            else
                ApplyMobileEnemyColors(archetype);

            if (!playerCharacter)
                StartupCheckpoint.Set("AndroidEnemyVisualReady");

            transform.localScale = Vector3.one;
            StartupCheckpoint.Set("Mobile3DCharacterReady");
        }

        private Renderer CreateMobileLimb(string partName, Transform parent,
            Vector3 capsuleCenter, Vector3 capsuleScale, out Transform pivot)
        {
            GameObject pivotObject = new GameObject(partName + "Pivot");
            pivot = pivotObject.transform;
            pivot.SetParent(parent, false);
            float halfHeight = capsuleScale.y * 0.5f;
            pivot.localPosition = capsuleCenter + Vector3.up * halfHeight;
            return CreateMobilePrimitive(PrimitiveType.Capsule, partName, pivot,
                new Vector3(0f, -halfHeight, 0f), capsuleScale);
        }

        private Renderer CreateMobilePrimitive(
            PrimitiveType primitiveType,
            string partName,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale)
        {
            GameObject part = GameObject.CreatePrimitive(primitiveType);
            part.name = partName;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;

            Collider collider = part.GetComponent<Collider>();
            if (collider != null)
                Destroy(collider);

            Renderer renderer = part.GetComponent<Renderer>();
            if (renderer != null)
                renderer.sharedMaterial = RuntimeMaterialFactory.Create(
                    "Mobile_" + partName,
                    Color.white);

            return renderer;
        }

        private void ApplyMobilePlayerColors(int heroIndex)
        {
            bool isAnahita = heroIndex == 1;
            Color shirtColor = isAnahita ? new Color(0.82f, 0.22f, 0.50f)
                : heroIndex == 0 ? new Color(0.08f, 0.26f, 0.52f)
                : heroIndex == 2 ? new Color(0.10f, 0.42f, 0.52f)
                : heroIndex == 3 ? new Color(0.16f, 0.46f, 0.24f)
                : heroIndex == 4 ? new Color(0.42f, 0.16f, 0.46f)
                : new Color(0.48f, 0.32f, 0.08f);

            Color hairColor = heroIndex == 0
                ? new Color(0.56f, 0.20f, 0.08f)
                : new Color(0.10f, 0.055f, 0.035f);

            // Restore the common base measurements first; selecting another hero
            // after Anahita must not leave the smaller silhouette or dress behind.
            if (mobileHead != null)
                mobileHead.transform.localScale = new Vector3(0.62f, 0.62f, 0.62f);
            if (mobileBody != null)
                mobileBody.transform.localScale = new Vector3(0.72f, 0.82f, 0.52f);
            if (mobileShirt != null)
                mobileShirt.transform.localScale = new Vector3(0.78f, 0.42f, 0.56f);
            if (mobileLeftArm != null)
            {
                mobileLeftArm.transform.localPosition = new Vector3(-0.47f, 0.76f, 0.03f);
                mobileLeftArm.transform.localScale = new Vector3(0.20f, 0.50f, 0.20f);
            }
            if (mobileRightArm != null)
            {
                mobileRightArm.transform.localPosition = new Vector3(0.47f, 0.76f, 0.03f);
                mobileRightArm.transform.localScale = new Vector3(0.20f, 0.50f, 0.20f);
            }
            if (mobileHair != null)
                mobileHair.transform.localScale = new Vector3(0.48f, 0.16f, 0.48f);
            if (mobileModelRoot != null)
                mobileModelRoot.localScale = isAnahita ? Vector3.one * 0.82f : Vector3.one;

            SetRendererColor(mobileHead, new Color(0.78f, 0.53f, 0.34f));
            SetRendererColor(mobileBody, shirtColor * 0.85f);
            SetRendererColor(mobileShirt, shirtColor);
            SetRendererColor(mobilePants, isAnahita ? new Color(0.70f, 0.17f, 0.43f) : new Color(0.08f, 0.12f, 0.20f));
            SetRendererColor(mobileShoes, new Color(0.10f, 0.11f, 0.13f));
            SetRendererColor(mobileHair, hairColor);
            SetRendererColor(mobileArmor, Color.Lerp(shirtColor, Color.white, 0.16f));
            SetRendererColor(mobileLeftArm, shirtColor);
            SetRendererColor(mobileRightArm, shirtColor);
            SetRendererColor(mobileLeftLeg, isAnahita ? new Color(0.70f, 0.17f, 0.43f) : new Color(0.08f, 0.12f, 0.20f));
            SetRendererColor(mobileRightLeg, isAnahita ? new Color(0.70f, 0.17f, 0.43f) : new Color(0.08f, 0.12f, 0.20f));
            SetRendererColor(mobilePack, new Color(0.07f, 0.09f, 0.12f));
            SetRendererColor(mobileHelmet, new Color(0.13f, 0.16f, 0.19f));
            SetRendererColor(mobileVisor, new Color(0.18f, 0.48f, 0.58f));

            // Keep each hero's established outfit palette; add contrast only to
            // the armor trim, belt and small chest emblem.
            Color armorEdge = Color.Lerp(shirtColor, Color.white, 0.22f);
            Color armorShadow = Color.Lerp(shirtColor, new Color(0.025f, 0.04f, 0.065f), 0.42f);
            Color trouserColor = isAnahita ? new Color(0.70f, 0.17f, 0.43f) : new Color(0.08f, 0.12f, 0.20f);
            SetRendererColor(mobileChestBadge, new Color(0.92f, 0.70f, 0.25f));
            SetRendererColor(mobileChestStripe, armorShadow);
            SetRendererColor(mobileBelt, new Color(0.055f, 0.065f, 0.075f));
            SetRendererColor(mobileBeltBuckle, new Color(0.84f, 0.61f, 0.20f));
            SetRendererColor(mobileLeftShoulderPlate, armorEdge);
            SetRendererColor(mobileRightShoulderPlate, armorEdge);
            SetRendererColor(mobileLeftForearmGuard, armorShadow);
            SetRendererColor(mobileRightForearmGuard, armorShadow);
            SetRendererColor(mobileLeftKneeGuard, Color.Lerp(trouserColor, Color.white, 0.16f));
            SetRendererColor(mobileRightKneeGuard, Color.Lerp(trouserColor, Color.white, 0.16f));
            SetRendererColor(mobilePackPouchLeft, new Color(0.07f, 0.09f, 0.12f));
            SetRendererColor(mobilePackPouchRight, new Color(0.07f, 0.09f, 0.12f));

            if (isAnahita)
            {
                // Smaller shoulders, a narrower torso, a slightly smaller head and a
                // skirt-shaped lower garment give her a more feminine silhouette.
                if (mobileHead != null)
                    mobileHead.transform.localScale = new Vector3(0.56f, 0.58f, 0.55f);
                if (mobileBody != null)
                    mobileBody.transform.localScale = new Vector3(0.62f, 0.75f, 0.46f);
                if (mobileShirt != null)
                {
                    mobileShirt.transform.localPosition = new Vector3(0f, 0.79f, 0f);
                    mobileShirt.transform.localScale = new Vector3(0.65f, 0.40f, 0.48f);
                }
                if (mobileLeftArm != null)
                    mobileLeftArm.transform.localScale = new Vector3(0.16f, 0.43f, 0.17f);
                if (mobileRightArm != null)
                    mobileRightArm.transform.localScale = new Vector3(0.16f, 0.43f, 0.17f);
                if (mobileHair != null)
                    mobileHair.transform.localScale = new Vector3(0.52f, 0.18f, 0.52f);
            }

            if (mobilePants != null)
            {
                mobilePants.transform.localPosition = isAnahita
                    ? new Vector3(0f, 0.37f, 0f)
                    : new Vector3(0f, 0.28f, 0f);
                mobilePants.transform.localScale = isAnahita
                    ? new Vector3(0.66f, 0.38f, 0.52f)
                    : new Vector3(0.62f, 0.28f, 0.48f);
            }
            if (mobileHelmet != null) mobileHelmet.enabled = !isAnahita;
            if (mobileVisor != null) mobileVisor.enabled = !isAnahita;
            if (mobileArmor != null) mobileArmor.enabled = !isAnahita;
            if (mobilePack != null) mobilePack.enabled = !isAnahita;
            if (mobilePackPouchLeft != null) mobilePackPouchLeft.enabled = !isAnahita;
            if (mobilePackPouchRight != null) mobilePackPouchRight.enabled = !isAnahita;
            if (mobileFemaleHairLeft != null)
            {
                mobileFemaleHairLeft.enabled = isAnahita;
                SetRendererColor(mobileFemaleHairLeft, hairColor);
            }
            if (mobileFemaleHairRight != null)
            {
                mobileFemaleHairRight.enabled = isAnahita;
                SetRendererColor(mobileFemaleHairRight, hairColor);
            }
            if (mobileFemaleHairCap != null)
            {
                mobileFemaleHairCap.enabled = isAnahita;
                SetRendererColor(mobileFemaleHairCap, hairColor);
            }
        }

        private void ApplyMobileEnemyColors(int archetypeIndex)
        {
            Color body = archetypeIndex == 1 ? new Color(0.48f, 0.15f, 0.12f)
                : archetypeIndex == 2 ? new Color(0.18f, 0.34f, 0.18f)
                : new Color(0.32f, 0.20f, 0.42f);

            SetRendererColor(mobileHead, new Color(0.66f, 0.43f, 0.28f));
            SetRendererColor(mobileBody, body * 0.85f);
            SetRendererColor(mobileShirt, body);
            SetRendererColor(mobilePants, new Color(0.09f, 0.09f, 0.12f));
            SetRendererColor(mobileLeftLeg, new Color(0.09f, 0.09f, 0.12f));
            SetRendererColor(mobileRightLeg, new Color(0.09f, 0.09f, 0.12f));
            SetRendererColor(mobileShoes, new Color(0.07f, 0.07f, 0.08f));
            SetRendererColor(mobileHair, new Color(0.08f, 0.06f, 0.05f));
        }

        private static void SetRendererColor(Renderer renderer, Color color)
        {
            if (renderer == null) return;
            renderer.sharedMaterial = RuntimeMaterialFactory.Create(
                "MobileCharacterColor", color);
        }

        private void EnsurePresentation()
        {
            if (artRoot == null)
            {
                GameObject art = new GameObject("Art");
                art.transform.SetParent(transform, false);
                artRoot = art.transform;
            }

            if (sprite == null)
            {
                sprite = artRoot.GetComponent<SpriteRenderer>();
                if (sprite == null)
                    sprite = artRoot.gameObject.AddComponent<SpriteRenderer>();

                sprite.sortingOrder = 20;
                sprite.maskInteraction = SpriteMaskInteraction.None;
                baseLocalPosition = Vector3.zero;

                shadowSprite = new GameObject("CharacterShadow").AddComponent<SpriteRenderer>();
                shadowSprite.transform.SetParent(artRoot, false);
                shadowSprite.transform.localPosition = new Vector3(0.10f, -0.48f, 0f);
                shadowSprite.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                shadowSprite.transform.localScale = new Vector3(0.78f, 0.28f, 1f);
                shadowSprite.sortingOrder = 19;
                shadowSprite.color = new Color(0f, 0f, 0f, 0.30f);
                shadowSprite.maskInteraction = SpriteMaskInteraction.None;
            }

            if (muzzle == null)
            {
                GameObject muzzleObject = new GameObject("WeaponMuzzle");
                muzzleObject.transform.SetParent(transform, false);
                muzzle = muzzleObject.transform;
                muzzle.localPosition = new Vector3(0.42f, 1.05f, 0.56f);
            }

        }

        private void LoadCharacterSprite()
        {
            string resource = playerCharacter
                ? HeroResource
                : $"PersianCharacters/Enemy_0{archetype}";

            // The PNG assets are already imported by Unity as Sprite assets. Load the
            // Sprite object directly instead of reading the texture and constructing a
            // new Sprite at runtime. This keeps Android match activation on the imported
            // asset path and avoids a second CPU/GPU sprite-allocation step.
            Sprite loaded;
            if (!SpriteCache.TryGetValue(resource, out loaded) || loaded == null)
            {
                loaded = Resources.Load<Sprite>(resource);
                if (loaded != null)
                    SpriteCache[resource] = loaded;
            }

            if (loaded == null)
            {
                Debug.LogError($"Missing character sprite resource: Resources/{resource}.png");
                StartupCheckpoint.Set("CharacterSpriteMissing");
                sprite.sprite = null;
                return;
            }

            sprite.sprite = loaded;
            if (shadowSprite != null)
            {
                shadowSprite.sprite = loaded;
                shadowSprite.color = new Color(0f, 0f, 0f, 0.30f);
            }
            sprite.color = Color.white;
            ApplyScale();
            StartupCheckpoint.Set(playerCharacter ? "PlayerSpriteReady" : "EnemySpriteReady");
        }

        private void ApplyScale()
        {
            float scale = archetype == 3 ? 1.16f : archetype == 2 ? 1.05f : 1f;
            transform.localScale = playerCharacter
                ? Vector3.one * 1.06f
                : Vector3.one * scale;
        }

        private ParticleSystem CreateMuzzleFlash()
        {
            GameObject go = new GameObject("MuzzleFlash");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0.42f, 1.05f, 0.66f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.06f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.035f, 0.055f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.maxParticles = 6;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 3, 4) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.03f;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.75f, 0.18f), 0f), new GradientColorKey(new Color(1f, 0.2f, 0.03f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = gradient;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }
    }
}
