// ProjectN location tile overlay helpers.
// Canonical hand-authored locations stay in Maps/Locations.
// Generated filler locations live in Maps/GeneratedLocations and are merged in memory.

using System;
using System.Collections.Generic;
using System.IO;
using DaggerfallConnect;
using DaggerfallConnect.Utility;
using Newtonsoft.Json;

namespace DaggerfallConnect.Arena2
{
    public class GeneratedLocationEntry
    {
        public int OwnerRegionIndex;
        public string Name;
        public DFRegion.RegionMapTable MapTable;
        public DFLocation Location;
    }

    public class GeneratedLocationFile
    {
        public int SchemaVersion = 1;
        public int TileId;
        public List<GeneratedLocationEntry> Entries = new List<GeneratedLocationEntry>();
    }

    public static class LocationTileIO
    {
        public static string GetCanonicalPath(string mapsPath, int tileIndex)
        {
            return Path.Combine(mapsPath, "Locations", "map" + tileIndex.ToString("00000") + ".json");
        }

        public static string GetGeneratedPath(string mapsPath, int tileIndex)
        {
            return Path.Combine(mapsPath, "GeneratedLocations", "map" + tileIndex.ToString("00000") + ".json");
        }

        public static WorldMap EmptyTile(int tileIndex)
        {
            return new WorldMap
            {
                Name = tileIndex.ToString(),
                LocationCount = 0,
                MapNames = new string[0],
                MapTable = new DFRegion.RegionMapTable[0],
                MapIdLookup = new Dictionary<ulong, int>(),
                MapNameLookup = new Dictionary<string, int>(),
                Locations = new DFLocation[0],
            };
        }

        public static WorldMap LoadCanonicalTile(string mapsPath, int tileIndex)
        {
            string path = GetCanonicalPath(mapsPath, tileIndex);
            if (!Arena2Overlay.FileExists(path))
                return EmptyTile(tileIndex);

            try
            {
                WorldMap map = JsonConvert.DeserializeObject<WorldMap>(Arena2Overlay.ReadAllText(path));
                return map ?? EmptyTile(tileIndex);
            }
            catch
            {
                return EmptyTile(tileIndex);
            }
        }

        public static GeneratedLocationFile LoadGeneratedFile(string mapsPath, int tileIndex)
        {
            string path = GetGeneratedPath(mapsPath, tileIndex);
            if (!Arena2Overlay.FileExists(path))
                return null;

            try
            {
                return JsonConvert.DeserializeObject<GeneratedLocationFile>(Arena2Overlay.ReadAllText(path));
            }
            catch
            {
                return null;
            }
        }

