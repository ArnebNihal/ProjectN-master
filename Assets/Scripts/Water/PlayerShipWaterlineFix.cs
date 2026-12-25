// Project:         Iliac Puddle No More
// License:         MIT
// Ported onto the ProjectN terrain-owned ocean surface.

using DaggerfallConnect;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Banking;
using UnityEngine;

namespace DeepWaters
{
    /// <summary>
    /// Keeps the player-owned ship location anchored to the ocean surface
    /// instead of the seafloor height sample.
    /// </summary>
    internal class PlayerShipWaterlineFix : MonoBehaviour
    {
        private const float CheckInterval = 0.5f;
        private const float PositionTolerance = 0.05f;

        private float nextCheckTime;

        void OnEnable()
        {
            DeepWaterRuntime.OnTransientReset += ScheduleImmediateCheck;
        }

        void OnDisable()
        {
            DeepWaterRuntime.OnTransientReset -= ScheduleImmediateCheck;
        }

        void LateUpdate()
        {
            if (Time.time < nextCheckTime)
                return;

            nextCheckTime = Time.time + CheckInterval;
            AnchorCurrentShipLocation();
        }

        private void ScheduleImmediateCheck()
        {
            nextCheckTime = 0f;
        }

        private static void AnchorCurrentShipLocation()
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame() || gameManager.StreamingWorld == null)
                return;

            AnchorShipLocation(gameManager.StreamingWorld.CurrentPlayerLocationObject);
        }

        private static void AnchorShipLocation(DaggerfallLocation location)
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame())
                return;

            if (!IsOwnedShipLocation(location))
                return;

            float oceanY;
            if (!DeepWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanY))
                return;

            Vector3 position = location.transform.position;
            if (Mathf.Abs(position.y - oceanY) <= PositionTolerance)
                return;

            position.y = oceanY;
            location.transform.position = position;
        }

        private static bool IsOwnedShipLocation(DaggerfallLocation location)
        {
            if (location == null ||
                location.Summary.LocationType != DFRegion.LocationTypes.HomeYourShips ||
                !DaggerfallBankManager.OwnsShip)
            {
                return false;
            }

            DFPosition shipCoords = DaggerfallBankManager.GetShipCoords();
            return shipCoords != null &&
                location.Summary.MapPixelX == shipCoords.X &&
                location.Summary.MapPixelY == shipCoords.Y;
        }
    }
}
