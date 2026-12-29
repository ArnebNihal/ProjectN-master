// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity
// Original Author: Gavin Clayton (interkarma@dfworkshop.net)
// Contributors:    TheLacus
// 
// Notes:
//

#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using System.IO;
using System.Collections.Generic;
using DaggerfallConnect;
using DaggerfallConnect.Utility;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Utility.AssetInjection;
using Newtonsoft.Json;
using DaggerfallWorkshop.Utility;
using System.Linq;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// The component that handles graphics for a mobile person.
    /// </summary>
    /// <remarks>
    /// Implementations should be added to a prefab named "MobilePersonAsset" bundled with a mod.
    /// This prefab acts as a provider for all custom npcs graphics. This allows mods to replace classic
    /// <see cref="MobilePersonBillboard"/> with 3d models or other alternatives.
    /// The actual graphic asset for specific npc should be loaded when requested by <see cref="SetPerson"/>.
    /// </remarks>
    public abstract class MobilePersonAsset : MonoBehaviour
    {
        /// <summary>
        /// Trigger collider used for interaction with player. The collider should be altered to enclose the entire npc mesh when
        /// <see cref="SetPerson"/> is called. A sign of badly setup collider is misbehaviour of idle state and talk functionalities.
        /// </summary>
        protected internal CapsuleCollider Trigger { get; internal set; }

        /// <summary>
        /// Gets or sets idle state. Daggerfall NPCs are either in or motion or idle facing player.
        /// This only controls animation state, actual motion is handled by <see cref="MobilePersonMotor"/>.
        /// </summary>
        public abstract bool IsIdle { get; set; }

        /// <summary>
        /// Setup this person based on race, gender and outfit variant. Enitities in a npcs pool can be recycled
        /// when out of range, meaning that this method can be called more than once with different parameters.
        /// </summary>
        /// <param name="race">Race of target npc.</param>
        /// <param name="gender">Gender of target npc.</param>
        /// <param name="personVariant">Which basic outfit does the person wear.</param>
        /// <param name="isGuard">True if this npc is a city watch guard.</param>
        public abstract void SetPerson(Races race, Genders gender, ref int personVariant, bool isGuard, int personFaceVariant, out int faceRecordId);

        /// <summary>
        /// Gets size of asset used by this person (i.e size of bounds). Used to adjust position on terrain.
        /// </summary>
        /// <returns>Size of npc.</returns>
        public abstract Vector3 GetSize();

        /// <summary>
        /// Gets a bitmask that provides all the layers used by this asset.
        /// </summary>
        /// <returns>A layer mask.</returns>
        public virtual int GetLayerMask()
        {
            return 1 << gameObject.layer;
        }
    }

    /// <summary>
    /// Billboard class for classic wandering NPCs found in town environments.
    /// </summary>
#if UNITY_EDITOR
    [ExecuteInEditMode]
