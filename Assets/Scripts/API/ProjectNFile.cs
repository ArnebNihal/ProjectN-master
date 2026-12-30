// Project:         Daggerfall Unity - ProjectN Fork
// Copyright:       
// Web Site:        
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     
// Original Author: Arneb Nihal
// Contributors:    
// 
// Notes:
//

#region Using Statements

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using DaggerfallConnect;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Utility;
using Newtonsoft.Json;
using System.Linq;
using DaggerfallWorkshop.Game.Guilds;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Utility.ModSupport.ModSettings;

#endregion

namespace DaggerfallConnect.Arena2
{
    /// <summary>
    /// File containing regions and locations data
    /// </summary>
    public class WorldMap
    {
        #region Class Variables

        public string Name;
        public int LocationCount;
        public string[] MapNames;
        public DFRegion.RegionMapTable[] MapTable;
        public Dictionary<ulong, int> MapIdLookup;
        public Dictionary<string, int> MapNameLookup;
        public DFLocation[] Locations;

        #endregion
    }

    public static class WorldMaps
    {
        #region Common Fields

        // public static PlayerGPS LocalPlayerGPS = GameManager.Instance.PlayerGPS;
        // {
        //     get { return GetPosition(); }
        // }
        // public static string DaggerfallPath = DaggerfallUnity.Settings.MyDaggerfallPath;

        #endregion

        #region Class Fields

        public static WorldMap[] WorldMap;
        public static Dictionary<ulong, MapSummary> mapDict;
        public static string mapPath { get { return Path.Combine(DaggerfallUnity.Instance.Arena2Path, "Maps"); } }
        public static string tilesPath { get { return Path.Combine(DaggerfallUnity.Instance.Arena2Path, "Maps", "Tiles"); } }
        public static string locationPath { get { return Path.Combine(DaggerfallUnity.Instance.Arena2Path, "Maps", "Locations"); } }
        public static string texturePath { get { return Path.Combine(DaggerfallUnity.Instance.Arena2Path, "Maps", "Textures"); } }

        static WorldMaps()
        {
            WorldMap = LoadWorldMap();
            mapDict = EnumerateMaps();
        }

        #endregion

        #region Variables

        public static Dictionary<ulong, ulong> locationIdToMapIdDict;
        public static Dictionary<int, List<int>> regionTiles;

        #endregion

        // public static DFPosition GetPosition()
        // {
        //     DFPosition defaultPosition = new DFPosition(1746, 2330);

        //     if (GameManager.HasInstance)
        //     {
        //         return GameManager.Instance.PlayerGPS.CurrentMapPixel;
        //     }
            
        //     return defaultPosition;
        // }

        public static WorldMap LoadMergedTile(int tileIndex)
        {
            return LocationTileIO.LoadMergedTile(mapPath, tileIndex);
        }

        /// <summary>
        /// Reloads the 3x3 world-map tile cache and location dictionary around the
        /// current PlayerGPS map pixel. Use before location lookups after changing
        /// PlayerGPS coordinates without going through StreamingWorld.TeleportToMapPixel.
        /// </summary>
        public static void RefreshWorldMaps()
        {
            WorldMap = LoadWorldMap();
            mapDict = EnumerateMaps();
        }

        public static WorldMap[] LoadWorldMap()
        {
            // if (!GameManager.Instance.IsReady)
            //     return new WorldMap[0];

            WorldMap[] worldMap = new WorldMap[9];
            PlayerGPS playerGPS = GameManager.Instance.PlayerGPS;
            int xTile = playerGPS.CurrentMapPixel.X / MapsFile.TileDim;
            int yTile = playerGPS.CurrentMapPixel.Y / MapsFile.TileDim;

            for (int x = 0; x < 3; x++)
            {
                for (int y = 0; y < 3; y++)
                {
                    int xCor = 1, yCor = 1;
                    if (xTile + x == 0) xCor = 0;
                    if (yTile + y == 0) yCor = 0;
                    if (xTile + x >= MapsFile.TileX) xCor = 2;
                    if (yTile + y >= MapsFile.TileY) yCor = 2;
                    int tileIndex = (xTile + x - xCor) + (yTile + y - yCor) * MapsFile.TileX;
                    worldMap[x + y * 3] = LoadMergedTile(tileIndex);
                }
            }

            return worldMap;
        }

        public static ulong ReadLocationIdFast(int region, int location)
        {
            // Added new locations will put the LocationId in regions map table, since it doesn't exist in classic data
            if (WorldMaps.WorldMap[region].MapTable[location].LocationId != 0)
                return WorldMaps.WorldMap[region].MapTable[location].LocationId;

            // Get datafile location count (excluding added locations)
            int locationCount = WorldMaps.WorldMap[region].LocationCount;

            // Read the LocationId
            ulong locationId = WorldMaps.WorldMap[region].Locations[location].Exterior.RecordElement.Header.LocationId;

            return locationId;
        }

        public static DFRegion ConvertWorldMapsToDFRegion(int currentRelativeTile, bool isAbsolute = false)
        {            
            DFRegion dfRegion = new DFRegion();
            if (!GameManager.Instance.IsReady)
                return dfRegion;

            if (!isAbsolute)
            {
                dfRegion.Name = WorldMap[currentRelativeTile].Name;
                dfRegion.LocationCount = WorldMap[currentRelativeTile].LocationCount;
                dfRegion.MapNames = WorldMap[currentRelativeTile].MapNames;
                dfRegion.MapTable = WorldMap[currentRelativeTile].MapTable;
                dfRegion.MapIdLookup = WorldMap[currentRelativeTile].MapIdLookup;
                dfRegion.MapNameLookup = WorldMap[currentRelativeTile].MapNameLookup;
            }
            else{
                WorldMap wMap = LoadMergedTile(currentRelativeTile);
                dfRegion.Name = wMap.Name;
                dfRegion.LocationCount = wMap.LocationCount;
                dfRegion.MapNames = wMap.MapNames;
                dfRegion.MapTable = wMap.MapTable;
                dfRegion.MapIdLookup = wMap.MapIdLookup;
                dfRegion.MapNameLookup = wMap.MapNameLookup;
            }

            return dfRegion;
        }

        public static int GetCentralTile()
        {
            return GameManager.Instance.PlayerGPS.CurrentTile.Item1 + GameManager.Instance.PlayerGPS.CurrentTile.Item2 * MapsFile.TileX;
        }

        public static int GetCachedTileToLoad(int x, int y)
        {
            x++;
            y++;
            return x + y * 3;
        }

        public static Dictionary<ulong, int> ConcatMethod(int locCountAdj, Dictionary<ulong, int>[] dictionaries)
        {
            var mergedDictionary = dictionaries.Aggregate((dict1, dict2) =>
            dict1.Concat(dict2).ToDictionary(kvp => kvp.Key, kvp => kvp.Value + locCountAdj));
            return mergedDictionary;
        }

        public static Dictionary<string, int> SafeConcatMethod(Dictionary<string, int> dict1, Dictionary<string, int> dict2, int locCountAdj)
        {
            foreach (KeyValuePair<string, int> elem in dict2)
            {
                if (!dict1.ContainsKey(elem.Key))
                    dict1.Add(elem.Key, elem.Value + locCountAdj);
            }
            return dict1;
        }

