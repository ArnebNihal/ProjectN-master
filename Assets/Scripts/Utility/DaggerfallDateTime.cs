// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity
// Original Author: Gavin Clayton (interkarma@dfworkshop.net)
// Contributors:    InconsolableCellist (inconsolablecellist@dfworkshop.net)
// 
// Notes:
//

using UnityEngine;
using System;
using System.Collections;
using System.Collections.Generic;
using DaggerfallWorkshop.Game;
using DaggerfallConnect.Utility;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Game.Questing;
using System.Linq;

namespace DaggerfallWorkshop.Utility
{
    /// <summary>
    /// Time and date implementation for Daggerfall's specific calendar system.
    /// Daggerfall has fixed 30-day months. See below link for more information.
    /// http://www.uesp.net/wiki/Lore:Calendar#Daggerfall_Calendar
    /// </summary>
    [Serializable]
    public class DaggerfallDateTime
    {
        #region Fields

        // Converts from this calendar's year-405 epoch to the classic Daggerfall epoch.
        // Derived so classicGameStartTime decodes to 13:30 4th Morning Star 3E405.
        const ulong classicEpochInSeconds = 12742617600;
        static uint classicGameStartTime = 523530;               // Game start time in minutes from classic epoch
        // Epoch offset for Year 405. This is intentionally kept at the historical
        // value so existing save timestamps stay compatible; it is not the true
        // day count from year zero.
        const ulong daysSinceYear0 = 147844;

        // Time multipliers
        public const int SecondsPerMinute = 60;
        public const int MinutesPerHour = 60;
        public const int MinutesPerDay = 1440;
        public const int HoursPerDay = 24;
        public const int DaysPerWeek = 7;
        public const int DaysPerMonthLong = 31;
        public const int DaysPerMonthMid = 30;
        public const int DaysPerMonthShort = 28;
        public const int DaysPerMonthLeap = 29;
        public const int MonthsPerYear = 12;
        // public const int DaysPerYear = DaysPerMonth * MonthsPerYear;
        public const int SecondsPerHour = SecondsPerMinute * MinutesPerHour;
        public const int SecondsPerDay = SecondsPerHour * HoursPerDay;
        public const int SecondsPerWeek = SecondsPerDay * DaysPerWeek;
        // public const int SecondsPerMonth = SecondsPerDay * DaysPerMonth;
        // public const int SecondsPerYear = SecondsPerMonth * MonthsPerYear;

        // Time common events take place
        public const int BaseDawnHour = 6;
        public const int BaseDuskHour = 18;
        // public const int LightsOffHour = 8;
        // public const int LightsOnHour = 17;
        public const int MiddayHour = 12;
        public const int MidnightHour = 0;
        public const int MidMorningHour = 10;
        public const int MidAfternoonHour = 15;

        // Season starting date in day of year
        public const int SpringStart = 80;
        public const int SummerStart = 172;
        public const int FallStart = 266;
        public const int WinterStart = 356;

        // Latitude values of significant lines
        public const int ArcticCircle = 550;
        public const int UpperTropic = 3450;
        public const int LowerTropic = 6150;
        public const int Equator = 4800; // Moved from 4700 to 4800
        public const int MiddleTemperate = 2000;

        // Latitude constants above were calibrated for the original 6144-pixel-high world.
        // Convert current map Y coordinates into that reference scale so seasons and daylight
        // stay geographically consistent when the world map dimensions change.
        const float ReferenceWorldHeight = 6144f;

        // Time values by unit for easy use
        public int Year = 405;
        public int Month = 0;
        public int Day = 0; // Day of the month
        public int Hour = 0;
        public int Minute = 0;
        public float Second = 0;

        #endregion

        #region Properties

        /// <summary>
        /// Gets current day as string.
        /// </summary>
        public string DayName
        {
            get { return GetDayName(); }
        }

        // <summary>
        // Gets length of current month
        // </summary>
        public int CurrentMonthLength
        {
            get { return GetCurrentMonthLength(); }
        }

        // <summary>
        // Gets length of current month (in seconds)
        // </summary>
        public int CurrentMonthLengthInSeconds
        {
            get { return CurrentMonthLength * SecondsPerDay; }
        }

        // <summary>
        // Gets length of current year
        // </summary>
        public int CurrentYearLength
        {
            get { return CheckIfLeapYear(Year) ? 366 : 365; }
        }

        // <summary>
        // Gets length of current year (in seconds)
        // </summary>
        public int CurrentYearLengthInSeconds
        {
            get { return CurrentYearLength * SecondsPerDay; }
        }

        // <summary>
        // Gets number of days from year zero to current day
        // </summary>
        public ulong DaysSinceYearZero
        {
            get { return CalculateDaysSinceYearZero(); }
        }

        /// <summary>
        /// Gets DawnHour (in minutes) based on equinox/solstice and latitude.
        /// </summary>
        public int DawnHour
        {
            get { return GetDawnHour(); }
        }

        /// <summary>
        /// Gets DuskHour (in minutes) based on equinox/solstice and latitude.
        /// </summary>
        public int DuskHour
        {
            get { return GetDuskHour(); }
        }

        /// <summary>
        /// Gets ActivityStart (in minutes) based on DawnHour, Season and stuff.
        /// </summary>
        public int ActivityStart
        {
            get { return GetActivityStart(); }
        }

        /// <summary>
        /// Gets ActivityEnd (in minutes) based on DuskHour, Season and stuff.
        /// </summary>
        public int ActivityEnd
        {
            get { return GetActivityEnd(); }
        }

        /// <summary>
        /// Gets LightsOffHour based on DawnHour.
        /// </summary>
        public int LightsOffHour
        {
            get { return GetLightsOffHour(); }
        }

        /// <summary>
        /// Gets LightsOnHour based on DuskHour.
        /// </summary>
        public int LightsOnHour
        {
            get { return GetLightsOnHour(); }
        }

        /// <summary>
        /// Gets current day enum value.
        /// </summary>
        public Days DayValue
        {
            get { return (Days)Day; }
        }

        /// <summary>
        /// Gets current month as string.
        /// </summary>
        public string MonthName
        {
            get { return GetMonthName(); }
        }

