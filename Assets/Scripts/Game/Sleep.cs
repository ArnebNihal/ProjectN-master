// Project:         Climates & Calories mod for Daggerfall Unity (http://www.dfworkshop.net)
// Copyright:       Copyright (C) 2020 Ralzar
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Author:          Ralzar

using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop;
using UnityEngine;
using DaggerfallWorkshop.Game.Utility.ModSupport;
using DaggerfallWorkshop.Game.Banking;

namespace DaggerfallWorkshop.Game
{
    public class Sleep
    {
        DaggerfallUnity dfUnity;

        static PlayerEntity playerEntity = GameManager.Instance.PlayerEntity;
        static PlayerEnterExit playerEnterExit = GameManager.Instance.PlayerEnterExit;
        static private bool sleepy = false;
        static private bool exhausted = false;
        static public int sleepyCounter = 0;
        static private uint gameMinutes = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.ToClassicDaggerfallTime();
        static public uint wakeOrSleepTime = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.ToClassicDaggerfallTime();
        static public uint awakeOrAsleepHours = 0;
        static private bool awake = true;
        static private uint currentTime = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.ToClassicDaggerfallTime();
        static private bool campSleep = false;

        const int MaxSleepyCounter = 1000;
        static private bool wasEnabled = true;
        static private bool hasProcessedAwakeMinute = false;
        static private uint lastProcessedAwakeMinute = 0;
        static private bool hasLastFatigueDrain = false;
        static private uint lastFatigueDrainMinute = 0;
        static private int lastFatigueDrainAmount = 0;
        static private int lastFatigueDrainBefore = 0;
        static private int lastFatigueDrainCounter = 0;
        static private uint lastFatigueDrainAwakeHours = 0;

        static public bool Enabled
        {
            get { return DaggerfallUnity.Settings.EnableSleepiness; }
        }

        static private void ClampSleepyCounter()
        {
            if (sleepyCounter < 0)
                sleepyCounter = 0;
            else if (sleepyCounter > MaxSleepyCounter)
                sleepyCounter = MaxSleepyCounter;
        }

        static private void ResetState()
        {
            sleepy = false;
            exhausted = false;
            sleepyCounter = 0;
            awake = true;
            campSleep = false;
            gameMinutes = currentTime;
            wakeOrSleepTime = currentTime;
            awakeOrAsleepHours = 0;
            hasProcessedAwakeMinute = false;
            hasLastFatigueDrain = false;
        }

        static public void ResetSleepiness()
        {
            currentTime = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.ToClassicDaggerfallTime();
            ResetState();
            wasEnabled = Enabled;
        }

        static public void ResetTransientAfterLoad()
        {
            currentTime = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.ToClassicDaggerfallTime();
            awake = true;
            campSleep = false;
            gameMinutes = currentTime;
            awakeOrAsleepHours = currentTime > wakeOrSleepTime ? (currentTime - wakeOrSleepTime) / 60 : 0;
            sleepy = sleepyCounter > 0;
            exhausted = sleepyCounter > 200;
            hasProcessedAwakeMinute = false;
            hasLastFatigueDrain = false;
            wasEnabled = Enabled;
        }

        static public void SleepCheck(int sleepTemp = 0)
        {
            currentTime = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.ToClassicDaggerfallTime();
            if (!Enabled)
            {
                ResetState();
                wasEnabled = false;
                return;
            }

            if (!wasEnabled)
            {
                ResetState();
                wasEnabled = true;
            }

            if (currentTime < wakeOrSleepTime)
            {
                Debug.LogWarningFormat("[Sleep] Game time moved backwards from {0} to {1}; resetting sleep wake time.", wakeOrSleepTime, currentTime);
                wakeOrSleepTime = currentTime;
                gameMinutes = currentTime;
                awakeOrAsleepHours = 0;
            }

            ClampSleepyCounter();
            //Debug.Log("[Climates & Calories] sleepyCounter = " + sleepyCounter.ToString());
            if (ClimateCalories.isVampire)
            {
                sleepyCounter = 0;
                return;
            }
            if (playerEntity.IsResting && !playerEntity.IsLoitering && (playerEnterExit.IsPlayerInsideBuilding || campSleep))
            {
                campSleep = ClimateCalories.camping;
                Sleeping(sleepTemp);
            }
            else if (playerEntity.IsResting && !playerEntity.IsLoitering)
            {
                campSleep = ClimateCalories.camping;
                Sleeping(sleepTemp+20);
            }
            else
                NotResting();
        }

