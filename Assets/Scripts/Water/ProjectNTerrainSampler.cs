// ProjectN Water2 core terrain sampler.
// Base height layout follows Daggerfall Unity's DefaultTerrainSampler (MIT).
// Bathymetry logic is derived from Deep Waters / Iliac Puddle No More (MIT, jet082).

using System;
using System.Collections.Generic;
using System.Threading;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Threading.Tasks;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Game;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Implemented by terrain samplers that shift the vertical datum so sub-sea
    /// samples remain representable in Unity's 0..1 heightmap range. The
    /// terrain transform is moved down by this offset so world-space land and
    /// sea elevations keep their original values.
    /// </summary>
    public interface ITerrainVerticalOffset
    {
        float TerrainOriginOffsetY(float terrainScale);
    }

    /// <summary>
    /// Core ProjectN terrain sampler. It emits the solid surface for every
    /// height sample:
    ///   land  -> original ProjectN height
    ///   ocean -> sea level - ProjectNBathymetry depth
    /// The Unity Terrain mesh and TerrainCollider consume the result directly,
    /// so there is no separate seafloor mesh, coast proxy, or collider gate.
    /// </summary>
    public class ProjectNTerrainSampler : TerrainSampler, ITerrainVerticalOffset
    {
        const float BaseHeightScale = 8f;
        const float NoiseMapScale = 4f;
        const float ExtraNoiseScale = 10f;
        public const float BaseScaledOceanElevation = 3.4f * BaseHeightScale; // 27.2
        const float BaseScaledBeachElevation = 5.0f * BaseHeightScale; // 40.0
        const float BaseMaxTerrainHeight = 15390f;

        // Stored samples are shifted up by this many sampler units so abyssal
        // depths stay above zero. Terrain origins are shifted down by the same
        // amount in world space, preserving the original sea level (40.8 m at
        // TerrainScale 1.5) and all land elevations.
        public const float VerticalRebase = 256f;

        // Near-shore distance is computed from this tile's own water mask with
        // a halo. Beyond the reliable radius the coarse global bake is used.
        const int DistanceHalo = 24;
        // Small padded border used only by the per-sample shoreline bevel.
        const int ShoreHalo = 4;
        const float LocalBlendBandMeters = 96f;
        // Low coastal land up to this height above sea is treated as water.
        // This removes one-cell land spikes/berms that otherwise poke through
        // the shore fade and render with the land material.
        const float CoastalWaterMarginMeters = 2f;
        // The carved surface at the exact waterline stays this far below sea
        // level, so a converted coastal cell cannot become a flat sea-level
        // shelf with the land material.
        const float ShoreEdgeDepthMeters = 2.7f;
        // Isolated land specks created by the high-frequency coastal noise can
        // act as extra shore seeds, producing detached shelves and bumps just
        // offshore. Components this small are discarded.
        const int SmallIslandMaxCells = 24;
        // Cover the full 32-map-pixel shelf ramp so the fallback (without a
        // world-size-matched coast bake) does not jump to abyssal depth at the
        // edge of a smaller local window.
        const int NodeRadius = 32;
        const int NodeDim = NodeRadius * 2 + 1;

        const float DefaultFarDistanceMeters = 26214.4f; // full shelf ramp
        const float ShoreFadeMeters = 64f;
        // WOD's reconstructed lowlands rise faster right at the waterline than
        // the original ProjectN heightfield. Give its coast a wider, gentler
        // bevel so the first few cells do not read as a shelf or lip.
        const float WodShoreLandMaxHeightMeters = 16f;
        const float WodShoreWaterRampMeters = 16f;
        const float WodShoreLandRampMeters = 16f;
        // WOD's portLocationHeight (0.021 vs ocean 0.020002) puts port towns
        // about 5 m above the waterline. ProjectN expresses the same target in
        // world metres so it stays independent of WOD's internal 5000 unit scale.
        public const float PortLocationLiftMeters = 5f;
        // Hillside coastal cities (e.g. Daggerfall) must not be cut down to
        // the waterline. A port target can lower the natural city average by
        // at most this much; low ports still reach the 5 m waterline target.
        public const float PortLocationMaxDropBelowNaturalMeters = 8f;

        public static float PortLocationTargetNormalized(ITerrainSampler sampler)
        {
            float terrainScale = Mathf.Max(0.01f, ResolveTerrainScale());
            return (BaseScaledOceanElevation + PortLocationLiftMeters / terrainScale + VerticalRebase) /
                   Mathf.Max(1f, sampler.MaxTerrainHeight);
        }

        public static float PortLocationMaxDropNormalized(ITerrainSampler sampler)
        {
            float terrainScale = Mathf.Max(0.01f, ResolveTerrainScale());
            return PortLocationMaxDropBelowNaturalMeters /
                   Mathf.Max(1f, sampler.MaxTerrainHeight * terrainScale);
        }

        public override int Version { get { return 2; } }

        public bool ApplyBathymetry = true;
        static int wodTileLogCounter;

        public ProjectNTerrainSampler()
        {
            HeightmapDimension = defaultHeightmapDimension;
            MaxTerrainHeight = BaseMaxTerrainHeight + VerticalRebase;
            MeanTerrainHeightScale = BaseHeightScale + NoiseMapScale;
            OceanElevation = BaseScaledOceanElevation + VerticalRebase;
            BeachElevation = BaseScaledBeachElevation + VerticalRebase;
        }

        public float TerrainOriginOffsetY(float terrainScale)
        {
            return -VerticalRebase * terrainScale;
        }

        public override void GenerateSamples(ref MapPixelData mapPixel)
        {
            int hDim = HeightmapDimension;
            int mapX = mapPixel.mapPixelX;
            int mapY = mapPixel.mapPixelY;
            float terrainScale = ResolveTerrainScale();

            SourceCache source = new SourceCache(mapX, mapY);

            // Base pass: original ProjectN heightmap only. Location flattening
            // and neighbour slope blending run on these heights before the
            // ocean pass classifies water and carves bathymetry.
            float waterThresholdRawForTile = BaseScaledOceanElevation +
                CoastalWaterMarginMeters / Mathf.Max(0.01f, terrainScale);
            bool tileHasRawWater = false;
            float[,] samples = new float[hDim, hDim];
            int shorePadDim = hDim + ShoreHalo * 2;
            byte[] rawWaterMask = (ApplyBathymetry && ProjectNWodTerrain.Enabled)
                ? new byte[shorePadDim * shorePadDim]
                : null;
            if (ProjectNWodTerrain.Enabled)
            {
                Stopwatch wodTimer = Stopwatch.StartNew();
                // WOD's CPU noise stack is independent per sample and dominates
                // tile generation cost, so fan out rows while keeping the
                // shared ProjectN source window synchronised in SourceCache.
                Parallel.For(0, hDim, y =>
                {
                    float fy = (float)y / (hDim - 1);
                    for (int x = 0; x < hDim; x++)
                    {
                        float fx = (float)x / (hDim - 1);
                        float rawHeight = source.EvaluateRawScaledHeight(fx, fy, x, y);
                        if (rawWaterMask != null && rawHeight < waterThresholdRawForTile)
                            rawWaterMask[(y + ShoreHalo) * shorePadDim + (x + ShoreHalo)] = 1;
                        samples[y, x] = Mathf.Clamp01((rawHeight + VerticalRebase) / MaxTerrainHeight);
                    }
                });

                float waterThresholdNormalized = (waterThresholdRawForTile + VerticalRebase) / MaxTerrainHeight;
                int waterSamples = 0;
                for (int y = 0; y < hDim; y++)
                {
                    for (int x = 0; x < hDim; x++)
                    {
                        if (samples[y, x] < waterThresholdNormalized)
                            waterSamples++;
                    }
                }
                tileHasRawWater = waterSamples > 0;

                wodTimer.Stop();
                int wodTileNumber = Interlocked.Increment(ref wodTileLogCounter);
                if (wodTileNumber <= 5 || wodTileNumber % 25 == 0)
                {
                    Debug.Log("[ProjectN WOD] tile " + mapX + "," + mapY +
                              " base samples in " + wodTimer.ElapsedMilliseconds + " ms" +
                              " water=" + waterSamples + "/" + (hDim * hDim) +
                              " tile#=" + wodTileNumber + ".");
                }
            }
            else
            {
                for (int y = 0; y < hDim; y++)
                {
                    float fy = (float)y / (hDim - 1);
                    for (int x = 0; x < hDim; x++)
                    {
                        float fx = (float)x / (hDim - 1);
                        float rawHeight = source.EvaluateRawScaledHeight(fx, fy, x, y);
                        if (rawHeight < waterThresholdRawForTile)
                            tileHasRawWater = true;
                        samples[y, x] = Mathf.Clamp01((rawHeight + VerticalRebase) / MaxTerrainHeight);
                    }
                }
            }
            mapPixel.heightmapSamples = samples;

            if (ApplyBathymetry && tileHasRawWater)
            {
                float tileWorldSize = MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale;
                mapPixel.oceanNodeScaled = BuildNodeScaledGrid(source, mapX, mapY, terrainScale, tileWorldSize);

                float waterThresholdRaw = waterThresholdRawForTile;
                int padDim = hDim + ShoreHalo * 2;
                byte[] haloWater = new byte[padDim * padDim];
                if (ProjectNWodTerrain.Enabled)
                {
                    Parallel.For(0, padDim, py =>
                    {
                        int sy = py - ShoreHalo;
                        bool insideY = sy >= 0 && sy < hDim;
                        float fy = (float)sy / (hDim - 1);
                        for (int px = 0; px < padDim; px++)
                        {
                            int sx = px - ShoreHalo;
                            if (insideY && sx >= 0 && sx < hDim)
                                continue;
                            float fx = (float)sx / (hDim - 1);
                            float h = source.EvaluateRawScaledHeight(fx, fy, sx, sy);
                            byte isWater = (byte)(h < waterThresholdRaw ? 1 : 0);
                            haloWater[py * padDim + px] = isWater;
                            if (rawWaterMask != null && isWater != 0)
                                rawWaterMask[py * padDim + px] = 1;
                        }
                    });
                }
                else
                {
                    for (int py = 0; py < padDim; py++)
                    {
                        int sy = py - ShoreHalo;
                        if (sy >= 0 && sy < hDim)
                        {
                            for (int px = 0; px < padDim; px++)
                            {
                                int sx = px - ShoreHalo;
                                if (sx >= 0 && sx < hDim)
                                    continue;
                                float fx = (float)sx / (hDim - 1);
                                float fy = (float)sy / (hDim - 1);
                                float h = source.EvaluateRawScaledHeight(fx, fy, sx, sy);
                                haloWater[py * padDim + px] = (byte)(h < waterThresholdRaw ? 1 : 0);
                            }
                        }
                        else
                        {
                            float fy = (float)sy / (hDim - 1);
                            for (int px = 0; px < padDim; px++)
                            {
                                int sx = px - ShoreHalo;
                                float fx = (float)sx / (hDim - 1);
                                float h = source.EvaluateRawScaledHeight(fx, fy, sx, sy);
                                haloWater[py * padDim + px] = (byte)(h < waterThresholdRaw ? 1 : 0);
                            }
                        }
                    }
                }

                mapPixel.oceanHaloWater = haloWater;
                mapPixel.oceanRawWaterMask = rawWaterMask;
                float shoreLandMaxMeters = ProjectNWodTerrain.Enabled
                    ? WodShoreLandMaxHeightMeters
                    : CoastalWaterMarginMeters + 2f;
                mapPixel.oceanWaterThreshold = (waterThresholdRaw + VerticalRebase) / MaxTerrainHeight;
                mapPixel.oceanShoreLandMaxHeight = (BaseScaledOceanElevation +
                    shoreLandMaxMeters / Mathf.Max(0.01f, terrainScale) + VerticalRebase) / MaxTerrainHeight;
                mapPixel.oceanTerrainScale = terrainScale;
                mapPixel.oceanMaxTerrainHeight = MaxTerrainHeight;
                mapPixel.oceanVerticalRebase = VerticalRebase;
                mapPixel.oceanShoreWaterRampMeters = ProjectNWodTerrain.Enabled
                    ? WodShoreWaterRampMeters
                    : 5f;
                mapPixel.oceanShoreLandRampMeters = ProjectNWodTerrain.Enabled
                    ? WodShoreLandRampMeters
                    : 12.8f;
                mapPixel.oceanContinuousShoreRamp = ProjectNWodTerrain.Enabled;
                mapPixel.hasOceanBathymetry = true;
            }
            else
            {
                mapPixel.oceanNodeScaled = null;
                mapPixel.oceanHaloWater = null;
                mapPixel.oceanRawWaterMask = null;
                mapPixel.oceanWaterThreshold = 0f;
                mapPixel.oceanShoreLandMaxHeight = 0f;
                mapPixel.oceanTerrainScale = terrainScale;
                mapPixel.oceanMaxTerrainHeight = MaxTerrainHeight;
                mapPixel.oceanVerticalRebase = VerticalRebase;
                mapPixel.oceanShoreWaterRampMeters = 0f;
                mapPixel.oceanShoreLandRampMeters = 0f;
                mapPixel.oceanContinuousShoreRamp = false;
                mapPixel.hasOceanBathymetry = false;
            }
        }


        /// <summary>Diagnostic helper for water_edge. Rebuilds this tile's
        /// padded water mask and returns the local shore distance in metres.</summary>
        public static float[] DebugLocalDistanceProfile(int mapX, int mapY, int row)
        {
            int hDim = DaggerfallUnity.Instance.TerrainSampler.HeightmapDimension;
            SourceCache source = new SourceCache(mapX, mapY);
            int padDim = hDim + DistanceHalo * 2;
            bool[] water = new bool[padDim * padDim];
            float ts = ResolveTerrainScale();
            float threshold = BaseScaledOceanElevation + CoastalWaterMarginMeters / Mathf.Max(0.01f, ts);
            for (int py = 0; py < padDim; py++)
            {
                int sy = py - DistanceHalo;
                float fy = (float)sy / (hDim - 1);
                for (int px = 0; px < padDim; px++)
                {
                    int sx = px - DistanceHalo;
                    float fx = (float)sx / (hDim - 1);
                    water[py * padDim + px] = source.EvaluateRawScaledHeight(fx, fy, sx, sy) < threshold;
                }
            }
            CleanLandMask(water, padDim);
            RemoveSmallLandComponents(water, padDim);
            ProjectNTerrainSampler temp = new ProjectNTerrainSampler();
            float[] d = temp.BuildLocalDistance(water, padDim, hDim);
            float[] profile = new float[hDim];
            int y = Mathf.Clamp(row, 0, hDim - 1) + DistanceHalo;
            for (int x = 0; x < hDim; x++)
                profile[x] = d[y * padDim + (x + DistanceHalo)];
            return profile;
        }

        public static float DebugLocalDistance(int mapX, int mapY, int sampleX, int sampleY)
        {
            float[] profile = DebugLocalDistanceProfile(mapX, mapY, sampleY);
            return profile[Mathf.Clamp(sampleX, 0, profile.Length - 1)];
        }

        public override JobHandle ScheduleGenerateSamplesJob(ref MapPixelData mapPixel)
        {
            if (ProjectNWodTerrain.Enabled)
                return ScheduleWodSamplesJob(ref mapPixel);

            GenerateSamples(ref mapPixel);

            int hDim = HeightmapDimension;
            for (int i = 0; i < mapPixel.heightmapData.Length; i++)
                mapPixel.heightmapData[i] = mapPixel.heightmapSamples[JobA.Row(i, hDim), JobA.Col(i, hDim)];

            return new JobHandle();
        }

        /// <summary>
        /// WOD path: gather the ProjectN raw base grids on the main thread,
        /// then evaluate WOD heights asynchronously. The dependent aux job
        /// fills the halo/node grid before the existing bathymetry job runs.
        /// </summary>
        JobHandle ScheduleWodSamplesJob(ref MapPixelData mapPixel)
        {
            int hDim = HeightmapDimension;
            int mapX = mapPixel.mapPixelX;
            int mapY = mapPixel.mapPixelY;
            int halo = ShoreHalo;
            int padDim = hDim + halo * 2;
            if (mapPixel.nativeArrayList == null)
                mapPixel.nativeArrayList = new List<IDisposable>();

            float terrainScale = Mathf.Max(0.01f, ResolveTerrainScale());
            float outputSpanRaw = ProjectNWodTerrain.OutputSpanRaw(terrainScale);
            float waterThresholdRaw = BaseScaledOceanElevation + CoastalWaterMarginMeters / terrainScale;
            float tileWorldSize = MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale;
            float worldWidth = MapsFile.WorldWidth;
            float worldHeight = MapsFile.WorldHeight;
            SourceCache source = new SourceCache(mapX, mapY);

            Stopwatch gatherTimer = Stopwatch.StartNew();
            NativeArray<float> rawPad = new NativeArray<float>(padDim * padDim, Allocator.Persistent);
            mapPixel.nativeArrayList.Add(rawPad);
            Parallel.For(0, padDim, py =>
            {
                int sy = py - halo;
                float fy = (float)sy / (hDim - 1);
                for (int px = 0; px < padDim; px++)
                {
                    int sx = px - halo;
                    float fx = (float)sx / (hDim - 1);
                    rawPad[py * padDim + px] = source.EvaluateBaseRawHeight(fx, fy, sx, sy);
                }
            });
            gatherTimer.Stop();

            NativeArray<byte> rawWaterMask = new NativeArray<byte>(padDim * padDim, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            NativeArray<int> waterFlag = new NativeArray<int>(1, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            mapPixel.nativeArrayList.Add(rawWaterMask);
            mapPixel.nativeArrayList.Add(waterFlag);

            ProjectNWodTerrain.WodTileJob tileJob = new ProjectNWodTerrain.WodTileJob
            {
                rawBasePad = rawPad,
                mask = ProjectNWodTerrain.BiomeMaskNative,
                heightmapData = mapPixel.heightmapData,
                rawWaterMask = rawWaterMask,
                maskWidth = ProjectNWodTerrain.MaskWidth,
                maskHeight = ProjectNWodTerrain.MaskHeight,
                mapX = mapX,
                mapY = mapY,
                hDim = hDim,
                halo = halo,
                padDim = padDim,
                outputSpanRaw = outputSpanRaw,
                waterThresholdRaw = waterThresholdRaw,
                verticalRebase = VerticalRebase,
                maxTerrainHeight = MaxTerrainHeight,
                worldWidth = worldWidth,
                worldHeight = worldHeight,
            };
            JobHandle tileHandle = tileJob.Schedule(hDim * hDim, 64);

            mapPixel.oceanRawPadNative = rawPad;
            mapPixel.oceanRawWaterMaskNative = rawWaterMask;
            mapPixel.oceanAnyWaterNative = waterFlag;
            mapPixel.oceanWodMaskNative = ProjectNWodTerrain.BiomeMaskNative;
            mapPixel.oceanWodMaskWidth = ProjectNWodTerrain.MaskWidth;
            mapPixel.oceanWodMaskHeight = ProjectNWodTerrain.MaskHeight;
            mapPixel.oceanTerrainScale = terrainScale;
            mapPixel.oceanMaxTerrainHeight = MaxTerrainHeight;
            mapPixel.oceanVerticalRebase = VerticalRebase;
            mapPixel.hasOceanBathymetry = false;
            mapPixel.hasDeferredWodOcean = false;
            mapPixel.oceanAuxJobHandle = default(JobHandle);

            if (ApplyBathymetry)
            {
                // Location averaging and fog checks run before the coast
                // continuation; keep the same ocean metadata the old single
                // phase set for every WOD tile.
                mapPixel.hasOceanBathymetry = true;
                mapPixel.oceanWaterThreshold = (waterThresholdRaw + VerticalRebase) / MaxTerrainHeight;
                mapPixel.oceanShoreLandMaxHeight = (BaseScaledOceanElevation +
                    WodShoreLandMaxHeightMeters / terrainScale + VerticalRebase) / MaxTerrainHeight;
                mapPixel.oceanShoreWaterRampMeters = WodShoreWaterRampMeters;
                mapPixel.oceanShoreLandRampMeters = WodShoreLandRampMeters;
                mapPixel.oceanContinuousShoreRamp = true;
            }

            JobHandle resultHandle = tileHandle;
            if (ApplyBathymetry)
            {
                ProjectNWodTerrain.WodCoastFlagJob flagJob = new ProjectNWodTerrain.WodCoastFlagJob
                {
                    rawWaterMask = rawWaterMask,
                    waterFlag = waterFlag,
                    hDim = hDim,
                    halo = halo,
                    padDim = padDim,
                };
                resultHandle = flagJob.Schedule(tileHandle);
                mapPixel.hasPendingWodCoastPhase = true;
            }
            else
            {
                mapPixel.hasPendingWodCoastPhase = false;
            }

            int wodTileNumber = Interlocked.Increment(ref wodTileLogCounter);
            if (wodTileNumber <= 5 || wodTileNumber % 25 == 0)
            {
                Debug.Log("[ProjectN WOD] tile " + mapX + "," + mapY +
                          " queued gather=" + gatherTimer.ElapsedMilliseconds + " ms (async) tile#=" + wodTileNumber + ".");
            }
            return resultHandle;
        }

        /// <summary>
        /// Phase two for coastal WOD tiles: the phase-one handle has completed
        /// and waterFlag[0] != 0, so gather the 65x65 node raw-base window and
        /// schedule halo/node evaluation plus the deferred ocean fields.
        /// Inland tiles never call this and skip these gathers/allocations.
        /// </summary>
        public static JobHandle ScheduleWodCoastContinuationJobs(ref MapPixelData mapPixel, JobHandle dependencies)
        {
            int hDim = DaggerfallUnity.Instance.TerrainSampler.HeightmapDimension;
            int mapX = mapPixel.mapPixelX;
            int mapY = mapPixel.mapPixelY;
            int halo = ShoreHalo;
            int padDim = hDim + halo * 2;
            int nodeDim = ProjectNWodTerrain.WodNodeFinishJob.NodeDim;
            int nodeRadius = ProjectNWodTerrain.WodNodeFinishJob.NodeRadius;
            if (mapPixel.nativeArrayList == null)
                mapPixel.nativeArrayList = new List<IDisposable>();

            float terrainScale = Mathf.Max(0.01f, mapPixel.oceanTerrainScale);
            float outputSpanRaw = ProjectNWodTerrain.OutputSpanRaw(terrainScale);
            float waterThresholdRaw = BaseScaledOceanElevation + CoastalWaterMarginMeters / terrainScale;
            float tileWorldSize = MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale;
            float worldWidth = MapsFile.WorldWidth;
            float worldHeight = MapsFile.WorldHeight;
            float userMaxDepth = ProjectNBathymetry.MaxDepthMeters;
            float maxTerrainHeight = mapPixel.oceanMaxTerrainHeight;
            NativeArray<byte> wodMask = mapPixel.oceanWodMaskNative;
            int wodMaskWidth = mapPixel.oceanWodMaskWidth;
            int wodMaskHeight = mapPixel.oceanWodMaskHeight;
            SourceCache source = new SourceCache(mapX, mapY);

            NativeArray<float> rawNode = new NativeArray<float>(nodeDim * nodeDim, Allocator.Persistent);
            mapPixel.nativeArrayList.Add(rawNode);
            Parallel.For(0, nodeDim, iy =>
            {
                int dy = iy - nodeRadius;
                float fy = 0.5f - dy;
                int sy = 64 - dy * 128;
                for (int ix = 0; ix < nodeDim; ix++)
                {
                    int dx = ix - nodeRadius;
                    float fx = 0.5f + dx;
                    int sx = 64 + dx * 128;
                    rawNode[iy * nodeDim + ix] = source.EvaluateBaseRawHeight(fx, fy, sx, sy);
                }
            });

            NativeArray<float> nodeClimateDepth = new NativeArray<float>(nodeDim * nodeDim, Allocator.Persistent);
            NativeArray<float> nodeCoarseDistance = new NativeArray<float>(nodeDim * nodeDim, Allocator.Persistent);
            for (int iy = 0; iy < nodeDim; iy++)
            {
                int dy = iy - nodeRadius;
                float nodeSouthY = mapY + dy - 0.5f;
                for (int ix = 0; ix < nodeDim; ix++)
                {
                    int dx = ix - nodeRadius;
                    float nodeX = mapX + dx - 0.5f;
                    int i = iy * nodeDim + ix;
                    int climateIndex = ClimateAtPixel(mapX + dx, mapY + dy);
                    nodeClimateDepth[i] = ProjectNBathymetry.ClimateBaseDepth(climateIndex);
                    nodeCoarseDistance[i] = ProjectNCoastDistance.IsLoaded
                        ? SampleCoarseDistance(nodeX, nodeSouthY)
                        : 0f;
                }
            }
            mapPixel.nativeArrayList.Add(nodeClimateDepth);
            mapPixel.nativeArrayList.Add(nodeCoarseDistance);

            NativeArray<byte> haloWater = new NativeArray<byte>(padDim * padDim, Allocator.Persistent, NativeArrayOptions.ClearMemory);
            NativeArray<float> nodeScaled = new NativeArray<float>(nodeDim * nodeDim, Allocator.Persistent);
            NativeArray<float> nodeDistance = new NativeArray<float>(nodeDim * nodeDim, Allocator.Persistent);
            mapPixel.nativeArrayList.Add(haloWater);
            mapPixel.nativeArrayList.Add(nodeScaled);
            mapPixel.nativeArrayList.Add(nodeDistance);

            NativeArray<float> rawPad = mapPixel.oceanRawPadNative;
            NativeArray<byte> rawWaterMask = mapPixel.oceanRawWaterMaskNative;
            NativeArray<int> waterFlag = mapPixel.oceanAnyWaterNative;

            ProjectNWodTerrain.WodHaloJob haloJob = new ProjectNWodTerrain.WodHaloJob
            {
                rawBasePad = rawPad,
                mask = wodMask,
                waterFlag = waterFlag,
                haloWater = haloWater,
                rawWaterMask = rawWaterMask,
                maskWidth = wodMaskWidth,
                maskHeight = wodMaskHeight,
                mapX = mapX,
                mapY = mapY,
                hDim = hDim,
                halo = halo,
                padDim = padDim,
                outputSpanRaw = outputSpanRaw,
                waterThresholdRaw = waterThresholdRaw,
                worldWidth = worldWidth,
                worldHeight = worldHeight,
            };
            JobHandle haloHandle = haloJob.Schedule(padDim * padDim, 128, dependencies);

            ProjectNWodTerrain.WodNodeEvalJob nodeEvalJob = new ProjectNWodTerrain.WodNodeEvalJob
            {
                rawNodeBase = rawNode,
                mask = wodMask,
                waterFlag = waterFlag,
                nodeDistance = nodeDistance,
                maskWidth = wodMaskWidth,
                maskHeight = wodMaskHeight,
                mapX = mapX,
                mapY = mapY,
                outputSpanRaw = outputSpanRaw,
                waterThresholdRaw = waterThresholdRaw,
                maxNodeDistance = nodeRadius * tileWorldSize,
                worldWidth = worldWidth,
                worldHeight = worldHeight,
            };
            JobHandle nodeEvalHandle = nodeEvalJob.Schedule(nodeDim * nodeDim, 64, dependencies);

            ProjectNWodTerrain.WodNodeFinishJob nodeFinishJob = new ProjectNWodTerrain.WodNodeFinishJob
            {
                nodeClimateBaseDepth = nodeClimateDepth,
                nodeCoarseDistance = nodeCoarseDistance,
                waterFlag = waterFlag,
                nodeDistance = nodeDistance,
                nodeScaled = nodeScaled,
                mapX = mapX,
                mapY = mapY,
                terrainScale = terrainScale,
                tileWorldSize = tileWorldSize,
                baseScaledOceanElevation = BaseScaledOceanElevation,
                userMaxDepth = userMaxDepth,
                maxDepthMeters = userMaxDepth,
            };
            JobHandle nodeFinishHandle = nodeFinishJob.Schedule(nodeEvalHandle);
            JobHandle auxHandle = JobHandle.CombineDependencies(haloHandle, nodeFinishHandle);

            mapPixel.hasOceanBathymetry = true;
            mapPixel.hasDeferredWodOcean = true;
            mapPixel.oceanAuxJobHandle = auxHandle;
            mapPixel.oceanNodeScaledNative = nodeScaled;
            mapPixel.oceanHaloWaterNative = haloWater;
            mapPixel.oceanWaterThreshold = (waterThresholdRaw + VerticalRebase) / maxTerrainHeight;
            mapPixel.oceanShoreLandMaxHeight = (BaseScaledOceanElevation +
                WodShoreLandMaxHeightMeters / terrainScale + VerticalRebase) / maxTerrainHeight;
            mapPixel.oceanTerrainScale = terrainScale;
            mapPixel.oceanMaxTerrainHeight = maxTerrainHeight;
            mapPixel.oceanVerticalRebase = VerticalRebase;
            mapPixel.oceanShoreWaterRampMeters = WodShoreWaterRampMeters;
            mapPixel.oceanShoreLandRampMeters = WodShoreLandRampMeters;
            mapPixel.oceanContinuousShoreRamp = true;
            return auxHandle;
        }

        /// <summary>
        /// Runs after location flattening and neighbour blending so city/runtime
        /// terrain shaping is complete before ocean cells are classified and
        /// lowered to bathymetry. The depth field itself stays built from the
        /// original coast-distance mask, keeping tile seams consistent.
        /// </summary>
        public static JobHandle ScheduleApplyBathymetryJob(ref MapPixelData mapPixel, JobHandle dependencies)
        {
            if (!mapPixel.hasDeferredWodOcean && (!mapPixel.hasOceanBathymetry || mapPixel.oceanNodeScaled == null))
                return dependencies;

            int hDim = DaggerfallUnity.Instance.TerrainSampler.HeightmapDimension;
            if (hDim < 2 || mapPixel.heightmapData.Length != hDim * hDim)
                return dependencies;

            if (mapPixel.hasDeferredWodOcean)
            {
                int deferredPadDim = hDim + ShoreHalo * 2;
                if (mapPixel.nativeArrayList == null)
                    mapPixel.nativeArrayList = new List<IDisposable>();
                NativeArray<float> deferredShoreDistance = new NativeArray<float>(deferredPadDim * deferredPadDim, Allocator.Persistent);
                NativeArray<float> deferredRawShoreDistance = new NativeArray<float>(deferredPadDim * deferredPadDim, Allocator.Persistent);
                mapPixel.nativeArrayList.Add(deferredShoreDistance);
                mapPixel.nativeArrayList.Add(deferredRawShoreDistance);
                ApplyBathymetryJob deferredJob = new ApplyBathymetryJob
                {
                    heightmapData = mapPixel.heightmapData,
                    nodeScaled = mapPixel.oceanNodeScaledNative,
                    waterMask = mapPixel.oceanHaloWaterNative,
                    rawWaterMask = mapPixel.oceanRawWaterMaskNative,
                    deferredWaterFlag = mapPixel.oceanAnyWaterNative,
                    shoreDistance = deferredShoreDistance,
                    rawShoreDistance = deferredRawShoreDistance,
                    hDim = hDim,
                    mapX = mapPixel.mapPixelX,
                    mapY = mapPixel.mapPixelY,
                    waterThreshold = mapPixel.oceanWaterThreshold,
                    shoreLandMaxHeight = mapPixel.oceanShoreLandMaxHeight,
                    terrainScale = mapPixel.oceanTerrainScale,
                    maxTerrainHeight = mapPixel.oceanMaxTerrainHeight,
                    verticalRebase = mapPixel.oceanVerticalRebase,
                    cellSpacing = (MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale) / (hDim - 1),
                    nearShoreWaterRampMeters = mapPixel.oceanShoreWaterRampMeters > 0f ? mapPixel.oceanShoreWaterRampMeters : 5f,
                    nearShoreLandRampMeters = mapPixel.oceanShoreLandRampMeters > 0f ? mapPixel.oceanShoreLandRampMeters : 12.8f,
                    continuousShoreRamp = mapPixel.oceanContinuousShoreRamp,
                };
                JobHandle combined = JobHandle.CombineDependencies(dependencies, mapPixel.oceanAuxJobHandle);
                return deferredJob.Schedule(combined);
            }

            NativeArray<float> nodeScaled = new NativeArray<float>(mapPixel.oceanNodeScaled, Allocator.Persistent);
            if (mapPixel.nativeArrayList == null)
                mapPixel.nativeArrayList = new List<IDisposable>();
            mapPixel.nativeArrayList.Add(nodeScaled);

            int padDim = hDim + ShoreHalo * 2;
            NativeArray<byte> waterMask = new NativeArray<byte>(padDim * padDim, Allocator.Persistent);
            if (mapPixel.oceanHaloWater != null && mapPixel.oceanHaloWater.Length == padDim * padDim)
                waterMask.CopyFrom(mapPixel.oceanHaloWater);
            mapPixel.nativeArrayList.Add(waterMask);
            NativeArray<float> shoreDistance = new NativeArray<float>(padDim * padDim, Allocator.Persistent);
            mapPixel.nativeArrayList.Add(shoreDistance);

            NativeArray<byte> rawShoreMask = default(NativeArray<byte>);
            if (mapPixel.oceanRawWaterMask != null && mapPixel.oceanRawWaterMask.Length == padDim * padDim)
            {
                rawShoreMask = new NativeArray<byte>(padDim * padDim, Allocator.Persistent);
                rawShoreMask.CopyFrom(mapPixel.oceanRawWaterMask);
                mapPixel.nativeArrayList.Add(rawShoreMask);
            }

            ApplyBathymetryJob job = new ApplyBathymetryJob
            {
                heightmapData = mapPixel.heightmapData,
                nodeScaled = nodeScaled,
                waterMask = waterMask,
                rawWaterMask = rawShoreMask,
                shoreDistance = shoreDistance,
                hDim = hDim,
                mapX = mapPixel.mapPixelX,
                mapY = mapPixel.mapPixelY,
                waterThreshold = mapPixel.oceanWaterThreshold,
                shoreLandMaxHeight = mapPixel.oceanShoreLandMaxHeight,
                terrainScale = mapPixel.oceanTerrainScale,
                maxTerrainHeight = mapPixel.oceanMaxTerrainHeight,
                verticalRebase = mapPixel.oceanVerticalRebase,
                cellSpacing = (MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale) / (hDim - 1),
                nearShoreWaterRampMeters = mapPixel.oceanShoreWaterRampMeters > 0f ? mapPixel.oceanShoreWaterRampMeters : 5f,
                nearShoreLandRampMeters = mapPixel.oceanShoreLandRampMeters > 0f ? mapPixel.oceanShoreLandRampMeters : 12.8f,
                continuousShoreRamp = mapPixel.oceanContinuousShoreRamp,
            };
            return job.Schedule(dependencies);
        }

        struct ApplyBathymetryJob : IJob
        {
            public NativeArray<float> heightmapData;
            [ReadOnly]
            public NativeArray<float> nodeScaled;
            public NativeArray<byte> waterMask;
            [ReadOnly]
            public NativeArray<byte> rawWaterMask;
            [ReadOnly]
            public NativeArray<int> deferredWaterFlag;
            public NativeArray<float> shoreDistance;
            public NativeArray<float> rawShoreDistance;
            public int hDim;
            public int mapX;
            public int mapY;
            public float waterThreshold;
            public float shoreLandMaxHeight;
            public float terrainScale;
            public float maxTerrainHeight;
            public float verticalRebase;
            public float cellSpacing;
            public float nearShoreWaterRampMeters;
            public float nearShoreLandRampMeters;
            public bool continuousShoreRamp;

            const float ShoreLandLiftMeters = 0.05f;

            public void Execute()
            {
                if (deferredWaterFlag.IsCreated && deferredWaterFlag[0] == 0)
                    return;

                int halo = ShoreHalo;
                int padDim = hDim + halo * 2;

                // Capture final post-city classification before any height edits.
                for (int y = 0; y < hDim; y++)
                {
                    for (int x = 0; x < hDim; x++)
                    {
                        int idx = JobA.Idx(y, x, hDim);
                        waterMask[(y + halo) * padDim + (x + halo)] =
                            (byte)(heightmapData[idx] <= waterThreshold ? 1 : 0);
                    }
                }

                float inv = 1f / (hDim - 1f);
                float shoreWaterScaled = BaseScaledOceanElevation -
                    ProjectNBathymetry.ShoreStartDepth / Mathf.Max(0.01f, terrainScale);
                float shoreLandHeight = Mathf.Clamp01((BaseScaledOceanElevation +
                    ShoreLandLiftMeters / Mathf.Max(0.01f, terrainScale) + verticalRebase) / maxTerrainHeight);

                bool useHybridCoast = continuousShoreRamp && rawWaterMask.IsCreated && rawShoreDistance.IsCreated;
                if (useHybridCoast)
                {
                    // Interior cells follow the final post-location coast (port
                    // flattening fills raw water, so raw distance would clamp
                    // those filled cells to shoreLandHeight). The immediate
                    // tile-edge band keeps the raw mask so shared edges match
                    // the neighbouring tile's halo.
                    BuildChamferDistance(padDim, true, shoreDistance, false);
                    BuildChamferDistance(padDim, true, rawShoreDistance, true);
                }
                else
                {
                    BuildChamferDistance(padDim, true, shoreDistance, rawWaterMask.IsCreated);
                }

                for (int y = 0; y < hDim; y++)
                {
                    float fy = y * inv;
                    for (int x = 0; x < hDim; x++)
                    {
                        int padded = (y + halo) * padDim + (x + halo);
                        if (waterMask[padded] == 0)
                            continue;
                        int idx = JobA.Idx(y, x, hDim);
                        float nodeValue = SampleNodeScaled(nodeScaled, mapX, mapY, x * inv, fy);
                        float distCells = SelectShoreDistance(x, y, padded, hDim, useHybridCoast);
                        if (distCells < 1e8f)
                        {
                            float shoreMeters = ShoreMetersFromBoundary(distCells, cellSpacing);
                            // Linear ramp: smoothstep-style easing has zero slope at
                            // the boundary, which clamps the first sample into a flat
                            // shelf just below the waterline.
                            float ramp = Mathf.Clamp01(shoreMeters / Mathf.Max(0.01f, nearShoreWaterRampMeters));
                            nodeValue = Mathf.Lerp(shoreWaterScaled, nodeValue, ramp);
                        }
                        heightmapData[idx] = Mathf.Clamp01((nodeValue + verticalRebase) / maxTerrainHeight);
                    }
                }

                if (useHybridCoast)
                {
                    BuildChamferDistance(padDim, false, shoreDistance, false);
                    BuildChamferDistance(padDim, false, rawShoreDistance, true);
                }
                else
                {
                    BuildChamferDistance(padDim, false, shoreDistance, rawWaterMask.IsCreated);
                }

                for (int y = 0; y < hDim; y++)
                {
                    for (int x = 0; x < hDim; x++)
                    {
                        int padded = (y + halo) * padDim + (x + halo);
                        if (waterMask[padded] != 0)
                            continue;
                        int idx = JobA.Idx(y, x, hDim);
                        float height = heightmapData[idx];
                        if (height > shoreLandMaxHeight)
                            continue;
                        float distCells = SelectShoreDistance(x, y, padded, hDim, useHybridCoast);
                        if (distCells >= 1e8f)
                            continue;
                        float shoreMeters = ShoreMetersFromBoundary(distCells, cellSpacing);
                        float ramp = Mathf.Clamp01(shoreMeters / Mathf.Max(0.01f, nearShoreLandRampMeters));
                        if (ramp < 1f)
                            heightmapData[idx] = Mathf.Lerp(shoreLandHeight, height, ramp);
                    }
                }
            }

            float SelectShoreDistance(int x, int y, int padded, int dim, bool useHybridCoast)
            {
                if (!useHybridCoast)
                    return shoreDistance[padded];
                bool edgeBand = x == 0 || y == 0 || x == dim - 1 || y == dim - 1;
                return edgeBand ? rawShoreDistance[padded] : shoreDistance[padded];
            }

            void BuildChamferDistance(int padDim, bool sourceIsLand, NativeArray<float> targetDistance, bool useRawShoreMask)
            {
                int count = padDim * padDim;
                for (int i = 0; i < count; i++)
                {
                    bool isWater = (useRawShoreMask ? rawWaterMask[i] : waterMask[i]) != 0;
                    bool isSource = sourceIsLand ? !isWater : isWater;
                    targetDistance[i] = isSource ? 0f : 1e9f;
                }

                const float diag = 1.41421356f;
                for (int y = 0; y < padDim; y++)
                {
                    for (int x = 0; x < padDim; x++)
                    {
                        int i = y * padDim + x;
                        float v = targetDistance[i];
                        if (v <= 0f)
                            continue;
                        if (x > 0) v = Mathf.Min(v, targetDistance[i - 1] + 1f);
                        if (y > 0)
                        {
                            v = Mathf.Min(v, targetDistance[i - padDim] + 1f);
                            if (x > 0) v = Mathf.Min(v, targetDistance[i - padDim - 1] + diag);
                            if (x < padDim - 1) v = Mathf.Min(v, targetDistance[i - padDim + 1] + diag);
                        }
                        targetDistance[i] = v;
                    }
                }
                for (int y = padDim - 1; y >= 0; y--)
                {
                    for (int x = padDim - 1; x >= 0; x--)
                    {
                        int i = y * padDim + x;
                        float v = targetDistance[i];
                        if (v <= 0f)
                            continue;
                        if (x < padDim - 1) v = Mathf.Min(v, targetDistance[i + 1] + 1f);
                        if (y < padDim - 1)
                        {
                            v = Mathf.Min(v, targetDistance[i + padDim] + 1f);
                            if (x > 0) v = Mathf.Min(v, targetDistance[i + padDim - 1] + diag);
                            if (x < padDim - 1) v = Mathf.Min(v, targetDistance[i + padDim + 1] + diag);
                        }
                        targetDistance[i] = v;
                    }
                }
            }

            float ShoreMetersFromBoundary(float distCells, float cellSpacing)
            {
                // WOD uses the cell centre's true distance from the land/water
                // boundary (half a cell for the first water or land sample), so
                // it blends into the slope immediately instead of clamping a
                // flat row of 0.25 m / 0.05 m shelves. The legacy path keeps
                // its original (distCells - 1) formula.
                float cells = distCells - (continuousShoreRamp ? 0.5f : 1f);
                return Mathf.Max(0f, cells * cellSpacing);
            }
        }

        static void CleanLandMask(bool[] water, int dim)
        {
            // Erode thin one-cell land ridges/specks before the shore-distance
            // field is built. These come from the high-frequency height noise
            // and otherwise act as false shore seeds, creating detached shelves.
            bool[] land = new bool[water.Length];
            for (int i = 0; i < water.Length; i++)
                land[i] = !water[i];

            for (int y = 1; y < dim - 1; y++)
            {
                for (int x = 1; x < dim - 1; x++)
                {
                    int i = y * dim + x;
                    if (water[i])
                        continue;

                    int neighbors = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0)
                                continue;
                            if (land[(y + dy) * dim + (x + dx)])
                                neighbors++;
                        }
                    if (neighbors < 3)
                        water[i] = true;
                }
            }
        }

        static void RemoveSmallLandComponents(bool[] water, int dim)
        {
            int count = dim * dim;
            bool[] visited = new bool[count];
            int[] stack = new int[count];
            int[] cells = new int[count];

            for (int start = 0; start < count; start++)
            {
                if (water[start] || visited[start])
                    continue;

                int head = 0;
                int cellCount = 0;
                bool touchesEdge = false;
                stack[head++] = start;
                visited[start] = true;

                while (head > 0)
                {
                    int i = stack[--head];
                    cells[cellCount++] = i;
                    int x = i % dim;
                    int y = i / dim;
                    if (x == 0 || y == 0 || x == dim - 1 || y == dim - 1)
                        touchesEdge = true;

                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int ny = y + dy;
                        if (ny < 0 || ny >= dim)
                            continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0)
                                continue;
                            int nx = x + dx;
                            if (nx < 0 || nx >= dim)
                                continue;
                            int n = ny * dim + nx;
                            if (water[n] || visited[n])
                                continue;
                            visited[n] = true;
                            stack[head++] = n;
                        }
                    }
                }

                if (!touchesEdge && cellCount <= SmallIslandMaxCells)
                {
                    for (int i = 0; i < cellCount; i++)
                        water[cells[i]] = true;
                }
            }
        }

        static float[] BuildNodeScaledGrid(SourceCache source, int mapX, int mapY,
            float terrainScale, float tileWorldSize)
        {
            int count = NodeDim * NodeDim;
            bool[] water = new bool[count];
            float[] distance = new float[count];
            float maxNodeDistance = NodeRadius * tileWorldSize;
            float threshold = BaseScaledOceanElevation +
                CoastalWaterMarginMeters / Mathf.Max(0.01f, terrainScale);

            if (ProjectNWodTerrain.Enabled)
            {
                Parallel.For(0, NodeDim, iy =>
                {
                    int dy = iy - NodeRadius;
                    float fy = 0.5f - dy;
                    int sy = 64 - dy * 128;
                    for (int ix = 0; ix < NodeDim; ix++)
                    {
                        int dx = ix - NodeRadius;
                        float fx = 0.5f + dx;
                        int sx = 64 + dx * 128;
                        float h = source.EvaluateRawScaledHeight(fx, fy, sx, sy);
                        bool isWater = h < threshold;
                        water[iy * NodeDim + ix] = isWater;
                        distance[iy * NodeDim + ix] = isWater ? maxNodeDistance : 0f;
                    }
                });
            }
            else
            {
                for (int iy = 0; iy < NodeDim; iy++)
                {
                    int dy = iy - NodeRadius;
                    float fy = 0.5f - dy;
                    int sy = 64 - dy * 128;
                    for (int ix = 0; ix < NodeDim; ix++)
                    {
                        int dx = ix - NodeRadius;
                        float fx = 0.5f + dx;
                        int sx = 64 + dx * 128;
                        float h = source.EvaluateRawScaledHeight(fx, fy, sx, sy);
                        bool isWater = h < threshold;
                        water[iy * NodeDim + ix] = isWater;
                        distance[iy * NodeDim + ix] = isWater ? maxNodeDistance : 0f;
                    }
                }
            }

            float cell = tileWorldSize;
            float diag = cell * 1.41421356f;
            for (int y = 0; y < NodeDim; y++)
                for (int x = 0; x < NodeDim; x++)
                {
                    int i = y * NodeDim + x;
                    if (distance[i] <= 0f) continue;
                    float v = distance[i];
                    if (x > 0) v = Mathf.Min(v, distance[i - 1] + cell);
                    if (y > 0)
                    {
                        v = Mathf.Min(v, distance[i - NodeDim] + cell);
                        if (x > 0) v = Mathf.Min(v, distance[i - NodeDim - 1] + diag);
                        if (x < NodeDim - 1) v = Mathf.Min(v, distance[i - NodeDim + 1] + diag);
                    }
                    distance[i] = v;
                }
            for (int y = NodeDim - 1; y >= 0; y--)
                for (int x = NodeDim - 1; x >= 0; x--)
                {
                    int i = y * NodeDim + x;
                    if (distance[i] <= 0f) continue;
                    float v = distance[i];
                    if (x < NodeDim - 1) v = Mathf.Min(v, distance[i + 1] + cell);
                    if (y < NodeDim - 1)
                    {
                        v = Mathf.Min(v, distance[i + NodeDim] + cell);
                        if (x > 0) v = Mathf.Min(v, distance[i + NodeDim - 1] + diag);
                        if (x < NodeDim - 1) v = Mathf.Min(v, distance[i + NodeDim + 1] + diag);
                    }
                    distance[i] = v;
                }

            float[] scaled = new float[count];
            for (int iy = 0; iy < NodeDim; iy++)
            {
                int dy = iy - NodeRadius;
                float nodeSouthY = mapY + dy - 0.5f;
                for (int ix = 0; ix < NodeDim; ix++)
                {
                    int dx = ix - NodeRadius;
                    float nodeX = mapX + dx - 0.5f;
                    float local = distance[iy * NodeDim + ix];
                    float coarse = ProjectNCoastDistance.IsLoaded
                        ? SampleCoarseDistance(nodeX, nodeSouthY)
                        : 0f;
                    float shore = Mathf.Max(local, coarse);

                    int climateIndex = ClimateAtPixel(mapX + dx, mapY + dy);
                    float climateBaseDepth = ProjectNBathymetry.ClimateBaseDepth(climateIndex);
                    float depth = ProjectNBathymetry.SampleDepthMeters(
                        nodeX * tileWorldSize, nodeSouthY * tileWorldSize,
                        climateBaseDepth, shore);
                    depth = Mathf.Clamp(depth, ProjectNBathymetry.ShoreStartDepth,
                        ProjectNBathymetry.MaxDepthMeters);
                    scaled[iy * NodeDim + ix] = BaseScaledOceanElevation - depth / terrainScale;
                }
            }
            return scaled;
        }

        static float SampleNodeScaled(float[] nodeScaled, int mapX, int mapY, float fx, float fy)
        {
            float gx = NodeRadius - 0.5f + fx;
            float gy = NodeRadius + 0.5f - fy;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(gx), 0, NodeDim - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(gy), 0, NodeDim - 1);
            int x1 = Mathf.Min(x0 + 1, NodeDim - 1);
            int y1 = Mathf.Min(y0 + 1, NodeDim - 1);
            float tx = Mathf.Clamp01(gx - x0);
            float ty = Mathf.Clamp01(gy - y0);
            float a = Mathf.Lerp(nodeScaled[y0 * NodeDim + x0], nodeScaled[y0 * NodeDim + x1], tx);
            float b = Mathf.Lerp(nodeScaled[y1 * NodeDim + x0], nodeScaled[y1 * NodeDim + x1], tx);
            return Mathf.Lerp(a, b, ty);
        }

        static float SampleNodeScaled(NativeArray<float> nodeScaled, int mapX, int mapY, float fx, float fy)
        {
            float gx = NodeRadius - 0.5f + fx;
            float gy = NodeRadius + 0.5f - fy;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(gx), 0, NodeDim - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(gy), 0, NodeDim - 1);
            int x1 = Mathf.Min(x0 + 1, NodeDim - 1);
            int y1 = Mathf.Min(y0 + 1, NodeDim - 1);
            float tx = Mathf.Clamp01(gx - x0);
            float ty = Mathf.Clamp01(gy - y0);
            float a = Mathf.Lerp(nodeScaled[y0 * NodeDim + x0], nodeScaled[y0 * NodeDim + x1], tx);
            float b = Mathf.Lerp(nodeScaled[y1 * NodeDim + x0], nodeScaled[y1 * NodeDim + x1], tx);
            return Mathf.Lerp(a, b, ty);
        }

        static int ClimateAtPixel(int mapX, int mapY)
        {
            DaggerfallUnity dfu = DaggerfallUnity.Instance;
            if (dfu == null || dfu.ContentReader == null || dfu.ContentReader.MapFileReader == null)
                return 0;
            mapX = Mathf.Clamp(mapX, 0, MapsFile.MaxMapPixelX - 1);
            mapY = Mathf.Clamp(mapY, 0, MapsFile.MaxMapPixelY - 1);
            return dfu.ContentReader.MapFileReader.GetClimateIndex(mapX, mapY);
        }

        float[] BuildLocalDistance(bool[] water, int padDim, int hDim)
        {
            int count = padDim * padDim;
            float[] d = new float[count];
            float cell = (MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale) / (hDim - 1);
            float diag = cell * 1.41421356f;

            for (int i = 0; i < count; i++)
                d[i] = water[i] ? 1e9f : 0f;

            // Forward chamfer pass.
            for (int y = 0; y < padDim; y++)
            {
                for (int x = 0; x < padDim; x++)
                {
                    int i = y * padDim + x;
                    float v = d[i];
                    if (v <= 0f)
                        continue;
                    if (x > 0) v = Mathf.Min(v, d[i - 1] + cell);
                    if (y > 0)
                    {
                        v = Mathf.Min(v, d[i - padDim] + cell);
                        if (x > 0) v = Mathf.Min(v, d[i - padDim - 1] + diag);
                        if (x < padDim - 1) v = Mathf.Min(v, d[i - padDim + 1] + diag);
                    }
                    d[i] = v;
                }
            }

            // Backward chamfer pass.
            for (int y = padDim - 1; y >= 0; y--)
            {
                for (int x = padDim - 1; x >= 0; x--)
                {
                    int i = y * padDim + x;
                    float v = d[i];
                    if (v <= 0f)
                        continue;
                    if (x < padDim - 1) v = Mathf.Min(v, d[i + 1] + cell);
                    if (y < padDim - 1)
                    {
                        v = Mathf.Min(v, d[i + padDim] + cell);
                        if (x > 0) v = Mathf.Min(v, d[i + padDim - 1] + diag);
                        if (x < padDim - 1) v = Mathf.Min(v, d[i + padDim + 1] + diag);
                    }
                    d[i] = v;
                }
            }

            return d;
        }

        float ResolveDistance(float[] localDistance, int idx, int padDim, int hDim,
            float globalX, float globalSouthY, float tileWorldSize, int x, int y)
        {
            float cell = tileWorldSize / (hDim - 1);
            float reliableLimit = (DistanceHalo - 1.5f) * cell;
            float blendStart = Mathf.Max(0f, reliableLimit - LocalBlendBandMeters);

            float local = Mathf.Max(0f, localDistance[idx]);
            if (!ProjectNCoastDistance.IsLoaded)
                return local;

            // Near the coast the per-tile chamfer is much more detailed than the
            // 1-cell global bake. Far offshore the local halo saturates, so the
            // global field takes over. Max() prevents the coarse land=0 cells
            // from flattening the whole shallow shelf.
            float coarse = SampleCoarseDistance(globalX, globalSouthY);
            float detail = Mathf.Max(local, coarse);

            // The local chamfer is built from a tile-local padded mask. At the
            // exact tile edge a tiny mask difference can make its distance jump
            // by hundreds of metres. Use the shared global field at the edge and
            // blend to the detailed field over a short band, so adjacent tiles
            // always agree on the seam.
            int edge = Mathf.Min(Mathf.Min(x, hDim - 1 - x), Mathf.Min(y, hDim - 1 - y));
            float edgeT = Mathf.Clamp01(edge / 8f);
            edgeT = edgeT * edgeT * (3f - 2f * edgeT);
            return Mathf.Lerp(coarse, detail, edgeT);
        }

        static float SampleCoarseDistance(float globalX, float globalSouthY)
        {
            int px = Mathf.FloorToInt(globalX);
            int py = Mathf.FloorToInt(globalSouthY);
            float fx = globalX - px;
            float fySouth = globalSouthY - py;
            float fracZ = 1f - fySouth;
            return ProjectNCoastDistance.SampleMeters(px, py, fx, fracZ);
        }

        static float ResolveTerrainScale()
        {
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.StreamingWorld != null)
                return gm.StreamingWorld.TerrainScale;
            return TerrainHelper.defaultTerrainScale;
        }

        /// <summary>
        /// Evaluates the original DefaultTerrainSampler height formula at
        /// arbitrary tile-local fractions (including a small halo outside the
        /// tile). The world mapping is continuous across tile seams.
        /// </summary>
        internal sealed class SourceCache
        {
            const int CacheRadius = 35;
            const int CacheDim = CacheRadius * 2 + 1;

            readonly int mapX;
            readonly int mapY;
            readonly int smallOriginX;
            readonly int smallOriginY;
            readonly int largeOriginX;
            readonly int largeOriginY;
            readonly byte[] smallCache = new byte[CacheDim * CacheDim];
            readonly byte[] largeCache = new byte[CacheDim * CacheDim * 25];

            public SourceCache(int mapX, int mapY)
            {
                this.mapX = mapX;
                this.mapY = mapY;

                // Snapshot the only height samples this tile's main grid, halo
                // and 65x65 node grid can touch. The old hot path called
                // MapsFile.ConvertToRelative (GameManager/PlayerGPS) and took a
                // dictionary lock on every one of ~736k subsamples per tile.
                smallOriginX = mapX - CacheRadius;
                smallOriginY = mapY - CacheRadius;
                for (int y = 0; y < CacheDim; y++)
                {
                    int py = smallOriginY + y;
                    int row = y * CacheDim;
                    for (int x = 0; x < CacheDim; x++)
                        smallCache[row + x] = WoodsData.GetHeightMapValue(smallOriginX + x, py);
                }

                largeOriginX = mapX - CacheRadius;
                largeOriginY = mapY - CacheRadius;
                for (int y = 0; y < CacheDim; y++)
                {
                    int py = largeOriginY + y;
                    for (int x = 0; x < CacheDim; x++)
                    {
                        byte[,] data = WoodsLargeData.GetLargeMapData(largeOriginX + x, py);
                        int dst = (y * CacheDim + x) * 25;
                        for (int ly = 0; ly < 5; ly++)
                            for (int lx = 0; lx < 5; lx++)
                                largeCache[dst + ly * 5 + lx] = data[lx, ly];
                    }
                }
            }

            public float EvaluateBaseRawHeight(float fx, float fy, int sx, int sy)
            {
                float baseHeight = SampleSmallBase(fx, fy);
                float noiseHeight = SampleLargeNoise(fx, fy);

                int hDimLessOne = 128;
                int noisex = mapX * hDimLessOne + sx;
                int noisey = (MapsFile.MaxMapPixelY - mapY) * hDimLessOne + sy;
                float lowFreq = TerrainHelper.GetNoise(noisex, noisey, 0.3f, 0.5f, 0.5f, 1);
                float highFreq = TerrainHelper.GetNoise(noisex, noisey, 0.9f, 0.5f, 0.5f, 1);

                return baseHeight * BaseHeightScale +
                       noiseHeight * NoiseMapScale +
                       lowFreq * highFreq * ExtraNoiseScale;
            }

            public float EvaluateRawScaledHeight(float fx, float fy, int sx, int sy)
            {
                float rawHeight = EvaluateBaseRawHeight(fx, fy, sx, sy);
                if (ProjectNWodTerrain.Enabled)
                    rawHeight = ProjectNWodTerrain.EvaluateRaw(rawHeight, mapX, mapY, fx, fy);
                return rawHeight;
            }

            float Small(int px, int py)
            {
                int lx = px - smallOriginX;
                int ly = py - smallOriginY;
                if ((uint)lx < CacheDim && (uint)ly < CacheDim)
                    return smallCache[ly * CacheDim + lx];
                return WoodsData.GetHeightMapValue(px, py);
            }

            float SampleSmallBase(float fx, float fy)
            {
                // X: tiles interpolate between mapX-1 and mapX.
                float posX = (mapX - 1) + fx;
                int px = Mathf.FloorToInt(posX);
                float tx = posX - px;

                // Y: the default sampler's four rows run north-to-south:
                // (my+1, my, my-1, my-2). Extend that pattern into the halo.
                int ny = Mathf.FloorToInt(fy);
                float ty = fy - ny;
                int r0 = mapY + 1 - ny;
                int r1 = mapY - ny;
                int r2 = mapY - 1 - ny;
                int r3 = mapY - 2 - ny;

                float x1 = TerrainHelper.CubicInterpolator(
                    Small(px - 1, r0), Small(px, r0), Small(px + 1, r0), Small(px + 2, r0), tx);
                float x2 = TerrainHelper.CubicInterpolator(
                    Small(px - 1, r1), Small(px, r1), Small(px + 1, r1), Small(px + 2, r1), tx);
                float x3 = TerrainHelper.CubicInterpolator(
                    Small(px - 1, r2), Small(px, r2), Small(px + 1, r2), Small(px + 2, r2), tx);
                float x4 = TerrainHelper.CubicInterpolator(
                    Small(px - 1, r3), Small(px, r3), Small(px + 1, r3), Small(px + 2, r3), tx);

                return TerrainHelper.CubicInterpolator(x1, x2, x3, x4, ty);
            }

            float LargeSub(int i, int j)
            {
                int bx = FloorDiv(i, 3);
                int sx = i - bx * 3;
                int by = FloorDiv(j, 3);
                int sy = j - by * 3;
                int px = (mapX - 1) + bx;
                int py = mapY - by;

                int lx = px - largeOriginX;
                int ly = py - largeOriginY;
                if ((uint)lx < CacheDim && (uint)ly < CacheDim)
                {
                    int dst = ((ly * CacheDim + lx) * 25) + (3 - sy) * 5 + (1 + sx);
                    return largeCache[dst];
                }

                byte[,] data = WoodsLargeData.GetLargeMapData(px, py);
                return data[1 + sx, 3 - sy];
            }

            static int FloorDiv(int a, int b)
            {
                int q = a / b;
                int r = a % b;
                if (r != 0 && ((r < 0) != (b < 0)))
                    q--;
                return q;
            }

            float SampleLargeNoise(float fx, float fy)
            {
                // Same 3-subsamples-per-map-pixel grid the default sampler
                // builds as lhm[0..8], extended into the halo.
                float rx = fx * 3f;
                float ry = fy * 3f;
                int ix = Mathf.FloorToInt(rx);
                int iy = Mathf.FloorToInt(ry);
                float tx = rx - ix;
                float ty = ry - iy;

                float x1 = TerrainHelper.CubicInterpolator(
                    LargeSub(ix, iy + 0), LargeSub(ix + 1, iy + 0), LargeSub(ix + 2, iy + 0), LargeSub(ix + 3, iy + 0), tx);
                float x2 = TerrainHelper.CubicInterpolator(
                    LargeSub(ix, iy + 1), LargeSub(ix + 1, iy + 1), LargeSub(ix + 2, iy + 1), LargeSub(ix + 3, iy + 1), tx);
                float x3 = TerrainHelper.CubicInterpolator(
                    LargeSub(ix, iy + 2), LargeSub(ix + 1, iy + 2), LargeSub(ix + 2, iy + 2), LargeSub(ix + 3, iy + 2), tx);
                float x4 = TerrainHelper.CubicInterpolator(
                    LargeSub(ix, iy + 3), LargeSub(ix + 1, iy + 3), LargeSub(ix + 2, iy + 3), LargeSub(ix + 3, iy + 3), tx);

                return TerrainHelper.CubicInterpolator(x1, x2, x3, x4, ty);
            }
        }

        sealed class ClimateCache
        {
            readonly int baseX;
            readonly int baseY;
            readonly float[] baseDepth = new float[9];

            public ClimateCache(int mapX, int mapY)
            {
                // Global base coordinates for this tile span [mapX-1..mapX] and
                // [mapY-1..mapY]; bilinear blending round to mapX+1/mapY+1.
                baseX = mapX - 1;
                baseY = mapY - 1;
                for (int dy = 0; dy < 3; dy++)
                {
                    for (int dx = 0; dx < 3; dx++)
                    {
                        int climate = ClimateAtPixel(baseX + dx, baseY + dy);
                        baseDepth[dy * 3 + dx] = ProjectNBathymetry.ClimateBaseDepth(climate);
                    }
                }
            }

            public float SampleBaseDepth(float globalX, float globalSouthY)
            {
                float gx = globalX;
                float gy = globalSouthY;
                int px = Mathf.FloorToInt(gx);
                int py = Mathf.FloorToInt(gy);
                float wx = gx - px;
                float wy = gy - py;

                int ix0 = Mathf.Clamp(px - baseX, 0, 2);
                int iy0 = Mathf.Clamp(py - baseY, 0, 2);
                int ix1 = Mathf.Min(ix0 + 1, 2);
                int iy1 = Mathf.Min(iy0 + 1, 2);

                float north = Mathf.Lerp(baseDepth[iy0 * 3 + ix0], baseDepth[iy0 * 3 + ix1], wx);
                float south = Mathf.Lerp(baseDepth[iy1 * 3 + ix0], baseDepth[iy1 * 3 + ix1], wx);
                return Mathf.Lerp(north, south, wy);
            }

            static int ClimateAtPixel(int mapX, int mapY)
            {
                DaggerfallUnity dfu = DaggerfallUnity.Instance;
                if (dfu == null || dfu.ContentReader == null || dfu.ContentReader.MapFileReader == null)
                    return 0;
                mapX = Mathf.Clamp(mapX, 0, MapsFile.MaxMapPixelX - 1);
                mapY = Mathf.Clamp(mapY, 0, MapsFile.MaxMapPixelY - 1);
                return dfu.ContentReader.MapFileReader.GetClimateIndex(mapX, mapY);
            }
        }
    }
}
