// Project:         Iliac Puddle No More
// License:         MIT

using System.Collections.Generic;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DeepWaters
{
    /// <summary>
    /// Spawns and manages underwater decoration billboards.
    /// Uses a worker queue processed at a safe point in the engine's update cycle.
    /// </summary>
	public static class UnderwaterDecorations
    {
		/// <summary>Return true to suppress a decoration at the supplied world-space position.</summary>
		public static event System.Func<DaggerfallTerrain, Vector3, bool> ShouldSuppressDecoration;

        private const int MaxTilesPerWorkCycle = 1;
        private const int MaxDecorationsPerTileHardCap = 2304;
        private const int SampleStride = 3;
		private const float MaxExistingTileWorkBeforeDecorationMs = 1f;
        private const float MinimumDecorationSpacing = 5f;
        private const float MinimumSeafloorDepth = 8f;
        private const float SeafloorClearance = 0.25f;
        private const float AnimatedSeafloorClearance = 0.75f;
        private const float SurfaceDecorationClearance = 0.5f;
        private const float MaxDecorationSlopeDegrees = 35f;
        private const float BubbleFallbackVisualHeightNativeUnits = 72f;

        private static readonly Queue<DaggerfallTerrain> workQueue = new Queue<DaggerfallTerrain>();
		private static readonly Queue<PendingDecorationBatch> pendingBatchQueue = new Queue<PendingDecorationBatch>();
        private static readonly HashSet<DaggerfallTerrain> queuedTerrains = new HashSet<DaggerfallTerrain>();
        private static readonly Dictionary<UnderwaterDecorationRecord, float> authoredVisualHeightCache =
            new Dictionary<UnderwaterDecorationRecord, float>();
        private static bool installed;
        private static bool loggedVisualHeightFailure;
		private static int lastProcessFrame = -1;
		private static bool decorationSuppressionFailureLogged;

        internal static int PendingWorkCount
        {
            get { return workQueue.Count + pendingBatchQueue.Count; }
        }

        internal static int QueuedTerrainCount
        {
            get { return queuedTerrains.Count; }
        }

        private class DecorationMarker : MonoBehaviour
        {
            internal int MapPixelX;
            internal int MapPixelY;
            internal TerrainData TerrainData;
            internal float[,] HeightmapSamples;
        }

		private sealed class PendingDecorationBatch
		{
			internal DaggerfallTerrain Terrain;
			internal int MapPixelX;
			internal int MapPixelY;
			internal TerrainData TerrainData;
			internal float[,] HeightmapSamples;
			internal List<UnderwaterDecorationPlacementInfo> Positions;
			internal int ArchiveWarmupIndex;
		}

        internal static void Install()
        {
            if (installed)
                return;

			StreamingWorld.OnUpdateTerrainsEnd += ProcessWorkQueue;
            DeepWaterRuntime.OnTransientReset += ResetRuntimeState;
            DaggerfallTerrain.OnPromoteTerrainData += HandlePromote;
            PlayerGPS.OnMapPixelChanged += HandleMapPixelChanged;
            installed = true;
        }

		internal static void ProcessWorkQueue()
		{
			if (lastProcessFrame == Time.frameCount)
				return;

			lastProcessFrame = Time.frameCount;
			if (!DeepWaterRuntime.CanRunHeavyRuntimeWork)
				return;
			if (ProcessPendingBatch())
				return;

			int processed = 0;
			while (workQueue.Count > 0 && processed < MaxTilesPerWorkCycle)
			{
				processed++;
				DaggerfallTerrain dfTerrain = workQueue.Dequeue();
				queuedTerrains.Remove(dfTerrain);
				if (dfTerrain == null)
					continue;

				Terrain terrain = dfTerrain.GetComponent<Terrain>();
				if (terrain == null || terrain.terrainData == null)
					continue;

				if (dfTerrain.MapData.heightmapSamples == null)
					continue;

				if (!CanPopulate())
				{
					RemoveDecoration(dfTerrain);
					ClearDecorationMarker(dfTerrain);
					continue;
				}

				if (!HasPromotedWaterTerrain(dfTerrain))
					continue;

				if (ShouldPreservePlayerTileDecorations(dfTerrain))
					continue;

				if (IsCurrentDecoration(dfTerrain))
					continue;

				PopulateTile(dfTerrain, terrain.terrainData);
			}
		}


        internal static void RefreshPlayerArea()
        {
            if (!DeepWaterRuntime.CanRunLightRuntimeWork)
                return;

            EnqueueLoadedPlayerArea();
        }

		/// <summary>Removes this mod's owned decoration batch and queues a deterministic rebuild.</summary>
		public static void RefreshLoadedTile(DaggerfallTerrain terrain)
		{
			if (terrain == null)
				return;

			RemoveDecoration(terrain);
			ClearDecorationMarker(terrain);
			Enqueue(terrain);
		}

		internal static List<UnderwaterDecorationPlacementInfo> FilterPlacements(
			Transform parent,
			List<UnderwaterDecorationPlacementInfo> positions)
		{
			System.Func<DaggerfallTerrain, Vector3, bool> callbacks = ShouldSuppressDecoration;
			if (parent == null || positions == null || positions.Count == 0 || callbacks == null)
				return positions;

			DaggerfallTerrain terrain = parent.GetComponentInParent<DaggerfallTerrain>();
			System.Delegate[] subscribers = callbacks.GetInvocationList();
			for (int i = positions.Count - 1; i >= 0; i--)
			{
				Vector3 worldPosition = parent.TransformPoint(positions[i].LocalPosition);
				if (EvaluateDecorationSuppression(subscribers, terrain, worldPosition))
					positions.RemoveAt(i);
			}

			return positions;
		}

		private static bool EvaluateDecorationSuppression(
			System.Delegate[] subscribers,
			DaggerfallTerrain terrain,
			Vector3 worldPosition)
		{
			bool suppress = false;
			for (int i = 0; i < subscribers.Length; i++)
			{
				try
				{
					suppress |= ((System.Func<DaggerfallTerrain, Vector3, bool>)subscribers[i])(terrain, worldPosition);
				}
				catch (System.Exception exception)
				{
					if (!decorationSuppressionFailureLogged)
					{
						decorationSuppressionFailureLogged = true;
						Debug.LogWarning("[DeepWaters.Decorations] ShouldSuppressDecoration subscriber threw: " +
							exception.Message);
					}
				}
			}

			return suppress;
		}

        private static void ResetRuntimeState()
        {
            workQueue.Clear();
			pendingBatchQueue.Clear();
            queuedTerrains.Clear();

            DecorationMarker[] markers = Resources.FindObjectsOfTypeAll<DecorationMarker>();
            for (int i = 0; i < markers.Length; i++)
            {
                DecorationMarker marker = markers[i];
                if (marker == null || !marker.gameObject.scene.IsValid())
                    continue;

                DaggerfallTerrain dfTerrain = marker.GetComponent<DaggerfallTerrain>();
                if (dfTerrain != null)
                    RemoveDecoration(dfTerrain);

                Object.Destroy(marker);
            }
        }

        private static void HandleMapPixelChanged(DFPosition mapPixel)
        {
            if (!DeepWaterRuntime.CanRunLightRuntimeWork)
                return;

            DeepWaterTerrainLookup.Clear();
            EnqueueAroundMapPixel(mapPixel);
        }

        private static void EnqueueLoadedPlayerArea()
        {
            var gameManager = GameManager.Instance;
            var playerGPS = gameManager != null ? gameManager.PlayerGPS : null;
            if (playerGPS == null) return;

            EnqueueAroundMapPixel(playerGPS.CurrentMapPixel);
        }

        private static void EnqueueAroundMapPixel(DFPosition mapPixel)
        {
            var gameManager = GameManager.Instance;
            var sw = gameManager != null ? gameManager.StreamingWorld : null;
            if (sw == null) return;

            int radius = GetPopulateRadius();
            for (int ring = 0; ring <= radius; ring++)
            for (int dx = -ring; dx <= ring; dx++)
            for (int dy = -ring; dy <= ring; dy++)
            {
                if (Mathf.Max(System.Math.Abs(dx), System.Math.Abs(dy)) != ring)
                    continue;

                var go = sw.GetTerrainFromPixel(mapPixel.X + dx, mapPixel.Y + dy);
                if (go == null) continue;
                var dfTerrain = go.GetComponent<DaggerfallTerrain>();
                Enqueue(dfTerrain);
            }
        }

        private static void HandlePromote(DaggerfallTerrain sender, TerrainData terrainData)
        {
            if (sender == null) return;

            // Terrain promotion is now the single freshness signal: the
            // seafloor is the promoted heightmap, so any existing decoration
            // group built from the previous heights is stale. Invalidate even
            // while UI/pause or load grace blocks the work queue.
            var marker = sender.GetComponent<DecorationMarker>();
            if (marker != null)
            {
                RemoveDecoration(sender);
                ClearDecorationMarker(sender);
            }

            if (!IsWithinPopulateRadius(sender))
                return;

            Enqueue(sender);
        }

        private static bool IsWithinPopulateRadius(DaggerfallTerrain dfTerrain)
        {
            var pgps = GameManager.Instance?.PlayerGPS;
            if (pgps == null || dfTerrain == null)
                return true;

            int populateRadius = GetPopulateRadius();
            int dx = dfTerrain.MapPixelX - pgps.CurrentMapPixel.X;
            int dy = dfTerrain.MapPixelY - pgps.CurrentMapPixel.Y;
            return System.Math.Abs(dx) <= populateRadius &&
                   System.Math.Abs(dy) <= populateRadius;
        }

		private static int GetPopulateRadius()
		{
			int radius = DeepWaters.Instance != null ? DeepWaters.Instance.DecorationPopulateRadius : 1;
            return Mathf.Clamp(radius, 1, 3);
        }
        
        private static void PopulateTile(DaggerfallTerrain dfTerrain, TerrainData terrainData)
        {
            // Save Unity's global Random state and seed it from this tile's
            // map coordinates so the SAME tile always generates the SAME
            // decoration set across save/load. Without this, every visit to
            // a coastline rolled different pass counts, sample jitter, picks,
            // and (for issue 8) random scales — making players see the
            // seafloor reshuffle on every reload.
            UnityEngine.Random.State previousState = UnityEngine.Random.state;
            UnityEngine.Random.InitState(TileDecorationSeed(dfTerrain.MapPixelX, dfTerrain.MapPixelY));
            try
            {
                int passes = RollDecorationPasses();
                if (passes <= 0)
                {
                    MarkCurrentTerrain(dfTerrain);
                    return;
                }

                List<UnderwaterDecorationPlacementInfo> positions =
                    BuildDecorationPositions(dfTerrain, terrainData, passes);
                if (positions.Count == 0)
                    return;

                TrimDecorationPositions(positions);
				pendingBatchQueue.Enqueue(new PendingDecorationBatch
				{
					Terrain = dfTerrain,
					MapPixelX = dfTerrain.MapPixelX,
					MapPixelY = dfTerrain.MapPixelY,
					TerrainData = terrainData,
					HeightmapSamples = dfTerrain.MapData.heightmapSamples,
					Positions = positions,
				});
            }
            finally
            {
                UnityEngine.Random.state = previousState;
            }
        }

        private static int TileDecorationSeed(int mapPixelX, int mapPixelY)
        {
            // Two-prime hash, identical pattern used elsewhere in this mod
            // for spatial cell keys. Stable across runs/saves.
            unchecked
            {
                return (mapPixelX * 73856093) ^ (mapPixelY * 19349663);
            }
        }

        private static List<UnderwaterDecorationPlacementInfo> BuildDecorationPositions(
            DaggerfallTerrain dfTerrain,
            TerrainData terrainData,
            int passes)
        {
			int cap = GetDecorationCap();
            var positions = new List<UnderwaterDecorationPlacementInfo>(cap);
            var spacingGrid = new Dictionary<int, List<Vector2>>(Mathf.Max(32, cap / 4));
            int climateIndex = ProjectNWaterContentUtil.GetBiomeClimateIndex(dfTerrain);
            int totalPasses = DecorationPassesForBiome(passes, climateIndex);

            for (int i = 0; i < totalPasses; i++)
			{
                GenerateBillboardPositions(dfTerrain, terrainData, climateIndex, positions, spacingGrid);
				if (positions.Count >= cap)
					break;
			}

            return positions;
        }

        private static int DecorationPassesForBiome(int passes, int climateIndex)
        {
            if (passes <= 0)
                return 0;

            WaterBiome biome = PassiveFishSpeciesCatalog.ClimateToBiome(climateIndex);
            if (biome == WaterBiome.OpenOcean)
                return Mathf.CeilToInt(passes * 1.35f);
            if (biome == WaterBiome.Desert)
                return Mathf.CeilToInt(passes * 0.55f);

            return passes;
        }

        private static void GenerateBillboardPositions(
            DaggerfallTerrain dfTerrain,
            TerrainData terrainData,
            int climateIndex,
            List<UnderwaterDecorationPlacementInfo> positions,
            Dictionary<int, List<Vector2>> spacingGrid)
        {
            var sampler = DaggerfallUnity.Instance.TerrainSampler;
            float oceanLocalY = (sampler.OceanElevation / sampler.MaxTerrainHeight) * terrainData.size.y;
            float[,] heights = dfTerrain.MapData.heightmapSamples;
            int hDim0 = heights.GetLength(0);
            int hDim1 = heights.GetLength(1);
            float oceanThresholdNormalised = sampler.OceanElevation / sampler.MaxTerrainHeight;
            Vector3 origin = dfTerrain.transform.position;
            for (int gy = 0; gy < hDim0 - 1; gy += SampleStride)
            for (int gx = 0; gx < hDim1 - 1; gx += SampleStride)
            {
                int sy = gy + Random.Range(0, SampleStride);
                int sx = gx + Random.Range(0, SampleStride);
                if (sy >= hDim0 || sx >= hDim1) continue;
                if (heights[sy, sx] > oceanThresholdNormalised + 1e-5f) continue;

                float fracX = (float)sx / (hDim1 - 1);
                float fracZ = (float)sy / (hDim0 - 1);
                float localX = fracX * terrainData.size.x;
                float localZ = fracZ * terrainData.size.z;

                // The promoted heightmap IS the seafloor now. Sample its
                // normalized height directly and reject steep shore slopes.
                float seafloorLocalY = heights[sy, sx] * terrainData.size.y;
                float slopeDegrees = terrainData.GetSteepness(fracX, fracZ);
                if (oceanLocalY - seafloorLocalY < MinimumSeafloorDepth) continue;
				if (slopeDegrees > MaxDecorationSlopeDegrees) continue;

                UnderwaterDecorationRecord record = UnderwaterDecorationCatalog.PickRecord(climateIndex);
                float visualHeight;
                if (!TryGetDecorationVisualHeight(record, UnderwaterDecorationBatchFactory.DecorationScaleMax, out visualHeight)) continue;

                float billboardBaseLocalY = seafloorLocalY + GetSeafloorClearance(record);
                if (billboardBaseLocalY >= oceanLocalY) continue;
                if (billboardBaseLocalY + visualHeight > oceanLocalY - SurfaceDecorationClearance) continue;

                Vector3 localPos = new Vector3(localX, billboardBaseLocalY, localZ);
                if (!CanPlaceDecoration(localPos, spacingGrid)) continue;

                positions.Add(new UnderwaterDecorationPlacementInfo(record, localPos));
            }
        }

        private static float GetSeafloorClearance(UnderwaterDecorationRecord record)
        {
            return UnderwaterDecorationCatalog.UsesArchiveAnimation(record)
                ? AnimatedSeafloorClearance
                : SeafloorClearance;
        }

        private static bool TryGetDecorationVisualHeight(
            UnderwaterDecorationRecord record,
            float scaleFactor,
            out float visualHeight)
        {
            float authoredHeight;
            if (!TryGetAuthoredDecorationVisualHeight(record, out authoredHeight))
            {
                visualHeight = 0f;
                return false;
            }

            visualHeight = authoredHeight * Mathf.Max(0.01f, scaleFactor);
            return visualHeight > 0f;
        }

        private static bool TryGetAuthoredDecorationVisualHeight(UnderwaterDecorationRecord record, out float visualHeight)
        {
            if (authoredVisualHeightCache.TryGetValue(record, out visualHeight))
                return visualHeight > 0f;

            visualHeight = 0f;
            DaggerfallUnity dfUnity = DaggerfallUnity.Instance;
            if (dfUnity == null || dfUnity.MeshReader == null)
                return false;

            // GetScaledBillboardSize (and the replacement probe) trigger a full
            // DFU texture load, which NREs inside TextureReader.GetTexture2D
            // when an archive fails to load (null albedoMap deref — a stock-DFU
            // bug we can't patch). A record whose texture won't load must skip
            // cleanly rather than throw up through the whole populate pass; the
            // result is cached below so a record is only probed once.
            try
            {
                Vector2 archiveSize = dfUnity.MeshReader.GetScaledBillboardSize(record.Archive, record.Record);
                if (archiveSize.y > 0f)
                    visualHeight = archiveSize.y * MeshReader.GlobalScale;
                else if (record.Archive == 106)
                    visualHeight = BubbleFallbackVisualHeightNativeUnits * MeshReader.GlobalScale;

                if (DaggerfallUnity.Settings.AssetInjection &&
                    !UnderwaterDecorationCatalog.UsesArchiveAnimation(record))
                {
                    UnderwaterDecorationReplacementInfo replacementInfo;
                    if (UnderwaterDecorationReplacementCache.TryGet(record, out replacementInfo) &&
                        replacementInfo.BatchSize.y > 0f)
                    {
                        visualHeight = Mathf.Max(
                            visualHeight,
                            replacementInfo.BatchSize.y * MeshReader.GlobalScale);
                    }
                }
            }
            catch (System.Exception ex)
            {
                if (!loggedVisualHeightFailure)
                {
                    loggedVisualHeightFailure = true;
                    Debug.LogWarning("[DeepWaters.Decorations] DFU texture load failed for decoration " +
                        record.Archive + ":" + record.Record + "; skipping this record. " + ex.Message);
                }
                visualHeight = 0f;
            }

            authoredVisualHeightCache[record] = visualHeight;
            return visualHeight > 0f;
        }

		private static bool ProcessPendingBatch()
		{
			while (pendingBatchQueue.Count > 0)
			{
				PendingDecorationBatch pending = pendingBatchQueue.Peek();
				if (!IsPendingBatchCurrent(pending))
				{
					pendingBatchQueue.Dequeue();
					continue;
				}

				if (!CanPopulate())
				{
					pendingBatchQueue.Dequeue();
					RemoveDecoration(pending.Terrain);
					ClearDecorationMarker(pending.Terrain);
					continue;
				}

				if (ShouldPreservePlayerTileDecorations(pending.Terrain))
				{
					pendingBatchQueue.Dequeue();
					continue;
				}

				if (UnderwaterDecorationBatchFactory.PumpArchiveWarmup(pending.Positions, ref pending.ArchiveWarmupIndex))
					return true;

				pendingBatchQueue.Dequeue();
				RemoveDecoration(pending.Terrain);
				UnityEngine.Random.State previousState = UnityEngine.Random.state;
				UnityEngine.Random.InitState(TileDecorationSeed(pending.MapPixelX, pending.MapPixelY) ^ 0x5A17);
				try
				{
					UnderwaterDecorationBatchFactory.Spawn(pending.Terrain.transform, pending.Positions);
				}
				finally
				{
					UnityEngine.Random.state = previousState;
				}
				MarkCurrentTerrain(pending.Terrain);
				return true;
			}

			return false;
		}

		private static bool IsPendingBatchCurrent(PendingDecorationBatch pending)
		{
			if (pending == null ||
				pending.Terrain == null ||
				pending.Positions == null ||
				pending.Positions.Count == 0)
			{
				return false;
			}

			Terrain pendingTerrain = pending.Terrain.GetComponent<Terrain>();
			return pending.Terrain.MapPixelX == pending.MapPixelX &&
				pending.Terrain.MapPixelY == pending.MapPixelY &&
				pending.TerrainData != null &&
				pendingTerrain != null &&
				pendingTerrain.terrainData == pending.TerrainData &&
				pending.HeightmapSamples != null &&
				pending.Terrain.MapData.heightmapSamples == pending.HeightmapSamples &&
				HasPromotedWaterTerrain(pending.Terrain);
		}

        private static bool CanPlaceDecoration(Vector3 localPos, Dictionary<int, List<Vector2>> spacingGrid)
        {
            int cellX = Mathf.FloorToInt(localPos.x / MinimumDecorationSpacing);
            int cellZ = Mathf.FloorToInt(localPos.z / MinimumDecorationSpacing);
            float minDistanceSqr = MinimumDecorationSpacing * MinimumDecorationSpacing;
            Vector2 candidate = new Vector2(localPos.x, localPos.z);

            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                List<Vector2> cellPositions;
                if (!spacingGrid.TryGetValue(GetSpacingCellKey(cellX + dx, cellZ + dz), out cellPositions))
                    continue;

                for (int i = 0; i < cellPositions.Count; i++)
                    if ((cellPositions[i] - candidate).sqrMagnitude < minDistanceSqr)
                        return false;
            }

            int key = GetSpacingCellKey(cellX, cellZ);
            List<Vector2> positions;
            if (!spacingGrid.TryGetValue(key, out positions))
            {
                positions = new List<Vector2>();
                spacingGrid.Add(key, positions);
            }

            positions.Add(candidate);
            return true;
        }

        private static int GetSpacingCellKey(int x, int z)
        {
            return (x * 73856093) ^ (z * 19349663);
        }

        private static void TrimDecorationPositions(List<UnderwaterDecorationPlacementInfo> positions)
        {
            int cap = GetDecorationCap();
            if (positions == null || positions.Count <= cap)
                return;

            for (int i = positions.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                UnderwaterDecorationPlacementInfo swap = positions[i];
                positions[i] = positions[j];
                positions[j] = swap;
            }

            positions.RemoveRange(cap, positions.Count - cap);
        }

		private static int GetDecorationCap()
		{
			return DeepWaters.Instance != null
				? Mathf.Clamp(DeepWaters.Instance.MaxDecorationsPerTile, 1, MaxDecorationsPerTileHardCap)
				: MaxDecorationsPerTileHardCap;
		}

        private static void MarkCurrentTerrain(DaggerfallTerrain dfTerrain)
        {
            var marker = dfTerrain.GetComponent<DecorationMarker>() ?? dfTerrain.gameObject.AddComponent<DecorationMarker>();
            Terrain terrain = dfTerrain.GetComponent<Terrain>();
            marker.MapPixelX = dfTerrain.MapPixelX;
            marker.MapPixelY = dfTerrain.MapPixelY;
            marker.TerrainData = terrain != null ? terrain.terrainData : null;
            marker.HeightmapSamples = dfTerrain.MapData.heightmapSamples;
        }

        private static bool CanPopulate()
        {
            // Decorations belong to the underwater world, not the visible water
            // plane, so they are gated only by SpawnUnderwaterDecorations — not
            // SpawnWaterSurfaces. (Turning the surface off must not strip the
            // seabed and its dressing.)
            return DeepWaters.Instance != null &&
                   DeepWaters.Instance.SpawnUnderwaterDecorations;
        }

        private static void Enqueue(DaggerfallTerrain dfTerrain)
        {
            if (dfTerrain != null && queuedTerrains.Add(dfTerrain))
                workQueue.Enqueue(dfTerrain);
        }

        private static bool IsCurrentDecoration(DaggerfallTerrain dfTerrain)
        {
            var marker = dfTerrain.GetComponent<DecorationMarker>();
            Terrain terrain = dfTerrain.GetComponent<Terrain>();
            return marker != null &&
                   marker.MapPixelX == dfTerrain.MapPixelX &&
                   marker.MapPixelY == dfTerrain.MapPixelY &&
                   marker.TerrainData != null &&
                   terrain != null &&
                   marker.TerrainData == terrain.terrainData &&
                   marker.HeightmapSamples != null &&
                   marker.HeightmapSamples == dfTerrain.MapData.heightmapSamples &&
                   HasPromotedWaterTerrain(dfTerrain);
        }

        private static bool HasPromotedWaterTerrain(DaggerfallTerrain dfTerrain)
        {
            return ProjectNWaterContentUtil.HasPromotedWaterTerrain(dfTerrain);
        }

        private static bool ShouldPreservePlayerTileDecorations(DaggerfallTerrain dfTerrain)
        {
            if (dfTerrain == null)
                return false;

            var playerGPS = GameManager.Instance != null ? GameManager.Instance.PlayerGPS : null;
            if (playerGPS == null)
                return false;

            if (dfTerrain.MapPixelX != playerGPS.CurrentMapPixel.X ||
                dfTerrain.MapPixelY != playerGPS.CurrentMapPixel.Y)
            {
                return false;
            }

            return dfTerrain.transform.Find(UnderwaterDecorationBatchFactory.GroupName) != null;
        }

        private static void RemoveDecoration(DaggerfallTerrain dfTerrain)
        {
			if (dfTerrain == null)
				return;

			for (int i = dfTerrain.transform.childCount - 1; i >= 0; i--)
			{
				Transform child = dfTerrain.transform.GetChild(i);
				if (child == null || child.name != UnderwaterDecorationBatchFactory.GroupName)
					continue;

				child.name = UnderwaterDecorationBatchFactory.GroupName + "_Removing";
				child.gameObject.SetActive(false);
				Object.Destroy(child.gameObject);
			}
        }

		private static void ClearDecorationMarker(DaggerfallTerrain dfTerrain)
		{
			var marker = dfTerrain.GetComponent<DecorationMarker>();
			if (marker != null)
			{
				marker.MapPixelX = int.MinValue;
				marker.MapPixelY = int.MinValue;
				marker.TerrainData = null;
				marker.HeightmapSamples = null;
				Object.Destroy(marker);
			}
		}

        private static int RollDecorationPasses()
        {
            float frequency = Mathf.Max(0f, DeepWaters.Instance.DecorationFrequency);
            int passes = Mathf.FloorToInt(frequency);
            if (Random.value < frequency - passes)
                passes++;

            return passes;
        }
    }
}