        public static int GetTilesToLoad(int regionSize)
        {
            return (int)Math.Pow((regionSize + (regionSize - 1)), 2);
        }

        /// <summary>
        /// Gets relative tile (0-8) given absolute x, y coordinates.
        /// I think it can get used to check if x, y are outside the norm grid. Test required.
        /// </summary>
        public static int GetRelativeTile(int x, int y)
        {
            DFPosition position = MapsFile.ConvertToRelative(x, y);

            return ((position.X / MapsFile.TileDim) + (position.Y / MapsFile.TileDim) * 3);
        }

        /// <summary>
        /// Gets relative tile (0-8) given absolute x, y coordinates.
        /// </summary>
        public static int GetRelativeTile(DFPosition pos)
        {
            DFPosition position = MapsFile.ConvertToRelative(pos.X, pos.Y);

            return ((position.X / MapsFile.TileDim) + (position.Y / MapsFile.TileDim) * 3);
        }

        /// <summary>
        /// Gets absolute tile as int given x, y coordinates.
        /// </summary>
        public static int GetAbsoluteTile(DFPosition pos)
        {
            int tileX, tileY;
            tileX = pos.X / MapsFile.TileDim;
            tileY = pos.Y / MapsFile.TileDim;

            return tileY * MapsFile.TileX + tileX;
        }

        /// <summary>
        /// Refreshes a location's climate settings from the current climate
        /// tile at its map pixel.  Location JSON files store the climate that
        /// existed when they were generated; terrain and climate edits made
        /// later would otherwise leave building/nature textures stale.
        /// </summary>
        static void RefreshLocationClimate(ref DFLocation dfLocation)
        {
            if (!dfLocation.Loaded)
                return;

            ulong mapId = dfLocation.Exterior.ExteriorData.MapId;
            if (mapId == 0)
                mapId = dfLocation.MapTableData.MapId;
            if (mapId == 0)
                return;

            DFPosition pos = MapsFile.GetPixelFromPixelID(mapId);
            int worldClimate = ClimateData.GetClimateValue(pos.X, pos.Y, true);
            dfLocation.Climate = MapsFile.GetWorldClimateSettings(worldClimate);
        }

        /// <summary>
        /// Does everything that's needed to get the absolute tile index given a location. I'm lazy.
        /// </summary>
        public static int ConvertLocationToAbsTile(DFLocation location)
        {
            return GetAbsoluteTile(MapsFile.GetPixelFromPixelID(location.MapTableData.MapId));
        }

        /// <summary>
        /// Gets a DFLocation representation of a location from a tile RELATIVE index.
        /// </summary>
        /// <param name="relTile">Relative index (0-8) of tile.</param>
        /// <param name="location">Index of location.</param>
        /// <returns>DFLocation.</returns>
        public static DFLocation GetLocation(int relTile, int location)
        {
            // Read location. Marker-only tiles can have no location records,
            // or placeholders that are deliberately not loaded yet.
            if (WorldMaps.WorldMap == null ||
                relTile < 0 || relTile >= WorldMaps.WorldMap.Length)
                return new DFLocation();

            WorldMap worldMap = WorldMaps.WorldMap[relTile];
            if (worldMap.Locations == null ||
                location < 0 || location >= worldMap.Locations.Length)
                return new DFLocation();

            DFLocation dfLocation = worldMap.Locations[location];
            if (!dfLocation.Loaded)
                return new DFLocation();

            // Store indices
            dfLocation.RegionIndex = dfLocation.Politic - 128;
            dfLocation.RelTileIndex = relTile;
            dfLocation.AbsTileIndex = MapsFile.MapPixelToTile(MapsFile.GetPixelFromPixelID(dfLocation.Exterior.ExteriorData.MapId));
            dfLocation.LocationIndex = location;
            RefreshLocationClimate(ref dfLocation);

            // Generate smaller dungeon when possible
            // if (UseSmallerDungeon(dfLocation))
            //     GenerateSmallerDungeon(ref dfLocation);

            return dfLocation;
        }