#endif
    [RequireComponent(typeof(MeshFilter))]
    [RequireComponent(typeof(MeshRenderer))]
    public class MobilePersonBillboard : MobilePersonAsset
    {
        #region Fields

        const int numberOrientations = 8;
        const float anglePerOrientation = 360f / numberOrientations;

        Vector3 cameraPosition;
        Camera mainCamera = null;
        MeshFilter meshFilter = null;
        MeshRenderer meshRenderer = null;
        float facingAngle;
        int lastOrientation;
        AnimStates currentAnimState;

        Vector2[] recordSizes;
        int[] recordFrames;
        Rect[] atlasRects;
        RecordIndex[] atlasIndices;
        MobileAnimation[] stateAnims;
        MobileAnimation[] moveAnims;
        MobileAnimation[] idleAnims;
        MobileBillboardImportedTextures importedTextures;
        int currentFrame = 0;

        float animSpeed;
        float animTimer = 0;

        bool isUsingGuardTexture = false;
        bool hasPendingPersonRequest;
        int pendingArchive;
        int pendingPersonVariant;
        int pendingFaceRecordId;
        int pendingFaceVariant;
        Races pendingRace;
        Genders pendingGender;
        bool pendingGuard;
        Material ownedMaterial;
        Mesh ownedMesh;

        #endregion

        #region Textures

        int[] maleBretonTextures = new int[] { 300, 600, 100, 400 };
        int[] maleBretonDesertTextures = new int[] { -1, -1, -1, -1 };
        int[] maleBretonMountainTextures = new int[] { -1, 400, -1, -1 };
        int[] maleBretonColdTextures = new int[] { 100, -1, -1, -1 };

        int[] femaleBretonTextures = new int[] { 0, 100, 200, 300, 400, 500 };  // { 453, 454, 455, 456 }
        int[] femaleBretonDesertTextures = new int[] { };
        int[] femaleBretonMountainTextures = new int[] { 0, 0, -1, 0 };
        int[] femaleBretonColdTextures = new int[] { -1, -1, 0, -1 };

        int[] maleRedguardTextures = new int[] { 0, 300, 400, 600 };
        int[] maleRedguardDesertTextures = new int[] { 0, 100, 800, 900 };    // { 381, 382, 383, 384 }
        int[] maleRedguardMountainTextures = new int[] { 100, 500, 400, 200 };
        int[] maleRedguardColdTextures = new int[] { 400, 500, 400, 400 };

        int[] femaleRedguardTextures = new int[] { 0, 100, 200, 300 };   // { 395, 396, 397, 398 }
        int[] femaleRedguardDesertTextures = new int[] { 0, -1, -1, -1 };  // { 395, 396, 397, 398 }
        int[] femaleRedguardMountainTextures = new int[] { 0, -1, -1, -1 };
        int[] femaleRedguardColdTextures = new int[] { -1, 100, 100, 300 };

        int[] maleNordTextures = new int[] { -1, 800, -1, -1 };  // { 387, 388, 389, 390 }
        int[] maleNordDesertTextures = new int[] { -1, -1, -1, -1 };
        int[] maleNordMountainTextures = new int[] { 100, -1, 300, -1 };
        int[] maleNordColdTextures = new int[] { 700, 400, 500, 900 };

        int[] femaleNordTextures = new int[] { 0, -1, -1, -1 };    // { 392, 393, 451, 452 }
        int[] femaleNordDesertTextures = new int[] { -1, -1, -1, -1 };
        int[] femaleNordMountainTextures = new int[] { -1, 0, 100, 0 };
        int[] femaleNordColdTextures = new int[] { -1, 0, -1, 0 };

        int[] maleDarkElfTextures = new int[] { 0400001,
                                                0400101, 0400102, 0400103 };
        int[] maleDarkElfDesertTextures = new int[] { 0410001,
                                                      0410101, 0410102, 0410103 };
        int[] maleDarkElfMountainTextures = new int[] { };
        int[] maleDarkElfColdTextures = new int[] { };
        int[] femaleDarkElfTextures = new int[] { 5400001,
                                                  5400101, 5400102 };
        int[] femaleDarkElfDesertTextures = new int[] { 5410001,
                                                       5410101, 5410102, 5410103 };
        int[] femaleDarkElfMountainTextures = new int[] { };
        int[] femaleDarkElfColdTextures = new int[] { };

        int[] maleOrcTextures = new int[] { 1000001 };
        int[] femaleOrcTextures = new int[] { 6000001 };

        int[] guardTextures = { 3990100, 3990017, 3990020, 3990023, 3990200, 3990016 };

        int[] maleBretonFaceRecordIndex = new int[] { 192, 216, 288, 240 };     // matching texture 385, 386, 391, 394 from MobilePersonBillboard class texture definition
        int[] femaleBretonFaceRecordIndex = new int[] { 72, 72, 24, 72, 72, 72 };       // matching texture 453, 454, 455, 456 from MobilePersonBillboard class texture definition

        int[] maleRedguardFaceRecordIndex = new int[] { 336, 312, 336, 336 };   // matching textures 381, 382, 383, 384 from MobilePersonBillboard class texture definition
        int[] femaleRedguardFaceRecordIndex = new int[] { 144, 120, 120, 96 };  // matching texture 395, 396, 397, 398 from MobilePersonBillboard class texture definition

        int[] maleNordFaceRecordIndex = new int[] { 240, 264, 168, 192 };       // matching texture 387, 388, 389, 390 from MobilePersonBillboard class texture definition
        int[] femaleNordFaceRecordIndex = new int[] { 72, 0, 48, 0 };          // matching texture 392, 393, 451, 452 from MobilePersonBillboard class texture definition

        int[] maleOrcFaceRecordIndex = new int[] { 0, 5, 10, 0 };
        int[] femaleOrcFaceRecordIndex = new int[] { 15, 20, 25, 15 };

        int[,] femaleBretonFaceBodyIndex = new int[,]
        {
            { 1, 2, 3, 5, 7, 102, 101, 11, 9, 103, 104, 4, 8, 6, 12, 15, 10, 14, 13, 106, 107, 105, 201, 202 },
            { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 },
            { 1, 2, 3, 5, 7, 102, 101, 11, 9, 103, 104, 4, 8, 6, 12, 18, 10, 17, 14, 15, 106, 105, 13, 16 },
            { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 }
        };

        #endregion

        #region Animations

        const int IdleAnimSpeed = 1;
        const int MoveAnimSpeed = 4;
        static MobileAnimation[] IdleAnims = new MobileAnimation[]
        {
            new MobileAnimation() {Record = 5, FramePerSecond = IdleAnimSpeed, FlipLeftRight = false},          // Idle
        };

        static MobileAnimation[] IdleAnimsGuard = new MobileAnimation[]
        {
            new MobileAnimation() {Record = 15, FramePerSecond = IdleAnimSpeed, FlipLeftRight = false},          // Guard idle
        };

        static MobileAnimation[] MoveAnims = new MobileAnimation[]
        {
            new MobileAnimation() {Record = 0, FramePerSecond = MoveAnimSpeed, FlipLeftRight = false},          // Facing south (front facing player)
            new MobileAnimation() {Record = 1, FramePerSecond = MoveAnimSpeed, FlipLeftRight = false},          // Facing south-west
            new MobileAnimation() {Record = 2, FramePerSecond = MoveAnimSpeed, FlipLeftRight = false},          // Facing west
            new MobileAnimation() {Record = 3, FramePerSecond = MoveAnimSpeed, FlipLeftRight = false},          // Facing north-west
            new MobileAnimation() {Record = 4, FramePerSecond = MoveAnimSpeed, FlipLeftRight = false},          // Facing north (back facing player)
            new MobileAnimation() {Record = 3, FramePerSecond = MoveAnimSpeed, FlipLeftRight = true},           // Facing north-east
            new MobileAnimation() {Record = 2, FramePerSecond = MoveAnimSpeed, FlipLeftRight = true},           // Facing east
            new MobileAnimation() {Record = 1, FramePerSecond = MoveAnimSpeed, FlipLeftRight = true},           // Facing south-east
        };

        enum AnimStates
        {
            Idle,           // Idle facing player
            Move,           // Moving
        }

        #endregion

        #region Properties

        /// <summary>
        /// Gets or sets idle state.
        /// Daggerfall NPCs are either in or motion or idle facing player.
        /// This only controls anim state, actual motion is handled by MobilePersonMotor.
        /// </summary>
        public sealed override bool IsIdle
        {
            get { return (currentAnimState == AnimStates.Idle); }
            set { SetIdle(value); }
        }

        #endregion

        #region Unity

        private void Start()
        {
            if (Application.isPlaying)
            {
                // Get component references
                mainCamera = GameManager.Instance.MainCamera;
                meshFilter = GetComponent<MeshFilter>();
            }

            // Mobile NPC shadows if enabled
            if (DaggerfallUnity.Settings.MobileNPCShadows)
                GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.TwoSided;
        }

        private void Update()
        {
            if (stateAnims == null || stateAnims.Length == 0)
                return;

            // Rotate to face camera in game
            if (mainCamera && Application.isPlaying)
            {
                // Rotate billboard based on camera facing
                cameraPosition = mainCamera.transform.position;
                Vector3 viewDirection = -new Vector3(mainCamera.transform.forward.x, 0, mainCamera.transform.forward.z);
                transform.LookAt(transform.position + viewDirection);

                // Orient based on camera position
                UpdateOrientation();

                // Tick animations
                animTimer += Time.deltaTime;
                if (animTimer > 1f / animSpeed)
                {
                    if (++currentFrame >= stateAnims[0].NumFrames)
                        currentFrame = 0;

                    UpdatePerson(lastOrientation);
                    animTimer = 0;
                }
            }
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// Setup this person based on race and gender.
        /// </summary>
        public override void SetPerson(Races race, Genders gender, ref int personVariant, bool isGuard, int personFaceVariant, out int faceRecordId)
        {
            // Compatibility wrapper. PopulationManager uses TrySetPerson so it
            // can keep the pooled NPC inactive while custom textures prepare.
            TrySetPerson(race, gender, ref personVariant, isGuard, personFaceVariant, out faceRecordId);
        }

        /// <summary>
        /// Prepare and apply this person's billboard. Returns false while a custom
        /// mobile archive is still loading incrementally; retry next frame.
        /// </summary>
        public bool TrySetPerson(Races race, Genders gender, ref int personVariant, bool isGuard, int personFaceVariant, out int faceRecordId)
        {
            if (hasPendingPersonRequest)
            {
                if (race == pendingRace && gender == pendingGender &&
                    isGuard == pendingGuard && personFaceVariant == pendingFaceVariant)
                {
                    personVariant = pendingPersonVariant;
                    faceRecordId = pendingFaceRecordId;
                    return TryFinishPendingPerson(out faceRecordId);
                }
                // A new identity request supersedes an unfinished one.
                CancelPendingPerson();
            }

            faceRecordId = -1;
            ClearPersonState();
            ClearBillboardVisuals();
            hasPendingPersonRequest = false;
            pendingArchive = -1;

            if (race == Races.None)
                return true;

            int texture = 0;
            bool isGuardTexture = isGuard;
            MapsFile.Climates climate = (MapsFile.Climates)GameManager.Instance.PlayerGPS.CurrentClimateIndex;
            DaggerfallDateTime.Seasons season = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.GenericSeasonValue;

            if (isGuard)
            {
                if (personVariant < 0 || personVariant >= guardTextures.Length)
                    return true;
                texture = guardTextures[personVariant];

                // Guards use dedicated body sprites, but still need a valid common
                // face record for the talk-window portrait.
                int[] guardFaceRecords = GetFaceRecordArray(race, gender);
                faceRecordId = guardFaceRecords[0] + Mathf.Clamp(personFaceVariant, 0, 23);
            }
            else
            {
                texture = GetTextureNumber(race, climate, season, gender, ref personVariant, personFaceVariant, out faceRecordId);
            }

            if (texture < 0)
                return true;

            pendingArchive = texture;
            pendingPersonVariant = personVariant;
            pendingFaceRecordId = faceRecordId;
            pendingFaceVariant = personFaceVariant;
            pendingRace = race;
            pendingGender = gender;
            pendingGuard = isGuardTexture;
            hasPendingPersonRequest = true;

            if (texture >= 100000)
                TextureReplacement.RequestCustomMobileArchive(texture);
            return TryFinishPendingPerson(out faceRecordId);
        }

        public void CancelPendingPerson()
        {
            hasPendingPersonRequest = false;
            pendingArchive = -1;
            ClearPersonState();
            ClearBillboardVisuals();
        }

        private bool TryFinishPendingPerson(out int faceRecordId)
        {
            faceRecordId = pendingFaceRecordId;
            if (!hasPendingPersonRequest)
                return true;

            if (pendingArchive >= 100000)
            {
                CustomMobileArchiveAsset asset;
                if (!TextureReplacement.TryGetPreparedCustomMobileArchive(pendingArchive, out asset))
                    return false;

                hasPendingPersonRequest = false;
                if (asset.Failed)
                {
                    recordSizes = new Vector2[0];
                    recordFrames = new int[0];
                    return true;
                }
                recordSizes = asset.RecordSizes;
                recordFrames = asset.RecordFrames;
                importedTextures = asset.Imported;
                isUsingGuardTexture = pendingGuard;
            }
            else
            {
                hasPendingPersonRequest = false;
                isUsingGuardTexture = pendingGuard;
                if (!CacheRecordSizesAndFrames(pendingArchive))
                    return true;
            }

            AssignMeshAndMaterial(pendingArchive);

            MeshRenderer billboardRenderer = GetComponent<MeshRenderer>();
            if (billboardRenderer == null || billboardRenderer.sharedMaterial == null)
            {
                ClearPersonState();
                ClearBillboardVisuals();
                return true;
            }

            moveAnims = GetStateAnims(AnimStates.Move);
            idleAnims = GetStateAnims(AnimStates.Idle);
            if (moveAnims == null || idleAnims == null || moveAnims.Length == 0 || idleAnims.Length == 0)
            {
                ClearPersonState();
                ClearBillboardVisuals();
                return true;
            }

            stateAnims = moveAnims;
            animSpeed = stateAnims[0].FramePerSecond;
            currentAnimState = AnimStates.Move;
            lastOrientation = -1;
            meshRenderer = billboardRenderer;
            meshRenderer.enabled = true;
            UpdateOrientation();
            return true;
        }

        /// <summary>
        /// Get NPC billboard based on race, climate, season and gender.
        /// </summary>
        public int GetTextureNumber(Races race, MapsFile.Climates climate, DaggerfallDateTime.Seasons season, Genders gender, ref int personVariant, int personFaceVariant, out int faceRecordId)
        {
            climate = (MapsFile.Climates)MapsFile.GetBaseClimate((int)climate);
            int texture, resultRace, resultTemp;
            // Races enum is now 0-based, so we modify it for the subsequent operations.
            // Yeah, I know, this will cause me many problems in the near future...
            resultRace = (int)race + 1;

            switch (climate)
            {
                case MapsFile.Climates.Desert:
                case MapsFile.Climates.Savannah:
                    resultTemp = 1;
                    break;

                case MapsFile.Climates.Mountain:
                case MapsFile.Climates.MountainWoods:
                    switch (season)
                    {
                        case DaggerfallDateTime.Seasons.Summer:
                            resultTemp = 0;
                            break;

                        case DaggerfallDateTime.Seasons.Spring:
                        case DaggerfallDateTime.Seasons.Fall:
                            resultTemp = 2;
                            break;

                        case DaggerfallDateTime.Seasons.Winter:
                        default:
                            resultTemp = 3;
                            break;
                    }
                    break;

                case MapsFile.Climates.Rainforest:
                case MapsFile.Climates.Subtropical:
                    switch (season)
                    {
                        case DaggerfallDateTime.Seasons.Spring:
                        case DaggerfallDateTime.Seasons.Summer:
                            resultTemp = 1;
                            break;

                        case DaggerfallDateTime.Seasons.Fall:
                        case DaggerfallDateTime.Seasons.Winter:
                        default:
                            resultTemp = 0;
                            break;
                    }
                    break;

                case MapsFile.Climates.Swamp:
                case MapsFile.Climates.Woodlands:
                case MapsFile.Climates.Steppes:
                case MapsFile.Climates.Maquis:
                    switch (season)
                    {
                        case DaggerfallDateTime.Seasons.Spring:
                        case DaggerfallDateTime.Seasons.Summer:
                            resultTemp = 0;
                            break;

                        case DaggerfallDateTime.Seasons.Fall:
                            resultTemp = 2;
                            break;

                        case DaggerfallDateTime.Seasons.Winter:
                        default:
                            resultTemp = 3;
                            break;
                    }
                    break;

                default:
                    resultTemp = 0;
                    break;
            }

            texture = resultRace * 10 + resultTemp;
            if (gender == Genders.Female) texture += 500;

            int[] faceRecords = GetFaceRecordArray(race, gender);
            int[] textures = GetTextureType(texture);

            // Only Breton, Redguard, Nord, Dark Elf and Orc have mobile texture sets here.
            // Other races (Imperial, High Elf, Wood Elf, Khajiit, Argonian) use the Breton fallback set.
            if (race != Races.Breton && race != Races.Redguard && race != Races.Nord &&
                race != Races.DarkElf && race != Races.Orc)
            {
                if (gender == Genders.Female)
                {
                    texture = 510;
                    faceRecords = femaleBretonFaceRecordIndex;
                    textures = femaleBretonTextures;
                }
                else
                {
                    texture = 10;
                    faceRecords = maleBretonFaceRecordIndex;
                    textures = maleBretonTextures;
                }
            }

            if (!TexturesAvailable(textures, out personVariant, faceRecords.Length))
            {
                // If there are no billboards for that particular climate/season, fall back to a temperate townsperson of that race.
                texture = texture / 10 * 10;
                textures = GetTextureType(texture);
                if (!TexturesAvailable(textures, out personVariant, faceRecords.Length))
                {
                    Debug.Log("No usable texture found for temperate version of race " + race);
                    faceRecords = (gender == Genders.Female) ? femaleBretonFaceRecordIndex : maleBretonFaceRecordIndex;
                    textures = (gender == Genders.Female) ? femaleBretonTextures : maleBretonTextures;
                    texture = (gender == Genders.Female) ? 510 : 10;
                    if (!TexturesAvailable(textures, out personVariant, faceRecords.Length))
                        personVariant = 0;
                }
            }

            faceRecordId = faceRecords[personVariant] + personFaceVariant;
            int variant = GetTextureVariant(texture, faceRecords, textures, faceRecordId);
            if (variant >= 0)
                return variant;

            if (gender == Genders.Female)
            {
                // Complex female climate variants do not define every face/body combination.
                // Fall back to the temperate set first, then to the complete female Breton set.
                int fallbackTexture = texture / 10 * 10;
                int[] fallbackFaces = GetFaceRecordArray(race, gender);
                int[] fallbackTextures = GetTextureType(fallbackTexture);
                int fallbackVariant;
                if (fallbackTexture != texture &&
                    TexturesAvailable(fallbackTextures, out fallbackVariant, fallbackFaces.Length))
                {
                    int fallbackFaceRecordId = fallbackFaces[fallbackVariant] + personFaceVariant;
                    variant = GetTextureVariant(fallbackTexture, fallbackFaces, fallbackTextures, fallbackFaceRecordId);
                    if (variant >= 0)
                    {
                        personVariant = fallbackVariant;
                        faceRecordId = fallbackFaceRecordId;
                        return variant;
                    }
                }

                faceRecordId = femaleBretonFaceRecordIndex[0] + personFaceVariant;
                variant = GetTextureVariant(510, femaleBretonFaceRecordIndex, femaleBretonTextures, faceRecordId);
                if (variant >= 0)
                {
                    personVariant = 0;
                    return variant;
                }
            }

            return variant;
        }

        public bool TexturesAvailable(int[] textures, out int pickedPersonVariant, int maxVariants = int.MaxValue)
        {
            List<int> availablePersonVariant = new List<int>();
            pickedPersonVariant = -1;
            int variantLimit = Mathf.Min(textures.Length, maxVariants);
            for (int i = 0; i < variantLimit; i++)
            {
                if (textures[i] >= 0)
                availablePersonVariant.Add(i);
            }
            if (availablePersonVariant.Count < 1)
                return false;
            pickedPersonVariant = availablePersonVariant[UnityEngine.Random.Range(0, availablePersonVariant.Count)];
            return true;
        }

        public int[] GetFaceRecordArray(Races race, Genders gender)
        {
            switch (race)
            {
                case Races.Breton:
                    if (gender == Genders.Female)
                        return femaleBretonFaceRecordIndex;
                    return maleBretonFaceRecordIndex;
                case Races.Redguard:
                    if (gender == Genders.Female)
                        return femaleRedguardFaceRecordIndex;
                    return maleRedguardFaceRecordIndex;
                case Races.Nord:
                    if (gender == Genders.Female)
                        return femaleNordFaceRecordIndex;
                    return maleNordFaceRecordIndex;
                case Races.Orc:
                    if (gender == Genders.Female)
                        return femaleOrcFaceRecordIndex;
                    return maleOrcFaceRecordIndex;
                default:
                    return maleBretonFaceRecordIndex;
            }
        }

        public int[] GetTextureType(int texture)
        {
            switch (texture)
            {
                case 10: return maleBretonTextures;
                case 11: return maleBretonDesertTextures;
                case 12: return maleBretonMountainTextures;
                case 13: return maleBretonColdTextures;

                case 20: return maleRedguardTextures;
                case 21: return maleRedguardDesertTextures;
                case 22: return maleRedguardMountainTextures;
                case 23: return maleRedguardColdTextures;

                case 30: return maleNordTextures;
                case 31: return maleNordDesertTextures;
                case 32: return maleNordMountainTextures;
                case 33: return maleNordColdTextures;

                case 40: return maleDarkElfTextures;
                case 41: return maleDarkElfDesertTextures;
                case 42: return maleDarkElfMountainTextures;
                case 43: return maleDarkElfColdTextures;

                case 100:
                case 101:
                case 102:
                case 103: return maleOrcTextures;

                case 510: return femaleBretonTextures;
                case 511: return femaleBretonDesertTextures;
                case 512: return femaleBretonMountainTextures;
                case 513: return femaleBretonColdTextures;

                case 520: return femaleRedguardTextures;
                case 521: return femaleRedguardDesertTextures;
                case 522: return femaleRedguardMountainTextures;
                case 523: return femaleRedguardColdTextures;

                case 530: return femaleNordTextures;
                case 531: return femaleNordDesertTextures;
                case 532: return femaleNordMountainTextures;
                case 533: return femaleNordColdTextures;

                case 540: return femaleDarkElfTextures;
                case 541: return femaleDarkElfDesertTextures;
                case 542: return femaleDarkElfMountainTextures;
                case 543: return femaleDarkElfColdTextures;

                case 600:
                case 601:
                case 602:
                case 603: return femaleOrcTextures;

                default: return maleBretonTextures;
            }
        }

        public int GetTextureVariant(int raceClimateIndex, int[] faceRecordIndex, int[] textureRecordIndex, int faceRecord)
        {
            if (textureRecordIndex == null || textureRecordIndex.Length == 0)
                return -1;

            int variantMod = 0;
            if ((raceClimateIndex >= 510 && raceClimateIndex <= 512) ||
                (raceClimateIndex >= 530 && raceClimateIndex <= 532))
            {
                int result = CombineComplexFaceBodyCouple(faceRecord, raceClimateIndex);
                if (textureRecordIndex.Contains(result % 1000 / 100 * 100))
                    return result;
                return -1;
            }

            // Orc archives use absolute texture IDs (e.g. TEXTURE.1000000 / TEXTURE.6000000).
            if ((raceClimateIndex >= 100 && raceClimateIndex <= 103) ||
                (raceClimateIndex >= 600 && raceClimateIndex <= 603))
            {
                if (textureRecordIndex != null && textureRecordIndex.Length > 0)
                    return textureRecordIndex[0];
                return raceClimateIndex * 10000;
            }

            List<int> compatibleComb = new List<int>();
            for (int i = 0; i < faceRecordIndex.Length; i++)
            {
                if (faceRecord >= faceRecordIndex[i] &&
                    faceRecord <= faceRecordIndex[i] + 23)
                {
                    compatibleComb.Add(i);
                }
            }

            if (compatibleComb.Count == 0)
                compatibleComb.Add(0);
            int index = compatibleComb[UnityEngine.Random.Range(0, compatibleComb.Count)];

            // Dark Elf archives also use absolute texture IDs (e.g. 0400001, 0400101).
            if ((raceClimateIndex >= 40 && raceClimateIndex <= 43) ||
                (raceClimateIndex >= 540 && raceClimateIndex <= 543))
            {
                return textureRecordIndex[index];
            }

            // Accounting for those beardless redguard faces that have a bearded body.
            if (raceClimateIndex == 20)
            {
                if (faceRecord == 323)
                {
                    faceRecord = 361;
                    index = 0;
                }
                else if (faceRecord == 327)
                {
                    faceRecord = 360;
                    index = 0;
                }
            }
            if (raceClimateIndex == 21)
            {
                if (faceRecord == 323)
                {
                    faceRecord = 361;
                    index = UnityEngine.Random.Range(0, 2);
                    if (index > 0) index++;
                }
                else if (faceRecord == 327)
                {
                    faceRecord = 360;
                    index = UnityEngine.Random.Range(0, 2);
                    if (index > 0) index++;
                }
                else if (index == 3)
                {
                    index = UnityEngine.Random.Range(0, 2);
                    if (index > 0) index++;
                }
                else if (index == 1)
                {
                    index = UnityEngine.Random.Range(1, 3);
                    if (index > 1) index++;
                }
            }
            if (raceClimateIndex == 22)
            {
                if (faceRecord == 323)
                {
                    faceRecord = 361;
                    index = 2;
                }
                else if (faceRecord == 327)
                {
                    faceRecord = 360;
                    index = 2;
                }
            }
            if (raceClimateIndex == 23)
            {
                if (faceRecord == 323)
                {
                    faceRecord = 361;
                    index = 0;
                }
                else if (faceRecord == 327)
                {
                    faceRecord = 360;
                    index = 0;
                }
            }
            if (raceClimateIndex == 521)
            {
                variantMod = UnityEngine.Random.Range(0, 2) == 0 ? 0 : 100;
            }
            if (textureRecordIndex[index] >= 0)
                return raceClimateIndex * 10000 + textureRecordIndex[index] + faceRecord - (faceRecordIndex[index] - 1) + variantMod;
            // If that particular texture doesn't exist, use a temperate one.                        
            else return raceClimateIndex / 10 * 10 * 10000 + textureRecordIndex[index] + faceRecord - (faceRecordIndex[index] - 1);
        }

        public int CombineComplexFaceBodyCouple(int faceRecord, int raceClimateIndex)
        {
            int randomMod = 0;
            if (raceClimateIndex == 510) // Female Breton Temperate
                randomMod = UnityEngine.Random.Range(0, 2) == 0 ? 0 : 300;
            if (raceClimateIndex == 530) // Female Nord Temperate
                randomMod = UnityEngine.Random.Range(0, 3) * 100;

            int result = raceClimateIndex * 10000 + randomMod;
            int climateIndex = raceClimateIndex % 10;
            if (faceRecord >= 72 && faceRecord <= 95)
                return result + femaleBretonFaceBodyIndex[climateIndex, faceRecord - 72];
            if (faceRecord >= 24 && faceRecord <= 47)
                return result + femaleBretonFaceBodyIndex[climateIndex, faceRecord - 24];
            return -1;
        }

        /// <summary>
        /// Gets billboard size.
        /// </summary>
        /// <returns>Vector2 of billboard width and height.</returns>
        public sealed override Vector3 GetSize()
        {
            if (recordSizes == null || recordSizes.Length == 0)
                return Vector2.zero;

            return recordSizes[0];
        }

        #endregion

        #region Private Methods

        void SetIdle(bool idle)
        {
            if (stateAnims == null || stateAnims.Length == 0)
                return;

            if (idle)
            {
                // Switch animation state to idle
                currentAnimState = AnimStates.Idle;
                stateAnims = idleAnims;
                currentFrame = 0;
                lastOrientation = -1;
                animTimer = 1;
                animSpeed = stateAnims[0].FramePerSecond;
            }
            else
            {
                // Switch animation state to move
                currentAnimState = AnimStates.Move;
                stateAnims = moveAnims;
                currentFrame = 0;
                lastOrientation = -1;
                animTimer = 1;
                animSpeed = stateAnims[0].FramePerSecond;
            }
        }

        private void ClearPersonState()
        {
            moveAnims = null;
            idleAnims = null;
            stateAnims = null;
            recordSizes = null;
            recordFrames = null;
            animSpeed = 0f;
            animTimer = 0f;
            currentFrame = 0;
            lastOrientation = -1;
            importedTextures = default(MobileBillboardImportedTextures);
        }

        private void ClearBillboardVisuals()
        {
            if (meshFilter == null)
                meshFilter = GetComponent<MeshFilter>();
            if (meshRenderer == null)
                meshRenderer = GetComponent<MeshRenderer>();
            if (ownedMaterial != null)
            {
                Destroy(ownedMaterial);
                ownedMaterial = null;
            }
            if (meshRenderer != null)
            {
                meshRenderer.sharedMaterial = null;
                meshRenderer.enabled = false;
            }

            transform.localScale = Vector3.one;
        }

        private void OnDestroy()
        {
            if (ownedMaterial != null)
            {
                Destroy(ownedMaterial);
                ownedMaterial = null;
            }
            if (ownedMesh != null)
            {
                Destroy(ownedMesh);
                ownedMesh = null;
            }
        }

        private bool CacheRecordSizesAndFrames(int textureArchive)
        {
            // Open texture file
            string path;
            if (textureArchive < 1000)
            {
                path = Path.Combine(DaggerfallUnity.Instance.Arena2Path, TextureFile.IndexToFileName(textureArchive));
            }
            else
            {
                int archiveFolder;
                if (!TextureReplacement.ResolveCustomMobileTexturePath(textureArchive, out path, out archiveFolder))
                {
                    Debug.LogWarningFormat("Invalid mobile NPC texture metadata for archive {0}", textureArchive);
                    recordSizes = new Vector2[0];
                    recordFrames = new int[0];
                    return false;
                }
            }

            if (!TextureReplacement.LoadCustomMobileTexture(path, out CustomMobileTextures textureFile))
            {
                Debug.LogWarningFormat("Invalid mobile NPC texture metadata: {0}", path);
                recordSizes = new Vector2[0];
                recordFrames = new int[0];
                return false;
            }
            // if (textureArchive >= 1000)
            //     textureFile = new TextureFile(path, FileUsage.UseMemory, true, true);

            int requiredRecords = isUsingGuardTexture ? 16 : 6;
            if (textureFile.Records < requiredRecords ||
                textureFile.Frames == null || textureFile.Frames.Length < requiredRecords ||
                textureFile.Size == null || textureFile.Size.Length < textureFile.Records * 2 ||
                textureFile.Scale == null || textureFile.Scale.Length < textureFile.Records * 2)
            {
                Debug.LogErrorFormat("Invalid mobile NPC texture metadata: {0} has {1} records, expected at least {2}", path, textureFile.Records, requiredRecords);
                recordSizes = new Vector2[0];
                recordFrames = new int[0];
                return false;
            }

            // Cache size and scale for each record
            recordSizes = new Vector2[textureFile.Records];
            recordFrames = new int[textureFile.Records];

            for (int i = 0; i < textureFile.Records; i++)
            {
                // Get size and scale of this texture
                DFSize size = new DFSize(textureFile.Size[i * 2], textureFile.Size[i * 2 + 1]);
                DFSize scale = new DFSize((int)textureFile.Scale[i * 2], (int)textureFile.Scale[i * 2 + 1]);

                // Set start size
                Vector2 startSize;
                startSize.x = size.Width;
                startSize.y = size.Height;

                // Apply scale
                Vector2 finalSize;
                int xChange = (int)(size.Width * (scale.Width / BlocksFile.ScaleDivisor));
                int yChange = (int)(size.Height * (scale.Height / BlocksFile.ScaleDivisor));
                finalSize.x = (size.Width + xChange);
                finalSize.y = (size.Height + yChange);

                // Set optional scale
                TextureReplacement.SetBillboardScale(textureArchive, i, ref finalSize);

                // Store final size and frame count
                recordSizes[i] = finalSize * MeshReader.GlobalScale;
                recordFrames[i] = textureFile.Frames[i];
            }
            return true;
        }

        private void AssignMeshAndMaterial(int textureArchive)
        {
            if (meshFilter == null)
                meshFilter = GetComponent<MeshFilter>();

            if (ownedMesh == null)
            {
                float hx = 0.5f, hy = 0.5f;
                Vector3[] vertices = new Vector3[4]
                {
                    new Vector3(hx, hy, 0),
                    new Vector3(-hx, hy, 0),
                    new Vector3(hx, -hy, 0),
                    new Vector3(-hx, -hy, 0),
                };
                int[] indices = new int[6] { 0, 1, 2, 3, 2, 1 };
                Vector3 normal = Vector3.Normalize(Vector3.up + Vector3.forward);
                Vector3[] normals = new Vector3[] { normal, normal, normal, normal };
                ownedMesh = new Mesh();
                ownedMesh.name = "MobilePersonMesh";
                ownedMesh.vertices = vertices;
                ownedMesh.triangles = indices;
                ownedMesh.normals = normals;
            }
            meshFilter.sharedMesh = ownedMesh;

            Material material;
            bool ownsMaterial = false;
            if (textureArchive >= 100000)
            {
                material = TextureReplacement.GetCustomMobileBillboardMaterial(textureArchive, meshFilter, ref importedTextures);
                ownsMaterial = material != null;
            }
            else
            {
                material = TextureReplacement.GetMobileBillboardMaterial(textureArchive, meshFilter, ref importedTextures);
                ownsMaterial = material != null;
                if (material == null)
                {
                    material = DaggerfallUnity.Instance.MaterialReader.GetMaterialAtlas(
                        textureArchive,
                        0,
                        4,
                        1024,
                        out atlasRects,
                        out atlasIndices,
                        4,
                        true,
                        0,
                        false,
                        true);
                }
            }

            if (ownedMaterial != null)
            {
                Destroy(ownedMaterial);
                ownedMaterial = null;
            }
            if (ownsMaterial)
                ownedMaterial = material;
            GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        private void UpdateOrientation()
        {
            Transform parent = transform.parent;
            if (parent == null)
                return;

            // Get direction normal to camera, ignore y axis
            Vector3 dir = Vector3.Normalize(
                new Vector3(cameraPosition.x, 0, cameraPosition.z) -
                new Vector3(transform.position.x, 0, transform.position.z));

            // Get parent forward normal, ignore y axis
            Vector3 parentForward = transform.parent.forward;
            parentForward.y = 0;

            // Get angle and cross product for left/right angle
            facingAngle = Vector3.Angle(dir, parentForward);
            facingAngle = facingAngle * -Mathf.Sign(Vector3.Cross(dir, parentForward).y);

            // Facing index
            int orientation = -Mathf.RoundToInt(facingAngle / anglePerOrientation);
            // Wrap values to 0 .. numberOrientations-1
            orientation = (orientation + numberOrientations) % numberOrientations;

            // Change person to this orientation
            if (orientation != lastOrientation)
                UpdatePerson(orientation);
        }

        private void UpdatePerson(int orientation)
        {
            if (stateAnims == null || stateAnims.Length == 0 ||
                recordSizes == null || recordFrames == null)
                return;

            if (orientation < 0 || orientation >= stateAnims.Length)
                return;

            // Get mesh filter
            if (meshFilter == null)
                meshFilter = GetComponent<MeshFilter>();

            // Idle only has a single orientation
            if (currentAnimState == AnimStates.Idle && orientation != 0)
                orientation = 0;

            // Get person size and scale for this state
            int record = stateAnims[orientation].Record;
            if (record < 0 || record >= recordSizes.Length || record >= recordFrames.Length)
                return;
            Vector2 size = recordSizes[record];

            // Set mesh scale for this state
            transform.localScale = new Vector3(size.x, size.y, 1);

            // Check if orientation flip needed
            bool flip = stateAnims[orientation].FlipLeftRight;

            // Update Record/Frame texture
            if (importedTextures.HasImportedTextures)
            {
                if (meshRenderer == null)
                    meshRenderer = GetComponent<MeshRenderer>();

                // Assign imported texture
                meshRenderer.sharedMaterial.mainTexture = importedTextures.Albedo[record][currentFrame];
                if (importedTextures.IsEmissive)
                {
                    Material emissiveTarget = ownedMaterial != null ? ownedMaterial : meshRenderer.sharedMaterial;
                    if (emissiveTarget != null)
                        emissiveTarget.SetTexture(Uniforms.EmissionMap, importedTextures.EmissionMaps[record][currentFrame]);
                }

                // Update UVs on mesh
                Vector2[] uvs = new Vector2[4];
                if (flip)
                {
                    uvs[0] = new Vector2(1, 1);
                    uvs[1] = new Vector2(0, 1);
                    uvs[2] = new Vector2(1, 0);
                    uvs[3] = new Vector2(0, 0);
                }
                else
                {
                    uvs[0] = new Vector2(0, 1);
                    uvs[1] = new Vector2(1, 1);
                    uvs[2] = new Vector2(0, 0);
                    uvs[3] = new Vector2(1, 0);
                }
                meshFilter.sharedMesh.uv = uvs;
            }
            else
            {
                // Daggerfall Atlas: Update UVs on mesh
                Rect rect = atlasRects[atlasIndices[record].startIndex + currentFrame];
                Vector2[] uvs = new Vector2[4];
                if (flip)
                {
                    uvs[0] = new Vector2(rect.xMax, rect.yMax);
                    uvs[1] = new Vector2(rect.x, rect.yMax);
                    uvs[2] = new Vector2(rect.xMax, rect.y);
                    uvs[3] = new Vector2(rect.x, rect.y);
                }
                else
                {
                    uvs[0] = new Vector2(rect.x, rect.yMax);
                    uvs[1] = new Vector2(rect.xMax, rect.yMax);
                    uvs[2] = new Vector2(rect.x, rect.y);
                    uvs[3] = new Vector2(rect.xMax, rect.y);
                }
                meshFilter.sharedMesh.uv = uvs;
            }

            // Assign new orientation
            lastOrientation = orientation;
        }

        private MobileAnimation[] GetStateAnims(AnimStates state)
        {
            // Clone static animation state
            MobileAnimation[] anims;
            switch (state)
            {
                case AnimStates.Move:
                    anims = (MobileAnimation[])MoveAnims.Clone();
                    break;
                case AnimStates.Idle:
                    if (isUsingGuardTexture)
                        anims = (MobileAnimation[])IdleAnimsGuard.Clone();
                    else
                        anims = (MobileAnimation[])IdleAnims.Clone();
                    break;
                default:
                    return null;
            }

            // Assign number of frames per anim
            if (recordFrames == null || recordFrames.Length == 0)
                return null;
            for (int i = 0; i < anims.Length; i++)
            {
                int record = anims[i].Record;
                if (record < 0 || record >= recordFrames.Length || recordFrames[record] <= 0)
                    return null;
                anims[i].NumFrames = recordFrames[record];
            }

            return anims;
        }

        #endregion

        #region Editor

#if UNITY_EDITOR
        /// <summary>
        /// Rotate person to face editor camera while game not running.
        /// </summary>
        public void OnDrawGizmos()
        {
            if (!Application.isPlaying)
            {
                // Rotate to face camera
                UnityEditor.SceneView sceneView = GetActiveSceneView();
                if (sceneView)
                {
                    // Editor camera stands in for player camera in edit mode
                    cameraPosition = sceneView.camera.transform.position;
                    Vector3 viewDirection = -new Vector3(sceneView.camera.transform.forward.x, 0, sceneView.camera.transform.forward.z);
                    transform.LookAt(transform.position + viewDirection);
                    UpdateOrientation();
                }
            }
        }

        private SceneView GetActiveSceneView()
        {
            // Return the focused window if it is a SceneView
            if (EditorWindow.focusedWindow != null && EditorWindow.focusedWindow.GetType() == typeof(SceneView))
                return (SceneView)EditorWindow.focusedWindow;

            return null;
        }
#endif

        #endregion
    }
}