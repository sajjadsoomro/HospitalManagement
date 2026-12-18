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
            await AttachTicketsAsync(appointments, DateTime.Today);
            return appointments.Cast<AppointmentModel?>().ToList();
        }

        public async Task<List<AppointmentModel>> DoctorVisitsAsync(int doctorId)
        {
            var today = DateTime.Today;
            var tomorrow = today.AddDays(1);
            var visits = await _context.Appointments.AsNoTracking().Include(a => a.Patient)
                .Where(a => a.DoctorId == doctorId &&
                    (a.Status == AppointmentStatus.Completed || a.Status == AppointmentStatus.InProgress ||
                    (a.AppointmentDateTime >= today && a.AppointmentDateTime < tomorrow &&
                     a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow)))
                .OrderByDescending(a => a.AppointmentDateTime).ThenBy(a => a.Id).ToListAsync();
            await AttachTicketsAsync(visits, today);
            return visits;
        }

        public async Task<List<AppointmentModel>> GetTodayAsync()
        {
            var today = DateTime.Today;
            var tomorrow = today.AddDays(1);
            var visits = await _context.Appointments.AsNoTracking()
                .Where(a => a.AppointmentDateTime >= today && a.AppointmentDateTime < tomorrow)
                .Include(a => a.Patient).Include(a => a.Doctor).OrderBy(a => a.AppointmentDateTime).ThenBy(a => a.Id).ToListAsync();
            await AttachTicketsAsync(visits, today);
            return visits;
        }

        // Both applications share this short transaction lock. No lock is held while a visit is in progress.
        private async Task IssueTicketsAsync(DateTime today, QueueSettings settings)
        {
            var tomorrow = today.AddDays(1);
            var day = DateOnly.FromDateTime(today);
            var shared = settings.SharedNumbers;
            var arrival = settings.Order == ServingOrder.Arrival;
            await _context.Database.ExecuteSqlInterpolatedAsync($"""
                WITH Missing AS (
                    SELECT a.Id, a.DoctorId,
                        ROW_NUMBER() OVER (PARTITION BY CASE WHEN {shared} = 1 THEN 0 ELSE a.DoctorId END
                            ORDER BY a.AppointmentDateTime, a.Id) AS Position
                    FROM Appointments a
                    WHERE a.AppointmentDateTime >= {today} AND a.AppointmentDateTime < {tomorrow}
                      AND ({arrival} = 0 OR a.Status IN (2,6,7,9))
                      AND NOT EXISTS (SELECT 1 FROM QueueTickets t
                        WHERE t.Day = {day} AND t.DoctorId = a.DoctorId AND t.AppointmentId = a.Id)
                )
                INSERT INTO QueueTickets (Day, DoctorId, Number, AppointmentId)
                SELECT {day}, m.DoctorId, COALESCE(lastTicket.Highest, {settings.FirstNumber - 1}) + m.Position, m.Id
                FROM Missing m OUTER APPLY (
                    SELECT MAX(t.Number) AS Highest FROM QueueTickets t
                    WHERE t.Day = {day} AND ({shared} = 1 OR t.DoctorId = m.DoctorId)
                ) lastTicket;
                """);
        }

        private async Task AttachTicketsAsync(IEnumerable<AppointmentModel> visits, DateTime today)
        {
            var current = visits.Where(v => v.AppointmentDateTime.Date == today).ToList();
            if (current.Count == 0) return;
            var day = DateOnly.FromDateTime(today);
            var settings = await QueueSettingsManager.CurrentAsync(_context);
            var query = _context.QueueTickets.AsNoTracking().Where(t => t.Day == day);
            var tickets = await query.ToDictionaryAsync(t => (t.DoctorId, t.AppointmentId), t => t.Number);
            // The first read after midnight also covers appointments booked on earlier days.
            if (current.Any(v => !tickets.ContainsKey((v.DoctorId, v.Id)) &&
                (settings.Order != ServingOrder.Arrival || DoctorQueue.IsWaiting(v.Status) || v.Status == AppointmentStatus.InProgress)))
            {
                await using var tx = await _context.Database.BeginTransactionAsync();
                await QueueSettingsManager.LockAsync(_context);
                settings = await QueueSettingsManager.CurrentAsync(_context);
                await IssueTicketsAsync(today, settings);
                await tx.CommitAsync();
                tickets = await query.ToDictionaryAsync(t => (t.DoctorId, t.AppointmentId), t => t.Number);
            }
            foreach (var visit in current)
                if (tickets.TryGetValue((visit.DoctorId, visit.Id), out var number)) visit.QueueNumber = number;

            if (settings.Order == ServingOrder.Ticket) return;
            var ids = current.Where(v => DoctorQueue.IsWaiting(v.Status)).Select(v => v.Id).ToArray();
            var arrivals = await _context.AppointmentChanges.AsNoTracking()
                .Where(c => ids.Contains(c.AppointmentId) &&
                    (c.Status == AppointmentStatus.CheckedIn || c.Status == AppointmentStatus.WalkIn || c.Status == AppointmentStatus.Active))
                .GroupBy(c => c.AppointmentId).Select(g => new { Id = g.Key, Sequence = g.Min(c => c.Id) })
                .ToDictionaryAsync(c => c.Id, c => c.Sequence);
            var rank = 0;
            foreach (var visit in current.Where(v => DoctorQueue.IsWaiting(v.Status))
                .OrderBy(v => settings.Order == ServingOrder.ScheduledFirst && v.Status == AppointmentStatus.WalkIn)
                .ThenBy(v => settings.Order == ServingOrder.Arrival ? arrivals.GetValueOrDefault(v.Id) : 0)
                .ThenBy(v => v.AppointmentDateTime).ThenBy(v => v.Id))
                visit.QueueRank = ++rank;
            foreach (var visit in current.Where(v => v.Status is AppointmentStatus.Pending or AppointmentStatus.Scheduled))
                visit.QueueRank = int.MaxValue;
        }

        public async Task<AppointmentModel?> GetAppointmentByIdAsync(int id)
        {
            var appointment = await _context.Appointments.AsNoTracking().Include(a => a.Patient).Include(a => a.Doctor).FirstOrDefaultAsync(a => a.Id == id);
            if (appointment is not null)
            {
                appointment.Status = NormalizeStatus(appointment.Status);
                await AttachTicketsAsync([appointment], DateTime.Today);
            }
            return appointment;
        }

        public async Task AddAppointmentAsync(AppointmentModel? appointment)
        {
            if (appointment is null) throw new ArgumentNullException(nameof(appointment));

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
                if (!AppointmentLifecycle.CanTransitionOn(prior, appointment.Status, DateTime.Today)
                    || appointment.AppointmentDateTime != prior.AppointmentDateTime || appointment.DoctorId != prior.DoctorId
                    || appointment.ReasonForVisit != prior.ReasonForVisit)
                    throw new InvalidOperationException("Invalid status change.");
            }
            else
            {
                if (appointment.AppointmentDateTime < DateTime.Today)
                    throw new InvalidOperationException("Choose today or a future date.");
                if ((DoctorQueue.IsWaiting(prior.Status) || prior.Status == AppointmentStatus.InProgress)
                    && (prior.DoctorId != appointment.DoctorId || prior.AppointmentDateTime != appointment.AppointmentDateTime))
                    throw new QueueConflictException("An arrived visit cannot be rescheduled.");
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
                var today = DateTime.Today;
                var tomorrow = today.AddDays(1);
                await QueueSettingsManager.LockAsync(_context);
                if (prior?.Status == AppointmentStatus.Scheduled && visit.Status == AppointmentStatus.CheckedIn &&
                    prior.AppointmentDateTime < DateTime.Now)
                    throw new QueueConflictException("The scheduled time has passed. Refresh the visit before continuing.");
                var settings = await QueueSettingsManager.CurrentAsync(_context);
                if (prior == null || (prior.Status == visit.Status &&
                    (prior.DoctorId != visit.DoctorId || prior.AppointmentDateTime != visit.AppointmentDateTime)))
                {
                    settings.CheckBooking(visit, DateTime.Now);
                    var doctor = await _context.Doctors.AsNoTracking().SingleOrDefaultAsync(d => d.Id == visit.DoctorId);
                    if (doctor?.IsAvailableAt(visit.AppointmentDateTime) != true)
                        throw new QueueConflictException("The doctor is unavailable during this visit. Check working hours.");
                }
                if (visit.Status == AppointmentStatus.WalkIn && visit.AppointmentDateTime.Date != today)
                    throw new QueueConflictException("Walk-ins must be for today.");
                if (visit.Status == AppointmentStatus.InProgress && await _context.Appointments.AnyAsync(a =>
                    a.DoctorId == visit.DoctorId && a.Id != visit.Id && a.Status == AppointmentStatus.InProgress &&
                    a.AppointmentDateTime >= today && a.AppointmentDateTime < tomorrow))
                    throw new QueueConflictException("This doctor is already seeing a patient. Complete that visit before starting another.");
                if (visit.Status != AppointmentStatus.WalkIn && (prior == null || prior.Status == visit.Status) && await _context.Appointments.AnyAsync(a =>
                    a.Id != visit.Id && a.DoctorId == visit.DoctorId && a.AppointmentDateTime == visit.AppointmentDateTime &&
                    a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.Completed && a.Status != AppointmentStatus.NoShow))
                    throw new AppointmentConflictException("The clinician already has an active appointment at that time.");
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
                visit.QueueNumber = null;
                visit.TokenAtCheckIn = settings.Order == ServingOrder.Arrival;
                if (visit.AppointmentDateTime.Date == today)
                {
                    await IssueTicketsAsync(today, settings);
                    var day = DateOnly.FromDateTime(today);
                    visit.QueueNumber = await _context.QueueTickets.Where(t =>
                        t.Day == day && t.DoctorId == visit.DoctorId && t.AppointmentId == visit.Id)
                        .Select(t => (int?)t.Number).SingleOrDefaultAsync();
                }
                await tx.CommitAsync();
            }
            finally { _context.ChangeTracker.Clear(); }
        }

        public Task DeleteAppointmentAsync(int id) =>
            ((IAppointmentDataManager)this).UpdateStatusAsync(id, AppointmentStatus.Cancelled);

        public Task<List<DateTime>> BookedTimesAsync(int doctorId, DateTime day, int? excludeId)
        {
            var start = day.Date;
            var end = start.AddDays(1);
            return _context.Appointments.AsNoTracking().Where(a => a.DoctorId == doctorId && a.Id != excludeId
                && a.AppointmentDateTime >= start && a.AppointmentDateTime < end
                && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow && a.Status != AppointmentStatus.Completed)
                .Select(a => a.AppointmentDateTime).ToListAsync();
        }

        public int GetActiveAppointmentsCount()
        {
            return _context.Appointments.Count(a => a.Status == AppointmentStatus.Active);
        }

        private static AppointmentStatus NormalizeStatus(AppointmentStatus status) =>
            Enum.IsDefined(status) ? status : AppointmentStatus.Pending;
    }
}