        /// <summary>
        /// Gets current month enum value.
        /// </summary>
        public Months MonthValue
        {
            get { return (Months)Month; }
        }

        /// <summary>
        /// Gets birth sign name for current month.
        /// </summary>
        public string BirthSignName
        {
            get { return GetBirthSignName(); }
        }

        /// <summary>
        /// Gets current birth sign enum value.
        /// </summary>
        public BirthSigns BirthSignValue
        {
            get { return (BirthSigns)Month; }
        }

        /// <summary>
        /// Gets current season as string.
        /// </summary>
        public string SeasonName
        {
            get { return GetSeasonName(); }
        }

        /// <summary>
        /// Gets current season enum value.
        /// </summary>
        public Seasons SeasonValue
        {
            get { return GetSeasonValue(); }
        }

        /// <summary>
        /// Gets season enum value based on latitude and altitude, and differentiate between early, full and late season.
        /// </summary>
        public Seasons ActualSeasonValue
        {
            get { return GetSeasonValue(true); }
        }

        /// <summary>
        /// Gets season enum value based on latitude and altitude.
        /// </summary>
        public Seasons GenericSeasonValue
        {
            get { return ((Seasons)((int)GetSeasonValue(true) / 100 * 100 + 1)); }
        }

        /// <summary>
        /// Gets the actual season for a specific map pixel, using that pixel's latitude and altitude.
        /// </summary>
        public Seasons GetSeasonForMapPixel(int mapPixelX, int mapPixelY, bool modifiedSeason = true)
        {
            return GetSeasonValueForMapPixel(mapPixelX, mapPixelY, modifiedSeason);
        }

        /// <summary>
        /// Gets the generic season (Spring/Summer/Fall/Winter) for a specific map pixel.
        /// </summary>
        public Seasons GetGenericSeasonForMapPixel(int mapPixelX, int mapPixelY)
        {
            return (Seasons)((int)GetSeasonForMapPixel(mapPixelX, mapPixelY, true) / 100 * 100 + 1);
        }

        /// <summary>
        /// Gets the seasonal texture set for a specific map pixel.
        /// Spring and Fall currently use Summer texture sets until dedicated variants exist.
        /// </summary>
        public ClimateSeason GetClimateSeasonForMapPixel(int mapPixelX, int mapPixelY)
        {
            return GetGenericSeasonForMapPixel(mapPixelX, mapPixelY) == Seasons.Winter
                ? ClimateSeason.Winter
                : ClimateSeason.Summer;
        }

        /// <summary>
        /// Gets current lunar phase for Massar.
        /// Uses same logic as Enhanced Sky mod so phases should be in sync.
        /// </summary>
        public LunarPhases MassarLunarPhase
        {
            get { return GetLunarPhase(true); }
        }

        /// <summary>
        /// Gets current lunar phase for Secunda.
        /// Uses same logic as Enhanced Sky mod so phases should be in sync.
        /// </summary>
        public LunarPhases SecundaLunarPhase
        {
            get { return GetLunarPhase(false); }
        }

        /// <summary>
        /// True from slightly before dusk until slightly after dawn.
        /// Daggerfall NPCs never sleep.
        /// </summary>
        public bool IsCityLightsOn
        {
            get { return (MinuteOfDay >= LightsOnHour || MinuteOfDay < LightsOffHour) ? true : false; }
        }

        /// <summary>
        /// True from slightly before dusk and slightly after dusk, then slightly before dawn until slightly after dawn.
        /// Daggerfall NPCs now sleep.
        /// </summary>
        public bool IsBuildingLightsOn
        {
            get { return (MinuteOfDay >= ActivityStart - 30 && MinuteOfDay < LightsOffHour) || 
                         (MinuteOfDay >= LightsOnHour && MinuteOfDay < ActivityEnd + 30); }
        }

        /// <summary>
        /// True during the day.
        /// </summary>
        public bool IsDay
        {
            get { return (MinuteOfDay >= DawnHour && MinuteOfDay < DuskHour) ? true : false; }
        }

        /// <summary>
        /// True when full night has fallen.
        /// </summary>
        public bool IsNight
        {
            get { return (MinuteOfDay < DawnHour || MinuteOfDay >= DuskHour) ? true : false; }
        }

        /// <summary>
        /// True when activity in the settlement is ongoing.
        /// </summary>
        public bool SettlementIsActive
        {
            get { return (MinuteOfDay >= ActivityStart && MinuteOfDay < ActivityEnd) ? true : false; }
        }

        /// <summary>
        /// Gets minute of day 0-1439
        /// </summary>
        public int MinuteOfDay
        {
            get { return GetMinuteOfDay(); }
        }

        /// <summary>
        /// Gets day of month 1-28/29/30/31
        /// </summary>
        public int DayOfMonth
        {
            get { return GetDayOfMonth(); }
        }

        /// <summary>
        /// Gets day of month with suffix (ex: 1st, 2nd, ... 30th)
        /// </summary>
        public string DayOfMonthWithSuffix
        {
            get { return DayOfMonth.ToString() + GetSuffix(Day + 1); }
        }

        /// <summary>
        /// Gets day of year 1-365/366.
        /// </summary>
        public int DayOfYear
        {
            get { return GetDayOfYear(); }
        }

        /// <summary>
        /// Gets month of year 1-12.
        /// </summary>
        public int MonthOfYear
        {
            get { return GetMonthOfYear(); }
        }

        public bool IsLeapYear
        {
            get { return CheckIfLeapYear(Year); }
        }

        public int ActualSpringStart
        {
            get { return ModifySeasonStartForLeapYear(Seasons.Spring); }
        }

        public int ActualSummerStart
        {
            get { return ModifySeasonStartForLeapYear(Seasons.Summer); }
        }

        public int ActualFallStart
        {
            get { return ModifySeasonStartForLeapYear(Seasons.Fall); }
        }

        public int ActualWinterStart
        {
            get { return ModifySeasonStartForLeapYear(Seasons.Winter); }
        }

        #endregion

        #region Enums

        /// <summary>
        /// Days of week.
        /// </summary>
        public enum Days
        {
            Morndas,
            Tirdas,
            Middas,
            Turdas,
            Fredas,
            Loredas,
            Sundas,
        }

