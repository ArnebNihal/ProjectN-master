using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace MapEditor
{
    /// <summary>
    /// Imports new canonical locations from the root locations.csv into Maps/Locations and
    /// backfills their RMB payloads. Existing canonical locations are preserved, except for
    /// explicitly configured moves/renames where the existing RMB payload is reused.
    /// </summary>
    public static class CanonicalLocationImporter
    {
        const string CsvFileName = "locations.csv";

        // Existing canonical entries whose old RMB payload should be moved to updated CSV coordinates.
        // Verkarth is the renamed version of the old canonical Velkarth entry.
        static readonly HashSet<string> MovedExistingLocations = new HashSet<string>(StringComparer.Ordinal)
        {
            "Orbas",
            "Wrothgaria",
            "Wind Keep",
            "Bangkorai Garrison",
            "Verkarth",
        };

        static readonly Dictionary<string, string> RenamedExistingLocations = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Verkarth", "Velkarth" },
        };

        struct TypeMapping
        {
            public DFRegion.LocationTypes LocationType;
            public DFRegion.DungeonTypes DungeonType;

            public TypeMapping(DFRegion.LocationTypes locationType, DFRegion.DungeonTypes dungeonType)
            {
                LocationType = locationType;
                DungeonType = dungeonType;
            }
        }

        static readonly Dictionary<string, TypeMapping> CsvTypeMap = new Dictionary<string, TypeMapping>(StringComparer.Ordinal)
        {
            { "Cemetery", new TypeMapping(DFRegion.LocationTypes.DungeonMinor, DFRegion.DungeonTypes.Cemetery) },
            { "City", new TypeMapping(DFRegion.LocationTypes.TownCity, DFRegion.DungeonTypes.NoDungeon) },
            { "Crypt", new TypeMapping(DFRegion.LocationTypes.DungeonLabyrinth, DFRegion.DungeonTypes.Crypt) },
            { "Desecrated Temple", new TypeMapping(DFRegion.LocationTypes.DungeonRuin, DFRegion.DungeonTypes.DesecratedTemple) },
            { "Farmstead", new TypeMapping(DFRegion.LocationTypes.HomeFarms, DFRegion.DungeonTypes.NoDungeon) },
            { "Giant Stronghold", new TypeMapping(DFRegion.LocationTypes.DungeonKeep, DFRegion.DungeonTypes.GiantStronghold) },
            { "Hamlet", new TypeMapping(DFRegion.LocationTypes.TownHamlet, DFRegion.DungeonTypes.NoDungeon) },
            { "Human Stronghold", new TypeMapping(DFRegion.LocationTypes.DungeonKeep, DFRegion.DungeonTypes.HumanStronghold) },
            { "Laboratory", new TypeMapping(DFRegion.LocationTypes.DungeonKeep, DFRegion.DungeonTypes.Laboratory) },
            { "Landmark", new TypeMapping(DFRegion.LocationTypes.ReligionCult, DFRegion.DungeonTypes.NoDungeon) },
            { "Mara Temple", new TypeMapping(DFRegion.LocationTypes.ReligionTemple, DFRegion.DungeonTypes.NoDungeon) },
            { "Mine", new TypeMapping(DFRegion.LocationTypes.DungeonRuin, DFRegion.DungeonTypes.Mine) },
            { "Natural Cave", new TypeMapping(DFRegion.LocationTypes.DungeonRuin, DFRegion.DungeonTypes.NaturalCave) },
            { "Ruined Castle", new TypeMapping(DFRegion.LocationTypes.DungeonKeep, DFRegion.DungeonTypes.RuinedCastle) },
            { "Shack", new TypeMapping(DFRegion.LocationTypes.HomePoor, DFRegion.DungeonTypes.NoDungeon) },
            { "Shrine", new TypeMapping(DFRegion.LocationTypes.ReligionCult, DFRegion.DungeonTypes.NoDungeon) },
            { "Tavern", new TypeMapping(DFRegion.LocationTypes.Tavern, DFRegion.DungeonTypes.NoDungeon) },
            { "Temple (Azura)", new TypeMapping(DFRegion.LocationTypes.ReligionTemple, DFRegion.DungeonTypes.NoDungeon) },
            { "Vampire Haunt", new TypeMapping(DFRegion.LocationTypes.DungeonKeep, DFRegion.DungeonTypes.VampireHaunt) },
            { "Village", new TypeMapping(DFRegion.LocationTypes.TownVillage, DFRegion.DungeonTypes.NoDungeon) },
            { "Witch Coven", new TypeMapping(DFRegion.LocationTypes.Coven, DFRegion.DungeonTypes.NoDungeon) },
        };

        class CsvRow
        {
            public int Id;
            public string Name;
            public int X;
            public int Y;
            public string TypeName;
            public bool IsCapital;
            public TypeMapping Type;
            public int TileId;
            public int RegionIndex;
            public string RegionName;
            public int RawPolitic;
            public ulong MapId;
        }

        public class ImportResult
        {
            public int CsvRowCount;
            public int NewLocationCount;
            public int MovedExistingCount;
            public int RenamedExistingCount;
            public int PreservedExistingCount;
            public int TilesWritten;
            public string BackupDirectory;
            public List<int> CanonicalTileIds = new List<int>();
        }

        [MenuItem("Daggerfall Tools/Canonical Locations/Import New Locations From locations.csv")]
        public static void ImportAndBackfillFromCsv()
        {
            ImportResult result = ImportNewLocationsFromCsv();
            GenerateLocationsWindow.RunCanonicalRmbBackfill();
            RebuildCanonicalMapIndex(result.CanonicalTileIds);
            LocationTileIO.RebuildGeneratedIndex(Worldmaps.mapPath);
        }

        public static ImportResult ImportNewLocationsFromCsv()
        {
            string csvPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", CsvFileName));
            if (!File.Exists(csvPath))
                throw new FileNotFoundException("Canonical locations.csv is missing: " + csvPath, csvPath);

            string worldDataPath = Path.Combine(Worldmaps.mapPath, "WorldData.json");
            if (!File.Exists(worldDataPath))
                throw new FileNotFoundException("WorldData.json is missing: " + worldDataPath, worldDataPath);
            WorldSettings worldSettings = JsonConvert.DeserializeObject<WorldSettings>(File.ReadAllText(worldDataPath));
            if (worldSettings == null || worldSettings.RegionNames == null)
                throw new InvalidDataException("WorldData.json did not contain RegionNames.");

            Dictionary<string, CsvRow> rowsByName = LoadAndValidateCsvRows(csvPath, worldSettings);
            List<CsvRow> rows = rowsByName.Values.OrderBy(r => r.Id).ToList();
            Dictionary<string, int> csvIdByName = rowsByName.ToDictionary(p => p.Key, p => p.Value.Id, StringComparer.Ordinal);

            // Load every existing non-empty canonical tile directly from disk.
            Dictionary<int, WorldMap> canonicalTiles = new Dictionary<int, WorldMap>();
            HashSet<int> canonicalTileIds = new HashSet<int>();
            foreach (string path in Directory.GetFiles(Worldmaps.locationsPath, "map*.json"))
            {
                if (new FileInfo(path).Length <= 200)
                    continue;
                string fileName = Path.GetFileName(path);
                int tileId;
                if (fileName.Length < 8 || !int.TryParse(fileName.Substring(3, 5), out tileId))
                    continue;
                WorldMap existing = LoadCanonicalTileStrict(tileId);
                if (existing.MapNames != null && existing.MapNames.Length > 0)
                {
                    canonicalTiles[tileId] = existing;
                    canonicalTileIds.Add(tileId);
                }
            }
            foreach (CsvRow row in rows)
            {
                canonicalTileIds.Add(row.TileId);
                if (!canonicalTiles.ContainsKey(row.TileId))
                    canonicalTiles[row.TileId] = LocationTileIO.EmptyTile(row.TileId);
            }
            canonicalTileIds.UnionWith(canonicalTiles.Keys);

            // Index existing canonical names and MapIds across all loaded tiles.
            Dictionary<string, KeyValuePair<int, int>> existingByName = new Dictionary<string, KeyValuePair<int, int>>(StringComparer.Ordinal);
            HashSet<ulong> existingMapIds = new HashSet<ulong>();
            foreach (KeyValuePair<int, WorldMap> pair in canonicalTiles)
            {
                WorldMap tile = pair.Value;
                ValidateTileShape(tile, pair.Key);
                for (int slot = 0; slot < tile.MapNames.Length; slot++)
                {
                    string name = tile.MapNames[slot];
                    if (string.IsNullOrEmpty(name))
                        throw new InvalidDataException("Canonical tile " + pair.Key + " slot " + slot + " has an empty name.");
                    if (existingByName.ContainsKey(name))
                        throw new InvalidDataException("Duplicate existing canonical location name: " + name);
                    existingByName.Add(name, new KeyValuePair<int, int>(pair.Key, slot));
                    if (!existingMapIds.Add(tile.MapTable[slot].MapId))
                        throw new InvalidDataException("Duplicate existing canonical MapId: " + tile.MapTable[slot].MapId);
                }
            }

            ImportResult result = new ImportResult();
            result.CsvRowCount = rows.Count;
            result.CanonicalTileIds = canonicalTileIds.OrderBy(x => x).ToList();

            string tempDirectory = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "Temp", "CanonicalLocationImport");
            string backupDirectory = Path.Combine(tempDirectory, "Backup");
            Directory.CreateDirectory(backupDirectory);
            result.BackupDirectory = backupDirectory;

            HashSet<int> touchedTileIds = new HashSet<int>();
            foreach (CsvRow row in rows)
            {
                string lookupName = row.Name;
                string oldAliasName = null;
                if (!existingByName.ContainsKey(lookupName) &&
                    RenamedExistingLocations.TryGetValue(row.Name, out oldAliasName) &&
                    existingByName.ContainsKey(oldAliasName))
                {
                    lookupName = oldAliasName;
                }

                KeyValuePair<int, int> existingLocation;
                if (existingByName.TryGetValue(lookupName, out existingLocation))
                {
                    int tileId = existingLocation.Key;
                    int slot = existingLocation.Value;
                    WorldMap tile = canonicalTiles[tileId];

                    if (!MovedExistingLocations.Contains(row.Name))
                    {
                        result.PreservedExistingCount++;
                        continue;
                    }

                    // Move/reuse the existing RMB payload. For Verkarth, this is also a rename from Velkarth.
                    if (row.TileId != tileId)
                        throw new InvalidOperationException("Refusing to move existing canonical location '" + lookupName +
                            "' across tiles (old tile " + tileId + ", new tile " + row.TileId + ").");

                    DFRegion.RegionMapTable table = tile.MapTable[slot];
                    if (table.LocationType != row.Type.LocationType || table.DungeonType != row.Type.DungeonType)
                        throw new InvalidOperationException("Refusing to move existing canonical location '" + lookupName + "' because its existing type (" +
                            table.LocationType + "/" + table.DungeonType + ") does not match CSV type " + row.TypeName + " (" +
                            row.Type.LocationType + "/" + row.Type.DungeonType + ").");

                    bool nameChanged = !string.Equals(tile.MapNames[slot], row.Name, StringComparison.Ordinal);
                    bool positionChanged = table.MapId != row.MapId;
                    if (!nameChanged && !positionChanged)
                    {
                        result.PreservedExistingCount++;
                        continue;
                    }

                    if (existingMapIds.Contains(row.MapId) && table.MapId != row.MapId)
                        throw new InvalidDataException("Cannot move '" + row.Name + "' to MapId " + row.MapId + ": another canonical location already uses it.");

                    DFLocation location = tile.Locations[slot];
                    if (!location.Loaded)
                        throw new InvalidOperationException("Refusing to move existing canonical location '" + tile.MapNames[slot] + "' because its payload is not loaded.");
                    if (location.HasDungeon && (location.Dungeon.RecordElement.Header.X == 0 || location.Dungeon.RecordElement.Header.Y == 0))
                        throw new InvalidOperationException("Existing dungeon payload for '" + tile.MapNames[slot] + "' is missing header coordinates.");

                    existingMapIds.Remove(table.MapId);
                    MoveExistingCanonicalLocation(ref tile, slot, row, tileId, ref location, ref table, worldSettings);
                    if (!existingMapIds.Add(row.MapId))
                        throw new InvalidDataException("Moved location MapId collided with an existing canonical MapId: " + row.MapId);

                    // Update name index so later CSV rows see the new canonical name.
                    existingByName.Remove(lookupName);
                    if (existingByName.ContainsKey(row.Name))
                        throw new InvalidDataException("Renaming '" + lookupName + "' to '" + row.Name + "' collided with another canonical name.");
                    existingByName.Add(row.Name, new KeyValuePair<int, int>(tileId, slot));

                    touchedTileIds.Add(tileId);
                    result.MovedExistingCount++;
                    if (nameChanged)
                        result.RenamedExistingCount++;
                    continue;
                }

                // Truly new canonical location: append an unloaded placeholder and let canonical backfill generate its RMB.
                if (existingMapIds.Contains(row.MapId))
                    throw new InvalidDataException("New canonical location '" + row.Name + "' collides with existing MapId " + row.MapId + ".");
                WorldMap targetTile = canonicalTiles[row.TileId];
                int newSlot = targetTile.MapNames.Length;
                if (newSlot > 0)
                {
                    int maxExistingCsvId;
                    bool hasComparableId = false;
                    maxExistingCsvId = int.MinValue;
                    for (int i = 0; i < targetTile.MapNames.Length; i++)
                    {
                        int existingCsvId;
                        if (csvIdByName.TryGetValue(targetTile.MapNames[i], out existingCsvId))
                        {
                            hasComparableId = true;
                            if (existingCsvId > maxExistingCsvId)
                                maxExistingCsvId = existingCsvId;
                        }
                    }
                    if (hasComparableId && row.Id <= maxExistingCsvId)
                        throw new InvalidOperationException("New canonical location '" + row.Name + "' has CSV id " + row.Id +
                            ", which is not greater than the highest existing CSV id " + maxExistingCsvId + " in tile " + row.TileId +
                            ". Inserting out-of-order new slots is not supported by this importer.");
                }

                AppendCanonicalPlaceholder(targetTile, row, row.TileId, newSlot);
                existingByName.Add(row.Name, new KeyValuePair<int, int>(row.TileId, newSlot));
                existingMapIds.Add(row.MapId);
                touchedTileIds.Add(row.TileId);
                result.NewLocationCount++;
            }

            // Rebuild lookups for all touched tiles and verify ordering/length invariants.
            List<int> touchedOrdered = touchedTileIds.OrderBy(x => x).ToList();
            foreach (int tileId in touchedOrdered)
            {
                WorldMap tile = canonicalTiles[tileId];
                RebuildTileLookups(tile);
                ValidateTileShape(tile, tileId);
                ValidateTileCsvOrder(tile, tileId, csvIdByName);
            }

            // Write only after all rows have been validated and applied in memory.
            foreach (int tileId in touchedOrdered)
            {
                string canonicalPath = LocationTileIO.GetCanonicalPath(Worldmaps.mapPath, tileId);
                string backupPath = Path.Combine(backupDirectory, "map" + tileId.ToString("00000") + ".json");
                if (!File.Exists(backupPath))
                    File.Copy(canonicalPath, backupPath, true);

                WorldMap tile = canonicalTiles[tileId];
                string json = JsonConvert.SerializeObject(tile, new JsonSerializerSettings { ReferenceLoopHandling = ReferenceLoopHandling.Ignore });
                File.WriteAllText(canonicalPath, json);
            }
            result.TilesWritten = touchedOrdered.Count;

            // Force backfill to reload merged tiles from disk so newly non-empty tiles are discovered.
            Worldmaps.Worldmap = null;
            Worldmaps.mapDict = null;

            string reportPath = Path.Combine(tempDirectory, "ImportReport.json");
            File.WriteAllText(reportPath, JsonConvert.SerializeObject(result, Formatting.Indented));
            Debug.Log("Canonical location import complete: CSV rows=" + result.CsvRowCount +
                ", new=" + result.NewLocationCount +
                ", moved=" + result.MovedExistingCount +
                " (renamed=" + result.RenamedExistingCount + ")" +
                ", preserved existing=" + result.PreservedExistingCount +
                ", tiles written=" + result.TilesWritten +
                "; backups=" + backupDirectory + "; report=" + reportPath);
            return result;
        }

        static void MoveExistingCanonicalLocation(
            ref WorldMap tile,
            int slot,
            CsvRow row,
            int tileId,
            ref DFLocation location,
            ref DFRegion.RegionMapTable table,
            WorldSettings worldSettings)
        {
            string newName = row.Name;
            int x = row.X;
            int y = row.Y;
            DFPosition lonLat = MapsFile.MapPixelToLongitudeLatitude(x, y);

            table.MapId = row.MapId;
            table.Latitude = lonLat.Y;
            table.Longitude = lonLat.X;

            location.Loaded = true;
            location.Name = newName;
            location.RegionIndex = row.RegionIndex;
            location.RegionName = row.RegionName;
            location.Politic = row.RawPolitic;
            location.Climate = MapsFile.GetWorldClimateSettings(ClimateInfo.Climate[x, y]);
            location.LocationIndex = slot;
            location.AbsTileIndex = tileId;
            location.RelTileIndex = 0;
            location.MapTableData = table;

            DFLocation.ExteriorData extData = location.Exterior.ExteriorData;
            int width = extData.Width;
            int height = extData.Height;
            if (width < 1 || height < 1 || width > 8 || height > 8)
                throw new InvalidOperationException("Existing canonical location '" + newName + "' has invalid exterior size " + width + "x" + height + ".");

            int headerX = x * MapsFile.WorldMapTerrainDim + (8 - width) * 2048;
            int headerY = (y * MapsFile.WorldMapTerrainDim + (8 - height) * 2048) + 1;

            DFLocation.LocationRecordElementHeader exteriorHeader = location.Exterior.RecordElement.Header;
            exteriorHeader.X = headerX;
            exteriorHeader.Y = headerY;
            exteriorHeader.Unknown2 = (uint)slot;
            exteriorHeader.LocationName = newName;
            location.Exterior.RecordElement.Header = exteriorHeader;

            extData.AnotherName = newName;
            extData.MapId = row.MapId;
            location.Exterior.ExteriorData = extData;

            if (location.HasDungeon)
            {
                DFLocation.LocationDungeon dungeon = location.Dungeon;
                DFLocation.LocationRecordElementHeader dungeonHeader = dungeon.RecordElement.Header;
                dungeonHeader.X = headerX;
                dungeonHeader.Y = headerY;
                dungeonHeader.Unknown2 = 0;
                dungeonHeader.LocationName = newName;
                dungeon.RecordElement.Header = dungeonHeader;
                location.Dungeon = dungeon;
            }

            tile.MapNames[slot] = newName;
            tile.MapTable[slot] = table;
            tile.Locations[slot] = location;
        }

        static void AppendCanonicalPlaceholder(WorldMap tile, CsvRow row, int tileId, int slot)
        {
            List<string> names = new List<string>(tile.MapNames ?? new string[0]);
            List<DFRegion.RegionMapTable> tables = new List<DFRegion.RegionMapTable>(tile.MapTable ?? new DFRegion.RegionMapTable[0]);
            List<DFLocation> locations = new List<DFLocation>(tile.Locations ?? new DFLocation[0]);
            while (locations.Count < names.Count)
                locations.Add(new DFLocation());

            DFRegion.RegionMapTable marker = new DFRegion.RegionMapTable();
            marker.MapId = row.MapId;
            DFPosition lonLat = MapsFile.MapPixelToLongitudeLatitude(row.X, row.Y);
            marker.Latitude = lonLat.Y;
            marker.Longitude = lonLat.X;
            marker.LocationType = row.Type.LocationType;
            marker.DungeonType = row.Type.DungeonType;
            marker.Discovered = true;
            marker.Key = 0;
            marker.LocationId = 0;

            DFLocation placeholder = new DFLocation();
            placeholder.Loaded = false;
            placeholder.Name = row.Name;
            placeholder.RegionIndex = row.RegionIndex;
            placeholder.RegionName = row.RegionName;
            placeholder.Politic = row.RawPolitic;
            placeholder.Climate = MapsFile.GetWorldClimateSettings(ClimateInfo.Climate[row.X, row.Y]);
            placeholder.MapTableData = marker;
            placeholder.LocationIndex = slot;
            placeholder.AbsTileIndex = tileId;
            placeholder.RelTileIndex = 0;
            placeholder.HasDungeon = false;
            placeholder.Exterior.RecordElement.Header.X = row.X * 32768;
            placeholder.Exterior.RecordElement.Header.Y = row.Y * 32768;
            placeholder.Exterior.RecordElement.Header.IsExterior = 32768;
            placeholder.Exterior.RecordElement.Header.LocationName = row.Name;
            placeholder.Exterior.ExteriorData.AnotherName = row.Name;
            placeholder.Exterior.ExteriorData.MapId = row.MapId;
            placeholder.Exterior.ExteriorData.Width = 1;
            placeholder.Exterior.ExteriorData.Height = 1;
            placeholder.Exterior.ExteriorData.BlockNames = new string[0];
            placeholder.Dungeon.Header.BlockCount = 0;
            placeholder.Dungeon.Blocks = new DFLocation.DungeonBlock[0];

            names.Add(row.Name);
            tables.Add(marker);
            locations.Add(placeholder);
            tile.Name = string.IsNullOrEmpty(tile.Name) ? tileId.ToString() : tile.Name;
            tile.LocationCount = names.Count;
            tile.MapNames = names.ToArray();
            tile.MapTable = tables.ToArray();
            tile.Locations = locations.ToArray();
            tile.MapIdLookup = tile.MapIdLookup ?? new Dictionary<ulong, int>();
            tile.MapNameLookup = tile.MapNameLookup ?? new Dictionary<string, int>();
        }

        static void RebuildTileLookups(WorldMap tile)
        {
            int count = tile.MapNames != null ? tile.MapNames.Length : 0;
            Dictionary<ulong, int> mapIdLookup = new Dictionary<ulong, int>();
            Dictionary<string, int> mapNameLookup = new Dictionary<string, int>();
            for (int i = 0; i < count; i++)
            {
                DFRegion.RegionMapTable table = tile.MapTable[i];
                if (!mapIdLookup.ContainsKey(table.MapId))
                    mapIdLookup.Add(table.MapId, i);
                if (!string.IsNullOrEmpty(tile.MapNames[i]) && !mapNameLookup.ContainsKey(tile.MapNames[i]))
                    mapNameLookup.Add(tile.MapNames[i], i);
            }
            tile.LocationCount = count;
            tile.MapIdLookup = mapIdLookup;
            tile.MapNameLookup = mapNameLookup;
        }

        static Dictionary<string, CsvRow> LoadAndValidateCsvRows(string csvPath, WorldSettings worldSettings)
        {
            Dictionary<string, CsvRow> rowsByName = new Dictionary<string, CsvRow>(StringComparer.Ordinal);
            HashSet<int> ids = new HashSet<int>();
            string[] lines = File.ReadAllLines(csvPath);
            if (lines.Length == 0)
                throw new InvalidDataException("locations.csv is empty.");

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (string.IsNullOrEmpty(line))
                    continue;
                string[] parts = line.Split(',');
                if (parts.Length < 6)
                    throw new InvalidDataException("Malformed locations.csv row " + (i + 1) + ": " + line);

                CsvRow row = new CsvRow();
                if (!int.TryParse(parts[0].Trim(), out row.Id) ||
                    !int.TryParse(parts[2].Trim(), out row.X) ||
                    !int.TryParse(parts[3].Trim(), out row.Y))
                    throw new InvalidDataException("Malformed numeric field in locations.csv row " + (i + 1) + ": " + line);

                row.Name = parts[1].Trim();
                row.TypeName = parts[4].Trim();
                string capital = parts[5].Trim();
                row.IsCapital = string.Equals(capital, "true", StringComparison.OrdinalIgnoreCase) || capital == "1";

                if (string.IsNullOrEmpty(row.Name))
                    throw new InvalidDataException("locations.csv row " + (i + 1) + " has an empty name.");
                if (!ids.Add(row.Id))
                    throw new InvalidDataException("Duplicate id in locations.csv: " + row.Id);
                if (rowsByName.ContainsKey(row.Name))
                    throw new InvalidDataException("Duplicate name in locations.csv: " + row.Name);
                if (row.X < 0 || row.X >= MapsFile.MaxMapPixelX || row.Y < 0 || row.Y >= MapsFile.MaxMapPixelY)
                    throw new InvalidDataException("locations.csv row " + (i + 1) + " ('" + row.Name + "') is outside the world bounds: " + row.X + "," + row.Y);
                if (!CsvTypeMap.TryGetValue(row.TypeName, out row.Type))
                    throw new InvalidDataException("Unsupported locations.csv type '" + row.TypeName + "' for '" + row.Name + "'.");

                row.TileId = (row.X / MapsFile.TileDim) + (row.Y / MapsFile.TileDim) * MapsFile.TileX;
                row.MapId = (ulong)(row.Y * MapsFile.MaxMapPixelX + row.X);
                row.RegionIndex = PoliticInfo.ConvertMapPixelToRegionIndex(row.X, row.Y);
                row.RawPolitic = PoliticInfo.Politic[row.X, row.Y];
                if (row.RegionIndex == MapsFile.OceanRegionIndex || row.RegionIndex < 0 || row.RegionIndex >= worldSettings.RegionNames.Length)
                    throw new InvalidDataException("locations.csv row " + (i + 1) + " ('" + row.Name + "') is not inside a valid region (pixel " + row.X + "," + row.Y + ").");
                if (row.RawPolitic != row.RegionIndex + 128)
                    throw new InvalidDataException("locations.csv row " + (i + 1) + " ('" + row.Name + "') politic value " + row.RawPolitic + " does not match region " + row.RegionIndex + ".");
                row.RegionName = worldSettings.RegionNames[row.RegionIndex];
                if (string.IsNullOrEmpty(row.RegionName))
                    throw new InvalidDataException("Region " + row.RegionIndex + " has no name in WorldData.json.");

                rowsByName.Add(row.Name, row);
            }
            return rowsByName;
        }

        static void ValidateTileShape(WorldMap tile, int tileId)
        {
            int count = tile.MapNames != null ? tile.MapNames.Length : 0;
            if (tile.LocationCount != count || tile.MapTable == null || tile.MapTable.Length != count)
                throw new InvalidDataException("Canonical tile " + tileId + " has inconsistent LocationCount/MapNames/MapTable lengths.");
            if (tile.Locations != null && tile.Locations.Length != 0 && tile.Locations.Length != count)
                throw new InvalidDataException("Canonical tile " + tileId + " has Locations length " + (tile.Locations == null ? -1 : tile.Locations.Length) + " but expected " + count + ".");
            if (count > 0 && (tile.Locations == null || tile.Locations.Length != count))
                throw new InvalidDataException("Canonical tile " + tileId + " has no Locations array matching its " + count + " entries.");
        }

        static void ValidateTileCsvOrder(WorldMap tile, int tileId, Dictionary<string, int> csvIdByName)
        {
            int previousId = int.MinValue;
            for (int i = 0; i < tile.MapNames.Length; i++)
            {
                int csvId;
                if (!csvIdByName.TryGetValue(tile.MapNames[i], out csvId))
                    throw new InvalidDataException("Canonical location '" + tile.MapNames[i] + "' in tile " + tileId + " does not exist in locations.csv after import.");
                if (csvId <= previousId)
                    throw new InvalidDataException("Canonical tile " + tileId + " is not ordered by ascending CSV id at slot " + i + " ('" + tile.MapNames[i] + "').");
                previousId = csvId;
            }
        }

        static WorldMap LoadCanonicalTileStrict(int tileId)
        {
            string path = LocationTileIO.GetCanonicalPath(Worldmaps.mapPath, tileId);
            if (!File.Exists(path))
                throw new FileNotFoundException("Canonical location tile is missing: " + path, path);
            try
            {
                WorldMap tile = JsonConvert.DeserializeObject<WorldMap>(File.ReadAllText(path));
                if (tile == null)
                    throw new InvalidDataException("Canonical location tile deserialized to null: " + path);
                return tile;
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("Failed to read canonical location tile " + path + ": " + ex.Message, ex);
            }
        }

        public static void RebuildCanonicalMapIndex(IEnumerable<int> canonicalTileIds)
        {
            Dictionary<string, DaggerfallConnect.Arena2.MapSummary> index = new Dictionary<string, DaggerfallConnect.Arena2.MapSummary>();
            foreach (int tileId in canonicalTileIds.Distinct().OrderBy(x => x))
            {
                WorldMap canonical = LoadCanonicalTileStrict(tileId);
                int count = canonical.MapNames != null ? canonical.MapNames.Length : 0;
                for (int slot = 0; slot < count; slot++)
                {
                    DFRegion.RegionMapTable table = canonical.MapTable[slot];
                    DaggerfallConnect.Arena2.MapSummary summary = new DaggerfallConnect.Arena2.MapSummary();
                    summary.ID = table.MapId;
                    summary.MapID = table.MapId;
                    summary.RegionIndex = canonical.Locations != null && slot < canonical.Locations.Length ? canonical.Locations[slot].RegionIndex : -1;
                    summary.TileIndex = tileId;
                    summary.MapIndex = slot;
                    summary.LocationType = table.LocationType;
                    summary.DungeonType = table.DungeonType;
                    summary.Discovered = table.Discovered;
                    summary.Name = canonical.MapNames[slot];
                    index[table.MapId.ToString()] = summary;
                }
            }

            string indexPath = Path.Combine(Worldmaps.mapPath, "mapDictOld.json");
            File.WriteAllText(indexPath, JsonConvert.SerializeObject(index));
            Debug.Log("Canonical map index rebuilt: " + index.Count + " locations from " + canonicalTileIds.Distinct().Count() + " tiles.");
        }
    }
}
