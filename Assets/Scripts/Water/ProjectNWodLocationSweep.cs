// Project:         ProjectN
// License:         MIT (ProjectN)
//
// Development diagnostic: evaluates the WOD height target and water cells for
// every canonical location in locations.csv without building terrain tiles.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Utility;
using UnityEngine;

namespace DaggerfallWorkshop
{
    public static class ProjectNWodLocationSweep
    {
        const int MaxSamplesPerAxis = 24;

        struct Row
        {
            public string Name;
            public string Type;
            public int X;
            public int Y;
            public int Samples;
            public int WaterCells;
            public bool Port;
            public float NaturalAboveSeaMeters;
            public float TargetAboveSeaMeters;
            public float MaxAboveSeaMeters;
            public float MinAboveSeaMeters;
            public string Flag;
        }

        public static string Run()
        {
            DaggerfallUnity dfu = DaggerfallUnity.Instance;
            ITerrainSampler sampler = dfu.TerrainSampler;
            if (!ProjectNWodTerrain.Enabled || !(sampler is ProjectNTerrainSampler))
                return "wod_location_sweep: WOD terrain is not active.";

            string csvPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "locations.csv"));
            if (!File.Exists(csvPath))
                return "wod_location_sweep: locations.csv not found at " + csvPath;
            string mapsPath = Path.Combine(dfu.Arena2Path, "Maps");
            if (!Directory.Exists(Path.Combine(mapsPath, "Locations")))
                return "wod_location_sweep: Locations data not found at " + mapsPath;

            float terrainScale = Mathf.Max(0.01f, GameManager.Instance.StreamingWorld.TerrainScale);
            float maxTerrainHeight = sampler.MaxTerrainHeight;
            float verticalRebase = ProjectNTerrainSampler.VerticalRebase;
            float seaRaw = sampler.OceanElevation - verticalRebase;
            float waterThresholdRaw = seaRaw + 2f / terrainScale;
            float waterThresholdNorm = (waterThresholdRaw + verticalRebase) / maxTerrainHeight;