        /// <summary>
        /// Months of year.
        /// </summary>
        public enum Months
        {
            MorningStar,
            SunsDawn,
            FirstSeed,
            RainsHand,
            SecondSeed,
            Midyear,
            SunsHeight,
            LastSeed,
            Hearthfire,
            Frostfall,
            SunsDusk,
            EveningStar,
        }

        // Month length. Doesn't take leap years into consideration, CheckIfLeapYear must be applied
        public Dictionary<int,int> MonthLength = new Dictionary<int, int>()
        {
            { 0, DaysPerMonthLong },
            { 1, DaysPerMonthShort },
            { 2, DaysPerMonthLong },
            { 3, DaysPerMonthMid },
            { 4, DaysPerMonthLong },
            { 5, DaysPerMonthMid },
            { 6, DaysPerMonthLong },
            { 7, DaysPerMonthLong },
            { 8, DaysPerMonthMid },
            { 9, DaysPerMonthLong },
            { 10, DaysPerMonthMid },
            { 11, DaysPerMonthLong }
        };

        /// <summary>
        /// Birthsigns by month.
        /// </summary>
        public enum BirthSigns
        {
            TheRitual,
            TheLover,
            TheLord,
            TheMage,
            TheShadow,
            TheSteed,
            TheApprentice,
            TheWarrior,
            TheLady,
            TheTower,
            TheAtronach,
            TheThief,
            TheSerpent
        }

        /// <summary>
        /// Season, plus sub-seasons when needed.
        /// </summary>
        public enum Seasons
        {
            SpringEarly = 100,
            Spring = 101,
            SpringLate = 102,
            SummerEarly = 200,
            Summer = 201,
            SummerLate = 202,
            FallEarly = 300,
            Fall = 301,
            FallLate = 302,
            WinterEarly = 400,
            Winter = 401,
            WinterLate = 402
        }



        #endregion

        #region Constructors

        /// <summary>
        /// Default constructor.
        /// </summary>
        public DaggerfallDateTime()
        {
        }

        /// <summary>
        /// Copy constructor.
        /// </summary>
        /// <param name="source">Source time to copy from.</param>
        public DaggerfallDateTime(DaggerfallDateTime source)
        {
            Year = source.Year;
            Month = source.Month;
            Day = source.Day;
            Hour = source.Hour;
            Minute = source.Minute;
            Second = source.Second;
        }

