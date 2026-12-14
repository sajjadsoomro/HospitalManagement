using HospitalManagement.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace HospitalManagement.Data.DataManagers
{
    public class AppointmentDataManager : IAppointmentDataManager
    {
        private readonly HospitalDbContext _context;

        private readonly Func<UserModel?>? _actor;

        public AppointmentDataManager(HospitalDbContext context, Func<UserModel?>? actor = null)
        {
            _context = context;
            _actor = actor;
        }

        public async Task<List<AppointmentModel?>> GetAllAppointmentsAsync()
        {
            var appointments = await _context.Appointments.AsNoTracking().Include(a => a.Patient).Include(a => a.Doctor).ToListAsync();
            foreach (var appointment in appointments)
                appointment.Status = NormalizeStatus(appointment.Status);
            return appointments.Cast<AppointmentModel?>().ToList();
        }

        public async Task<AppointmentModel?> GetAppointmentByIdAsync(int id)
        {
            var appointment = await _context.Appointments.AsNoTracking().Include(a => a.Patient).Include(a => a.Doctor).FirstOrDefaultAsync(a => a.Id == id);
            if (appointment is not null)
                appointment.Status = NormalizeStatus(appointment.Status);
            return appointment;
        }

        public async Task AddAppointmentAsync(AppointmentModel? appointment)
        {
            if (appointment is null) throw new ArgumentNullException(nameof(appointment));
            if ((await ((IAppointmentDataManager)this).FindConflictsAsync(appointment.AppointmentDateTime, appointment.DoctorId)).Count > 0)
                throw new AppointmentConflictException("The clinician already has an active appointment at that time.");
            if (appointment.Status is not (AppointmentStatus.Scheduled or AppointmentStatus.Pending or AppointmentStatus.WalkIn)
                || appointment.AppointmentDateTime < DateTime.Today)
                throw new InvalidOperationException("Invalid initial appointment.");
            await SaveWithHistoryAsync(null, appointment, null);
        }

        public Task<List<AppointmentModel>> GetPatientVisitsAsync(int patientId) =>
            _context.Appointments.AsNoTracking().Include(a => a.Doctor)
                .Where(a => a.PatientId == patientId)
                .OrderByDescending(a => a.AppointmentDateTime).ToListAsync();

        public Task<List<AppointmentChange>> GetChangesAsync(int id) =>
            _context.AppointmentChanges.AsNoTracking().Where(c => c.AppointmentId == id)
                .OrderByDescending(c => c.Id).ToListAsync();

        private async Task<AppointmentModel> RequiredAsync(int id) =>
            await _context.Appointments.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id)
            ?? throw new KeyNotFoundException();

        public async Task UpdateAppointmentAsync(AppointmentModel? appointment)
        {
            ArgumentNullException.ThrowIfNull(appointment);
            var prior = await RequiredAsync(appointment.Id);
            if (prior.Status.IsFinal() || prior.NeedsReview(DateTime.Today) || prior.PatientId != appointment.PatientId)
                throw new InvalidOperationException("Use the review workflow for historical appointments.");
            if (prior.Status != appointment.Status)
            {
                if (!AppointmentLifecycle.CanTransition(prior.Status, appointment.Status)
                    || appointment.AppointmentDateTime != prior.AppointmentDateTime || appointment.DoctorId != prior.DoctorId
                    || appointment.ReasonForVisit != prior.ReasonForVisit)
                    throw new InvalidOperationException("Invalid status change.");
            }
            else
            {
                if (appointment.AppointmentDateTime < DateTime.Today)
                    throw new InvalidOperationException("Choose today or a future date.");
                if ((await ((IAppointmentDataManager)this).FindConflictsAsync(appointment.AppointmentDateTime, appointment.DoctorId, appointment.Id)).Count > 0)
                    throw new AppointmentConflictException("The clinician already has an active appointment at that time.");
            }
            await SaveWithHistoryAsync(prior, appointment, null);
        }

        public async Task RecordOutcomeAsync(int id, AppointmentStatus expected, AppointmentStatus outcome, string note)
        {
            var visit = await RequiredAsync(id);
            if (visit.Status != expected || !visit.CanRecordOutcome(outcome, note,
                    _actor?.Invoke()?.Role == UserRole.Administrator, DateTime.Today))
                throw new InvalidOperationException("Invalid outcome or stale appointment.");
            var prior = (AppointmentModel)_context.Entry(visit).CurrentValues.ToObject();
            visit.Status = outcome;
            await SaveWithHistoryAsync(prior, visit, note.Trim());
        }

        private async Task SaveWithHistoryAsync(AppointmentModel? prior, AppointmentModel visit, string? note)
        {
            var actor = _actor?.Invoke() ?? throw new UnauthorizedAccessException();
            var oldStatus = prior?.Status;
            var oldTime = prior?.AppointmentDateTime;
            var oldDoctor = prior?.DoctorId;
            var oldReason = prior?.ReasonForVisit;
            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                if (prior is null) _context.Appointments.Add(visit);
                else
                {
                    _context.Attach(prior);
                    _context.Entry(prior).CurrentValues.SetValues(visit);
                }
                await _context.SaveChangesAsync();
                _context.AppointmentChanges.Add(new AppointmentChange
                {
                    AppointmentId = visit.Id, ChangedUtc = DateTime.UtcNow, UserId = actor.Id, Username = actor.Username,
                    PreviousStatus = oldStatus, Status = visit.Status,
                    PreviousTime = oldTime, VisitTime = visit.AppointmentDateTime,
                    PreviousDoctorId = oldDoctor, DoctorId = visit.DoctorId,
                    PreviousReasonForVisit = oldReason, Note = note
                });
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }
            finally { _context.ChangeTracker.Clear(); }
        }

        public Task DeleteAppointmentAsync(int id) =>
            ((IAppointmentDataManager)this).UpdateStatusAsync(id, AppointmentStatus.Cancelled);

        public int GetActiveAppointmentsCount()
        {
            return _context.Appointments.Count(a => a.Status == AppointmentStatus.Active);
        }

        private static AppointmentStatus NormalizeStatus(AppointmentStatus status) =>
            Enum.IsDefined(status) ? status : AppointmentStatus.Pending;
    }
}
