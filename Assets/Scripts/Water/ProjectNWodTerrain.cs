// Project:         ProjectN
// License:         MIT (ProjectN); adapted with permission from World of Daggerfall - Terrain.
// WOD terrain source: https://github.com/drcarademono/wod-terrain (commit 9aeb1bc), authors
// monobelisk, Freak2121, carademono, and Ninelan. WOD is a modification of Monobelisk's
// Interesting Terrains. Location/port/road shaping, WOD tilemap/texture/nature, and Basic
// Roads code are not included.
// CPU noise port derived from ProjectN-water's WodCpuWaterClassifierV0.cs (MIT).

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Game;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Local-run WOD terrain base-height provider. It replaces only the
    /// ProjectN land-height expression: WOD's wilderness noise stack is driven
    /// by ProjectN raw base height (w.land) and a ProjectN-derived biome mask.
    /// ProjectN still owns locations, ocean bathymetry, texturing, and saves.
    /// </summary>
    public static class ProjectNWodTerrain
    {
        public const string DataRelativePath = "ProjectN/WodTerrain/v1/biome_mask.png";
        public const int ExpectedMaskWidth = 4096;
        public const int ExpectedMaskHeight = 2048;

        // WOD internal constants. 2308.5 normalizes the base-height expression;
        // 5000 is the generator's output unit. Keep them distinct.
        const float TerrainX = 999f;
        const float TerrainY = 499f;
        const float CoastlineVar = 40f;
        const float BaseHeightMin = 100f;
        const float BaseHeightMax = 800f;
        const float BaseHeightHill = 1000f;
        const float BaseHeightMountain = 1200f;
        const float NewHeight = 5000f;
        const float BaseHeightNormalizer = 2308.5f;
        const float ScaledOceanElevation = 27.2f;
        const float WodOceanNorm = 100.01f / NewHeight;
        const float HeightmapCells = 128f; // hDim - 1: one shared edge cell per map pixel

        static NativeArray<byte> biomeMask;
        static int maskWidth;
        static int maskHeight;

        public static bool Enabled { get; private set; }
        public static string LastError { get; private set; }
        public static int MaskWidth { get { return maskWidth; } }
        public static int MaskHeight { get { return maskHeight; } }

        public static void Reset()
        {
            Enabled = false;
            LastError = string.Empty;
            // Do not Dispose here: Reset runs at application quit or when a new
            // play session re-initialises, while tile jobs from the previous
            // session may still hold the persistent mask NativeArray.
            biomeMask = default(NativeArray<byte>);
            maskWidth = 0;
            maskHeight = 0;
        }

        static bool quittingHooked;

        static void HookQuitting()
        {
            if (quittingHooked)
                return;
            quittingHooked = true;
            Application.quitting += Shutdown;
        }

        /// <summary>
        /// Optional hook set by StreamingWorld so shutdown can fence every
        /// active terrain job before the persistent mask is disposed.
        /// </summary>
        internal static Action PrepareForShutdown;

        public static void Shutdown()
        {
            Enabled = false;
            Action prepare = PrepareForShutdown;
            PrepareForShutdown = null;
            if (prepare != null)
                prepare();
            DisposeMask();
        }

        public static void DisposeMask()
        {
            if (biomeMask.IsCreated)
                biomeMask.Dispose();
            biomeMask = default(NativeArray<byte>);
            maskWidth = 0;
            maskHeight = 0;
        }

        public static void Initialize()
        {
            HookQuitting();
            Reset();
            string path = Path.Combine(Application.streamingAssetsPath, DataRelativePath);
            if (!File.Exists(path))
            {
                Fail("Missing biome mask: " + path);
                return;
            }

            Texture2D texture = null;
            try
            {
                byte[] bytes = File.ReadAllBytes(path);
                string maskHash;
                if (!ValidateManifest(path, bytes, out maskHash))
                {
                    Fail("Biome mask manifest is missing, unreadable, or does not match the PNG: " +
                         Path.ChangeExtension(path, ".json"));
                    return;
                }

                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                if (!ImageConversion.LoadImage(texture, bytes, false))
                {
                    Fail("Could not decode biome mask: " + path);
                    return;
                }
                if (texture.width != ExpectedMaskWidth || texture.height != ExpectedMaskHeight)
                {
                    Fail("Biome mask is " + texture.width + "x" + texture.height +
                         "; expected " + ExpectedMaskWidth + "x" + ExpectedMaskHeight + ".");
                    return;
                }

                maskWidth = texture.width;
                maskHeight = texture.height;
                Color32[] pixels = texture.GetPixels32();
                biomeMask = new NativeArray<byte>(maskWidth * maskHeight * 3, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                for (int i = 0; i < pixels.Length; i++)
                {
                    int dst = i * 3;
                    biomeMask[dst] = pixels[i].r;
                    biomeMask[dst + 1] = pixels[i].g;
                    biomeMask[dst + 2] = pixels[i].b;
                }
                Enabled = true;
                Debug.Log("[ProjectN WOD] Enabled: mask=" + maskWidth + "x" + maskHeight +
                          " path=" + path +
                          " sha256=" + maskHash.Substring(0, 12) +
                          " terrainScale=" + ResolveTerrainScale().ToString("F2") +
                          " outputSpanRaw=" + (NewHeight / Mathf.Max(0.01f, ResolveTerrainScale())).ToString("F2") +
                          " baseNormalizer=" + BaseHeightNormalizer.ToString("F1") +
                          " world=" + MapsFile.WorldWidth + "x" + MapsFile.WorldHeight + ".");
            }
            catch (Exception e)
            {
                if (biomeMask.IsCreated)
                    biomeMask.Dispose();
                biomeMask = default(NativeArray<byte>);
                maskWidth = 0;
                maskHeight = 0;
                Fail("Biome mask load failed: " + e.Message);
            }
            finally
            {
                if (texture != null)
                    UnityEngine.Object.Destroy(texture);
            }
        }

        static bool ValidateManifest(string maskPath, byte[] maskBytes, out string maskHash)
        {
            maskHash = string.Empty;
            string manifestPath = Path.ChangeExtension(maskPath, ".json");
            if (!File.Exists(manifestPath))
                return false;

            string json = File.ReadAllText(manifestPath);
            const string key = "\"mask_sha256\"";
            int keyIndex = json.IndexOf(key, StringComparison.Ordinal);
            if (keyIndex < 0)
                return false;
            int colonIndex = json.IndexOf(':', keyIndex + key.Length);
            if (colonIndex < 0)
                return false;
            int firstQuote = json.IndexOf('"', colonIndex + 1);
            if (firstQuote < 0)
                return false;
            int secondQuote = json.IndexOf('"', firstQuote + 1);
            if (secondQuote < 0)
                return false;

            string expected = json.Substring(firstQuote + 1, secondQuote - firstQuote - 1).ToLowerInvariant();
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(maskBytes);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    builder.Append(hash[i].ToString("x2"));
                maskHash = builder.ToString();
            }
            return string.Equals(expected, maskHash, StringComparison.Ordinal);
        }

        static void Fail(string reason)
        {
            Enabled = false;
            LastError = reason ?? "unknown error";
            Debug.LogWarning("[ProjectN WOD] Disabled for the whole world: " + LastError);
        }

        /// <summary>
        /// Runtime fallback: a tile failed to build with WOD, so disable the
        /// provider for the rest of this session and let ProjectN rebuild the
        /// whole world consistently instead of mixing providers per tile.
        /// </summary>
        public static void DisableForSession(string reason)
        {
            if (!Enabled)
                return;
            Enabled = false;
            LastError = reason ?? "tile build failure";
            Debug.LogError("[ProjectN WOD] Disabled for the whole world after tile failure: " + LastError);
        }

        /// <summary>
        /// Replaces a ProjectN raw base height with the WOD-generated raw base.
        /// Coordinates match ProjectN's base-height convention:
        /// u = (mapX - 1) + fx, v = mapY - fy, where mapY increases south.
        /// </summary>
        public static float EvaluateRaw(float projectNRawBase, int mapX, int mapY, float fx, float fy)
        {
            if (!Enabled)
                return projectNRawBase;

            float terrainScale = Mathf.Max(0.01f, ResolveTerrainScale());
            float wLand = Mathf.Clamp01((projectNRawBase - ScaledOceanElevation) / BaseHeightNormalizer);

            float u = (mapX - 1f) + fx;
            float v = mapY - fy;
            Vector2 pos = new Vector2(u * HeightmapCells, v * HeightmapCells);
            // v=0 is north. Unity's GetPixels32() row 0 is the PNG's south
            // edge, so sample with uv.y=0 at south (uv.y = 1 - v/WorldHeight).
            Vector2 worldUv = new Vector2(u / MapsFile.WorldWidth, 1f - v / MapsFile.WorldHeight);

            float wodNorm = EvaluateWodNorm(pos, worldUv, wLand, biomeMask, maskWidth, maskHeight);
            float outputSpanRaw = NewHeight / terrainScale;
            return ScaledOceanElevation + (wodNorm - WodOceanNorm) * outputSpanRaw;
        }

        /// <summary>
        /// Pure job-safe evaluation: ProjectN raw base + map-pixel coordinates
        /// (u = mapX - 1 + fx, v = mapY - fy) to ProjectN raw output height.
        /// </summary>
        internal static float EvaluateRawForJob(float projectNRawBase, float u, float v,
            float outputSpanRaw, NativeArray<byte> mask, int width, int height,
            float worldWidth, float worldHeight)
        {
            float wLand = Mathf.Clamp01((projectNRawBase - ScaledOceanElevation) / BaseHeightNormalizer);
            Vector2 pos = new Vector2(u * HeightmapCells, v * HeightmapCells);
            Vector2 worldUv = new Vector2(u / worldWidth, 1f - v / worldHeight);
            float wodNorm = EvaluateWodNorm(pos, worldUv, wLand, mask, width, height);
            return ScaledOceanElevation + (wodNorm - WodOceanNorm) * outputSpanRaw;
        }

        static float EvaluateWodNorm(Vector2 pos, Vector2 worldUv, float wLand,
            NativeArray<byte> mask, int width, int height)
        {
            float extraHeight;
            float bumps;
            float baseHeight = GetBaseHeight(pos, worldUv, wLand, mask, width, height, out extraHeight, out bumps);

            // Wilderness path: no WOD location/port/road weights, so the
            // generated contribution is 1.3x and no location bump is added.
            return Mathf.Max(BaseHeightMin / NewHeight, baseHeight + extraHeight * 1.3f);
        }

        static float GetBaseHeight(Vector2 pos, Vector2 worldUv, float wLand,
            NativeArray<byte> mask, int width, int height, out float extraHeight, out float bumps)
        {
            BiomeWeights w = GetBiomeWeights(worldUv, wLand, mask, width, height);
            Vector4 colorVar = ColorPerlin(MakePerlin(colorVarDef, pos));

            SwissParams landVarParams = MakeSwiss(swissCellDef, pos);
            float landVar = Mathf.Abs(SwissCellNoise(landVarParams)) *
                            SafeDivide(NewHeight, Mathf.Max(0.0001f, swissCellDef.maxHeight));

            float iqMntWeight = Saturate(1f - (w.mountain / 0.25f));
            float swissMntWeight = Saturate(w.mountain * (1f / 0.4f) - 0.6f);
            float jordanMntWeight = Saturate((1f - iqMntWeight) * (1f - swissMntWeight));

            w.mountain = Saturate(w.mountain / 0.25f);
            w.mountain = SmoothStep(0.4f, 0.6f, w.mountain);
            w.hills *= (1f - w.mountain) * (1f - w.desert);
            float hillNoiseFactor = Saturate(w.hills / 0.1f);

            float plateauWeight = Mathf.Max(colorVar.w, w.desert) * (1f - w.mountainBase);

            float baseHeightMax = Mathf.Lerp(BaseHeightMax, BaseHeightHill, w.hills);
            baseHeightMax = Mathf.Lerp(baseHeightMax, BaseHeightMountain, w.mountain);

            float baseHeight = Mathf.Lerp((BaseHeightMin - 1f) / NewHeight,
                baseHeightMax / NewHeight, w.land);

            float beachMin = Saturate(w.land - Mathf.Lerp(5f, 15f, landVar) / NewHeight);
            float landWeight = Saturate(beachMin /
                (Mathf.Lerp(CoastlineVar * 10f, CoastlineVar * 20f, landVar) / NewHeight));

            PerlinParams bumpParams = MakePerlin(perlinDuneDef, pos);
            PerlinParams bumpsParams = bumpParams;
            float bump = PositivePerlin(bumpParams) * landWeight * (1f - w.mountain);

            bumpsParams.octaves = 8;
            bumpsParams.frequency *= 64f;
            bumpsParams.maxHeight = 6.5f;
            bumps = SimplePerlin(bumpsParams) * landWeight;

            SwissParams rockyBaseParams = MakeSwiss(swissCellDef, pos);
            float rockyBase = SwissCellNoise(rockyBaseParams) * landWeight * w.mountain * 0.25f;

            SwissParams duneParams = MakeSwiss(swissDuneDef, pos);
            float dunes = SwissMountainsGen(duneParams);

            SwissParams swissParams = MakeSwiss(swissFoldedDef, pos);
            float sm = Saturate(SwissMountains(swissParams));
            float swissMnt = sm * landWeight;

            JordanParams jordanParams = MakeJordan(jordanFoldedDef, pos);
            float defaultWarp = jordanParams.warp;
            float defaultDampScale = jordanParams.dampScale;
            jordanParams.warp = Mathf.Lerp(defaultWarp, 200f, plateauWeight);
            jordanParams.dampScale = Mathf.Lerp(defaultDampScale, 1f, plateauWeight);
            jordanParams.warp = Mathf.Lerp(jordanParams.warp, -defaultWarp, hillNoiseFactor);
            jordanParams.persistence = Mathf.Lerp(jordanParams.persistence, 0.2f, hillNoiseFactor);
            jordanParams.damp = Mathf.Lerp(jordanParams.damp, 1f, hillNoiseFactor);
            jordanParams.dampScale = Mathf.Lerp(jordanParams.dampScale, 1f, hillNoiseFactor);
            jordanParams.maxHeight = Mathf.Lerp(jordanParams.maxHeight, 800f, hillNoiseFactor);

            float jordanMnt = JordanMountains(jordanParams) * landWeight;

            SwissParams iqParams = MakeSwiss(iqMountainDef, pos);
            float iqMnt = IQMountains(iqParams) * landWeight * w.mountain;
            iqMnt = Mathf.Lerp(iqMnt, jordanMnt, plateauWeight);

            float mnt = swissMnt * swissMntWeight +
                        jordanMnt * jordanMntWeight +
                        iqMnt * iqMntWeight;
            float hill = jordanMnt * w.hills + dunes * w.desert;

            baseHeight += bump + rockyBase;

            SwissParams faultParams = MakeSwiss(swissFaultsDef, pos);
            float subtraction = 1f - SwissTime(faultParams);
            subtraction *= Saturate((colorVar.y * colorVar.z) * 2f - 1f) * w.mountain;

            extraHeight = Saturate(mnt + hill) - landVar * (10f / NewHeight);
            extraHeight -= subtraction *
                           Mathf.Min(extraHeight + (baseHeight - 115f / NewHeight), 500f / NewHeight);

            return baseHeight;
        }

        static BiomeWeights GetBiomeWeights(Vector2 worldUv, float wLand,
            NativeArray<byte> mask, int width, int height)
        {
            Color tex = SampleBiomeMask(worldUv, mask, width, height);
            float mountain = SmoothStep(0f, 1f, tex.r);

            BiomeWeights weights = new BiomeWeights();
            weights.mountain = mountain;
            weights.mountainBase = mountain;
            weights.desert = tex.g;
            weights.hills = tex.b;
            weights.land = wLand;
            return weights;
        }

        static Color SampleBiomeMask(Vector2 uv, NativeArray<byte> mask, int width, int height)
        {
            if (!mask.IsCreated || width <= 0 || height <= 0)
                return Color.black;

            float x = Mathf.Clamp01(uv.x) * width - 0.5f;
            float y = Mathf.Clamp01(uv.y) * height - 0.5f;
            int x0Raw = Mathf.FloorToInt(x);
            int y0Raw = Mathf.FloorToInt(y);
            int x0 = ClampIndex(x0Raw, width);
            int y0 = ClampIndex(y0Raw, height);
            int x1 = ClampIndex(x0Raw + 1, width);
            int y1 = ClampIndex(y0Raw + 1, height);
            float tx = x - x0Raw;
            float ty = y - y0Raw;

            int i00 = (y0 * width + x0) * 3;
            int i10 = (y0 * width + x1) * 3;
            int i01 = (y1 * width + x0) * 3;
            int i11 = (y1 * width + x1) * 3;

            float r = Mathf.Lerp(Mathf.Lerp(mask[i00], mask[i10], tx), Mathf.Lerp(mask[i01], mask[i11], tx), ty) / 255f;
            float g = Mathf.Lerp(Mathf.Lerp(mask[i00 + 1], mask[i10 + 1], tx), Mathf.Lerp(mask[i01 + 1], mask[i11 + 1], tx), ty) / 255f;
            float b = Mathf.Lerp(Mathf.Lerp(mask[i00 + 2], mask[i10 + 2], tx), Mathf.Lerp(mask[i01 + 2], mask[i11 + 2], tx), ty) / 255f;
            return new Color(r, g, b, 1f);
        }

        internal static NativeArray<byte> BiomeMaskNative { get { return biomeMask; } }

        internal static float OutputSpanRaw(float terrainScale)
        {
            return NewHeight / Mathf.Max(0.01f, terrainScale);
        }

        static int ClampIndex(int value, int size)
        {
            if (value < 0)
                return 0;
            if (value >= size)
                return size - 1;
            return value;
        }

        static float ResolveTerrainScale()
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.StreamingWorld != null)
                return gm.StreamingWorld.TerrainScale;
            return TerrainHelper.defaultTerrainScale;
        }

        /// <summary>
        /// Parallel tile job: ProjectN raw base grid -> WOD raw base ->
        /// ProjectN normalized heightmap samples (written directly to
        /// heightmapData) plus the interior raw-coast mask.
        /// </summary>
        [BurstCompile]
        public struct WodTileJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float> rawBasePad;
            [ReadOnly] public NativeArray<byte> mask;
            [WriteOnly] public NativeArray<float> heightmapData;
            [NativeDisableParallelForRestriction]
            public NativeArray<byte> rawWaterMask;
            public int maskWidth;
            public int maskHeight;
            public int mapX;
            public int mapY;
            public int hDim;
            public int halo;
            public int padDim;
            public float outputSpanRaw;
            public float waterThresholdRaw;
            public float verticalRebase;
            public float maxTerrainHeight;
            public float worldWidth;
            public float worldHeight;

            public void Execute(int index)
            {
                int y = index % hDim;
                int x = index / hDim;
                float inv = 1f / (hDim - 1f);
                float rawBase = rawBasePad[(y + halo) * padDim + (x + halo)];
                float u = (mapX - 1f) + x * inv;
                float v = mapY - y * inv;
                float raw = EvaluateRawForJob(rawBase, u, v, outputSpanRaw, mask, maskWidth, maskHeight,
                    worldWidth, worldHeight);
                if (raw < waterThresholdRaw)
                    rawWaterMask[(y + halo) * padDim + (x + halo)] = 1;
                heightmapData[index] = Mathf.Clamp01((raw + verticalRebase) / maxTerrainHeight);
            }
        }

        /// <summary>Scans the interior raw-coast bits and sets the coastal flag.</summary>
        [BurstCompile]
        public struct WodCoastFlagJob : IJob
        {
            [ReadOnly] public NativeArray<byte> rawWaterMask;
            public NativeArray<int> waterFlag;
            public int hDim;
            public int halo;
            public int padDim;

            public void Execute()
            {
                byte anyWater = 0;
                for (int y = 0; y < hDim && anyWater == 0; y++)
                {
                    int rowBase = (y + halo) * padDim + halo;
                    for (int x = 0; x < hDim; x++)
                    {
                        if (rawWaterMask[rowBase + x] != 0)
                        {
                            anyWater = 1;
                            break;
                        }
                    }
                }
                waterFlag[0] = anyWater;
            }
        }

        /// <summary>Evaluates the padded coastline halo ring in parallel.</summary>
        [BurstCompile]
        public struct WodHaloJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float> rawBasePad;
            [ReadOnly] public NativeArray<byte> mask;
            [ReadOnly] public NativeArray<int> waterFlag;
            public NativeArray<byte> haloWater;
            public NativeArray<byte> rawWaterMask;
            public int maskWidth;
            public int maskHeight;
            public int mapX;
            public int mapY;
            public int hDim;
            public int halo;
            public int padDim;
            public float outputSpanRaw;
            public float waterThresholdRaw;
            public float worldWidth;
            public float worldHeight;

            public void Execute(int index)
            {
                if (waterFlag[0] == 0)
                    return;
                int py = index / padDim;
                int px = index - py * padDim;
                int sy = py - halo;
                int sx = px - halo;
                if (sy >= 0 && sy < hDim && sx >= 0 && sx < hDim)
                    return;
                float inv = 1f / (hDim - 1f);
                float fx = sx * inv;
                float fy = sy * inv;
                float u = (mapX - 1f) + fx;
                float v = mapY - fy;
                float raw = EvaluateRawForJob(rawBasePad[index], u, v,
                    outputSpanRaw, mask, maskWidth, maskHeight, worldWidth, worldHeight);
                byte isWater = (byte)(raw < waterThresholdRaw ? 1 : 0);
                haloWater[index] = isWater;
                if (isWater != 0)
                    rawWaterMask[index] = 1;
            }
        }

        /// <summary>Evaluates the 65x65 WOD node grid in parallel, writing initial land/water distances.</summary>
        [BurstCompile]
        public struct WodNodeEvalJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float> rawNodeBase;
            [ReadOnly] public NativeArray<byte> mask;
            [ReadOnly] public NativeArray<int> waterFlag;
            public NativeArray<float> nodeDistance;
            public int maskWidth;
            public int maskHeight;
            public int mapX;
            public int mapY;
            public float outputSpanRaw;
            public float waterThresholdRaw;
            public float maxNodeDistance;
            public float worldWidth;
            public float worldHeight;

            public void Execute(int index)
            {
                if (waterFlag[0] == 0)
                    return;
                int iy = index / WodNodeFinishJob.NodeDim;
                int ix = index - iy * WodNodeFinishJob.NodeDim;
                int dy = iy - WodNodeFinishJob.NodeRadius;
                int dx = ix - WodNodeFinishJob.NodeRadius;
                float fx = 0.5f + dx;
                float fy = 0.5f - dy;
                float u = (mapX - 1f) + fx;
                float v = mapY - fy;
                float raw = EvaluateRawForJob(rawNodeBase[index], u, v,
                    outputSpanRaw, mask, maskWidth, maskHeight, worldWidth, worldHeight);
                nodeDistance[index] = raw < waterThresholdRaw ? maxNodeDistance : 0f;
            }
        }

        /// <summary>Chamfer distance + depth conversion for the node grid.</summary>
        [BurstCompile]
        public struct WodNodeFinishJob : IJob
        {
            public const int NodeRadius = 32;
            public const int NodeDim = 65;

            [ReadOnly] public NativeArray<float> nodeClimateBaseDepth;
            [ReadOnly] public NativeArray<float> nodeCoarseDistance;
            [ReadOnly] public NativeArray<int> waterFlag;
            public NativeArray<float> nodeDistance;
            public NativeArray<float> nodeScaled;
            public int mapX;
            public int mapY;
            public float terrainScale;
            public float tileWorldSize;
            public float baseScaledOceanElevation;
            public float userMaxDepth;
            public float maxDepthMeters;

            public void Execute()
            {
                if (waterFlag[0] == 0)
                    return;

                float cell = tileWorldSize;
                float diag = cell * 1.41421356f;
                for (int y = 0; y < NodeDim; y++)
                {
                    for (int x = 0; x < NodeDim; x++)
                    {
                        int i = y * NodeDim + x;
                        if (nodeDistance[i] <= 0f) continue;
                        float d = nodeDistance[i];
                        if (x > 0) d = Mathf.Min(d, nodeDistance[i - 1] + cell);
                        if (y > 0)
                        {
                            d = Mathf.Min(d, nodeDistance[i - NodeDim] + cell);
                            if (x > 0) d = Mathf.Min(d, nodeDistance[i - NodeDim - 1] + diag);
                            if (x < NodeDim - 1) d = Mathf.Min(d, nodeDistance[i - NodeDim + 1] + diag);
                        }
                        nodeDistance[i] = d;
                    }
                }
                for (int y = NodeDim - 1; y >= 0; y--)
                {
                    for (int x = NodeDim - 1; x >= 0; x--)
                    {
                        int i = y * NodeDim + x;
                        if (nodeDistance[i] <= 0f) continue;
                        float d = nodeDistance[i];
                        if (x < NodeDim - 1) d = Mathf.Min(d, nodeDistance[i + 1] + cell);
                        if (y < NodeDim - 1)
                        {
                            d = Mathf.Min(d, nodeDistance[i + NodeDim] + cell);
                            if (x > 0) d = Mathf.Min(d, nodeDistance[i + NodeDim - 1] + diag);
                            if (x < NodeDim - 1) d = Mathf.Min(d, nodeDistance[i + NodeDim + 1] + diag);
                        }
                        nodeDistance[i] = d;
                    }
                }

                for (int iy = 0; iy < NodeDim; iy++)
                {
                    int dy = iy - NodeRadius;
                    float nodeSouthY = mapY + dy - 0.5f;
                    for (int ix = 0; ix < NodeDim; ix++)
                    {
                        int dx = ix - NodeRadius;
                        float nodeX = mapX + dx - 0.5f;
                        int i = iy * NodeDim + ix;
                        float shore = Mathf.Max(nodeDistance[i], nodeCoarseDistance[i]);
                        float depth = ProjectNBathymetry.SampleDepthMeters(
                            nodeX * tileWorldSize, nodeSouthY * tileWorldSize,
                            nodeClimateBaseDepth[i], shore, userMaxDepth);
                        depth = Mathf.Clamp(depth, ProjectNBathymetry.ShoreStartDepth,
                            maxDepthMeters);
                        nodeScaled[i] = baseScaledOceanElevation - depth / terrainScale;
                    }
                }
            }
        }

        // WOD parameter values from Assets/interesting_terrains.txt (mod 1.5.0).
        static readonly SwissDef swissFoldedDef = new SwissDef
        {
            octaves = 16, frequency = 0.0005f, amplitude = 0.9f, lacunarity = 2f, persistence = 0.5f,
            offset = new Vector2(0.45f, 0f), ridgeOffset = 1f, warp = 41.64f, maxHeight = 3131f,
        };
        static readonly JordanDef jordanFoldedDef = new JordanDef
        {
            octaves = 12, frequency = 0.001f, amplitude = 1f, lacunarity = 2f, persistence = 0.5f,
            persistence1 = 1f, offset = new Vector2(5000f, 5000f), warp0 = 100f, warp = -200f,
            damp0 = 1f, damp = 0.3f, dampScale = 1f, maxHeight = 1548f,
        };
        static readonly PerlinDef perlinDuneDef = new PerlinDef
        {
            octaves = 4, frequency = 0.0015f, amplitude = 0.59f, lacunarity = 1.39f, persistence = 0.61f,
            offset = new Vector2(1000f, 0f), maxHeight = 40f,
        };
        static readonly SwissDef iqMountainDef = new SwissDef
        {
            octaves = 16, frequency = 0.0008f, amplitude = 1f, lacunarity = 2f, persistence = 0.5f,
            offset = Vector2.zero, ridgeOffset = 0f, warp = 1.15f, maxHeight = 3224f,
        };
        static readonly SwissDef swissCellDef = new SwissDef
        {
            octaves = 15, frequency = 0.005f, amplitude = 1f, lacunarity = 2f, persistence = 0.5f,
            offset = Vector2.zero, ridgeOffset = 0.5f, warp = 8.1f, maxHeight = 252f,
        };
        static readonly SwissDef swissFaultsDef = new SwissDef
        {
            octaves = 12, frequency = 0.002f, amplitude = 3.24f, lacunarity = 2f, persistence = 0.5f,
            offset = new Vector2(1500f, 1000f), ridgeOffset = 1f, warp = 156.85f, maxHeight = 5000f,
        };
        static readonly SwissDef swissDuneDef = new SwissDef
        {
            octaves = 3, frequency = 0.01f, amplitude = 1.03f, lacunarity = 1.22f, persistence = 0.25f,
            offset = new Vector2(-500f, 400f), ridgeOffset = 0.7f, warp = 23.09f, maxHeight = 60f,
        };
        static readonly PerlinDef colorVarDef = new PerlinDef
        {
            octaves = 4, frequency = 0.02f, amplitude = 1f, lacunarity = 2f, persistence = 0.5f,
            offset = Vector2.zero, maxHeight = 0f,
        };

        private struct BiomeWeights
        {
            public float mountain;
            public float mountainBase;
            public float desert;
            public float hills;
            public float land;
        }

        private struct RoadDataSnapshot
        {
            public Vector4[] NW_NE_SW_SE;
            public Vector4[] N_E_S_W;

            public static RoadDataSnapshot Empty()
            {
                return new RoadDataSnapshot
                {
                    NW_NE_SW_SE = new Vector4[9],
                    N_E_S_W = new Vector4[9],
                };
            }
        }

        private struct PerlinDef
        {
            public int octaves;
            public float frequency;
            public float amplitude;
            public float lacunarity;
            public float persistence;
            public Vector2 offset;
            public float maxHeight;
        }

        private struct SwissDef
        {
            public int octaves;
            public float frequency;
            public float amplitude;
            public float lacunarity;
            public float persistence;
            public Vector2 offset;
            public float ridgeOffset;
            public float warp;
            public float maxHeight;
        }

        private struct JordanDef
        {
            public int octaves;
            public float frequency;
            public float amplitude;
            public float lacunarity;
            public float persistence;
            public float persistence1;
            public Vector2 offset;
            public float warp0;
            public float warp;
            public float damp0;
            public float damp;
            public float dampScale;
            public float maxHeight;
        }

        private struct PerlinParams
        {
            public Vector2 pos;
            public int octaves;
            public float frequency;
            public float amplitude;
            public float lacunarity;
            public float persistence;
            public Vector2 offset;
            public float maxHeight;
        }

        private struct SwissParams
        {
            public Vector2 pos;
            public int octaves;
            public float frequency;
            public float amplitude;
            public float lacunarity;
            public float persistence;
            public Vector2 offset;
            public float ridgeOffset;
            public float warp;
            public float maxHeight;
        }

        private struct JordanParams
        {
            public Vector2 pos;
            public int octaves;
            public float frequency;
            public float amplitude;
            public float lacunarity;
            public float persistence;
            public float persistence1;
            public Vector2 offset;
            public float warp0;
            public float warp;
            public float damp0;
            public float damp;
            public float dampScale;
            public float maxHeight;
        }

        private static PerlinParams MakePerlin(PerlinDef def, Vector2 pos)
        {
            return new PerlinParams
            {
                pos = pos,
                octaves = def.octaves,
                frequency = def.frequency,
                amplitude = def.amplitude,
                lacunarity = def.lacunarity,
                persistence = def.persistence,
                offset = def.offset,
                maxHeight = def.maxHeight,
            };
        }

        private static SwissParams MakeSwiss(SwissDef def, Vector2 pos)
        {
            return new SwissParams
            {
                pos = pos,
                octaves = def.octaves,
                frequency = def.frequency,
                amplitude = def.amplitude,
                lacunarity = def.lacunarity,
                persistence = def.persistence,
                offset = def.offset,
                ridgeOffset = def.ridgeOffset,
                warp = def.warp,
                maxHeight = def.maxHeight,
            };
        }

        private static JordanParams MakeJordan(JordanDef def, Vector2 pos)
        {
            return new JordanParams
            {
                pos = pos,
                octaves = def.octaves,
                frequency = def.frequency,
                amplitude = def.amplitude,
                lacunarity = def.lacunarity,
                persistence = def.persistence,
                persistence1 = def.persistence1,
                offset = def.offset,
                warp0 = def.warp0,
                warp = def.warp,
                damp0 = def.damp0,
                damp = def.damp,
                dampScale = def.dampScale,
                maxHeight = def.maxHeight,
            };
        }

        private static float SimplePerlin(PerlinParams p)
        {
            float sum = 0f;
            for (int i = 0; i < p.octaves; i++)
            {
                float h = Perlin2D((p.pos + p.offset) * p.frequency);
                sum += h * p.amplitude;
                p.frequency *= p.lacunarity;
                p.amplitude *= p.persistence;
            }

            return Mathf.Clamp(sum, -1f, 1f) * (p.maxHeight / NewHeight);
        }

        private static float PositivePerlin(PerlinParams p)
        {
            float sum = 0f;
            for (int i = 0; i < p.octaves; i++)
            {
                float h = Perlin2D((p.pos + p.offset) * p.frequency);
                sum += h * p.amplitude;
                p.frequency *= p.lacunarity;
                p.amplitude *= p.persistence;
            }

            return Saturate(sum * 0.5f + 0.5f) * (p.maxHeight / NewHeight);
        }

        private static Vector4 ColorPerlin(PerlinParams p)
        {
            float r = 0f, g = 0f, b = 0f, a = 0f;
            Vector2 offR = p.offset;
            Vector2 offG = offR + new Vector2(483.58f, 195.28f);
            Vector2 offB = offG + new Vector2(116.26f, 994.28f);
            Vector2 offA = offB + new Vector2(472.89f, 192.57f);

            for (int i = 0; i < p.octaves; i++)
            {
                r += Perlin2D((p.pos + offR) * p.frequency) * p.amplitude;
                g += Perlin2D((p.pos + offG) * p.frequency * 0.2f) * p.amplitude;
                b += Perlin2D((p.pos + offB) * p.frequency * 0.01f) * p.amplitude;
                a += Perlin2D((p.pos + offA) * p.frequency * 0.002f) * p.amplitude;

                p.frequency *= p.lacunarity;
                p.amplitude *= p.persistence;
            }

            r = Saturate(r * 0.5f + 0.5f);
            g = Saturate(g * 0.5f + 0.5f);
            b = Saturate(b * 0.5f + 0.5f);
            a = Saturate(a * 0.5f + 0.5f);

            float pf = Saturate(p.maxHeight / NewHeight);
            float power = Mathf.Lerp(1f, 5f, pf);
            return new Vector4(Mathf.Pow(r, power), Mathf.Pow(g, power),
                Mathf.Pow(b, power), Mathf.Pow(a, power));
        }

        private static float IQMountains(SwissParams p)
        {
            float sum = 0f;
            Vector2 dsum = Vector2.zero;
            for (int i = 0; i < p.octaves; i++)
            {
                Vector3 n = PerlinSurflet2DDeriv((p.pos + dsum * p.warp + p.offset) * p.frequency);
                dsum += new Vector2(n.y, n.z) * -n.x;
                sum += p.amplitude * n.x / (1f + Vector2.Dot(dsum, dsum));
                p.frequency *= p.lacunarity;
                p.amplitude *= p.persistence;
            }
            return Saturate(sum) * (p.maxHeight / NewHeight);
        }

        private static float SwissMountainsGen(SwissParams p)
        {
            float f = p.frequency;
            float a = Mathf.Lerp(p.amplitude * 0.125f, p.amplitude, p.ridgeOffset);
            float t = 0f;
            Vector2 dsum = Vector2.zero;
            float warp = Mathf.Lerp(p.warp * 0.1f, p.warp, p.ridgeOffset);
            float l = p.lacunarity;

            for (int i = 0; i < p.octaves; i++)
            {
                Vector3 n = SimplexPerlin2DDeriv((p.pos + warp * dsum) * f + p.offset);
                t += a * (1f - Mathf.Abs(n.x));
                dsum += a * new Vector2(n.y, n.z) * -n.x;
                f *= l;
                a *= p.persistence * Saturate(t);
            }

            return t * (p.maxHeight / NewHeight);
        }

        private static float SwissMountains(SwissParams p)
        {
            float f1 = 0.5f;
            float f2 = 0.25f;

            SwissParams p1 = p;
            SwissParams p2 = p;
            p1.frequency *= f1;
            p2.frequency *= f2;
            p1.warp *= f1;
            p2.warp *= f2;

            float w1 = SwissMountainsGen(p1);
            float w2 = SwissMountainsGen(p2);
            w1 = Saturate(w1 * f1 + (1f - f1));
            w2 = Saturate(w2 * f2 + (1f - f2));

            return SwissMountainsGen(p) * w1 * w2;
        }

        private static float SwissCellNoise(SwissParams p)
        {
            float f = p.frequency;
            float a = Mathf.Lerp(p.amplitude * 0.125f, p.amplitude, p.ridgeOffset);
            float t = 0f;
            Vector2 dsum = Vector2.zero;
            float warp = Mathf.Lerp(p.warp * 0.1f, p.warp, p.ridgeOffset);
            float l = p.lacunarity;
            float ridgeDenom = Mathf.Max(0.0001f, p.ridgeOffset);

            for (int i = 0; i < p.octaves; i++)
            {
                Vector3 n = PerlinSurflet2DDeriv((p.pos + warp * dsum) * f);
                float h = p.ridgeOffset - Mathf.Abs(n.x);

                t += a * h;
                dsum += a * ((new Vector2(n.y, n.z) - Vector2.one * (1f - p.ridgeOffset)) / ridgeDenom) * -n.x;
                f *= l;
                a *= p.persistence;
            }

            return t * (p.maxHeight / NewHeight);
        }

        private static float SwissTime(SwissParams p)
        {
            float sum = 0f;
            Vector2 dsum = Vector2.zero;

            for (int i = 0; i < p.octaves; i++)
            {
                Vector3 deriv = SimplexPerlin2DDeriv((p.pos + p.offset + p.warp * dsum) * p.frequency);
                Vector3 n = new Vector3(
                    0.5f * (p.ridgeOffset - Mathf.Abs(Mathf.Sin(deriv.x))),
                    0.5f * (p.ridgeOffset - Mathf.Abs(Mathf.Sin(deriv.y))),
                    0.5f * (p.ridgeOffset - Mathf.Abs(Mathf.Sin(deriv.z))));
                n = new Vector3(n.x * n.x, n.y * n.y, n.z * n.z);

                sum += p.amplitude * n.x;
                dsum += p.amplitude * new Vector2(n.y, n.z) * -n.x;
                p.frequency *= p.lacunarity;
                p.amplitude *= p.persistence;
            }

            float result = 1f - sum;
            return Mathf.Pow(Saturate(result * 2f), 3f) * (p.maxHeight / NewHeight);
        }

        private static float JordanMountains(JordanParams p)
        {
            float f1 = 0.25f;
            float f2 = 0.125f;

            JordanParams p1 = p;
            JordanParams p2 = p;
            p1.frequency *= f1;
            p2.frequency *= f2;

            float w1 = JordanMountainsGen(p1);
            float w2 = JordanMountainsGen(p2);
            w1 = Saturate(w1 * f1 + (1f - f1));
            w2 = Saturate(w2 * f2 + (1f - f2));

            return JordanMountainsGen(p) * w1 * w2;
        }

        private static float JordanMountainsGen(JordanParams p)
        {
            Vector3 n = PerlinSurflet2DDeriv(p.pos * p.frequency);
            Vector3 n2 = n * n.x;
            float sum = n2.x;
            Vector2 dsumWarp = p.warp0 * new Vector2(n2.y, n2.z);
            Vector2 dsumDamp = p.damp0 * new Vector2(n2.y, n2.z);

            float amp = p.persistence1 * p.amplitude;
            float freq = p.lacunarity;
            float dampedAmp = amp * p.persistence;

            for (int i = 1; i < p.octaves; i++)
            {
                n = PerlinSurflet2DDeriv((p.pos * freq + dsumWarp + p.offset) * p.frequency);
                n2 = n * n.x;
                sum += dampedAmp * n2.x;
                dsumWarp += p.warp * new Vector2(n2.y, n2.z);
                dsumDamp += p.damp * new Vector2(n2.y, n2.z);
                freq *= p.lacunarity;
                amp *= p.persistence;
                dampedAmp = amp * (1f - p.dampScale / (1f + Vector2.Dot(dsumDamp, dsumDamp)));
            }

            float dampComp = p.dampScale - 1f;
            return (sum + dampComp) * (p.maxHeight / NewHeight);
        }

        private static float Perlin2D(Vector2 p)
        {
            Vector2 pi = Floor(p);
            Vector4 pf = new Vector4(p.x - pi.x, p.y - pi.y, p.x - (pi.x + 1f), p.y - (pi.y + 1f));

            Vector4 hashX;
            Vector4 hashY;
            Fast32Hash2D(pi, out hashX, out hashY);

            Vector4 gradX = Sub(hashX, 0.49999f);
            Vector4 gradY = Sub(hashY, 0.49999f);
            NormalizeGradients(ref gradX, ref gradY);

            Vector4 gradResults = new Vector4(
                gradX.x * pf.x + gradY.x * pf.y,
                gradX.y * pf.z + gradY.y * pf.y,
                gradX.z * pf.x + gradY.z * pf.w,
                gradX.w * pf.z + gradY.w * pf.w);

            gradResults *= 1.414213562373095f;
            Vector2 blend = InterpolationC2(new Vector2(pf.x, pf.y));
            float res0x = Mathf.Lerp(gradResults.x, gradResults.z, blend.y);
            float res0y = Mathf.Lerp(gradResults.y, gradResults.w, blend.y);
            return Mathf.Lerp(res0x, res0y, blend.x);
        }

        private static Vector3 PerlinSurflet2DDeriv(Vector2 p)
        {
            Vector2 pi = Floor(p);
            Vector4 pf = new Vector4(p.x - pi.x, p.y - pi.y, p.x - (pi.x + 1f), p.y - (pi.y + 1f));

            Vector4 hashX;
            Vector4 hashY;
            Fast32Hash2D(pi, out hashX, out hashY);

            Vector4 gradX = Sub(hashX, 0.49999f);
            Vector4 gradY = Sub(hashY, 0.49999f);
            NormalizeGradients(ref gradX, ref gradY);

            Vector4 gradResults = new Vector4(
                gradX.x * pf.x + gradY.x * pf.y,
                gradX.y * pf.z + gradY.y * pf.y,
                gradX.z * pf.x + gradY.z * pf.w,
                gradX.w * pf.z + gradY.w * pf.w);

            Vector4 m = new Vector4(
                pf.x * pf.x + pf.y * pf.y,
                pf.z * pf.z + pf.y * pf.y,
                pf.x * pf.x + pf.w * pf.w,
                pf.z * pf.z + pf.w * pf.w);
            m = Max(Sub(1f, m), 0f);
            Vector4 m2 = Mul(m, m);
            Vector4 m3 = Mul(m, m2);
            Vector4 temp = Mul(-6f, Mul(m2, gradResults));

            Vector4 pfXzxz = new Vector4(pf.x, pf.z, pf.x, pf.z);
            Vector4 pfYyww = new Vector4(pf.y, pf.y, pf.w, pf.w);
            float xDeriv = Dot(temp, pfXzxz) + Dot(m3, gradX);
            float yDeriv = Dot(temp, pfYyww) + Dot(m3, gradY);

            const float normalization = 2.3703703703703704f;
            return new Vector3(Dot(m3, gradResults), xDeriv, yDeriv) * normalization;
        }

        private static Vector3 SimplexPerlin2DDeriv(Vector2 p)
        {
            const float skewFactor = 0.36602540378443865f;
            const float unskewFactor = 0.21132486540518712f;
            const float simplexTriHeight = 0.7071067811865475f;
            Vector3 simplexPoints = new Vector3(1f - unskewFactor, -unskewFactor, 1f - 2f * unskewFactor);

            p *= simplexTriHeight;
            Vector2 pi = Floor(p + Vector2.one * Vector2.Dot(p, Vector2.one * skewFactor));

            Vector4 hashX;
            Vector4 hashY;
            Fast32Hash2D(pi, out hashX, out hashY);

            Vector2 v0 = pi - Vector2.one * Vector2.Dot(pi, Vector2.one * unskewFactor) - p;
            Vector4 v1PosV1Hash = v0.x < v0.y
                ? new Vector4(simplexPoints.x, simplexPoints.y, hashX.y, hashY.y)
                : new Vector4(simplexPoints.y, simplexPoints.x, hashX.z, hashY.z);
            Vector4 v12 = new Vector4(
                v1PosV1Hash.x + v0.x,
                v1PosV1Hash.y + v0.y,
                simplexPoints.z + v0.x,
                simplexPoints.z + v0.y);

            Vector3 gradX = new Vector3(hashX.x, v1PosV1Hash.z, hashX.w) - Vector3.one * 0.49999f;
            Vector3 gradY = new Vector3(hashY.x, v1PosV1Hash.w, hashY.w) - Vector3.one * 0.49999f;
            NormalizeGradients(ref gradX, ref gradY);

            Vector3 gradResults = new Vector3(
                gradX.x * v0.x + gradY.x * v0.y,
                gradX.y * v12.x + gradY.y * v12.y,
                gradX.z * v12.z + gradY.z * v12.w);

            Vector3 m = new Vector3(
                v0.x * v0.x + v0.y * v0.y,
                v12.x * v12.x + v12.y * v12.y,
                v12.z * v12.z + v12.w * v12.w);
            m = Max(Vector3.one * 0.5f - m, 0f);
            Vector3 m2 = Mul(m, m);
            Vector3 m4 = Mul(m2, m2);
            Vector3 temp = 8f * Mul(Mul(m2, m), gradResults);

            Vector3 vx = new Vector3(v0.x, v12.x, v12.z);
            Vector3 vy = new Vector3(v0.y, v12.y, v12.w);
            float xDeriv = Vector3.Dot(temp, vx) - Vector3.Dot(m4, gradX);
            float yDeriv = Vector3.Dot(temp, vy) - Vector3.Dot(m4, gradY);

            const float normalization = 99.20433458271871f;
            return new Vector3(Vector3.Dot(m4, gradResults), xDeriv, yDeriv) * normalization;
        }

        private static Vector4 Fast32Hash2D(Vector2 gridCell)
        {
            const float domain = 71f;
            const float large = 951.135664f;
            float px = TruncateDomain(gridCell.x, domain) + 26f;
            float py = TruncateDomain(gridCell.y, domain) + 161f;
            float pz = TruncateDomain(gridCell.x + 1f, domain) + 26f;
            float pw = TruncateDomain(gridCell.y + 1f, domain) + 161f;
            px *= px;
            py *= py;
            pz *= pz;
            pw *= pw;

            return new Vector4(
                Frac(px * py / large),
                Frac(pz * py / large),
                Frac(px * pw / large),
                Frac(pz * pw / large));
        }

        private static void Fast32Hash2D(Vector2 gridCell, out Vector4 hash0, out Vector4 hash1)
        {
            const float domain = 71f;
            const float large0 = 951.135664f;
            const float large1 = 642.949883f;
            float px = TruncateDomain(gridCell.x, domain) + 26f;
            float py = TruncateDomain(gridCell.y, domain) + 161f;
            float pz = TruncateDomain(gridCell.x + 1f, domain) + 26f;
            float pw = TruncateDomain(gridCell.y + 1f, domain) + 161f;
            px *= px;
            py *= py;
            pz *= pz;
            pw *= pw;

            Vector4 p = new Vector4(px * py, pz * py, px * pw, pz * pw);
            hash0 = Frac(Mul(p, 1f / large0));
            hash1 = Frac(Mul(p, 1f / large1));
        }

        private static float TruncateDomain(float value, float domain)
        {
            return value - Mathf.Floor(value * (1f / domain)) * domain;
        }

        private static Vector2 Floor(Vector2 v)
        {
            return new Vector2(Mathf.Floor(v.x), Mathf.Floor(v.y));
        }

        private static Vector2 InterpolationC2(Vector2 x)
        {
            return new Vector2(InterpolationC2(x.x), InterpolationC2(x.y));
        }

        private static float InterpolationC2(float x)
        {
            return x * x * x * (x * (x * 6f - 15f) + 10f);
        }

        private static float Saturate(float v)
        {
            return Mathf.Clamp01(v);
        }

        private static Vector2 Clamp01(Vector2 v)
        {
            return new Vector2(Mathf.Clamp01(v.x), Mathf.Clamp01(v.y));
        }

        private static Vector2 NormalizeSafe(Vector2 v)
        {
            float sqrMagnitude = v.sqrMagnitude;
            return sqrMagnitude > 1e-12f ? v / Mathf.Sqrt(sqrMagnitude) : Vector2.zero;
        }

        private static float SmoothStep(float edge0, float edge1, float value)
        {
            float t = Saturate((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float SafeDivide(float numerator, float denominator)
        {
            return denominator != 0f ? numerator / denominator : 0f;
        }

        private static Vector2 Divide(Vector2 numerator, Vector2 denominator)
        {
            return new Vector2(
                SafeDivide(numerator.x, denominator.x),
                SafeDivide(numerator.y, denominator.y));
        }

        private static float Frac(float v)
        {
            return v - Mathf.Floor(v);
        }

        private static Vector4 Frac(Vector4 v)
        {
            return new Vector4(Frac(v.x), Frac(v.y), Frac(v.z), Frac(v.w));
        }

        private static Vector4 Sub(Vector4 v, float s)
        {
            return new Vector4(v.x - s, v.y - s, v.z - s, v.w - s);
        }

        private static Vector4 Sub(float s, Vector4 v)
        {
            return new Vector4(s - v.x, s - v.y, s - v.z, s - v.w);
        }

        private static Vector4 Max(Vector4 v, float s)
        {
            return new Vector4(Mathf.Max(v.x, s), Mathf.Max(v.y, s), Mathf.Max(v.z, s), Mathf.Max(v.w, s));
        }

        private static Vector3 Max(Vector3 v, float s)
        {
            return new Vector3(Mathf.Max(v.x, s), Mathf.Max(v.y, s), Mathf.Max(v.z, s));
        }

        private static Vector4 Mul(Vector4 a, Vector4 b)
        {
            return new Vector4(a.x * b.x, a.y * b.y, a.z * b.z, a.w * b.w);
        }

        private static Vector4 Mul(Vector4 a, float s)
        {
            return new Vector4(a.x * s, a.y * s, a.z * s, a.w * s);
        }

        private static Vector4 Mul(float s, Vector4 a)
        {
            return Mul(a, s);
        }

        private static Vector3 Mul(Vector3 a, Vector3 b)
        {
            return new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        }

        private static float Dot(Vector4 a, Vector4 b)
        {
            return a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        }

        private static void NormalizeGradients(ref Vector4 gradX, ref Vector4 gradY)
        {
            float n0 = 1f / Mathf.Sqrt(gradX.x * gradX.x + gradY.x * gradY.x);
            float n1 = 1f / Mathf.Sqrt(gradX.y * gradX.y + gradY.y * gradY.y);
            float n2 = 1f / Mathf.Sqrt(gradX.z * gradX.z + gradY.z * gradY.z);
            float n3 = 1f / Mathf.Sqrt(gradX.w * gradX.w + gradY.w * gradY.w);

            gradX = new Vector4(gradX.x * n0, gradX.y * n1, gradX.z * n2, gradX.w * n3);
            gradY = new Vector4(gradY.x * n0, gradY.y * n1, gradY.z * n2, gradY.w * n3);
        }

        private static void NormalizeGradients(ref Vector3 gradX, ref Vector3 gradY)
        {
            float n0 = 1f / Mathf.Sqrt(gradX.x * gradX.x + gradY.x * gradY.x);
            float n1 = 1f / Mathf.Sqrt(gradX.y * gradX.y + gradY.y * gradY.y);
            float n2 = 1f / Mathf.Sqrt(gradX.z * gradX.z + gradY.z * gradY.z);

            gradX = new Vector3(gradX.x * n0, gradX.y * n1, gradX.z * n2);
            gradY = new Vector3(gradY.x * n0, gradY.y * n1, gradY.z * n2);
        }
    }
}