        /// <summary>
        /// Attempts to get a Daggerfall location from a tile RELATIVE index.
        /// </summary>
        /// <param name="relTile">Relative index (0-8) of tile.</param>
        /// <param name="locationIndex">Index of location.</param>
        /// <param name="locationOut">DFLocation data out.</param>
        /// <returns>True if successful.</returns>
        public static bool GetLocation(int relTile, int locationIndex, out DFLocation locationOut)
        {
            locationOut = new DFLocation();

            // Get location data
            locationOut = WorldMaps.GetLocation(relTile, locationIndex);
            if (!locationOut.Loaded)
            {
                DaggerfallUnity.LogMessage(string.Format("Unknown location TileIndex='{0}', LocationIndex='{1}'.", relTile, locationIndex), true);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Gets DFLocation representation of a location from a tile ABSOLUTE name.
        /// </summary>
        /// <param name="tileName">Name of region.</param>
        /// <param name="locationName">Name of location.</param>
        /// <returns>DFLocation.</returns>
        public static DFLocation GetLocation(string tileName, string locationName)
        {
            int tileNumber = -1;
            if (int.TryParse(tileName, out tileNumber))
                return GetLocationFromTileNumber(tileNumber, locationName);

            // Classic callers also pass a region name (e.g. quest RevealLocation).
            // Resolve it through regionTiles and search that region's absolute tiles.
            int regionIndex = GetRegionIndex(tileName);
            List<int> tiles;
            if (regionIndex < 0 || regionTiles == null || !regionTiles.TryGetValue(regionIndex, out tiles) || tiles == null)
                return new DFLocation();

            for (int i = 0; i < tiles.Count; i++)
            {
                int tile = tiles[i];
                if (tile < 0 || tile >= MapsFile.TileX * MapsFile.TileY)
                    continue;

                DFLocation location = GetLocationFromTileNumber(tile, locationName);
                if (location.Loaded && location.RegionIndex == regionIndex)
                    return location;
            }

            return new DFLocation();
        }

        static DFLocation GetLocationFromTileNumber(int tileNumber, string locationName)
        {
            WorldMap wMap = LoadMergedTile(tileNumber);

            // Check location exists
            if (wMap.MapNames == null || locationName == null)
                return new DFLocation();

            // Get location index
            int location = Array.IndexOf(wMap.MapNames, locationName);

            // Marker-only tiles have MapNames but no DFLocation records yet.
            if (location < 0 || wMap.Locations == null || location >= wMap.Locations.Length)
                return new DFLocation();

            DFLocation dfLocation = wMap.Locations[location];
            if (!dfLocation.Loaded)
                return new DFLocation();

            // Store indices
            dfLocation.RegionIndex = dfLocation.Politic - 128;
            // dfLocation.RelTileIndex = relTile;
            dfLocation.AbsTileIndex = MapsFile.MapPixelToTile(MapsFile.GetPixelFromPixelID(dfLocation.Exterior.ExteriorData.MapId));
            dfLocation.LocationIndex = location;
            RefreshLocationClimate(ref dfLocation);

            return dfLocation;
        }

        /// <summary>
        /// Gets DFLocation representation of a location from a tile ABSOLUTE name.
        /// </summary>
        /// <param name="tileName">Name of region.</param>
        /// <param name="locationIndex">Index of location.</param>
        /// <returns>DFLocation.</returns>
        public static DFLocation GetLocation(string tileName, int locationIndex)
        {
            int tileNumber = -1;
            if (!int.TryParse(tileName, out tileNumber))
                return new DFLocation();
            WorldMap wMap = LoadMergedTile(tileNumber);

            // Check location exists
            if (wMap.MapNames == null || locationIndex < 0 ||
                wMap.MapNames.Length <= locationIndex ||
                wMap.Locations == null || wMap.Locations.Length <= locationIndex)
                return new DFLocation();

            DFLocation dfLocation = wMap.Locations[locationIndex];
            if (!dfLocation.Loaded)
                return new DFLocation();

            // Store indices
            dfLocation.RegionIndex = dfLocation.Politic - 128;
            // dfLocation.RelTileIndex = relTile;
            dfLocation.AbsTileIndex = MapsFile.MapPixelToTile(MapsFile.GetPixelFromPixelID(dfLocation.Exterior.ExteriorData.MapId));
            dfLocation.LocationIndex = locationIndex;
            RefreshLocationClimate(ref dfLocation);

            return dfLocation;
        }

        /// <summary>
        /// Attempts to get a Daggerfall location from a tile ABSOLUTE name.
        /// </summary>
        /// <param name="tileName">Name of tile.</param>
        /// <param name="locationName">Name of location.</param>
        /// <param name="locationOut">DFLocation data out.</param>
        /// <returns>True if successful.</returns>
        public static bool GetLocation(string tileName, string locationName, out DFLocation locationOut)
        {
            locationOut = new DFLocation();

            // Get location data
            locationOut = GetLocation(tileName, locationName);
            if (!locationOut.Loaded)
            {
                DaggerfallUnity.LogMessage(string.Format("Unknown location TileName='{0}', LocationName='{1}'.", tileName, locationName), true);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Gets a location name from its DFPosition.
        /// </summary>
        /// <param name="locationPos">Location position.</param>
        /// <returns>DFLocation.</returns>
        public static string GetLocationName(DFPosition locationPos)
        {
            // Get ABSOLUTE tile and MapID
            int tile = MapsFile.MapPixelToTile(locationPos);
            ulong mapId = MapsFile.GetMapPixelID(locationPos.X, locationPos.Y);

            // Load merged tile (canonical + generated overlay)
            WorldMap wMap = LoadMergedTile(tile);
            int locationIndex;
            if (wMap.MapNames == null || wMap.MapIdLookup == null || !wMap.MapIdLookup.TryGetValue(mapId, out locationIndex))
                return string.Empty;
            return wMap.MapNames[locationIndex];
        }

        /// <summary>
        /// Gets index of region with specified name. Does not change the currently loaded region.
        /// </summary>
        /// <param name="name">Name of region.</param>
        /// <returns>Index of found region.</returns>
        public static int GetRegionIndex(string name)
        {

            return Array.IndexOf(WorldData.WorldSetting.RegionNames, name);
            // Search for region name
            // for (int i = 0; i < MapsFile.TempRegionCount; i++)
            // {
            //     if (WorldMaps.WorldMap[i].Name == name)
            //     {
            //         Debug.Log("Region index: " + i);
            //         return i;
            //     }
            // }

            // return -1;
        }

        /// <summary>
        /// Determines if the current WorldCoord has a location.
        /// </summary>
        /// <param name="mapPixelX">Map pixel X.</param>
        /// <param name="mapPixelY">Map pixel Y.</param>
        /// <returns>True if there is a location at this map pixel.</returns>
        public static bool HasLocation(int mapPixelX, int mapPixelY, out MapSummary summaryOut)
        {
            ulong id = MapsFile.GetMapPixelID(mapPixelX, mapPixelY);
            if (mapDict.ContainsKey(id))
            {
                summaryOut = mapDict[id];
                return true;
            }

            summaryOut = new MapSummary();
            return false;
        }

        /// <summary>
        /// Determines if the current WorldCoord has a location.
        /// </summary>
        /// <param name="mapPixelX">Map pixel X.</param>
        /// <param name="mapPixelY">Map pixel Y.</param>
        /// <returns>True if there is a location at this map pixel.</returns>
        public static bool HasLocation(int mapPixelX, int mapPixelY)
        {
            ulong id = MapsFile.GetMapPixelID(mapPixelX, mapPixelY);
            if (mapDict.ContainsKey(id))
            {
                return true;
            }
            return false;
        }

        /// <summary>
        /// Attempts to get a Daggerfall location from MAPS.BSA using a locationId from quest system.
        /// The locationId is different to the mapId, which is derived from location coordinates in world.
        /// At this time, best known way to determine locationId is from LocationRecordElementHeader data.
        /// This is linked to mapId as in EnumerateMaps().
        /// Note: Not all locations have a locationId, only certain key locations
        /// </summary>
        /// <param name="locationId">LocationId of map from quest system.</param>
        /// <param name="locationOut">DFLocation data out.</param>
        /// <returns>True if successful.</returns>
        public static bool GetQuestLocation(ulong locationId, out DFLocation locationOut)
        {
            locationOut = new DFLocation();            

            // MapDictCheck();

            // Get mapId from locationId
            ulong mapId = LocationIdToMapId(locationId);
            if (mapDict.ContainsKey(mapId))
            {
                MapSummary summary = mapDict[mapId];
                return GetLocation(GetRelativeTile(GameManager.Instance.PlayerGPS.CurrentMapPixel), summary.MapIndex, out locationOut);
            }

            return false;
        }

        /// <summary>
        /// Converts LocationId from quest system to a MapId for map lookups.
        /// </summary>
        /// <param name="locationId">LocationId from quest system.</param>
        /// <returns>MapId if present or -1.</returns>
        public static ulong LocationIdToMapId(ulong locationId)
        {
            if (locationIdToMapIdDict.ContainsKey(locationId))
            {
                return locationIdToMapIdDict[locationId];
            }

            return 0;
        }

        // private static void MapDictCheck()
        // {
        //     // Build map lookup dictionary
        //     if (mapDict == null)
        //         EnumerateMaps();
        // }

        /// <summary>
        /// Build dictionary of locations.
        /// </summary>
        public static Dictionary<ulong, MapSummary> EnumerateMaps()
        {
            //System.Diagnostics.Stopwatch s = System.Diagnostics.Stopwatch.StartNew();
            //long startTime = s.ElapsedMilliseconds;
            // if (!GameManager.Instance.IsReady)
            //     return new Dictionary<ulong, MapSummary>();

            Dictionary<ulong, MapSummary> mapDictSwap = new Dictionary<ulong, MapSummary>();
            // locationIdToMapIdDict = new Dictionary<ulong, ulong>();

            for (int region = 0; region < 9; region++)
            {
                DFRegion dfRegion = ConvertWorldMapsToDFRegion(region);
                for (int location = 0; location < dfRegion.LocationCount; location++)
                {
                    MapSummary summary = new MapSummary();
                    // Get map summary
                    DFRegion.RegionMapTable mapTable = dfRegion.MapTable[location];
                    summary.ID = mapTable.MapId;
                    summary.MapID = mapTable.MapId;
                    // Marker-only location data has MapTable entries but no
                    // DFLocation records yet. Fall back to -1 instead of
                    // indexing an empty Locations array while loading.
                    summary.RegionIndex = -1;
                    DFLocation[] tileLocations = WorldMaps.WorldMap[region].Locations;
                    if (tileLocations != null && location < tileLocations.Length)
                        summary.RegionIndex = Array.IndexOf(WorldData.WorldSetting.RegionNames, tileLocations[location].RegionName);
                    summary.TileIndex = int.Parse(dfRegion.Name);
                    summary.MapIndex = location;

                    summary.LocationType = mapTable.LocationType;
                    summary.DungeonType = mapTable.DungeonType;

                    // TODO: This by itself doesn't account for DFRegion.LocationTypes.GraveyardForgotten locations that start the game discovered in classic
                    summary.Discovered = mapTable.Discovered;

                    mapDictSwap.Add(summary.ID, summary);

                    // Link locationId with mapId - adds ~25ms overhead
                    // ulong locationId = WorldMaps.ReadLocationIdFast(region, location);
                    // locationIdToMapIdDict.Add(locationId, summary.ID);
                }
            }

            string fileDataPath = Path.Combine(mapPath, "mapDict.json");
            // if (regionTiles == null && File.Exists(fileDataPath))
            // {
            regionTiles = JsonConvert.DeserializeObject<Dictionary<int, List<int>>>(Arena2Overlay.ReadAllText(fileDataPath));
            // }
            // else
            // {
            //     int tileIndex;
            //     int previousTileIndex = -1;
            //     int[,] jsonTile = new int[MapsFile.TileDim, MapsFile.TileDim];
            //     List<int>[] tempLists = new List<int>[WorldData.WorldSetting.RegionNames.Length];
            //     for (int x = 0; x < MapsFile.MaxMapPixelX; x++)
            //     {
            //         for (int y = 0; y < MapsFile.MaxMapPixelY; y++)
            //         {
            //             int tileX = x / MapsFile.TileDim;
            //             int tileY = y / MapsFile.TileDim;
            //             tileIndex = (tileX) + ((tileY) * MapsFile.TileX);
            //             if (tileIndex != previousTileIndex)
            //             {
            //                 Texture2D textureTiles = new Texture2D(MapsFile.TileDim, MapsFile.TileDim);
            //                 if (File.Exists(Path.Combine(WorldMaps.tilesPath, "politic_" + tileX + "_" + tileY + ".png")))
            //                 {
            //                     if (!ImageConversion.LoadImage(textureTiles, File.ReadAllBytes(Path.Combine(WorldMaps.tilesPath, "politic_" + tileX + "_" + tileY + ".png"))))
            //                         Debug.Log("Failed to load tile " + "politic_" + tileX + "_" + tileY + ".png");
            //                     // else Debug.Log("Tile " + matrixType + "_" + posX + "_" + posY + ".png succesfully loaded");

            //                     PoliticData.ConvertToMatrix(textureTiles, out jsonTile);
            //                 }
            //             }

            //             if (tempLists[jsonTile[x % MapsFile.TileDim, y % MapsFile.TileDim]] == null)
            //                 tempLists[jsonTile[x % MapsFile.TileDim, y % MapsFile.TileDim]] = new List<int>();
                        
            //             if (!tempLists[jsonTile[x % MapsFile.TileDim, y % MapsFile.TileDim]].Contains(tileIndex))
            //                 tempLists[jsonTile[x % MapsFile.TileDim, y % MapsFile.TileDim]].Add(tileIndex);
            //         }
            //     }
            //     for (int region = 0; region < WorldData.WorldSetting.RegionNames.Length; region++)
            //     {
            //         regionTiles.Add(region, tempLists[region]);
            //     }
            //     var json = JsonConvert.SerializeObject(regionTiles, new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore });
            //     File.WriteAllText(fileDataPath, json);
            // }
            return mapDictSwap;
        }

        /// <summary>
        /// Lookup block name for exterior block from location data provided.
        /// </summary>
        /// <param name="dfLocation">DFLocation to read block name.</param>
        /// <param name="x">Block X coordinate.</param>
        /// <param name="y">Block Y coordinate.</param>
        /// <returns>Block name.</returns>
        public static string GetRmbBlockName(in DFLocation dfLocation, int x, int y)
        {
            int index = y * dfLocation.Exterior.ExteriorData.Width + x;
            return dfLocation.Exterior.ExteriorData.BlockNames[index];
        }

        public static DFPosition ConvertMapIdToDFPosition(ulong mapId)
        {
            return new DFPosition((int)(mapId % MapsFile.MaxMapPixelX), (int)(mapId / MapsFile.MaxMapPixelX));
        }
    }

    public struct MapSummary
    {
        public ulong ID;                  // mapTable.MapId & 0x000fffff for dict key and matching with ExteriorData.MapId
        public ulong MapID;               // Full mapTable.MapId for matching with localization key
        public int RegionIndex;           // Index referencing to region names as found in WorldData's RegionNames
        public int TileIndex;             // Index of absolute tile
        public int MapIndex;
        public DFRegion.LocationTypes LocationType;
        public DFRegion.DungeonTypes DungeonType;
        public bool Discovered;
        public string Name;               // Canonical/generated location name for lightweight global search
    }

    public class ClimateData
    {
        #region Class Fields

        public static int[,] Climate;

        static ClimateData()        
        {
            Climate = new int[MapsFile.TileDim * 3, MapsFile.TileDim * 3];
            Climate = GetTextureMatrix("climate");
        }

        public static int[,] ClimateModified;

        #endregion

        public static int GetClimateValue(int mapPixelX, int mapPixelY, bool isAbsolute = false)
        {
            // Clamp X
            if (mapPixelX < 0) mapPixelX = 0;
            if (mapPixelX >= MapsFile.WorldWidth) mapPixelX = MapsFile.WorldWidth - 1;

            // Clamp Y
            if (mapPixelY < 0) mapPixelY = 0;
            if (mapPixelY >= MapsFile.WorldHeight) mapPixelY = MapsFile.WorldHeight - 1;

            if (!isAbsolute)
            {
                // Convert to relative coordinates
                DFPosition currentMP = MapsFile.ConvertToRelative(mapPixelX, mapPixelY);
                if (currentMP.X >= 0 && currentMP.Y >= 0 &&
                    currentMP.X < ClimateData.Climate.GetLength(0) &&
                    currentMP.Y < ClimateData.Climate.GetLength(1))
                {
                    return ClimateData.Climate[currentMP.X, currentMP.Y];
                }

                // The point is outside the 3x3 climate cache. Fall through to
                // the absolute tile read instead of indexing past the cache.
            }

            int[,] climate = GetClimateTile(mapPixelX / MapsFile.TileDim, mapPixelY / MapsFile.TileDim);
            return climate[mapPixelX % MapsFile.TileDim, mapPixelY % MapsFile.TileDim];
        }

        public static bool IsOceanClimate(int climateIndex)
        {
            return climateIndex == (int)MapsFile.Climates.Ocean;
        }

        static bool IsLandClimate(int climateIndex)
        {
            return climateIndex > (int)MapsFile.Climates.Ocean &&
                   climateIndex <= (int)MapsFile.Climates.MountainHF;
        }

        /// <summary>
        /// Resolves the climate used for weather and background context. Land
        /// pixels always keep their own land biome. Ocean pixels near land
        /// inherit the nearest land biome so stepping into shallow coastal
        /// water does not instantly switch weather/sky to the Ocean climate
        /// (which is presented as swamp in MapsFile.GetWorldClimateSettings).
        /// Deep ocean without land within radius stays Ocean.
        /// </summary>
        public static int ResolveCoastBiome(int mapPixelX, int mapPixelY, int rawClimateIndex, int radius)
        {
            if (!IsOceanClimate(rawClimateIndex) || radius <= 0)
                return rawClimateIndex;

            int bestClimate = rawClimateIndex;
            int bestDistanceSq = int.MaxValue;
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;

                    int distanceSq = dx * dx + dy * dy;
                    if (distanceSq > radius * radius)
                        continue;

                    int nx = mapPixelX + dx;
                    int ny = mapPixelY + dy;
                    if (nx < 0 || nx >= MapsFile.WorldWidth || ny < 0 || ny >= MapsFile.WorldHeight)
                        continue;

                    int candidate = GetClimateValue(nx, ny, true);
                    if (!IsLandClimate(candidate))
                        continue;

                    if (distanceSq < bestDistanceSq)
                    {
                        bestDistanceSq = distanceSq;
                        bestClimate = candidate;
                    }
                }
            }
            return bestClimate;
        }

        public static int ResolveCoastBiome(int mapPixelX, int mapPixelY, int radius)
        {
            int rawClimateIndex = GetClimateValue(mapPixelX, mapPixelY);
            return ResolveCoastBiome(mapPixelX, mapPixelY, rawClimateIndex, radius);
        }

        static readonly Dictionary<int, int[,]> climateTileCache = new Dictionary<int, int[,]>();

        static int[,] GetClimateTile(int tileX, int tileY)
        {
            int key = tileX + tileY * MapsFile.TileX;
            int[,] climate;
            if (climateTileCache.TryGetValue(key, out climate))
                return climate;

            string path = Path.Combine(WorldMaps.tilesPath, "climate_" + tileX + "_" + tileY + ".png");
            if (!Arena2Overlay.FileExists(path))
                climate = new int[MapsFile.TileDim, MapsFile.TileDim];
            else
            {
                Texture2D textureTiles = new Texture2D(MapsFile.TileDim, MapsFile.TileDim);
                ImageConversion.LoadImage(textureTiles, Arena2Overlay.ReadAllBytes(path));
                PoliticData.ConvertToMatrix(textureTiles, out climate);
            }

            if (climateTileCache.Count > 64)
                climateTileCache.Clear();
            climateTileCache[key] = climate;
            return climate;
        }

        public static void ConvertToMatrix(Texture2D imageToTranslate, out int[,] matrix, bool isTrail = false)
        {
            Color32[] grayscaleMap = imageToTranslate.GetPixels32();
            // byte[] buffer = imageToTranslate.GetRawTextureData();
            // Debug.Log("buffer.Length: " + buffer.Length);
            matrix = new int[imageToTranslate.width, imageToTranslate.height];
            for (int x = 0; x < imageToTranslate.width; x++)
            {
                for (int y = 0; y < imageToTranslate.height; y++)
                {
                    int offset = (((imageToTranslate.height - y - 1) * imageToTranslate.width) + x);

                    if (!isTrail)
                    {
                        byte value = grayscaleMap[offset].g;
                        matrix[x, y] = (int)value;
                    }
                    else{
                        int intValue = grayscaleMap[offset].r + grayscaleMap[offset].b * 256;
                        if (grayscaleMap[offset].g > 0)
                            intValue += (grayscaleMap[offset].g * (256 * 256));
                        matrix[x, y] = intValue;
                    }
                }
            }
        }

        public static byte[] ConvertToArray(int[,] matrix)
        {
            // int[,] matrix = new int[imageToTranslate.Width * imageToTranslate.Height];
            // ConvertToMatrix(imageToTranslate, out matrix);

            byte[] resultingArray = new byte[matrix.GetLength(0) * matrix.GetLength(1)];

            for (int x = 0; x < matrix.GetLength(0); x++)
            {
                for (int y = 0; y < matrix.GetLength(1); y++)
                {
                    resultingArray[(y * matrix.GetLength(0)) + x] = (byte)matrix[x, y];
                }
            }

            return resultingArray;
        }

        public static int[,] GetTextureMatrix(string matrixType)
        {
            DFPosition position = GameManager.Instance.PlayerGPS.CurrentMapPixel;
            int xPos = position.X / MapsFile.TileDim;
            int yPos = position.Y / MapsFile.TileDim;
            int sizeModifier = 1;
            if (matrixType.Equals("trailExp"))
                sizeModifier = 5;

            int[,] matrix = new int[MapsFile.TileDim * 3 * sizeModifier, MapsFile.TileDim * 3 * sizeModifier];
            int[][,] textureArray = new int[9][,];


            for (int i = 0; i < 9; i++)
            {
                int posX = xPos + (i % 3 - 1);
                int posY = yPos + (i / 3 - 1);
                if (posX < 0) posX = 0;
                if (posY < 0) posY = 0;
                if (posX >= MapsFile.TileX) posX = MapsFile.TileX - 1;
                if (posY >= MapsFile.TileY) posY = MapsFile.TileY - 1;

                Texture2D textureTiles = new Texture2D(MapsFile.TileDim * sizeModifier, MapsFile.TileDim * sizeModifier);
                if (Arena2Overlay.FileExists(Path.Combine(WorldMaps.tilesPath, matrixType + "_" + posX + "_" + posY + ".png")))
                {
                    if (!ImageConversion.LoadImage(textureTiles, Arena2Overlay.ReadAllBytes(Path.Combine(WorldMaps.tilesPath, matrixType + "_" + posX + "_" + posY + ".png"))))
                        Debug.Log("Failed to load tile " + matrixType + "_" + posX + "_" + posY + ".png");
                    else Debug.Log("Tile " + matrixType + "_" + posX + "_" + posY + ".png succesfully loaded");

                    if (matrixType == "climate")
                        ConvertToMatrix(textureTiles, out textureArray[i]);
                    else if (matrixType == "trailExp" || matrixType == "trail")
                        ConvertToMatrix(textureTiles, out textureArray[i], true);
                    else PoliticData.ConvertToMatrix(textureTiles, out textureArray[i]);
                }
                else{
                    textureArray[i] = new int[MapsFile.TileDim * sizeModifier, MapsFile.TileDim * sizeModifier];
                }                
            }

            for (int x = 0; x < MapsFile.TileDim * 3 * sizeModifier; x++)
            {
                for (int y = 0; y < MapsFile.TileDim * 3 * sizeModifier; y++)
                {
                    int xTile = x / (MapsFile.TileDim * sizeModifier);
                    int yTile = y / (MapsFile.TileDim * sizeModifier);
                    int X = x % (MapsFile.TileDim * sizeModifier);
                    int Y = y % (MapsFile.TileDim * sizeModifier);

                    matrix[x, y] = textureArray[yTile * 3 + xTile][X, Y];
                }
            }

            return matrix;
        }
    }

    public static class PoliticData
    {
        #region Class Fields

        public static int[,] Politic;

        static PoliticData()
        {
            Politic = new int[MapsFile.TileDim * 3, MapsFile.TileDim * 3];
            Politic = ClimateData.GetTextureMatrix("politic");
        }

        #endregion

        public static int GetPoliticValue(int x, int y, bool convertToRegionIndex = true)
        {
            int regionIndex = 0;

            // Clamp X
            if (x < 0) x = 0;
            if (x >= MapsFile.WorldWidth) x = MapsFile.WorldWidth - 1;

            // Clamp Y
            if (y < 0) y = 0;
            if (y >= MapsFile.WorldHeight) y = MapsFile.WorldHeight - 1;

            // Convert to relative coordinates
            DFPosition currentMP = MapsFile.ConvertToRelative(x, y);
            x = currentMP.X;
            y = currentMP.Y;

            regionIndex = PoliticData.Politic[x, y];

            if (regionIndex == 0)
                return convertToRegionIndex ? MapsFile.OceanRegionIndex : 0;

            if (convertToRegionIndex)
            {
                regionIndex -= 128;
            }
            return regionIndex;
        }

        public static int GetAbsPoliticValue(int x, int y)
        {
            Texture2D textureTiles = new Texture2D(MapsFile.TileDim, MapsFile.TileDim);
            ImageConversion.LoadImage(textureTiles, Arena2Overlay.ReadAllBytes(Path.Combine(WorldMaps.tilesPath, "politic_" + (x / MapsFile.TileDim) + "_" + (y / MapsFile.TileDim) + ".png")));
            int[,] politic = new int[MapsFile.TileDim, MapsFile.TileDim];
            PoliticData.ConvertToMatrix(textureTiles, out politic);

            int value = politic[x % MapsFile.TileDim, y % MapsFile.TileDim];
            return value == 0 ? MapsFile.OceanRegionIndex : value - 128;
        }

        public static int ConvertMapIdToRegionIndex(ulong mapId)
        {
            DFPosition pos = WorldMaps.ConvertMapIdToDFPosition(mapId);
            return GetAbsPoliticValue(pos.X, pos.Y);
        }

        public static DFRegion.LocationTypes GetLocTypeFromMapId(ulong mapId, int locIndex, out byte townAttributes)
        {
            townAttributes = 0;
            DFPosition pos = WorldMaps.ConvertMapIdToDFPosition(mapId);
            if (!WorldMaps.HasLocation(pos.X, pos.Y, out MapSummary summaryOut))
                return DFRegion.LocationTypes.None;
            if (summaryOut.LocationType != DFRegion.LocationTypes.TownCity ||
                summaryOut.LocationType != DFRegion.LocationTypes.TownHamlet)
                return summaryOut.LocationType;
            townAttributes = GetTownAttributesFromMapId(mapId, locIndex);
            return summaryOut.LocationType;
        }

        public static byte GetTownAttributesFromMapId(ulong mapId, int locIndex)
        {
            DFPosition pos = WorldMaps.ConvertMapIdToDFPosition(mapId);
            return WorldMaps.WorldMap[WorldMaps.GetRelativeTile(pos.X, pos.Y)].Locations[locIndex].Exterior.ExteriorData.PortTownAndUnknown;
        }

        public static void ConvertToMatrix(Texture2D imageToTranslate, out int[,] matrix)
        {
            Color32[] grayscaleMap = imageToTranslate.GetPixels32();
            // byte[] buffer = imageToTranslate.GetRawTextureData();
            // Debug.Log("buffer.Length: " + buffer.Length);
            matrix = new int[imageToTranslate.width, imageToTranslate.height];
            for (int x = 0; x < imageToTranslate.width; x++)
            {
                for (int y = 0; y < imageToTranslate.height; y++)
                {
                    int offset = (((imageToTranslate.height - y - 1) * imageToTranslate.width) + x);

                    int value = 0;

                    if (grayscaleMap[offset].g == grayscaleMap[offset].r && grayscaleMap[offset].g == grayscaleMap[offset].b)
                        value = (int)grayscaleMap[offset].g;
                    else if (grayscaleMap[offset].g == 255 && grayscaleMap[offset].b == 255)
                        value = (int)grayscaleMap[offset].g + grayscaleMap[offset].r;
                    else if (grayscaleMap[offset].r == 255 && grayscaleMap[offset].b == 255)
                        value = (int)grayscaleMap[offset].g + 509;
                    matrix[x, y] = value;
                }
            }
        }
    }

    public static class WoodsData
    {
        #region Class Fields

        public static byte[,] Woods;

        static WoodsData()
        {
            Woods = new byte[MapsFile.TileDim * 3, MapsFile.TileDim * 3];
            Woods = GetTextureMatrix("woods");
        }

        #endregion

        public static Byte[] GetHeightMapValuesRange1Dim(int mapPixelX, int mapPixelY, int dim)
        {
            Byte[] dstData = new Byte[dim * dim];
            for (int y = 0; y < dim; y++)
            {
                for (int x = 0; x < dim; x++)
                {
                    dstData[x + (y * dim)] = GetHeightMapValue(mapPixelX + x, mapPixelY + y);
                }
            }
            return dstData;
        }

        public static Byte GetHeightMapValue(int mapPixelX, int mapPixelY)
        {
            // Clamp X
            if (mapPixelX < 0) mapPixelX = 0;
            if (mapPixelX >= MapsFile.WorldWidth) mapPixelX = MapsFile.WorldWidth - 1;

            // Clamp Y
            if (mapPixelY < 0) mapPixelY = 0;
            if (mapPixelY >= MapsFile.WorldHeight) mapPixelY = MapsFile.WorldHeight - 1;

            // Convert to relative coordinates
            DFPosition currentMP = MapsFile.ConvertToRelative(mapPixelX, mapPixelY);
            if (currentMP.X >= 0 && currentMP.Y >= 0 &&
                currentMP.X < WoodsData.Woods.GetLength(0) &&
                currentMP.Y < WoodsData.Woods.GetLength(1))
            {
                return WoodsData.Woods[currentMP.X, currentMP.Y];
            }

            // Outside the 3x3 cache around the player: read the absolute tile.
            byte[,] woods = GetWoodsTile(mapPixelX / MapsFile.TileDim, mapPixelY / MapsFile.TileDim);
            return woods[mapPixelX % MapsFile.TileDim, mapPixelY % MapsFile.TileDim];
        }

        static readonly Dictionary<int, byte[,]> woodsTileCache = new Dictionary<int, byte[,]>();

        static byte[,] GetWoodsTile(int tileX, int tileY)
        {
            int key = tileX + tileY * MapsFile.TileX;
            byte[,] woods;
            if (woodsTileCache.TryGetValue(key, out woods))
                return woods;

            string path = Path.Combine(WorldMaps.tilesPath, "woods_" + tileX + "_" + tileY + ".png");
            if (!Arena2Overlay.FileExists(path))
                woods = new byte[MapsFile.TileDim, MapsFile.TileDim];
            else
            {
                Texture2D textureTiles = new Texture2D(MapsFile.TileDim, MapsFile.TileDim);
                ImageConversion.LoadImage(textureTiles, Arena2Overlay.ReadAllBytes(path));
                ConvertToMatrix(textureTiles, out woods);
            }

            if (woodsTileCache.Count > 64)
                woodsTileCache.Clear();
            woodsTileCache[key] = woods;
            return woods;
        }

        public static void ConvertToMatrix(Texture2D imageToTranslate, out byte[,] matrix)
        {
            Color32[] grayscaleMap = imageToTranslate.GetPixels32();
            // byte[] buffer = imageToTranslate.GetRawTextureData();
            // Debug.Log("buffer.Length: " + buffer.Length);
            matrix = new byte[imageToTranslate.width, imageToTranslate.height];
            for (int x = 0; x < imageToTranslate.width; x++)
            {
                for (int y = 0; y < imageToTranslate.height; y++)
                {
                    int offset = (((imageToTranslate.height - y - 1) * imageToTranslate.width) + x);
                    byte value = grayscaleMap[offset].g;
                    matrix[x, y] = value;
                }
            }
        }

        public static byte[,] GetTextureMatrix(string matrixType = "woods")
        {
            DFPosition position = GameManager.Instance.PlayerGPS.CurrentMapPixel;
            int xPos = position.X / MapsFile.TileDim;
            int yPos = position.Y / MapsFile.TileDim;
            byte[,] matrix = new byte[MapsFile.TileDim * 3, MapsFile.TileDim * 3];
            byte[][,] textureArray = new byte[9][,];


            for (int i = 0; i < 9; i++)
            {
                int posX = xPos + (i % 3 - 1);
                int posY = yPos + (i / 3 - 1);
                if (posX < 0) posX = 0;
                if (posY < 0) posY = 0;
                if (posX >= MapsFile.TileX) posX = MapsFile.TileX - 1;
                if (posY >= MapsFile.TileY) posY = MapsFile.TileY - 1;

                string tilePath = Path.Combine(WorldMaps.tilesPath, matrixType + "_" + posX + "_" + posY + ".png");
                if (Arena2Overlay.FileExists(tilePath))
                {
                    Texture2D textureTiles = new Texture2D(MapsFile.TileDim, MapsFile.TileDim);
                    ImageConversion.LoadImage(textureTiles, Arena2Overlay.ReadAllBytes(tilePath));
                    ConvertToMatrix(textureTiles, out textureArray[i]);
                }
                else
                {
                    textureArray[i] = new byte[MapsFile.TileDim, MapsFile.TileDim];
                }
            }

            for (int x = 0; x < MapsFile.TileDim * 3; x++)
            {
                for (int y = 0; y < MapsFile.TileDim * 3; y++)
                {
                    int xTile = x / MapsFile.TileDim;
                    int yTile = y / MapsFile.TileDim;
                    int X = x % MapsFile.TileDim;
                    int Y = y % MapsFile.TileDim;

                    matrix[x, y] = textureArray[yTile * 3 + xTile][X, Y];
                }
            }

            return matrix;
        }
    }

    public static class WoodsLargeData
    {
        #region Class Variables

        public static byte[,] WoodsLarge;

        static WoodsLargeData()
        {
            WoodsLarge = new byte[MapsFile.TileDim * 15, MapsFile.TileDim * 15];
            WoodsLarge = GetTextureMatrix();
        }

        #endregion

        public static void ConvertToMatrix(Texture2D imageToTranslate, out byte[,] matrix)
        {
            Color32[] grayscaleMap = imageToTranslate.GetPixels32();
            // byte[] buffer = imageToTranslate.GetRawTextureData();
            // Debug.Log("grayscaleMap.Length: " + grayscaleMap.Length);
            matrix = new byte[MapsFile.TileDim * 5, MapsFile.TileDim * 5];
            for (int x = 0; x < MapsFile.TileDim * 5; x++)
            {
                for (int y = 0; y < MapsFile.TileDim * 5; y++)
                {
                    int offset = (((MapsFile.TileDim * 5 - y - 1) * (MapsFile.TileDim * 5)) + x);
                    byte value = grayscaleMap[offset].g;
                    matrix[x, y] = value;
                }
            }
        }

        public static byte[,] GetTextureMatrix(string matrixType = "woodsLarge")
        {
            DFPosition position = GameManager.Instance.PlayerGPS.CurrentMapPixel;
            // Debug.Log("position: " + position);
            int xPos = position.X / MapsFile.TileDim;
            int yPos = position.Y / MapsFile.TileDim;
            byte[,] matrix = new byte[MapsFile.TileDim * 3 * 5, MapsFile.TileDim * 3 * 5];
            byte[][,] textureArray = new byte[9][,];


            for (int i = 0; i < 9; i++)
            {
                int posX = xPos + (i % 3 - 1);
                int posY = yPos + (i / 3 - 1);
                if (posX < 0) posX = 0;
                if (posY < 0) posY = 0;
                if (posX >= MapsFile.TileX) posX = MapsFile.TileX - 1;
                if (posY >= MapsFile.TileY) posY = MapsFile.TileY - 1;

                string tilePath = Path.Combine(WorldMaps.tilesPath, matrixType + "_" + posX + "_" + posY + ".png");
                if (Arena2Overlay.FileExists(tilePath))
                {
                    Texture2D textureTiles = new Texture2D(MapsFile.TileDim * 5, MapsFile.TileDim * 5);
                    ImageConversion.LoadImage(textureTiles, Arena2Overlay.ReadAllBytes(tilePath));
                    ConvertToMatrix(textureTiles, out textureArray[i]);
                }
                else
                {
                    textureArray[i] = new byte[MapsFile.TileDim * 5, MapsFile.TileDim * 5];
                }
            }

            for (int x = 0; x < MapsFile.TileDim * 3 * 5; x++)
            {
                for (int y = 0; y < MapsFile.TileDim * 3 * 5; y++)
                {
                    int xTile = x / (MapsFile.TileDim * 5);
                    int yTile = y / (MapsFile.TileDim * 5);
                    int X = x % (MapsFile.TileDim * 5);
                    int Y = y % (MapsFile.TileDim * 5);

                    matrix[x, y] = textureArray[yTile * 3 + xTile][X, Y];
                }
            }

            return matrix;
        }

        public static byte[,] GetLargeHeightmapMatrix()
        {
            DFPosition position = GameManager.Instance.PlayerGPS.CurrentMapPixel;
            int xPos = position.X / MapsFile.TileDim;
            int yPos = position.Y / MapsFile.TileDim;
            byte[,] matrix = new byte[MapsFile.TileDim * 15, MapsFile.TileDim * 15];
            byte[][,] textureArray = new byte[9][,];


            for (int i = 0; i < 9; i++)
            {
                int posX = xPos + (i % 3 - 1);
                int posY = yPos + (i / 3 - 1);
                if (posX < 0) posX = 0;
                if (posY < 0) posY = 0;
                if (posX >= MapsFile.TileX) posX = MapsFile.TileX - 1;
                if (posY >= MapsFile.TileY) posY = MapsFile.TileY - 1;

                textureArray[i] = JsonConvert.DeserializeObject<byte[,]>(Arena2Overlay.ReadAllText(Path.Combine(WorldMaps.tilesPath, "woodsLarge_" + posX + "_" + posY + ".json")));
                // Texture2D textureTiles = new Texture2D(MapsFile.TileDim * 5, MapsFile.TileDim * 5);
                // ImageConversion.LoadImage(textureTiles, File.ReadAllBytes(Path.Combine(WorldMaps.tilesPath, "woodsLarge_" + posX + "_" + posY + ".json")));
                // ConvertToMatrix(textureTiles, out textureArray[i]);
            }

            for (int x = 0; x < MapsFile.TileDim * 15; x++)
            {
                for (int y = 0; y < MapsFile.TileDim * 15; y++)
                {
                    int xTile = x / (MapsFile.TileDim * 5);
                    int yTile = y / (MapsFile.TileDim * 5);
                    int X = x % (MapsFile.TileDim * 5);
                    int Y = y % (MapsFile.TileDim * 5);

                    matrix[x, y] = textureArray[yTile * 3 + xTile][X, Y];
                }
            }

            return matrix;
        }

        public static Byte[,] GetLargeHeightMapValuesRange(int mapPixelX, int mapPixelY, int dim)
        {
            const int offsetx = 1;
            const int offsety = 1;
            const int len = 3;

            Byte[,] dstData = new Byte[dim * len, dim * len];
            for (int y = 0; y < dim; y++)
            {
                for (int x = 0; x < dim; x++)
                {
                    // Get source 5x5 data
                    Byte[,] srcData = GetLargeMapData(mapPixelX + x, mapPixelY - y);

                    // Write 3x3 heightmap pixels to destination array
                    int startX = x * len;
                    int startY = y * len;
                    for (int iy = offsety; iy < offsety + len; iy++)
                    {
                        for (int ix = offsetx; ix < offsetx + len; ix++)
                        {
                            dstData[startX + ix - offsetx, startY + iy - offsety] = srcData[ix, 4 - iy];
                        }
                    }
                }
            }

            return dstData;
        }

        public static Byte[,] GetLargeMapData(int mapPixelX, int mapPixelY)
        {
            // Clamp X
            if (mapPixelX < 0) mapPixelX = 0;
            if (mapPixelX >= MapsFile.WorldWidth - 1) mapPixelX = MapsFile.WorldWidth - 1;

            // Clamp Y
            if (mapPixelY < 0) mapPixelY = 0;
            if (mapPixelY >= MapsFile.WorldHeight - 1) mapPixelY = MapsFile.WorldHeight - 1;

            // Offset directly to this pixel data
            // BinaryReader reader = managedFile.GetReader();
            // reader.BaseStream.Position = dataOffsets[mapPixelY * mapWidthValue + mapPixelX] + 22;

            DFPosition relativeCoordinates = MapsFile.ConvertToRelative(mapPixelX, mapPixelY);

            // Read 5x5 data
            Byte[,] data = new Byte[5, 5];
            int baseX = relativeCoordinates.X * 5;
            int baseY = relativeCoordinates.Y * 5;
            if (baseX >= 0 && baseY >= 0 &&
                baseX + 4 < WoodsLargeData.WoodsLarge.GetLength(0) &&
                baseY + 4 < WoodsLargeData.WoodsLarge.GetLength(1))
            {
                for (int y = 0; y < 5; y++)
                {
                    for (int x = 0; x < 5; x++)
                    {
                        data[x, y] = WoodsLargeData.WoodsLarge[baseX + x, baseY + y];
                    }
                }
                return data;
            }

            // Outside the 3x3 cache around the player: read the absolute tile.
            int tileX = mapPixelX / MapsFile.TileDim;
            int tileY = mapPixelY / MapsFile.TileDim;
            int localX = mapPixelX % MapsFile.TileDim;
            int localY = mapPixelY % MapsFile.TileDim;
            byte[,] tile = GetLargeWoodsTile(tileX, tileY);
            int tileBaseX = localX * 5;
            int tileBaseY = localY * 5;
            for (int y = 0; y < 5; y++)
            {
                for (int x = 0; x < 5; x++)
                {
                    data[x, y] = tile[tileBaseX + x, tileBaseY + y];
                }
            }
            return data;
        }

        static readonly Dictionary<int, byte[,]> largeWoodsTileCache = new Dictionary<int, byte[,]>();

        static byte[,] GetLargeWoodsTile(int tileX, int tileY)
        {
            int key = tileX + tileY * MapsFile.TileX;
            byte[,] tile;
            if (largeWoodsTileCache.TryGetValue(key, out tile))
                return tile;

            string path = Path.Combine(WorldMaps.tilesPath, "woodsLarge_" + tileX + "_" + tileY + ".png");
            if (!Arena2Overlay.FileExists(path))
                tile = new byte[MapsFile.TileDim * 5, MapsFile.TileDim * 5];
            else
            {
                Texture2D textureTiles = new Texture2D(MapsFile.TileDim * 5, MapsFile.TileDim * 5);
                ImageConversion.LoadImage(textureTiles, Arena2Overlay.ReadAllBytes(path));
                ConvertToMatrix(textureTiles, out tile);
            }

            if (largeWoodsTileCache.Count > 64)
                largeWoodsTileCache.Clear();
            largeWoodsTileCache[key] = tile;
            return tile;
        }
    }

    public static class WorldData
    {
        public static WorldSettings WorldSetting;

        static WorldData()
        {
            // while (!GameManager.Instance.IsReady)
            //     return;

            WorldSetting = JsonConvert.DeserializeObject<WorldSettings>(Arena2Overlay.ReadAllText(Path.Combine(DaggerfallUnity.Instance.MapsPath, "WorldData.json")));
        }
    }

    public class WorldSettings
    {
        public int regions;
        public string[] RegionNames;
        // public int WorldWidth;
        // public int WorldHeight;
        public int[] regionRaces;
        public int[] regionTemples;
        public int[] regionBorders;
        public int[][] regionInProvince;

        public WorldSettings()
        {
            // Regions = 62;
            // RegionNames = MapsFile.RegionNames;
            // WorldWidth = 1115;
            // WorldHeight = 932;
            // regionRaces = MapsFile.RegionRaces;
            // regionTemples = MapsFile.RegionTemples;
            // Debug.Log("WorldSettings set");
        }
    }

    public static class FactionsAtlas
    {
        public static Dictionary<int, FactionFile.FactionData> FactionDictionary = new Dictionary<int, FactionFile.FactionData>();
        public static Dictionary<string, int> FactionToId = new Dictionary<string, int>();

        static FactionsAtlas()
        {
            // while (!DaggerfallUnity.Instance.IsReady)
            //     return;

            FactionDictionary = JsonConvert.DeserializeObject<Dictionary<int, FactionFile.FactionData>>(Arena2Overlay.ReadAllText(Path.Combine(DaggerfallUnity.Instance.MapsPath, "Faction.json")));

            foreach (KeyValuePair<int, FactionFile.FactionData> faction in FactionDictionary)
            {
                if (!FactionToId.ContainsKey(faction.Value.name))
                    FactionToId.Add(faction.Value.name, faction.Key);
                else {
                    FactionToId.Add(faction.Value.name + "_(" + ((FactionFile.FactionIDs)faction.Value.parent).ToString() + ")", faction.Key);
                    int indexSwap = FactionToId[faction.Value.name];
                    FactionFile.FactionData factionSwap = FactionDictionary[indexSwap];
                    FactionToId.Remove(faction.Value.name);
                    FactionToId.Add(factionSwap.name + "_(" + ((FactionFile.FactionIDs)factionSwap.parent).ToString() + ")", indexSwap);
                }
            }
        }

        /// <summary>
        /// Gets faction data from faction ID.
        /// </summary>
        /// <param name="factionID">Faction ID.</param>
        /// <param name="factionDataOut">Receives faction data.</param>
        /// <returns>True if successful.</returns>
        public static bool GetFactionData(int factionID, out FactionFile.FactionData factionDataOut)
        {
            factionDataOut = new FactionFile.FactionData();
            if (FactionsAtlas.FactionDictionary.ContainsKey(factionID))
            {
                factionDataOut = FactionsAtlas.FactionDictionary[factionID];
                return true;
            }

            return false;
        }
    }
}