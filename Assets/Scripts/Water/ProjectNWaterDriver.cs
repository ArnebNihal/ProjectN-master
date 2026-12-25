// ProjectN Water2 lightweight runtime driver. Keeps camera depth mode and the
// underwater shader global up to date. Swim/fog systems attach here later.

using DaggerfallWorkshop.Game;
using UnityEngine;

namespace DaggerfallWorkshop
{
    [DefaultExecutionOrder(-31000)]
    public class ProjectNWaterDriver : MonoBehaviour
    {
        static ProjectNWaterDriver instance;

        public static void Install()
        {
            if (instance != null)
                return;
            GameObject go = new GameObject("ProjectN_WaterDriver");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<ProjectNWaterDriver>();
            go.AddComponent<DeepWaters.ProjectNUnderwaterFogDriver>();
            DeepWaters.ProjectNSwimInstall.Install(go);
            ProjectNWaterSurface.Install();
            DeepWaters.ProjectNWaterContentBootstrap.Install(go);
            if (Time.maximumDeltaTime > 0.1f)
                Time.maximumDeltaTime = 0.1f;
        }
    }
}