            List<Row> rows = new List<Row>();
            int skipped = 0;
            int portFlagged = 0;
            int coastalFlagged = 0;
            string[] lines = File.ReadAllLines(csvPath);
            for (int lineIndex = 1; lineIndex < lines.Length; lineIndex++)
            {
                string line = lines[lineIndex].Trim();
                if (string.IsNullOrEmpty(line))
                    continue;
                string[] parts = line.Split(',');
                if (parts.Length < 6)
                    continue;
                string name = parts[1].Trim();
                string type = parts[4].Trim();
                int x, y;
                if (!int.TryParse(parts[2].Trim(), out x) || !int.TryParse(parts[3].Trim(), out y))
                    continue;
                if (x < 0 || y < 0 || x >= MapsFile.WorldWidth || y >= MapsFile.WorldHeight)
                {
                    skipped++;
                    continue;
                }

                int tileIndex = MapsFile.MapPixelToTile(new DFPosition(x, y));
                WorldMap map = LocationTileIO.LoadMergedTile(mapsPath, tileIndex);
                DFLocation location = FindLocation(map, name);
                if (!location.Loaded)
                {
                    skipped++;
                    continue;
                }

                DFPosition origin = TerrainHelper.GetLocationTerrainTileOrigin(location);
                int clearance = location.MapTableData.LocationType == DFRegion.LocationTypes.TownCity ? 3 : 2;
                int xMin = origin.X - clearance;
                int xMax = origin.X + location.Exterior.ExteriorData.Width * RMBLayout.RMBTilesPerBlock - 1 + clearance;
                int yMin = origin.Y - clearance;
                int yMax = origin.Y + location.Exterior.ExteriorData.Height * RMBLayout.RMBTilesPerBlock - 1 + clearance;
                xMin = Mathf.Clamp(xMin, 0, MapsFile.WorldMapTileDim);
                xMax = Mathf.Clamp(xMax, 0, MapsFile.WorldMapTileDim);
                yMin = Mathf.Clamp(yMin, 0, MapsFile.WorldMapTileDim);
                yMax = Mathf.Clamp(yMax, 0, MapsFile.WorldMapTileDim);
                if (xMax < xMin) xMax = xMin;
                if (yMax < yMin) yMax = yMin;

                int span = Mathf.Max(xMax - xMin, yMax - yMin) + 1;
                int stride = Mathf.Max(1, Mathf.CeilToInt(span / (float)MaxSamplesPerAxis));
                var source = new ProjectNTerrainSampler.SourceCache(x, y);
                List<float> landValues = new List<float>();
                int samples = 0;
                int waterCells = 0;
                float minNorm = float.MaxValue;
                float maxNorm = float.MinValue;

                for (int gy = yMin; gy <= yMax; gy += stride)
                {
                    for (int gx = xMin; gx <= xMax; gx += stride)
                    {
                        float fx = gx / (float)MapsFile.WorldMapTileDim;
                        float fy = gy / (float)MapsFile.WorldMapTileDim;
                        float rawBase = source.EvaluateBaseRawHeight(fx, fy, gx, gy);
                        float raw = ProjectNWodTerrain.EvaluateRaw(rawBase, x, y, fx, fy);
                        float norm = (raw + verticalRebase) / maxTerrainHeight;
                        samples++;
                        if (norm < minNorm) minNorm = norm;
                        if (norm > maxNorm) maxNorm = norm;
                        if (norm <= waterThresholdNorm)
                        {
                            waterCells++;
                            continue;
                        }
                        landValues.Add(norm);
                    }
                }

                bool portFlag = location.Exterior.ExteriorData.PortTownAndUnknown != 0;
                bool coastal = IsCoastalMapPixel(x, y);
                if (portFlag) portFlagged++;
                if (portFlag && coastal) coastalFlagged++;
                bool isPort = portFlag && coastal;
                float naturalAbove = 0f;
                float targetAbove = 0f;
                if (landValues.Count > 0)
                {
                    landValues.Sort();
                    int mid = landValues.Count / 2;
                    float medianNorm = (landValues.Count & 1) == 1
                        ? landValues[mid]
                        : (landValues[mid - 1] + landValues[mid]) * 0.5f;
                    naturalAbove = (medianNorm * maxTerrainHeight - verticalRebase - seaRaw) * terrainScale;
                    targetAbove = isPort
                        ? Mathf.Max(ProjectNTerrainSampler.PortLocationLiftMeters,
                            naturalAbove - ProjectNTerrainSampler.PortLocationMaxDropBelowNaturalMeters)
                        : naturalAbove;
                }
                float maxAbove = (maxNorm * maxTerrainHeight - verticalRebase - seaRaw) * terrainScale;
                float minAbove = (minNorm * maxTerrainHeight - verticalRebase - seaRaw) * terrainScale;

                string flag = string.Empty;
                if (landValues.Count == 0)
                    flag = isPort ? "port_water" : "no_land";
                else if (!isPort && waterCells > 0)
                    flag = "flooded";
                else if (targetAbove > 1500f)
                    flag = "high_target";

                rows.Add(new Row
                {
                    Name = name,
                    Type = type,
                    X = x,
                    Y = y,
                    Samples = samples,
                    WaterCells = waterCells,
                    Port = isPort,
                    NaturalAboveSeaMeters = naturalAbove,
                    TargetAboveSeaMeters = targetAbove,
                    MaxAboveSeaMeters = maxAbove,
                    MinAboveSeaMeters = minAbove,
                    Flag = flag,
                });
            }

            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "wod_location_sweep.csv"));
            StringBuilder csv = new StringBuilder(rows.Count * 160);
            csv.AppendLine("name,type,x,y,port,samples,water_cells,natural_above_sea_m,target_above_sea_m,min_above_sea_m,max_above_sea_m,flag");
            int flooded = 0, high = 0, noLand = 0, ports = 0, portWater = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                if (r.Flag == "flooded") flooded++;
                else if (r.Flag == "high_target") high++;
                else if (r.Flag == "no_land") noLand++;
                else if (r.Flag == "port_water") portWater++;
                if (r.Port) ports++;
                csv.Append(Escape(r.Name)).Append(',').Append(Escape(r.Type)).Append(',')
                    .Append(r.X).Append(',').Append(r.Y).Append(',')
                    .Append(r.Port ? '1' : '0').Append(',')
                    .Append(r.Samples).Append(',').Append(r.WaterCells).Append(',')
                    .Append(r.NaturalAboveSeaMeters.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(r.TargetAboveSeaMeters.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(r.MinAboveSeaMeters.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(r.MaxAboveSeaMeters.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                    .Append(r.Flag).AppendLine();
            }
            File.WriteAllText(outPath, csv.ToString());

            string msg = "wod_location_sweep: evaluated=" + rows.Count + " skipped=" + skipped +
                " port_flagged=" + portFlagged + " coastal_ports=" + coastalFlagged +
                " ports=" + ports + " flooded=" + flooded + " no_land=" + noLand +
                " port_water=" + portWater + " high_target=" + high +
                " (sampled ~" + MaxSamplesPerAxis + " per axis) -> " + outPath;
            Debug.Log("[ProjectN WOD] " + msg);
            return msg;
        }

        static DFLocation FindLocation(WorldMap map, string name)
        {
            if (map == null || map.Locations == null)
                return new DFLocation();
            for (int i = 0; i < map.Locations.Length; i++)
            {
                if (map.Locations[i].Loaded &&
                    string.Equals(map.Locations[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return map.Locations[i];
            }
            for (int i = 0; i < map.Locations.Length; i++)
            {
                if (map.Locations[i].Loaded)
                    return map.Locations[i];
            }
            return new DFLocation();
        }

        static bool IsCoastalMapPixel(int x, int y)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;
                    int nx = x + dx;
                    int ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= MapsFile.WorldWidth || ny >= MapsFile.WorldHeight)
                        continue;
                    if (ClimateData.GetClimateValue(nx, ny) == (int)MapsFile.Climates.Ocean)
                        return true;
                }
            }
            return false;
        }

        static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            return value.IndexOf(',') >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
        }
    }
}
