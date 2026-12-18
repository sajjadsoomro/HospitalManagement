using HospitalManagement.Data.DataModels;

namespace HospitalManagement.Data.DataManagers
{
    public interface IAppointmentDataManager
    {
        Task<List<AppointmentModel?>> GetAllAppointmentsAsync();
        async Task<List<AppointmentModel>> GetTodayAsync() =>
            (await GetAllAppointmentsAsync()).OfType<AppointmentModel>().Where(a => a.AppointmentDateTime.Date == DateTime.Today).ToList();
        Task<AppointmentModel?> GetAppointmentByIdAsync(int id);
        Task AddAppointmentAsync(AppointmentModel? appointment);
        Task UpdateAppointmentAsync(AppointmentModel? appointment);
        Task DeleteAppointmentAsync(int id);
        int GetActiveAppointmentsCount();
        async Task<List<DateTime>> BookedTimesAsync(int doctorId, DateTime day, int? excludeId)
        {
            return (await GetAllAppointmentsAsync()).OfType<AppointmentModel>()
                .Where(a => a.DoctorId == doctorId && a.Id != excludeId && a.AppointmentDateTime.Date == day.Date && !a.Status.IsFinal())
                .Select(a => a.AppointmentDateTime).ToList();
        }
        Task<List<AppointmentModel>> GetPatientVisitsAsync(int patientId) => throw new NotSupportedException();
        Task<List<AppointmentChange>> GetChangesAsync(int id) => throw new NotSupportedException();
        Task RecordOutcomeAsync(int id, AppointmentStatus expected, AppointmentStatus outcome, string note) =>
            throw new NotSupportedException();

        async Task<IReadOnlyList<AppointmentModel?>> FindConflictsAsync(DateTime appointmentDateTime, int doctorId, int? excludeId = null)
        {
            var appointments = await GetAllAppointmentsAsync();
            return appointments.Where(a => a is not null && a.Id != excludeId && a.DoctorId == doctorId
                && a.AppointmentDateTime == appointmentDateTime
                && a.Status is not AppointmentStatus.Cancelled and not AppointmentStatus.NoShow and not AppointmentStatus.Completed).ToList();
        }

        async Task UpdateStatusAsync(int id, AppointmentStatus status)
        {
            var appointment = await GetAppointmentByIdAsync(id) ?? throw new KeyNotFoundException($"Appointment {id} was not found.");
            if (!AppointmentLifecycle.CanTransition(appointment.Status, status))
                throw new InvalidOperationException($"An appointment cannot move from {appointment.Status} to {status}.");
            appointment.Status = status;
            await UpdateAppointmentAsync(appointment);
        }
    }
}