        /// <summary>
        /// Construct from time components.
        /// </summary>
        public DaggerfallDateTime(int year, int month, int day, int hour, int minute, float second)
        {
            Year = year;
            Month = month;
            Day = day;
            Hour = hour;
            Minute = minute;
            Second = second;
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// Raise time by seconds. Partial seconds are supported.
        /// </summary>
        /// <param name="seconds">Amount in seconds to raise time values.</param>
        public void RaiseTime(float seconds)
        {
            if (seconds < 0f)
            {
                throw new InvalidOperationException(string.Format("Time increases should always be positive. Got {0}", seconds));
            }
            // Increment seconds by any amount
            Second += seconds;

            // Push remainder up the scale
            if (Second >= SecondsPerMinute)
            {
                int minutes = (int)(Second / SecondsPerMinute);
                Second -= minutes * SecondsPerMinute;
                Minute += minutes;
            }
            if (Minute >= MinutesPerHour)
            {
                int hours = (int)(Minute / MinutesPerHour);
                Minute -= hours * MinutesPerHour;
                Hour += hours;
            }
            if (Hour >= HoursPerDay)
            {
                int days = (int)(Hour / HoursPerDay);
                Hour -= days * HoursPerDay;
                Day += days;
            }
            while (Day >= CalculateMonthLength(Year, Month))
            {
                Day -= CalculateMonthLength(Year, Month);
                Month++;
                if (Month >= MonthsPerYear)
                {
                    Month = 0;
                    Year++;
                }
            }
        }

        /// <summary>
        /// Gets minimum time string of HH:MM.
        /// </summary>
        public string MinTimeString()
        {
            return string.Format("{0:00}:{1:00}", Hour, Minute);
        }

        /// <summary>
        /// Gets a short time string of HH:MM:SS.
        /// </summary>
        public string ShortTimeString()
        {
            return string.Format("{0:00}:{1:00}:{2:00}", Hour, Minute, Second);
        }

        /// <summary>
        /// Gets a mid time string of HH:MM:SS DD MonthName 3EYYY
        /// </summary>
        public string MidDateTimeString()
        {
            return string.Format("{0:00}:{1:00}:{2:00} {3:00} {4:00} 3E{5}", Hour, Minute, Second, Day + 1, MonthName, Year);
        }

        /// <summary>
        /// Gets a long date time string of "HH:MM:SS on Dayname, xth of MonthName, 3EYYY"
        /// </summary>
        public string LongDateTimeString()
        {
            string suffix = GetSuffix(Day + 1);
            string longDateTimeFormatString = TextManager.Instance.GetLocalizedText("longDateTimeFormatString");
            return string.Format(longDateTimeFormatString, Hour, Minute, Second, DayName, Day + 1, suffix, MonthName, Year);
        }

        /// <summary>
        /// Gets a date time string of "HH:MM:SS on xth of MonthName, 3EYYY"
        /// </summary>
        public string DateTimeString()
        {
            string suffix = GetSuffix(Day + 1);
            string dateTimeFormatString = TextManager.Instance.GetLocalizedText("dateTimeFormatString");
            return string.Format(dateTimeFormatString, Hour, Minute, Second, Day + 1, suffix, MonthName, Year);
        }

        /// <summary>
        /// Get date string in format of Day Name the xth of Month Name
        /// </summary>
        public string DateString()
        {
            string suffix = GetSuffix(Day+1);
            string dateFormatString = TextManager.Instance.GetLocalizedText("dateFormatString");
            return string.Format(dateFormatString, DayName, Day + 1, suffix, MonthName);
        }


        /// <summary>
        /// Gets the current time in seconds since year zero.
        /// </summary>
        public ulong ToSeconds()
        {
            ulong secondsIntoDay = (ulong)(Hour * SecondsPerHour + Minute * SecondsPerMinute + Second);
            return CalculateDaysSinceYearZero() * SecondsPerDay + secondsIntoDay;
        }

        /// <summary>
        /// Sets the time using a time expressed in seconds since year zero.
        /// </summary>
        public void FromSeconds(ulong time)
        {
            ulong dayclock, dayno;
            Month = 0;
            Year = 405;

            dayclock = time % SecondsPerDay;
            dayno = time / SecondsPerDay;

            Second = dayclock % SecondsPerMinute;
            Minute = (int)(dayclock % SecondsPerHour) / SecondsPerMinute;
            Hour = (int)dayclock / SecondsPerHour;

            // Year 405 starts at daysSinceYear0 in this encoding. Earlier years
            // (only encountered through legacy/malformed timestamps) decode
            // from year zero for completeness.
            if (dayno >= daysSinceYear0)
            {
                dayno -= daysSinceYear0;
                Year = 405;
            }
            else
            {
                Year = 0;
            }

            while (dayno >= (ulong)CalculateYearLength(Year))
            {
                dayno -= (ulong)CalculateYearLength(Year);
                Year++;
            }

            Month = 0;
            while (Month < MonthsPerYear && dayno >= (ulong)CalculateMonthLength(Year, Month))
            {
                dayno -= (ulong)CalculateMonthLength(Year, Month);
                Month++;
            }
            if (Month >= MonthsPerYear)
            {
                Month = 0;
                Year++;
            }

            Day = (int)dayno;
        }

        /// <summary>
        /// Gets current time from classic Daggerfall minutes (e.g. found in vanilla save files)
        /// </summary>
        public uint ToClassicDaggerfallTime()
        {
            return (uint)((ToSeconds() - classicEpochInSeconds) / SecondsPerMinute);
        }

        /// <summary>
        /// Sets current time from classic Daggerfall minutes (e.g. found in vanilla save files)
        /// </summary>
        public void FromClassicDaggerfallTime(uint time)
        {
            FromSeconds(classicEpochInSeconds + (time * SecondsPerMinute));
        }

        /// <summary>
        /// Sets the classic game start time of 13:30 4th Morning Star 3E405.
        /// </summary>
        public void SetClassicGameStartTime()
        {
            FromClassicDaggerfallTime(classicGameStartTime);
        }

        /// <summary>
        /// True when date times are equal.
        /// </summary>
        public bool Equals(DaggerfallDateTime other)
        {
            if (other.ToSeconds() == this.ToSeconds())
                return true;
            else
                return false;
        }

        /// <summary>
        /// True when this date time is less than another date time.
        /// </summary>
        public bool LessThan(DaggerfallDateTime other)
        {
            if (this.ToSeconds() < other.ToSeconds())
                return true;
            else
                return false;
        }

        /// <summary>
        /// True when this date time is greater than another date time.
        /// </summary>
        public bool GreaterThan(DaggerfallDateTime other)
        {
            if (this.ToSeconds() > other.ToSeconds())
                return true;
            else
                return false;
        }

        /// <summary>
        /// Clone time to a new instance.
        /// </summary>
        /// <returns>DaggerfallDateTime clone.</returns>
        public DaggerfallDateTime Clone()
        {
            DaggerfallDateTime clone = new DaggerfallDateTime();
            clone.Year = Year;
            clone.Month = Month;
            clone.Day = Day;
            clone.Hour = Hour;
            clone.Minute = Minute;
            clone.Second = Second;

            return clone;
        }

        public int ToClassicSeasonValue(Seasons season)
        {
            switch (season)
            {
                case Seasons.SpringEarly:
                case Seasons.Spring:
                case Seasons.SpringLate:
                    return 1;
                case Seasons.SummerEarly:
                case Seasons.Summer:
                case Seasons.SummerLate:
                    return 2;
                case Seasons.FallEarly:
                case Seasons.Fall:
                case Seasons.FallLate:
                    return 0;
                case Seasons.WinterEarly:
                case Seasons.Winter:
                case Seasons.WinterLate:
                    return 3;
                default:
                    return 2;
            }
        }

        public ulong CalculateSinceYearZero(DaggerfallDateTime date)
        {
            return CalculateDaysSinceYearZero(date);
        }

        #endregion

        #region Private Methods

        private string GetDayName()
        {

            if (Day < 0 || Day >= CurrentMonthLength)
                RaiseTime(0);

            uint presentTime = ToClassicDaggerfallTime();

            int day = (int)((presentTime / MinutesPerDay) % DaysPerWeek);
            // int day = (int)(Day - (week * DaysPerWeek));

            return TextManager.Instance.GetLocalizedTextList("dayNames")[day];
        }

        private int GetCurrentMonthLength()
        {
            if (Month < 0 || Month >= MonthsPerYear)
                RaiseTime(0);

            return CalculateMonthLength(Year, Month);
        }

        private int GetDawnHour()
        {
            if (!GameManager.Instance.IsReady)
                return (BaseDawnHour * MinutesPerHour);

            (int, Seasons) adjustment = GetDawnDuskAdjustment();

            switch (adjustment.Item2)
            {
                case Seasons.Spring:
                case Seasons.Summer:
                    // Debug.Log("Dawn Hour (Spring/Summer): " + ((BaseDawnHour * SecondsPerHour - adjustment.Item1 / 2) / SecondsPerMinute));
                    return ((BaseDawnHour * SecondsPerHour - adjustment.Item1 / 2) / SecondsPerMinute);
                case Seasons.Fall:
                case Seasons.Winter:
                default:
                    // Debug.Log("DayOfYear: " + DayOfYear + ", Month: " + Month + ", Year: " + Year + ", adjustment.Item1: " + adjustment.Item1);
                    // Debug.Log("Dawn Hour (Fall/Winter): " + ((BaseDawnHour * SecondsPerHour - adjustment.Item1 / 2) / SecondsPerMinute));
                    return ((BaseDawnHour * SecondsPerHour - adjustment.Item1 / 2) / SecondsPerMinute);
            }
        }

        private int GetDuskHour()
        {
            if (!GameManager.Instance.IsReady)
                return (BaseDuskHour * 60);

            (int, Seasons) adjustment = GetDawnDuskAdjustment();

            switch (adjustment.Item2)
            {
                case Seasons.Spring:
                case Seasons.Summer:
                    // Debug.Log("Dusk Hour (Spring/Summer):" + ((BaseDuskHour * SecondsPerHour + (adjustment.Item1 / 2)) / SecondsPerMinute));
                    return ((BaseDuskHour * SecondsPerHour + (adjustment.Item1 / 2)) / SecondsPerMinute);
                case Seasons.Fall:
                case Seasons.Winter:
                default:
                    // Debug.Log("Dusk Hour (Fall/Winter):" + ((BaseDuskHour * SecondsPerHour + adjustment.Item1 / 2) / SecondsPerMinute));
                    return ((BaseDuskHour * SecondsPerHour + adjustment.Item1 / 2) / SecondsPerMinute);
            }
        }

        private int GetActivityStart()
        {
            PlayerGPS playerGPS = GameManager.Instance.PlayerGPS;
            if (!playerGPS.IsPlayerInLocationRect)
                return (24 * 60);

            int baseAS = (DawnHour + (BaseDawnHour * 60)) / 2;

            if (baseAS < (BaseDawnHour * 60))
                baseAS = (BaseDawnHour * 60);

            if (SeasonValue != Seasons.Winter)
            {
                if (playerGPS.CurrentLocationType == DaggerfallConnect.DFRegion.LocationTypes.TownCity)
                    baseAS -= 60;
                else if (playerGPS.CurrentLocationType == DaggerfallConnect.DFRegion.LocationTypes.TownHamlet)
                    baseAS -= 30;
                else if (playerGPS.CurrentLocationType == DaggerfallConnect.DFRegion.LocationTypes.HomeFarms)
                {
                    if (SeasonValue == Seasons.Summer)
                        baseAS -= 60;
                    else baseAS -= 30;
                }
            }            
            return baseAS;
        }

        private int GetActivityEnd()
        {
            PlayerGPS playerGPS = GameManager.Instance.PlayerGPS;
            if (!playerGPS.IsPlayerInLocationRect)
                return -1;

            int baseAE = (DuskHour + (BaseDuskHour * 60)) / 2;

            if (baseAE > (22 * 60))
                baseAE = (22 * 60);

            if (SeasonValue != Seasons.Winter)
            {
                if (playerGPS.CurrentLocationType == DaggerfallConnect.DFRegion.LocationTypes.TownCity)
                    baseAE += 60;
                else if (playerGPS.CurrentLocationType == DaggerfallConnect.DFRegion.LocationTypes.HomeFarms)
                {
                    baseAE -= 60;
                }
                else baseAE += 30;
            }
            else
            {
                if (playerGPS.CurrentLocationType == DaggerfallConnect.DFRegion.LocationTypes.HomeFarms)
                {
                    baseAE = DuskHour;
                }
            }
            return baseAE;
        }

        private int GetLightsOffHour()
        {
            return DawnHour + MinutesPerHour;
        }

        private int GetLightsOnHour()
        {
            return DuskHour - MinutesPerHour;
        }

        private static int GetReferenceLatitude(int mapPixelY)
        {
            return (int)(mapPixelY * ReferenceWorldHeight / MapsFile.WorldHeight);
        }

        private (int, Seasons) GetDawnDuskAdjustment()
        {
            int latitude = GetReferenceLatitude(GameManager.Instance.PlayerGPS.CurrentMapPixel.Y);
            (int, Seasons) result;

            if (DayOfYear >= ActualSpringStart && DayOfYear < ActualSummerStart)
            {
                result = ((DayOfYear - ActualSpringStart) / 10 * (Equator - latitude), Seasons.Spring);
            }
            else if (DayOfYear >= ActualSummerStart && DayOfYear < ActualFallStart)
            {
                result = ((ActualFallStart - DayOfYear) / 10 * (Equator - latitude), Seasons.Summer);
            }
            else if (DayOfYear >= ActualFallStart && DayOfYear < ActualWinterStart)
            {
                result = (((DayOfYear - ActualFallStart) * -1) / 10 * (Equator - latitude), Seasons.Fall);
            }
            else if (DayOfYear >= ActualWinterStart)
            {
                result = ((DayOfYear - (ActualSpringStart + CurrentYearLength)) / 10 * (Equator - latitude), Seasons.Winter);
            }
            else{
                result = ((DayOfYear - ActualSpringStart) / 10 * (Equator - latitude), Seasons.Winter);
            }
            return result;
        }

        private string GetMonthName()
        {
            if (Month < 0 || Month >= MonthsPerYear)
                RaiseTime(0);

            return TextManager.Instance.GetLocalizedTextList("monthNames")[Month];
        }

        private string GetBirthSignName()
        {
            if (Month < 0 || Month >= MonthsPerYear)
                RaiseTime(0);

            return TextManager.Instance.GetLocalizedTextList("birthSignNames")[Month];
        }

        private Seasons GetSeasonValue(bool modifiedSeason = false)
        {
            if (!modifiedSeason)
                return GetSeasonValueForMapPixel(0, 0, false);

            DFPosition position = GameManager.Instance.PlayerGPS.CurrentMapPixel;
            return GetSeasonValueForMapPixel(position.X, position.Y, true);
        }

        private Seasons GetSeasonValueForMapPixel(int mapPixelX, int mapPixelY, bool modifiedSeason)
        {
            if (DayOfYear < 0 || DayOfYear >= CurrentYearLength)
                RaiseTime(0);

            // {Daggerfall seems to roll over seasons part way through final month.}
            // {Using clean month boundaries here for simplicity.}
            // {Could use DayOfYear ranges instead to be more accurate.}
            // PrjectN: obsolete, now actually using DayOfYear, plus season start/end date changes based on latitude and altitude:
            // Standard length seasons (halfway between tropic and arctic): y == 2000, hottest latitude (Nirn equator): y == 4800,
            // "Tropic of Cancer" (Tropic of Mage?): y == 3450, "Tropic of Capricorn" (Tropic of Tower?): y == 5950,
            // "Arctic Circle": y == 550 (this last one was determined mathematically, it could need some adjustment).

            int month, day;
            int winterStart = ActualWinterStart;
            int springStart = ActualSpringStart;
            int summerStart = ActualSummerStart;
            int fallStart = ActualFallStart;
            bool borealHemisphere = true;
            int latitude;
            int altitude;
            int totalDiffFactor, latitudeDiffFactor, altitudeDiffFactor;
            List<(int, int)> seasonOrder = new List<(int, int)>();

            if (modifiedSeason)
            {
                int referenceLatitude = GetReferenceLatitude(mapPixelY);
                // TODO: Write the function for the Austral Emisphere - should be done?
                if (referenceLatitude <= Equator) latitude = referenceLatitude;
                else
                {
                    latitude = Equator - (referenceLatitude - Equator);
                    borealHemisphere = false;
                    winterStart = ActualSummerStart;
                    springStart = ActualFallStart;
                    summerStart = ActualWinterStart;
                    fallStart = ActualSpringStart;
                }

                if (latitude > UpperTropic && latitude <= Equator)
                    latitude = UpperTropic;

                altitude = GameManager.HasInstance ? WoodsData.GetHeightMapValue(mapPixelX, mapPixelY) : 0;
                latitudeDiffFactor = (latitude - MiddleTemperate) / 16;
                altitudeDiffFactor = (int)Math.Pow((altitude / 15), 2);

                totalDiffFactor = latitudeDiffFactor - altitudeDiffFactor;
                if (totalDiffFactor < -180) totalDiffFactor = -180;
                if (totalDiffFactor > 180) totalDiffFactor = 180;

                if (totalDiffFactor >= 0) // hotter
                {
                    winterStart += totalDiffFactor / 2;
                    springStart -= totalDiffFactor / 2;
                    summerStart -= totalDiffFactor;
                    fallStart += totalDiffFactor;
                }
                else if (totalDiffFactor < 0) // colder
                {
                    winterStart += totalDiffFactor;
                    springStart -= totalDiffFactor;
                    summerStart -= totalDiffFactor / 2;
                    fallStart += totalDiffFactor / 2;
                }

                int winterStartCorr = CorrectDayOfYear(winterStart);
                int springStartCorr = CorrectDayOfYear(springStart);
                int summerStartCorr = CorrectDayOfYear(summerStart);
                int fallStartCorr = CorrectDayOfYear(fallStart);

                // Debug.Log("Phase1 - totalDiffFactor: " + totalDiffFactor + ", springStartCorr: " + springStartCorr + ", summerStartCorr: " + summerStartCorr + ", fallStartCorr: " + fallStartCorr + ", winterStartCorr: " + winterStartCorr) ;

                if (totalDiffFactor >= 0)
                {
                    // summerStart stays the same;
                    if (borealHemisphere)
                    {
                        if (springStartCorr > summerStartCorr) springStartCorr = summerStartCorr;
                        if (fallStartCorr > springStartCorr && fallStart > CurrentYearLength) fallStartCorr = springStartCorr;
                        if (winterStartCorr > springStartCorr && winterStart > CurrentYearLength) winterStartCorr = springStartCorr;
                    }
                    else
                    {
                        if (springStartCorr > summerStartCorr && summerStart > CurrentYearLength) springStartCorr = summerStartCorr;
                        if (fallStartCorr > springStartCorr) fallStartCorr = springStartCorr;
                        if (winterStartCorr > springStartCorr) winterStartCorr = springStartCorr;
                    }

                    // Debug.Log("Phase2 - totalDiffFactor: " + totalDiffFactor + ", springStartCorr: " + springStartCorr + ", summerStartCorr: " + summerStartCorr + ", fallStartCorr: " + fallStartCorr + ", winterStartCorr: " + winterStartCorr) ;
                    // If there's only one long summer, it's divided into three time periods of 120 days each:
                    // 120 days before "summer start" is Early Summer, 120 days after summer start is proper Summer, 
                    // the others are Late Summer.
                    if (summerStartCorr == fallStartCorr && fallStartCorr == winterStartCorr && winterStartCorr == springStartCorr)
                    {
                        if (summerStartCorr <= 120)
                        {
                            if (DayOfYear >= summerStartCorr && DayOfYear < (summerStartCorr + 120))
                                return Seasons.Summer;
                            if (DayOfYear >= (summerStartCorr + 120) && DayOfYear < (summerStartCorr + 240))
                                return Seasons.SummerLate;
                            else return Seasons.SummerEarly;
                        }
                        if (summerStartCorr > 120 && summerStartCorr <= 240)
                        {
                            if (DayOfYear < summerStartCorr && DayOfYear >= (summerStartCorr - 120))
                                return Seasons.SummerEarly;
                            if (DayOfYear >= summerStartCorr && DayOfYear < (summerStartCorr + 120))
                                return Seasons.Summer;
                            else return Seasons.SummerLate;
                        }
                        if (summerStartCorr > 240)
                        {
                            if (DayOfYear >= (summerStartCorr - 240) && DayOfYear < (summerStartCorr - 120))
                                return Seasons.SummerLate;
                            if (DayOfYear >= (summerStartCorr - 120) && DayOfYear < summerStartCorr)
                                return Seasons.SummerEarly;
                            else return Seasons.Summer;
                        }
                    }

                    seasonOrder = new List<(int, int)> { (4, winterStartCorr), (1, springStartCorr), (2, summerStartCorr), (3, fallStartCorr) };
                    seasonOrder = SortSeasonOrder(seasonOrder);
                    int seasonIndex = -1;
                    int seasonLength = 0;

                    for (int i = 0; i < (seasonOrder.Count - 1); i++)
                    {
                        if (DayOfYear >= seasonOrder[i].Item2 &&
                            DayOfYear < seasonOrder[i + 1].Item2)
                            seasonIndex = i;
                    }
                    if (seasonIndex != -1)
                    {
                        seasonLength = seasonOrder[seasonIndex + 1].Item2 - seasonOrder[seasonIndex].Item2;
                        if (DayOfYear >= seasonOrder[seasonIndex].Item2 && DayOfYear < (seasonOrder[seasonIndex].Item2 + (seasonLength / 3)))
                            return (Seasons)(seasonOrder[seasonIndex].Item1 * 100);
                        if (DayOfYear >= (seasonOrder[seasonIndex].Item2 + (seasonLength / 3)) &&
                            DayOfYear < (seasonOrder[seasonIndex].Item2 + (seasonLength - (seasonLength / 3))))
                            return (Seasons)(seasonOrder[seasonIndex].Item1 * 100 + 1);
                        else return (Seasons)(seasonOrder[seasonIndex].Item1 * 100 + 2);
                    }
                    else
                    {
                        seasonIndex = 3;
                        seasonLength = (CurrentYearLength - seasonOrder[3].Item2) + (seasonOrder[1].Item1 - 1);
                        if (DayOfYear >= seasonOrder[seasonIndex].Item2 && DayOfYear < (seasonOrder[seasonIndex].Item2 + (seasonLength / 3)))
                            return (Seasons)(seasonOrder[seasonIndex].Item1 * 100);
                        if (DayOfYear >= (seasonOrder[seasonIndex].Item2 + (seasonLength / 3)) &&
                            DayOfYear < (seasonOrder[seasonIndex].Item2 + (seasonLength - (seasonLength / 3))))
                            return (Seasons)(seasonOrder[seasonIndex].Item1 * 100 + 1);
                        else return (Seasons)(seasonOrder[seasonIndex].Item1 * 100 + 2);
                    }
                }
                if (totalDiffFactor < 0)
                {
                    // winterStart stays the same;
                    if (borealHemisphere)
                    {
                        if (fallStartCorr > winterStartCorr) fallStartCorr = winterStartCorr;
                        if (springStartCorr > fallStartCorr) springStartCorr = fallStartCorr;
                        if (summerStartCorr > fallStartCorr) summerStartCorr = fallStartCorr;
                    }
                    else
                    {
                        if (fallStartCorr > winterStartCorr) fallStartCorr = winterStartCorr;
                        if (summerStartCorr > fallStartCorr && summerStart > CurrentYearLength) summerStartCorr = fallStartCorr;
                        if (springStartCorr > summerStartCorr && summerStart < CurrentYearLength) springStartCorr = summerStartCorr;
                    }
                    // Debug.Log("Phase3 - totalDiffFactor: " + totalDiffFactor + ", springStartCorr: " + springStartCorr + ", summerStartCorr: " + summerStartCorr + ", fallStartCorr: " + fallStartCorr + ", winterStartCorr: " + winterStartCorr) ;

                    // If there's only one long winter, it's divided into three time periods of 120 days each:
                    // 120 days before "winter start" is Early Winter, 120 days after winter start is proper Winter, 
                    // the others are Late Winter.
                    if (winterStartCorr == fallStartCorr && fallStartCorr == summerStartCorr && summerStartCorr == springStartCorr)
                    {
                        if (winterStartCorr <= 120)
                        {
                            if (DayOfYear >= winterStartCorr && DayOfYear < (winterStartCorr + 120))
                                return Seasons.Winter;
                            if (DayOfYear >= (winterStartCorr + 120) && DayOfYear < (winterStartCorr + 240))
                                return Seasons.WinterLate;
                            else return Seasons.WinterEarly;
                        }
                        if (winterStartCorr > 120 && winterStartCorr <= 240)
                        {
                            if (DayOfYear < winterStartCorr && DayOfYear >= (winterStartCorr - 120))
                                return Seasons.WinterEarly;
                            if (DayOfYear >= winterStartCorr && DayOfYear < (winterStartCorr + 120))
                                return Seasons.Winter;
                            else return Seasons.WinterLate;
                        }
                        if (winterStartCorr > 240)
                        {
                            if (DayOfYear >= (winterStartCorr - 240) && DayOfYear < (winterStartCorr - 120))
                                return Seasons.WinterLate;
                            if (DayOfYear >= (winterStartCorr - 120) && DayOfYear < winterStartCorr)
                                return Seasons.WinterEarly;
                            else return Seasons.Winter;
                        }
                    }

                    seasonOrder = new List<(int, int)> { (4, winterStartCorr), (1, springStartCorr), (2, summerStartCorr), (3, fallStartCorr) };
                    seasonOrder = SortSeasonOrder(seasonOrder);
                    int seasonIndex = -1;
                    int seasonLength = 0;

                    for (int i = 0; i < (seasonOrder.Count - 1); i++)
                    {
                        if (DayOfYear >= seasonOrder[i].Item2 &&
                            DayOfYear < seasonOrder[i + 1].Item2)
                            seasonIndex = i;
                    }
                    if (seasonIndex != -1)
                    {
                        seasonLength = seasonOrder[seasonIndex + 1].Item2 - seasonOrder[seasonIndex].Item2;
                        if (DayOfYear >= seasonOrder[seasonIndex].Item2 && DayOfYear < (seasonOrder[seasonIndex].Item2 + (seasonLength / 3)))
                            return (Seasons)(seasonOrder[seasonIndex].Item1 * 100);
                        if (DayOfYear >= (seasonOrder[seasonIndex].Item2 + (seasonLength / 3)) &&
                            DayOfYear < (seasonOrder[seasonIndex].Item2 + (seasonLength - (seasonLength / 3))))
                            return (Seasons)(seasonOrder[seasonIndex].Item1 * 100 + 1);
                        else return (Seasons)(seasonOrder[seasonIndex].Item1 * 100 + 2);
                    }
                    else
                    {
                        seasonIndex = 3;
                        seasonLength = (CurrentYearLength - seasonOrder[3].Item2) + (seasonOrder[1].Item1 - 1);
                        if (DayOfYear >= seasonOrder[seasonIndex].Item2 && DayOfYear < (seasonOrder[seasonIndex].Item2 + (seasonLength / 3)))
                            return (Seasons)(seasonOrder[seasonIndex].Item1 * 100);
                        if (DayOfYear >= (seasonOrder[seasonIndex].Item2 + (seasonLength / 3)) &&
                            DayOfYear < (seasonOrder[seasonIndex].Item2 + (seasonLength - (seasonLength / 3))))
                            return (Seasons)(seasonOrder[seasonIndex].Item1 * 100 + 1);
                        else return (Seasons)(seasonOrder[seasonIndex].Item1 * 100 + 2);
                    }
                }
            }

            if (DayOfYear < springStart || DayOfYear >= winterStart)
                return Seasons.Winter;
            if (DayOfYear < summerStart && DayOfYear >= springStart)
                return Seasons.Spring;
            if (DayOfYear < fallStart && DayOfYear >= summerStart)
                return Seasons.Summer;
            if (DayOfYear < winterStart && DayOfYear >= fallStart)
                return Seasons.Fall;

            Debug.Log("Unable to select season properly, returning default Spring");
            return Seasons.Spring;
        }

        private List<(int, int)> SortSeasonOrder(List<(int, int)> seasonOrder)
        {
            bool foundSomething;
            int index = 0;

            do{
                foundSomething = false;
                for (int i = 0; i < (seasonOrder.Count - 1); i++)
                {
                    if (seasonOrder[i].Item2 > seasonOrder[i + 1].Item2)
                    {
                        (int, int) temp = seasonOrder[i];
                        seasonOrder[i] = seasonOrder[i + 1];
                        seasonOrder[i + 1] = temp;
                        foundSomething = true;
                    }                        
                }
            }
            while (foundSomething);

            return seasonOrder;
        }

        private int CorrectDayOfYear(int dayOfYear)
        {
            if (dayOfYear > CurrentYearLength)
                dayOfYear -= CurrentYearLength;
            if (dayOfYear < 0)
                dayOfYear += CurrentYearLength;
            return dayOfYear;
        }

        private string GetSeasonName()
        {
            if (Month < 0 || Month >= MonthsPerYear)
                RaiseTime(0);

            return TextManager.Instance.GetLocalizedTextList("seasonNames")[(int)GetSeasonValue()];
        }

        private int GetMinuteOfDay()
        {
            if (Minute < 0 || Minute >= MinutesPerHour)
                RaiseTime(0);

            return (Hour * MinutesPerHour) + Minute;
        }

        private int GetDayOfMonth()
        {
            if (Day < 0 || Day >= CurrentMonthLength)
                RaiseTime(0);
            return Day + 1;
        }

        private int GetDayOfYear()
        {
            RaiseTime(0);
            int daySum = 0;
            if (CheckIfLeapYear(Year) && Month > 1) daySum++;
            for (int i = 0; i < Month; i++)
                daySum += MonthLength[i];
            return daySum + Day + 1;
        }

        private int GetMonthOfYear()
        {
            if (Month < 0 || Month >= MonthsPerYear)
                RaiseTime(0);
            return Month + 1;
        }

        private bool CheckIfLeapYear(int year)
        {
            // RaiseTime(0);
            if (year % 400 == 0) return true;
            if (year % 100 == 0) return false;
            if (year % 4 == 0) return true;
            return false;
        }

        private int ModifySeasonStartForLeapYear(Seasons season)
        {
            // RaiseTime(0);
            bool isLeapYear = CheckIfLeapYear(Year);
            switch (season)
            {
                case Seasons.Spring:
                    return isLeapYear ? SpringStart + 1 : SpringStart;
                case Seasons.Summer:
                    return isLeapYear ? SummerStart + 1 : SummerStart;
                case Seasons.Fall:
                    return isLeapYear ? FallStart + 1 : FallStart;
                case Seasons.Winter:
                    return isLeapYear ? WinterStart + 1 : WinterStart;
                default:
                    return -1;                
            }
        }

        private int CalculateYearLength(int year)
        {
            return CheckIfLeapYear(year) ? 366 : 365;
        }

        private int CalculateMonthLength(int month)
        {
            return CalculateMonthLength(Year, month);
        }

        private int CalculateMonthLength(int year, int month)
        {
            if (month != 1)
                return MonthLength[month];
            else return CheckIfLeapYear(year) ? DaysPerMonthLeap : DaysPerMonthShort;
        }

        private ulong CalculateDaysSinceYearZero()
        {
            return CalculateDaysSinceYearZero(Year, Month, Day);
        }

        private ulong CalculateDaysSinceYearZero(DaggerfallDateTime date)
        {
            return CalculateDaysSinceYearZero(date.Year, date.Month, date.Day);
        }

        private ulong CalculateDaysSinceYearZero(int year, int month, int day)
        {
            ulong dayCount = 0;
            if (year >= 405)
            {
                dayCount = daysSinceYear0;
                for (int i = 405; i < year; i++)
                    dayCount += (ulong)CalculateYearLength(i);
            }
            else
            {
                for (int i = 0; i < year; i++)
                    dayCount += (ulong)CalculateYearLength(i);
            }

            for (int j = 0; j < month; j++)
                dayCount += (ulong)CalculateMonthLength(year, j);

            return dayCount + (ulong)day;
        }

        private string GetSuffix(int day)
        {
            string suffix = "th";
            if (day == 1 || day == 21 || day == 31)
                suffix = "st";
            else if (day == 2 || day == 22)
                suffix = "nd";
            else if (day == 3 || day == 23)
                suffix = "rd";

            return suffix;
        }

        // Borrowed this code from Lypyl's Enhanched Sky mod and cleaned up just to return phase value
        // This should return same value for lunar phases as Enhanced Sky so lycanthropes will see full moon on days they are forced to change
        // Moon phases are also used by "extra spell pts" item power during "full moon", "half moon", "new moon"
        private LunarPhases GetLunarPhase(bool isMasser)
        {
            // Validate
            if (Year < 0)
            {
                Debug.LogError("GetLunarPhase: Year < 0 not supported.");
                return LunarPhases.None;
            }

            // 3 aligns full moon with vanilla DF for Masser, -1 for secunda
            int offset = (isMasser) ? 3 : -1;

            // Find the lunar phase for current day
            int moonRatio = (DayOfYear + Year * MonthsPerYear * DaysPerMonthMid + offset) % 32;
            LunarPhases phase = LunarPhases.None;
            if (moonRatio == 0)
                phase = LunarPhases.Full;
            else if (moonRatio == 16)
                phase = LunarPhases.New;
            else if (moonRatio <= 5)
                phase = LunarPhases.ThreeWane;
            else if (moonRatio <= 10)
                phase = LunarPhases.HalfWane;
            else if (moonRatio <= 15)
                phase = LunarPhases.OneWane;
            else if (moonRatio <= 22)
                phase = LunarPhases.OneWax;
            else if (moonRatio <= 28)
                phase = LunarPhases.HalfWax;
            else if (moonRatio <= 31)
                phase = LunarPhases.ThreeWax;

            return phase;
        }

        #endregion
    }
}