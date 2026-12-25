// ProjectN Water content compatibility layer.
// Adapts the ported Deep Waters content scripts (MIT, jet082) to the
// terrain-owned ocean core (ProjectNWaterWorld/ProjectNTerrainSampler).

using System;
using System.Collections.Generic;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Serialization;
using UnityEngine;

namespace DeepWaters
{
    internal struct DeepWaterColumn
    {
        internal DaggerfallTerrain DaggerfallTerrain;
        internal Terrain Terrain;
        internal TerrainData TerrainData;
        internal Transform Parent;
        internal float SeafloorLocalY;
        internal float OceanLocalY;
        internal float SeafloorWorldY;
        internal float OceanWorldY;
        internal int SampleX;
        internal int SampleY;

        internal float Depth
        {
            get { return OceanWorldY - SeafloorWorldY; }
        }
    }

    /// <summary>
    /// Content-facing snapshot of the old Deep Waters settings. The core has
    /// no mod settings UI; these defaults match the upstream midpoint values.
    /// </summary>
    internal class DeepWaters
    {
        internal static DeepWaters Instance { get; } = new DeepWaters();
        internal static DeepWaterMod Mod { get { return null; } }

        internal const int MaxLiveFishLimit = 1080;

        internal float WaterDepth = ProjectNWaterConfig.WaterDepth;
        internal bool SpawnWaterSurfaces = true;
        internal bool SpawnUnderwaterEnemies = true;
        internal int MaxLiveEnemies = 8;
        internal float EnemyFrequency = 0.5f;
        internal float PassiveFishFrequency = 3.0f;
        internal int MaxLiveFish = MaxLiveFishLimit;
        internal bool SpawnUnderwaterDecorations = true;
        internal int DecorationPopulateRadius = 3;
        internal float DecorationFrequency = 3.75f;
        internal int MaxDecorationsPerTile = 768;
        internal float SeafloorLootRate = 0.7f;
        internal int MaxLiveLootObjects = 32;
        internal float TreasureClusterRate = 0.1f;
        internal int MaxLiveTreasureClusters = 3;
        internal bool TreasureCove = false;
        internal float DarkerSurfaceWater = 0.5f;
        internal float UnderwaterFogStrength = ProjectNWaterConfig.UnderwaterFogStrength;
        internal float UnderwaterFogDistance = 0.5f;
        internal bool ArgonianInfiniteBreath = true;
        internal float SwimSpeedMultiplier = 1f;
        internal bool EnableSwimStroke = false;
    }

    internal static class DeepBathymetry
    {
        internal static float MaxAbsoluteDepth { get { return ProjectNBathymetry.MaxDepthMeters; } }
    }

    // Legacy mod-asset shim. Kept null so existing guards compile; fish and
    // shaders are loaded from Resources by the adapted callers.
    internal class DeepWaterMod
    {
        internal object AssetBundle { get { return null; } }
        internal bool HasAsset(string name) { return false; }
        internal T GetAsset<T>(string name) where T : UnityEngine.Object { return null; }
        internal void LoadAssetBundle() { }
    }

