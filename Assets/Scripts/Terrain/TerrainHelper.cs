// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity
// Original Author: Gavin Clayton (interkarma@dfworkshop.net)
// Contributors:    
// 
// Notes:
//

using System;
using UnityEngine;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop.Utility;
using Unity.Burst;
using Unity.Jobs;
using Unity.Collections;
using System.Collections.Generic;
using DaggerfallWorkshop.Game;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Helper methods for terrain generation.
    /// </summary>
    public static class TerrainHelper
    {
        public const byte avgHeightIdx = 0;
        public const byte maxHeightIdx = 1;
        public const int rotBit = 0x40;
        public const int flipBit = 0x80;

        // Ranges and defaults for editor
        // Map pixel ranges are slightly smaller to allow for interpolation of neighbours
        public const int minMapPixelX = 3;
        public const int minMapPixelY = 3;
        public const int maxMapPixelX = 27008;
        public const int maxMapPixelY = 13504;
        public const int defaultMapPixelX = 10668;
        public const int defaultMapPixelY = 4285;
        public const float minTerrainScale = 1.0f;
        public const float maxTerrainScale = 10.0f;
        public const float defaultTerrainScale = 1.5f;
        public static PlayerGPS LocalPlayerGPS = GameManager.Instance.PlayerGPS;

        public struct LocationBlendInfo
        {
            public float TargetHeight;
            public Rect Rect;
            public float BlendMargin;
        }

        public struct NeighbourBlend
        {
            public bool Active;
            public byte Side;
            public byte Side2;
            public float TargetHeight;
            public float BlendMargin;
            public float OrthMin;
            public float OrthMax;
            public float OrthMin2;
            public float OrthMax2;
        }

        static readonly Dictionary<int, LocationBlendInfo> locationBlendCache = new Dictionary<int, LocationBlendInfo>();

        public static void ClearLocationBlendCache()
        {
            locationBlendCache.Clear();
        }

        public static void CacheLocationBlend(MapPixelData mapPixel)
        {
            if (!mapPixel.hasLocation)
                return;

            int key = mapPixel.mapPixelX + mapPixel.mapPixelY * MapsFile.MaxMapPixelX;
            float blendSamples = 24f;
            DFRegion.LocationTypes locationType = (DFRegion.LocationTypes)mapPixel.LocationType;
            if (mapPixel.isPortLocation)
                blendSamples = 16f; // WOD ports use a much tighter apron than inland cities.
            else if (locationType == DFRegion.LocationTypes.TownCity)
                blendSamples = 64f;
            else if (locationType == DFRegion.LocationTypes.TownVillage || locationType == DFRegion.LocationTypes.TownHamlet)
                blendSamples = 40f;
            int hDim = DaggerfallUnity.Instance.TerrainSampler.HeightmapDimension;
            locationBlendCache[key] = new LocationBlendInfo
            {
                TargetHeight = mapPixel.averageHeight,
                Rect = mapPixel.locationRect,
                BlendMargin = blendSamples / Mathf.Max(1, hDim - 1),
            };
        }

        static bool TryGetLocationBlend(int mapPixelX, int mapPixelY, out LocationBlendInfo info)
        {
            int key = mapPixelX + mapPixelY * MapsFile.MaxMapPixelX;
            return locationBlendCache.TryGetValue(key, out info);
        }

        static NeighbourBlend MakeNeighbourBlend(int cityX, int cityY, byte side)
        {
            NeighbourBlend blend = new NeighbourBlend();
            LocationBlendInfo info;
            if (!TryGetLocationBlend(cityX, cityY, out info))
                return blend;

            float edgeMin, edgeMax;
            if (side == 0 || side == 1)
            {
                edgeMin = Mathf.Clamp01(info.Rect.yMin / MapsFile.WorldMapTileDim);
                edgeMax = Mathf.Clamp01(info.Rect.yMax / MapsFile.WorldMapTileDim);
            }
            else
            {
                edgeMin = Mathf.Clamp01(info.Rect.xMin / MapsFile.WorldMapTileDim);
                edgeMax = Mathf.Clamp01(info.Rect.xMax / MapsFile.WorldMapTileDim);
            }

            blend.Active = edgeMax > edgeMin;
            blend.Side = side;
            blend.Side2 = 255;
            blend.TargetHeight = info.TargetHeight;
            blend.BlendMargin = info.BlendMargin;
            blend.OrthMin = edgeMin;
            blend.OrthMax = edgeMax;
            return blend;
        }

        static NeighbourBlend GetDiagonalNeighbourBlend(int cityX, int cityY, byte sideA, byte sideB)
        {
            LocationBlendInfo info;
            if (!TryGetLocationBlend(cityX, cityY, out info))
                return new NeighbourBlend();

            // Only blend diagonal corners for locations that fill the tile.
            if (info.Rect.xMin > 0 || info.Rect.xMax < MapsFile.WorldMapTileDim ||
                info.Rect.yMin > 0 || info.Rect.yMax < MapsFile.WorldMapTileDim)
                return new NeighbourBlend();

            NeighbourBlend blend = new NeighbourBlend();
            blend.Active = true;
            blend.Side = sideA;
            blend.Side2 = sideB;
            blend.TargetHeight = info.TargetHeight;
            blend.BlendMargin = info.BlendMargin;
            blend.OrthMin = 0f;
            blend.OrthMax = 1f;
            blend.OrthMin2 = 0f;
            blend.OrthMax2 = 1f;
            return blend;
        }

        static NeighbourBlend GetWestNeighbourBlend(int mapPixelX, int mapPixelY)
        {
            LocationBlendInfo info;
            if (!TryGetLocationBlend(mapPixelX - 1, mapPixelY, out info) ||
                info.Rect.xMax < MapsFile.WorldMapTileDim)
                return new NeighbourBlend();
            return MakeNeighbourBlend(mapPixelX - 1, mapPixelY, 0);
        }

        static NeighbourBlend GetEastNeighbourBlend(int mapPixelX, int mapPixelY)
        {
            LocationBlendInfo info;
            if (!TryGetLocationBlend(mapPixelX + 1, mapPixelY, out info) ||
                info.Rect.xMin > 0)
                return new NeighbourBlend();
            return MakeNeighbourBlend(mapPixelX + 1, mapPixelY, 1);
        }

        static NeighbourBlend GetNorthNeighbourBlend(int mapPixelX, int mapPixelY)
        {
            LocationBlendInfo info;
            if (!TryGetLocationBlend(mapPixelX, mapPixelY - 1, out info) ||
                info.Rect.yMax < MapsFile.WorldMapTileDim)
                return new NeighbourBlend();
            return MakeNeighbourBlend(mapPixelX, mapPixelY - 1, 2);
        }

        static NeighbourBlend GetSouthNeighbourBlend(int mapPixelX, int mapPixelY)
        {
            LocationBlendInfo info;
            if (!TryGetLocationBlend(mapPixelX, mapPixelY + 1, out info) ||
                info.Rect.yMin > 0)
                return new NeighbourBlend();
            return MakeNeighbourBlend(mapPixelX, mapPixelY + 1, 3);
        }

        /// <summary>
        /// Gets the Terrain name for a given map pixel
        /// </summary>
        public static string GetTerrainName(int mapPixelX, int mapPixelY)
        {
            return string.Format("DaggerfallTerrain [{0},{1}]", mapPixelX, mapPixelY);
        }

        // Allow mods to set extra blend space around locations for placing content, specifed in # of tiles
        public delegate int AdditionalLocationBlendSpace(DFRegion.LocationTypes locationType);
        public static AdditionalLocationBlendSpace ExtraBlendSpace = (locationType) => { return 0; };

        /// <summary>
        /// Gets map pixel data for any location in nearby tiles.
        /// TODO: check if this method is needed outside the closest 9 tiles, in that case
        /// make another one that can actually get any pixel in the world.
        /// </summary>
        public static MapPixelData GetMapPixelData(int mapPixelX, int mapPixelY)
        {
            // Read general data from world maps
            int worldHeight = (int)WoodsData.GetHeightMapValue(mapPixelX, mapPixelY);
            int worldClimate = ClimateData.GetClimateValue(mapPixelX, mapPixelY);
            int worldPolitic = PoliticData.GetPoliticValue(mapPixelX, mapPixelY);

            // Get location if present
            ulong id = 0;
            int regionIndex = -1, mapIndex = -1, tileIndex = -1;
            string locationName = string.Empty;
            bool isPortLocation = false;
            MapSummary mapSummary = new MapSummary();
            bool hasLocation = WorldMaps.HasLocation(mapPixelX, mapPixelY, out mapSummary);
            if (hasLocation)
            {
                id = mapSummary.ID;
                regionIndex = mapSummary.RegionIndex;
                tileIndex = mapSummary.TileIndex;
                mapIndex = mapSummary.MapIndex;
                DFLocation location = WorldMaps.GetLocation(WorldMaps.GetRelativeTile(mapPixelX, mapPixelY), mapIndex);
                if (location.Loaded)
                {
                    locationName = location.Name;
                    isPortLocation = location.Exterior.ExteriorData.PortTownAndUnknown != 0 &&
                                     IsCoastalMapPixel(mapPixelX, mapPixelY);
                    #if PROJECTN_DEBUG_LOCATIONS
                    Debug.LogFormat("[LocDebug] terrain {0},{1} -> {2} loaded={3} type={4} size={5}x{6}", mapPixelX, mapPixelY, location.Name, location.Loaded, location.MapTableData.LocationType, location.Exterior.ExteriorData.Width, location.Exterior.ExteriorData.Height);
                    #endif
                }
                else
                {
                    // Marker-only placeholder: keep the travel-map marker but
                    // do not create a terrain location for it.
                    #if PROJECTN_DEBUG_LOCATIONS
                    Debug.LogFormat("[LocDebug] terrain {0},{1} -> placeholder index {2} loaded=False", mapPixelX, mapPixelY, mapIndex);
                    #endif
                    hasLocation = false;
                    id = 0;
                    mapIndex = -1;
                    tileIndex = -1;
                    locationName = string.Empty;
                }
            }

            // Create map pixel data
            MapPixelData mapPixel = new MapPixelData()
            {
                inWorld = true,
                mapPixelX = mapPixelX,
                mapPixelY = mapPixelY,
                worldHeight = worldHeight,
                worldClimate = worldClimate,
                worldPolitic = worldPolitic,
                hasLocation = hasLocation,
                mapRegionIndex = regionIndex,
                mapLocationIndex = mapIndex,
                locationID = id,
                locationName = locationName,
                LocationType = hasLocation ? mapSummary.LocationType : DFRegion.LocationTypes.None,
                isPortLocation = hasLocation && isPortLocation
            };

            return mapPixel;
        }

        // A port-flagged city only uses WOD port-waterline shaping when its map
        // pixel actually borders a coastal/ocean pixel. An inland port-flagged
        // city keeps the normal city target instead of being flattened into a
        // low pit around its surroundings.
        static bool IsCoastalMapPixel(int mapPixelX, int mapPixelY)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;
                    int x = mapPixelX + dx;
                    int y = mapPixelY + dy;
                    if (x < 0 || y < 0 || x >= MapsFile.WorldWidth || y >= MapsFile.WorldHeight)
                        continue;
                    if (ClimateData.GetClimateValue(x, y) == (int)MapsFile.Climates.Ocean)
                        return true;
                }
            }
            return false;
        }

        // Determines tile origin of location inside terrain area.
        // This is not always centred precisely but rather seems to follow some other
        // logic/formula for locations of certain RMB dimensions (e.g. 1x1).
        // Unknown if there are more exceptions or if a specific formula is needed.
        // This method will be used in the interim pending further research.
        public static DFPosition GetLocationTerrainTileOrigin(DFLocation location)
        {
            // Get map width and height
            int width = location.Exterior.ExteriorData.Width;
            int height = location.Exterior.ExteriorData.Height;

            // Centring works nearly all the time
            DFPosition result = new DFPosition();
            result.X = (RMBLayout.RMBTilesPerTerrain - width * RMBLayout.RMBTilesPerBlock) / 2;
            result.Y = (RMBLayout.RMBTilesPerTerrain - height * RMBLayout.RMBTilesPerBlock) / 2;

            // Handle custom 1x1 location position
            if (location.HasCustomLocationPosition())
            {
                result.X = 72;
                result.Y = 55;
            }
            return result;
        }

        // Set location tilemap data
        public static void SetLocationTiles(ref MapPixelData mapPixel)
        {
            // Get location
            DaggerfallUnity dfUnity = DaggerfallUnity.Instance;
            DFLocation location = WorldMaps.GetLocation(WorldMaps.GetRelativeTile(mapPixel.mapPixelX, mapPixel.mapPixelY), mapPixel.mapLocationIndex);

            // Position tiles inside terrain area
            DFPosition tilePos = TerrainHelper.GetLocationTerrainTileOrigin(location);

            // Full 8x8 locations have "terrain blend space" around walls to smooth down random terrain towards flat area.
            // This is indicated by texture index > 55 (ground texture range is 0-55), larger values indicate blend space.
            // We need to know rect of actual city area so we can use blend space outside walls.
            int xmin = int.MaxValue, ymin = int.MaxValue;
            int xmax = 0, ymax = 0;

            // Use the location building cache so terrain setup does not
            // re-deserialise every RMB JSON on the tile-entry frame.
            DFBlock[] locationBlocks = RMBLayout.GetLocationBuildingData(location);
            int locationWidth = location.Exterior.ExteriorData.Width;

            // Iterate blocks of this location
            for (int blockY = 0; blockY < location.Exterior.ExteriorData.Height; blockY++)
            {
                for (int blockX = 0; blockX < location.Exterior.ExteriorData.Width; blockX++)
                {
                    // Get block data
                    int blockIndex = blockY * locationWidth + blockX;
                    if (locationBlocks == null || blockIndex >= locationBlocks.Length)
                        continue;
                    DFBlock block = locationBlocks[blockIndex];

                    // Copy ground tile info
                    for (int tileY = 0; tileY < RMBLayout.RMBTilesPerBlock; tileY++)
                    {
                        for (int tileX = 0; tileX < RMBLayout.RMBTilesPerBlock; tileX++)
                        {
                            DFBlock.RmbGroundTiles tile = block.RmbBlock.FldHeader.GroundData.GroundTiles[tileX, (RMBLayout.RMBTilesPerBlock - 1) - tileY];
                            int xpos = tilePos.X + blockX * RMBLayout.RMBTilesPerBlock + tileX;
                            int ypos = tilePos.Y + blockY * RMBLayout.RMBTilesPerBlock + tileY;

                            if (tile.TextureRecord < 67)
                            {
                                // Track interior bounds of location tiled area
                                if (xpos < xmin) xmin = xpos;
                                if (xpos > xmax) xmax = xpos;
                                if (ypos < ymin) ymin = ypos;
                                if (ypos > ymax) ymax = ypos;

                                // Only copy real ground tiles (records 0-55) into the terrain tilemap.
                                // Records 56-66 are blend/boundary markers and have no valid terrain tile
                                // texture; writing them produces invalid tilemap indices.
                                if (tile.TextureRecord < 56)
                                    mapPixel.tilemapData[JobA.Idx(xpos, ypos, MapsFile.WorldMapTileDim)] = tile.TileBitfield == 0 ? byte.MaxValue : tile.TileBitfield;
                            }
                        }
                    }
                }
            }

            // Update location rect with extra clearance
            int extraClearance = location.MapTableData.LocationType == DFRegion.LocationTypes.TownCity ? 3 : 2;
            Rect locationRect = new Rect();
            locationRect.xMin = xmin - extraClearance;
            locationRect.xMax = xmax + extraClearance;
            locationRect.yMin = ymin - extraClearance;
            locationRect.yMax = ymax + extraClearance;
            mapPixel.locationRect = locationRect;
            #if PROJECTN_DEBUG_LOCATIONS
            Debug.LogFormat("[LocDebug] location rect {0},{1} to {2},{3} for {4}", locationRect.xMin, locationRect.yMin, locationRect.xMax, locationRect.yMax, location.Name);
            #endif
        }

        #region Terrain Jobs - Schedulers

        [BurstCompile]
        struct BlendNeighbourLocationTerrainJob : IJob
        {
            public NativeArray<float> heightmapData;
            public int hDim;
            public NeighbourBlend west;
            public NeighbourBlend east;
            public NeighbourBlend north;
            public NeighbourBlend south;
            public NeighbourBlend northWest;
            public NeighbourBlend northEast;
            public NeighbourBlend southWest;
            public NeighbourBlend southEast;

            public void Execute()
            {
                float inv = 1f / (hDim - 1f);
                for (int y = 0; y < hDim; y++)
                {
                    float v = y * inv;
                    for (int x = 0; x < hDim; x++)
                    {
                        float u = x * inv;
                        int idx = JobA.Idx(y, x, hDim);
                        float height = heightmapData[idx];
                        height = Apply(height, u, v, west);
                        height = Apply(height, u, v, east);
                        height = Apply(height, u, v, north);
                        height = Apply(height, u, v, south);
                        height = Apply(height, u, v, northWest);
                        height = Apply(height, u, v, northEast);
                        height = Apply(height, u, v, southWest);
                        height = Apply(height, u, v, southEast);
                        heightmapData[idx] = height;
                    }
                }
            }

            float Apply(float height, float u, float v, NeighbourBlend blend)
            {
                if (!blend.Active)
                    return height;

                if (blend.Side2 != 255)
                {
                    // Diagonal neighbours only meet at a corner. Blend a small
                    // corner patch, not the full two sides facing the city.
                    bool east = blend.Side == 1 || blend.Side2 == 1;
                    bool north = blend.Side == 2 || blend.Side2 == 2;
                    float cornerU = east ? 1f : 0f;
                    float cornerV = north ? 1f : 0f;
                    float du = Mathf.Abs(u - cornerU);
                    float dv = Mathf.Abs(v - cornerV);
                    float d = Mathf.Max(du, dv);
                    float margin = blend.BlendMargin;
                    if (margin <= 0f)
                        return height;
                    if (d < margin)
                    {
                        float t = SmootherStep01(d / margin);
                        height = blend.TargetHeight + (height - blend.TargetHeight) * t;
                    }
                    return height;
                }

                return ApplySide(height, u, v, blend);
            }

            float ApplySide(float height, float u, float v, NeighbourBlend blend)
            {
                byte side = blend.Side;
                float orthMin = blend.OrthMin;
                float orthMax = blend.OrthMax;
                float targetHeight = blend.TargetHeight;
                float margin = blend.BlendMargin;
                if (margin <= 0f)
                    return height;
                float d;
                float orth;
                switch (side)
                {
                    case 0: d = u; orth = v; break;       // city west of this tile
                    case 1: d = 1f - u; orth = v; break;  // city east of this tile
                    case 2: d = 1f - v; orth = u; break; // city north of this tile
                    default: d = v; orth = u; break;      // city south of this tile
                }

                if (d >= margin)
                    return height;

                // Match the horizontal/vertical falloff on the location tile's own
                // edge. Locations that touch one tile edge but not the perpendicular
                // edges still blend outside their footprint on the location tile;
                // without the same falloff here the two heightmaps mismatch along
                // the seam and create visible terrain gaps.
                float orthStrength;
                if (orth < orthMin)
                    orthStrength = orthMin > 0f ? SmootherStep01(orth / orthMin) : 1f;
                else if (orth > orthMax)
                    orthStrength = orthMax < 1f ? SmootherStep01((1f - orth) / (1f - orthMax)) : 1f;
                else
                    orthStrength = 1f;
                orthStrength = Mathf.Clamp01(orthStrength);

                float t = SmootherStep01(d / margin);
                float weight = (1f - t) * orthStrength;
                return height + (targetHeight - height) * weight;
            }
        }

        public static JobHandle ScheduleCalcAvgMaxHeightJob(ref MapPixelData mapPixel, JobHandle dependencies)
        {
            ITerrainSampler sampler = DaggerfallUnity.Instance.TerrainSampler;
            int hDim = sampler.HeightmapDimension;
            bool useRobustLocationTarget = mapPixel.hasLocation && ProjectNWodTerrain.Enabled &&
                                           sampler is ProjectNTerrainSampler && hDim > 1;
            NativeArray<float> robustScratch = default(NativeArray<float>);
            if (useRobustLocationTarget)
            {
                robustScratch = new NativeArray<float>(hDim * hDim, Allocator.Persistent,
                    NativeArrayOptions.UninitializedMemory);
                if (mapPixel.nativeArrayList == null)
                    mapPixel.nativeArrayList = new List<IDisposable>();
                mapPixel.nativeArrayList.Add(robustScratch);
            }

            CalcAvgMaxHeightJob calcAvgMaxHeightJob = new CalcAvgMaxHeightJob()
            {
                heightmapData = mapPixel.heightmapData,
                avgMaxHeight = mapPixel.avgMaxHeight,
                robustScratch = robustScratch,
                hDim = hDim,
                locationRect = mapPixel.locationRect,
                useRobustLocationTarget = useRobustLocationTarget,
                waterThreshold = mapPixel.hasOceanBathymetry
                    ? mapPixel.oceanWaterThreshold
                    : DaggerfallUnity.Instance.TerrainSampler.OceanElevation / DaggerfallUnity.Instance.TerrainSampler.MaxTerrainHeight,
            };
            return calcAvgMaxHeightJob.Schedule(dependencies);
        }

        public static JobHandle ScheduleBlendLocationTerrainJob(ref MapPixelData mapPixel, JobHandle dependencies)
        {
            ITerrainSampler sampler = DaggerfallUnity.Instance.TerrainSampler;
            bool usePortTarget = mapPixel.isPortLocation && ProjectNWodTerrain.Enabled && sampler is ProjectNTerrainSampler;
            BlendLocationTerrainJob blendLocationTerrainJob = new BlendLocationTerrainJob()
            {
                heightmapData = mapPixel.heightmapData,
                avgMaxHeight = mapPixel.avgMaxHeight,
                hDim = sampler.HeightmapDimension,
                locationRect = mapPixel.locationRect,
                usePortTarget = usePortTarget,
                portTargetHeight = usePortTarget ? ProjectNTerrainSampler.PortLocationTargetNormalized(sampler) : 0f,
                portMaxDrop = usePortTarget ? ProjectNTerrainSampler.PortLocationMaxDropNormalized(sampler) : 0f,
            };
            int extraBlendSpace = ExtraBlendSpace(mapPixel.LocationType);
            if (extraBlendSpace > 0)
            {
                blendLocationTerrainJob.locationRect.xMin -= extraBlendSpace;
                blendLocationTerrainJob.locationRect.xMax += extraBlendSpace;
                blendLocationTerrainJob.locationRect.yMin -= extraBlendSpace;
                blendLocationTerrainJob.locationRect.yMax += extraBlendSpace;
            }
            return blendLocationTerrainJob.Schedule(dependencies);
        }

        static bool OwnLocationTouchesSide(Rect rect, byte side)
        {
            const float tileDim = MapsFile.WorldMapTileDim;
            switch (side)
            {
                // Match BlendNeighbourLocationTerrainJob blend-space axes:
                // side 0/3 blend at u/v = 0, side 1/2 blend at u/v = 1.
                case 0: return rect.xMin <= 0f;            // west edge
                case 1: return rect.xMax >= tileDim;       // east edge
                case 2: return rect.yMax >= tileDim;       // north edge (v = 1)
                default: return rect.yMin <= 0f;           // south edge (v = 0)
            }
        }

        // A location's own plateau always owns the side it touches. Only blend a
        // location tile toward an adjacent location on sides outside its own
        // footprint (e.g. a small generated 1x1 location next to a full-tile city).
        static NeighbourBlend MaskBlendByOwnLocation(NeighbourBlend blend, Rect ownRect, byte sideA, byte sideB)
        {
            if (!blend.Active)
                return blend;
            if (OwnLocationTouchesSide(ownRect, sideA) ||
                (sideB != 255 && OwnLocationTouchesSide(ownRect, sideB)))
            {
                blend.Active = false;
            }
            return blend;
        }

        public static bool HasNeighbourBlendForTile(int mapPixelX, int mapPixelY)
        {
            int x = mapPixelX;
            int y = mapPixelY;
            NeighbourBlend west = GetWestNeighbourBlend(x, y);
            NeighbourBlend east = GetEastNeighbourBlend(x, y);
            NeighbourBlend north = GetNorthNeighbourBlend(x, y);
            NeighbourBlend south = GetSouthNeighbourBlend(x, y);
            NeighbourBlend northWest = GetDiagonalNeighbourBlend(x - 1, y - 1, 0, 2);
            NeighbourBlend northEast = GetDiagonalNeighbourBlend(x + 1, y - 1, 1, 2);
            NeighbourBlend southWest = GetDiagonalNeighbourBlend(x - 1, y + 1, 0, 3);
            NeighbourBlend southEast = GetDiagonalNeighbourBlend(x + 1, y + 1, 1, 3);

            LocationBlendInfo own;
            if (TryGetLocationBlend(x, y, out own))
            {
                west = MaskBlendByOwnLocation(west, own.Rect, 0, 255);
                east = MaskBlendByOwnLocation(east, own.Rect, 1, 255);
                north = MaskBlendByOwnLocation(north, own.Rect, 2, 255);
                south = MaskBlendByOwnLocation(south, own.Rect, 3, 255);
                northWest = MaskBlendByOwnLocation(northWest, own.Rect, 0, 2);
                northEast = MaskBlendByOwnLocation(northEast, own.Rect, 1, 2);
                southWest = MaskBlendByOwnLocation(southWest, own.Rect, 0, 3);
                southEast = MaskBlendByOwnLocation(southEast, own.Rect, 1, 3);
            }

            return west.Active || east.Active || north.Active || south.Active ||
                   northWest.Active || northEast.Active || southWest.Active || southEast.Active;
        }

        public static JobHandle ScheduleBlendNeighbourLocationTerrainJob(ref MapPixelData mapPixel, JobHandle dependencies)
        {
            int x = mapPixel.mapPixelX;
            int y = mapPixel.mapPixelY;
            NeighbourBlend west = GetWestNeighbourBlend(x, y);
            NeighbourBlend east = GetEastNeighbourBlend(x, y);
            NeighbourBlend north = GetNorthNeighbourBlend(x, y);
            NeighbourBlend south = GetSouthNeighbourBlend(x, y);
            NeighbourBlend northWest = GetDiagonalNeighbourBlend(x - 1, y - 1, 0, 2);
            NeighbourBlend northEast = GetDiagonalNeighbourBlend(x + 1, y - 1, 1, 2);
            NeighbourBlend southWest = GetDiagonalNeighbourBlend(x - 1, y + 1, 0, 3);
            NeighbourBlend southEast = GetDiagonalNeighbourBlend(x + 1, y + 1, 1, 3);

            if (mapPixel.hasLocation)
            {
                Rect ownRect = mapPixel.locationRect;
                west = MaskBlendByOwnLocation(west, ownRect, 0, 255);
                east = MaskBlendByOwnLocation(east, ownRect, 1, 255);
                north = MaskBlendByOwnLocation(north, ownRect, 2, 255);
                south = MaskBlendByOwnLocation(south, ownRect, 3, 255);
                northWest = MaskBlendByOwnLocation(northWest, ownRect, 0, 2);
                northEast = MaskBlendByOwnLocation(northEast, ownRect, 1, 2);
                southWest = MaskBlendByOwnLocation(southWest, ownRect, 0, 3);
                southEast = MaskBlendByOwnLocation(southEast, ownRect, 1, 3);
            }

            if (!west.Active && !east.Active && !north.Active && !south.Active &&
                !northWest.Active && !northEast.Active && !southWest.Active && !southEast.Active)
                return dependencies;

            int hDim = DaggerfallUnity.Instance.TerrainSampler.HeightmapDimension;
            if (hDim < 2)
                return dependencies;

            BlendNeighbourLocationTerrainJob job = new BlendNeighbourLocationTerrainJob()
            {
                heightmapData = mapPixel.heightmapData,
                hDim = hDim,
                west = west,
                east = east,
                north = north,
                south = south,
                northWest = northWest,
                northEast = northEast,
                southWest = southWest,
                southEast = southEast,
            };
            return job.Schedule(dependencies);
        }

        public static JobHandle ScheduleUpdateTileMapDataJob(ref MapPixelData mapPixel, JobHandle dependencies)
        {
            int tilemapDim = MapsFile.WorldMapTileDim;
            bool convertWater = DaggerfallUnity.Instance.TerrainTexturing.ConvertWaterTiles();
            UpdateTileMapDataJob updateTileMapDataJob = new UpdateTileMapDataJob()
            {
                tilemapData = mapPixel.tilemapData,
                tileMap = mapPixel.tileMap,
                tDim = tilemapDim,
                convertWater = convertWater,
            };
            return updateTileMapDataJob.Schedule(tilemapDim * tilemapDim, 64, dependencies);
        }

        #endregion

        #region Terrain Jobs

        // Calculates average and maximum heights of terrain data. For WOD
        // location tiles it also computes a robust median over land samples
        // inside the location footprint, so a nearby mountain peak cannot pull
        // the flattened city height up.
        [Unity.Burst.BurstCompile]
        struct CalcAvgMaxHeightJob : IJob
        {
            [ReadOnly]
            public NativeArray<float> heightmapData;

            public NativeArray<float> avgMaxHeight;
            public NativeArray<float> robustScratch;
            public int hDim;
            public Rect locationRect;
            public bool useRobustLocationTarget;
            public float waterThreshold;

            public void Execute()
            {
                float sum = 0f;
                int count = 0;
                for (int i = 0; i < heightmapData.Length; i++)
                {
                    float height = heightmapData[i];
                    if (height <= waterThreshold)
                        continue;
                    sum += height;
                    count++;
                    if (height > avgMaxHeight[maxHeightIdx])
                        avgMaxHeight[maxHeightIdx] = height;
                }
                float tileAverage = count > 0 ? sum / count : waterThreshold;
                avgMaxHeight[avgHeightIdx] = tileAverage;

                if (!useRobustLocationTarget || !robustScratch.IsCreated || hDim < 2)
                    return;

                float xMin = locationRect.xMin / MapsFile.WorldMapTileDim;
                float xMax = locationRect.xMax / MapsFile.WorldMapTileDim;
                float yMin = locationRect.yMin / MapsFile.WorldMapTileDim;
                float yMax = locationRect.yMax / MapsFile.WorldMapTileDim;
                float inv = 1f / (hDim - 1f);
                int sampleCount = 0;
                for (int y = 0; y < hDim; y++)
                {
                    float v = y * inv;
                    if (v < yMin || v > yMax)
                        continue;
                    for (int x = 0; x < hDim; x++)
                    {
                        float u = x * inv;
                        if (u < xMin || u > xMax)
                            continue;
                        float height = heightmapData[JobA.Idx(y, x, hDim)];
                        if (height <= waterThreshold)
                            continue;
                        robustScratch[sampleCount++] = height;
                    }
                }

                if (sampleCount > 0)
                {
                    float lower = QuickSelect(robustScratch, sampleCount, (sampleCount - 1) / 2);
                    float upper = QuickSelect(robustScratch, sampleCount, sampleCount / 2);
                    avgMaxHeight[avgHeightIdx] = (lower + upper) * 0.5f;
                }
            }

            static float QuickSelect(NativeArray<float> values, int count, int k)
            {
                int left = 0;
                int right = count - 1;
                while (left < right)
                {
                    float pivot = values[(left + right) >> 1];
                    int i = left;
                    int j = right;
                    while (i <= j)
                    {
                        while (values[i] < pivot)
                            i++;
                        while (values[j] > pivot)
                            j--;
                        if (i <= j)
                        {
                            float tmp = values[i];
                            values[i] = values[j];
                            values[j] = tmp;
                            i++;
                            j--;
                        }
                    }
                    if (k <= j)
                        right = j;
                    else if (k >= i)
                        left = i;
                    else
                        break;
                }
                return values[k];
            }
        }

        // Flattens location terrain and blends with surrounding terrain
        [Unity.Burst.BurstCompile]
        struct BlendLocationTerrainJob : IJob
        {
            public NativeArray<float> heightmapData;
            [ReadOnly]
            public NativeArray<float> avgMaxHeight;

            public int hDim;
            public Rect locationRect;
            public bool usePortTarget;
            public float portTargetHeight;
            public float portMaxDrop;

            public void Execute()
            {
                // Convert from rect in tilemap space to interior corners in 0-1 range
                float xMin = locationRect.xMin / MapsFile.WorldMapTileDim;
                float xMax = locationRect.xMax / MapsFile.WorldMapTileDim;
                float yMin = locationRect.yMin / MapsFile.WorldMapTileDim;
                float yMax = locationRect.yMax / MapsFile.WorldMapTileDim;

                // Scale values for converting blend space into 0-1 range
                float leftScale = 1 / xMin;
                float rightScale = 1 / (1 - xMax);
                float topScale = 1 / yMin;
                float bottomScale = 1 / (1 - yMax);

                // Flatten location area and blend with surrounding heights
                float strength = 0;
                float naturalTargetHeight = avgMaxHeight[avgHeightIdx];
                float targetHeight = usePortTarget
                    ? Mathf.Max(portTargetHeight, naturalTargetHeight - portMaxDrop)
                    : naturalTargetHeight;
                for (int y = 0; y < hDim; y++)
                {
                    float v = (float)y / (float)(hDim - 1);
                    bool insideY = (v >= yMin && v <= yMax);

                    for (int x = 0; x < hDim; x++)
                    {
                        float u = (float)x / (float)(hDim - 1);
                        bool insideX = (u >= xMin && u <= xMax);


                        if (insideX || insideY)
                        {
                            if (insideY && u <= xMin)
                                strength = SmootherStep01(u * leftScale);
                            else if (insideY && u >= xMax)
                                strength = SmootherStep01((1 - u) * rightScale);
                            else if (insideX && v <= yMin)
                                strength = SmootherStep01(v * topScale);
                            else if (insideX && v >= yMax)
                                strength = SmootherStep01((1 - v) * bottomScale);
                        }
                        else
                        {
                            // Outside the rect on both axes: use a radial falloff
                            // in blend-width units. The old product of two edge
                            // weights pinched the corner into a ridge/crease.
                            float ux = 0f, uy = 0f;
                            if (u < xMin) ux = (xMin - u) * leftScale;
                            else if (u > xMax) ux = (u - xMax) * rightScale;
                            if (v < yMin) uy = (yMin - v) * topScale;
                            else if (v > yMax) uy = (v - yMax) * bottomScale;
                            float radial = Mathf.Sqrt(ux * ux + uy * uy);
                            strength = SmootherStep01(1f - Mathf.Clamp01(radial));
                        }

                        int idx = JobA.Idx(y, x, hDim);
                        float height = heightmapData[idx];
                        if (insideX && insideY)
                            height = targetHeight;
                        else
                            height = Mathf.Lerp(height, targetHeight, strength);

                        heightmapData[idx] = height;
                    }
                }
            }

        }

        // Converts tileMap data to color array for use by shader
        [Unity.Burst.BurstCompile]
        struct UpdateTileMapDataJob : IJobParallelFor
        {
            [ReadOnly]
            public NativeArray<byte> tilemapData;
            [WriteOnly]
            public NativeArray<Color32> tileMap;

            public int tDim;
            public bool convertWater;

            public void Execute(int index)
            {
                int x = JobA.Row(index, tDim);
                int y = JobA.Col(index, tDim);

                // Assign tile data to tilemap
                Color32 tileColor = new Color32(0, 0, 0, 0);

                // Get sample tile data
                byte tile = tilemapData[JobA.Idx(x, y, tDim)];

                // Convert from [flip,rotate,6bit-record] => [6bit-record,flip,rotate]
                int record;
                if (convertWater && tile == byte.MaxValue)
                {   // Zeros are converted to FF so assign tiles doesn't overwrite location tiles, convert back.
                    record = 0;
                }
                else
                {
                    record = tile * 4;
                    if ((tile & rotBit) != 0) record += 1;
                    if ((tile & flipBit) != 0) record += 2;
                }

                // Assign to tileMap
                tileColor.r = tileColor.a = (byte)record;
                tileMap[y * tDim + x] = tileColor;
            }
        }

        #endregion

        /// <summary>
        /// Terrain interpolation causes Daggerfall's square coastline to become nicely raised and curvy.
        /// A side effect of this is that underwater climate areas are raised above sea-level.
        /// This function dilates coastal land climate into nearby ocean to hide this issue.
        /// Intended to be called once at startup. Modifies runtime copy of CLIMATE.PAK buffer.
        /// </summary>
        public static void DilateCoastalClimate(ContentReader contentReader, int passes)
        {
            //System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            //long startTime = stopwatch.ElapsedMilliseconds;

            for (int pass = 0; pass < passes; pass++)
            {
                // Get clone of in-memory climate array
                int[,] climateArray = ClimateData.Climate;

                // if (pass == 0)
                //     climateArray = ClimateData.Climate;
                // else climateArray = ClimateData.ClimateModified;

                // Dilate coastal areas
                for (int y = 0; y < MapsFile.WorldHeight; y++)
                {
                    for (int x = 0; x < MapsFile.WorldWidth; x++)
                    {   
                        // Transfer climate of this pixel to any ocean pixel in Moore neighbourhood
                        TransferLandToOcean(ref climateArray, x, y, x - 1, y - 1);
                        TransferLandToOcean(ref climateArray, x, y, x, y - 1);
                        TransferLandToOcean(ref climateArray, x, y, x + 1, y - 1);
                        TransferLandToOcean(ref climateArray, x, y, x - 1, y);
                        TransferLandToOcean(ref climateArray, x, y, x + 1, y);
                        TransferLandToOcean(ref climateArray, x, y, x - 1, y + 1);
                        TransferLandToOcean(ref climateArray, x, y, x, y + 1);
                        TransferLandToOcean(ref climateArray, x, y, x + 1, y + 1);
                    }
                }

                // Store modified climate array
                ClimateData.ClimateModified = climateArray;
            }

            //long totalTime = stopwatch.ElapsedMilliseconds - startTime;
            //DaggerfallUnity.LogMessage(string.Format("Time to dilate coastal climates: {0}ms", totalTime), true);
        }

        // Copies climate data from source to destination if destination is ocean
        // Used to dilate climate data around shorelines as a pre-process
        private static void TransferLandToOcean(ref int[,] dstClimateArray, int srcX, int srcY, int dstX, int dstY)
        {
            const int oceanClimate = (int)MapsFile.Climates.Ocean;

            if (dstX < 0 || dstX >= MapsFile.WorldWidth || dstY < 0 || dstY >= MapsFile.WorldHeight)
                return;

            if (srcX < 0 || srcX >= MapsFile.WorldWidth || srcY < 0 || srcY >= MapsFile.WorldHeight)
                return;

            // Source must be land
            int srcOffset = srcY * MapsFile.WorldWidth + (srcX + 1);
            int srcClimate = ClimateData.GetClimateValue(srcX, srcY);
            if (srcClimate == oceanClimate)
                return;

            // Destination must be ocean
            int dstOffset = dstY * MapsFile.WorldWidth + (dstX + 1);
            int dstClimate = ClimateData.GetClimateValue(dstX, dstY);
            if (dstClimate == oceanClimate)
            {
                dstClimateArray[dstX, dstY] = srcClimate;
            }
        }

        /// <summary>
        /// If a location map pixel is on a gradient greater than threshold, then
        /// smooth surrounding Moore neighbourhood with location height
        /// </summary>
        public static void SmoothLocationNeighbourhood(int threshold = 20)
        {
            //System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            //long startTime = stopwatch.ElapsedMilliseconds;

            // Get in-memory height array
            byte[,] heightArray = WoodsData.Woods;

            // Search for locations
            for (int y = 0; y < MapsFile.WorldHeight; y++)
            {
                for (int x = 0; x < MapsFile.WorldWidth; x++)
                {
                    MapSummary summary;
                    if (WorldMaps.HasLocation(x, y, out summary))
                    {
                        // Use Sobel filter for gradient
                        float x0y0 = heightArray[x, y];
                        float x1y0 = heightArray[(x + 1), y];
                        float x0y1 = heightArray[x, (y + 1)];
                        float gradient = GetGradient(x0y0, x1y0, x0y1);
                        if (gradient > threshold)
                        {
                            AverageHeights(ref heightArray, x, y);
                        }
                    }
                }
            }

            //long totalTime = stopwatch.ElapsedMilliseconds - startTime;
            //DaggerfallUnity.LogMessage(string.Format("Time to smooth location neighbourhoods: {0}ms", totalTime), true);
        }

        // Gets terrain key based on map pixel coordinates
        public static int MakeTerrainKey(int mapPixelX, int mapPixelY)
        {
            return ((short)mapPixelY << 16) + (short)mapPixelX;
        }

        // Reverse terrain key back to map pixel coordinates
        public static void ReverseTerrainKey(int key, out int mapPixelX, out int mapPixelY)
        {
            mapPixelY = key >> 16;
            mapPixelX = key & 0xffff;
        }

        // Gets fast gradient value from heights
        private static float GetGradient(float x0y0, float x1y0, float x0y1)
        {
            float dx = x1y0 - x0y0;
            float dy = x0y1 - x0y0;
            return Mathf.Abs(dx) + Mathf.Abs(dy);           // Faster
            //return Mathf.Sqrt(dx * dx + dy * dy);         // More accurate
        }

        // Average centre coordinate height with surrounding heights
        private static void AverageHeights(ref byte[,] heightArray, int cx, int cy)
        {
            // First pass averages
            float average = 0;
            float counter = 0;
            for (int y = cy - 1; y < cy + 2; y++)
            {
                for (int x = cx - 1; x < cx + 2; x++)
                {
                    average += heightArray[x, y];
                    counter++;
                }
            }

            // Next pass applies average
            average /= counter;
            for (int y = cy - 1; y < cy + 2; y++)
            {
                for (int x = cx - 1; x < cx + 2; x++)
                {
                    heightArray[x, y] = (byte)average;
                }
            }
        }

        #region Helper Methods

        // Bilinear interpolation of values
        static float SmootherStep01(float value)
        {
            float t = Mathf.Clamp01(value);
            return t * t * t * (t * (t * 6f - 15f) + 10f);
        }

        public static float BilinearInterpolator(float valx0y0, float valx0y1, float valx1y0, float valx1y1, float u, float v)
        {
            float result =
                        (1 - u) * ((1 - v) * valx0y0 +
                        v * valx0y1) +
                        u * ((1 - v) * valx1y0 +
                        v * valx1y1);

            return result;
        }

        // Cubic interpolation of values
        public static float CubicInterpolator(float v0, float v1, float v2, float v3, float fracy)
        {
            float A = (v3 - v2) - (v0 - v1);
            float B = (v0 - v1) - A;
            float C = v2 - v0;
            float D = v1;

            return A * (fracy * fracy * fracy) + B * (fracy * fracy) + C * fracy + D;           // Faster
            //return A * Mathf.Pow(fracy, 3) + B * Mathf.Pow(fracy, 2) + C * fracy + D;
        }

        // Get noise sample at coordinates
        public static float GetNoise(
            int x,
            int y,
            float frequency,
            float amplitude,
            float persistance,
            int octaves,
            int seed = 0)
        {
            float finalValue = 0f;
            for (int i = 0; i < octaves; ++i)
            {
                finalValue += Mathf.PerlinNoise(seed + x * frequency, seed + y * frequency) * amplitude;
                frequency *= 2.0f;
                amplitude *= persistance;
            }

            return Mathf.Clamp01(finalValue);
        }

        #endregion
    }
}