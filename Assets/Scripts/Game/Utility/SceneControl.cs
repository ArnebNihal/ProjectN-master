// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity
// Original Author: Gavin Clayton (interkarma@dfworkshop.net)
// Contributors:    
// 
// Notes:
//

using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;

namespace DaggerfallWorkshop.Game.Utility
{
    /// <summary>
    /// Launches game or startup scene based on path validation.
    /// </summary>
    public class SceneControl : MonoBehaviour
    {
        public const int StartupSceneIndex = 0;
        public const int GameSceneIndex = 1;
        public GameObject defaultSky = null;

        static bool optionsRequested;
        static bool setupCompleted;
        static bool thankYouShown;

        public static void MarkSetupCompleted()
        {
            setupCompleted = true;
        }

        /// <summary>
        /// Continue the ProjectN startup sequence: optional thank-you page,
        /// optional setup/options wizard, then the game scene/main menu.
        /// </summary>
        public static void ContinueToMainMenu()
        {
            if (DaggerfallUnity.Settings.ShowThankYouScreen && !thankYouShown)
            {
                thankYouShown = true;
                DaggerfallUI.PostMessage(DaggerfallUIMessages.dfuiThankYouWizard);
                return;
            }

            if (!setupCompleted && optionsRequested)
            {
                DaggerfallUI.PostMessage(DaggerfallUIMessages.dfuiSetupGameWizard);
                return;
            }

            SceneManager.LoadScene(GameSceneIndex);
        }

        void Start()
        {
            // Resolution
            if (DaggerfallUnity.Settings.ExclusiveFullscreen && DaggerfallUnity.Settings.Fullscreen)
            {
                Screen.SetResolution(
                    DaggerfallUnity.Settings.ResolutionWidth,
                    DaggerfallUnity.Settings.ResolutionHeight,
                    FullScreenMode.ExclusiveFullScreen);
            }
            else
            {
                Screen.SetResolution(
                    DaggerfallUnity.Settings.ResolutionWidth,
                    DaggerfallUnity.Settings.ResolutionHeight,
                    DaggerfallUnity.Settings.Fullscreen);
            }

            optionsRequested = DaggerfallUnity.Settings.ShowOptionsAtStart || Input.anyKey;
            setupCompleted = false;
            thankYouShown = false;

            // Required-mod gate runs as early as possible: after game files are
            // valid, missing DET/RMB must be resolved before setup/options or the
            // main menu can be reached.
            if (!DaggerfallUnity.Instance.IsPathValidated)
            {
                if (defaultSky != null)
                    defaultSky.SetActive(true);

                DaggerfallUI.PostMessage(DaggerfallUIMessages.dfuiSetupGameWizard);
            }
            else if (!ProjectNRequiredMods.AreAllInstalled())
            {
                if (defaultSky != null)
                    defaultSky.SetActive(true);

                // Release builds do not redistribute DET and RMB Resource Pack.
                DaggerfallUI.PostMessage(DaggerfallUIMessages.dfuiMissingModsWizard);
            }
            else
            {
                if (defaultSky != null)
                    defaultSky.SetActive(true);
                ContinueToMainMenu();
            }
        }

        //if scenes not in build menu, not guarenteed to be correct!
        public static int GetCurrentSceneIndex()
        {
            int index = SceneManager.GetActiveScene().buildIndex;
            DaggerfallUnity.LogMessage("scene index = " + index, false);
            return index;
        }

        public static bool StartupSceneLoaded()
        {
            return GetCurrentSceneIndex() == StartupSceneIndex;
        }

        public static bool GameSceneLoaded()
        {
            return GetCurrentSceneIndex() == GameSceneIndex;
        }


    }
}