        static private void NotResting()
        {
            if (!awake)
            {
                awake = true;
                wakeOrSleepTime = currentTime;
                if (sleepyCounter > 0)
                    DaggerfallUI.AddHUDText("You need more rest...");
                int qualityPenalty = 10;
                if (playerEnterExit.IsPlayerInsideBuilding)
                {
                    int quality = (int)playerEnterExit.Interior.BuildingData.Quality;
                    qualityPenalty -= quality;
                    if (quality < 6)
                        DaggerfallUI.AddHUDText("You slept poorly.");
                    if (quality > 14)
                        DaggerfallUI.AddHUDText("Your rest was excellent.");
                }
                else if (!campSleep)
                {
                    qualityPenalty = 20;
                    DaggerfallUI.AddHUDText("You slept very poorly.");
                }
                campSleep = false;    
                sleepyCounter += qualityPenalty;
                ClampSleepyCounter();
            }

            // Time skips run catch-up magic rounds at the same game minute. Process awake debt and drain once
            // per minute so they are not multiplied by the catch-up loop. Rest ticks intentionally stay per-call.
            if (hasProcessedAwakeMinute && currentTime == lastProcessedAwakeMinute)
                return;
            hasProcessedAwakeMinute = true;
            lastProcessedAwakeMinute = currentTime;

           // Debug.Log("[Climates & Calories] NotResting()");
            gameMinutes = currentTime;
            long elapsedMinutes = (long)gameMinutes - (long)wakeOrSleepTime;
            if (elapsedMinutes < 0)
                elapsedMinutes = 0;
            awakeOrAsleepHours = (uint)(elapsedMinutes / 60);
            sleepyCounter += Mathf.Max((int)awakeOrAsleepHours - 6, 0) / 6;
            ClampSleepyCounter();
            //Debug.Log("[Climates & Calories] awakeOrAsleepHours = " + awakeOrAsleepHours.ToString());
            if (sleepyCounter > 0 && !sleepy)
            {
                sleepy = true;
                DaggerfallUI.AddHUDText("You stiffle a yawn...");
                sleepyCounter++;
                ClampSleepyCounter();
            }

            if (sleepyCounter > 200 && !exhausted)
            {
                ModManager.Instance.SendModMessage("TravelOptions", "pauseTravel");
                DaggerfallUI.AddHUDText("You really need some sleep...");
                sleepyCounter++;
                ClampSleepyCounter();
                exhausted = true;
            }

            if (sleepyCounter > 0)
            {
                int fatigueDmg = sleepyCounter / 20;
                if (fatigueDmg > 0)
                {
                    hasLastFatigueDrain = true;
                    lastFatigueDrainMinute = currentTime;
                    lastFatigueDrainAmount = fatigueDmg;
                    lastFatigueDrainBefore = playerEntity.CurrentFatigue;
                    lastFatigueDrainCounter = sleepyCounter;
                    lastFatigueDrainAwakeHours = awakeOrAsleepHours;
                    playerEntity.DecreaseFatigue(fatigueDmg);
                }
                //Debug.Log("[Climates & Calories] fatigueDmg = " + fatigueDmg.ToString());
            }
            else
            {
                sleepy = false;
                exhausted = false;
            }
        }

        static private void Sleeping(int sleepTemp = 0)
        {
            if (awake)
            {
                awake = false;
                wakeOrSleepTime = currentTime;
                sleepyCounter -= 5;
            }
            //Debug.Log("[Climates & Calories] Sleeping()");
            gameMinutes = currentTime;
            if (gameMinutes < wakeOrSleepTime)
                wakeOrSleepTime = currentTime;
            awakeOrAsleepHours = (gameMinutes - wakeOrSleepTime) / 60;
            //Debug.Log("[Climates & Calories] awakeOrAsleepHours = " + awakeOrAsleepHours.ToString());
            if (sleepyCounter > 200)
                sleepyCounter -= 100;
            else if (sleepyCounter > 50)
                sleepyCounter -= 10;

            if (awakeOrAsleepHours >= 1)
            {
                uint sleepOffset = (uint)Mathf.Max(sleepTemp, 0);
                wakeOrSleepTime = currentTime > sleepOffset ? currentTime - sleepOffset : 0;
                sleepyCounter -= 5;
                if (playerEnterExit.IsPlayerInsideBuilding || ClimateCalories.camping)
                    sleepyCounter--;
            }
            ClampSleepyCounter();
        }

        static public void OnPlayerExhausted()
        {
            if (!Enabled)
                return;

            uint now = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.ToClassicDaggerfallTime();
            if (hasLastFatigueDrain && lastFatigueDrainMinute == now)
            {
                int afterSleepDrain = Mathf.Max(lastFatigueDrainBefore - lastFatigueDrainAmount, 0);
                string source = afterSleepDrain <= 0
                    ? "sleepiness fatigue drain alone reached zero"
                    : "sleepiness fatigue drain left fatigue above zero, then another fatigue source finished it";
                Debug.LogFormat("[Sleep] Exhaustion diagnosis: {0}. Source=Sleep.NotResting, drainedRaw={1}, drainedDisplayed={2:0.##}, fatigueBeforeRaw={3}, fatigueAfterSleepDrainRaw={4}, sleepyCounter={5}, awakeHours={6}, gameMinute={7}.",
                    source, lastFatigueDrainAmount, lastFatigueDrainAmount / (float)DaggerfallEntity.FatigueMultiplier,
                    lastFatigueDrainBefore, afterSleepDrain, lastFatigueDrainCounter, lastFatigueDrainAwakeHours, now);
            }
            else
            {
                string lastDrain = hasLastFatigueDrain
                    ? string.Format("last sleepiness drain was gameMinute {0} (beforeRaw={1}, drainedRaw={2})", lastFatigueDrainMinute, lastFatigueDrainBefore, lastFatigueDrainAmount)
                    : "no sleepiness drain recorded";
                Debug.LogFormat("[Sleep] Exhaustion diagnosis: sleepiness did not drain fatigue this game minute, so another fatigue system caused it. sleepyCounter={0}, awakeHours={1}, gameMinute={2}, {3}.",
                    sleepyCounter, awakeOrAsleepHours, now, lastDrain);
            }

            ClampSleepyCounter();
            sleepyCounter = Mathf.Clamp(sleepyCounter - 50, 0, MaxSleepyCounter);
        }
    }
}