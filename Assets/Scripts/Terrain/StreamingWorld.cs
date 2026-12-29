// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity
// Original Author: Gavin Clayton (interkarma@dfworkshop.net)
// Contributors:    LypyL, Hazelnut
// 
// Notes:
//

#define SHOW_LAYOUT_TIMES
//#define SHOW_LAYOUT_TIMES_NATURE

using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Utility;
using DaggerfallWorkshop.Utility.AssetInjection;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Game.Serialization;
using Unity.Jobs;
using System.IO;
using Newtonsoft.Json;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Manages terrains for streaming world at runtime.
    /// At runtime only coordinates from LocalPlayerGPS will be used. Be sure to apply desired preview to PlayerGPS.
    /// Terrain tiles are spread outwards from a centre tile up to TerrainDistance around player.
    /// Terrains will be marked inactive once they pass beyond TerrainDistance.
    /// Inactive terrains greater than TerrainDistance+1 from player will be recycled.
    /// Locations and other loose objects greater than TerrainDistance+1 from player will be destroyed.
    /// </summary>
    public class StreamingWorld : MonoBehaviour
    {
        #region Fields

        const HideFlags defaultHideFlags = HideFlags.None;

        const int maxTerrainArray = 256;        // Maximum terrains in memory at any time

        // Local player GPS for tracking player virtual position
        public PlayerGPS LocalPlayerGPS;

        // Number of terrains tiles to load around central terrain tile
        // Each terrain is equivalent to one full city area of 8x8 RMB blocks
        // 1 : ( 2 * 1 + 1 ) * ( 2 * 1 + 1 ) = 9 tiles
        // 2 : ( 2 * 2 + 1 ) * ( 2 * 2 + 1 ) = 25 tiles
        // 3 : ( 2 * 3 + 1 ) * ( 2 * 3 + 1 ) = 49 tiles
        // 4 : ( 2 * 4 + 1 ) * ( 2 * 4 + 1 ) = 81 tiles
        [Range(1, 4)]
        public int TerrainDistance = 3;

        // This controls central map pixel for streaming world
        // Synced to PlayerGPS at runtime
        [Range(TerrainHelper.minMapPixelX, TerrainHelper.maxMapPixelX)]
        public int MapPixelX = TerrainHelper.defaultMapPixelX;
        [Range(TerrainHelper.minMapPixelY, TerrainHelper.maxMapPixelY)]
        public int MapPixelY = TerrainHelper.defaultMapPixelY;

        // Increasing scale will amplify height of small details
        // This scale is replicated to every managed terrain
        // Not recommended to use greater than default value
        [Range(TerrainHelper.minTerrainScale, TerrainHelper.maxTerrainScale)]
        public float TerrainScale = TerrainHelper.defaultTerrainScale;

        [HideInInspector]
        public string EditorFindLocationString = "Daggerfall/Privateer's Hold";

        //public bool AddLocationBeacon = false;
        public GameObject streamingTarget = null;
        public bool suppressWorld = false;
        public bool ShowDebugString = false;
        public bool updateWorldMaps = false;

        // List of terrain objects
        // Terrains all have the same format and will be endlessly recycled
        TerrainDesc[] terrainArray = new TerrainDesc[maxTerrainArray];
        Dictionary<int, int> terrainIndexDict = new Dictionary<int, int>();

        // List of loose objects, such as locations or loot containers
        // These objects are not recycled and will be created/destroyed as needed
        List<LooseObjectDesc> looseObjectsList = new List<LooseObjectDesc>();

        // Compensation for floating origin
        Vector3 worldCompensation = Vector3.zero;

        Vector3 playerStartPos;
        Vector3 lastPlayerPos;

        DaggerfallUnity dfUnity;
        DFPosition mapOrigin;
        double worldX, worldZ;
        bool isReady = false;

        Vector3 autoRepositionOffset = Vector3.zero;
        RepositionMethods autoRepositionMethod = RepositionMethods.RandomStartMarker;

        bool init;
        bool terrainUpdateRunning;
        bool preloadActive;
        Vector3 lastSafePlayerPos;
        bool hasLastSafePlayerPos;
        bool loadingPauseOwned;
        int worldGeneration;
        int preloadTotal;
        int preloadCompleted;
        bool pendingProviderFallback;
        string pendingProviderFallbackReason = string.Empty;
        Func<bool> preventSaveCondition;
        SaveLoadManager registeredSaveLoadManager;
        int lastLocationBlockFrame = -1;
        bool updateLocations;
        int lastSeasonRefreshDay = -1;

        DaggerfallLocation currentPlayerLocationObject;
        int playerTilemapIndex = -1;
        DFPosition prevMapPixel;

        private int? travelStartX = null;
        private int? travelStartZ = null;

        #endregion

        #region Properties

        /// <summary>
        /// True if component is ready.
        /// </summary>
        public bool IsReady { get { return ReadyCheck(); } }

        /// <summary>
        /// True if world is currently initialising.
        /// </summary>
        public bool IsInit { get { return init || preloadActive; } }

        /// <summary>
        /// Gets the scene name for the current map pixel.
        /// </summary>
        public string SceneName { get { return GetSceneName(MapPixelX, MapPixelY); } }

        /// <summary>Gets the scene name for the given map pixel.</summary>
        public static string GetSceneName(int MapPixelX, int MapPixelY)
        {
            return string.Format("DaggerfallWorld [mapX={0}, mapY={1}]", MapPixelX, MapPixelY);
        }

        /// <summary>
        /// Gets Transform of central terrain player is standing on.
        /// </summary>
        public Transform PlayerTerrainTransform { get { return GetPlayerTerrainTransform(); } }

        /// <summary>
        /// Offset position of world for floating origin logic.
        /// </summary>
        public Vector3 WorldCompensation { get { return worldCompensation; } }

        /// <summary>
        /// This value is the amount of scene player movement equivalent to 1 native world map unit.
        /// </summary>
        public static float SceneMapRatio { get { return 1f / MeshReader.GlobalScale; } }

        // Streaming world objects are ultimately parented to this object
        // If left null, world objects will be parented to this transform
        // This allows for decoupling of GPS logic and streaming functions
        public Transform StreamingTarget
        {
            get { return (streamingTarget != null) ? streamingTarget.transform : this.transform; }
        }

        /// <summary>
        /// Gets current DaggerfallLocation (if any) for player's current map pixel.
        /// Will return null for any map pixel in wilderness or if world still being built on init.
        /// </summary>
        public DaggerfallLocation CurrentPlayerLocationObject
        {
            get { return currentPlayerLocationObject; }
        }

        /// <summary>
        /// Gets index of tile under player at their current world position.
        /// There are many different tiles a player can stand on, including corner tiles for roads, etc.
        /// The main tile types in nature are:
        /// -1 = Nothing/Error
        ///  0 = Water
        ///  1 = Dirt (snow in winter set)
        ///  2 = Grass (snow in winter set)
        ///  3 = Stone (snow in winter set)
        /// </summary>
        public int PlayerTileMapIndex
        {
            get { return playerTilemapIndex; }
        }

        public bool IsRepositioningPlayer { get; private set; }

        #endregion

        #region Structs/Enums

        public struct TerrainDesc
        {
            public bool active;
            public bool updateData;
            public bool updateNature;
            public bool updateLocation;
            public bool updateRoadsign;
            public bool hasLocation;
            public GameObject terrainObject;
            public GameObject billboardBatchObject;
            public int mapPixelX;
            public int mapPixelY;
        }

        struct LooseObjectDesc
        {
            public GameObject gameObject;
            public int mapPixelX;
            public int mapPixelY;
            public bool statefulObj;
        }

        /// <summary>
        /// Methods for auto-reposition logic.
        /// </summary>
        public enum RepositionMethods
        {
            None,
            Origin,
            Offset,
            DungeonEntrance,
            RandomStartMarker,
            DirectionFromStartMarker,
        }

        #endregion

        #region Unity

        bool applicationQuitting;

        private void Awake()
        {
            SaveLoadManager.OnStartLoad += SaveLoadManager_OnStartLoad;
            StartGameBehaviour.OnNewGame += StartGameBehaviour_OnNewGame;
            ProjectNWodTerrain.PrepareForShutdown += AbortAllTerrainJobsForShutdown;
        }

        private void OnApplicationQuit()
        {
            applicationQuitting = true;
        }

        void AbortAllTerrainJobsForShutdown()
        {
            if (terrainArray == null)
                return;
            for (int i = 0; i < terrainArray.Length; i++)
            {
                TerrainDesc desc = terrainArray[i];
                if (desc.terrainObject == null)
                    continue;
                DaggerfallTerrain df = desc.terrainObject.GetComponent<DaggerfallTerrain>();
                if (df != null)
                    df.AbortUpdate();
            }
        }

        private void Start()
        {
            if (preventSaveCondition == null && GameManager.Instance != null &&
                GameManager.Instance.SaveLoadManager != null)
            {
                registeredSaveLoadManager = GameManager.Instance.SaveLoadManager;
                preventSaveCondition = StreamingBlocksSave;
                registeredSaveLoadManager.RegisterPreventSaveCondition(preventSaveCondition);
            }
        }

        private void OnDestroy()
        {
            SaveLoadManager.OnStartLoad -= SaveLoadManager_OnStartLoad;
            StartGameBehaviour.OnNewGame -= StartGameBehaviour_OnNewGame;
            ProjectNWodTerrain.PrepareForShutdown -= AbortAllTerrainJobsForShutdown;
            if (preventSaveCondition != null && registeredSaveLoadManager != null)
                registeredSaveLoadManager.UnregisterPreventSaveCondition(preventSaveCondition);
            preventSaveCondition = null;
            registeredSaveLoadManager = null;

            // On scene teardown / play-mode stop, fence terrain jobs before
            // releasing the persistent WOD biome mask.
            if (applicationQuitting || !Application.isPlaying)
            {
                AbortAllTerrainJobsForShutdown();
                ProjectNWodTerrain.DisposeMask();
            }
        }

        bool StreamingBlocksSave()
        {
            if (init || preloadActive || terrainUpdateRunning)
                return true;
            // Narrow window after a batch ends and before Update applies a
            // pending whole-world fallback; interiors are safe to save.
            return pendingProviderFallback && !suppressWorld &&
                   (GameManager.Instance.PlayerEnterExit == null ||
                    !GameManager.Instance.PlayerEnterExit.IsPlayerInside);
        }

        void Update()
        {
            // A dungeon/interior load can suppress the exterior world while a
            // previous exterior preload was still active. Never leave the game
            // paused behind the loading overlay in that case.
            if (preloadActive && suppressWorld)
            {
                preloadActive = false;
                if (loadingPauseOwned)
                {
                    loadingPauseOwned = false;
                    if (GameManager.IsGamePaused)
                        GameManager.Instance.PauseGame(false);
                }
            }

            // A failed WOD tile disables the provider for the session and
            // rebuilds the whole exterior with the ProjectN provider once the
            // active batch has finished. Never mix providers on live tiles.
            if (pendingProviderFallback && !terrainUpdateRunning && !suppressWorld &&
                (GameManager.Instance.PlayerEnterExit == null ||
                 !GameManager.Instance.PlayerEnterExit.IsPlayerInside))
            {
                pendingProviderFallback = false;
                ApplyWholeWorldProviderFallback();
                return;
            }

            // Cannot proceed until ready and player is set
            if (!ReadyCheck())
                return;

            // Handle moving to new map pixel or first-time init.
            // WorldMaps.GetRelativeTile() maps locations relative to the tile centered in
            // WorldMaps.WorldMap, so rebuild the 3x3 cache whenever the player's tile changes
            // (each 64-pixel tile, not only every other 128-pixel boundary).
            DFPosition mapPixel = LocalPlayerGPS.CurrentMapPixel;
            bool mapPixelChanged = mapPixel.X != MapPixelX || mapPixel.Y != MapPixelY;

            // Never start another terrain update while the current one is
            // still waiting on jobs. Reusing DaggerfallTerrain.MapData from two
            // overlapping updates leaves job-owned NativeArrays undisposed and
            // can make CompleteMapPixelDataUpdate read arrays an active job is
            // still writing.
            if ((mapPixelChanged || init) && terrainUpdateRunning)
            {
                updateLocations = true;
                if (init || preloadActive)
                    return; // destination preload barrier still holds the player
                mapPixelChanged = false; // finish the active walking batch first; next frame retries
            }

            if (mapPixelChanged)
            {
                if (mapPixel.X / MapsFile.TileDim != MapPixelX / MapsFile.TileDim ||
                    mapPixel.Y / MapsFile.TileDim != MapPixelY / MapsFile.TileDim)
                    updateWorldMaps = true;
            }

            if (updateWorldMaps)
            {
                UpdateWorldMaps();
                updateWorldMaps = false;
                // Recompute CurrentLocation against the refreshed tile cache in this
                // frame; PlayerGPS.Update may already have run before StreamingWorld.
                LocalPlayerGPS.UpdateWorldInfo();
            }

            if (mapPixelChanged || init)
            {
                if (init)
                {
                    preloadActive = true;
                    preloadTotal = 0;
                    preloadCompleted = 0;
                    if (!GameManager.IsGamePaused)
                    {
                        GameManager.Instance.PauseGame(true);
                        loadingPauseOwned = true;
                    }
                }
                Debug.Log(string.Format("Entering new map pixel X={0}, Y={1}", mapPixel.X, mapPixel.Y));
                prevMapPixel = new DFPosition(MapPixelX, MapPixelY);
                MapPixelX = mapPixel.X;
                MapPixelY = mapPixel.Y;
                UpdateWorld();
                if (!InitPlayerTerrain())
                {
                    init = false;
                    preloadActive = false;
                    if (loadingPauseOwned)
                    {
                        loadingPauseOwned = false;
                        if (GameManager.IsGamePaused)
                            GameManager.Instance.PauseGame(false);
                    }
                    return;
                }
                StartCoroutine(UpdateTerrains());
                updateLocations = true;
                init = false;
            }

            // While a walking-driven batch is running, keep rendering/movement
            // alive. Destination preload (preloadActive) still returns below.
            if (terrainUpdateRunning)
            {
                updateLocations = true;
                if (preloadActive)
                    return;
            }

            if (!terrainUpdateRunning)
            {
            // Update locations when terrain data finished
            // This flag is raised during terrain update
            if (updateLocations)
            {
                UpdateLocations();
                updateLocations = false;
            }

            // Per-pixel seasonal textures change only when the day advances.
            {
                int dayOfYear = dfUnity.WorldTime.Now.DayOfYear;
                if (lastSeasonRefreshDay < 0)
                {
                    lastSeasonRefreshDay = dayOfYear;
                }
                else if (lastSeasonRefreshDay != dayOfYear)
                {
                    lastSeasonRefreshDay = dayOfYear;
                    bool anyTerrain = false;
                    for (int i = 0; i < terrainArray.Length; i++)
                    {
                        if (!terrainArray[i].active || terrainArray[i].terrainObject == null)
                            continue;

                        DaggerfallTerrain dfTerrain = terrainArray[i].terrainObject.GetComponent<DaggerfallTerrain>();
                        if (dfTerrain == null)
                            continue;

                        ClimateSeason pixelSeason = dfUnity.WorldTime.Now.GetClimateSeasonForMapPixel(dfTerrain.MapPixelX, dfTerrain.MapPixelY);
                        if (dfTerrain.CurrentSeason != pixelSeason)
                        {
                            terrainArray[i].updateNature = true;
                            anyTerrain = true;
                        }
                    }
                    if (anyTerrain)
                        StartCoroutine(UpdateTerrains());
                }
            }
            }

            // Reposition player
            if (autoRepositionMethod != RepositionMethods.None)
            {
                switch (autoRepositionMethod)
                {
                    case RepositionMethods.DirectionFromStartMarker:
                    case RepositionMethods.RandomStartMarker:
                        PositionPlayerToLocation();
                        break;
                    case RepositionMethods.Offset:
                        RepositionPlayer(LocalPlayerGPS.CurrentMapPixel.X, LocalPlayerGPS.CurrentMapPixel.Y, autoRepositionOffset);
                        break;
                    case RepositionMethods.DungeonEntrance:
                        PositionPlayerToDungeonExit();
                        break;
                    default:
                    case RepositionMethods.Origin:
                        RepositionPlayer(LocalPlayerGPS.CurrentMapPixel.X, LocalPlayerGPS.CurrentMapPixel.Y, Vector3.zero);
                        break;
                }
                autoRepositionMethod = RepositionMethods.None;
            }

            if (preloadActive && !terrainUpdateRunning)
            {
                preloadActive = false;
                if (loadingPauseOwned)
                {
                    loadingPauseOwned = false;
                    if (GameManager.IsGamePaused)
                        GameManager.Instance.PauseGame(false);
                }
            }

            // Do not update world position if player is inside dungeon
            // This can cause player to become desynced from world as dungeon can
            // actually extend beyond the current map pixel area
            if (GameManager.Instance.PlayerEnterExit.IsPlayerInsideDungeon)
                return;

            // Get distance player has moved in world map units and apply to world position
            Vector3 playerPos = LocalPlayerGPS.transform.position;
            double nextWorldX = worldX + (playerPos.x - lastPlayerPos.x) * SceneMapRatio;
            double nextWorldZ = worldZ + (playerPos.z - lastPlayerPos.z) * SceneMapRatio;

            // Walking guard: never let the player enter a map pixel whose terrain
            // has not been promoted yet. Hold them at the last safe ground point
            // until the active streaming batch finishes.
            DFPosition predictedPixel = MapsFile.WorldCoordToMapPixel((int)nextWorldX, (int)nextWorldZ);
            bool guardApplies = !suppressWorld && !IsRepositioningPlayer &&
                                autoRepositionMethod == RepositionMethods.None &&
                                !GameManager.Instance.PlayerEnterExit.IsPlayerInside;
            if (guardApplies && !IsTerrainReadyAtPixel(predictedPixel.X, predictedPixel.Y))
            {
                if (hasLastSafePlayerPos)
                {
                    LocalPlayerGPS.transform.position = lastSafePlayerPos;
                    playerPos = lastSafePlayerPos;
                    lastPlayerPos = lastSafePlayerPos;
                    if (GameManager.Instance.PlayerMotor != null)
                    {
                        GameManager.Instance.PlayerMotor.CancelMovement = true;
                        GameManager.Instance.PlayerMotor.FreezeMotor = 0.2f;
                    }
                    return;
                }
            }

            worldX = nextWorldX;
            worldZ = nextWorldZ;

            // Sync PlayerGPS to new world position
            LocalPlayerGPS.WorldX = (int)worldX;
            LocalPlayerGPS.WorldZ = (int)worldZ;

            // Update last player position
            lastPlayerPos = playerPos;

            // Remember safe ground while standing on ready terrain.
            if (guardApplies && GameManager.Instance.PlayerMotor != null &&
                GameManager.Instance.PlayerMotor.IsGrounded &&
                IsTerrainReadyAtPixel(MapPixelX, MapPixelY))
            {
                lastSafePlayerPos = playerPos;
                hasLastSafePlayerPos = true;
            }

            // Update index of terrain tile beneath player in world
            UpdatePlayerTerrainTileIndex();
        }

        bool IsTerrainReadyAtPixel(int mapPixelX, int mapPixelY)
        {
            int key = TerrainHelper.MakeTerrainKey(mapPixelX, mapPixelY);
            if (!terrainIndexDict.TryGetValue(key, out int index))
                return false;
            if (!terrainArray[index].active || terrainArray[index].terrainObject == null ||
                !terrainArray[index].terrainObject.activeSelf)
                return false;
            DaggerfallTerrain df = terrainArray[index].terrainObject.GetComponent<DaggerfallTerrain>();
            if (df == null || df.MapPixelX != mapPixelX || df.MapPixelY != mapPixelY)
                return false;
            Terrain terrain = terrainArray[index].terrainObject.GetComponent<Terrain>();
            return terrain != null && terrain.terrainData != null;
        }

        void UpdatePlayerTerrainTileIndex()
        {
            playerTilemapIndex = -1;

            // Player must be above a known terrain object
            DaggerfallTerrain playerTerrain = GetPlayerTerrain();
            if (!playerTerrain)
                return;

            // The terrain must have a valid tilemap array
            if (playerTerrain.TileMap == null || playerTerrain.TileMap.Length == 0)
                return;

            // Get player relative position from terrain origin
            Vector3 relativePos = lastPlayerPos - playerTerrain.transform.position;

            // Convert X, Z position into 0-1 domain
            float dim = MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale;
            float u = relativePos.x / dim;
            float v = relativePos.z / dim;

            // Get clamped offset into tilemap array
            int x = Mathf.Clamp((int)(MapsFile.WorldMapTileDim * u), 0, MapsFile.WorldMapTileDim - 1);
            int y = Mathf.Clamp((int)(MapsFile.WorldMapTileDim * v), 0, MapsFile.WorldMapTileDim - 1);

            // Update index - divide by 4 to find actual tile base as each tile has 4x variants (flip, rotate, etc.)
            playerTilemapIndex = playerTerrain.TileMap[y * MapsFile.WorldMapTileDim + x].r / 4;

            //Debug.LogFormat("X={0}, Z={1}, Index={2}", x, y, playerTilemapIndex);
        }

        void OnGUI()
        {
            // Loading overlay/counter hidden for now; the preload barrier still pauses and waits.

            if (Event.current.type.Equals(EventType.Repaint) && ShowDebugString)
            {
                GUIStyle style = new GUIStyle();
                style.normal.textColor = Color.black;
                string text = GetDebugString();
                GUI.Label(new Rect(10, 30, 800, 24), text, style);
                GUI.Label(new Rect(8, 28, 800, 24), text);
            }
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// Teleport to specific map pixel with an optional automatic reposition.
        /// </summary>
        public void TeleportToCoordinates(int mapPixelX, int mapPixelY, RepositionMethods autoReposition = RepositionMethods.Origin)
        {
            TeleportToMapPixel(mapPixelX, mapPixelY, Vector3.zero, autoReposition);
        }

        /// <summary>
        /// Teleport to specific map pixel and apply a specific reposition.
        /// </summary>
        public void TeleportToCoordinates(int mapPixelX, int mapPixelY, Vector3 repositionOffset)
        {
            TeleportToMapPixel(mapPixelX, mapPixelY, repositionOffset, RepositionMethods.None);
        }

        /// <summary>
        /// Teleport to specific world coordinates.
        /// </summary>
        public void TeleportToWorldCoordinates(int worldPosX, int worldPosZ)
        {
            // Convert world coordinates to map pixel and find origin world position of tile
            DFPosition mapPixel = MapsFile.WorldCoordToMapPixel(worldPosX, worldPosZ);
            DFPosition originWorldPos = MapsFile.MapPixelToWorldCoord(mapPixel.X, mapPixel.Y);

            // Find reposition offset based on difference between tile origin and desired absolute position
            Vector3 offset = new Vector3(
                (worldPosX - originWorldPos.X) / SceneMapRatio,
                0,
                (worldPosZ - originWorldPos.Y) / SceneMapRatio);

            // Teleport to coordinates with reposition
            TeleportToMapPixel(mapPixel.X, mapPixel.Y, offset, RepositionMethods.Offset);
        }

        /// <summary>
        /// Offset world compensation for floating origin.
        /// </summary>
        /// <param name="change">Amount to offset world compensation.</param>
        /// <param name="offsetLastPlayerPos">Optionally update last known player position so GPS does not change.</param>
        public void OffsetWorldCompensation(Vector3 offset, bool offsetLastPlayerPos = true)
        {
            worldCompensation += offset;
            if (offsetLastPlayerPos)
                lastPlayerPos += offset;
            RaiseOnFloatingOriginChangeEvent();
        }

        /// <summary>
        /// Restores world compensation height without triggering a reposition.
        /// </summary>
        /// <param name="height">Height compensation value to restore.</param>
        public void RestoreWorldCompensationHeight(float height)
        {
            worldCompensation.y = height;
        }

        /// <summary>
        /// Returns terrain GameObject from mapPixel, or null if
        /// no terrain objects are mapped to that pixel
        /// </summary>
        public GameObject GetTerrainFromPixel(DFPosition mapPixel)
        {
            return GetTerrainFromPixel(mapPixel.X, mapPixel.Y);
        }

        /// <summary>
        /// Returns terrain GameObject from mapPixel, or null if
        /// no terrain objects are mapped to that pixel
        /// </summary>
        public GameObject GetTerrainFromPixel(int mapPixelX, int mapPixelY)//##Lypyl
        {
            //Get Key for terrain lookup
            int key = TerrainHelper.MakeTerrainKey(mapPixelX, mapPixelY);

            if (terrainIndexDict.ContainsKey(key))
                return terrainArray[terrainIndexDict[key]].terrainObject;
            else
                return null;
        }

        public void SetAutoReposition(RepositionMethods method, Vector3 offset)
        {
            autoRepositionOffset = offset;
            autoRepositionMethod = method;
        }

        /// <summary>
        /// Track an exterior object in streaming world.
        /// Tracked object will be automatically destroyed when outside of range.
        /// </summary>
        /// <param name="gameObject">Game object to track.</param>
        /// <param name="statefulObj">True to mark as a stateful game object which is managed by SerializedStateManager.</param>
        /// <param name="mapPixelX">Map pixel X to store gameobject. -1 for player location.</param>
        /// <param name="mapPixelY">Map pixel Y to store gameobject. -1 for player location.</param>
        /// <param name="setParent">True to set parent as StreamingTarget.</param>
        public void TrackLooseObject(GameObject gameObject, bool statefulObj = false, int mapPixelX = -1, int mapPixelY = -1, bool setParent = false)
        {
            // Create loose object description
            LooseObjectDesc desc = new LooseObjectDesc();
            desc.gameObject = gameObject;

            if (mapPixelX == -1)
                desc.mapPixelX = MapPixelX;
            else
                desc.mapPixelX = mapPixelX;

            if (mapPixelY == -1)
                desc.mapPixelY = MapPixelY;
            else
                desc.mapPixelY = mapPixelY;

            desc.statefulObj = statefulObj;
            looseObjectsList.Add(desc);

            // Change object parent
            if (setParent)
                gameObject.transform.parent = StreamingTarget.transform;
        }

        public void ClearStatefulLooseObjects()
        {
            looseObjectsList.RemoveAll(x => {
                if (x.statefulObj)
                    Destroy(x.gameObject);
                return x.statefulObj;
            });
        }

        /// <summary>
        /// Gets the building directory for current player position.
        /// </summary>
        /// <returns>BuildingDirectory or null if player not inside a location map pixel.</returns>
        public BuildingDirectory GetCurrentBuildingDirectory()
        {
            if (!currentPlayerLocationObject)
            {
                return null;
            }

            // buildingDirectory MapID must match PlayerGPS.CurrentLocation MapID or building data might be out of sync with location until world finishes loading
            BuildingDirectory buildingDirectory = currentPlayerLocationObject.GetComponent<BuildingDirectory>();
            if (buildingDirectory && buildingDirectory.MapID != GameManager.Instance.PlayerGPS.CurrentLocation.MapTableData.MapId)
            {
                Debug.LogWarningFormat(
                    "GetCurrentBuildingDirectory() MapID={0} does not match PlayerGPS.CurrentLocation MapID={1}. StreamingWorld might still be loading locations.",
                    currentPlayerLocationObject.Summary.MapID,
                    GameManager.Instance.PlayerGPS.CurrentLocation.MapTableData.MapId);
                return null;
            }

            return buildingDirectory;
        }

        /// <summary>
        /// Gets the city navigation component for current player position.
        /// </summary>
        /// <returns>CityNavigation or null if player not inside a location map pixel.</returns>
        public CityNavigation GetCurrentCityNavigation()
        {
            if (!currentPlayerLocationObject)
                return null;

            return currentPlayerLocationObject.GetComponent<CityNavigation>();
        }

        /// <summary>
        /// Gets terrain transform at mapPixelX, mapPixelY.
        /// </summary>
        /// <returns>DaggerfallTerrain Transform if found, or null if not currently in world.</returns>
        public Transform GetTerrainTransform(int mapPixelX, int mapPixelY)
        {
            int key = TerrainHelper.MakeTerrainKey(mapPixelX, mapPixelY);
            if (!terrainIndexDict.ContainsKey(key))
                return null;

            return terrainArray[terrainIndexDict[key]].terrainObject.transform;
        }

        /// <summary>
        /// Gets the DaggerfallLocation component for current player position.
        /// </summary>
        /// <returns>DaggerfallLocation component if player inside location map pixel, otherwise null.</returns>
        private DaggerfallLocation GetPlayerLocationObject()
        {
            // Look for location at current map pixel coords inside loose object list
            for (int i = 0; i < looseObjectsList.Count; i++)
            {
                LooseObjectDesc desc = looseObjectsList[i];
                if (!desc.statefulObj && desc.gameObject && desc.mapPixelX == MapPixelX && desc.mapPixelY == MapPixelY)
                {
                    DaggerfallLocation location = desc.gameObject.GetComponent<DaggerfallLocation>();
                    if (location)
                        return location;
                }
            }

            return null;
        }

        #endregion

        #region World Setup Methods

        // Init world at startup or when player teleports
        private void InitWorld()
        {
            // Cannot init world without a player, as world positions around player
            // Also do nothing if world is on hold at start
            if (LocalPlayerGPS == null || suppressWorld)
                return;
            

            // Player must be at origin on init for proper world sync
            // Starting position will be assigned when terrain ready based on respositionMethod
            LocalPlayerGPS.transform.position = Vector3.zero;

            // Raise OnPreInitWorld event
            RaiseOnPreInitWorldEvent();

            // Init streaming world
            ClearStreamingWorld();
            worldCompensation = new Vector3(0, worldCompensation.y, 0);
            mapOrigin = LocalPlayerGPS.CurrentMapPixel;
            MapPixelX = mapOrigin.X;
            MapPixelY = mapOrigin.Y;
            playerStartPos = new Vector3(LocalPlayerGPS.transform.position.x, 0, LocalPlayerGPS.transform.position.z);
            lastPlayerPos = playerStartPos;

            // Set player world position to match PlayerGPS
            // StreamingWorld will then sync player to world
            worldX = LocalPlayerGPS.WorldX;
            worldZ = LocalPlayerGPS.WorldZ;

            hasLastSafePlayerPos = false;
            init = true;
            RaiseOnInitWorldEvent();
        }

        // Place terrain tiles when player changes map pixels
        private void UpdateWorld()
        {
            int dim = TerrainDistance * 2 + 1;
            int xs = MapPixelX - TerrainDistance;
            int ys = MapPixelY - TerrainDistance;
            for (int y = ys; y < ys + dim; y++)
            {
                for (int x = xs; x < xs + dim; x++)
                {
                    PlaceTerrain(x, y);
                }
            }
        }

        private void UpdateWorldMaps()
        {
            ClimateData.Climate = ClimateData.GetTextureMatrix("climate");
            PoliticData.Politic = ClimateData.GetTextureMatrix("politic");
            WoodsData.Woods = WoodsData.GetTextureMatrix("woods");
            WoodsLargeData.WoodsLarge = WoodsLargeData.GetTextureMatrix();
            WorldMaps.WorldMap = WorldMaps.LoadWorldMap();
            WorldMaps.mapDict = WorldMaps.EnumerateMaps();

            // Use Basic Roads texturing once the world maps are loaded
            if (!(DaggerfallUnity.Instance.TerrainTexturing is BasicRoadsTexturing))
                DaggerfallUnity.Instance.TerrainTexturing = new BasicRoadsTexturing(false, false, "", false);
        }

        // Fully init central terrain so player can be dropped into world as soon as possible
        private bool InitPlayerTerrain()
        {
            if (!init)
                return true;

#if SHOW_LAYOUT_TIMES
            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
#endif

            CollectLooseObjects();
            int playerTerrainKey = TerrainHelper.MakeTerrainKey(MapPixelX, MapPixelY);
            if (!terrainIndexDict.TryGetValue(playerTerrainKey, out int playerTerrainIndex))
            {
                Debug.LogError("StreamingWorld: central terrain " + MapPixelX + "," + MapPixelY + " was not placed.");
                return false;
            }

            bool centerReady = false;
            for (int attempt = 0; attempt <= MaxTileBuildRetries && !centerReady; attempt++)
            {
                centerReady = UpdateTerrainData(terrainArray[playerTerrainIndex]);
                if (!centerReady && attempt < MaxTileBuildRetries)
                {
                    Debug.LogWarning("StreamingWorld: central terrain " + MapPixelX + "," + MapPixelY +
                        " failed to build; retrying (" + (attempt + 1) + "/" + MaxTileBuildRetries + ").");
                }
            }
            terrainArray[playerTerrainIndex].updateData = false;
            if (!centerReady)
            {
                Debug.LogError("StreamingWorld: central terrain " + MapPixelX + "," + MapPixelY +
                    " failed to build after " + (MaxTileBuildRetries + 1) + " attempts.");
                if (ProjectNWodTerrain.Enabled)
                    RequestProviderFallback("central terrain " + MapPixelX + "," + MapPixelY + " failed to build");
                return false;
            }

            UpdateTerrainNature(terrainArray[playerTerrainIndex]);
            terrainArray[playerTerrainIndex].updateNature = false;

            UpdateTerrainRoadsign(terrainArray[playerTerrainIndex]);
            terrainArray[playerTerrainIndex].updateRoadsign = false;

#if SHOW_LAYOUT_TIMES
            stopwatch.Stop();
            DaggerfallUnity.LogMessage(string.Format("Time to init player terrain: {0}ms", stopwatch.ElapsedMilliseconds), true);
#endif

            // Build the city/location across frames instead of freezing the
            // tile-entry frame with the whole location layout.
            StartCoroutine(UpdateLocation(playerTerrainIndex, true));
            terrainArray[playerTerrainIndex].updateLocation = false;
            return true;
        }

        private IEnumerator UpdateTerrains()
        {
            int generation = worldGeneration;
            RaiseOnUpdateTerrainsStartEvent();
            terrainUpdateRunning = true;
            try
            {
#if SHOW_LAYOUT_TIMES
            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
#endif

            // Update terrain heights and nature billboards
            CollectTerrains();

            if (preloadActive)
            {
                preloadTotal = 1;
                preloadCompleted = 0;
                for (int i = 0; i < terrainArray.Length; i++)
                    if (terrainArray[i].active && terrainArray[i].updateData)
                        preloadTotal++;
            }

            // Location tiles must finish first: ScheduleBlendNeighbourLocationTerrainJob
            // snapshots TerrainHelper.locationBlendCache on the main thread when a
            // neighbour calls BeginMapPixelDataUpdate.
            List<int> pending = new List<int>();
            for (int i = 0; i < terrainArray.Length; i++)
                if (terrainArray[i].active && terrainArray[i].updateData && terrainArray[i].hasLocation)
                    pending.Add(i);
            yield return StartCoroutine(UpdateTerrainDataBatch(pending, generation));
            if (generation != worldGeneration || pendingProviderFallback)
                yield break;

            pending.Clear();
            for (int i = 0; i < terrainArray.Length; i++)
                if (terrainArray[i].active && terrainArray[i].updateData)
                    pending.Add(i);
            yield return StartCoroutine(UpdateTerrainDataBatch(pending, generation));
            if (generation != worldGeneration || pendingProviderFallback)
                yield break;

            for (int i = 0; i < terrainArray.Length; i++)
            {
                if (terrainArray[i].active)
                {
                    if (terrainArray[i].updateNature)
                    {
                        UpdateTerrainNature(terrainArray[i]);
                        terrainArray[i].updateNature = false;
                        if (!init)
                            yield return new WaitForEndOfFrame();
                    }
                    if (terrainArray[i].updateRoadsign)
                    {
                        UpdateTerrainRoadsign(terrainArray[i]);
                        terrainArray[i].updateRoadsign = false;
                        if (!init)
                            yield return new WaitForEndOfFrame();
                    }
                }
            }

            // If this is an init we can use the load time to unload unused assets
            // Keeps memory usage much lower over time
            if (preloadActive)
            {
                DaggerfallUnity.Instance.PruneCache();
                DaggerfallGC.ThrottledUnloadUnusedAssets();
            }

            if (generation != worldGeneration || pendingProviderFallback)
                yield break;

            // Set terrain neighbours
            UpdateNeighbours();

            if (preloadActive)
            {
                preloadCompleted = preloadTotal;
            }

#if SHOW_LAYOUT_TIMES
            stopwatch.Stop();
            DaggerfallUnity.LogMessage(string.Format("Time to update terrains: {0}ms", stopwatch.ElapsedMilliseconds), true);
#endif
            }
            finally
            {
                terrainUpdateRunning = false;
                RaiseOnUpdateTerrainsEndEvent();
            }
        }

        /// <summary>
        /// Runs a list of tile updates concurrently (bounded starts/in-flight)
        /// instead of waiting for one tile at a time. The player is held by the
        /// preload barrier / terrainUpdateRunning gate for the duration.
        /// </summary>
        private IEnumerator UpdateTerrainDataBatch(List<int> indices, int generation)
        {
            const int maxInFlight = 6;
            const int maxStartsPerFrame = 2;
            List<int> inFlight = new List<int>();
            Dictionary<int, int> retryCounts = new Dictionary<int, int>();
            int next = 0;

            try
            {
            while (next < indices.Count || inFlight.Count > 0)
            {
                if (generation != worldGeneration)
                {
                    for (int k = 0; k < inFlight.Count; k++)
                    {
                        TerrainDesc staleDesc = terrainArray[inFlight[k]];
                        if (staleDesc.terrainObject != null)
                        {
                            DaggerfallTerrain staleTerrain = staleDesc.terrainObject.GetComponent<DaggerfallTerrain>();
                            if (staleTerrain != null)
                                staleTerrain.AbortUpdate();
                        }
                    }
                    inFlight.Clear();
                    yield break;
                }

                int started = 0;
                while (next < indices.Count && inFlight.Count < maxInFlight && started < maxStartsPerFrame)
                {
                    int idx = indices[next++];
                    if (!terrainArray[idx].active || !terrainArray[idx].updateData || terrainArray[idx].terrainObject == null)
                        continue;
                    DaggerfallTerrain df = terrainArray[idx].terrainObject.GetComponent<DaggerfallTerrain>();
                    if (df == null)
                    {
                        HandleTileFailure(idx, "locate", null, indices, retryCounts, out _);
                        if (pendingProviderFallback)
                            yield break;
                        continue;
                    }
                    try
                    {
                        df.AbortUpdate();
                        df.TerrainScale = TerrainScale;
                        df.MapPixelX = terrainArray[idx].mapPixelX;
                        df.MapPixelY = terrainArray[idx].mapPixelY;
                        df.InstantiateTerrain();
                        JobHandle handle = df.BeginMapPixelDataUpdate(dfUnity.TerrainTexturing);
                        df.ActiveUpdateJobHandle = handle;
                        inFlight.Add(idx);
                        started++;
                    }
                    catch (Exception ex)
                    {
                        df.AbortUpdate();
                        HandleTileFailure(idx, "begin", ex, indices, retryCounts, out bool retried);
                        if (pendingProviderFallback)
                            yield break;
                        // Retried tiles are appended to indices and start on a later frame.
                        if (retried)
                            continue;
                    }
                }

                for (int k = inFlight.Count - 1; k >= 0; k--)
                {
                    int idx = inFlight[k];
                    if (!terrainArray[idx].active || terrainArray[idx].terrainObject == null)
                    {
                        if (terrainArray[idx].terrainObject != null)
                        {
                            DaggerfallTerrain stale = terrainArray[idx].terrainObject.GetComponent<DaggerfallTerrain>();
                            if (stale != null)
                                stale.AbortUpdate();
                        }
                        inFlight.RemoveAt(k);
                        continue;
                    }

                    DaggerfallTerrain df = terrainArray[idx].terrainObject.GetComponent<DaggerfallTerrain>();
                    if (df == null || !df.ActiveUpdateJobHandle.IsCompleted)
                        continue;

                    if (df.HasPendingUpdateContinuation)
                    {
                        try
                        {
                            JobHandle continuedHandle = df.ResumeMapPixelDataUpdate(dfUnity.TerrainTexturing, df.ActiveUpdateJobHandle);
                            df.ActiveUpdateJobHandle = continuedHandle;
                            if (!continuedHandle.IsCompleted)
                                continue;
                        }
                        catch (Exception ex)
                        {
                            df.AbortUpdate();
                            inFlight.RemoveAt(k);
                            HandleTileFailure(idx, "resume", ex, indices, retryCounts, out _);
                            if (pendingProviderFallback)
                                yield break;
                            continue;
                        }
                    }

                    bool ok = CompleteUpdateTerrainDataJobs(terrainArray[idx], df, df.ActiveUpdateJobHandle);
                    inFlight.RemoveAt(k);
                    if (!ok)
                    {
                        HandleTileFailure(idx, "complete", null, indices, retryCounts, out bool retried);
                        if (pendingProviderFallback)
                            yield break;
                        if (retried)
                            continue;
                    }
                    else
                    {
                        terrainArray[idx].updateData = false;
                        if (terrainArray[idx].hasLocation)
                            MarkNeighbourTerrainsForBlendUpdate(terrainArray[idx].mapPixelX, terrainArray[idx].mapPixelY);
                    }
                    if (preloadActive)
                        preloadCompleted++;
                }

                if (next >= indices.Count && inFlight.Count == 0)
                    break;
                yield return null;
            }
            }
            finally
            {
                for (int k = 0; k < inFlight.Count; k++)
                {
                    TerrainDesc desc = terrainArray[inFlight[k]];
                    if (desc.terrainObject == null)
                        continue;
                    DaggerfallTerrain df = desc.terrainObject.GetComponent<DaggerfallTerrain>();
                    if (df != null)
                        df.AbortUpdate();
                }
                inFlight.Clear();
            }
        }

        const int MaxTileBuildRetries = 2;

        /// <summary>
        /// Bounded retry for a failed tile. After the retry budget is spent, a
        /// WOD failure requests a whole-world fallback to the ProjectN provider
        /// rather than leaving a hole or mixing providers on adjacent tiles.
        /// </summary>
        bool HandleTileFailure(int idx, string stage, Exception ex,
            List<int> indices, Dictionary<int, int> retryCounts, out bool retried)
        {
            retried = false;
            string tile = terrainArray[idx].mapPixelX + "," + terrainArray[idx].mapPixelY;
            if (ex != null)
                Debug.LogException(ex);

            int attempts;
            retryCounts.TryGetValue(idx, out attempts);
            if (attempts < MaxTileBuildRetries)
            {
                retryCounts[idx] = attempts + 1;
                if (terrainArray[idx].terrainObject != null)
                {
                    DaggerfallTerrain df = terrainArray[idx].terrainObject.GetComponent<DaggerfallTerrain>();
                    if (df != null)
                        df.AbortUpdate();
                }
                terrainArray[idx].updateData = true;
                indices.Add(idx);
                retried = true;
                Debug.LogWarning("StreamingWorld: tile " + tile + " failed during " + stage +
                    "; retrying (" + (attempts + 1) + "/" + MaxTileBuildRetries + ").");
                return true;
            }

            Debug.LogError("StreamingWorld: tile " + tile + " failed permanently during " + stage +
                " after " + (MaxTileBuildRetries + 1) + " attempts.");
            terrainArray[idx].updateData = false;
            if (ProjectNWodTerrain.Enabled)
            {
                RequestProviderFallback("tile " + tile + " failed during " + stage +
                    (ex != null ? " (" + ex.GetType().Name + ")" : string.Empty));
            }
            return false;
        }

        void RequestProviderFallback(string reason)
        {
            if (pendingProviderFallback)
                return;
            pendingProviderFallback = true;
            pendingProviderFallbackReason = reason ?? "terrain provider failure";
            ProjectNWodTerrain.DisableForSession(pendingProviderFallbackReason);
        }

        void ApplyWholeWorldProviderFallback()
        {
            Debug.LogWarning("StreamingWorld: rebuilding the current world with the ProjectN terrain provider. Reason: " +
                pendingProviderFallbackReason);

            Vector3 recoverPos = LocalPlayerGPS != null ? LocalPlayerGPS.transform.position : Vector3.zero;
            autoRepositionOffset = new Vector3(recoverPos.x, 0f, recoverPos.z);
            autoRepositionMethod = RepositionMethods.Offset;

            // Drop the failed world and re-enter through the normal init/preload
            // path; ProjectNWodTerrain is already disabled for this session.
            preloadActive = false;
            init = false;
            InitWorld();
        }

        private void UpdateLocations()
        {
            CollectLooseObjects();

            for (int i = 0; i < terrainArray.Length; i++)
            {
                if (terrainArray[i].active && terrainArray[i].hasLocation)
                    StartCoroutine(UpdateLocation(i, true));
            }

            // Update current player location object once location update complete
            currentPlayerLocationObject = GetPlayerLocationObject();

            // Raise event
            RaiseOnAvailableLocationGameObjectEvent();
        }

        private IEnumerator UpdateLocation(int index, bool allowYield)
        {
            if (terrainArray[index].active && terrainArray[index].hasLocation && terrainArray[index].updateLocation)
            {
                int generation = worldGeneration;
                int locationPixelX = terrainArray[index].mapPixelX;
                int locationPixelY = terrainArray[index].mapPixelY;
#if SHOW_LAYOUT_TIMES
                System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
#endif
                // Disable update flag
                terrainArray[index].updateLocation = false;

                // Create location object
                DFLocation location;
                GameObject locationObject = CreateLocationGameObject(index, out location);
                if (locationObject)
                {
                    // Add building directory to location game object
                    BuildingDirectory buildingDirectory = locationObject.AddComponent<BuildingDirectory>();

                    DFBlock[] blocks;
                    buildingDirectory.SetLocation(location, out blocks);

                    // Add location to loose object list
                    LooseObjectDesc looseObject = new LooseObjectDesc();
                    looseObject.gameObject = locationObject;
                    looseObject.mapPixelX = terrainArray[index].mapPixelX;
                    looseObject.mapPixelY = terrainArray[index].mapPixelY;
                    looseObject.statefulObj = false;
                    looseObjectsList.Add(looseObject);

                    // Get location component
                    DaggerfallLocation dfLocation = locationObject.GetComponent<DaggerfallLocation>();

                    // Create billboard batch game objects for this location
                    // Streaming world always batches for performance, regardless of options
                    int natureArchive = ClimateSwaps.GetNatureArchive(dfLocation.CurrentNatureSet, dfLocation.CurrentSeason);
                    //TextureAtlasBuilder miscBillboardAtlas = dfUnity.MaterialReader.MiscBillboardAtlas;
                    DaggerfallBillboardBatch natureBillboardBatch = GameObjectHelper.CreateBillboardBatchGameObject(natureArchive, locationObject.transform);
                    DaggerfallBillboardBatch lightsBillboardBatch = GameObjectHelper.CreateBillboardBatchGameObject(TextureReader.LightsTextureArchive, locationObject.transform);
                    DaggerfallBillboardBatch animalsBillboardBatch = GameObjectHelper.CreateBillboardBatchGameObject(TextureReader.AnimalsTextureArchive, locationObject.transform);
                    //DaggerfallBillboardBatch miscBillboardBatch = GameObjectHelper.CreateBillboardBatchGameObject(miscBillboardAtlas.AtlasMaterial, locationObject.transform);

                    // Set hide flags
                    natureBillboardBatch.hideFlags = defaultHideFlags;
                    lightsBillboardBatch.hideFlags = defaultHideFlags;
                    animalsBillboardBatch.hideFlags = defaultHideFlags;
                    //miscBillboardBatch.hideFlags = defaultHideFlags;

                    // Position RMB blocks inside terrain area
                    int width = location.Exterior.ExteriorData.Width;
                    int height = location.Exterior.ExteriorData.Height;
                    DFPosition tilePos = TerrainHelper.GetLocationTerrainTileOrigin(location);
                    Vector3 origin = new Vector3(tilePos.X * RMBLayout.RMBTileSide, 2.0f * MeshReader.GlobalScale, tilePos.Y * RMBLayout.RMBTileSide);

                    // Create CityNavigation component
                    CityNavigation cityNavigation = dfLocation.gameObject.AddComponent<CityNavigation>();
                    cityNavigation.FormatNavigation(location.RegionName, location.Name, width, height);

                    // Create PopulationManager component for locations with wandering NPCs
                    if (location.MapTableData.LocationType == DFRegion.LocationTypes.TownCity ||
                        location.MapTableData.LocationType == DFRegion.LocationTypes.TownHamlet ||
                        location.MapTableData.LocationType == DFRegion.LocationTypes.TownVillage ||
                        location.MapTableData.LocationType == DFRegion.LocationTypes.HomeFarms ||
                        location.MapTableData.LocationType == DFRegion.LocationTypes.HomeWealthy ||
                        location.MapTableData.LocationType == DFRegion.LocationTypes.ReligionTemple ||
                        location.MapTableData.LocationType == DFRegion.LocationTypes.Tavern)
                    {
                        dfLocation.gameObject.AddComponent<PopulationManager>();
                    }

                    // Perform layout and yield after each block is placed
                    int blockIndex = 0;
                    for (int y = 0; y < height; ++y)
                    {
                        for (int x = 0; x < width; ++x, ++blockIndex)
                        {
                            if (allowYield)
                            {
                                while (Time.frameCount == lastLocationBlockFrame)
                                    yield return new WaitForEndOfFrame();
                                lastLocationBlockFrame = Time.frameCount;
                            }

                            if (generation != worldGeneration || !terrainArray[index].active ||
                                terrainArray[index].mapPixelX != locationPixelX ||
                                terrainArray[index].mapPixelY != locationPixelY ||
                                locationObject == null)
                            {
                                if (locationObject != null)
                                {
                                    looseObjectsList.RemoveAll(l => l.gameObject == locationObject);
                                    UnityEngine.Object.Destroy(locationObject);
                                }
                                yield break;
                            }

                            // Set block origin for billboard batches
                            // This causes next additions to be offset by this position
                            Vector3 blockOrigin = origin + new Vector3((x * RMBLayout.RMBSide), 0, (y * RMBLayout.RMBSide));
                            natureBillboardBatch.BlockOrigin = blockOrigin;
                            lightsBillboardBatch.BlockOrigin = blockOrigin;
                            animalsBillboardBatch.BlockOrigin = blockOrigin;
                            //miscBillboardBatch.BlockOrigin = blockOrigin;

                            // Add block
                            // Reuse the already parsed DFBlock from the location cache
                            // instead of re-reading and deserialising the RMB JSON by name.
                            GameObject go = GameObjectHelper.CreateRMBBlockGameObject(
                                blocks[blockIndex],
                                x,
                                y,
                                location.MapTableData.MapId,
                                location.LocationIndex,
                                false,
                                dfUnity.Option_CityBlockPrefab,
                                natureBillboardBatch,
                                lightsBillboardBatch,
                                animalsBillboardBatch,
                                null,
                                null,
                                dfLocation.CurrentNatureSet,
                                dfLocation.CurrentSeason,
                                false);

                            // Set game object properties
                            go.hideFlags = defaultHideFlags;
                            go.transform.parent = locationObject.transform;
                            go.transform.localPosition = blockOrigin;

                            // Set navigation info for this block
                            cityNavigation.SetRMBData(blocks[blockIndex], x, y);

                            // Optionally yield after placing block
                            if (allowYield)
                                yield return new WaitForEndOfFrame();
                        }
                    }
                    if (generation != worldGeneration || !terrainArray[index].active ||
                        terrainArray[index].mapPixelX != locationPixelX ||
                        terrainArray[index].mapPixelY != locationPixelY ||
                        locationObject == null)
                    {
                        if (locationObject != null)
                        {
                            looseObjectsList.RemoveAll(l => l.gameObject == locationObject);
                            UnityEngine.Object.Destroy(locationObject);
                        }
                        yield break;
                    }

                    // Apply climate once after all blocks are built instead of
                    // reprocessing every child mesh after each block.
                    dfLocation.ApplyClimateSettings();

                    // Register batch so DaggerfallLocation can refresh its season on day rollover.
                    dfLocation.SetNatureBillboardBatch(natureBillboardBatch);

                    // Apply billboard batches
                    natureBillboardBatch.Apply();
                    lightsBillboardBatch.Apply();
                    animalsBillboardBatch.Apply();
                    //miscBillboardBatch.Apply();

                    RaiseOnUpdateLocationGameObjectEvent(locationObject, allowYield);

                    //// TEST: Store a RAW image of navgrid
                    //string filename = string.Format("{0} [{1}x{2}].raw", location.Name, cityNavigation.CityWidth * 64, cityNavigation.CityHeight * 64);
                    //cityNavigation.SaveTestRawImage(Path.Combine(@"d:\test\navgrids\", filename));
                }

#if SHOW_LAYOUT_TIMES
                stopwatch.Stop();
                DaggerfallUnity.LogMessage(string.Format("Time to update location {1}: {0}ms", stopwatch.ElapsedMilliseconds, index), true);
#endif
            }
        }


        // Place a single terrain and mark it for update
        private void PlaceTerrain(int mapPixelX, int mapPixelY)
        {
            // Do nothing if out of range
            if (mapPixelX < MapsFile.MinMapPixelX || mapPixelX >= MapsFile.MaxMapPixelX ||
                mapPixelY < MapsFile.MinMapPixelY || mapPixelY >= MapsFile.MaxMapPixelY)
                return;
            

            // Get terrain key
            int key = TerrainHelper.MakeTerrainKey(mapPixelX, mapPixelY);

            // If terrain is available
            if (terrainIndexDict.ContainsKey(key))
            {
                // Terrain exists, check if active
                int index = terrainIndexDict[key];
                if (terrainArray[index].active)
                {
                    // Terrain already active in scene, nothing to do
                }
                else
                {
                    // Terrain inactive but available, re-activate terrain
                    terrainArray[index].active = true;
                    terrainArray[index].terrainObject.SetActive(true);
                    terrainArray[index].billboardBatchObject.SetActive(true);
                    // also set flag for updating locations if this terrain contains a location - so building data gets created again
                    // this fixes the missing buildings bug - see this forum-thread: https://forums.dfworkshop.net/viewtopic.php?f=4&t=3391&start=10)
                    terrainArray[index].updateLocation = terrainArray[index].hasLocation;

                    // Refresh seasonal material/nature if this pooled terrain was inactive across a day change.
                    DaggerfallTerrain dfTerrain = terrainArray[index].terrainObject.GetComponent<DaggerfallTerrain>();
                    if (dfTerrain != null && terrainArray[index].billboardBatchObject != null)
                    {
                        ClimateSeason pixelSeason = dfUnity.WorldTime.Now.GetClimateSeasonForMapPixel(terrainArray[index].mapPixelX, terrainArray[index].mapPixelY);
                        if (dfTerrain.CurrentSeason != pixelSeason)
                            terrainArray[index].updateNature = true;
                    }
                }
                // If any nature model replacements are used then do extra nature updates for any terrains moving into or out of distance 1 or less.
                if (dfUnity.TerrainNature.NatureMeshUsed)
                {
                    int prevDist = GetTerrainDist(prevMapPixel, terrainArray[index].mapPixelX, terrainArray[index].mapPixelY);
                    int currDist = GetTerrainDist(LocalPlayerGPS.CurrentMapPixel, terrainArray[index].mapPixelX, terrainArray[index].mapPixelY);
                    if ((prevDist == 1 && currDist > 1) || (currDist == 1 && prevDist > 1))
                        terrainArray[index].updateNature = true;
                }
                return;
            }

            // Need to place a new terrain, find next available terrain
            // This will either find a fresh terrain or recycle an old one
            int nextTerrain = FindNextAvailableTerrain();
            if (nextTerrain == -1)
                return;

            // Setup new terrain
            terrainArray[nextTerrain].active = true;
            terrainArray[nextTerrain].updateData = true;
            terrainArray[nextTerrain].updateNature = true;
            terrainArray[nextTerrain].updateRoadsign = true;
            terrainArray[nextTerrain].mapPixelX = mapPixelX;
            terrainArray[nextTerrain].mapPixelY = mapPixelY;
            if (!terrainArray[nextTerrain].terrainObject)
            {
                // Create game objects for new terrain
                // This is only done once then recycled
                CreateTerrainGameObjects(
                    mapPixelX,
                    mapPixelY,
                    out terrainArray[nextTerrain].terrainObject,
                    out terrainArray[nextTerrain].billboardBatchObject);
            }

            // Apply local transform
            float scale = MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale;
            int xdif = mapPixelX - mapOrigin.X;
            int ydif = mapPixelY - mapOrigin.Y;
            float verticalOffset = 0f;
            if (dfUnity.TerrainSampler is ITerrainVerticalOffset verticalSampler)
                verticalOffset = verticalSampler.TerrainOriginOffsetY(TerrainScale);

            Vector3 localPosition = new Vector3(xdif * scale, verticalOffset, -ydif * scale) + WorldCompensation;
            terrainArray[nextTerrain].terrainObject.transform.localPosition = localPosition;

            // Add new terrain index to dictionary
            terrainIndexDict.Add(key, nextTerrain);

            // Check if terrain has a location, if so it will be added on next update
            MapSummary mapSummary;
            terrainArray[nextTerrain].hasLocation = WorldMaps.HasLocation(mapPixelX, mapPixelY, out mapSummary);
            terrainArray[nextTerrain].updateLocation = terrainArray[nextTerrain].hasLocation;
        }

        // Finds next available terrain in array
        private int FindNextAvailableTerrain()
        {
            // Evaluate terrain array
            int found = -1;
            for (int i = 0; i < terrainArray.Length; i++)
            {
                // A null terrain has never been instantiated and is free
                if (terrainArray[i].terrainObject == null)
                {
                    found = i;
                    break;
                }

                // Inactive terrain object can be evaluated for recycling based
                // on distance from current map pixel
                if (!terrainArray[i].active)
                {
                    // If terrain out of range then recycle
                    if (!IsInRange(terrainArray[i].mapPixelX, terrainArray[i].mapPixelY))
                    {
                        found = i;
                        break;
                    }
                }
            }

            // Was a terrain found?
            if (found != -1)
            {
                // If we are recycling an inactive terrain, remove it from dictionary first
                int key = TerrainHelper.MakeTerrainKey(terrainArray[found].mapPixelX, terrainArray[found].mapPixelY);
                if (terrainIndexDict.ContainsKey(key))
                {
                    terrainIndexDict.Remove(key);
                }
                return found;
            }
            else
            {
                // Unable to find an available terrain
                // This should never happen unless TerrainDistance too high or maxTerrainArray too low
                DaggerfallUnity.LogMessage("StreamingWorld: Unable to find free terrain. Check maxTerrainArray is sized appropriately and you are collecting terrains. This can also happen when player movement speed too high.", true);
                if (Application.isEditor)
                    Debug.Break();
                else
                    Application.Quit();

                return -1;
            }
        }

        #endregion

        #region World Cleanup Methods

        // Remove managed child objects
        private void ClearStreamingWorld()
        {
            // Invalidate any coroutine-held terrain batch from the previous world.
            worldGeneration++;

            // Collect everything
            CollectTerrains(true);
            CollectLooseObjects(true);

            // Clear lists
            terrainIndexDict.Clear();
            TerrainHelper.ClearLocationBlendCache();

            // Raise event
            RaiseOnClearStreamingWorldEvent();
        }

        // Mark inactive any terrains outside of range
        private void CollectTerrains(bool collectAll = false)
        {
            for (int i = 0; i < terrainArray.Length; i++)
            {
                // Ignore uninitialised and inactive terrains
                if (terrainArray[i].terrainObject == null ||
                    !terrainArray[i].active)
                {
                    continue;
                }

                // If terrain out of range then mark inactive for recycling
                if (!IsInRange(terrainArray[i].mapPixelX, terrainArray[i].mapPixelY) || collectAll)
                {
                    // Mark terrain inactive
                    terrainArray[i].terrainObject.name = "Pooled";
                    terrainArray[i].active = false;
                    terrainArray[i].terrainObject.SetActive(false);
                    terrainArray[i].billboardBatchObject.SetActive(false);

                    // If collecting all then ensure terrain is out of range
                    // This fixes a bug where continuously loading same location overflows terrain buffer
                    if (collectAll)
                    {
                        terrainArray[i].mapPixelX = int.MinValue;
                        terrainArray[i].mapPixelY = int.MinValue;
                        terrainArray[i].updateLocation = terrainArray[i].hasLocation;
                    }
                }
            }
        }

        // Destroy any loose objects outside of range
        private void CollectLooseObjects(bool collectAll = false)
        {
            // Walk list backward to RemoveAt doesn't shift unprocessed items
            for (int i = looseObjectsList.Count; i-- > 0;)
            {
                if (!IsInRange(looseObjectsList[i].mapPixelX, looseObjectsList[i].mapPixelY) || collectAll)
                {
                    if (looseObjectsList[i].gameObject != null)
                    {
                        looseObjectsList[i].gameObject.SetActive(false);
                        StartCoroutine(DestroyGameObjectIterative(looseObjectsList[i].gameObject));
                    }
                    looseObjectsList.RemoveAt(i);
                }
            }
        }

        // Destroy direct children one per frame, then the root. Destroying the
        // root of a large city in a single frame creates a noticeable spike.
        private IEnumerator DestroyGameObjectIterative(GameObject gameObject)
        {
            if (gameObject == null)
                yield break;

            // Snapshot direct children; destroying block roots tears down their
            // subtrees at end of frame without recursively starting coroutines.
            int childCount = gameObject.transform.childCount;
            GameObject[] children = new GameObject[childCount];
            for (int i = 0; i < childCount; i++)
                children[i] = gameObject.transform.GetChild(i).gameObject;

            for (int i = 0; i < children.Length; i++)
            {
                if (children[i] != null)
                {
                    children[i].SetActive(false);
                    GameObject.Destroy(children[i]);
                }
                yield return new WaitForEndOfFrame();
            }

            if (gameObject != null)
                GameObject.Destroy(gameObject);
        }

        #endregion

        #region World Utility Methods

        // Teleports to map pixel with an optional reset or autoreposition
        void TeleportToMapPixel(int mapPixelX, int mapPixelY, Vector3 repositionOffset, RepositionMethods autoReposition)
        {
            if (autoReposition == RepositionMethods.DirectionFromStartMarker)
            {
                // Save travel origin
                travelStartX = LocalPlayerGPS.WorldX;
                travelStartZ = LocalPlayerGPS.WorldZ;
            }
            DFPosition worldPos = MapsFile.MapPixelToWorldCoord(mapPixelX, mapPixelY);
            LocalPlayerGPS.WorldX = worldPos.X;
            LocalPlayerGPS.WorldZ = worldPos.Y;
            UpdateWorldMaps();
            LocalPlayerGPS.UpdateWorldInfo();
            autoRepositionOffset = repositionOffset;
            autoRepositionMethod = autoReposition;
            suppressWorld = false;
            InitWorld();
            // Clear falling damage so player doesn't take damage if they were in the air before a transition
            GameManager.Instance.AcrobatMotor.ClearFallingDamage();
            RaiseOnTeleportToCoordinatesEvent(worldPos);
        }

        // Sets terrain neighbours
        // Should only be done after terrain is placed and collected
        private void UpdateNeighbours()
        {
            for (int i = 0; i < terrainArray.Length; i++)
            {
                // Check object exists
                if (!terrainArray[i].terrainObject)
                    continue;

                // Get DaggerfallTerrain
                DaggerfallTerrain dfTerrain = terrainArray[i].terrainObject.GetComponent<DaggerfallTerrain>();
                if (!dfTerrain)
                    continue;

                // Set or clear neighbours
                if (terrainArray[i].active)
                {
                    dfTerrain.LeftNeighbour = GetTerrain(dfTerrain.MapPixelX - 1, dfTerrain.MapPixelY);
                    dfTerrain.RightNeighbour = GetTerrain(dfTerrain.MapPixelX + 1, dfTerrain.MapPixelY);
                    dfTerrain.TopNeighbour = GetTerrain(dfTerrain.MapPixelX, dfTerrain.MapPixelY - 1);
                    dfTerrain.BottomNeighbour = GetTerrain(dfTerrain.MapPixelX, dfTerrain.MapPixelY + 1);
                }
                else
                {
                    dfTerrain.LeftNeighbour = null;
                    dfTerrain.RightNeighbour = null;
                    dfTerrain.TopNeighbour = null;
                    dfTerrain.BottomNeighbour = null;
                }

                // Update Unity Terrain
                dfTerrain.UpdateNeighbours();
            }
        }

        // Anything greater than TerrainDistance+1 is out of range
        private bool IsInRange(int mapPixelX, int mapPixelY)
        {
            if (mapPixelX == int.MinValue || mapPixelY == int.MinValue ||
                this.MapPixelX == int.MinValue || this.MapPixelY == int.MinValue)
            {
                return false;
            }

            if (Math.Abs(mapPixelX - this.MapPixelX) > TerrainDistance ||
                Math.Abs(mapPixelY - this.MapPixelY) > TerrainDistance)
            {
                return false;
            }

            return true;
        }

        // Create new terrain game objects
        public void CreateTerrainGameObjects(int mapPixelX, int mapPixelY, out GameObject terrainObject, out GameObject billboardBatchObject)
        {
            // Create new terrain object parented to streaming world
            terrainObject = GameObjectHelper.CreateDaggerfallTerrainGameObject(StreamingTarget);
            terrainObject.name = TerrainHelper.GetTerrainName(mapPixelX, mapPixelY);
            terrainObject.hideFlags = defaultHideFlags;

            // Create new billboard batch object parented to terrain
            billboardBatchObject = new GameObject();
            billboardBatchObject.name = string.Format("DaggerfallBillboardBatch [{0},{1}]", mapPixelX, mapPixelY);
            billboardBatchObject.hideFlags = defaultHideFlags;
            billboardBatchObject.transform.parent = terrainObject.transform;
            billboardBatchObject.transform.localPosition = Vector3.zero;
            billboardBatchObject.AddComponent<DaggerfallBillboardBatch>();
        }

        // Create new location game object
        private GameObject CreateLocationGameObject(int terrain, out DFLocation locationOut)
        {
            locationOut = new DFLocation();

            // Terrain must have a location
            DaggerfallTerrain dfTerrain = terrainArray[terrain].terrainObject.GetComponent<DaggerfallTerrain>();
            if (!dfTerrain.MapData.hasLocation)
                return null;

            // Get location data
            locationOut = WorldMaps.GetLocation(WorldMaps.GetRelativeTile(dfTerrain.MapData.mapPixelX, dfTerrain.MapData.mapPixelY), dfTerrain.MapData.mapLocationIndex);
            if (!locationOut.Loaded)
                return null;

            // Location terrain is flattened to the tile average height. Place the
            // location object at that same height so RMB blocks sit on the terrain.
            Terrain terrainInstance = dfTerrain.gameObject.GetComponent<Terrain>();
            float scale = terrainInstance.terrainData.heightmapScale.x;
            float xSamplePos = dfUnity.TerrainSampler.HeightmapDimension * 0.55f;
            float ySamplePos = dfUnity.TerrainSampler.HeightmapDimension * 0.55f;
            Vector3 pos = new Vector3(xSamplePos * scale, 0, ySamplePos * scale);
            float sampledHeight = terrainInstance.SampleHeight(pos + terrainArray[terrain].terrainObject.transform.position);
            float height = dfTerrain.MapData.averageHeight * dfUnity.TerrainSampler.MaxTerrainHeight * dfTerrain.TerrainScale;
            // Terrain.SampleHeight() is relative to the terrain object origin; add terrain Y when positioning.
            float localHeight = sampledHeight;
            #if PROJECTN_DEBUG_LOCATIONS
            Debug.LogFormat("[LocDebug] create {0} at pixel {1},{2} hasTerrainLoc={3} avgHeight={4} avgPlacedHeight={5} sampledHeight={6} localHeight={7} mapId={8}", locationOut.Name, dfTerrain.MapData.mapPixelX, dfTerrain.MapData.mapPixelY, dfTerrain.MapData.hasLocation, dfTerrain.MapData.averageHeight, height, sampledHeight, localHeight, locationOut.MapTableData.MapId);
            #endif

            // Spawn parent game object for new location
            GameObject locationObject = new GameObject(string.Format("DaggerfallLocation [Region={0}, Name={1}]", locationOut.RegionName, locationOut.Name));
            locationObject.transform.parent = StreamingTarget;
            locationObject.hideFlags = defaultHideFlags;
            locationObject.transform.position = terrainArray[terrain].terrainObject.transform.position + new Vector3(0, localHeight, 0);
            DaggerfallLocation dfLocation = locationObject.AddComponent<DaggerfallLocation>() as DaggerfallLocation;
            dfLocation.SetLocation(locationOut, false);

            // Raise event
            RaiseOnCreateLocationGameObjectEvent(dfLocation);

            return locationObject;
        }

        // Rebuild active neighbours after a location tile is updated so their
        // edge blend uses the freshly cached location height. Location tiles can
        // qualify too when the new location reaches their edge from outside their
        // own footprint (e.g. a small generated location next to a full-tile city).
        private void MarkNeighbourTerrainsForBlendUpdate(int mapPixelX, int mapPixelY)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;

                    int key = TerrainHelper.MakeTerrainKey(mapPixelX + dx, mapPixelY + dy);
                    int index;
                    if (terrainIndexDict.TryGetValue(key, out index) &&
                        terrainArray[index].active &&
                        TerrainHelper.HasNeighbourBlendForTile(mapPixelX + dx, mapPixelY + dy))
                    {
                        terrainArray[index].updateData = true;
                    }
                }
            }
        }

        // Update terrain data.
        public bool UpdateTerrainData(TerrainDesc terrainDesc)
        {
            DaggerfallTerrain dfTerrain = null;
            try
            {
                // Instantiate Daggerfall terrain
                dfTerrain = terrainDesc.terrainObject.GetComponent<DaggerfallTerrain>();
                if (!dfTerrain)
                    return false;

                dfTerrain.AbortUpdate();
                dfTerrain.TerrainScale = TerrainScale;
                dfTerrain.MapPixelX = terrainDesc.mapPixelX;
                dfTerrain.MapPixelY = terrainDesc.mapPixelY;
                dfTerrain.InstantiateTerrain();

                // Update data for terrain
                JobHandle updateTerrainDataJobHandle = dfTerrain.BeginMapPixelDataUpdate(dfUnity.TerrainTexturing);
                dfTerrain.ActiveUpdateJobHandle = updateTerrainDataJobHandle;

                return CompleteUpdateTerrainDataJobs(terrainDesc, dfTerrain, updateTerrainDataJobHandle);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                if (dfTerrain != null)
                    dfTerrain.AbortUpdate();
                return false;
            }
        }

        private bool CompleteUpdateTerrainDataJobs(TerrainDesc terrainDesc, DaggerfallTerrain dfTerrain, JobHandle updateTerrainDataJobHandle)
        {
            try
            {
                if (dfTerrain.HasPendingUpdateContinuation)
                {
                    updateTerrainDataJobHandle = dfTerrain.ResumeMapPixelDataUpdate(dfUnity.TerrainTexturing, updateTerrainDataJobHandle);
                    dfTerrain.ActiveUpdateJobHandle = updateTerrainDataJobHandle;
                }

                // Ensure jobs have completed.
                updateTerrainDataJobHandle.Complete();
                dfTerrain.ActiveUpdateJobHandle = default(JobHandle);
                dfTerrain.CompleteMapPixelDataUpdate(dfUnity.TerrainTexturing);

                // Promote data to live terrain
                dfTerrain.UpdateClimateMaterial(init);
                dfTerrain.PromoteTerrainData();

                // Only set active again once complete
                terrainDesc.terrainObject.SetActive(true);
                terrainDesc.terrainObject.name = TerrainHelper.GetTerrainName(dfTerrain.MapPixelX, dfTerrain.MapPixelY);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                dfTerrain.AbortUpdate();
                return false;
            }
        }

        // Update terrain data using coroutine to decouple from main thread & FPS.
        private IEnumerator UpdateTerrainDataCoroutine(TerrainDesc terrainDesc)
        {
            // Instantiate Daggerfall terrain
            DaggerfallTerrain dfTerrain = terrainDesc.terrainObject.GetComponent<DaggerfallTerrain>();
            if (dfTerrain)
            {
                dfTerrain.TerrainScale = TerrainScale;
                dfTerrain.MapPixelX = terrainDesc.mapPixelX;
                dfTerrain.MapPixelY = terrainDesc.mapPixelY;
                dfTerrain.InstantiateTerrain();
            }

            JobHandle updateTerrainDataJobHandle = dfTerrain.BeginMapPixelDataUpdate(dfUnity.TerrainTexturing);
            dfTerrain.ActiveUpdateJobHandle = updateTerrainDataJobHandle;
            while (true)
            {
                yield return new WaitUntil(() => updateTerrainDataJobHandle.IsCompleted);
                if (!dfTerrain.HasPendingUpdateContinuation)
                    break;
                bool resumeFailed = false;
                try
                {
                    updateTerrainDataJobHandle = dfTerrain.ResumeMapPixelDataUpdate(dfUnity.TerrainTexturing, updateTerrainDataJobHandle);
                    dfTerrain.ActiveUpdateJobHandle = updateTerrainDataJobHandle;
                }
                catch (Exception ex)
                {
                    Debug.LogException(ex);
                    dfTerrain.AbortUpdate();
                    terrainDesc.updateData = false;
                    resumeFailed = true;
                }
                if (resumeFailed)
                    yield break;
            }

            CompleteUpdateTerrainDataJobs(terrainDesc, dfTerrain, updateTerrainDataJobHandle);
        }

        // Update terrain nature
        public void UpdateTerrainNature(TerrainDesc terrainDesc)
        {
#if SHOW_LAYOUT_TIMES_NATURE
            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
#endif
            // Setup billboards
            DaggerfallTerrain dfTerrain = terrainDesc.terrainObject.GetComponent<DaggerfallTerrain>();
            DaggerfallBillboardBatch dfBillboardBatch = terrainDesc.billboardBatchObject.GetComponent<DaggerfallBillboardBatch>();
            if (dfTerrain && dfBillboardBatch)
            {
                // Get this terrain pixel's seasonal textures and nature archive
                ClimateSeason terrainSeason = dfUnity.WorldTime.Now.GetClimateSeasonForMapPixel(dfTerrain.MapPixelX, dfTerrain.MapPixelY);
                if (dfTerrain.UpdateClimateMaterial())
                    dfTerrain.PromoteTerrainMaterial();

                // Refresh custom prefab materials owned by this terrain.
                RuntimeMaterials[] runtimeMaterials = dfTerrain.GetComponentsInChildren<RuntimeMaterials>();
                for (int i = 0; i < runtimeMaterials.Length; i++)
                    runtimeMaterials[i].ApplyMaterials();

                DFLocation.ClimateSettings worldClimateSettings = MapsFile.GetWorldClimateSettings(dfTerrain.MapData.worldClimate);
                int natureArchive = ClimateSwaps.GetNatureArchive(ClimateSwaps.FromAPITextureSet(worldClimateSettings.NatureSet), terrainSeason);
                dfBillboardBatch.SetMaterial(natureArchive);
                int terrainDist = GetTerrainDist(LocalPlayerGPS.CurrentMapPixel, dfTerrain.MapPixelX, dfTerrain.MapPixelY);
                dfUnity.TerrainNature.LayoutNature(dfTerrain, dfBillboardBatch, TerrainScale, terrainDist);
            }

            // Only set active again once complete
            terrainDesc.billboardBatchObject.SetActive(true);
#if SHOW_LAYOUT_TIMES_NATURE
            stopwatch.Stop();
            DaggerfallUnity.LogMessage(string.Format("Time to update terrain natures for ({1},{2}): {0}ms", stopwatch.ElapsedMilliseconds, terrainDesc.mapPixelX, terrainDesc.mapPixelY), true);
#endif
        }

        public void UpdateTerrainRoadsign(TerrainDesc terrainDesc)
        {
            DaggerfallTerrain dfTerrain = terrainDesc.terrainObject.GetComponent<DaggerfallTerrain>();            
            // DaggerfallBillboardBatch dfBillboardBatch = terrainDesc.billboardBatchObject.GetComponent<DaggerfallBillboardBatch>();

            if (dfTerrain)
            {
                string path = string.Empty;

                // Generating walled town signs
                if (Arena2Overlay.FileExists(Path.Combine(DaggerfallUnity.Instance.RoadsignPath, "signdata_" + (dfTerrain.MapPixelX + dfTerrain.MapPixelY * MapsFile.MaxMapPixelX + (100 * Math.Pow(10, 8))) + ".json")))
                {

                }

                // Generating not-walled town signs
                if (Arena2Overlay.FileExists(Path.Combine(DaggerfallUnity.Instance.RoadsignPath, "signdata_" + (dfTerrain.MapPixelX + dfTerrain.MapPixelY * MapsFile.MaxMapPixelX + (50 * Math.Pow(10, 8))) + ".json")))
                {

                }

                // Generating non-town roadsigns
                int signCounter = 25;
                if (Arena2Overlay.FileExists(Path.Combine(DaggerfallUnity.Instance.RoadsignPath, "signdata_" + (dfTerrain.MapPixelX + dfTerrain.MapPixelY * MapsFile.MaxMapPixelX + (signCounter * Math.Pow(10, 8))) + ".json")))
                {
                    path = Path.Combine(DaggerfallUnity.Instance.RoadsignPath, "signdata_" + (dfTerrain.MapPixelX + dfTerrain.MapPixelY * MapsFile.MaxMapPixelX + (signCounter * Math.Pow(10, 8))) + ".json");

                    (DFPosition, string[][]) roadsign = JsonConvert.DeserializeObject<(DFPosition, string[][])>(Arena2Overlay.ReadAllText(path));
                    int terrainDist = GetTerrainDist(LocalPlayerGPS.CurrentMapPixel, dfTerrain.MapPixelX, dfTerrain.MapPixelY);
                    LayoutRoadsign(dfTerrain, TerrainScale, terrainDist, roadsign);
                }
            }
        }

        public static void LayoutRoadsign(DaggerfallTerrain dfTerrain, float terrainScale, int terrainDist, (DFPosition, string[][]) roadsign)
        {
            // Get terrain
            Terrain terrain = dfTerrain.gameObject.GetComponent<Terrain>();
            if (!terrain)
                return;

            // // Get terrain data
            TerrainData terrainData = terrain.terrainData;
            if (!terrainData)
                return;

            // Remove exiting billboards
            // string flatName = GameObjectHelper.GetGoFlatName(212, 6);
            // GameObject.FindObjectsByType();
            // GameObject.Destroy(flatName);
            // MeshReplacement.ClearNatureGameObjects(terrain);

            GameObject go = GameObjectHelper.CreateDaggerfallBillboardGameObject(212, 6, dfTerrain.transform);
            go.name += (" " + dfTerrain.MapPixelX + "-" + dfTerrain.MapPixelY);
            Vector2 tilePos = Vector2.zero;
            int tDim = MapsFile.WorldMapTileDim;
            int hDim = DaggerfallUnity.Instance.TerrainSampler.HeightmapDimension;
            float scale = terrainData.heightmapScale.x * (float)hDim / (float)tDim;
            float maxTerrainHeight = DaggerfallUnity.Instance.TerrainSampler.MaxTerrainHeight;
            float beachLine = DaggerfallUnity.Instance.TerrainSampler.BeachElevation;

            float steepness = terrainData.GetSteepness((float)roadsign.Item1.X / tDim, (float)roadsign.Item1.Y / tDim);
            float slopeSinkRatio = 70f;

            int hx = (int)Mathf.Clamp(hDim * ((float)roadsign.Item1.X / (float)tDim), 0, hDim - 1);
            int hy = (int)Mathf.Clamp(hDim * ((float)roadsign.Item1.Y / (float)tDim), 0, hDim - 1);
            float height = dfTerrain.MapData.heightmapSamples[hy, hx] * maxTerrainHeight;  // x & y swapped in heightmap for TerrainData.SetHeights()

            // Sample height and position billboard
            Vector3 pos = new Vector3(roadsign.Item1.X * scale, 0, roadsign.Item1.Y * scale);
            float height2 = terrain.SampleHeight(pos + terrain.transform.position);
            pos.y = height2 - (steepness / slopeSinkRatio) + 1.50f;

            // Add to batch unless a mesh replacement is found
            // int record = Random.Range(1, 32);
            go.transform.localPosition = pos;

            // Apply new batch
            go.SetActive(true);
        }

        // Gets terrain at map pixel coordinates, or null if not found
        private Terrain GetTerrain(int mapPixelX, int mapPixelY)
        {
            int key = TerrainHelper.MakeTerrainKey(mapPixelX, mapPixelY);
            if (terrainIndexDict.ContainsKey(key))
            {
                return terrainArray[terrainIndexDict[key]].terrainObject.GetComponent<Terrain>();
            }

            return null;
        }

        #endregion

        #region Player Utility Methods

        // Calculate the distance of terrain from given map position
        private int GetTerrainDist(DFPosition mapPosition, int terrainMapPixelX, int terrainMapPixelY)
        {
            DFPosition curMapPixel = LocalPlayerGPS.CurrentMapPixel;
            int dx = Mathf.Abs(terrainMapPixelX - mapPosition.X);
            int dy = Mathf.Abs(terrainMapPixelY - mapPosition.Y);
            return Mathf.Max(dx, dy);
        }

        private DaggerfallTerrain GetPlayerTerrain()
        {
            Transform terrainTransform = GetPlayerTerrainTransform();
            if (terrainTransform)
                return terrainTransform.GetComponent<DaggerfallTerrain>();

            return null;
        }

        // Gets transform of the terrain player is standing on
        private Transform GetPlayerTerrainTransform()
        {
            int key = TerrainHelper.MakeTerrainKey(MapPixelX, MapPixelY);
            if (!terrainIndexDict.ContainsKey(key))
                return null;

            return terrainArray[terrainIndexDict[key]].terrainObject.transform;
        }

        // Repositions player in world after a teleport.
        // If position.y is less than terrain height then player will be raised to sit on terrain.
        // If grounded is true, position.y will be unconditionally set to terrain height.
        // Terrain data must already be loaded and LocalGPS must be attached to your player game object.
        private void RepositionPlayer(int mapPixelX, int mapPixelY, Vector3 position, bool grounded = false)
        {
            // Get terrain key
            int key = TerrainHelper.MakeTerrainKey(mapPixelX, mapPixelY);
            if (!terrainIndexDict.ContainsKey(key))
                return;

            // Get terrain
            Terrain terrain = terrainArray[terrainIndexDict[key]].terrainObject.GetComponent<Terrain>();
            if (terrain == null || terrain.terrainData == null)
            {
                Debug.LogWarning("StreamingWorld: terrain " + mapPixelX + "," + mapPixelY + " is not ready for reposition yet.");
                return;
            }

            // Sample height at this position
            CharacterController controller = LocalPlayerGPS.gameObject.GetComponent<CharacterController>();
            if (!controller)
            {
                Debug.LogError("StreamingWorld: Could not find CharacterController peered with LocalPlayerGPS.");
                return;
            }

            IsRepositioningPlayer = true;
            try
            {
                // Get target position at terrain height + player standing height
                // This is our minimum height before player falls through world
                Vector3 targetPosition = new Vector3(position.x, 0, position.z);
                float height = terrain.SampleHeight(targetPosition + terrain.transform.position) + terrain.transform.position.y;
                targetPosition.y = height + controller.height / 2f + 0.15f;

                // If desired position is higher then minimum position then we can safely use that
                if (!grounded && position.y > targetPosition.y)
                    targetPosition.y = position.y;

                // Move player object to new position
                LocalPlayerGPS.transform.position = targetPosition;

                // Clear falling damage so player doesn't take damage after reposition
                GameManager.Instance.AcrobatMotor.ClearFallingDamage();

                // Perform another pass at collecting loose objects as sometimes they don't clean up properly after fast travel
                // This is more common the more loose objects are present in scene, such as with a greater TerrainDistance
                CollectLooseObjects();

                ResyncWorldCoordinates();
                lastSafePlayerPos = LocalPlayerGPS.transform.position;
                hasLastSafePlayerPos = true;
            }
            finally
            {
                IsRepositioningPlayer = false;
            }
        }

        // Position player outside first dungeon door of this location
        private void PositionPlayerToDungeonExit(DaggerfallLocation location = null)
        {
            // If location is null, try current player location and bail if not found
            if (!location)
            {
                location = GetPlayerLocationObject();
                if (!location)
                    return;
            }

            DaggerfallStaticDoors[] doors = location.StaticDoorCollections;

            // If no doors found then just position to origin
            if (doors == null || doors.Length == 0)
            {
                RepositionPlayer(MapPixelX, MapPixelY, Vector3.zero);
                return;
            }

            // Find vertically lowest dungeon door, this should be the ground-level door
            int foundIndex = -1;
            float lowestHeight = float.MaxValue;
            DaggerfallStaticDoors foundCollection = null;
            Vector3 foundDoorNormal = Vector3.zero;
            foreach (var collection in doors)
            {
                for (int i = 0; i < collection.Doors.Length; i++)
                {
                    if (collection.Doors[i].doorType == DoorTypes.DungeonEntrance)
                    {
                        Vector3 pos = collection.GetDoorPosition(i);
                        if (pos.y < lowestHeight)
                        {
                            lowestHeight = pos.y;
                            foundCollection = collection;
                            foundDoorNormal = collection.GetDoorNormal(i);
                            foundIndex = i;
                        }
                    }
                }
            }

            // Position player outside door position
            if (foundCollection)
            {
                Vector3 startPosition = foundCollection.GetDoorPosition(foundIndex);
                startPosition += foundDoorNormal * (GameManager.Instance.PlayerController.radius + 0.1f);
                RepositionPlayer(MapPixelX, MapPixelY, startPosition);
            }
            else
            {
                RepositionPlayer(MapPixelX, MapPixelY, Vector3.zero);
            }

            // Set player facing away from door
            PlayerMouseLook playerMouseLook = GameManager.Instance.PlayerMouseLook;
            if (playerMouseLook)
            {
                playerMouseLook.SetHorizontalFacing(foundDoorNormal);
            }
        }

        private void PositionPlayerToLocation()
        {
            // Find current location
            DaggerfallLocation currentLocation = GetPlayerLocationObject();
            if (!currentLocation)
            {
                // No location found, fall back to terrain origin at ground level
                RepositionPlayer(MapPixelX, MapPixelY, Vector3.zero, true);
                return;
            }

            // Get location dimensions for positioning
            int width = currentLocation.Summary.BlockWidth;
            int height = currentLocation.Summary.BlockHeight;
            DFPosition tilePos = TerrainHelper.GetLocationTerrainTileOrigin(currentLocation.Summary.LegacyLocation);
            Vector3 origin = new Vector3(tilePos.X * RMBLayout.RMBTileSide, 2.0f * MeshReader.GlobalScale, tilePos.Y * RMBLayout.RMBTileSide);

            // Position player to random side of location
            PositionPlayerToLocation(
                MapPixelX,
                MapPixelY,
                currentLocation,
                origin,
                width,
                height,
                (currentLocation.Summary.LocationType == DFRegion.LocationTypes.TownCity ||
                currentLocation.Summary.LocationType == DFRegion.LocationTypes.HomeYourShips),
                currentLocation.Summary.LocationType != DFRegion.LocationTypes.HomeYourShips);
        }

        // Sets player to ground level near a location
        // Will spawn at a random edge facing location
        // Can use start markers if present
        private void PositionPlayerToLocation(
            int mapPixelX,
            int mapPixelY,
            DaggerfallLocation dfLocation,
            Vector3 origin,
            int mapWidth,
            int mapHeight,
            bool useNearestStartMarker = false,
            bool grounded = true)
        {
            UnityEngine.Random.InitState(DateTime.Now.Millisecond);

            int side;
            if (travelStartX == null || travelStartZ == null)
            {
                // Randomly pick one side of location to spawn
                side = UnityEngine.Random.Range(0, 4);
            }
            else
            {
                // use travel origin as a facing hint
                int worldDeltaX = LocalPlayerGPS.WorldX - (int)travelStartX;
                int worldDeltaZ = LocalPlayerGPS.WorldZ - (int)travelStartZ;

                if (worldDeltaX == 0 && worldDeltaZ == 0)
                    side = UnityEngine.Random.Range(0, 4);
                else
                {
                    int px = Math.Abs(worldDeltaX);
                    int pz = Math.Abs(worldDeltaZ);
                    // if travel start is distant enough, chances of hitting square sides are
                    // approximatively px/(px+pz) and pz/(px+pz)
                    int random = UnityEngine.Random.Range(0, px + pz);
                    if (px > pz)
                    {
                        // direction is mainly E-W, do we hit square front side?
                        if (random < px)
                            side = worldDeltaX > 0 ? 3 : 2;
                        else
                            side = worldDeltaZ > 0 ? 1 : 0;
                    }
                    else
                    {
                        // direction is mainly N-S, do we hit square front side?
                        if (random < pz)
                            side = worldDeltaZ > 0 ? 1 : 0;
                        else
                            side = worldDeltaX > 0 ? 3 : 2;
                    }
                }
                // Debug.Log(String.Format("{0},{1} => {2},{3}: facing {4}", (int)travelStartX, (int)travelStartZ, LocalPlayerGPS.WorldX, LocalPlayerGPS.WorldZ, side));
                travelStartX = null;
                travelStartZ = null;
            }

            // Get half width and height
            float halfWidth = (float)mapWidth * 0.5f * RMBLayout.RMBSide;
            float halfHeight = (float)mapHeight * 0.5f * RMBLayout.RMBSide;
            Vector3 centre = origin + new Vector3(halfWidth, 0, halfHeight);

            // Sometimes buildings are right up to edge of block
            // Extra distance places player a little bit outside location area
            float extraDistance = RMBLayout.RMBSide * 0.1f;

            // Start player in position
            Vector3 newPlayerPosition = centre;
            PlayerMouseLook mouseLook = LocalPlayerGPS.GetComponentInChildren<PlayerMouseLook>();
            if (mouseLook)
            {
                switch (side)
                {
                    case 0:         // North
                        newPlayerPosition += new Vector3(0, 0, (halfHeight + extraDistance));
                        mouseLook.SetFacing(180, 0);
                        //LocalPlayerGPS.gameObject.SendMessage("SetFacing", Vector3.back, SendMessageOptions.DontRequireReceiver);
                        //Debug.Log("Spawned player north.");
                        break;
                    case 1:         // South
                        newPlayerPosition += new Vector3(0, 0, -(halfHeight + extraDistance));
                        mouseLook.SetFacing(0, 0);
                        //LocalPlayerGPS.gameObject.SendMessage("SetFacing", Vector3.forward, SendMessageOptions.DontRequireReceiver);
                        //Debug.Log("Spawned player south.");
                        break;
                    case 2:         // East
                        newPlayerPosition += new Vector3((halfWidth + extraDistance), 0, 0);
                        mouseLook.SetFacing(270, 0);
                        //LocalPlayerGPS.gameObject.SendMessage("SetFacing", Vector3.left, SendMessageOptions.DontRequireReceiver);
                        //Debug.Log("Spawned player east.");
                        break;
                    case 3:         // West
                        newPlayerPosition += new Vector3(-(halfWidth + extraDistance), 0, 0);
                        mouseLook.SetFacing(90, 0);
                        //LocalPlayerGPS.gameObject.SendMessage("SetFacing", Vector3.right, SendMessageOptions.DontRequireReceiver);
                        //Debug.Log("Spawned player west.");
                        break;
                }
            }

            // Adjust to nearest start marker if requested
            if (useNearestStartMarker)
            {
                float smallestDistance = float.MaxValue;
                int closestMarker = -1;
                GameObject[] startMarkers = dfLocation.StartMarkers;
                for (int i = 0; i < startMarkers.Length; i++)
                {
                    float distance = Vector3.Distance(newPlayerPosition, startMarkers[i].transform.position);
                    if (distance < smallestDistance)
                    {
                        smallestDistance = distance;
                        closestMarker = i;
                    }
                }
                if (closestMarker != -1)
                {
                    //PositionPlayerToTerrain(mapPixelX, mapPixelY, startMarkers[closestMarker].transform.position);
                    RepositionPlayer(mapPixelX, mapPixelY, startMarkers[closestMarker].transform.position, grounded);
                    return;
                }
            }

            // Just position to outside location
            //PositionPlayerToTerrain(mapPixelX, mapPixelY, newPlayerPosition);
            RepositionPlayer(mapPixelX, mapPixelY, newPlayerPosition, grounded);
        }

        // Align player to ground
        private bool FixStanding(Transform playerTransform, float playerHeight, float extraHeight = 0, float extraDistance = 0)
        {
            RaycastHit hit;
            Ray ray = new Ray(playerTransform.position + (Vector3.up * extraHeight), Vector3.down);
            if (Physics.Raycast(ray, out hit, (playerHeight * 2) + extraHeight + extraDistance))
            {
                // Position player at hit position plus just over half controller height up
                playerTransform.position = hit.point + Vector3.up * (playerHeight * 0.6f);
                return true;
            }

            return false;
        }

        // Resync world coordinates after changing player transform position
        void ResyncWorldCoordinates()
        {
            Vector3 playerPos = LocalPlayerGPS.transform.position;
            DFPosition mapPixelOrigin = MapsFile.MapPixelToWorldCoord(MapPixelX, MapPixelY);
            worldX = mapPixelOrigin.X + (playerPos.x * SceneMapRatio);
            worldZ = mapPixelOrigin.Y + (playerPos.z * SceneMapRatio);
            lastPlayerPos = playerPos;
        }

        // Destroy untracked objects parented to streaming target
        // This will remove loose enemies, missiles, etc. on load or new game
        // These dynamically spawned objects are fully untracked in wilderness
        void CleanupUntrackedObjects()
        {
            // Destroy loose enemies
            EnemyMotor[] enemies = StreamingTarget.GetComponentsInChildren<EnemyMotor>();
            foreach(EnemyMotor enemy in enemies)
                GameObject.Destroy(enemy.gameObject);

            // Destroy loose missiles
            DaggerfallMissile[] missiles = StreamingTarget.GetComponentsInChildren<DaggerfallMissile>();
            foreach (DaggerfallMissile missile in missiles)
                GameObject.Destroy(missile.gameObject);
        }

        private void StartGameBehaviour_OnNewGame()
        {
            TerrainHelper.ClearLocationBlendCache();
            CleanupUntrackedObjects();
        }

        private void SaveLoadManager_OnStartLoad(SaveData_v1 saveData)
        {
            TerrainHelper.ClearLocationBlendCache();
            CleanupUntrackedObjects();
        }

        #endregion

        #region Startup/Shutdown Methods

        private bool ReadyCheck()
        {
            if (suppressWorld)
                return false;
            

            if (isReady)
                return true;

            if (dfUnity == null)
            {
                dfUnity = DaggerfallUnity.Instance;
            }

            if (LocalPlayerGPS == null)
                return false;
            else            
                InitWorld();
            

            // Do nothing if DaggerfallUnity not ready
            if (!dfUnity.IsReady)
            {
                DaggerfallUnity.LogMessage("StreamingWorld: DaggerfallUnity component is not ready. Have you set your Arena2 path?");
                return false;
            }

            // Perform initial runtime setup
            if (Application.isPlaying)
            {
                // Fix coastal climate data
                // TerrainHelper.DilateCoastalClimate(dfUnity.ContentReader, 2);

                // Smooth steep location on steep gradients
                // TODO: What is this supposed to be doing? It doesn't seem to change any data that's used anywhere..
                // TerrainHelper.SmoothLocationNeighbourhood();
            }

            // Raise ready flag
            isReady = true;
            RaiseOnReadyEvent();

            return true;
        }

        private string GetDebugString()
        {
            string final = string.Format("[{0},{1}] [{2},{3}] You are in the {4} region with a {5} climate.",
                MapPixelX,
                MapPixelY,
                LocalPlayerGPS.WorldX,
                LocalPlayerGPS.WorldZ,
                LocalPlayerGPS.CurrentLocalizedRegionName,
                LocalPlayerGPS.ClimateSettings.ClimateType.ToString());
            if (LocalPlayerGPS.CurrentLocation.Loaded)
            {
                final += string.Format(" {0} is nearby.", LocalPlayerGPS.CurrentLocalizedLocationName);
            }

            return final;
        }

        #endregion

        #region Editor Support

