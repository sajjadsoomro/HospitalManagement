using HospitalManagement.App.Security;
using HospitalManagement.Data.DataModels;
using Xunit;

namespace HospitalManagement.Tests;

public sealed class QueueSettingsTests
{
    [Theory]
    [InlineData(UserRole.Administrator, true)]
    [InlineData(UserRole.Receptionist, false)]
    [InlineData(UserRole.Doctor, false)]
    [InlineData(UserRole.Nurse, false)]
    [InlineData(UserRole.Staff, false)]
    public void SettingsAreAdminOnly(UserRole role, bool allowed)
    {
        using var session = new SessionService();
        session.Start(new UserModel { Role = role });
        Assert.Equal(allowed, new AuthorizationService(session).HasPermission(AppPermission.ManageSettings));
    }

    [Fact]
    public void DoctorOverrideAndSameDayRules()
    {
        var policy = new QueueSettings { Mode = BookingMode.WalkIn, AllowAdvance = false,
            Overrides = new() { [2] = BookingMode.Scheduled, [3] = BookingMode.Hybrid } };
        var now = DateTime.Today.AddHours(9);
        var visit = new AppointmentModel { DoctorId = 1, Status = AppointmentStatus.Scheduled, AppointmentDateTime = now.AddHours(1) };
        Assert.Throws<QueueConflictException>(() => policy.CheckBooking(visit, now));
        visit.Status = AppointmentStatus.WalkIn;
        policy.CheckBooking(visit, now);
        Assert.Equal(now, visit.AppointmentDateTime);
        visit.DoctorId = 2;
        Assert.Throws<QueueConflictException>(() => policy.CheckBooking(visit, now));
        visit.Status = AppointmentStatus.Scheduled;
        visit.AppointmentDateTime = now.AddHours(1);
        policy.CheckBooking(visit, now);
        visit.DoctorId = 3;
        visit.AppointmentDateTime = now.AddDays(1);
        Assert.Throws<QueueConflictException>(() => policy.CheckBooking(visit, now));
        policy.AllowAdvance = true;
        policy.CheckBooking(visit, now);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void RejectsInvalidStartingNumber(int number) =>
        Assert.Throws<QueueConflictException>(() => new QueueSettings { FirstNumber = number }.Validate());
}
