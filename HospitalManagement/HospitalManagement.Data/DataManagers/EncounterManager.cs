using HospitalManagement.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace HospitalManagement.Data.DataManagers;

public record ClinicalChart(int AppointmentId, int PatientId, string Patient, string RecordNumber,
    DateTime BirthDate, DateTime VisitTime, string? Reason, string? Background,
    AppointmentStatus Status, List<EncounterNote> Notes, Dictionary<int, DateTime> VisitDates);

public interface IEncounterManager
{
    Task<int> DoctorAsync();
    Task<ClinicalChart> ChartAsync(int appointmentId);
    Task SaveAsync(int appointmentId, NoteInput input);
}

public sealed class EncounterManager(HospitalDbContext db, Func<UserModel?> actor) : IEncounterManager
{
    private UserModel Current => actor() is { IsActive: true, Role: UserRole.Doctor, DoctorId: not null } user
        ? user : throw new UnauthorizedAccessException();

    public async Task<int> DoctorAsync()
    {
        var id = Current.DoctorId!.Value;
        if (!await db.Doctors.AnyAsync(d => d.Id == id && d.IsActive)) throw new UnauthorizedAccessException();
        return id;
    }

    private async Task<AppointmentModel> VisitAsync(int appointmentId)
    {
        var doctorId = await DoctorAsync();
        return await db.Appointments.AsNoTracking().Include(a => a.Patient)
            .SingleOrDefaultAsync(a => a.Id == appointmentId && a.DoctorId == doctorId &&
                (a.Status == AppointmentStatus.InProgress || a.Status == AppointmentStatus.Completed))
            ?? throw new UnauthorizedAccessException();
    }

    public async Task<ClinicalChart> ChartAsync(int appointmentId)
    {
        var visit = await VisitAsync(appointmentId);
        var patient = visit.Patient!;
        var timeline = await (from n in db.EncounterNotes.AsNoTracking()
            join a in db.Appointments on n.AppointmentId equals a.Id
            where n.PatientId == patient.Id && a.PatientId == patient.Id &&
                ((n.Signed && a.AppointmentDateTime <= visit.AppointmentDateTime) ||
                 (n.AppointmentId == appointmentId && n.DoctorId == visit.DoctorId && (n.Signed || n.AuthorId == Current.Id)))
            orderby a.AppointmentDateTime descending, n.Id descending
            select new { Note = n, a.AppointmentDateTime }).ToListAsync();
        return new(visit.Id, patient.Id, $"{patient.FirstName} {patient.LastName}", patient.MedicalRecordNumber,
            patient.DateOfBirth, visit.AppointmentDateTime, visit.ReasonForVisit, patient.MedicalHistory, visit.Status,
            timeline.Select(t => t.Note).ToList(),
            timeline.DistinctBy(t => t.Note.AppointmentId).ToDictionary(t => t.Note.AppointmentId, t => t.AppointmentDateTime));
    }

    public async Task SaveAsync(int appointmentId, NoteInput input)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await QueueSettingsManager.LockAsync(db);
        var visit = await VisitAsync(appointmentId);
        if (input.PatientId != visit.PatientId) throw new UnauthorizedAccessException();
        var last = await db.EncounterNotes.AsNoTracking().Where(n => n.AppointmentId == appointmentId)
            .OrderByDescending(n => n.Revision).FirstOrDefaultAsync();
        input.Validate(last?.Revision ?? 0, last?.Signed == true);
        var user = Current;
        db.EncounterNotes.Add(new EncounterNote
        {
            AppointmentId = appointmentId, PatientId = visit.PatientId, DoctorId = visit.DoctorId,
            AuthorId = user.Id, Author = user.Username, RecordedUtc = DateTime.UtcNow,
            Revision = input.Revision + 1, Signed = input.Sign,
            History = input.History.Trim(), Findings = input.Findings.Trim(),
            Assessment = input.Assessment.Trim(), Plan = input.Plan.Trim(),
            AmendmentReason = last?.Signed == true ? input.AmendmentReason!.Trim() : null
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
