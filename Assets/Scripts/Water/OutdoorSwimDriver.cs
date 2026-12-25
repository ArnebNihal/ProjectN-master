// Project:         Iliac Puddle No More
// License:         MIT

using System.Collections.Generic;
using System.Reflection;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.Serialization;
using UnityEngine;

namespace DeepWaters
{
	/// <summary>
	/// Stable, read-only outdoor water state and player-column queries for other mods.
	/// </summary>
	public static class DeepWaterPlayer
	{
		/// <summary>Raised after any published water-state property changes.</summary>
		public static event System.Action OnStateChanged;

		/// <summary>
		/// Return true to suppress Deep Waters swimming for the current frame.
		/// Intended for boats, moving platforms, cutscenes, and similar integrations.
		/// </summary>
		public static event System.Func<bool> ShouldSuppressOutdoorSwimming
		{
			add
			{
				suppressionCallbacks += value;
				suppressionSubscribers = suppressionCallbacks != null
					? suppressionCallbacks.GetInvocationList()
					: noSuppressionSubscribers;
			}
			remove
			{
				suppressionCallbacks -= value;
				suppressionSubscribers = suppressionCallbacks != null
					? suppressionCallbacks.GetInvocationList()
					: noSuppressionSubscribers;
				if (suppressionCallbacks == null)
					suppressionFailureLogged = false;
			}
		}

		/// <summary>True while the exterior player has grace-smoothed, shore-vetoed water contact.</summary>
		public static bool IsInWater { get; private set; }

		/// <summary>True while Deep Waters is driving exterior swim movement.</summary>
		public static bool IsSwimming { get; private set; }

		/// <summary>True while Deep Waters classifies the player's head as submerged.</summary>
		public static bool IsHeadSubmerged { get; private set; }

		/// <summary>True while Deep Waters' exterior underwater presentation is active.</summary>
		public static bool IsUnderwater { get; private set; }

		public static bool TryGetWaterColumn(
			out DaggerfallTerrain terrain,
			out float surfaceWorldY,
			out float seafloorWorldY,
			out float depth)
		{
			terrain = null;
			surfaceWorldY = 0f;
			seafloorWorldY = 0f;
			depth = 0f;
			if (!OutdoorSwimDriver.IsExteriorContextActive)
				return false;

			ProjectNWaterColumn column;
			if (!OutdoorSwimDriver.TryGetPlayerWaterColumn(out column))
				return false;

			terrain = column.DaggerfallTerrain;
			surfaceWorldY = column.SurfaceWorldY;
			seafloorWorldY = column.SeafloorWorldY;
			depth = column.Depth;
			return terrain != null;
		}

		internal static bool EvaluateSwimmingSuppression()
		{
			System.Delegate[] subscribers = suppressionSubscribers;
			if (subscribers.Length == 0)
				return false;

			bool suppress = false;
			for (int i = 0; i < subscribers.Length; i++)
			{
				System.Delegate subscriber = subscribers[i];
				try { suppress |= ((System.Func<bool>)subscriber)(); }
				catch (System.Exception exception)
				{
					if (!suppressionFailureLogged)
					{
						suppressionFailureLogged = true;
						Debug.LogWarning("[DeepWaters.Player] ShouldSuppressOutdoorSwimming subscriber threw: " +
							exception.Message);
					}
				}
			}

			return suppress;
		}

		internal static void PublishState(
			bool isInWater,
			bool isSwimming,
			bool isHeadSubmerged,
			bool isUnderwater)
		{
			if (IsInWater == isInWater &&
				IsSwimming == isSwimming &&
				IsHeadSubmerged == isHeadSubmerged &&
				IsUnderwater == isUnderwater)
			{
				return;
			}

			IsInWater = isInWater;
			IsSwimming = isSwimming;
			IsHeadSubmerged = isHeadSubmerged;
			IsUnderwater = isUnderwater;
			stateChangePending = true;
		}

		internal static void ClearState()
		{
			PublishState(false, false, false, false);
		}

		internal static void FlushStateChange()
		{
			if (!stateChangePending)
				return;

			stateChangePending = false;
			System.Action callbacks = OnStateChanged;
			if (callbacks == null)
				return;

			System.Delegate[] subscribers = callbacks.GetInvocationList();
			for (int i = 0; i < subscribers.Length; i++)
			{
				try { ((System.Action)subscribers[i])(); }
				catch (System.Exception exception)
				{
					Debug.LogWarning("[DeepWaters.Player] OnStateChanged subscriber threw: " + exception.Message);
				}
			}
		}

		private static readonly System.Delegate[] noSuppressionSubscribers = new System.Delegate[0];
		private static System.Func<bool> suppressionCallbacks;
		private static System.Delegate[] suppressionSubscribers = noSuppressionSubscribers;
		private static bool suppressionFailureLogged;
		private static bool stateChangePending;
	}

    /// <summary>
    /// Outdoor swim driver — tricks DFU's PlayerEnterExit into running its dungeon
    /// swim logic outdoors by forging the dungeon/water state around its Update.
    /// Uses two MonoBehaviours with opposite execution orders to bracket the frame:
    /// this one forges before PlayerEnterExit.Update, OutdoorSwimDriverAfter
    /// restores after it (and after PlayerMotor.Update has overwritten the forged
    /// OnExteriorWater, re-forging it for the rest of the frame).
    ///
    /// Ownership model (the part that keeps the surface stable — don't fight DFU):
    ///  - DFU computes the swim flags, then the mod reasserts them for outdoor
    ///    surface-swim cases where DFU's dungeon waterline check would clear them.
    ///  - DFU owns movement. LevitateMotor moves the swimmer, including its native
    ///    surface ascent cap, which sits just below PlayerEnterExit's swim
    ///    threshold so gravity never flaps at the waterline.
    ///  - DFU owns the pose. DecideHeightAction sinks on water entry from the
    ///    forged OnExteriorWater; the only intervention is KeepSurfaceCameraUnsunk,
    ///    which un-sinks the camera while the head is clear of the surface.
    ///  - The mod owns: the ocean surface level, underwater presentation (fog),
    ///    boat suppression, shore exit, and the swim extras in
    ///    OutdoorSwimMovementController. The terrain collider is always solid
    ///    and owns the seabed; there is no collider gate or floor mesh.
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    internal class OutdoorSwimDriver : MonoBehaviour
    {
        private const short NoWaterSentinel = 10000;

        // Swim-state thresholds. The swim check point is the player's transform
        // plus DFU's classic offset (PlayerSwimCheckY); the player is swimming
        // while it is within these clearances of the waterline — i.e. mostly
        // submerged. Being above water (boat deck, shore) is naturally NOT
        // swimming, which is what makes boats work with no special-casing.
        //
        // INVARIANT: while forged, blockWaterLevel is published at
        // ocean + SwimExitClearance (see ForgedSwimWaterLineY), because vanilla
        // PlayerEnterExit.Update re-derives IsPlayerSwimming from blockWaterLevel
        // every frame with the same formula IsPlayerAtSwimmingDepth uses. The two
        // state machines therefore agree by construction. Publishing a LOWER line
        // (the old ocean + SwimPhysicsSurfaceOffset) left a 0.20m band where
        // vanilla un-swam and PostPhaseRestore re-swam every frame; each
        // LevitateMotor.IsSwimming toggle latches PlayerMotor.CancelMovement,
        // which froze the player at the shore until the contact grace expired.
        // SwimExitClearance must still stay ABOVE SwimPhysicsSurfaceOffset: DFU's
        // float ceiling is oceanY + offset - 0.32, so this gap (0.20m) is the
        // stable margin that holds the surface float below the swim-exit line.
        private const float SwimEnterClearance = 0.10f;
        private const float SwimExitClearance = 0.75f;
        private const float SwimPhysicsSurfaceOffset = 0.55f;

        // Presentation (underwater camera/fog) thresholds.
        private const float HeadDiveBelowSurface = 0.02f;
        private const float CameraEnterUnderwaterClearance = 0.04f;
        private const float CameraExitUnderwaterClearance = 0.08f;
        private const float FogCameraClearance = 0.65f;
        private const float OutdoorRenderFogDensityMin = 0.0f;
        private const float OutdoorRenderFogDensityFallbackMax = 0.0012f;
        private const float OutdoorRenderFogDensityCeiling = 0.030f;

        // Shore detection.
        private const float ShoreGroundProbeHeight = 1.25f;
        private const float ShoreGroundProbeDistance = 3.25f;
        private const float ShoreGroundOceanMargin = 0.50f;

        // Player water-contact probing (TryGetPlayerWaterColumn).
		private const float WaterContactMinimumDepth = 0.5f;
        private const float WaterContactGraceSeconds = 1.25f;
        // Crouch-dive headroom: a wading player (swim-check ~ocean+0.75) can
        // still start a dive with Crouch, but solid decks above the water
        // (Warm Ashes ships) stay far outside water contact.
        private const float DescendWaterContactAllowance = 1.5f;
        private const float WaterContactProbeRadiusMin = 0.35f;
        private const float WaterContactProbeRadiusMax = 0.75f;

        // Boats.
        private const string BoatEffectBundleName = "ImOnABoat";
        private const string ComeSailAwayBoatEffectBundleName = "I'm On A Boat";

		private readonly OutdoorSwimDfuBridge dfuBridge = new OutdoorSwimDfuBridge();
		private bool currentlyForged;
		private UnderwaterFog overriddenUnderwaterFog;
		private float savedUnderwaterFogDensityMin;
		private float savedUnderwaterFogDensityMax;
		private bool swimmingSuppressed;
		private static bool exteriorContextActive;

		internal static bool IsExteriorContextActive
		{
			get { return exteriorContextActive; }
		}
        private static bool headWaterStateInitialized;
        private static bool headPresentationUnderwater;

        private float waterContactUntil;
        internal static bool DiagnosticForceDescendInput { get; set; }
		internal static bool DiagnosticForceAscendInput { get; set; }

        internal static OutdoorSwimDriver Install(GameObject host)
        {
            var driver = host.GetComponent<OutdoorSwimDriver>() ?? host.AddComponent<OutdoorSwimDriver>();
            var after = host.GetComponent<OutdoorSwimDriverAfter>() ?? host.AddComponent<OutdoorSwimDriverAfter>();
            after.owner = driver;
            Debug.Log("[ProjectN Water] swim driver installed on " + host.name);
            return driver;
        }

        void Awake()
        {
            if (!dfuBridge.Initialize())
            {
                Debug.LogError("[DeepWaters] Reflection failed: Could not find required private fields in PlayerEnterExit or PlayerMotor. This mod version is likely incompatible with your Daggerfall Unity version.");
                enabled = false;
            }
            else
            {
                Debug.Log("[ProjectN Water] swim driver Awake OK");
            }
        }

        void OnEnable()
        {
            SaveLoadManager.OnStartLoad += OnSaveLoad;
            SaveLoadManager.OnLoad += OnSaveLoad;
			PlayerEnterExit.OnPreTransition += OnPreTransition;
        }

        void OnDestroy()
        {
            SaveLoadManager.OnStartLoad -= OnSaveLoad;
            SaveLoadManager.OnLoad -= OnSaveLoad;
			PlayerEnterExit.OnPreTransition -= OnPreTransition;
        }

        void OnDisable()
        {
			swimmingSuppressed = false;
			exteriorContextActive = false;
			DeepWaterPlayer.ClearState();
			DeepWaterPlayer.FlushStateChange();
            ReleaseSwimMotorFrameSpikeGuard();
        }

        private void OnSaveLoad(SaveData_v1 _)
        {
            ClearOutdoorWaterState();
			DeepWaterPlayer.FlushStateChange();
        }

		private void OnPreTransition(PlayerEnterExit.TransitionEventArgs args)
		{
			if (args == null ||
				(args.TransitionType != PlayerEnterExit.TransitionType.ToDungeonInterior &&
				 args.TransitionType != PlayerEnterExit.TransitionType.ToBuildingInterior))
			{
				return;
			}

			if (currentlyForged)
				Restore();
		}

        void Update()
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame())
			{
				swimmingSuppressed = false;
				exteriorContextActive = false;
				DeepWaterPlayer.ClearState();
                return;
			}

