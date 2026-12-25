// ProjectN Water2 swim subsystem installer.
// Terrain owns the seabed, so the swim path has no floor mesh, coast proxy, or
// collider gate to bootstrap. This just hosts the swim components.

using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DeepWaters
{
    public static class ProjectNSwimInstall
    {
        private const string DefaultHostName = "ProjectN_SwimDriver";

        public static bool Installed { get; private set; }

        /// <summary>
        /// Installs the outdoor swim subsystem on a persistent host object.
        /// Safe to call more than once.
        /// </summary>
        public static void Install()
        {
            if (Installed)
                return;

            GameObject host = new GameObject(DefaultHostName);
            Object.DontDestroyOnLoad(host);
            Install(host);
        }

        /// <summary>
        /// Installs the outdoor swim subsystem onto an existing host object.
        /// </summary>
        public static void Install(GameObject host)
        {
            if (host == null)
                return;

            OutdoorSwimDriver.Install(host);

            if (host.GetComponent<OutdoorSwimMovementController>() == null)
                host.AddComponent<OutdoorSwimMovementController>();

            if (host.GetComponent<DeepWaterSwimWorldTracker>() == null)
                host.AddComponent<DeepWaterSwimWorldTracker>();

            if (Time.maximumDeltaTime > 0.1f)
                Time.maximumDeltaTime = 0.1f;

            Installed = true;
            Debug.Log("[ProjectN Water] swim subsystem installed on " + host.name);
        }
    }
}
