// ProjectN Water2 core. Distance bake format derived from Deep Waters
// (Iliac Puddle No More, MIT, jet082).

using System.IO;
using DaggerfallConnect.Arena2;
using UnityEngine;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Coarse world distance-to-coast field (DistanceBake.bytes, v6, 1 cell per
    /// map pixel in the ProjectN bake). Used only for the far part of the
    /// continental shelf; near-shore distance comes from the live sampler's
    /// own per-tile water mask.
    /// </summary>
    public static class ProjectNCoastDistance
    {
        const uint Magic = 0x44574442; // 'DWDB'
        const ushort RequiredVersion = 6;
        const int HeaderByteSize = 18;

        static bool loaded;
        static byte[] distanceCells;
        static int widthCells;
        static int heightCells;
        static int subCellsX;
        static int subCellsY;
        static float distanceScaleMeters;

        public static bool IsLoaded { get { return loaded; } }

        public static void Reset()
        {
            loaded = false;
            distanceCells = null;
            widthCells = 0;
            heightCells = 0;
            subCellsX = 0;
            subCellsY = 0;
            distanceScaleMeters = 0f;
        }


        /// <summary>
        /// Streams only the header and distance grid from disk instead of
        /// loading the 391 MB file (the other fields are not used by Water2).
        /// </summary>
        public static bool TryLoadFile(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < HeaderByteSize)
                        return false;
                    uint magic = br.ReadUInt32();
                    ushort version = br.ReadUInt16();
                    int sX = br.ReadUInt16();
                    int sY = br.ReadUInt16();
                    int pX = br.ReadUInt16();
                    int pY = br.ReadUInt16();
                    int scale = br.ReadUInt16();
                    int fine = br.ReadUInt16();
                    if (magic != Magic || version != RequiredVersion ||
                        pX != MapsFile.MaxMapPixelX || pY != MapsFile.MaxMapPixelY ||
                        sX <= 0 || sY <= 0 || scale <= 0)
                    {
                        Debug.LogWarning("[ProjectN Water] Distance bake header unsupported or world mismatch.");
                        return false;
                    }
                    if (scale * 255f < ProjectNBathymetry.ShelfRampMeters)
                    {
                        Debug.LogWarning("[ProjectN Water] Distance bake range " + (scale * 255f) +
                                         " m is shorter than the shelf ramp; rejecting stale bake.");
                        return false;
                    }
                    long cellCount = (long)pX * sX * pY * sY;
                    if (cellCount <= 0 || cellCount > int.MaxValue || fs.Length - HeaderByteSize < cellCount)
                    {
                        Debug.LogWarning("[ProjectN Water] Distance bake grid truncated.");
                        return false;
                    }
                    byte[] cells = new byte[cellCount];
                    int read = 0;
                    while (read < cells.Length)
                    {
                        int n = br.Read(cells, read, cells.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read != cells.Length)
                        return false;
                    distanceCells = cells;
                    widthCells = pX * sX;
                    heightCells = pY * sY;
                    subCellsX = sX;
                    subCellsY = sY;
                    distanceScaleMeters = scale;
                    loaded = true;
                    Debug.Log("[ProjectN Water] Coast distance bake loaded: " + pX + "x" + pY +
                              " pixels, " + sX + "x" + sY + " subcells, " + scale + " m/byte, fine=" + fine + ".");
                    return true;
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[ProjectN Water] Could not load coast distance bake: " + ex.Message);
                return false;
            }
        }

        public static bool TryLoadBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length < HeaderByteSize)
            {
                Debug.LogWarning("[ProjectN Water] Distance bake missing or truncated.");
                return false;
            }

            using (MemoryStream ms = new MemoryStream(bytes, false))
            using (BinaryReader br = new BinaryReader(ms))
            {
                uint magic = br.ReadUInt32();
                ushort version = br.ReadUInt16();
                int sX = br.ReadUInt16();
                int sY = br.ReadUInt16();
                int pX = br.ReadUInt16();
                int pY = br.ReadUInt16();
                int scale = br.ReadUInt16();
                int fine = br.ReadUInt16();

                if (magic != Magic || version != RequiredVersion)
                {
                    Debug.LogWarning("[ProjectN Water] Distance bake header unsupported (magic/version).");
                    return false;
                }
                if (pX != MapsFile.MaxMapPixelX || pY != MapsFile.MaxMapPixelY)
                {
                    Debug.LogWarning("[ProjectN Water] Distance bake dimensions " + pX + "x" + pY +
                                     " do not match world " + MapsFile.MaxMapPixelX + "x" + MapsFile.MaxMapPixelY + ".");
                    return false;
                }
                if (sX <= 0 || sY <= 0 || scale <= 0)
                {
                    Debug.LogWarning("[ProjectN Water] Distance bake has invalid scale/subcell header.");
                    return false;
                }
                if (scale * 255f < ProjectNBathymetry.ShelfRampMeters)
                {
                    Debug.LogWarning("[ProjectN Water] Distance bake range " + (scale * 255f) +
                                     " m is shorter than the shelf ramp " + ProjectNBathymetry.ShelfRampMeters +
                                     " m; rejecting stale bake.");
                    return false;
                }

                int w = pX * sX;
                int h = pY * sY;
                long cellCount = (long)w * h;
                if (cellCount <= 0 || cellCount > int.MaxValue || bytes.Length - HeaderByteSize < cellCount)
                {
                    Debug.LogWarning("[ProjectN Water] Distance bake grid truncated.");
                    return false;
                }

                byte[] cells = new byte[cellCount];
                int read = 0;
                while (read < cells.Length)
                {
                    int n = br.Read(cells, read, cells.Length - read);
                    if (n <= 0)
                        break;
                    read += n;
                }
                if (read != cells.Length)
                {
                    Debug.LogWarning("[ProjectN Water] Distance bake grid could not be read.");
                    return false;
                }

                distanceCells = cells;
                widthCells = w;
                heightCells = h;
                subCellsX = sX;
                subCellsY = sY;
                distanceScaleMeters = scale;
                loaded = true;

                Debug.Log("[ProjectN Water] Coast distance bake loaded: " + pX + "x" + pY +
                          " pixels, " + sX + "x" + sY + " subcells, " + scale + " m/byte, fine=" + fine + ".");
                return true;
            }
        }

        /// <summary>
        /// Distance in metres to the nearest coast for tile-local fractions:
        /// fracX grows east, fracZ grows north.
        /// </summary>
        public static float SampleMeters(int mapPixelX, int mapPixelY, float fracX, float fracZ)
        {
            if (!loaded || distanceCells == null)
                return float.MaxValue;

            // Inputs are map-pixel lattice coordinates aligned 1:1 with the
            // height sampler. The shipped bake has 1 subcell/pixel; only
            // higher-resolution bakes need the half-cell centering.
            float gx = mapPixelX * subCellsX + Mathf.Clamp01(fracX) * subCellsX;
            float southFrac = 1f - Mathf.Clamp01(fracZ);
            float gy = mapPixelY * subCellsY + southFrac * subCellsY;
            if (subCellsX > 1) gx -= 0.5f;
            if (subCellsY > 1) gy -= 0.5f;

            int x0 = Mathf.Clamp(Mathf.FloorToInt(gx), 0, widthCells - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(gy), 0, heightCells - 1);
            int x1 = Mathf.Min(x0 + 1, widthCells - 1);
            int y1 = Mathf.Min(y0 + 1, heightCells - 1);
            float tx = Mathf.Clamp01(gx - x0);
            float ty = Mathf.Clamp01(gy - y0);

            float d00 = distanceCells[y0 * widthCells + x0] * distanceScaleMeters;
            float d10 = distanceCells[y0 * widthCells + x1] * distanceScaleMeters;
            float d01 = distanceCells[y1 * widthCells + x0] * distanceScaleMeters;
            float d11 = distanceCells[y1 * widthCells + x1] * distanceScaleMeters;

            float a = Mathf.Lerp(d00, d10, tx);
            float b = Mathf.Lerp(d01, d11, tx);
            return Mathf.Lerp(a, b, ty);
        }
    }
}
