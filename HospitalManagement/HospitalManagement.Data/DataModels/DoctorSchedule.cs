using System.Globalization;
using System.Text.RegularExpressions;

namespace HospitalManagement.Data.DataModels;

public sealed record DoctorScheduleSlot(DayOfWeek Day, TimeSpan Start, TimeSpan End);

public static class DoctorScheduleFormatter
{
    private static readonly string[] DayLabels = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly Regex SlotPattern = new(
        @"^(?<days>[A-Za-z]{3}(?:-[A-Za-z]{3})?)\s+(?<start>\d{1,2}:\d{2})-(?<end>\d{1,2}:\d{2})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string Format(IEnumerable<DoctorScheduleSlot> slots) => string.Join("; ",
        slots.OrderBy(slot => (int)slot.Day).Select(slot =>
            $"{DayLabels[(int)slot.Day]} {slot.Start.ToString(@"hh\:mm")}-{slot.End.ToString(@"hh\:mm")}"));

    public static IReadOnlyList<DoctorScheduleSlot> Parse(string? schedule)
    {
        var result = new List<DoctorScheduleSlot>();
        if (string.IsNullOrWhiteSpace(schedule)) return result;

        foreach (var part in schedule.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = SlotPattern.Match(part);
            if (!match.Success || !TimeSpan.TryParseExact(match.Groups["start"].Value, ["h\\:mm", "hh\\:mm"], CultureInfo.InvariantCulture, out var start) ||
                !TimeSpan.TryParseExact(match.Groups["end"].Value, ["h\\:mm", "hh\\:mm"], CultureInfo.InvariantCulture, out var end)) continue;

            var dayNames = match.Groups["days"].Value.Split('-');
            var first = ParseDay(dayNames[0]);
            var last = dayNames.Length == 1 ? first : ParseDay(dayNames[1]);
            if (first is null || last is null) continue;
            for (var day = first.Value; ; day = (DayOfWeek)(((int)day + 1) % 7))
            {
                result.Add(new DoctorScheduleSlot(day, start, end));
                if (day == last.Value) break;
            }
        }
        return result;
    }

    public static IEnumerable<DateTime> SuggestedTimes(DoctorModel doctor, DateTime day, DateTime now, IEnumerable<DateTime> booked)
    {
        if (!doctor.IsActive || !doctor.IsAvailable) return [];
        var taken = booked.ToHashSet();
        var times = new SortedSet<DateTime>();
        foreach (var shift in Parse(doctor.Schedule).Where(s => s.Day == day.DayOfWeek))
        {
            for (var time = shift.Start; time < shift.End; time += TimeSpan.FromMinutes(30))
            {
                var start = day.Date + time;
                if (start >= now && !taken.Contains(start)) times.Add(start);
            }
        }
        return times;
    }

    private static DayOfWeek? ParseDay(string value) =>
        Array.FindIndex(DayLabels, label => label.Equals(value, StringComparison.OrdinalIgnoreCase)) is var index && index >= 0
            ? (DayOfWeek)index : null;
}
