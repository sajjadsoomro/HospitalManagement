using System.Linq.Expressions;
using HospitalManagement.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace HospitalManagement.Data.DataManagers;

public interface INoShowManager
{
    Task MarkMissedAsync(DateTime from, DateTime now, CancellationToken cancellation);
}

public sealed class NoShowManager(HospitalDbContext context) : INoShowManager
{
    public static Expression<Func<AppointmentModel, bool>> Missed(DateTime from, DateTime now) =>
        visit => visit.Status == AppointmentStatus.Scheduled &&
            visit.AppointmentDateTime >= from && visit.AppointmentDateTime < now;

    public async Task MarkMissedAsync(DateTime from, DateTime now, CancellationToken cancellation)
    {
        var due = context.Appointments.Where(Missed(from, now));
        if (!await due.AnyAsync(cancellation)) return;

        await using var tx = await context.Database.BeginTransactionAsync(cancellation);
        // Recheck after acquiring the same lock as check-in, rescheduling and other app instances.
        await QueueSettingsManager.LockAsync(context);
        var missed = await due.ToListAsync(cancellation);
        var changed = DateTime.UtcNow;
        foreach (var visit in missed)
        {
            context.AppointmentChanges.Add(new AppointmentChange
            {
                AppointmentId = visit.Id, ChangedUtc = changed, UserId = 0, Username = "System",
                PreviousStatus = visit.Status, Status = AppointmentStatus.NoShow,
                PreviousTime = visit.AppointmentDateTime, VisitTime = visit.AppointmentDateTime,
                PreviousDoctorId = visit.DoctorId, DoctorId = visit.DoctorId,
                PreviousReasonForVisit = visit.ReasonForVisit,
                Note = "Automatic no-show. The scheduled time passed without a recorded check-in."
            });
            visit.Status = AppointmentStatus.NoShow;
        }
        await context.SaveChangesAsync(cancellation);
        await tx.CommitAsync(cancellation);
    }
}