        public static void SaveGeneratedFile(string mapsPath, int tileIndex, GeneratedLocationFile file)
        {
            string path = GetGeneratedPath(mapsPath, tileIndex);
            string dir = Path.GetDirectoryName(path);
            if (!Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            if (file == null || file.Entries == null || file.Entries.Count == 0)
            {
                if (File.Exists(path))
                    File.Delete(path);
                return;
            }

            file.SchemaVersion = 1;
            file.TileId = tileIndex;
            File.WriteAllText(path, JsonConvert.SerializeObject(file));
        }

        static readonly Dictionary<string, string[]> regionNameCache = new Dictionary<string, string[]>();

        static string[] GetRegionNames(string mapsPath)
        {
            if (string.IsNullOrEmpty(mapsPath))
                return null;
            string[] names;
            if (regionNameCache.TryGetValue(mapsPath, out names))
                return names;
            try
            {
                string worldDataPath = Path.Combine(mapsPath, "WorldData.json");
                if (Arena2Overlay.FileExists(worldDataPath))
                {
                    WorldSettings settings = JsonConvert.DeserializeObject<WorldSettings>(Arena2Overlay.ReadAllText(worldDataPath));
                    if (settings != null)
                        names = settings.RegionNames;
                }
            }
            catch
            {
                names = null;
            }
            regionNameCache[mapsPath] = names;
            return names;
        }

        public static WorldMap LoadMergedTile(string mapsPath, int tileIndex)
        {
            WorldMap canon = LoadCanonicalTile(mapsPath, tileIndex);
            GeneratedLocationFile generated = LoadGeneratedFile(mapsPath, tileIndex);
            return Merge(canon, generated, mapsPath);
        }

        public static WorldMap Merge(WorldMap canon, GeneratedLocationFile generated)
        {
            return Merge(canon, generated, null);
        }

        public static WorldMap Merge(WorldMap canon, GeneratedLocationFile generated, string mapsPath)
        {
            string[] regionNames = GetRegionNames(mapsPath);
            if (canon == null)
                canon = EmptyTile(0);

            List<string> names = canon.MapNames != null ? new List<string>(canon.MapNames) : new List<string>();
            List<DFRegion.RegionMapTable> tables = canon.MapTable != null ? new List<DFRegion.RegionMapTable>(canon.MapTable) : new List<DFRegion.RegionMapTable>();
            int canonCount = Math.Min(names.Count, tables.Count);
            if (names.Count > canonCount) names.RemoveRange(canonCount, names.Count - canonCount);
            if (tables.Count > canonCount) tables.RemoveRange(canonCount, tables.Count - canonCount);

            DFLocation[] oldLocations = canon.Locations ?? new DFLocation[0];
            List<DFLocation> locations = new List<DFLocation>(canonCount);
            for (int i = 0; i < canonCount; i++)
            {
                if (i < oldLocations.Length && !string.IsNullOrEmpty(oldLocations[i].Name))
                {
                    DFLocation existing = oldLocations[i];
                    existing.Loaded = existing.Loaded && i < oldLocations.Length;
                    existing.Name = names[i];
                    existing.MapTableData = tables[i];
                    locations.Add(existing);
                }
                else
                    locations.Add(CreatePlaceholder(names[i], tables[i]));
            }

            Dictionary<ulong, int> canonicalIndex = new Dictionary<ulong, int>();
            for (int i = 0; i < tables.Count; i++)
            {
                if (!canonicalIndex.ContainsKey(tables[i].MapId))
                    canonicalIndex.Add(tables[i].MapId, i);
            }

            if (generated != null && generated.Entries != null)
            {
                foreach (GeneratedLocationEntry entry in generated.Entries)
                {
                    if (entry == null || entry.Location.Name == null && entry.Name == null && entry.MapTable.MapId == 0)
                        continue;

                    DFLocation loc = entry.Location;
                    if (!loc.Loaded)
                        continue;
                    if (string.IsNullOrEmpty(loc.Name))
                        loc.Name = entry.Name;
                    loc.RegionIndex = entry.OwnerRegionIndex;
                    if (loc.Politic == 0)
                        loc.Politic = entry.OwnerRegionIndex + 128;
                    if (regionNames != null && entry.OwnerRegionIndex >= 0 && entry.OwnerRegionIndex < regionNames.Length && string.IsNullOrEmpty(loc.RegionName))
                        loc.RegionName = regionNames[entry.OwnerRegionIndex];
                    if (loc.MapTableData.MapId == 0)
                        loc.MapTableData = entry.MapTable;

                    int existingIndex;
                    if (canonicalIndex.TryGetValue(entry.MapTable.MapId, out existingIndex))
                    {
                        // Canonical loaded location always wins. A generated entry may fill a marker-only canonical slot.
                        if (!locations[existingIndex].Loaded)
                        {
                            bool hasMarkerRecord = existingIndex < oldLocations.Length && !string.IsNullOrEmpty(oldLocations[existingIndex].Name);
                            DFLocation marker = hasMarkerRecord ? oldLocations[existingIndex] : new DFLocation();
                            loc.Name = names[existingIndex];
                            loc.MapTableData = tables[existingIndex];
                            if (hasMarkerRecord && !string.IsNullOrEmpty(marker.RegionName))
                                loc.RegionName = marker.RegionName;
                            if (hasMarkerRecord && marker.RegionIndex >= 0)
                                loc.RegionIndex = marker.RegionIndex;
                            if (hasMarkerRecord && marker.Politic != 0)
                                loc.Politic = marker.Politic;
                            loc.Exterior.RecordElement.Header.LocationId = tables[existingIndex].LocationId;
                            loc.Exterior.RecordElement.Header.LocationName = names[existingIndex];
                            loc.Exterior.ExteriorData.LocationId = tables[existingIndex].LocationId;
                            loc.Exterior.ExteriorData.MapId = tables[existingIndex].MapId;
                            loc.LocationIndex = existingIndex;
                            locations[existingIndex] = loc;
                        }
                        continue;
                    }

                    string name = string.IsNullOrEmpty(entry.Name) ? loc.Name : entry.Name;
                    if (string.IsNullOrEmpty(name))
                        continue;
                    if (canonicalIndex.ContainsKey(entry.MapTable.MapId))
                        continue;

                    int newIndex = names.Count;
                    loc.Name = name;
                    loc.MapTableData = entry.MapTable;
                    loc.LocationIndex = newIndex;
                    names.Add(name);
                    tables.Add(entry.MapTable);
                    locations.Add(loc);
                    canonicalIndex[entry.MapTable.MapId] = newIndex;
                }
            }

            Dictionary<ulong, int> mapIdLookup = new Dictionary<ulong, int>();
            Dictionary<string, int> mapNameLookup = new Dictionary<string, int>();
            for (int i = 0; i < names.Count; i++)
            {
                DFLocation loc = locations[i];
                loc.LocationIndex = i;
                locations[i] = loc;
                if (!mapIdLookup.ContainsKey(tables[i].MapId))
                    mapIdLookup.Add(tables[i].MapId, i);
                if (!string.IsNullOrEmpty(names[i]) && !mapNameLookup.ContainsKey(names[i]))
                    mapNameLookup.Add(names[i], i);
            }

            string tileName = string.IsNullOrEmpty(canon.Name) ? "0" : canon.Name;
            return new WorldMap
            {
                Name = tileName,
                LocationCount = names.Count,
                MapNames = names.ToArray(),
                MapTable = tables.ToArray(),
                MapIdLookup = mapIdLookup,
                MapNameLookup = mapNameLookup,
                Locations = locations.ToArray(),
            };
        }

        static DFLocation CreatePlaceholder(string name, DFRegion.RegionMapTable table)
        {
            DFLocation placeholder = new DFLocation();
            DFPosition pos = new DFPosition((int)(table.MapId % MapsFile.MaxMapPixelX), (int)(table.MapId / MapsFile.MaxMapPixelX));
            placeholder.Loaded = false;
            placeholder.Name = name;
            placeholder.MapTableData = table;
            placeholder.RegionIndex = -1;
            placeholder.Politic = 0;
            placeholder.Exterior.RecordElement.Header.X = pos.X * 32768;
            placeholder.Exterior.RecordElement.Header.Y = pos.Y * 32768;
            placeholder.Exterior.RecordElement.Header.IsExterior = 32768;
            placeholder.Exterior.RecordElement.Header.LocationId = table.LocationId;
            placeholder.Exterior.RecordElement.Header.LocationName = name;
            placeholder.Exterior.ExteriorData.AnotherName = name;
            placeholder.Exterior.ExteriorData.MapId = table.MapId;
            placeholder.Exterior.ExteriorData.LocationId = table.LocationId;
            placeholder.Exterior.ExteriorData.Width = 1;
            placeholder.Exterior.ExteriorData.Height = 1;
            placeholder.Exterior.ExteriorData.BlockNames = new string[0];
            placeholder.Dungeon.Header.BlockCount = 0;
            placeholder.Dungeon.Blocks = new DFLocation.DungeonBlock[0];
            return placeholder;
        }

        public static void RebuildGeneratedIndex(string mapsPath)
        {
            string generatedDir = Path.Combine(mapsPath, "GeneratedLocations");
            Dictionary<string, MapSummary> generatedIndex = new Dictionary<string, MapSummary>();
            if (Arena2Overlay.DirectoryExists(generatedDir))
            {
                foreach (string path in Arena2Overlay.GetFiles(generatedDir, "map*.json"))
                {
                    string fileName = Path.GetFileName(path);
                    int tileIndex;
                    if (fileName.Length < 8 || !int.TryParse(fileName.Substring(3, 5), out tileIndex))
                        continue;

                    GeneratedLocationFile file;
                    try
                    {
                        file = JsonConvert.DeserializeObject<GeneratedLocationFile>(Arena2Overlay.ReadAllText(path));
                    }
                    catch
                    {
                        continue;
                    }
                    if (file == null || file.Entries == null)
                        continue;

                    WorldMap merged = LoadMergedTile(mapsPath, tileIndex);
                    WorldMap canon = LoadCanonicalTile(mapsPath, tileIndex);
                    foreach (GeneratedLocationEntry entry in file.Entries)
                    {
                        if (entry == null)
                            continue;
                        int mapIndex;
                        if (!merged.MapIdLookup.TryGetValue(entry.MapTable.MapId, out mapIndex))
                            continue;
                        // Loaded canonical entries are already in the canon index. Generated marker fills still get an entry.
                        int canonIndex;
                        if (canon.MapIdLookup != null && canon.MapIdLookup.TryGetValue(entry.MapTable.MapId, out canonIndex) &&
                            canon.Locations != null && canonIndex < canon.Locations.Length && canon.Locations[canonIndex].Loaded)
                            continue;

                        MapSummary summary = new MapSummary();
                        summary.ID = entry.MapTable.MapId;
                        summary.MapID = entry.MapTable.MapId;
                        summary.RegionIndex = entry.OwnerRegionIndex;
                        summary.TileIndex = tileIndex;
                        summary.MapIndex = mapIndex;
                        summary.LocationType = entry.MapTable.LocationType;
                        summary.DungeonType = entry.MapTable.DungeonType;
                        summary.Discovered = entry.MapTable.Discovered;
                        summary.Name = !string.IsNullOrEmpty(entry.Name) ? entry.Name : entry.Location.Name;
                        generatedIndex[entry.MapTable.MapId.ToString()] = summary;
                    }
                }
            }

            Directory.CreateDirectory(generatedDir);
            string indexPath = Path.Combine(generatedDir, "mapDictOld.json");
            File.WriteAllText(indexPath, JsonConvert.SerializeObject(generatedIndex));
        }

        public static Dictionary<ulong, MapSummary> LoadGeneratedIndex(string mapsPath)
        {
            bool loaded;
            return LoadGeneratedIndex(mapsPath, out loaded);
        }

        public static Dictionary<ulong, MapSummary> LoadGeneratedIndex(string mapsPath, out bool loaded)
        {
            loaded = false;
            Dictionary<ulong, MapSummary> result = new Dictionary<ulong, MapSummary>();
            string indexPath = Path.Combine(mapsPath, "GeneratedLocations", "mapDictOld.json");
            if (!Arena2Overlay.FileExists(indexPath))
                return result;
            try
            {
                Dictionary<string, MapSummary> raw = JsonConvert.DeserializeObject<Dictionary<string, MapSummary>>(Arena2Overlay.ReadAllText(indexPath));
                if (raw != null)
                {
                    foreach (KeyValuePair<string, MapSummary> pair in raw)
                    {
                        ulong id;
                        if (ulong.TryParse(pair.Key, out id))
                            result[id] = pair.Value;
                    }
                    loaded = true;
                }
            }
            catch
            {
                // Ignore invalid index; travel map falls back to merged tile data.
            }
            return result;
        }
    }
}