#if UNITY_EDITOR

        public void __EditorFindLocation()
        {
            DFLocation location;
            if (!GameObjectHelper.FindMultiNameLocation(EditorFindLocationString, out location))
            {
                DaggerfallUnity.LogMessage(string.Format("Could not find location [Region={0}, Name={1}]", location.RegionName, location.Name), true);
                return;
            }

            int longitude = (int)location.MapTableData.Longitude;
            int latitude = (int)location.MapTableData.Latitude;
            DFPosition pos = MapsFile.LongitudeLatitudeToMapPixel(longitude, latitude);

            MapPixelX = pos.X;
            MapPixelY = pos.Y;
        }

        public void __EditorGetFromPlayerGPS()
        {
            if (LocalPlayerGPS != null)
            {
                DFPosition pos = MapsFile.WorldCoordToMapPixel(LocalPlayerGPS.WorldX, LocalPlayerGPS.WorldZ);
                MapPixelX = pos.X;
                MapPixelY = pos.Y;
            }
        }

        public void __EditorApplyToPlayerGPS()
        {
            if (LocalPlayerGPS != null)
            {
                DFPosition pos = MapsFile.MapPixelToWorldCoord(MapPixelX, MapPixelY);
                LocalPlayerGPS.WorldX = pos.X;
                LocalPlayerGPS.WorldZ = pos.Y;
            }
        }