            PlayerEnterExit pex = gameManager.PlayerEnterExit;
            if (pex == null)
			{
				swimmingSuppressed = false;
				exteriorContextActive = false;
				DeepWaterPlayer.ClearState();
                return;
			}

            if (pex.IsPlayerInside)
            {
				swimmingSuppressed = false;
				exteriorContextActive = false;
				DeepWaterPlayer.ClearState();
                ReleaseSwimMotorFrameSpikeGuard();
                if (currentlyForged)
                    Restore();
                return;
            }

			exteriorContextActive = true;
			swimmingSuppressed = IsPlayerOnBoat() || DeepWaterPlayer.EvaluateSwimmingSuppression();
			if (swimmingSuppressed)
            {
				DeepWaterPlayer.ClearState();
                SuppressOutdoorSwimming();
                return;
            }

			bool descendInput = HasDescendInput();
			bool ascendInput = HasAscendInput();
			float oceanSurfaceY = ComputeOceanSurfaceY();
			bool standingOnShore = !descendInput && IsStandingOnShoreGround(oceanSurfaceY);

			bool hasWaterContact = HasRecentCenterWaterContact(oceanSurfaceY, descendInput);
			bool isInWater = hasWaterContact && !standingOnShore;
			bool isSwimming = isInWater && (IsPlayerAtSwimmingDepth(oceanSurfaceY) || descendInput || ShouldHoldSurfaceSwim(ascendInput));
			bool isPresentationUnderwater = isInWater && IsPresentationUnderwater(oceanSurfaceY);
			bool isHeadSubmerged = isInWater && IsPlayerHeadUnderwater(oceanSurfaceY);

            GuardSwimMotorFrameSpike(isSwimming);

            if (standingOnShore)
                ResetHeadWaterState(false);

            if (isSwimming)
                DismountForSwimming();

            if (!descendInput &&
				IsPlayerNearSurfaceForShoreAssist(oceanSurfaceY) &&
                !ProjectNWaterConfig.IsLoadGraceActive() &&
                isSwimming &&
                OutdoorShoreExitAssist.TryMoveToShore(pex, oceanSurfaceY, false, true))
            {
                if (currentlyForged)
                    Restore();

				DeepWaterPlayer.ClearState();
                RequestStandAfterWaterExit();
                ClearCrouchAfterWaterExit();
                return;
            }

			DeepWaterPlayer.PublishState(isInWater, isSwimming, isHeadSubmerged, isPresentationUnderwater);

            if (!isSwimming && !isPresentationUnderwater)
            {
                if (currentlyForged)
                {
                    Restore();
                    RequestStandAfterWaterExit();
                }

                ClearCrouchAfterWaterExit();
                return;
            }

            Forge(pex, oceanSurfaceY, isSwimming);

            if (isPresentationUnderwater)
                ApplyUnderwaterPresentation(pex, oceanSurfaceY);
            else
                RestoreAboveSurfacePresentation(pex);

