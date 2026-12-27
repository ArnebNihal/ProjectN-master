// Project:         BasicRoads mod for Daggerfall Unity (http://www.dfworkshop.net)
// Copyright:       Copyright (C) 2020 Hazelnut
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Author:          Hazelnut
// Contributors:    Interkarma, Arneb

using System.IO;
using UnityEngine;
using Unity.Collections;
using Unity.Jobs;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop;
using DaggerfallConnect.Utility;
using System;
using DaggerfallWorkshop.Utility;
using DaggerfallConnect.InternalTypes;
using DaggerfallWorkshop.Game;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Paints roads onto terrain and uses default DFU jobs for generating
    /// texture tiles for terrains.
    /// </summary>
    public class BasicRoadsTexturing : DefaultTerrainTexturing
    {
        public const int MP_ARRAY_SIZE = (MapsFile.TileDim * 3) * (MapsFile.TileDim * 3);
        public const int MP_ARRAY_SIZE_EXP = (MapsFile.TileDim * 5 * 3) * (MapsFile.TileDim * 5 * 3);

        public const byte water = 0;
        public const byte dirt = 1;
        public const byte grass = 2;
        public const byte stone = 3;

        public const byte road = 46;
        public const byte road_dirt = 47;
        public const byte road_grass = 55;
        public const byte water_temp = byte.MaxValue;
        public const byte no_change = 99;

        public const byte W = 128;//0b_1000_0000;
        public const byte NW = 64; //0b_0100_0000;
        public const byte N = 32; //0b_0010_0000;
        public const byte NE = 16; //0b_0001_0000;
        public const byte E = 8;  //0b_0000_1000;
        public const byte SE = 4;  //0b_0000_0100;
        public const byte S = 2;  //0b_0000_0010;
        public const byte SW = 1;  //0b_0000_0001;

        public const long DIRTINDEX = 256;
        public const long TRACKINDEX = DIRTINDEX * DIRTINDEX;
        public const long FUNCINDEX = DIRTINDEX * TRACKINDEX;

        // Tile replacement arrays:
        const int CardInn = 0;
        const int CardOut = 1;
        const int DiagInn = 2;
        const int DiagOut = 3;
        const int DiagGap = 4;
        const int ICorner = 5;

        //          water, dirt, grass, stone
        static readonly byte[][] roadTiles = {
            new byte[] { 46, 46, 46, 46 },  // Cardinal - Inner
            null,                           // Cardinal - Outer 
            new byte[] { 46, 46, 46, 46 },  // Diagonal - Inner
            new byte[] { 47, 47, 55, 55 },  // Diagonal - Outer 
            null,                           // Diagonal - Gaps
            null                            // Cardinal - Inside 90o Corners
        };
        static readonly byte[][] dirtRoadTiles = {
            new byte[] { 01, 01, 01, 01 },  // Cardinal - Inner
            new byte[] { 06, 01, 11, 26 },  // Cardinal - Outer
            new byte[] { 01, 01, 01, 01 },  // Diagonal - Inner
            new byte[] { 07, 01, 10, 25 },  // Daigonal - Outer
            new byte[] { 05, 01, 12, 27 },  // Diagonal - Gaps
            new byte[] { 07, 01, 10, 25 },  // Cardinal - Inside 90o Corners
        };
        static readonly byte[][] trackTilesNorm = {
            new byte[] { 00, 99, 11, 26 },  // Cardinal - Inner
            null,                           // Cardinal - Outer 
            new byte[] { 00, 99, 51, 52 },  // Diagonal - Inner
            new byte[] { 00, 99, 12, 27 },  // Diagonal - Outer 
            null,                           // Diagonal - Gaps
            new byte[] { 00, 99, 10, 25 },  // Cardinal - Inside 90o Corners
        };
        static readonly byte[][] trackTilesSplat = {
            new byte[] { 00, 99, 01, 01 },  // Cardinal - Inner
            null,                           // Cardinal - Outer 
            new byte[] { 00, 99, 01, 01 },  // Diagonal - Inner
            new byte[] { 00, 99, 10, 25 },  // Diagonal - Outer 
            new byte[] { 00, 99, 12, 27 },  // Diagonal - Gaps
            new byte[] { 00, 99, 10, 25 },  // Cardinal - Inside 90o Corners
        };
        static byte[][] trackTiles = trackTilesNorm;
        static readonly byte[][] streamTiles = {
            new byte[] { 00, 06, 21, 31 },  // Cardinal - Inner
            null,                           // Cardinal - Outer 
            new byte[] { 00, 48, 49, 50 },  // Diagonal - Inner
            new byte[] { 00, 07, 22, 32 },  // Diagonal - Outer 
            null,                           // Diagonal - Gaps
            new byte[] { 00, 05, 20, 30 },  // Cardinal - Inside 90o Corners
        };
        static readonly byte[][] riverTiles = {
            new byte[] { 00, 00, 00, 00 },  // Cardinal - Inner
            new byte[] { 00, 06, 21, 31 },  // Cardinal - Outer 
            new byte[] { 00, 00, 00, 00 },  // Diagonal - Inner
            new byte[] { 00, 05, 20, 30 },  // Diagonal - Outer
            new byte[] { 00, 07, 22, 32 },  // Diagonal - Gaps
            new byte[] { 00, 05, 20, 30 },  // Cardinal - Inside 90o Corners
        };

        public const string TrailDataFilename = "trail";
        // public const string TrackDataFilename = "trackData.bytes";
        // public const string RiverDataFilename = "riverData.bytes";
        // public const string StreamDataFilename = "streamData.bytes";

        // Path data array and path type access constants
        public const int roads = 0;
        public const int tracks = 1;
        public const int rivers = 2;
        public const int streams = 3;
        public static byte[] pathsData = new byte[MP_ARRAY_SIZE];
        public static long[] pathsDataExp = new long[MP_ARRAY_SIZE_EXP];

        readonly bool smoothPaths;
        readonly bool renderWater;
        readonly string editing;

        public BasicRoadsTexturing(bool smooth, bool riversStreams, string editingEnabled, bool splatModEnabled)
        {
            // Read in path data.
            pathsData = ReadPathData(TrailDataFilename, out pathsDataExp);
            // pathsData = ReadPathData(TrackDataFilename);
            // pathsData[rivers] = ReadPathData(RiverDataFilename);
            // pathsData[streams] = ReadPathData(StreamDataFilename);

            smoothPaths = smooth;
            renderWater = riversStreams;
            editing = editingEnabled;

            if (splatModEnabled)
                trackTiles = trackTilesSplat;
        }

        private static byte[] ReadPathData(string filename, out long[] pathDataExp)
        {
            byte[] pathData = null;
            DFPosition position = GameManager.Instance.PlayerGPS.CurrentMapPixel;
            int xPos = position.X / MapsFile.TileDim;
            int yPos = position.Y / MapsFile.TileDim;
            pathData = ConvertToPathArray(GetTextureMatrix(xPos, yPos, "trail"));
            pathDataExp = ConvertTrailToArray(GetTextureMatrix(xPos, yPos, "trailExp"));

            return pathData;
        }

        public static long[] ConvertTrailToArray(long[,] matrix)
        {
            long[] resultingArray = new long[matrix.GetLength(0) * matrix.GetLength(1)];

            for (int x = 0; x < matrix.GetLength(0); x++)
            {
                for (int y = 0; y < matrix.GetLength(1); y++)
                {
                    resultingArray[(y * matrix.GetLength(0)) + x] = matrix[x, y];
                }
            }

            return resultingArray;
        }

        public static byte[] ConvertToPathArray(long[,] matrix)
        {
            // int[,] matrix = new int[imageToTranslate.Width * imageToTranslate.Height];
            // ConvertToMatrix(imageToTranslate, out matrix);

            byte[] resultingArray = new byte[matrix.GetLength(0) * matrix.GetLength(1)];

            for (int x = 0; x < matrix.GetLength(0); x++)
            {
                for (int y = 0; y < matrix.GetLength(1); y++)
                {
                    byte road = (byte)(matrix[x, y] % DIRTINDEX);
                    byte dirt = (byte)((matrix[x, y] % TRACKINDEX) / DIRTINDEX);
                    byte track = (byte)((matrix[x, y] % FUNCINDEX) / TRACKINDEX);
                    resultingArray[(y * matrix.GetLength(0)) + x] = (byte)(road | dirt | track);
                }
            }

            return resultingArray;
        }

        public static long[,] GetTextureMatrix(int xPos, int yPos, string matrixType = "trail")
        {
            // DFPosition position = WorldMaps.LocalPlayerGPS.CurrentMapPixel;
            // int xPos = position.X / MapsFile.TileDim;
            // int yPos = position.Y / MapsFile.TileDim;
            int sizeModifier = 1;
            if (matrixType.Equals("trailExp"))
                sizeModifier = 5;

            long[,] matrix = new long[MapsFile.TileDim * 3 * sizeModifier, MapsFile.TileDim * 3 * sizeModifier];
            long[][,] textureArray = new long[9][,];


            for (int i = 0; i < 9; i++)
            {
                int posX = xPos + (i % 3 - 1);
                int posY = yPos + (i / 3 - 1);
                if (posX < 0) posX = 0;
                if (posY < 0) posY = 0;
                if (posX >= MapsFile.TileX) posX = MapsFile.TileX - 1;
                if (posY >= MapsFile.TileY) posY = MapsFile.TileY - 1;

                Texture2D textureTiles = new Texture2D(MapsFile.TileDim * sizeModifier, MapsFile.TileDim * sizeModifier);
                if (Arena2Overlay.FileExists(Path.Combine(DaggerfallUnity.Instance.Arena2Path, "Maps", "Tiles", matrixType + "_" + posX + "_" + posY + ".png")))
                {
                    if (!ImageConversion.LoadImage(textureTiles, Arena2Overlay.ReadAllBytes(Path.Combine(DaggerfallUnity.Instance.Arena2Path, "Maps", "Tiles", matrixType + "_" + posX + "_" + posY + ".png"))))
                        Debug.Log("Failed to load tile " + matrixType + "_" + posX + "_" + posY + ".png");
                    else Debug.Log("Tile " + matrixType + "_" + posX + "_" + posY + ".png succesfully loaded");

                    if (matrixType == "trailExp" || matrixType == "trail")
                        ConvertToMatrix(textureTiles, out textureArray[i]);
                    // else PoliticData.ConvertToMatrix(textureTiles, out textureArray[i]);
                }
                else
                {
                    Debug.Log("tile " + matrixType + "_" + posX + "_" + posY + ".png not present.");
                    textureArray[i] = new long[MapsFile.TileDim * sizeModifier, MapsFile.TileDim * sizeModifier];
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

        public static void ConvertToMatrix(Texture2D imageToTranslate, out long[,] matrix)
        {
            Color32[] grayscaleMap = imageToTranslate.GetPixels32();
            // byte[] buffer = imageToTranslate.GetRawTextureData();
            // Debug.Log("buffer.Length: " + buffer.Length);
            matrix = new long[imageToTranslate.width, imageToTranslate.height];
            for (int x = 0; x < imageToTranslate.width; x++)
            {
                for (int y = 0; y < imageToTranslate.height; y++)
                {
                    int offset = (((imageToTranslate.height - y - 1) * imageToTranslate.width) + x);

                    long longValue = grayscaleMap[offset].r + grayscaleMap[offset].b * DIRTINDEX + grayscaleMap[offset].g * TRACKINDEX + grayscaleMap[offset].a * FUNCINDEX;
                    matrix[x, y] = longValue;
                }
            }
        }

        // internal byte[] GetPathData(int pathType)
        // {
        //     byte[] data = new byte[MP_ARRAY_SIZE];

        //     if (pathType >= roads && pathType <= streams)
        //         pathsData.CopyTo(data, 0);

        //     return data;
        // }

        // internal byte GetPathDataPoint(int pathType, int x, int y)
        // {
        //     int pathsIndex = x + (y * MapsFile.MaxMapPixelX);
        //     return pathsData[pathsIndex];
        // }

        public bool InRange(int pathsIndex)
        {
            return pathsIndex > 0 && pathsIndex < MP_ARRAY_SIZE;
        }

        public override JobHandle ScheduleAssignTilesJob(ITerrainSampler terrainSampler, ref MapPixelData mapData, JobHandle dependencies, bool march = true)
        {
            // Cache tile data to minimise noise sampling during march (using default job)
            NativeArray<byte> tileData = new NativeArray<byte>(tileDataDim * tileDataDim, Allocator.Persistent);
            GenerateTileDataJob tileDataJob = new GenerateTileDataJob
            {
                heightmapData = mapData.heightmapData,
                tileData = tileData,
                tdDim = tileDataDim,
                hDim = terrainSampler.HeightmapDimension,
                maxTerrainHeight = terrainSampler.MaxTerrainHeight,
                oceanElevation = terrainSampler.OceanElevation,
                beachElevation = terrainSampler.BeachElevation,
                mapPixelX = mapData.mapPixelX,
                mapPixelY = mapData.mapPixelY,
            };
            JobHandle tileDataHandle = tileDataJob.Schedule(tileDataDim * tileDataDim, 64, dependencies);

            // Schedule painting of roads, including smoothing if enabled
            JobHandle paintRoadsHandle = SchedulePaintRoadsJob(ref mapData, ref tileData, tileDataHandle);

            // Assign tile data to terrain (using default job)
            NativeArray<byte> lookupData = new NativeArray<byte>(lookupTable, Allocator.Persistent);
            AssignTilesJob assignTilesJob = new AssignTilesJob
            {
                lookupTable = lookupData,
                tileData = tileData,
                tilemapData = mapData.tilemapData,
                tdDim = tileDataDim,
                tDim = assignTilesDim,
                march = march,
                locationRect = mapData.locationRect,
            };
            JobHandle assignTilesHandle = assignTilesJob.Schedule(assignTilesDim * assignTilesDim, 64, paintRoadsHandle);

            // Add both working native arrays to disposal list.
            mapData.nativeArrayList.Add(tileData);
            mapData.nativeArrayList.Add(lookupData);

            return assignTilesHandle;
        }

        public JobHandle SchedulePaintRoadsJob(ref MapPixelData mapData, ref NativeArray<byte> tileData, JobHandle dependencies)
        {
            // Assign tile data to terrain, painting paths in the process
            DFPosition relPos = MapsFile.ConvertToRelative(mapData.mapPixelX, mapData.mapPixelY);
            int pathsIndex = relPos.X + (relPos.Y * MapsFile.TileDim * 3);

            // Debug.Log("pathsData[pathsIndex]: " + pathsData[pathsIndex]);
            byte trailDataPt = pathsData[pathsIndex];
            // int[] trailDataPtExp = GetTrailDataPtExp(pathsIndex);
            byte trailCorners = (byte)(InRange(pathsIndex) ? (pathsData[pathsIndex + 1] & 0x5) | (pathsData[pathsIndex - 1] & 0x50) : 0);
            // byte trackDataPt = pathsData[pathsIndex];
            // byte trackCorners = (byte)(InRange(pathsIndex) ? (pathsData[pathsIndex + 1] & 0x5) | (pathsData[pathsIndex - 1] & 0x50) : 0);
            // if (editing == "path")
            // {
            //     roadDataPt = BasicRoadsPathEditor.pathsData[pathsIndex];
            //     roadCorners = (byte)(InRange(pathsIndex) ? (BasicRoadsPathEditor.pathsData[pathsIndex + 1] & 0x5) | (BasicRoadsPathEditor.pathsData[pathsIndex - 1] & 0x50) : 0);
            //     trackDataPt = BasicRoadsPathEditor.pathsData[pathsIndex];
            //     trackCorners = (byte)(InRange(pathsIndex) ? (BasicRoadsPathEditor.pathsData[pathsIndex + 1] & 0x5) | (BasicRoadsPathEditor.pathsData[pathsIndex - 1] & 0x50) : 0);
            // }

            // byte riverDataPt = pathsData[rivers][pathsIndex];
            // byte riverCorners = (byte)(InRange(pathsIndex) ? (pathsData[rivers][pathsIndex + 1] & 0x5) | (pathsData[rivers][pathsIndex - 1] & 0x50) : 0);
            // byte streamDataPt = pathsData[streams][pathsIndex];
            // byte streamCorners = (byte)(InRange(pathsIndex) ? (pathsData[streams][pathsIndex + 1] & 0x5) | (pathsData[streams][pathsIndex - 1] & 0x50) : 0);
            // if (editing == "water")
            // {
            //     riverDataPt = BasicRoadsPathEditor.pathsData[rivers][pathsIndex];
            //     riverCorners = (byte)(InRange(pathsIndex) ? (BasicRoadsPathEditor.pathsData[rivers][pathsIndex + 1] & 0x5) | (BasicRoadsPathEditor.pathsData[rivers][pathsIndex - 1] & 0x50) : 0);
            //     streamDataPt = BasicRoadsPathEditor.pathsData[streams][pathsIndex];
            //     streamCorners = (byte)(InRange(pathsIndex) ? (BasicRoadsPathEditor.pathsData[streams][pathsIndex + 1] & 0x5) | (BasicRoadsPathEditor.pathsData[streams][pathsIndex - 1] & 0x50) : 0);
            // }

            PaintTrailsJob paintRoadsJob = new PaintTrailsJob
            {
                tileData = tileData,
                tilemapData = mapData.tilemapData,
                tdDim = tileDataDim,
                tDim = assignTilesDim,
                locationRect = mapData.locationRect,
                midLo = 12,
                midHi = 13,
                // borderLo = 11,
                // borderHi = 12,
                // halfLo = 37,
                // halfHi = 38,
                trailDataPt = trailDataPt,
                pathInd = pathsIndex,
                // trailDataPtExp = trailDataPtExp,
                trailCorners = trailCorners,
                // trackDataPt = trackDataPt,
                // trackCorners = trackCorners,
                // renderWater = renderWater,
                // riverDataPt = riverDataPt,
                // riverCorners = riverCorners,
                // streamDataPt = streamDataPt,
                // streamCorners = streamCorners,
            };
            JobHandle paintRoadsHandle = paintRoadsJob.Schedule(assignTilesDim * assignTilesDim, 64, dependencies);

            JobHandle returnHandle = paintRoadsHandle;
            // if (smoothPaths)
            // {
            //     SmoothRoadsTerrainJob smoothRoadTerrainJob = new SmoothRoadsTerrainJob()
            //     {
            //         heightmapData = mapData.heightmapData,
            //         tilemapData = mapData.tilemapData,
            //         hDim = DaggerfallUnity.Instance.TerrainSampler.HeightmapDimension,
            //         tDim = assignTilesDim,
            //         locationRect = mapData.locationRect,
            //     };
            //     JobHandle smoothRoadHandle = smoothRoadTerrainJob.Schedule(paintRoadsHandle);
            //     returnHandle = smoothRoadHandle;
            // }

            return returnHandle;
        }

        protected int[] GetTrailDataPtExp(int index)
        {
            int[] trailDataPtExp = new int[25];
            // Debug.Log("GetTrailDataPtExp index: " + index);
            int x = index % MapsFile.MaxMapPixelX;
            int y = index / MapsFile.MaxMapPixelX;

            for (int i = 0; i < 5; i++)
            {
                int indexExp = y * 5 * (MapsFile.MaxMapPixelX * 5 - 1) + x * 5;
                Array.Copy(pathsDataExp, indexExp, trailDataPtExp, 5 * i, 5);
            }

            return trailDataPtExp;
        }

        // Road painting job.
        struct PaintTrailsJob : IJobParallelFor
        {
            [ReadOnly]
            public NativeArray<byte> tileData;

            public NativeArray<byte> tilemapData;

            public int tdDim;
            public int tDim;
            public Rect locationRect;
            public int midLo;   // 12
            public int midHi;   // 13
            // public int borderLo;    // 11
            // public int borderHi;    // 12
            // public int halfLo;  // 37
            // public int halfHi;  // 38
            public byte trailDataPt;
            public int pathInd;
            // public static int[] trailDataPtExp;
            public byte trailCorners;
            // public byte trackDataPt;
            // public byte trackCorners;
            // public bool renderWater;
            // public byte riverDataPt;
            // public byte riverCorners;
            // public byte streamDataPt;
            // public byte streamCorners;

            public void Execute(int index)
            {
                int x = JobA.Row(index, tDim);
                int y = JobA.Col(index, tDim);

                // indexExp = JobA.Idx(x + xExp, y + yExp, tDim * 5);

                // Do nothing if in location rect as texture already set, to 0xFF if zero
                if (tilemapData[index] != 0)
                    return;

                // Paint roads, rivers, dirt tracks, then streams
                // if (trailDataPt > 0)
                // {
                // trailDataPt -= 128;
                if (PaintPath(x, y, index, roadTiles, trailDataPt, pathInd, trailCorners))
                    return;
                // }
                // else if (trailDataPt > 32)
                // {
                //     // trailDataPt -= 32;
                //     if (PaintPath(x + xExp, y + yExp, index, indexExp, roadTiles, trailDataPt, trailCorners))
                //         return;
                // }
                else
                {
                    return;
                }
                // ||
                //     (renderWater && PaintPathWithSubPathJoins(x, y, index, riverTiles, riverDataPt, riverCorners, streamDataPt)) ||
                //     (renderWater && PaintPath(x, y, index, streamTiles, streamDataPt, streamCorners)) ||
                //     PaintPath(x, y, index, trackTiles, trackDataPt, trackCorners)
                
            }

            private bool PaintPathTile(int x, int y, int index, byte[] pathTile, bool rotate, bool flip, bool overwrite = true)
            {
                if (overwrite || tilemapData[index] == 0)
                {
                    byte tile = tileData[JobA.Idx(x, y, tdDim)];
                    if (tile > stone)
                        tile = grass;
                    if (pathTile[tile] != no_change)// && pathTile[tile] != tile)
                    {
                        tilemapData[index] = pathTile[tile];
                        RotateFlipTile(index, rotate, flip);
                        if (tilemapData[index] == 0)
                            tilemapData[index] = water_temp;
                        return true;
                    }
                }
                return false;
            }

            private void CleanCorners(byte trail1, byte trail2, byte trail3, byte trail4, byte trail5, byte trail6, byte direction, out byte trailResult1, out byte trailResult2, out byte trailResult3, out byte trailResult4, out byte trailResult5, out byte trailResult6)
            {
                trailResult1 = trail1;
                trailResult2 = trail2;
                trailResult3 = trail3;
                trailResult4 = trail4;
                trailResult5 = trail5;
                trailResult6 = trail6;

               if (trail1 >= direction) trailResult1 = (byte)(trail1 - direction);
               if (trail2 >= direction) trailResult2 = (byte)(trail2 - direction);
               if (trail3 >= direction) trailResult3 = (byte)(trail3 - direction);
               if (trail4 >= direction) trailResult4 = (byte)(trail4 - direction);
               if (trail5 >= direction) trailResult5 = (byte)(trail5 - direction);
               if (trail6 >= direction) trailResult6 = (byte)(trail6 - direction);

               // Debug.Log("roadD: " + trail1 + ", roadU: " + trail2 + ", direction: " + direction + ", resultD: " + trailResult1 + ", resultU: " + trailResult2);

               return;
            }

            private void SetPathTile(int index, byte pathTile, bool rotate, bool flip)
            {
                tilemapData[index] = pathTile;
                RotateFlipTile(index, rotate, flip);
                if (tilemapData[index] == 0)
                    tilemapData[index] = water_temp;
            }

            private void RotateFlipTile(int index, bool rotate, bool flip)
            {
                if (rotate)
                    tilemapData[index] += 64;
                if (flip)
                    tilemapData[index] += 128;
            }

            private byte ConvertToExp(int coordinate)
            {
                if (coordinate < 25)
                    return 0;
                else if (coordinate < 51)
                    return 1;
                else if (coordinate < 77)
                    return 2;
                else if (coordinate < 103)
                    return 3;
                else return 4;
            }

            private void GetMod(byte expX, byte expY, out int xMod, out int yMod, out int xShift, out int yShift, out int shift)
            {
                xMod = yMod = xShift = yShift = shift = 0;
                // if (expX < 4)
                //     yMod = -1;
                // if (expY < 4)
                //     xMod = -1;
                // if (expX == 0)
                // {
                //     if (expY == 4)
                //         xShift = -1;
                //     yShift = -1;   
                // }
                // if (expY == 0)
                // {
                //     if (expX == 4)
                //         yShift = -1;
                //     xShift = -1;
                // }

                if ((expX == 0 && expY == 4) || (expX == 4 && expY == 0))
                    shift = 1;

                return;
            }

            private bool PaintPath(int x, int y, int index, byte[][] pathTiles, byte pathDataPt, int pathInd, byte pathCorners)
            {
                // Paint path sections if path data is present:
                y = 127 - y;
                bool hasPath = false;
                byte expX = ConvertToExp(x);    // expX and expY are the coordinates of the 5x5 tile
                byte expY = ConvertToExp(y);
                int xCoord = pathInd % (MapsFile.TileDim * 3);
                int yCoord = pathInd / (MapsFile.TileDim * 3);
                // GetMod(expX, expY, out xMod, out yMod, out xShift, out yShift, out shift);
                int xComp = 26 * expX -1;
                int yComp = 26 * expY -1;
                int pathIndExp = ((xCoord * 5) + (yCoord * 5) * (5 * MapsFile.TileDim * 3)) + (expY * (5 * MapsFile.TileDim * 3) + expX);
                long pathDataExpUsed = pathsDataExp[pathIndExp];

                long pathValue = CleanPathValueAndCatchApproachingTrail(pathsDataExp[pathIndExp], out bool isApproachingTrail);
                byte roadExp = (byte)(pathValue % DIRTINDEX);
                byte dirtExp = (byte)((pathValue % TRACKINDEX) / DIRTINDEX);
                byte trackExp = (byte)((pathValue / FUNCINDEX) / TRACKINDEX);
                
                byte roadCornerD = (byte)(CleanPathValueAndCatchApproachingTrail(pathsDataExp[pathIndExp + MapsFile.TileDim * 15], out bool isRoadDApproachingTrail) % DIRTINDEX);
                byte roadCornerU = (byte)(CleanPathValueAndCatchApproachingTrail(pathsDataExp[pathIndExp - MapsFile.TileDim * 15], out bool isRoadUApproachingTrail) % DIRTINDEX);
                byte dirtCornerD = (byte)((CleanPathValueAndCatchApproachingTrail(pathsDataExp[pathIndExp + MapsFile.TileDim * 15], out bool isDirtDApproachingTrail) % TRACKINDEX) / DIRTINDEX);
                byte dirtCornerU = (byte)((CleanPathValueAndCatchApproachingTrail(pathsDataExp[pathIndExp - MapsFile.TileDim * 15], out bool isDirtUApproachingTrail) % TRACKINDEX) / DIRTINDEX);
                byte trackCornerD = (byte)((CleanPathValueAndCatchApproachingTrail(pathsDataExp[pathIndExp + MapsFile.TileDim * 15], out bool isTrackDApproachingTrail) % FUNCINDEX) / TRACKINDEX);
                byte trackCornerU = (byte)((CleanPathValueAndCatchApproachingTrail(pathsDataExp[pathIndExp - MapsFile.TileDim * 15], out bool isTrackUApproachingTrail) % FUNCINDEX) / TRACKINDEX);
                int diagComp = 0;
                bool w, nw, n, ne, e, se, s, sw;
                w = nw = n = ne = e = se = s = sw = false;
                bool isRoad = false;
                bool isDirtRoad = false;
                bool isTrack = false;

                if (pathDataPt != 0)
                {
                    // West
                    if (roadExp >= W || dirtExp >= W || trackExp >= W)
                    {
                        if ((y == (midLo + yComp) || y == (midHi + yComp)) && (x <= (midLo + xComp) && x >= xComp))
                        {
                            if (roadExp >= W)                            
                                hasPath |= PaintPathTile(x, y, index, roadTiles[CardInn], false, false);
                            else if (dirtExp >= W)
                            {
                                if (y == (midHi + yComp))
                                    hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardOut], true, false, false);
                                else
                                    hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardInn], false, false, false);
                            }
                            else                            
                                hasPath |= PaintPathTile(x, y, index, trackTiles[CardInn], true, (y == (midLo + yComp)), false);
                        }
                        // Adding this condition for dirt roads, since they take three tiles instead of two;
                        if (y == (midLo + yComp - 1) && (x <= (midLo + xComp) && x >= xComp))
                        {
                            if (dirtExp >= W)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardOut], true, true, false);
                        }
                        if (roadExp >= W)
                        {
                            roadExp -= W;
                            isRoad = true;
                        }
                        if (dirtExp >= W)
                        {
                            dirtExp -= W;
                            isDirtRoad = true;
                        }
                        if (trackExp >= W)
                        {
                            trackExp -= W;
                            isTrack = true;
                        }
                        w = true;
                    }

                    // NW
                    if (roadExp >= NW || dirtExp >= NW || trackExp >= NW)
                    {
                        diagComp = Math.Abs(xComp - yComp);
                        if (expX == 0)
                            diagComp++;
                        if (expY == 0)
                            diagComp--;
                        if ((x <= (midLo + xComp) && x >= xComp && y <= (midLo + yComp) && y >= yComp && Math.Abs(x - y) == diagComp))
                        {
                            if (roadExp >= NW)
                                hasPath |= PaintPathTile(x, y, index, roadTiles[DiagInn], false, false);
                            else if (dirtExp >= NW)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagInn], false, false, false);
                            else
                                hasPath |= PaintPathTile(x, y, index, trackTiles[DiagInn], true, false, false);
                        }
                        if ((x <= (midHi + xComp) && x >= xComp && y <= (midHi + yComp) && y >= yComp && 
                            (Math.Abs(x - 1 - y) == diagComp ||
                             Math.Abs(x + 1 - y) == diagComp)))
                        {
                            if (roadExp >= NW)
                                hasPath |= PaintPathTile(x, y, index, roadTiles[DiagOut], true, (Math.Abs(x - 1 - y) == diagComp), false);
                            else if (dirtExp >= NW)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], true, (Math.Abs(x - 1 - y) == diagComp), false);
                            else
                                hasPath |= PaintPathTile(x, y, index, trackTiles[DiagOut], true, (Math.Abs(x - 1 - y) == diagComp), false);

                        }
                        if (x <= (midLo + xComp) && x >= xComp && y <= (midLo + yComp) && y >= yComp && (Math.Abs(x - 2 - y) == diagComp || Math.Abs(x + 2 - y) == diagComp))
                        {
                            if (dirtExp >= NW)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagGap], true, (Math.Abs(x + 2 - y) == diagComp), false);
                        }
                        if (roadExp >= NW)
                        {
                            roadExp -= NW;
                            isRoad = true;
                        }
                        if (dirtExp >= NW)
                        {
                            dirtExp -= NW;
                            isDirtRoad = true;
                        }
                        if (trackExp >= NW)
                        {
                            trackExp -= NW;
                            isTrack = true;
                        }
                        nw = true;
                    }

                    // North
                    if (roadExp >= N || dirtExp >= N || trackExp >= N)
                    {
                        if ((x == (midLo + xComp) || x == (midHi + xComp)) && (y <= (midLo + yComp) && y >= yComp))
                        {
                            if (roadExp >= N)                            
                               hasPath |= PaintPathTile(x, y, index, roadTiles[CardInn], false, false);
                            else if (dirtExp >= N)
                            {
                                if (x == (midHi + xComp))
                                    hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardInn], false, false, false);
                                else
                                    hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardOut], false, false, false);
                            }
                            else                            
                               hasPath |= PaintPathTile(x, y, index, trackTiles[CardInn], false, (x == (midHi + xComp)), false);                            
                        }
                        if (x == (midHi + xComp + 1) && (y <= (midLo + yComp) && y >= yComp))
                        {
                            if (dirtExp >= W)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardOut], false, true, false);
                        }
                        if (roadExp >= N)
                        {
                            roadExp -= N;
                            isRoad = true;
                        }
                        if (dirtExp >= N)
                        {
                            dirtExp -= N;
                            isDirtRoad = true;
                        }
                        if (trackExp >= N)
                        {
                            trackExp -= N;
                            isTrack = true;
                        }                            
                        n = true;
                    }

                    // NE
                    if (roadExp >= NE || dirtExp >= NE || trackExp >= NE)
                    {
                        diagComp = xComp + yComp + 25;
                        if (expX == 4)
                            diagComp--;
                        if (expY == 0)
                            diagComp++;
                        if ((x >= (midHi + xComp) && x <= (xComp + 26) && y <= (midLo + yComp) && y >= yComp && (x + y) == diagComp))
                        {
                            if (roadExp >= NE)
                                hasPath |= PaintPathTile(x, y, index, roadTiles[DiagInn], false, false);
                            if (dirtExp >= NE)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagInn], false, false, false);
                            else
                                hasPath |= PaintPathTile(x, y, index, trackTiles[DiagInn], false, false, false);
                        }
                        if (x >= (midLo + xComp) && x <= (xComp + 26) && y <= (midHi + yComp) && y >= yComp && 
                            ((x - 1 + y) == diagComp ||
                             (x + 1 + y) == diagComp))
                        {
                            if (roadExp >= NE)
                                hasPath |= PaintPathTile(x, y, index, roadTiles[DiagOut], false, ((x - 1 + y) == diagComp), false);
                            if (dirtExp >= NE)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], false, ((x - 1 + y) == diagComp), false);
                            else
                                hasPath |= PaintPathTile(x, y, index, trackTiles[DiagOut], false, ((x + 1 + y) == diagComp), false);
                        }
                        if (x >= (midLo + xComp) && x <= (xComp + 26) && y <= (midHi + yComp) && y >= yComp && 
                            ((x - 2 + y) == diagComp ||
                             (x + 2 + y) == diagComp))
                        {
                            if (dirtExp >= NE)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagGap], false, ((x + 2 + y) == diagComp), false);
                        }
                        if (roadExp >= NE)
                        {
                            roadExp -= NE;
                            isRoad = true;
                        }
                        if (dirtExp >= NE)
                        {
                            dirtExp -= NE;
                            isDirtRoad = true;
                        }
                        if (trackExp >= NE)
                        {
                            trackExp -= NE;
                            isTrack = true;
                        }                           
                        ne = true;
                    }

                    // East
                    if (roadExp >= E || dirtExp >= E || trackExp >= E)
                    {
                        if ((y == (midLo + yComp) || y == (midHi + yComp)) && (x >= (midHi + xComp) && x < (xComp + 26)))
                        {
                            if (roadExp >= E)                            
                                hasPath |= PaintPathTile(x, y, index, roadTiles[CardInn], false, false);
                            if (dirtExp >= E)
                            {
                                if (y == (midHi + yComp))
                                    hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardInn], false, false, false);
                                else
                                    hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardOut], true, true, false);
                            }
                            else                            
                               hasPath |= PaintPathTile(x, y, index, trackTiles[CardInn], true, y == (midLo + yComp), false);                            
                        }
                        if (y == (midHi + yComp + 1) && (x <= (midLo + xComp) && x >= xComp))
                        {
                            if (dirtExp >= E)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardOut], true, false, false);
                        }
                        if (roadExp >= E)
                        {
                            roadExp -= E;
                            isRoad = true;
                        }
                        if (dirtExp >= E)
                        {
                            dirtExp -= E;
                            isDirtRoad = true;
                        }
                        if (trackExp >= E)
                            trackExp -= E;
                        e = true;
                    }

                    // SE
                    if (roadExp >= SE || dirtExp >= SE || trackExp >= SE)
                    {
                        diagComp = xComp - yComp;
                        if (expX == 4)
                            diagComp--;
                        if (expY == 4)
                            diagComp++;
                        diagComp = Math.Abs(diagComp);
                        if ((x >= (midHi + xComp) && x <= (xComp + 26) && y >= (midHi + yComp) && y <= (yComp + 26) && Math.Abs(x - y) == diagComp))
                        {
                            if (roadExp >= SE)
                                hasPath |= PaintPathTile(x, y, index, roadTiles[DiagInn], false, false);
                            else if (dirtExp >= SE)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagInn], false, false, false);
                            else
                                hasPath |= PaintPathTile(x, y, index, trackTiles[DiagInn], true, false, false);
                        }
                        if ((x >= (midLo + xComp) && x <= (xComp + 26) && y >= (midLo + yComp) && y <= (yComp + 26) && 
                            (Math.Abs(x - 1 - y) == diagComp ||
                             Math.Abs(x + 1 - y) == diagComp)))
                        {
                            if (roadExp >= SE)
                                hasPath |= PaintPathTile(x, y, index, roadTiles[DiagOut], true, (Math.Abs(x - 1 - y) == diagComp), false);
                            else if (dirtExp >= SE)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], true, (Math.Abs(x - 1 - y) == diagComp), false);
                            else
                                hasPath |= PaintPathTile(x, y, index, trackTiles[DiagOut], true, (Math.Abs(x - 1 - y) == diagComp), false);
                        }
                        if ((x >= (midLo + xComp) && x <= (xComp + 26) && y >= (midLo + yComp) && y <= (yComp + 26) && 
                            (Math.Abs(x - 2 - y) == diagComp ||
                             Math.Abs(x + 2 - y) == diagComp)))
                        {
                            if (dirtExp >= SE)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagGap], true, ((x - 2 + y) == diagComp), false);
                        }
                        if (roadExp >= SE)
                        {
                            roadExp -= SE;
                            isRoad = true;
                        }
                        if (dirtExp >= SE)
                        {
                            dirtExp -= SE;
                            isDirtRoad = true;
                        }
                        if (trackExp >= SE)
                        {
                            trackExp -= SE;
                            isTrack = true;
                        }
                        se = true;
                    }

                    // South
                    if (roadExp >= S || dirtExp >= S || trackExp >= S)
                    {
                        if ((x == (midLo + xComp) || x == (midHi + xComp)) && (y >= (midHi + yComp) && y < (yComp + 26)))
                        {
                            if (roadExp >= S)                            
                               hasPath |= PaintPathTile(x, y, index, roadTiles[CardInn], false, false);                            
                            if (dirtExp >= S)
                            {
                                if (x == (midLo + xComp))
                                    hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardInn], false, false, false);
                                else
                                    hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardOut], false, true, false);
                            }
                            else                            
                               hasPath |= PaintPathTile(x, y, index, trackTiles[CardInn], false, x == (midHi + xComp), false);
                        }
                        if (x == (midLo + xComp - 1) && (y >= (midHi + yComp) && y < (yComp + 26)))
                            hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardOut], false, false);
                        if (roadExp >= S)
                        {
                            roadExp -= S;
                            isRoad = true;
                        }
                        if (dirtExp >= S)
                        {
                            dirtExp -= S;
                            isDirtRoad = true;
                        }
                        if (trackExp >= S)
                        {
                            trackExp -= S;
                            isTrack = true;
                        }
                        s = true;
                    }

                    // SW
                    if (roadExp >= SW || dirtExp >= SW || trackExp >= SW)
                    {
                        diagComp = xComp + yComp + 25;
                        if (expX == 0)
                            diagComp++;
                        if (expY == 4)
                            diagComp--;
                        if ((x <= (midLo + xComp) && x >= xComp && y >= (midHi + yComp) && y <= (yComp + 26) && (x + y) == diagComp))
                        {
                            if (roadExp >= SW)
                                hasPath |= PaintPathTile(x, y, index, roadTiles[DiagInn], false, false);
                            else if (dirtExp >= SW)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagInn], false, false, false);
                            else
                                hasPath |= PaintPathTile(x, y, index, trackTiles[DiagInn], false, false, false);
                        }
                        if (x <= (midHi + xComp) && x >= (xComp - 1) && y >= (midLo + yComp) && y <= (yComp + 26) && 
                          ((x + 1 + y == diagComp) || (x - 1 + y == diagComp)))
                        {
                            if (roadExp >= SW)
                                hasPath |= PaintPathTile(x, y, index, roadTiles[DiagOut], false, (x - 1 + y == diagComp), false);
                            if (dirtExp >= SW)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], false, (x - 1 + y == diagComp), false);
                            else
                                hasPath |= PaintPathTile(x, y, index, trackTiles[DiagOut], false, (x + 1 + y == diagComp), false);

                        }
                        if (x <= (midHi + xComp) && x >= (xComp - 1) && y >= (midLo + yComp) && y <= (yComp + 26) && 
                          ((x + 2 + y == diagComp) || (x - 2 + y == diagComp)))
                        {
                            if (dirtExp >= SW)
                                hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], false, (x - 2 + y == diagComp), false);
                        }
                        if (roadExp >= SW)
                        {
                            roadExp -= SW;
                            isRoad = true;
                        }
                        if (dirtExp >= SW)
                        {
                            dirtExp -= SW;
                            isDirtRoad = true;
                        }
                        if (trackExp >= SW)
                        {
                            trackExp -= SW;
                            isTrack = true;
                        }
                        sw = true;
                    }

                    if ((x == midLo + xComp || x == midHi + xComp) && (y == midLo + yComp || y == midHi + yComp) && (w || n || e || s) && (!nw && !ne && !se && !sw))
                    {
                        if (isRoad)
                            hasPath |= PaintPathTile(x, y, index, roadTiles[CardInn], false, false);
                        if (isDirtRoad)
                            hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[CardInn], false, false);
                        if (isTrack)
                            hasPath |= PaintPathTile(x, y, index, trackTiles[CardInn], false, false);
                    }

                    // Paint roads around locations
                    // if (x > locationRect.xMin && x < locationRect.xMax && y > locationRect.yMin && y < locationRect.yMax && pathTiles == roadTiles)
                    // {
                    //     if (isRoad)
                    //         tilemapData[index] = road;
                    //     else
                    //         tilemapData[index] = 14; // Temporary, until I write a more complete algorithm.
                    //     return true;
                    // }
                }

                int checkX = 0;
                int checkY = 0;

                CleanCorners(roadCornerD, roadCornerU, dirtCornerD, dirtCornerU, trackCornerD, trackCornerU, W, out roadCornerD, out roadCornerU, out dirtCornerU, out trackCornerD, out trackCornerD, out trackCornerU);

                if (roadCornerD >= NW || dirtCornerD >= NW || trackCornerD >= NW)
                {
                    // Debug.Log("NW - roadCornerD: " + roadCornerD + ", pathIndExp: " + pathIndExp);
                    checkX = (expX * 26);
                    if (expX > 0) checkX--;
                    checkY = ((expY + 1) * 26) - 2;
                    if (expY == 4) checkY--;

                    if (x == checkX && y == checkY)
                    {
                        if (roadCornerD >= NW)
                            hasPath |= PaintPathTile(x, y, index, roadTiles[DiagOut], true, true);
                        else if (dirtCornerD >= NW)
                            hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], true, true);
                        else
                            hasPath |= PaintPathTile(x, y, index, trackTiles[DiagOut], true, true);
                    }
                }

                CleanCorners(roadCornerD, roadCornerU, dirtCornerD, dirtCornerU, trackCornerD, trackCornerU, NW, out roadCornerD, out roadCornerU, out dirtCornerU, out trackCornerD, out trackCornerD, out trackCornerU);
                CleanCorners(roadCornerD, roadCornerU, dirtCornerD, dirtCornerU, trackCornerD, trackCornerU, N, out roadCornerD, out roadCornerU, out dirtCornerU, out trackCornerD, out trackCornerD, out trackCornerU);

                if (roadCornerD >= NE || dirtCornerD >= NE || trackCornerD >= NE)
                {
                    // Debug.Log("NE - roadCornerD: " + roadCornerD + ", pathIndExp: " + pathIndExp);
                    checkX = ((expX + 1) * 26) - 2;
                    if (expX == 4) checkX--;
                    checkY = ((expY + 1) * 26) - 2;
                    if (expY == 4) checkY--;

                    if (x == checkX && y == checkY)
                    {
                        if (roadCornerD >= NE)
                            hasPath |= PaintPathTile(x, y, index, roadTiles[DiagOut], false, false);
                        else if (dirtCornerD >= NE)
                            hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], false, false);
                        else
                            hasPath |= PaintPathTile(x, y, index, trackTiles[DiagOut], false, false);
                    }
                }

                CleanCorners(roadCornerD, roadCornerU, dirtCornerD, dirtCornerU, trackCornerD, trackCornerU, NE, out roadCornerD, out roadCornerU, out dirtCornerU, out trackCornerD, out trackCornerD, out trackCornerU);
                CleanCorners(roadCornerD, roadCornerU, dirtCornerD, dirtCornerU, trackCornerD, trackCornerU, E, out roadCornerD, out roadCornerU, out dirtCornerU, out trackCornerD, out trackCornerD, out trackCornerU);

                if (roadCornerU >= SE || dirtCornerU >= SE || trackCornerU >= SE)
                {
                    // Debug.Log("SE - roadCornerU: " + roadCornerU + ", pathIndExp: " + pathIndExp);
                    checkX = ((expX + 1) * 26) - 2;
                    if (expX == 4) checkX--;
                    checkY = (expY * 26);
                    if (expY > 0) checkY--;

                    if (x == checkX && y == checkY)
                    {
                        if (roadCornerU >= SE)
                            hasPath |= PaintPathTile(x, y, index, roadTiles[DiagOut], true, false);
                        else if (dirtCornerU >= SE)
                            hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], true, false);
                        else
                            hasPath |= PaintPathTile(x, y, index, trackTiles[DiagOut], true, false);
                    }
                }

                CleanCorners(roadCornerD, roadCornerU, dirtCornerD, dirtCornerU, trackCornerD, trackCornerU, SE, out roadCornerD, out roadCornerU, out dirtCornerU, out trackCornerD, out trackCornerD, out trackCornerU);
                CleanCorners(roadCornerD, roadCornerU, dirtCornerD, dirtCornerU, trackCornerD, trackCornerU, S, out roadCornerD, out roadCornerU, out dirtCornerU, out trackCornerD, out trackCornerD, out trackCornerU);

                if (roadCornerU >= SW || dirtCornerU >= SW || trackCornerU >= SW)
                {
                    // Debug.Log("SW - roadCornerU: " + roadCornerU + ", pathIndExp: " + pathIndExp);
                    checkX = (expX * 26);
                    if (expX > 0) checkX--;
                    checkY = (expY * 26);
                    if (expY > 0) checkY--;

                    if (x == checkX && y == checkY)
                    {
                        if (roadCornerU >= SW)
                            hasPath |= PaintPathTile(x, y, index, roadTiles[DiagOut], false, true);
                        else if (dirtCornerU >= SW)
                            hasPath |= PaintPathTile(x, y, index, dirtRoadTiles[DiagOut], false, true);
                        else
                            hasPath |= PaintPathTile(x, y, index, trackTiles[DiagOut], false, true);
                    }
                }

                CleanCorners(roadCornerD, roadCornerU, dirtCornerD, dirtCornerU, trackCornerD, trackCornerU, SW, out roadCornerD, out roadCornerU, out dirtCornerU, out trackCornerD, out trackCornerD, out trackCornerU);

                // // Paint map pixel corners in adjacent pixels
                // if (pathCorners != 0)
                // {
                //     if ((pathCorners & NW) != 0 && x == tDim-1 && y == tDim-1)
                //     {   // NE
                //         hasPath |= PaintPathTile(x, y, index, pathTiles[DiagOut], true, false);
                //     }
                //     if ((pathCorners & SW) != 0 && x == tDim-1 && y == 0)
                //     {   // SE
                //         hasPath |= PaintPathTile(x, y, index, pathTiles[DiagOut], false, false);
                //     }
                //     if ((pathCorners & SE) != 0 && x == 0 && y == 0)
                //     {   // SW
                //         hasPath |= PaintPathTile(x, y, index, pathTiles[DiagOut], true, true);
                //     }
                //     if ((pathCorners & NE) != 0 && x == 0 && y == tDim-1)
                //     {   // NW
                //         hasPath |= PaintPathTile(x, y, index, pathTiles[DiagOut], false, true);
                //     }
                // }
                return hasPath;
            }

            private long CleanPathValueAndCatchApproachingTrail(long pathValue, out bool isApproachingTrail)
            {
                isApproachingTrail = false;
                if (pathValue >= FUNCINDEX)
                {
                    if (pathValue / FUNCINDEX > 25)
                        isApproachingTrail = true;
                    pathValue %= FUNCINDEX;
                }
                return pathValue;
            }

            // Special handling for sub path joins if required (rivers only presently)
            // private bool PaintPathWithSubPathJoins(int x, int y, int index, byte[][] pathTiles, byte pathDataPt, byte pathCorners, byte subPathDataPt)
            // {
            //     bool hasPath = PaintPath(x, y, index, pathTiles, pathDataPt, pathCorners);

            //     // Paint map pixel corner joins
            //     if (pathCorners != 0)
            //     {
            //         if (((pathCorners & NW) != 0 && (subPathDataPt & NE) != 0 && x == tDim - 1 && y == tDim - 1) ||
            //             ((pathCorners & SW) != 0 && (subPathDataPt & SE) != 0 && x == tDim - 1 && y == 0) ||
            //             ((pathCorners & SE) != 0 && (subPathDataPt & SW) != 0 && x == 0 && y == 0) ||
            //             ((pathCorners & NE) != 0 && (subPathDataPt & NW) != 0 && x == 0 && y == tDim - 1))
            //         {
            //             SetPathTile(index, water, false, false);
            //         }
            //     }
            //     // Paint map pixel centre joins
            //     if (subPathDataPt != 0 && pathTiles[ICorner] != null)
            //     {
            //         int offset = pathTiles[CardOut] == null ? 0 : 1;
            //         // N-S path
            //         if ((pathDataPt & N) != 0 && (subPathDataPt & W) != 0 && x == midLo - offset && y == midHi && (pathDataPt & W) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, false);
            //         if ((pathDataPt & N) != 0 && (subPathDataPt & E) != 0 && x == midHi + offset && y == midHi && (pathDataPt & E) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, true);
            //         if ((pathDataPt & S) != 0 && (subPathDataPt & W) != 0 && x == midLo - offset && y == midLo && (pathDataPt & W) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, false);
            //         if ((pathDataPt & S) != 0 && (subPathDataPt & E) != 0 && x == midHi + offset && y == midLo && (pathDataPt & E) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, true);

            //         if ((pathDataPt & N) != 0 && (subPathDataPt & NW) != 0 && x == midLo - offset && y == midHi + 1 && (pathDataPt & W) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, false);
            //         if ((pathDataPt & N) != 0 && (subPathDataPt & NW) != 0 && x == midLo - offset && y == midHi + 2)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, false);
            //         if ((pathDataPt & N) != 0 && (subPathDataPt & NE) != 0 && x == midHi + offset && y == midHi + 1 && (pathDataPt & E) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, true);
            //         if ((pathDataPt & N) != 0 && (subPathDataPt & NE) != 0 && x == midHi + offset && y == midHi + 2)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, true);

            //         if ((pathDataPt & S) != 0 && (subPathDataPt & SW) != 0 && x == midLo - offset && y == midLo - 1 && (pathDataPt & W) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, false);
            //         if ((pathDataPt & S) != 0 && (subPathDataPt & SW) != 0 && x == midLo - offset && y == midLo - 2)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, false);
            //         if ((pathDataPt & S) != 0 && (subPathDataPt & SE) != 0 && x == midHi + offset && y == midLo - 1 && (pathDataPt & E) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, true);
            //         if ((pathDataPt & S) != 0 && (subPathDataPt & SE) != 0 && x == midHi + offset && y == midLo - 2)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, true);

            //         // E-W path
            //         if ((pathDataPt & W) != 0 && (subPathDataPt & N) != 0 && x == midLo && y == midHi + offset && (pathDataPt & N) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, false);
            //         if ((pathDataPt & E) != 0 && (subPathDataPt & N) != 0 && x == midHi && y == midHi + offset && (pathDataPt & N) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, true);
            //         if ((pathDataPt & W) != 0 && (subPathDataPt & S) != 0 && x == midLo && y == midLo - offset && (pathDataPt & S) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, false);
            //         if ((pathDataPt & E) != 0 && (subPathDataPt & S) != 0 && x == midHi && y == midLo - offset && (pathDataPt & S) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, true);

            //         if ((pathDataPt & E) != 0 && (subPathDataPt & NE) != 0 && x == midHi + 1 && y == midHi + offset && (pathDataPt & N) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, false);
            //         if ((pathDataPt & E) != 0 && (subPathDataPt & NE) != 0 && x == midHi + 2 && y == midHi + offset)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, true);
            //         if ((pathDataPt & E) != 0 && (subPathDataPt & SE) != 0 && x == midHi + 1 && y == midLo - offset && (pathDataPt & S) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, false);
            //         if ((pathDataPt & E) != 0 && (subPathDataPt & SE) != 0 && x == midHi + 2 && y == midLo - offset)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, true);

            //         if ((pathDataPt & W) != 0 && (subPathDataPt & NW) != 0 && x == midLo - 1 && y == midHi + offset && (pathDataPt & N) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, true);
            //         if ((pathDataPt & W) != 0 && (subPathDataPt & NW) != 0 && x == midLo - 2 && y == midHi + offset)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, false);
            //         if ((pathDataPt & W) != 0 && (subPathDataPt & SW) != 0 && x == midLo - 1 && y == midLo - offset && (pathDataPt & S) == 0)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], false, true);
            //         if ((pathDataPt & W) != 0 && (subPathDataPt & SW) != 0 && x == midLo - 2 && y == midLo - offset)
            //             PaintPathTile(x, y, index, pathTiles[ICorner], true, false);

            //         if (pathTiles[CardOut] != null)
            //         {
            //             // NE-SW path
            //             if ((pathDataPt & NE) != 0 && (subPathDataPt & SE) != 0 && x == midHi && y == midLo && (pathDataPt & SE) == 0)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & NE) != 0 && (subPathDataPt & SE) != 0 && x == midHi + offset && y == midLo && (pathDataPt & SE) == 0)
            //                 if ((pathDataPt & E) == 0 && (subPathDataPt & E) != 0)
            //                     PaintPathTile(x, y, index, pathTiles[ICorner], false, true);
            //                 else
            //                     PaintPathTile(x, y, index, pathTiles[CardOut], false, true);
            //             else if ((pathDataPt & NE) != 0 && (subPathDataPt & E) != 0 && x == midHi + 1 && y == midLo)
            //                 PaintPathTile(x, y, index, pathTiles[CardOut], true, false);

            //             if ((pathDataPt & NE) != 0 && (subPathDataPt & E) != 0 && x == midHi + 1 && y == midHi)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & NE) != 0 && (subPathDataPt & E) != 0 && x == midHi + 2 && y == midHi)
            //                 PaintPathTile(x, y, index, pathTiles[ICorner], true, true);

            //             if ((pathDataPt & SW) != 0 && (subPathDataPt & SE) != 0 && x == midHi && y == midLo && (pathDataPt & SE) == 0)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & SW) != 0 && (subPathDataPt & SE) != 0 && x == midHi && y == midLo - offset && (pathDataPt & SE) == 0)
            //                 if ((pathDataPt & S) == 0 && (subPathDataPt & S) != 0)
            //                     PaintPathTile(x, y, index, pathTiles[ICorner], false, true);
            //                 else
            //                     PaintPathTile(x, y, index, pathTiles[CardOut], true, false);
            //             else if ((pathDataPt & SW) != 0 && (subPathDataPt & S) != 0 && x == midHi && y == midLo - 1)
            //                 PaintPathTile(x, y, index, pathTiles[CardOut], false, true);

            //             if ((pathDataPt & SW) != 0 && (subPathDataPt & S) != 0 && x == midLo && y == midLo - 1)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & SW) != 0 && (subPathDataPt & S) != 0 && x == midLo && y == midLo - 2)
            //                 PaintPathTile(x, y, index, pathTiles[ICorner], true, false);


            //             if ((pathDataPt & NE) != 0 && (subPathDataPt & NW) != 0 && x == midLo && y == midHi && (pathDataPt & NW) == 0)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & NE) != 0 && (subPathDataPt & NW) != 0 && x == midLo && y == midHi + offset && (pathDataPt & NW) == 0)
            //                 if ((pathDataPt & N) == 0 && (subPathDataPt & N) != 0)
            //                     PaintPathTile(x, y, index, pathTiles[ICorner], false, false);
            //                 else
            //                     PaintPathTile(x, y, index, pathTiles[CardOut], true, true);
            //             else if ((pathDataPt & NE) != 0 && (subPathDataPt & N) != 0 && x == midLo && y == midHi + 1)
            //                 PaintPathTile(x, y, index, pathTiles[CardOut], false, false);

            //             if ((pathDataPt & NE) != 0 && (subPathDataPt & N) != 0 && x == midHi && y == midHi + 1)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & NE) != 0 && (subPathDataPt & N) != 0 && x == midHi && y == midHi + 2)
            //                 PaintPathTile(x, y, index, pathTiles[ICorner], true, true);

            //             if ((pathDataPt & SW) != 0 && (subPathDataPt & NW) != 0 && x == midLo && y == midHi && (pathDataPt & SE) == 0)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & SW) != 0 && (subPathDataPt & NW) != 0 && x == midLo - offset && y == midHi && (pathDataPt & SE) == 0)
            //                 if ((pathDataPt & W) == 0 && (subPathDataPt & W) != 0)
            //                     PaintPathTile(x, y, index, pathTiles[ICorner], false, false);
            //                 else
            //                     PaintPathTile(x, y, index, pathTiles[CardOut], false, false);
            //             else if ((pathDataPt & SW) != 0 && (subPathDataPt & W) != 0 && x == midLo - 1 && y == midHi)
            //                 PaintPathTile(x, y, index, pathTiles[CardOut], true, true);

            //             if ((pathDataPt & SW) != 0 && (subPathDataPt & W) != 0 && x == midLo - 1 && y == midLo)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & SW) != 0 && (subPathDataPt & W) != 0 && x == midLo - 2 && y == midLo)
            //                 PaintPathTile(x, y, index, pathTiles[ICorner], true, false);


            //             // NW-SE path
            //             if ((pathDataPt & NW) != 0 && (subPathDataPt & SW) != 0 && x == midLo && y == midLo && (pathDataPt & SW) == 0)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & NW) != 0 && (subPathDataPt & SW) != 0 && x == midLo - offset && y == midLo && (pathDataPt & SW) == 0)
            //                 if ((pathDataPt & E) == 0 && (subPathDataPt & W) != 0)
            //                     PaintPathTile(x, y, index, pathTiles[ICorner], true, false);
            //                 else
            //                     PaintPathTile(x, y, index, pathTiles[CardOut], false, false);
            //             else if ((pathDataPt & NW) != 0 && (subPathDataPt & W) != 0 && x == midLo - 1 && y == midLo)
            //                 PaintPathTile(x, y, index, pathTiles[CardOut], true, false);

            //             if ((pathDataPt & NW) != 0 && (subPathDataPt & W) != 0 && x == midLo - 1 && y == midHi)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & NW) != 0 && (subPathDataPt & W) != 0 && x == midLo - 2 && y == midHi)
            //                 PaintPathTile(x, y, index, pathTiles[ICorner], false, false);

            //             if ((pathDataPt & SE) != 0 && (subPathDataPt & SW) != 0 && x == midLo && y == midLo && (pathDataPt & SW) == 0)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & SE) != 0 && (subPathDataPt & SW) != 0 && x == midLo && y == midLo - offset && (pathDataPt & SW) == 0)
            //                 if ((pathDataPt & S) == 0 && (subPathDataPt & S) != 0)
            //                     PaintPathTile(x, y, index, pathTiles[ICorner], true, false);
            //                 else
            //                     PaintPathTile(x, y, index, pathTiles[CardOut], true, false);
            //             else if ((pathDataPt & SE) != 0 && (subPathDataPt & S) != 0 && x == midLo && y == midLo - 1)
            //                 PaintPathTile(x, y, index, pathTiles[CardOut], false, false);

            //             if ((pathDataPt & SE) != 0 && (subPathDataPt & S) != 0 && x == midHi && y == midLo - 1)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & SE) != 0 && (subPathDataPt & S) != 0 && x == midHi && y == midLo - 2)
            //                 PaintPathTile(x, y, index, pathTiles[ICorner], false, true);


            //             if ((pathDataPt & NW) != 0 && (subPathDataPt & NE) != 0 && x == midHi && y == midHi && (pathDataPt & NE) == 0)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & NW) != 0 && (subPathDataPt & NE) != 0 && x == midHi && y == midHi + offset && (pathDataPt & NE) == 0)
            //                 if ((pathDataPt & N) == 0 && (subPathDataPt & N) != 0)
            //                     PaintPathTile(x, y, index, pathTiles[ICorner], true, true);
            //                 else
            //                     PaintPathTile(x, y, index, pathTiles[CardOut], true, true);
            //             else if ((pathDataPt & NW) != 0 && (subPathDataPt & N) != 0 && x == midHi && y == midHi + 1)
            //                 PaintPathTile(x, y, index, pathTiles[CardOut], false, true);

            //             if ((pathDataPt & NW) != 0 && (subPathDataPt & N) != 0 && x == midLo && y == midHi + 1)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & NW) != 0 && (subPathDataPt & N) != 0 && x == midLo && y == midHi + 2)
            //                 PaintPathTile(x, y, index, pathTiles[ICorner], false, false);

            //             if ((pathDataPt & SE) != 0 && (subPathDataPt & NE) != 0 && x == midHi && y == midHi && (pathDataPt & NE) == 0)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & SE) != 0 && (subPathDataPt & NE) != 0 && x == midHi + offset && y == midHi && (pathDataPt & NE) == 0)
            //                 if ((pathDataPt & E) == 0 && (subPathDataPt & E) != 0)
            //                     PaintPathTile(x, y, index, pathTiles[ICorner], true, true);
            //                 else
            //                     PaintPathTile(x, y, index, pathTiles[CardOut], false, true);
            //             else if ((pathDataPt & SE) != 0 && (subPathDataPt & E) != 0 && x == midHi + 1 && y == midHi)
            //                 PaintPathTile(x, y, index, pathTiles[CardOut], true, true);

            //             if ((pathDataPt & SE) != 0 && (subPathDataPt & E) != 0 && x == midHi + 1 && y == midLo)
            //                 SetPathTile(index, water, false, false);
            //             if ((pathDataPt & SE) != 0 && (subPathDataPt & E) != 0 && x == midHi + 2 && y == midLo)
            //                 PaintPathTile(x, y, index, pathTiles[ICorner], false, true);
            //         }
            //     }
            //     return hasPath;
            // }
        }


        // Smoothes terrain for roads and rivers by averaging corner heights of matching tiles
        struct SmoothRoadsTerrainJob : IJob
        {
            [ReadOnly]
            public NativeArray<byte> tilemapData;

            public NativeArray<float> heightmapData;

            public int hDim;
            public int tDim;
            public Rect locationRect;

            public void Execute()
            {
                for (int y = 1; y < hDim-2; y++)
                {
                    for (int x = 1; x < hDim-2; x++)
                    {
                        if (!locationRect.Contains(new Vector2(x, y)))
                        {
                            int idx = JobA.Idx(y, x, hDim);
                            int tIdx = JobA.Idx(x, y, tDim);

                            byte tile = tilemapData[tIdx];
                            if (tIdx < tilemapData.Length && (tile == road || tile == water_temp)) // || (tile >= 5 && tile <= 7) || (tile >= 20 && tile <= 22) || (tile >= 30 && tile <= 32)))
                            {
                                SmoothRoad(idx);
                                SmoothRoad(idx + 1);
                                SmoothRoad(idx + hDim);
                                SmoothRoad(idx + hDim + 1);
                            }
                        }
                    }
                }
            }

            void SmoothRoad(int idx)
            {
                float height = heightmapData[idx];
                float h1 = heightmapData[idx + hDim];
                float h2 = heightmapData[idx + 1];
                float h3 = heightmapData[idx - hDim];
                float h4 = heightmapData[idx - 1];
                heightmapData[idx] = (height + h1 + h2 + h3 + h4) / 5;
            }
        }
    }
}