    internal static class ProjectNWaterContentUtil
    {
        internal static int GetBiomeClimateIndex(DaggerfallTerrain dfTerrain)
        {
            if (dfTerrain == null)
                return 0;

            DaggerfallUnity dfu = DaggerfallUnity.Instance;
            if (dfu == null || dfu.ContentReader == null || dfu.ContentReader.MapFileReader == null)
                return 0;

            int mapX = Mathf.Clamp(dfTerrain.MapPixelX, 0, MapsFile.MaxMapPixelX - 1);
            int mapY = Mathf.Clamp(dfTerrain.MapPixelY, 0, MapsFile.MaxMapPixelY - 1);
            int climate = dfu.ContentReader.MapFileReader.GetClimateIndex(mapX, mapY);
            if (climate != (int)MapsFile.Climates.Ocean)
                return climate;

            // Offshore ocean pixels inherit the dominant nearby land climate
            // for biome-appropriate fish and decorations.
            int bestClimate = climate;
            int bestCount = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;
                    int nx = mapX + dx;
                    int ny = mapY + dy;
                    if (nx < 0 || ny < 0 || nx >= MapsFile.MaxMapPixelX || ny >= MapsFile.MaxMapPixelY)
                        continue;
                    int candidate = dfu.ContentReader.MapFileReader.GetClimateIndex(nx, ny);
                    if (candidate == (int)MapsFile.Climates.Ocean)
                        continue;
                    int count = CountNeighborClimate(dfu, mapX, mapY, candidate, climate);
                    if (count > bestCount)
                    {
                        bestClimate = candidate;
                        bestCount = count;
                    }
                }
            }
            return bestClimate;
        }

        static int CountNeighborClimate(DaggerfallUnity dfu, int mapX, int mapY, int climate, int fallback)
        {
            int count = 0;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;
                    int nx = mapX + dx;
                    int ny = mapY + dy;
                    int c = nx < 0 || ny < 0 || nx >= MapsFile.MaxMapPixelX || ny >= MapsFile.MaxMapPixelY
                        ? fallback
                        : dfu.ContentReader.MapFileReader.GetClimateIndex(nx, ny);
                    if (c == climate)
                        count++;
                }
            }
            return count;
        }

        internal static bool TerrainHasWater(DaggerfallTerrain dfTerrain)
        {
            if (dfTerrain == null || dfTerrain.MapData.heightmapSamples == null)
                return false;

            DaggerfallUnity dfu = DaggerfallUnity.Instance;
            if (dfu == null || dfu.TerrainSampler == null)
                return false;

            ITerrainSampler sampler = dfu.TerrainSampler;
            float threshold = sampler.OceanElevation / Mathf.Max(0.0001f, sampler.MaxTerrainHeight);
            float[,] heights = dfTerrain.MapData.heightmapSamples;
            int rows = heights.GetLength(0);
            int cols = heights.GetLength(1);
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                    if (heights[y, x] <= threshold)
                        return true;
            return false;
        }

        internal static bool HasPromotedWaterTerrain(DaggerfallTerrain dfTerrain)
        {
            if (dfTerrain == null)
                return false;
            Terrain terrain = dfTerrain.GetComponent<Terrain>();
            return terrain != null && terrain.terrainData != null &&
                   dfTerrain.MapData.heightmapSamples != null &&
                   TerrainHasWater(dfTerrain);
        }
    }

    public static class DeepWaterWorld
    {
        internal const float FogAheadSpawnChance = 0.5f;
        private const float SpawnRevealLeadSeconds = 2f;
        private const float FogAheadBandMeters = 25f;
        private const float FogAheadArcDegrees = 45f;
        private const float AboveBelowHorizontalRadius = 12f;
        internal const float MaxDepthSpawnMultiplier = 2.0f;

        internal static float TileWorldSize
        {
            get { return ProjectNWaterWorld.TileWorldSize; }
        }

        internal static float UnderwaterVisionDistance
        {
            get { return ProjectNWaterConfig.UnderwaterVisionDistance; }
        }

        internal static bool TryGetPlayerPosition(out Vector3 position)
        {
            position = Vector3.zero;
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame() || gameManager.PlayerObject == null)
                return false;
            position = gameManager.PlayerObject.transform.position;
            return true;
        }

        internal static bool IsPlayerInExteriorWaterContext()
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame() || gameManager.PlayerObject == null)
                return false;

            if (gameManager.PlayerEnterExit != null && !gameManager.PlayerEnterExit.IsPlayerInside)
                return true;

            return gameManager.PlayerMotor != null &&
                   gameManager.PlayerMotor.OnExteriorWater != PlayerMotor.OnExteriorWaterMethod.None;
        }

        internal static bool IsPlayerInOrAboveDeepWater(float minimumDepth)
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame() ||
                gameManager.PlayerObject == null || gameManager.MainCamera == null)
                return false;

            float oceanSurfaceY;
            if (!TryGetCachedOceanSurfaceWorldY(out oceanSurfaceY))
                return false;

            if (gameManager.MainCamera.transform.position.y < oceanSurfaceY - 0.25f)
                return true;

            DeepWaterColumn column;
            if (!TryGetWaterColumn(gameManager.PlayerObject.transform.position.x,
                gameManager.PlayerObject.transform.position.z, out column))
                return false;

            return column.Depth >= minimumDepth;
        }

        internal static float PickRingDistance(float minDistance, float maxDistance)
        {
            float minSq = minDistance * minDistance;
            float maxSq = maxDistance * maxDistance;
            return Mathf.Sqrt(Mathf.Lerp(minSq, maxSq, UnityEngine.Random.value));
        }

        internal static bool IsBehindPlayerHeading(Vector3 worldPos, Vector3 playerPos)
        {
            Vector3 forward = Vector3.zero;
            GameManager gameManager = GameManager.Instance;
            if (gameManager != null && gameManager.MainCamera != null)
                forward = gameManager.MainCamera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                return false;

            Vector3 to = worldPos - playerPos;
            to.y = 0f;
            if (to.sqrMagnitude < AboveBelowHorizontalRadius * AboveBelowHorizontalRadius)
                return false;

            return Vector3.Dot(forward, to) < 0f;
        }

        internal static float DepthSpawnMultiplier()
        {
            Vector3 playerPos;
            if (!TryGetPlayerPosition(out playerPos))
                return 1f;

            DeepWaterColumn column;
            if (!TryGetWaterColumn(playerPos.x, playerPos.z, out column))
                return 1f;

            float maxDepth = Mathf.Max(1f, DeepWaters.Instance.WaterDepth);
            return Mathf.Lerp(1f, MaxDepthSpawnMultiplier, Mathf.Clamp01(column.Depth / maxDepth));
        }

        internal static int RollCount(float scaledCount)
        {
            int targetCount = Mathf.FloorToInt(Mathf.Max(0f, scaledCount));
            if (UnityEngine.Random.value < scaledCount - targetCount)
                targetCount++;
            return targetCount;
        }

        internal static float SpawnRevealDistance()
        {
            GameManager gameManager = GameManager.Instance;
            Vector3 velocity = gameManager != null && gameManager.PlayerController != null
                ? gameManager.PlayerController.velocity
                : Vector3.zero;
            velocity.y = 0f;
            return UnderwaterVisionDistance + velocity.magnitude * SpawnRevealLeadSeconds;
        }

        internal static bool TryPickFogAheadPoint(Vector3 center, float maxDistance, out Vector3 point)
        {
            point = center;
            Vector3 forward = Vector3.zero;
            GameManager gameManager = GameManager.Instance;
            if (gameManager != null && gameManager.MainCamera != null)
                forward = gameManager.MainCamera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                return false;

            float minAhead = SpawnRevealDistance() + 2f;
            if (minAhead >= maxDistance)
                return false;

            forward.Normalize();
            float baseAngle = Mathf.Atan2(forward.z, forward.x);
            float arc = FogAheadArcDegrees * Mathf.Deg2Rad;
            float angle = baseAngle + UnityEngine.Random.Range(-arc, arc);
            float dist = Mathf.Min(minAhead + UnityEngine.Random.value * FogAheadBandMeters, maxDistance);
            point = new Vector3(center.x + Mathf.Cos(angle) * dist, center.y, center.z + Mathf.Sin(angle) * dist);
            return true;
        }

        internal static bool IsOutsideImmediateView(Vector3 worldPos, Vector3 playerPos, float visibleDistance, float viewportMargin)
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.MainCamera == null)
                return true;

            if (IsBehindPlayerHeading(worldPos, playerPos))
                return false;

            Vector3 viewport = gameManager.MainCamera.WorldToViewportPoint(worldPos);
            if (viewport.z <= 0f)
                return true;

            if (viewport.x >= -viewportMargin && viewport.x <= 1f + viewportMargin &&
                viewport.y >= -viewportMargin && viewport.y <= 1f + viewportMargin)
            {
                Vector3 frontDelta = worldPos - playerPos;
                frontDelta.y = 0f;
                float reveal = SpawnRevealDistance();
                return frontDelta.sqrMagnitude > reveal * reveal;
            }

            Vector3 flatDelta = worldPos - playerPos;
            flatDelta.y = 0f;
            if (flatDelta.sqrMagnitude > visibleDistance * visibleDistance)
                return true;

            return viewport.x < -viewportMargin || viewport.x > 1f + viewportMargin ||
                   viewport.y < -viewportMargin || viewport.y > 1f + viewportMargin;
        }

        public static bool TryGetOceanSurfaceWorldY(out float oceanY)
        {
            return ProjectNWaterWorld.TryGetOceanSurfaceWorldY(out oceanY);
        }

        internal static bool TryGetCachedOceanSurfaceWorldY(out float oceanY)
        {
            return ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanY);
        }

        internal static void ClearCachedOceanSurfaceWorldY()
        {
            ProjectNWaterWorld.ClearCachedOceanSurfaceWorldY();
        }

        internal static bool TryGetWaterColumn(float worldX, float worldZ, out DeepWaterColumn column)
        {
            column = new DeepWaterColumn();
            ProjectNWaterColumn coreColumn;
            if (!ProjectNWaterWorld.TryGetWaterColumn(worldX, worldZ, out coreColumn))
                return false;

            column.DaggerfallTerrain = coreColumn.DaggerfallTerrain;
            column.Terrain = coreColumn.Terrain;
            column.TerrainData = coreColumn.TerrainData;
            column.Parent = coreColumn.Parent;
            column.OceanWorldY = coreColumn.SurfaceWorldY;
            column.SeafloorWorldY = coreColumn.SeafloorWorldY;
            if (column.Parent != null)
            {
                column.OceanLocalY = coreColumn.SurfaceWorldY - column.Parent.position.y;
                column.SeafloorLocalY = coreColumn.SeafloorWorldY - column.Parent.position.y;
            }

            if (column.DaggerfallTerrain != null && column.DaggerfallTerrain.MapData.heightmapSamples != null &&
                column.Terrain != null && column.Terrain.terrainData != null)
            {
                float tileWorldSize = TileWorldSize;
                Vector3 origin = column.Terrain.transform.position;
                float fracX = Mathf.Clamp01((worldX - origin.x) / tileWorldSize);
                float fracZ = Mathf.Clamp01((worldZ - origin.z) / tileWorldSize);
                float[,] heights = column.DaggerfallTerrain.MapData.heightmapSamples;
                int cols = heights.GetLength(1);
                int rows = heights.GetLength(0);
                column.SampleX = Mathf.Clamp((int)(fracX * (cols - 1)), 0, cols - 1);
                column.SampleY = Mathf.Clamp((int)(fracZ * (rows - 1)), 0, rows - 1);
            }
            return true;
        }

        internal static bool TryGetRenderedSeafloorLocalY(
            DeepWaterColumn column,
            float worldX,
            float worldZ,
            out float seafloorLocalY)
        {
            seafloorLocalY = column.SeafloorLocalY;
            if (column.Parent == null)
                return false;

            float worldY;
            if (ProjectNWaterWorld.TrySampleSolidWorldY(worldX, worldZ, out worldY))
            {
                seafloorLocalY = worldY - column.Parent.position.y;
                return true;
            }
            return true;
        }

        internal static bool TryGetRenderedSeafloorWorldY(
            DeepWaterColumn column,
            float worldX,
            float worldZ,
            out float seafloorWorldY)
        {
            seafloorWorldY = column.SeafloorWorldY;
            float worldY;
            if (ProjectNWaterWorld.TrySampleSolidWorldY(worldX, worldZ, out worldY))
            {
                seafloorWorldY = worldY;
                return true;
            }
            return column.Parent != null;
        }

        internal static bool AlignObjectBottomToWorldY(GameObject gameObject, float bottomWorldY)
        {
            if (gameObject == null)
                return false;

            Bounds bounds;
            if (!TryGetObjectWorldBounds(gameObject, out bounds))
                return false;

            float deltaY = bottomWorldY - bounds.min.y;
            if (Mathf.Abs(deltaY) <= 0.001f)
                return true;

            gameObject.transform.position += Vector3.up * deltaY;
            return true;
        }

        private static bool TryGetObjectWorldBounds(GameObject gameObject, out Bounds bounds)
        {
            bounds = new Bounds(gameObject != null ? gameObject.transform.position : Vector3.zero, Vector3.zero);
            if (gameObject == null)
                return false;

            bool hasBounds = false;
            Renderer[] renderers = gameObject.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null)
                    continue;
                if (!hasBounds)
                {
                    bounds = renderers[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }
            if (hasBounds)
                return true;

            Collider[] colliders = gameObject.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] == null)
                    continue;
                if (!hasBounds)
                {
                    bounds = colliders[i].bounds;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(colliders[i].bounds);
                }
            }
            return hasBounds;
        }

        internal static bool HasNearbyWaterColumn(Vector3 center, float minDistance, float maxDistance, int directions, float minimumDepth, out float depth)
        {
            if (TryGetWaterColumnDepth(center.x, center.z, minimumDepth, out depth))
                return true;

            float midDistance = (minDistance + maxDistance) * 0.5f;
            return ProbeWaterColumnRing(center, minDistance, directions, minimumDepth, out depth) ||
                   ProbeWaterColumnRing(center, midDistance, directions, minimumDepth, out depth) ||
                   ProbeWaterColumnRing(center, maxDistance, directions, minimumDepth, out depth);
        }

        private static bool ProbeWaterColumnRing(Vector3 center, float radius, int directions, float minimumDepth, out float depth)
        {
            int probes = Mathf.Max(1, directions);
            for (int i = 0; i < probes; i++)
            {
                float angle = (Mathf.PI * 2f * i) / probes;
                float worldX = center.x + Mathf.Cos(angle) * radius;
                float worldZ = center.z + Mathf.Sin(angle) * radius;
                if (TryGetWaterColumnDepth(worldX, worldZ, minimumDepth, out depth))
                    return true;
            }
            depth = 0f;
            return false;
        }

        private static bool TryGetWaterColumnDepth(float worldX, float worldZ, float minimumDepth, out float depth)
        {
            depth = 0f;
            DeepWaterColumn column;
            if (!TryGetWaterColumn(worldX, worldZ, out column))
                return false;
            depth = column.Depth;
            return depth >= minimumDepth;
        }

        internal static long TileKey(int x, int y)
        {
            return ProjectNWaterWorld.TileKey(x, y);
        }

        internal static long WorldCellKey(float worldX, float worldZ, float cellSize)
        {
            int cellX = Mathf.FloorToInt(worldX / cellSize);
            int cellZ = Mathf.FloorToInt(worldZ / cellSize);
            return ((long)cellX << 32) | (uint)cellZ;
        }
    }

    internal static class DeepWaterRendering
    {
        internal static void DisableShadows(GameObject go)
        {
            if (go == null)
                return;
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
                DisableShadows(renderers[i]);
        }

        internal static void DisableShadows(Renderer renderer)
        {
            if (renderer == null)
                return;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal static void FaceMainCamera(Transform transform)
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.MainCamera == null || transform == null)
                return;

            Vector3 viewDirection = -gameManager.MainCamera.transform.forward;
            if (viewDirection.sqrMagnitude < 0.0001f)
                return;

            transform.LookAt(transform.position + viewDirection, Vector3.up);
        }
    }

    internal static class DeepWaterTerrainLookup
    {
        internal static void Clear()
        {
            ProjectNWaterWorld.ClearCaches();
        }

        internal static void GetLoadedTerrains(List<DaggerfallTerrain> dfTerrains, List<Terrain> terrains)
        {
            if (dfTerrains == null)
                return;
            dfTerrains.Clear();
            if (terrains != null)
                terrains.Clear();

            Transform streamingTarget = null;
            GameManager gameManager = GameManager.Instance;
            if (gameManager != null && gameManager.StreamingWorld != null)
                streamingTarget = gameManager.StreamingWorld.StreamingTarget;

            if (streamingTarget != null)
            {
                for (int i = 0; i < streamingTarget.childCount; i++)
                {
                    Transform child = streamingTarget.GetChild(i);
                    if (child == null || !child.gameObject.activeInHierarchy)
                        continue;
                    DaggerfallTerrain df = child.GetComponent<DaggerfallTerrain>();
                    if (df == null)
                        continue;
                    dfTerrains.Add(df);
                    if (terrains != null)
                        terrains.Add(child.GetComponent<Terrain>());
                }
                if (dfTerrains.Count > 0)
                    return;
            }

            try
            {
                DaggerfallTerrain[] all = UnityEngine.Object.FindObjectsOfType<DaggerfallTerrain>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] == null)
                        continue;
                    dfTerrains.Add(all[i]);
                    if (terrains != null)
                        terrains.Add(all[i].GetComponent<Terrain>());
                }
            }
            catch { }
        }
    }

    internal static class DeepWaterPromoteTiming
    {
        internal static int CurrentFrame { get { return -1; } }
        internal static float CurrentTotalMs { get { return 0f; } }
        internal static long Begin() { return 0L; }
        internal static void End(long beginTimestamp, string stage, int mapX, int mapY) { }
    }

    internal static class DeepWaterDiagnosticsRunner
    {
        internal static bool Active { get { return false; } }
    }

    internal static class WaterSurfaceResources
    {
        internal static float GetTopSurfaceOpaqueFadeEnd()
        {
            return ProjectNWaterConfig.UnderwaterVisionDistance * 0.55f;
        }
    }

    internal static class UnderwaterDistanceFog
    {
        internal static bool TryGetUnderwaterPresentation(GameManager gameManager, Camera camera, out float oceanSurfaceY)
        {
            return ProjectNUnderwaterFogDriver.TryGetUnderwaterPresentation(gameManager, camera, out oceanSurfaceY);
        }
    }

    /// <summary>
    /// Lifecycle hub for ocean content. Mirrors the old DeepWaterRuntime reset
    /// and heavy-work grace gates around save load and teleport transitions.
    /// </summary>
    internal static class DeepWaterRuntime
    {
        internal static event Action OnTransientReset;

        private const float PostLoadHeavyWorkGraceSeconds = 1.5f;
        private static float heavyWorkResumeTime;
        private static bool postTransitionRefreshPending;
        private static bool installed;

        // True while a real game world exists (including while UI/pause has
        // temporarily stopped gameplay). Used to tell a load/transition apart
        // from merely opening the inventory or menu.
        internal static bool IsContentWorldReady
        {
            get
            {
                GameManager gameManager = GameManager.Instance;
                return gameManager != null &&
                       gameManager.PlayerObject != null &&
                       (SaveLoadManager.Instance == null || !SaveLoadManager.Instance.LoadInProgress);
            }
        }

        internal static bool IsHeavyWorkGraceActive
        {
            get { return Time.realtimeSinceStartup < heavyWorkResumeTime; }
        }

        internal static bool CanRunLightRuntimeWork
        {
            get
            {
                GameManager gameManager = GameManager.Instance;
                return gameManager != null &&
                       gameManager.IsPlayingGame() &&
                       (SaveLoadManager.Instance == null || !SaveLoadManager.Instance.LoadInProgress);
            }
        }

        internal static bool CanRunHeavyRuntimeWork
        {
            get { return CanRunLightRuntimeWork && !IsHeavyWorkGraceActive; }
        }

        internal static bool IsLoadGraceActive
        {
            get { return !IsContentWorldReady || IsHeavyWorkGraceActive; }
        }

        internal static bool IsPostTransitionRefreshPending
        {
            get { return postTransitionRefreshPending; }
        }

        internal static float HeavyWorkResumeInSeconds
        {
            get
            {
                if (float.IsPositiveInfinity(heavyWorkResumeTime))
                    return -1f;
                return Mathf.Max(0f, heavyWorkResumeTime - Time.realtimeSinceStartup);
            }
        }

        internal static void Install()
        {
            if (installed)
                return;
            SaveLoadManager.OnStartLoad += OnStartLoad;
            SaveLoadManager.OnLoad += OnLoad;
            StreamingWorld.OnTeleportToCoordinates += OnTeleportToCoordinates;
            installed = true;
        }

        private static void OnStartLoad(SaveData_v1 saveData)
        {
            // Keep a finite grace timeout: LoadInProgress already blocks light
            // work during the load, and an aborted load must not leave content
            // permanently disabled.
            ResetTransitionState(Time.realtimeSinceStartup + PostLoadHeavyWorkGraceSeconds, false);
        }

        private static void OnLoad(SaveData_v1 saveData)
        {
            heavyWorkResumeTime = Time.realtimeSinceStartup + PostLoadHeavyWorkGraceSeconds;
            postTransitionRefreshPending = true;
        }

        private static void OnTeleportToCoordinates(DFPosition worldPos)
        {
            ResetTransitionState(Time.realtimeSinceStartup + PostLoadHeavyWorkGraceSeconds, true);
        }

        private static void ResetTransitionState(float heavyWorkResumeAt, bool refreshPending)
        {
            heavyWorkResumeTime = heavyWorkResumeAt;
            postTransitionRefreshPending = refreshPending;
            ProjectNWaterWorld.ClearCachedOceanSurfaceWorldY();
            Action handler = OnTransientReset;
            if (handler != null)
                handler();
        }

        internal static void Pump()
        {
            if (!postTransitionRefreshPending || !CanRunHeavyRuntimeWork)
                return;
            postTransitionRefreshPending = false;
            UnderwaterDecorations.RefreshPlayerArea();
        }
    }

    internal class ProjectNWaterContentDriver : MonoBehaviour
    {
        void Update()
        {
            DeepWaterRuntime.Pump();
            SuppressVanillaWaterEncounters();
            UnderwaterDecorations.ProcessWorkQueue();
            UnderwaterEncounterPulse.Pump();
            PassiveFishBehaviour.PumpAll();
            UnderwaterLootSpawner.Pump();
        }

        void LateUpdate()
        {
            ApplyArgonianInfiniteBreath();
            UnderwaterPassiveFishSpawner.UpdateFishLootIcon();
        }

        private static void SuppressVanillaWaterEncounters()
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null ||
                !gameManager.IsPlayingGame() ||
                gameManager.PlayerEnterExit == null ||
                gameManager.PlayerEnterExit.IsPlayerInside ||
                gameManager.PlayerEntity == null)
                return;

            if (DeepWaterWorld.IsPlayerInOrAboveDeepWater(0.25f))
                gameManager.PlayerEntity.PreventEnemySpawns = true;
        }

        private static void ApplyArgonianInfiniteBreath()
        {
            if (!DeepWaters.Instance.ArgonianInfiniteBreath)
                return;

            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame())
                return;

            DaggerfallWorkshop.Game.Entity.PlayerEntity entity = gameManager.PlayerEntity;
            if (entity != null && entity.Race == DaggerfallWorkshop.Game.Entity.Races.Argonian)
                entity.IsWaterBreathing = true;
        }
    }

    public static class ProjectNWaterContentBootstrap
    {
        private static bool installed;

        public static void Install(GameObject host)
        {
            if (installed)
                return;
            installed = true;

            RegisterFishItems();
            DeepWaterRuntime.Install();
            UnderwaterEnemySpawner.Install();
            UnderwaterPassiveFishSpawner.Install();
            UnderwaterEncounterPulse.Install();
            UnderwaterDecorations.Install();
            UnderwaterLootSpawner.Install();

            if (host != null)
            {
                if (host.GetComponent<UnderwaterPresentationEffects>() == null)
                    host.AddComponent<UnderwaterPresentationEffects>();
                if (host.GetComponent<PlayerShipWaterlineFix>() == null)
                    host.AddComponent<PlayerShipWaterlineFix>();
                if (host.GetComponent<ProjectNWaterContentDriver>() == null)
                    host.AddComponent<ProjectNWaterContentDriver>();
            }
        }

        private static void RegisterFishItems()
        {
            DaggerfallUnity dfu = DaggerfallUnity.Instance;
            if (dfu == null || dfu.ItemHelper == null)
                return;

            int[] indices = PassiveFishSpeciesCatalog.CustomItemTemplateIndices;
            for (int i = 0; i < indices.Length; i++)
            {
                try
                {
                    dfu.ItemHelper.RegisterCustomItem(indices[i], PassiveFishSpeciesCatalog.FishItemGroup);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[ProjectN Water] Fish item registration failed for " +
                        indices[i] + ": " + ex.Message);
                }
            }
        }
    }
}