#endif

        #endregion

        #region Event Handlers

        // OnReady
        public delegate void OnReadyEventHandler();
        public static event OnReadyEventHandler OnReady;
        protected virtual void RaiseOnReadyEvent()
        {
            if (OnReady != null)
                OnReady();
        }

        // OnTeleportToCoordinates
        public delegate void OnTeleportToCoordinatesEventHandler(DFPosition worldPos);
        public static event OnTeleportToCoordinatesEventHandler OnTeleportToCoordinates;
        protected virtual void RaiseOnTeleportToCoordinatesEvent(DFPosition worldPos)
        {
            if (OnTeleportToCoordinates != null)
                OnTeleportToCoordinates(worldPos);
        }

        // OnPreInitWorld
        public delegate void OnPreInitWorldEventHandler();
        public static event OnPreInitWorldEventHandler OnPreInitWorld;
        protected virtual void RaiseOnPreInitWorldEvent()
        {
            if (OnPreInitWorld != null)
                OnPreInitWorld();
        }

        // OnInitWorld
        public delegate void OnInitWorldEventHandler();
        public static event OnInitWorldEventHandler OnInitWorld;
        protected virtual void RaiseOnInitWorldEvent()
        {
            if (OnInitWorld != null)
                OnInitWorld();
        }

        // OnUpdateTerrainsStart
        public delegate void OnUpdateTerrainsStartEventHandler();
        public static event OnUpdateTerrainsStartEventHandler OnUpdateTerrainsStart;
        protected virtual void RaiseOnUpdateTerrainsStartEvent()
        {
            if (OnUpdateTerrainsStart != null)
                OnUpdateTerrainsStart();
        }

        // OnUpdateTerrainsEnd
        public delegate void OnUpdateTerrainsEndEventHandler();
        public static event OnUpdateTerrainsEndEventHandler OnUpdateTerrainsEnd;
        protected virtual void RaiseOnUpdateTerrainsEndEvent()
        {
            if (OnUpdateTerrainsEnd != null)
                OnUpdateTerrainsEnd();
        }

        // OnClearStreamingWorld
        public delegate void OnClearStreamingWorldEventHandler();
        public static event OnClearStreamingWorldEventHandler OnClearStreamingWorld;
        protected virtual void RaiseOnClearStreamingWorldEvent()
        {
            if (OnClearStreamingWorld != null)
                OnClearStreamingWorld();
        }

        // OnCreateLocationGameObject
        public delegate void OnCreateLocationGameObjectEventHandler(DaggerfallLocation dfLocation);
        public static event OnCreateLocationGameObjectEventHandler OnCreateLocationGameObject;
        protected virtual void RaiseOnCreateLocationGameObjectEvent(DaggerfallLocation dfLocation)
        {
            if (OnCreateLocationGameObject != null)
                OnCreateLocationGameObject(dfLocation);
        }

        // OnUpdateLocationGameObject
        public delegate void OnUpdateLocationGameObjectEventHandler(GameObject locationObject, bool allowYeld);
        public static event OnUpdateLocationGameObjectEventHandler OnUpdateLocationGameObject;
        protected virtual void RaiseOnUpdateLocationGameObjectEvent(GameObject locationObject, bool allowYeld)
        {
            if (OnUpdateLocationGameObject != null)
                OnUpdateLocationGameObject(locationObject, allowYeld);
        }

        // OnAvailableLocationGameObject
        public delegate void OnAvailableLocationGameObjectHandler();
        public static event OnAvailableLocationGameObjectHandler OnAvailableLocationGameObject;
        protected virtual void RaiseOnAvailableLocationGameObjectEvent()
        {
            if (OnAvailableLocationGameObject != null)
                OnAvailableLocationGameObject();
        }

        // OnFloatingOriginChange
        public delegate void OnFloatingOriginChangeEventHandler();
        public static event OnFloatingOriginChangeEventHandler OnFloatingOriginChange;
        protected virtual void RaiseOnFloatingOriginChangeEvent()
        {
            if (OnFloatingOriginChange != null)
                OnFloatingOriginChange();
        }

        #endregion
    }
}