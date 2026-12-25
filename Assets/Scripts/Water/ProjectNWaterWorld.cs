// ProjectN Water2 core world queries. Terrain owns the solid surface.

using System.Collections.Generic;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DaggerfallWorkshop
{
    public struct ProjectNWaterColumn
    {
        public DaggerfallTerrain DaggerfallTerrain;
        public Terrain Terrain;
        public TerrainData TerrainData;
        public Transform Parent;
        public float SurfaceWorldY;
        public float SeafloorWorldY;

        public float Depth { get { return SurfaceWorldY - SeafloorWorldY; } }
    }

    /// <summary>
    /// Queries the terrain-owned water world. There is no floor mesh: the
    /// seafloor is the promoted TerrainData height sample, and the surface is
    /// the single sampler ocean datum shifted back by the vertical rebase.
    /// </summary>
    public static class ProjectNWaterWorld
    {
        public static float TileWorldSize
        {
            get { return MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale; }
        }

        static bool hasCachedOceanY;
        static float cachedOceanY;
        static bool hasLastGoodOceanY;
        static float lastGoodOceanY;

        static readonly Dictionary<long, CachedTerrainLookup> cache = new Dictionary<long, CachedTerrainLookup>();
        const int MaxCachedLookups = 32;

        struct CachedTerrainLookup
        {
            internal DaggerfallTerrain DfTerrain;
            internal Terrain Terrain;
        }

        struct TerrainSnapshotEntry
        {
            internal DaggerfallTerrain DfTerrain;
            internal Terrain Terrain;
            internal float OriginX;
            internal float OriginZ;
        }

        static readonly List<TerrainSnapshotEntry> frameSnapshot = new List<TerrainSnapshotEntry>(80);
        static int frameSnapshotFrame = -1;
        static int lastHitIndex = -1;

        public static void ClearCaches()
        {
            cache.Clear();
            frameSnapshot.Clear();
            frameSnapshotFrame = -1;
            lastHitIndex = -1;
            hasCachedOceanY = false;
            hasLastGoodOceanY = false;
        }

        public static void ClearCachedOceanSurfaceWorldY()
        {
            hasCachedOceanY = false;
        }

        public static long TileKey(int mapPixelX, int mapPixelY)
        {
            return ((long)mapPixelX << 32) | (uint)mapPixelY;
        }

        // ---- ocean surface datum ----

        public static bool TryGetOceanSurfaceWorldY(out float oceanY)
        {
            oceanY = 0f;
            GameManager gm = GameManager.Instance;
            DaggerfallUnity dfu = DaggerfallUnity.Instance;
            if (gm == null || !gm.IsPlayingGame() || gm.StreamingWorld == null || dfu == null ||
                dfu.TerrainSampler == null)
                return false;

            ITerrainSampler sampler = dfu.TerrainSampler;
            float oceanSample = sampler.OceanElevation;
            if (sampler is ProjectNTerrainSampler)
                oceanSample -= ProjectNTerrainSampler.VerticalRebase;
            oceanY = oceanSample * gm.StreamingWorld.TerrainScale + gm.StreamingWorld.WorldCompensation.y;
            cachedOceanY = oceanY;
            hasCachedOceanY = true;
            lastGoodOceanY = oceanY;
            hasLastGoodOceanY = true;
            return true;
        }

        public static bool TryGetCachedOceanSurfaceWorldY(out float oceanY)
        {
            // Recompute every query: WorldCompensation.y changes on floating
            // origin, teleport, save load, and travel. The math is trivial; the
            // old cached-forever value went stale after the first Y shift.
            if (TryGetOceanSurfaceWorldY(out oceanY))
                return true;
            if (hasLastGoodOceanY)
            {
                oceanY = lastGoodOceanY;
                return true;
            }
            oceanY = 0f;
            return false;
        }

        // ---- terrain lookup ----

        public static bool TryGetTerrainByPixel(int mapPixelX, int mapPixelY,
            out DaggerfallTerrain dfTerrain, out Terrain terrain)
        {
            dfTerrain = null;
            terrain = null;
            StreamingWorld sw = GameManager.Instance != null ? GameManager.Instance.StreamingWorld : null;
            if (sw == null)
                return false;

            long key = TileKey(mapPixelX, mapPixelY);
            CachedTerrainLookup cached;
            if (cache.TryGetValue(key, out cached) &&
                cached.DfTerrain != null && cached.Terrain != null &&
                cached.DfTerrain.MapPixelX == mapPixelX && cached.DfTerrain.MapPixelY == mapPixelY)
            {
                dfTerrain = cached.DfTerrain;
                terrain = cached.Terrain;
                return true;
            }

            GameObject go = sw.GetTerrainFromPixel(mapPixelX, mapPixelY);
            if (go == null)
                return false;
            dfTerrain = go.GetComponent<DaggerfallTerrain>();
            terrain = go.GetComponent<Terrain>();
            if (dfTerrain == null || terrain == null)
                return false;

            if (cache.Count >= MaxCachedLookups)
                cache.Clear();
            cache[key] = new CachedTerrainLookup { DfTerrain = dfTerrain, Terrain = terrain };
            return true;
        }

        static bool SnapshotContains(TerrainSnapshotEntry e, float worldX, float worldZ, float tileWorldSize)
        {
            const float eps = 0.25f;
            return worldX >= e.OriginX - eps && worldX <= e.OriginX + tileWorldSize + eps &&
                   worldZ >= e.OriginZ - eps && worldZ <= e.OriginZ + tileWorldSize + eps;
        }

        static List<TerrainSnapshotEntry> GetFrameSnapshot()
        {
            int frame = Time.frameCount;
            if (frameSnapshotFrame == frame)
                return frameSnapshot;

            frameSnapshot.Clear();
            lastHitIndex = -1;
            frameSnapshotFrame = frame;

            Transform streamingTarget = null;
            try
            {
                GameManager gm = GameManager.Instance;
                StreamingWorld sw = gm != null ? gm.StreamingWorld : null;
                streamingTarget = sw != null ? sw.StreamingTarget : null;
            }
            catch { streamingTarget = null; }

            if (streamingTarget != null)
            {
                for (int i = 0; i < streamingTarget.childCount; i++)
                {
                    Transform child = streamingTarget.GetChild(i);
                    if (child == null || !child.gameObject.activeInHierarchy)
                        continue;
                    TryAddSnapshotEntry(child.GetComponent<DaggerfallTerrain>());
                }
                if (frameSnapshot.Count > 0)
                    return frameSnapshot;
            }

            try
            {
                DaggerfallTerrain[] terrains = Object.FindObjectsOfType<DaggerfallTerrain>();
                for (int i = 0; i < terrains.Length; i++)
                    TryAddSnapshotEntry(terrains[i]);
            }
            catch { }
            return frameSnapshot;
        }

        static void TryAddSnapshotEntry(DaggerfallTerrain candidate)
        {
            if (candidate == null)
                return;
            try
            {
                Terrain t = candidate.GetComponent<Terrain>();
                if (t == null || t.terrainData == null)
                    return;
                Vector3 origin = candidate.transform.position;
                frameSnapshot.Add(new TerrainSnapshotEntry
                {
                    DfTerrain = candidate,
                    Terrain = t,
                    OriginX = origin.x,
                    OriginZ = origin.z,
                });
            }
            catch { }
        }

        public static bool TryGetTerrainAt(float worldX, float worldZ,
            out DaggerfallTerrain dfTerrain, out Terrain terrain)
        {
            dfTerrain = null;
            terrain = null;
            if (float.IsNaN(worldX) || float.IsNaN(worldZ) || float.IsInfinity(worldX) || float.IsInfinity(worldZ))
                return false;
            float tileWorldSize = TileWorldSize;
            if (tileWorldSize <= 0f)
                return false;

            List<TerrainSnapshotEntry> snapshot = GetFrameSnapshot();
            if (lastHitIndex >= 0 && lastHitIndex < snapshot.Count &&
                SnapshotContains(snapshot[lastHitIndex], worldX, worldZ, tileWorldSize))
            {
                dfTerrain = snapshot[lastHitIndex].DfTerrain;
                terrain = snapshot[lastHitIndex].Terrain;
                return true;
            }

            for (int i = 0; i < snapshot.Count; i++)
            {
                if (!SnapshotContains(snapshot[i], worldX, worldZ, tileWorldSize))
                    continue;
                lastHitIndex = i;
                dfTerrain = snapshot[i].DfTerrain;
                terrain = snapshot[i].Terrain;
                return true;
            }

            // Fallback during streaming: derive the pixel from the player's
            // current pixel and ask the streaming world directly.
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.PlayerGPS == null || gm.StreamingWorld == null || gm.PlayerObject == null)
                    return false;
                DFPosition playerPixel = gm.PlayerGPS.CurrentMapPixel;
                GameObject playerTile = gm.StreamingWorld.GetTerrainFromPixel(playerPixel.X, playerPixel.Y);
                if (playerTile == null)
                    return false;
                int dx = Mathf.FloorToInt((worldX - playerTile.transform.position.x) / tileWorldSize);
                int dz = Mathf.FloorToInt((worldZ - playerTile.transform.position.z) / tileWorldSize);
                int tx = playerPixel.X + dx;
                int ty = playerPixel.Y - dz;
                if (tx < 0 || ty < 0 || tx >= MapsFile.MaxMapPixelX || ty >= MapsFile.MaxMapPixelY)
                    return false;
                return TryGetTerrainByPixel(tx, ty, out dfTerrain, out terrain);
            }
            catch
            {
                return false;
            }
        }

        // ---- solid surface sampling ----

        public static bool TrySampleSolidWorldY(DaggerfallTerrain dfTerrain, Terrain terrain,
            float fracX, float fracZ, out float worldY)
        {
            worldY = 0f;
            if (dfTerrain == null || terrain == null || terrain.terrainData == null || dfTerrain.MapData.heightmapSamples == null)
                return false;

            float[,] heights = dfTerrain.MapData.heightmapSamples;
            int rows = heights.GetLength(0);
            int cols = heights.GetLength(1);
            if (rows <= 0 || cols <= 0)
                return false;

            float sx = Mathf.Clamp01(fracX) * (cols - 1);
            float sz = Mathf.Clamp01(fracZ) * (rows - 1);
            int x0 = Mathf.Clamp(Mathf.FloorToInt(sx), 0, cols - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(sz), 0, rows - 1);
            int x1 = Mathf.Min(x0 + 1, cols - 1);
            int z1 = Mathf.Min(z0 + 1, rows - 1);
            float tx = sx - x0;
            float tz = sz - z0;

            float h0 = Mathf.Lerp(heights[z0, x0], heights[z0, x1], tx);
            float h1 = Mathf.Lerp(heights[z1, x0], heights[z1, x1], tx);
            float normalized = Mathf.Lerp(h0, h1, tz);
            worldY = terrain.transform.position.y + normalized * terrain.terrainData.size.y;
            return true;
        }

        public static bool TrySampleSolidWorldY(float worldX, float worldZ, out float solidWorldY)
        {
            solidWorldY = 0f;
            DaggerfallTerrain df;
            Terrain terrain;
            if (!TryGetTerrainAt(worldX, worldZ, out df, out terrain))
                return false;
            float tileWorldSize = TileWorldSize;
            Vector3 origin = terrain.transform.position;
            float fracX = (worldX - origin.x) / tileWorldSize;
            float fracZ = (worldZ - origin.z) / tileWorldSize;
            if (fracX < -0.001f || fracX > 1.001f || fracZ < -0.001f || fracZ > 1.001f)
                return false;
            return TrySampleSolidWorldY(df, terrain, fracX, fracZ, out solidWorldY);
        }

        // ---- water column ----

        public static bool TryGetWaterSurfaceWorldY(float worldX, float worldZ,
            out float surfaceWorldY, out bool isInland)
        {
            surfaceWorldY = 0f;
            isInland = false;
            DaggerfallTerrain df;
            Terrain terrain;
            if (!TryGetTerrainAt(worldX, worldZ, out df, out terrain))
                return false;

            float tileWorldSize = TileWorldSize;
            Vector3 origin = terrain.transform.position;
            float fracX = (worldX - origin.x) / tileWorldSize;
            float fracZ = (worldZ - origin.z) / tileWorldSize;
            if (fracX < -0.001f || fracX > 1.001f || fracZ < -0.001f || fracZ > 1.001f)
                return false;

            return TryGetCachedOceanSurfaceWorldY(out surfaceWorldY);
        }

        public static bool TryGetWaterSurfaceWorldY(float worldX, float worldZ, out float surfaceWorldY)
        {
            bool inland;
            return TryGetWaterSurfaceWorldY(worldX, worldZ, out surfaceWorldY, out inland);
        }

        public static bool TryGetColumn(float worldX, float worldZ, out ProjectNWaterColumn column)
        {
            column = new ProjectNWaterColumn();
            DaggerfallTerrain df;
            Terrain terrain;
            if (!TryGetTerrainAt(worldX, worldZ, out df, out terrain))
                return false;

            float tileWorldSize = TileWorldSize;
            Vector3 origin = terrain.transform.position;
            float fracX = (worldX - origin.x) / tileWorldSize;
            float fracZ = (worldZ - origin.z) / tileWorldSize;
            if (fracX < -0.001f || fracX > 1.001f || fracZ < -0.001f || fracZ > 1.001f)
                return false;

            float seafloor;
            if (!TrySampleSolidWorldY(df, terrain, fracX, fracZ, out seafloor))
                return false;

            float surface;
            if (!TryGetCachedOceanSurfaceWorldY(out surface))
                return false;

            column.DaggerfallTerrain = df;
            column.Terrain = terrain;
            column.TerrainData = terrain.terrainData;
            column.Parent = df.transform;
            column.SurfaceWorldY = surface;
            column.SeafloorWorldY = seafloor;
            return true;
        }

        public static bool TryGetWaterColumn(float worldX, float worldZ, out ProjectNWaterColumn column)
        {
            if (!TryGetColumn(worldX, worldZ, out column))
                return false;
            return column.Depth > 0f;
        }

        public static bool IsWaterAt(float worldX, float worldZ, float minimumDepth)
        {
            ProjectNWaterColumn c;
            return TryGetWaterColumn(worldX, worldZ, out c) && c.Depth >= minimumDepth;
        }

        public static bool IsShoreAt(float worldX, float worldZ, float oceanY, float shoreMargin)
        {
            float solid;
            if (!TrySampleSolidWorldY(worldX, worldZ, out solid))
                return false;
            return solid >= oceanY - shoreMargin;
        }
    }
}
