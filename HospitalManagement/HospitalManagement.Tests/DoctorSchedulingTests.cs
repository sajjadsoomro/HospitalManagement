using HospitalManagement.Data.DataModels;
using Xunit;

namespace HospitalManagement.Tests;

public sealed class DoctorSchedulingTests
{
    [Theory]
    [InlineData("Mon-Fri 09:00-17:00", 8, 59, false)]
    [InlineData("Mon-Fri 09:00-17:00", 9, 0, true)]
    [InlineData("Mon-Fri 09:00-17:00", 16, 59, true)]
    [InlineData("Mon-Fri 09:00-17:00", 17, 0, false)]
    [InlineData("Tue-Sat 09:00-17:00", 10, 0, false)]
    [InlineData("Mon 08:00-12:00; Mon 13:00-18:00", 12, 30, false)]
    [InlineData("Mon 08:00-12:00; Mon 13:00-18:00", 13, 30, true)]
    [InlineData("", 10, 0, false)]
    [InlineData("invalid", 10, 0, false)]
    public void AvailabilityUsesLocalWorkingHours(string schedule, int hour, int minute, bool expected)
    {
        var doctor = new DoctorModel { Schedule = schedule };
        var monday = new DateTime(2026, 12, 14, hour, minute, 0);
        Assert.Equal(expected, doctor.IsAvailableAt(monday));
        doctor.IsAvailable = false;
        Assert.False(doctor.IsAvailableAt(monday));
        doctor.IsAvailable = true;
        doctor.IsActive = false;
        Assert.False(doctor.IsAvailableAt(monday));
    }

    [Fact]
    public void ScheduleFormatter_ExpandsLegacyDayRanges()
    {
        var slots = DoctorScheduleFormatter.Parse("Mon-Fri 09:00-17:00");

        Assert.Equal(5, slots.Count);
        Assert.All(slots, slot =>
        {
            Assert.Equal(TimeSpan.FromHours(9), slot.Start);
            Assert.Equal(TimeSpan.FromHours(17), slot.End);
        });
    }

    [Fact]
    public void ScheduleFormatter_RoundTripsControlledSlots()
    {
        var source = new[]
        {
            new DoctorScheduleSlot(DayOfWeek.Monday, TimeSpan.FromHours(8.5), TimeSpan.FromHours(12)),
            new DoctorScheduleSlot(DayOfWeek.Saturday, TimeSpan.FromHours(10), TimeSpan.FromHours(14))
        };

        var parsed = DoctorScheduleFormatter.Parse(DoctorScheduleFormatter.Format(source));

        Assert.Equal(source, parsed);
    }

    [Fact]
    public void DepartmentCatalog_ContainsCoreClinicalDepartments()
    {
        var labels = HospitalDepartmentCatalog.Options.Select(option => option.Label).ToHashSet();

        Assert.Contains("Surgery", labels);
        Assert.Contains("Laboratory", labels);
        Assert.Contains("General / Physician Services", labels);
    }
}
