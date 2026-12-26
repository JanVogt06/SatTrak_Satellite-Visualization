using System;

namespace TimeSlider
{
    public class SliderStep
    {
        public int Min { get; }
        public int Max { get; }
        public Types Type { get; }

        private const string DateFormat = "dd.MM.yyyy  HH:mm:ss";

        public SliderStep(int min, int max, Types type)
        {
            Min = min;
            Max = max;
            Type = type;
        }

        public string Name => Type.ToString();

        public string ToMinDateString(DateTime currentTime) => FormatDate(ToMinDate(currentTime));
        public string ToMaxDateString(DateTime currentTime) => FormatDate(ToMaxDate(currentTime));

        public DateTime ToMinDate(DateTime currentTime) => SetDate(currentTime, Min);
        public DateTime ToMaxDate(DateTime currentTime) => SetDate(currentTime, Max);

        public float ToSliderValue(DateTime currentTime) => Type switch
        {
            Types.Month  => currentTime.Month,
            Types.Day    => currentTime.Day,
            Types.Hour   => currentTime.Hour,
            Types.Minute => currentTime.Minute,
            Types.Second => currentTime.Second,
            _ => throw new ArgumentOutOfRangeException(nameof(Type), $"Unsupported slider type: {Type}")
        };

        public DateTime SetDate(DateTime currentTime, int value) => Type switch
        {
            Types.Month  => OnDay(currentTime, value, currentTime.Day),
            Types.Day    => OnDay(currentTime, currentTime.Month, value),
            Types.Hour   => new DateTime(currentTime.Year, currentTime.Month, currentTime.Day, value, currentTime.Minute, currentTime.Second, DateTimeKind.Local),
            Types.Minute => new DateTime(currentTime.Year, currentTime.Month, currentTime.Day, currentTime.Hour, value, currentTime.Second, DateTimeKind.Local),
            Types.Second => new DateTime(currentTime.Year, currentTime.Month, currentTime.Day, currentTime.Hour, currentTime.Minute, value, DateTimeKind.Local),
            _ => throw new ArgumentOutOfRangeException(nameof(Type), $"Unsupported date set type: {Type}")
        };

        private static DateTime OnDay(DateTime time, int month, int day) =>
            new(time.Year, month, Math.Min(day, DateTime.DaysInMonth(time.Year, month)),
                time.Hour, time.Minute, time.Second, DateTimeKind.Local);

        private static string FormatDate(DateTime dateTime) => dateTime.ToString(DateFormat);

        public enum Types
        {
            Month,
            Day,
            Hour,
            Minute,
            Second
        }
    }
}