            if (isSwimming)
                KeepSurfaceCameraUnsunk(isPresentationUnderwater, oceanSurfaceY);
        }

        void FixedUpdate()
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame())
                return;

            PlayerEnterExit pex = gameManager.PlayerEnterExit;
            if (pex == null || pex.IsPlayerInside)
                return;

			if (IsPlayerOnBoat() || swimmingSuppressed)
            {
                SuppressOutdoorSwimming();
                return;
            }

			float oceanSurfaceY = ComputeOceanSurfaceY();
			bool descendInput = HasDescendInput();
            // Run the terrain gate in the physics phase too. Otherwise the
            // CharacterController can collide with a still-solid ocean
            // heightfield for one physics step before Update disables it.
			bool ascendInput = HasAscendInput();
			bool standingOnShore = !descendInput && IsStandingOnShoreGround(oceanSurfaceY);
			bool hasWaterContact = HasRecentCenterWaterContact(oceanSurfaceY, descendInput);
            bool isSwimming = hasWaterContact && !standingOnShore && (IsPlayerAtSwimmingDepth(oceanSurfaceY) || descendInput || ShouldHoldSurfaceSwim(ascendInput));
            bool isPresentationUnderwater = hasWaterContact && !standingOnShore && IsPresentationUnderwater(oceanSurfaceY);

            if (!isSwimming && !isPresentationUnderwater)
                return;

            // Keep the forged water-audio state (blockWaterLevel, OnExteriorWater,
            // submerged flag) current across physics steps, where PlayerMotor's
            // FixedUpdate reads it for gravity suppression.
            ApplyDfuWaterAudioState(pex, oceanSurfaceY, isSwimming);
        }

        /// <summary>
        /// Runs after PlayerEnterExit.Update (via OutdoorSwimDriverAfter). Un-forges
        /// the dungeon flag so the rest of the game sees outdoors, then re-applies
        /// the water state — PlayerMotor.Update has overwritten OnExteriorWater by
        /// now, so it must be forged again for everything later in the frame.
        /// </summary>
        internal void PostPhaseRestore()
        {
            PlayerEnterExit currentPex = GameManager.Instance != null ? GameManager.Instance.PlayerEnterExit : null;
            if (currentPex == null || currentPex.IsPlayerInside)
            {
                DeepWaterPlayer.ClearState();
                return;
            }

			if (IsPlayerOnBoat() || swimmingSuppressed)
            {
				DeepWaterPlayer.ClearState();
                if (currentlyForged)
                    Restore();

                ClearBoatSwimPose();
                return;
            }

            if (!currentlyForged)
                return;

            bool descendInput = HasDescendInput();
			bool ascendInput = HasAscendInput();
			float oceanSurfaceY = ComputeOceanSurfaceY();
			bool standingOnShore = !descendInput && IsStandingOnShoreGround(oceanSurfaceY);
			if (standingOnShore)
			{
				DeepWaterPlayer.ClearState();
				Restore();
                RequestStandAfterWaterExit();
                return;
            }

			var pex = GameManager.Instance.PlayerEnterExit;
			dfuBridge.RestoreDungeonState(pex);

			bool hasWaterContact = HasRecentCenterWaterContact(oceanSurfaceY, descendInput);
			bool isSwimming = hasWaterContact && (IsPlayerAtSwimmingDepth(oceanSurfaceY) || descendInput || ShouldHoldSurfaceSwim(ascendInput));
			bool presentationUnderwater = hasWaterContact && IsPresentationUnderwater(oceanSurfaceY);
			bool headSubmerged = hasWaterContact && IsPlayerHeadUnderwater(oceanSurfaceY);
			DeepWaterPlayer.PublishState(hasWaterContact, isSwimming, headSubmerged, presentationUnderwater);

            ApplyDfuWaterAudioState(pex, oceanSurfaceY, isSwimming);
            ApplyUnderwaterFogSettings(pex);
            pex.UnderwaterFog?.UpdateFog(presentationUnderwater ? PresentationWaterLevelForFog(oceanSurfaceY) : NoWaterSentinel);
            if (presentationUnderwater)
                ApplyNeutralUnderwaterFogColor();
			ClampSurfaceAscent(oceanSurfaceY, isSwimming, ascendInput);
            KeepSurfaceCameraUnsunk(presentationUnderwater, oceanSurfaceY);
        }

        #region Forge / restore

        private void Forge(PlayerEnterExit pex, float oceanSurfaceY, bool isSwimming)
        {
            dfuBridge.ForgeDungeonState(pex);
            ApplyDfuWaterAudioState(pex, oceanSurfaceY, isSwimming);
            currentlyForged = true;
        }

        private void ApplyDfuWaterAudioState(PlayerEnterExit pex, float oceanSurfaceY, bool isSwimming)
        {
            // Do not publish a swim waterline in the not-swimming presentation
            // state. PlayerEnterExit's forged dungeon branch would otherwise
            // re-derive IsPlayerSwimming from that line and keep LevitateMotor
            // swimming even though Deep Waters' authoritative state is false.
            short waterLevel = isSwimming
                ? WorldYToBlockWaterLevel(ForgedSwimWaterLineY(oceanSurfaceY, true))
                : NoWaterSentinel;
            dfuBridge.ApplyWaterAudioState(
                pex,
                waterLevel,
                isSwimming ? PlayerMotor.OnExteriorWaterMethod.Swimming : PlayerMotor.OnExteriorWaterMethod.None,
                IsPlayerHeadUnderwater(oceanSurfaceY));
			ApplyDfuSwimFlags(pex, isSwimming);
        }

        // The published block water line IS the swim-exit threshold, so vanilla's
        // per-frame IsPlayerSwimming recompute (PlayerEnterExit.Update) agrees
        // with IsPlayerAtSwimmingDepth by construction (see the constants block).
        private static float ForgedSwimWaterLineY(float oceanSurfaceY, bool isSwimming)
        {
            float line = oceanSurfaceY + SwimExitClearance;
            if (!isSwimming)
                return line;

            // The descend/ascend-hold overrides claim "swimming" even with the
            // check point above the exit line (e.g. crouch-diving off the
            // sea-level heightfield). Lift the line to cover the swimmer so
            // vanilla agrees for as long as the override holds.
            GameObject player = GameManager.Instance != null ? GameManager.Instance.PlayerObject : null;
            if (player != null)
            {
                float checkY = PlayerSwimCheckY(player.transform.position.y);
                if (checkY >= line)
                    line = checkY + 0.05f;
            }

            return line;
        }

		private static void ApplyDfuSwimFlags(PlayerEnterExit pex, bool isSwimming)
		{
			if (pex != null)
				pex.IsPlayerSwimming = isSwimming;

			GameManager gameManager = GameManager.Instance;
			GameObject player = gameManager != null ? gameManager.PlayerObject : null;
			LevitateMotor levitateMotor = player != null ? player.GetComponent<LevitateMotor>() : null;
			if (levitateMotor != null)
				levitateMotor.IsSwimming = isSwimming;
		}

		private void Restore()
		{
			var pex = GameManager.Instance.PlayerEnterExit;
            dfuBridge.RestoreDungeonState(pex);
            dfuBridge.ApplyWaterAudioState(pex, NoWaterSentinel, PlayerMotor.OnExteriorWaterMethod.None, false);
			ApplyDfuSwimFlags(pex, false);
			pex.UnderwaterFog?.UpdateFog(NoWaterSentinel);
			RestoreUnderwaterFogSettings();
			RestoreSceneFogColor();
            currentlyForged = false;
            ResetHeadWaterState(false);
            // Crouch ("descend") presses while swimming can latch DFU's real
            // crouch state (PlayerMotor recomputes OnExteriorWater by raycast
            // before the late-phase re-forge, so the press reads as a crouch
            // toggle). Clear it for a short window after leaving the water.
            uncrouchAfterExitUntil = Time.time + UncrouchAfterExitSeconds;
        }

        private const float UncrouchAfterExitSeconds = 1.5f;
        private float uncrouchAfterExitUntil;

        private void ClearCrouchAfterWaterExit()
        {
            if (Time.time >= uncrouchAfterExitUntil)
                return;

            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.PlayerMotor == null || !gameManager.PlayerMotor.IsCrouching)
                return;

            GameObject player = gameManager.PlayerObject;
            var heightChanger = player != null ? player.GetComponent<PlayerHeightChanger>() : null;
            if (heightChanger != null &&
                heightChanger.HeightAction != HeightChangeAction.DoUnsinking &&
                heightChanger.HeightAction != HeightChangeAction.DoStanding)
            {
                heightChanger.HeightAction = HeightChangeAction.DoStanding;
            }
        }

        /// <summary>
        /// Save-load teardown. DFU owns the NEWLY loaded scene's dungeon + water
        /// state (it sets isPlayerInsideDungeon on dungeon enter and rewrites
        /// blockWaterLevel per dungeon block). We must NOT force those here: the
        /// old path called Restore()/RestoreDungeonState which set
        /// isPlayerInsideDungeon=false, and loading a DUNGEON save while still
        /// forged from outdoor water then left DFU's dungeon-water swimming
        /// permanently dead. Just drop our OWN forge tracking so Update
        /// re-forges fresh for outdoor water; leave DFU's fields alone.
        /// </summary>
		private void ClearOutdoorWaterState()
		{
			swimmingSuppressed = false;
			exteriorContextActive = false;
			DeepWaterPlayer.ClearState();
			waterContactUntil = 0f;
			RestoreUnderwaterFogSettings();
			RestoreSceneFogColor();
			GameManager gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.PlayerEnterExit == null)
                return;

            currentlyForged = false;
            dfuBridge.DropForgeTracking();
            ResetHeadWaterState(false);
            ReleaseSwimMotorFrameSpikeGuard();
            RequestStandAfterWaterExit();
        }

        private static void RequestStandAfterWaterExit()
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.PlayerObject == null || gameManager.PlayerMotor == null)
                return;

            var heightChanger = gameManager.PlayerObject.GetComponent<PlayerHeightChanger>();
            if (heightChanger == null)
                return;

            bool shouldUnsink = heightChanger.IsInWaterTile ||
                                heightChanger.HeightAction == HeightChangeAction.DoSinking;

            heightChanger.ForcedSwimCrouch = false;

            if (shouldUnsink && heightChanger.HeightAction != HeightChangeAction.DoUnsinking)
            {
                heightChanger.HeightAction = HeightChangeAction.DoUnsinking;
                return;
            }

            heightChanger.IsInWaterTile = false;

            if (gameManager.PlayerMotor.IsCrouching && heightChanger.HeightAction != HeightChangeAction.DoUnsinking)
                heightChanger.HeightAction = HeightChangeAction.DoStanding;
        }

        /// <summary>
        /// While the player's head is clear of the surface, keep the camera at the
        /// unsunk level so they can see above water. DFU's DecideHeightAction sinks
        /// the camera to swim level on (forged) water entry; this un-sinks it again
        /// whenever the player is at the surface rather than underwater.
        /// </summary>
        private void KeepSurfaceCameraUnsunk(bool presentationUnderwater, float oceanSurfaceY)
        {
            var player = GameManager.Instance?.PlayerObject;
            if (player == null)
                return;

            var heightChanger = player.GetComponent<PlayerHeightChanger>();
            if (heightChanger == null)
                return;

            // The old implementation wrote HeightAction.DoUnsinking directly.
            // That restored the 1.80 m standing capsule and set controllerSink
            // false while toggleSink stayed true, so DFU could never sink the
            // player again while swimming. Keep the 0.30 m swim capsule and
            // move only the camera eye above the water.
            bool aboveWater = !presentationUnderwater &&
                              !HasDescendInput() &&
                              IsPlayerHeadClearOfSurface(player, oceanSurfaceY);
            heightChanger.SetSwimCameraSurface(aboveWater);
        }

		private static void ClampSurfaceAscent(float oceanSurfaceY, bool isSwimming, bool ascendInput)
		{
			if (!isSwimming || !ascendInput)
				return;

			GameManager gameManager = GameManager.Instance;
			GameObject player = gameManager != null ? gameManager.PlayerObject : null;
			if (player == null || (gameManager.PlayerMotor != null && gameManager.PlayerMotor.IsLevitating))
				return;

			float waterY = oceanSurfaceY + SwimPhysicsSurfaceOffset;
			float maxPlayerY = waterY - (50 * MeshReader.GlobalScale) + 0.93f;
			Vector3 position = player.transform.position;
			if (position.y <= maxPlayerY)
				return;

			player.transform.position = new Vector3(position.x, maxPlayerY, position.z);
			Physics.SyncTransforms();
		}

        #endregion

        #region Swim state

        private bool IsPlayerAtSwimmingDepth(float oceanSurfaceY)
        {
            var player = GameManager.Instance?.PlayerObject;
            if (player == null)
                return false;

            // Vanilla's exact swim formula against the published water line.
            // The old second clause (feet vs the collider gate's close margin)
            // let the gate's hysteresis band claim "swimming" up to a meter
            // above the water while vanilla disagreed — the shore freeze.
            float clearance = currentlyForged ? SwimExitClearance : SwimEnterClearance;
            return PlayerSwimCheckY(player.transform.position.y) < oceanSurfaceY + clearance;
        }

		private static bool IsPlayerNearSurfaceForShoreAssist(float oceanSurfaceY)
		{
			var player = GameManager.Instance?.PlayerObject;
			return player != null &&
				   PlayerSwimCheckY(player.transform.position.y) >= oceanSurfaceY - SwimExitClearance;
		}

		private bool HasRecentCenterWaterContact(float oceanSurfaceY, bool descendInput = false)
		{
			if (!descendInput && IsStandingOnShoreGround(oceanSurfaceY))
			{
				waterContactUntil = 0f;
				return false;
			}

			if (HasCenterWaterContact(oceanSurfaceY, descendInput))
			{
				waterContactUntil = Time.time + WaterContactGraceSeconds;
				return true;
			}

			if (!descendInput && IsPlayerGrounded())
			{
				waterContactUntil = 0f;
				return false;
			}

			return Time.time < waterContactUntil;
		}

		private static bool IsPlayerGrounded()
		{
			GameManager gameManager = GameManager.Instance;
			if (gameManager == null)
				return false;

			if (gameManager.PlayerMotor != null && gameManager.PlayerMotor.IsGrounded)
				return true;

			GameObject player = gameManager.PlayerObject;
			CharacterController controller = player != null ? player.GetComponent<CharacterController>() : null;
			return controller != null && controller.isGrounded;
		}

        private static bool HasCenterWaterContact(float oceanSurfaceY, bool descendInput)
        {
            GameObject player = GameManager.Instance?.PlayerObject;
            if (player == null)
                return false;

            Vector3 position = player.transform.position;

            // Contact means the body is at the water line, not merely above a
            // water column. Standing on solid geometry over deep water (e.g. a
            // Warm Ashes ship deck) must NOT count: the descend/ascend shortcuts
            // in the swim decision would otherwise turn Crouch/Jump on a dry
            // deck into instant swim mode.
            float allowance = descendInput ? DescendWaterContactAllowance : SwimExitClearance;
            if (PlayerSwimCheckY(position.y) > oceanSurfaceY + allowance)
                return false;

			ProjectNWaterColumn column;
			return TryGetUsableWaterColumn(position.x, position.z, out column);
        }

        private static bool HasDescendInput()
        {
            if (DiagnosticForceDescendInput)
                return true;

            InputManager input = InputManager.Instance;
            return input != null &&
                   (input.HasAction(InputManager.Actions.Crouch) ||
                    input.HasAction(InputManager.Actions.FloatDown));
        }

        private static bool HasAscendInput()
        {
			if (DiagnosticForceAscendInput)
				return true;

            InputManager input = InputManager.Instance;
            return input != null &&
                   (input.HasAction(InputManager.Actions.Jump) ||
                    input.HasAction(InputManager.Actions.FloatUp));
        }

        private bool ShouldHoldSurfaceSwim(bool ascendInput)
        {
			return ascendInput;
        }

        private static readonly RaycastHit[] shoreGroundProbeHits = new RaycastHit[8];

        private bool IsStandingOnShoreGround(float oceanSurfaceY)
        {
            var controller = GameManager.Instance?.PlayerController;
            if (controller == null)
                return false;

            // The probe starts above the capsule, so a single Raycast always
            // returned the player's own collider first; IsShoreGround rightly
            // rejects self-hits, which meant real ground was never seen and
            // this only returned true through the grace window above. Scan all
            // hits and evaluate the nearest non-player one instead.
            Vector3 probe = controller.transform.position + Vector3.up * ShoreGroundProbeHeight;
            int hitCount = Physics.RaycastNonAlloc(
                probe,
                Vector3.down,
                shoreGroundProbeHits,
                ShoreGroundProbeDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            int nearest = -1;
            for (int i = 0; i < hitCount; i++)
            {
                Collider hitCollider = shoreGroundProbeHits[i].collider;
                if (hitCollider == null || hitCollider.transform.IsChildOf(controller.transform))
                    continue;

                if (nearest < 0 || shoreGroundProbeHits[i].distance < shoreGroundProbeHits[nearest].distance)
                    nearest = i;
            }

            if (nearest < 0)
                return false;

            return shoreGroundProbeHits[nearest].point.y >= oceanSurfaceY - ShoreGroundOceanMargin &&
                   OutdoorShoreExitAssist.IsValidShoreStandingHit(shoreGroundProbeHits[nearest], oceanSurfaceY);
        }

        private static float PlayerSwimCheckY(float playerY)
        {
            return playerY + (50 * MeshReader.GlobalScale) - 0.95f;
        }

        private bool IsPlayerHeadUnderwater(float oceanSurfaceY)
        {
            var player = GameManager.Instance?.PlayerObject;
            if (player == null)
                return false;

            float headY = player.transform.position.y + (76 * MeshReader.GlobalScale) - 0.95f;
            return headY < oceanSurfaceY - HeadDiveBelowSurface;
        }

        private static bool IsPlayerHeadClearOfSurface(GameObject player, float oceanSurfaceY)
        {
            float headY = player.transform.position.y + (76 * MeshReader.GlobalScale) - 0.95f;
            return headY > oceanSurfaceY;
        }

        internal static bool IsPresentationUnderwater(float oceanSurfaceY)
        {
            float cameraY = GetCameraY();
            bool shouldBeUnderwater = cameraY < oceanSurfaceY + CameraEnterUnderwaterClearance ||
                                      IsPlayerHeadUnderwaterForPresentation(oceanSurfaceY);
            if (!headWaterStateInitialized)
            {
                headPresentationUnderwater = shouldBeUnderwater;
                headWaterStateInitialized = true;
            }

            if (headPresentationUnderwater)
            {
                if (!shouldBeUnderwater && cameraY > oceanSurfaceY + CameraExitUnderwaterClearance)
                    headPresentationUnderwater = false;
            }
            else if (shouldBeUnderwater)
            {
                headPresentationUnderwater = true;
            }

            return headPresentationUnderwater;
        }

        private static float GetCameraY()
        {
            var cam = GameManager.Instance?.MainCamera;
            return cam != null ? cam.transform.position.y : float.PositiveInfinity;
        }

        private static bool IsPlayerHeadUnderwaterForPresentation(float oceanSurfaceY)
        {
            GameManager gameManager = GameManager.Instance;
            GameObject player = gameManager != null ? gameManager.PlayerObject : null;
            if (player == null)
                return false;

            float headY = player.transform.position.y + (76 * MeshReader.GlobalScale) - 0.95f;
            return headY < oceanSurfaceY - HeadDiveBelowSurface;
        }

        private static void ResetHeadWaterState(bool underwater)
        {
            headPresentationUnderwater = underwater;
            headWaterStateInitialized = false;
        }

        internal static float ComputeOceanSurfaceY()
        {
            GameManager gm = GameManager.Instance;
            GameObject player = gm != null ? gm.PlayerObject : null;
            if (player != null)
            {
                float localSurfaceY;
                if (ProjectNWaterWorld.TryGetWaterSurfaceWorldY(
                        player.transform.position.x, player.transform.position.z, out localSurfaceY))
                    return localSurfaceY;
            }

            float oceanSurfaceY;
			return ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanSurfaceY) ? oceanSurfaceY : 0f;
        }

        #endregion

        #region Player water contact

        internal static bool TryGetPlayerWaterColumn(out ProjectNWaterColumn column)
        {
            column = new ProjectNWaterColumn();

            GameManager gameManager = GameManager.Instance;
            GameObject player = gameManager != null ? gameManager.PlayerObject : null;
            if (player == null)
                return false;

            Vector3 position = player.transform.position;
            if (TryGetUsableWaterColumn(position.x, position.z, out column))
                return true;

            float radius = 0.45f;
            var controller = player.GetComponent<CharacterController>();
            if (controller != null)
                radius = Mathf.Clamp(controller.radius * 0.85f, WaterContactProbeRadiusMin, WaterContactProbeRadiusMax);

            if (TryGetUsableWaterColumn(position.x + radius, position.z, out column) ||
                TryGetUsableWaterColumn(position.x - radius, position.z, out column) ||
                TryGetUsableWaterColumn(position.x, position.z + radius, out column) ||
                TryGetUsableWaterColumn(position.x, position.z - radius, out column))
            {
                return true;
            }

            Camera camera = gameManager != null ? gameManager.MainCamera : null;
            if (camera == null)
                return false;

            Vector3 forward = camera.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                return false;

            forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);
            return TryGetUsableWaterColumn(position.x + forward.x * radius, position.z + forward.z * radius, out column) ||
                   TryGetUsableWaterColumn(position.x - forward.x * radius, position.z - forward.z * radius, out column) ||
                   TryGetUsableWaterColumn(position.x + right.x * radius, position.z + right.z * radius, out column) ||
                   TryGetUsableWaterColumn(position.x - right.x * radius, position.z - right.z * radius, out column);
        }

		internal static bool TryGetAuthoritativeWaterColumn(
			float worldX,
			float worldZ,
			out ProjectNWaterColumn column)
        {
            if (!ProjectNWaterWorld.TryGetWaterColumn(worldX, worldZ, out column))
                return false;

            float seafloorY;
            if (!TryGetSwimmableSeafloorWorldY(worldX, worldZ, out seafloorY))
                return false;

            column.SeafloorWorldY = seafloorY;
			return column.Depth > 0f;
        }

		private static bool TryGetUsableWaterColumn(float worldX, float worldZ, out ProjectNWaterColumn column)
        {
            return TryGetAuthoritativeWaterColumn(worldX, worldZ, out column) &&
                column.Depth >= WaterContactMinimumDepth;
        }

		internal static bool TryGetSwimmableSeafloorWorldY(float worldX, float worldZ, out float seafloorWorldY)
        {
            return ProjectNWaterWorld.TrySampleSolidWorldY(worldX, worldZ, out seafloorWorldY);
        }

        #endregion

        #region Presentation

        private void ApplyUnderwaterPresentation(PlayerEnterExit pex, float oceanSurfaceY)
        {
            ApplyUnderwaterFogSettings(pex);
            pex.UnderwaterFog?.UpdateFog(PresentationWaterLevelForFog(oceanSurfaceY));
            ApplyNeutralUnderwaterFogColor();
        }

		private void ApplyUnderwaterFogSettings(PlayerEnterExit pex)
		{
			if (pex == null || pex.UnderwaterFog == null)
				return;

			if (overriddenUnderwaterFog != pex.UnderwaterFog)
			{
				RestoreUnderwaterFogSettings();
				overriddenUnderwaterFog = pex.UnderwaterFog;
				savedUnderwaterFogDensityMin = overriddenUnderwaterFog.fogDensityMin;
				savedUnderwaterFogDensityMax = overriddenUnderwaterFog.fogDensityMax;
			}

            // Let DFU/Unity fog own rendered geometry. The image effect only
            // fills sky/no-depth gaps and applies a light underwater grade, so
            // using real scene fog avoids screen-space radius bands on terrain.
            float strength = Mathf.Clamp01(ProjectNWaterConfig.UnderwaterFogStrength);
            float configuredDensity = ProjectNWaterConfig.UnderwaterFogDensityMax;
            float fallbackDensity = Mathf.Lerp(0f, OutdoorRenderFogDensityFallbackMax, strength);
            pex.UnderwaterFog.fogDensityMin = OutdoorRenderFogDensityMin;
			pex.UnderwaterFog.fogDensityMax = Mathf.Clamp(
				Mathf.Max(configuredDensity, fallbackDensity),
				0f,
				OutdoorRenderFogDensityCeiling);
		}

		private void RestoreUnderwaterFogSettings()
		{
			if (overriddenUnderwaterFog == null)
				return;

			overriddenUnderwaterFog.fogDensityMin = savedUnderwaterFogDensityMin;
			overriddenUnderwaterFog.fogDensityMax = savedUnderwaterFogDensityMax;
			overriddenUnderwaterFog = null;
		}

        private static bool sceneFogColorOverridden;
        private static Color savedSceneFogColor;

        private static void ApplyNeutralUnderwaterFogColor()
        {
            if (!sceneFogColorOverridden)
            {
                savedSceneFogColor = RenderSettings.fogColor;
                sceneFogColorOverridden = true;
            }

            Color waterColor = ProjectNWaterConfig.GetUnderwaterFogColor();
            float luma = waterColor.r * 0.299f + waterColor.g * 0.587f + waterColor.b * 0.114f;
            float strength = Mathf.Clamp01(ProjectNWaterConfig.UnderwaterFogStrength);
            float neutral = Mathf.Lerp(luma * 0.90f, 0.045f, strength * 0.50f);
            RenderSettings.fogColor = new Color(neutral, neutral, neutral, waterColor.a);
        }

        // Restore the scene fog color the mod overrode for the underwater look.
        // Without this the neutral underwater color lingers after surfacing until
        // DFU/weather happens to rewrite it — the intermittent "fog color stays
        // after a dunk" report.
        private static void RestoreSceneFogColor()
        {
            if (!sceneFogColorOverridden)
                return;

            RenderSettings.fogColor = savedSceneFogColor;
            sceneFogColorOverridden = false;
        }

        private void RestoreAboveSurfacePresentation(PlayerEnterExit pex)
        {
            pex.UnderwaterFog?.UpdateFog(NoWaterSentinel);
            RestoreSceneFogColor();
        }

        private static short PresentationWaterLevelForFog(float oceanSurfaceY)
        {
            var cam = GameManager.Instance?.MainCamera;
            if (cam == null)
                return WorldYToBlockWaterLevel(oceanSurfaceY);

            // Vanilla UnderwaterFog keys off camera height. Third-person cameras can sit
            // above the player while the player's head is underwater, so lift the fog's
            // effective waterline just enough that the active camera still receives fog.
            float adjustedCameraY = cam.transform.position.y + (50 * MeshReader.GlobalScale) - 0.95f;
            float cameraFogWaterY = adjustedCameraY + FogCameraClearance;
            return WorldYToBlockWaterLevel(Mathf.Max(oceanSurfaceY, cameraFogWaterY));
        }

        private static short WorldYToBlockWaterLevel(float worldY)
        {
            return (short)Mathf.Clamp(
                Mathf.Round(-worldY / MeshReader.GlobalScale),
                short.MinValue, short.MaxValue);
        }

        #endregion

        #region Boats

        private static bool IsPlayerOnBoat()
        {
            var manager = GameManager.Instance != null ? GameManager.Instance.PlayerEffectManager : null;
            if (manager == null)
                return false;

            LiveEffectBundle[] bundles = manager.EffectBundles;
            if (bundles == null)
                return false;

            for (int i = 0; i < bundles.Length; i++)
            {
                LiveEffectBundle bundle = bundles[i];
                if (bundle != null && IsBoatEffectBundle(bundle.name))
                    return true;
            }

            return false;
        }

        private static bool IsBoatEffectBundle(string bundleName)
        {
            return bundleName == BoatEffectBundleName ||
                   bundleName == ComeSailAwayBoatEffectBundleName;
        }

        // LevitateMotor moves the player by speed * Time.deltaTime, and the
        // catch-up frame after a map-pixel terrain stall arrives with a huge
        // deltaTime (~1-2s) — one frame of held input lurches the swimmer
        // 8-16m, far outside the collider gate's disabled ring and into an
        // enabled heightfield, which depenetrates them straight up to the
        // surface (the "shoot up when crossing map pixels" eject). Skip DFU's
        // swim movement on those frames by disabling the component before its
        // Update runs (this driver runs at order -32000); the next normal
        // frame re-enables it. Re-enabling here also heals a motor left
        // disabled by older builds.
        private const float MaxSwimFrameDeltaSeconds = 0.099f;
        private const float MaxSwimMotorSpikeSuppressionSeconds = 0.20f;
        private bool suppressedSwimMotorForFrameSpike;
        private float swimMotorSpikeSuppressedUntil;

        private void GuardSwimMotorFrameSpike(bool isSwimming)
        {
            GameManager gameManager = GameManager.Instance;
            GameObject player = gameManager != null ? gameManager.PlayerObject : null;
            LevitateMotor levitateMotor = player != null ? player.GetComponent<LevitateMotor>() : null;
            if (levitateMotor == null)
                return;

			bool spike = isSwimming &&
						 !levitateMotor.IsLevitating &&
						 Time.deltaTime > MaxSwimFrameDeltaSeconds;
            if (spike && levitateMotor.enabled)
            {
                levitateMotor.enabled = false;
                suppressedSwimMotorForFrameSpike = true;
                swimMotorSpikeSuppressedUntil = Time.unscaledTime + MaxSwimMotorSpikeSuppressionSeconds;
            }
            else if (suppressedSwimMotorForFrameSpike &&
                     (!spike || Time.unscaledTime >= swimMotorSpikeSuppressedUntil))
            {
                // A full-map streaming stall can exceed MaxSwimFrameDeltaSeconds
                // for many consecutive frames. Never leave the swim motor
                // disabled indefinitely; that made the player float at the
                // surface until the pause menu produced a clean frame.
                levitateMotor.enabled = true;
                suppressedSwimMotorForFrameSpike = false;
            }
        }

        private void ReleaseSwimMotorFrameSpikeGuard()
        {
            if (!suppressedSwimMotorForFrameSpike)
                return;

            GameManager gameManager = GameManager.Instance;
            GameObject player = gameManager != null ? gameManager.PlayerObject : null;
            LevitateMotor levitateMotor = player != null ? player.GetComponent<LevitateMotor>() : null;
            if (levitateMotor != null && !levitateMotor.enabled)
                levitateMotor.enabled = true;

            suppressedSwimMotorForFrameSpike = false;
        }

        private void SuppressOutdoorSwimming()
        {
            ResetHeadWaterState(false);
            ReleaseSwimMotorFrameSpikeGuard();
            if (currentlyForged)
                Restore();

            ClearBoatSwimPose();
        }

        private void ClearBoatSwimPose()
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null)
                return;

            PlayerEnterExit pex = gameManager.PlayerEnterExit;
            if (pex != null)
            {
                dfuBridge.ApplyWaterAudioState(pex, NoWaterSentinel, PlayerMotor.OnExteriorWaterMethod.None, false);
				ApplyDfuSwimFlags(pex, false);
            }

            GameObject player = gameManager.PlayerObject;
            if (player == null)
                return;

            var heightChanger = player.GetComponent<PlayerHeightChanger>();
            if (heightChanger != null)
            {
                bool shouldUnsink = heightChanger.IsInWaterTile ||
                                    heightChanger.HeightAction == HeightChangeAction.DoSinking;
                heightChanger.ForcedSwimCrouch = false;
                if (shouldUnsink && heightChanger.HeightAction != HeightChangeAction.DoUnsinking)
                    heightChanger.HeightAction = HeightChangeAction.DoUnsinking;

                heightChanger.IsInWaterTile = false;
            }
        }

        private static void DismountForSwimming()
        {
            TransportManager transportManager = GameManager.Instance.TransportManager;
            if (transportManager == null)
                return;

            if (transportManager.TransportMode == TransportModes.Horse ||
                transportManager.TransportMode == TransportModes.Cart)
            {
                transportManager.TransportMode = TransportModes.Foot;
            }
        }

        #endregion

    }

    /// <summary>
    /// Companion that runs after PlayerEnterExit.Update to restore state.
    /// </summary>
    [DefaultExecutionOrder(32000)]
    internal class OutdoorSwimDriverAfter : MonoBehaviour
    {
        internal OutdoorSwimDriver owner;
		void Update()
		{
			owner?.PostPhaseRestore();
			DeepWaterPlayer.FlushStateChange();
		}
    }

    /// <summary>
    /// Swim extras layered on top of DFU's native swim movement. LevitateMotor
    /// owns the base movement (and the surface float/ascent cap that keeps the
    /// waterline stable); this controller only adds what the mod brings:
    ///  - the SwimSpeedMultiplier setting, applied as a walk-speed modifier so
    ///    DFU's own swim-speed math (and LevitateMotor) picks it up natively;
    ///  - the swim-stroke burst (Run key) with its fatigue cost;
    ///  - safety clamps so the collider gate can't let the player tunnel through
    ///    the seafloor or shore terrain that has no collider right now.
    /// </summary>
    internal class OutdoorSwimMovementController : MonoBehaviour
    {
        private const float MultiplierEpsilon = 0.001f;
        private const float StrokeDuration = 0.48f;
        private const float StrokeCooldownSeconds = 0.90f;
        private const float StrokeExtraSpeedMultiplier = 2.65f;
        private const float StrokeFatigueCostFraction = 0.025f;
        private const int StrokeMinimumFatigueCost = 24;
        private const float StrokeTempoScaleExponent = 0.35f;
        // How far above the ocean surface the camera may rise from a stroke
        // before its upward component is cut, mirroring LevitateMotor's native
        // ascent cap so a stroke can't launch the player out of the water.
        private const float SurfaceUpwardCameraClearance = 0.35f;
        // groundMotor.MoveWithMovingPlatform multiplies by Time.deltaTime, and the
        // catch-up frame after a map-pixel streaming stall has a huge deltaTime;
        // cap the stroke displacement to a normal frame's worth.
        private const float MaxSwimMoveDeltaSeconds = 0.1f;

        private PlayerSpeedChanger speedChanger;
        private PlayerGroundMotor groundMotor;
        private string walkSpeedModId;
        private float appliedMultiplier = 1f;
		private Vector3 strokeDirection;
		private float strokeTimeRemaining;
		private float currentStrokeDuration = StrokeDuration;
		private float nextStrokeTime;
		private bool wasStrokeButtonHeld;

		void OnDisable()
		{
			RemoveSpeedModifier();
			ResetStroke();
		}

		void Update()
		{
			// Stroke/dash + swim-speed apply to ANY swimming (outdoor forged OR
			// native dungeon water) — both drive the player through LevitateMotor,
			// so the extras layer on identically. The terrain collider is always
			// solid, so no manual anti-tunnel clamp is needed.
			if (!IsAnySwimming() || ProjectNWaterConfig.IsLoadGraceActive())
			{
				RemoveSpeedModifier();
				ResetStroke();
				return;
			}

			CachePlayerMotorParts();
			ApplySpeedMultiplier();
			HandleStrokeInput();
			ApplyStrokeMotion();
		}

        private void CachePlayerMotorParts()
        {
            GameObject player = GameManager.Instance != null ? GameManager.Instance.PlayerObject : null;
            if (player == null)
                return;

            PlayerSpeedChanger currentSpeedChanger = player.GetComponent<PlayerSpeedChanger>();
            if (currentSpeedChanger != speedChanger)
            {
                RemoveSpeedModifier();
                speedChanger = currentSpeedChanger;
            }

            groundMotor = player.GetComponent<PlayerGroundMotor>();
        }

        private void ApplySpeedMultiplier()
        {
            if (speedChanger == null)
                return;

            float multiplier = CurrentSwimSpeedMultiplier();
            if (Mathf.Abs(multiplier - 1f) <= MultiplierEpsilon)
            {
                RemoveSpeedModifier();
                return;
            }

            if (!string.IsNullOrEmpty(walkSpeedModId) &&
                Mathf.Abs(multiplier - appliedMultiplier) <= MultiplierEpsilon)
            {
                return;
            }

            RemoveSpeedModifier();
            if (speedChanger.AddWalkSpeedMod(out walkSpeedModId, multiplier, true))
                appliedMultiplier = multiplier;
        }

        private void RemoveSpeedModifier()
        {
            if (speedChanger != null && !string.IsNullOrEmpty(walkSpeedModId))
                speedChanger.RemoveSpeedMod(walkSpeedModId, false, true);

            walkSpeedModId = null;
            appliedMultiplier = 1f;
        }

        private void ResetStroke()
        {
            strokeTimeRemaining = 0f;
            currentStrokeDuration = StrokeDuration;
            wasStrokeButtonHeld = false;
        }

        private void HandleStrokeInput()
        {
            if (!ProjectNWaterConfig.EnableSwimStroke)
                return;

            if (!ConsumeStrokeInputEdge() || Time.time < nextStrokeTime)
                return;

            Vector3 direction;
            if (!TryResolveStrokeDirection(out direction))
                return;

            var playerEntity = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            if (playerEntity == null)
                return;

            int fatigueCost = Mathf.Max(
                StrokeMinimumFatigueCost,
                Mathf.CeilToInt(playerEntity.MaxFatigue * StrokeFatigueCostFraction));
            if (playerEntity.CurrentFatigue < fatigueCost)
                return;

            playerEntity.DecreaseFatigue(fatigueCost);
            strokeDirection = direction;
            float tempoScale = CurrentStrokeTempoScale();
            currentStrokeDuration = StrokeDuration / tempoScale;
            strokeTimeRemaining = currentStrokeDuration;
            nextStrokeTime = Time.time + StrokeCooldownSeconds / tempoScale;
        }

        private bool ConsumeStrokeInputEdge()
        {
            InputManager input = InputManager.Instance;
            if (input == null)
            {
                wasStrokeButtonHeld = false;
                return false;
            }

            bool held = input.HasAction(InputManager.Actions.Run);
            bool changed = held != wasStrokeButtonHeld;
            wasStrokeButtonHeld = held;
            return changed;
        }

        private void ApplyStrokeMotion()
        {
            if (strokeTimeRemaining <= 0f || groundMotor == null || speedChanger == null)
                return;

            float duration = Mathf.Max(0.01f, currentStrokeDuration);
            float normalizedTime = Mathf.Clamp01(strokeTimeRemaining / duration);
            float fade = Mathf.SmoothStep(0f, 1f, normalizedTime);
            // Base swim speed already includes the speed-multiplier walk mod via
            // GetBaseSpeed, so the multiplier must not be applied again here.
            float swimSpeed = speedChanger.GetSwimSpeed(speedChanger.GetBaseSpeed());
            groundMotor.MoveWithMovingPlatform(strokeDirection * swimSpeed * StrokeExtraSpeedMultiplier * CurrentStrokeTempoScale() * fade * SwimMoveDeltaScale());

            strokeTimeRemaining = Mathf.Max(0f, strokeTimeRemaining - Time.deltaTime);
        }

        private static float SwimMoveDeltaScale()
        {
            float dt = Time.deltaTime;
            if (dt <= MaxSwimMoveDeltaSeconds || dt <= 1e-5f)
                return 1f;

            return MaxSwimMoveDeltaSeconds / dt;
        }

        private static float CurrentSwimSpeedMultiplier()
        {
            return Mathf.Clamp(ProjectNWaterConfig.SwimSpeedMultiplier, 0.25f, 30f);
        }

        private static float CurrentStrokeTempoScale()
        {
            return Mathf.Max(0.5f, Mathf.Pow(CurrentSwimSpeedMultiplier(), StrokeTempoScaleExponent));
        }

        private static bool TryResolveStrokeDirection(out Vector3 direction)
        {
            direction = Vector3.zero;

            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.MainCamera == null)
                return false;

            InputManager input = InputManager.Instance;
            float inputX = input.Horizontal;
            float inputY = input.Vertical;
            bool hasMoveInput = Mathf.Abs(inputX) > 0.001f || Mathf.Abs(inputY) > 0.001f;

            Transform cameraTransform = gameManager.MainCamera.transform;
            if (hasMoveInput)
            {
                float inputModifyFactor = inputX != 0f && inputY != 0f && gameManager.PlayerMotor != null && gameManager.PlayerMotor.limitDiagonalSpeed
                    ? 0.7071f
                    : 1f;
                direction = cameraTransform.TransformDirection(new Vector3(inputX * inputModifyFactor, 0f, inputY * inputModifyFactor));
                direction.y = 0f;
            }
            else
            {
                direction = cameraTransform.forward;
            }

            if (input.HasAction(InputManager.Actions.Jump) || input.HasAction(InputManager.Actions.FloatUp))
                direction.y += 0.65f;
            else if (input.HasAction(InputManager.Actions.Crouch) || input.HasAction(InputManager.Actions.FloatDown))
                direction.y -= 0.65f;

            // Outdoor-only: don't let an upward stroke launch the player above the
            // ocean surface. There is no ocean surface in a dungeon, so the clamp
            // is skipped there (DFU's LevitateMotor owns the dungeon water ceiling).
            float oceanSurfaceY;
            if (direction.y > 0f &&
                gameManager.PlayerEnterExit != null && !gameManager.PlayerEnterExit.IsPlayerInside &&
				ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanSurfaceY) &&
                cameraTransform.position.y > oceanSurfaceY + SurfaceUpwardCameraClearance)
            {
                direction.y = 0f;
            }

            if (direction.sqrMagnitude < 0.001f)
                return false;

            direction.Normalize();
            return true;
        }

        private static bool IsOutdoorSwimming()
        {
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame())
                return false;

            if (gameManager.PlayerMotor == null ||
                gameManager.PlayerEnterExit == null ||
                gameManager.PlayerEntity == null ||
                gameManager.PlayerEntity.IsWaterWalking)
            {
                return false;
            }

            if (gameManager.PlayerEnterExit.IsPlayerInside)
                return false;

            float oceanSurfaceY;
			if (!ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanSurfaceY))
                return false;

            if (gameManager.PlayerMotor.OnExteriorWater == PlayerMotor.OnExteriorWaterMethod.Swimming)
                return true;

            if (gameManager.PlayerEnterExit.IsPlayerSwimming)
                return true;

            return OutdoorSwimDriver.IsPresentationUnderwater(oceanSurfaceY);
        }

        // Outdoor forged water OR native dungeon water. LevitateMotor.IsSwimming
        // is DFU's single swim-movement signal for both, so it drives the
        // stroke/speed extras uniformly; the outdoor path keeps its richer test
        // (presentation-underwater etc.) for the surface-swim case.
        private static bool IsAnySwimming()
        {
            if (IsOutdoorSwimming())
                return true;

            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || !gameManager.IsPlayingGame() ||
                gameManager.PlayerEntity == null || gameManager.PlayerEntity.IsWaterWalking)
            {
                return false;
            }

            GameObject player = gameManager.PlayerObject;
            LevitateMotor levitateMotor = player != null ? player.GetComponent<LevitateMotor>() : null;
            return levitateMotor != null && levitateMotor.IsSwimming;
        }
    }

	internal sealed class DeepWaterSwimWorldTracker : MonoBehaviour
	{
		private const float SurfaceActivationMargin = 2f;
		private const float RecenterJumpThreshold = 300f;
		private const float RecenterJumpThresholdSq = RecenterJumpThreshold * RecenterJumpThreshold;

		private Vector3 lastTrackPos;
		private int lastWorldX;
		private int lastWorldZ;
		private double pendingWorldX;
		private double pendingWorldZ;
		private bool tracking;

		private void OnEnable()
		{
			SaveLoadManager.OnStartLoad += OnStartLoad;
			StreamingWorld.OnTeleportToCoordinates += OnTeleportToCoordinates;
		}

		private void OnDisable()
		{
			SaveLoadManager.OnStartLoad -= OnStartLoad;
			StreamingWorld.OnTeleportToCoordinates -= OnTeleportToCoordinates;
			ResetTracking();
		}

		private void LateUpdate()
		{
			GameManager gameManager = GameManager.Instance;
			if (gameManager == null || !gameManager.IsPlayingGame() ||
				gameManager.PlayerGPS == null || gameManager.PlayerObject == null)
			{
				ResetTracking();
				return;
			}

			if (!ShouldTrack(gameManager))
			{
				ResetTracking();
				return;
			}

			Vector3 position = gameManager.PlayerGPS.transform.position;
			if (!tracking)
			{
				BeginTracking(gameManager, position);
				return;
			}

			Vector3 delta = position - lastTrackPos;
			if (delta.sqrMagnitude > RecenterJumpThresholdSq)
			{
				BeginTracking(gameManager, position);
				return;
			}

			float ratio = StreamingWorld.SceneMapRatio;
			pendingWorldX += delta.x * ratio - (gameManager.PlayerGPS.WorldX - lastWorldX);
			pendingWorldZ += delta.z * ratio - (gameManager.PlayerGPS.WorldZ - lastWorldZ);

			int nudgeX = (int)pendingWorldX;
			int nudgeZ = (int)pendingWorldZ;
			if (nudgeX != 0)
			{
				gameManager.PlayerGPS.WorldX += nudgeX;
				pendingWorldX -= nudgeX;
			}

			if (nudgeZ != 0)
			{
				gameManager.PlayerGPS.WorldZ += nudgeZ;
				pendingWorldZ -= nudgeZ;
			}

			lastTrackPos = position;
			lastWorldX = gameManager.PlayerGPS.WorldX;
			lastWorldZ = gameManager.PlayerGPS.WorldZ;
		}

		private static bool ShouldTrack(GameManager gameManager)
		{
			if (gameManager.PlayerEnterExit != null && gameManager.PlayerEnterExit.IsPlayerInside)
				return false;

			if (!IsExteriorWaterContext(gameManager))
				return false;

			float oceanSurfaceY;
			if (!ProjectNWaterWorld.TryGetCachedOceanSurfaceWorldY(out oceanSurfaceY))
				return false;

			return gameManager.PlayerObject.transform.position.y <= oceanSurfaceY + SurfaceActivationMargin;
		}

		private static bool IsExteriorWaterContext(GameManager gameManager)
		{
			if (gameManager == null || !gameManager.IsPlayingGame() || gameManager.PlayerObject == null)
				return false;

			if (gameManager.PlayerEnterExit != null && !gameManager.PlayerEnterExit.IsPlayerInside)
				return true;

			return gameManager.PlayerMotor != null &&
				   gameManager.PlayerMotor.OnExteriorWater != PlayerMotor.OnExteriorWaterMethod.None;
		}

		private void BeginTracking(GameManager gameManager, Vector3 position)
		{
			lastTrackPos = position;
			lastWorldX = gameManager.PlayerGPS.WorldX;
			lastWorldZ = gameManager.PlayerGPS.WorldZ;
			pendingWorldX = 0d;
			pendingWorldZ = 0d;
			tracking = true;
		}

		private void ResetTracking()
		{
			tracking = false;
			pendingWorldX = 0d;
			pendingWorldZ = 0d;
		}

		private void OnStartLoad(SaveData_v1 saveData)
		{
			ResetTracking();
		}

		private void OnTeleportToCoordinates(DFPosition worldPos)
		{
			ResetTracking();
		}
	}

	internal sealed class OutdoorSwimDfuBridge
	{
		private FieldInfo isPlayerInsideDungeonField;
		private FieldInfo isPlayerSubmergedField;
		private FieldInfo onExteriorWaterMethodField;
		private FieldInfo dungeonField;
		private FieldInfo lastPlayerDungeonBlockIndexField;

		private bool outdoorDungeonParentAssigned;
		private DaggerfallDungeon outdoorDungeonParent;

		internal bool Initialize()
		{
			const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
			isPlayerInsideDungeonField = typeof(PlayerEnterExit).GetField("isPlayerInsideDungeon", flags);
			isPlayerSubmergedField = typeof(PlayerEnterExit).GetField("isPlayerSubmerged", flags);
			onExteriorWaterMethodField = typeof(PlayerMotor).GetField("onExteriorWaterMethod", flags);
			dungeonField = typeof(PlayerEnterExit).GetField("dungeon", flags);
			lastPlayerDungeonBlockIndexField = typeof(PlayerEnterExit).GetField("lastPlayerDungeonBlockIndex", flags);

			return isPlayerInsideDungeonField != null &&
				   isPlayerSubmergedField != null &&
				   onExteriorWaterMethodField != null &&
				   dungeonField != null &&
				   lastPlayerDungeonBlockIndexField != null;
		}

		internal void ForgeDungeonState(PlayerEnterExit pex)
		{
			AssignOutdoorDungeonParent(pex);
			isPlayerInsideDungeonField.SetValue(pex, true);
		}

		internal void RestoreDungeonState(PlayerEnterExit pex)
		{
			isPlayerInsideDungeonField.SetValue(pex, false);
			ClearOutdoorDungeonParent(pex);
		}

		// Forget our forge WITHOUT writing any PlayerEnterExit/PlayerMotor
		// field. On a save load DFU has already set the newly-loaded scene's
		// dungeon + water state; RestoreDungeonState would force
		// isPlayerInsideDungeon=false, which — when a dungeon save is loaded
		// while still forged from outdoor water — permanently disables DFU's
		// dungeon-water swimming (that flag is set only on dungeon ENTER, never
		// per-frame, so it never self-corrects).
		internal void DropForgeTracking()
		{
			outdoorDungeonParentAssigned = false;
			outdoorDungeonParent = null;
		}

		internal void ApplyWaterAudioState(
			PlayerEnterExit pex,
			short blockWaterLevel,
			PlayerMotor.OnExteriorWaterMethod exteriorWaterMethod,
			bool playerSubmerged)
		{
			pex.blockWaterLevel = blockWaterLevel;

			GameManager gameManager = GameManager.Instance;
			if (gameManager != null && gameManager.PlayerMotor != null)
				onExteriorWaterMethodField.SetValue(gameManager.PlayerMotor, exteriorWaterMethod);

			isPlayerSubmergedField.SetValue(pex, playerSubmerged);
		}

		private void AssignOutdoorDungeonParent(PlayerEnterExit pex)
		{
			DaggerfallDungeon currentDungeon = dungeonField.GetValue(pex) as DaggerfallDungeon;
			if (currentDungeon != null && currentDungeon != outdoorDungeonParent)
				return;

			DaggerfallDungeon parent = GetOutdoorDungeonParent();
			if (parent == null)
				return;

			dungeonField.SetValue(pex, parent);
			lastPlayerDungeonBlockIndexField.SetValue(pex, -1);
			outdoorDungeonParentAssigned = true;
		}

		private void ClearOutdoorDungeonParent(PlayerEnterExit pex)
		{
			if (!outdoorDungeonParentAssigned)
				return;

			DaggerfallDungeon currentDungeon = dungeonField.GetValue(pex) as DaggerfallDungeon;
			if (currentDungeon == outdoorDungeonParent)
				dungeonField.SetValue(pex, null);

			lastPlayerDungeonBlockIndexField.SetValue(pex, -1);
			outdoorDungeonParentAssigned = false;
		}

		private DaggerfallDungeon GetOutdoorDungeonParent()
		{
			Transform exteriorParent = GetExteriorParent();
			if (outdoorDungeonParent != null)
			{
				if (exteriorParent != null && outdoorDungeonParent.transform.parent != exteriorParent)
					outdoorDungeonParent.transform.SetParent(exteriorParent, false);

				return outdoorDungeonParent;
			}

			GameObject go = new GameObject("DeepWaters Outdoor Spell Parent");
			if (exteriorParent != null)
				go.transform.SetParent(exteriorParent, false);

			outdoorDungeonParent = go.AddComponent<DaggerfallDungeon>();
			return outdoorDungeonParent;
		}

		private static Transform GetExteriorParent()
		{
			GameManager gameManager = GameManager.Instance;
			if (gameManager == null)
				return null;

			if (gameManager.PlayerGPS != null &&
				gameManager.PlayerGPS.IsPlayerInLocationRect &&
				gameManager.StreamingWorld != null &&
				gameManager.StreamingWorld.CurrentPlayerLocationObject != null)
			{
				return gameManager.StreamingWorld.CurrentPlayerLocationObject.transform;
			}

			return gameManager.StreamingTarget != null ? gameManager.StreamingTarget.transform : null;
		}
	}

	internal static class OutdoorShoreExitAssist
	{
		private const float ProbeHeightAboveOcean = 13f;
		private const float ProbeDistance = 18f;
		private const float MinimumForwardInput = 0.02f;
		private const float MinimumLandingNormalY = 0.45f;
		private const float ShoreLandingWaterMargin = 0.25f;
		private const float MaximumLandingAboveOcean = 8f;
		private const float MinimumOpenWaterColumnDepth = 2f;

		internal static bool TryMoveToShore(
			PlayerEnterExit pex,
			float oceanY,
			bool requireSwimming = true,
			bool requireForwardInput = true)
		{
			if (pex == null)
				return false;

			if (requireSwimming && !pex.IsPlayerSwimming)
				return false;

			if (requireForwardInput && InputManager.Instance.Vertical <= MinimumForwardInput)
				return false;

			var controller = GameManager.Instance.PlayerController;
			var camera = GameManager.Instance.MainCamera;
			if (controller == null || camera == null)
				return false;

			Vector3 forward = camera.transform.forward;
			forward.y = 0f;
			if (forward.sqrMagnitude < 0.01f)
				return false;

			forward.Normalize();

			if (TryMoveToLanding(controller, forward, forward * 0.5f, oceanY))
				return true;

			return TryMoveToLanding(controller, Vector3.zero, Vector3.zero, oceanY);
		}

		private static readonly RaycastHit[] landingProbeHits = new RaycastHit[16];

		private static bool TryMoveToLanding(
			CharacterController controller,
			Vector3 probeOffset,
			Vector3 landingOffset,
			float oceanY)
		{
			Vector3 probe = controller.transform.position + probeOffset;
			probe.y = oceanY + ProbeHeightAboveOcean;

			int hitCount = Physics.RaycastNonAlloc(
				probe,
				Vector3.down,
				landingProbeHits,
				ProbeDistance,
				Physics.DefaultRaycastLayers,
				QueryTriggerInteraction.Ignore);

			int nearest = -1;
			for (int i = 0; i < hitCount; i++)
			{
				RaycastHit candidate = landingProbeHits[i];
				if (!IsValidLandingHit(candidate, oceanY))
					continue;

				if (nearest < 0 || candidate.distance < landingProbeHits[nearest].distance)
					nearest = i;
			}

			if (nearest < 0)
				return false;

			RaycastHit hit = landingProbeHits[nearest];
			float landingY = hit.point.y;
			if (landingY >= oceanY - 1f &&
				landingY <= oceanY + MaximumLandingAboveOcean &&
				landingY > controller.transform.position.y - 0.1f)
			{
				controller.Move(hit.point + Vector3.up * 1.5f + landingOffset - controller.transform.position);
				return true;
			}

			return false;
		}

		internal static bool IsValidShoreStandingHit(RaycastHit hit, float oceanY)
		{
			return IsValidLandingHit(hit, oceanY);
		}

		private static bool IsValidLandingHit(RaycastHit hit, float oceanY)
		{
			if (!IsShoreGround(hit.collider))
				return false;

			if (hit.normal.y < MinimumLandingNormalY)
				return false;

			// Terrain owns the seabed now: a downward probe over water can hit the
			// submerged terrain surface. Never accept that as a shore landing.
			ProjectNWaterColumn column;
			if (ProjectNWaterWorld.TryGetColumn(hit.point.x, hit.point.z, out column))
			{
				if (column.Depth >= MinimumOpenWaterColumnDepth)
					return false;

				if (hit.point.y <= column.SurfaceWorldY + ShoreLandingWaterMargin)
					return false;
			}

			if (hit.point.y <= oceanY + ShoreLandingWaterMargin)
				return false;

			return hit.point.y >= oceanY - 1f;
		}

		internal static bool IsShoreGround(Collider collider)
		{
			if (collider == null)
				return false;

			if (collider.isTrigger)
				return false;

			var player = GameManager.Instance != null ? GameManager.Instance.PlayerObject : null;
			if (player != null && collider.transform.IsChildOf(player.transform))
				return false;

			if (collider.GetComponentInParent<DaggerfallEnemy>() != null)
				return false;

			if (collider.GetComponentInParent<DaggerfallLoot>() != null ||
				collider.GetComponentInParent<DaggerfallBillboard>() != null)
			{
				return false;
			}

			// DFU shoreline/location colliders are not consistently tagged.
			// After excluding water, actors, loot, and billboards, an upward
			// solid hit above the waterline is shore enough for this handoff.
			return true;
		}
	}
}
