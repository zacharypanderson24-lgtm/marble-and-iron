using System;

namespace MarbleIron.Core
{
    /// <summary>
    /// A day on the campaign calendar, counted from day 0 (Year 1, Month 1, Day 1).
    /// PROVISIONAL (D15): 12 months of 30 days, so a year is 360 days. Fixed-length months keep
    /// monthly and yearly scheduling exact; the calendar can change before saves need migrating.
    /// </summary>
    public readonly struct GameDate : IEquatable<GameDate>, IComparable<GameDate>
    {
        public const int DaysPerMonth = 30;
        public const int MonthsPerYear = 12;
        public const int DaysPerYear = DaysPerMonth * MonthsPerYear;

        /// <summary>Days elapsed since the campaign started.</summary>
        public readonly int Day;

        public GameDate(int day)
        {
            if (day < 0) throw new ArgumentOutOfRangeException(nameof(day));
            Day = day;
        }

        public static GameDate Start => new GameDate(0);

        public int Year => Day / DaysPerYear + 1;
        public int Month => Day % DaysPerYear / DaysPerMonth + 1;
        public int DayOfMonth => Day % DaysPerMonth + 1;
        public bool IsMonthStart => Day % DaysPerMonth == 0;
        public bool IsYearStart => Day % DaysPerYear == 0;

        public GameDate AddDays(int days) => new GameDate(Day + days);
        public GameDate Next => new GameDate(Day + 1);

        public bool Equals(GameDate other) => Day == other.Day;
        public override bool Equals(object obj) => obj is GameDate d && d.Day == Day;
        public override int GetHashCode() => Day;
        public int CompareTo(GameDate other) => Day.CompareTo(other.Day);
        public static bool operator ==(GameDate a, GameDate b) => a.Day == b.Day;
        public static bool operator !=(GameDate a, GameDate b) => a.Day != b.Day;
        public static bool operator <(GameDate a, GameDate b) => a.Day < b.Day;
        public static bool operator >(GameDate a, GameDate b) => a.Day > b.Day;

        public override string ToString() => $"Year {Year}, month {Month}, day {DayOfMonth}";
    }
}
