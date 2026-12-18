using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.Security;

internal static class PermissionGuard
{
    public static void Demand(IAuthorizationService authorization, AppPermission permission)
    {
        if (!authorization.HasPermission(permission))
            throw new UnauthorizedAccessException($"Permission '{permission}' is required.");
    }
}

public sealed class AuthorizedPatientDataManager : IPatientDataManager
{
    private readonly PatientDataManager _inner; private readonly IAuthorizationService _authorization;
    public AuthorizedPatientDataManager(PatientDataManager inner, IAuthorizationService authorization) { _inner = inner; _authorization = authorization; }
    public Task<PatientPage> SearchAsync(string term, DateTime? birthDate, int page, int size, CancellationToken token = default)
    {
        PermissionGuard.Demand(_authorization, AppPermission.ReadPatients);
        return _inner.SearchAsync(term, birthDate, page, size, token);
    }
    public Task<int> CountAsync()
    {
        PermissionGuard.Demand(_authorization, AppPermission.ReadPatients);
        return _inner.CountAsync();
    }
    public Task<IEnumerable<PatientModel>> GetAllPatientsAsync() { PermissionGuard.Demand(_authorization, AppPermission.ReadPatients); return _inner.GetAllPatientsAsync(); }
    public Task<PatientModel?> GetPatientByIdAsync(int id) { PermissionGuard.Demand(_authorization, AppPermission.ReadPatients); return _inner.GetPatientByIdAsync(id); }
    public Task<IEnumerable<PatientModel>> FindPotentialDuplicatesAsync(PatientModel patient) { PermissionGuard.Demand(_authorization, AppPermission.ReadPatients); return _inner.FindPotentialDuplicatesAsync(patient); }
    public Task AddPatientAsync(PatientModel patient) { PermissionGuard.Demand(_authorization, AppPermission.ManagePatients); return _inner.AddPatientAsync(patient); }
    public Task UpdatePatientAsync(PatientModel patient) { PermissionGuard.Demand(_authorization, AppPermission.ManagePatients); return _inner.UpdatePatientAsync(patient); }
    public Task DeletePatientAsync(int id) { PermissionGuard.Demand(_authorization, AppPermission.ManagePatients); return _inner.DeletePatientAsync(id); }
}

public sealed class AuthorizedDoctorDataManager : IDoctorDataManager
{
    private readonly DoctorDataManager _inner; private readonly IAuthorizationService _authorization;
    public AuthorizedDoctorDataManager(DoctorDataManager inner, IAuthorizationService authorization) { _inner = inner; _authorization = authorization; }
    public Task<IEnumerable<DoctorModel>> GetAllDoctorsAsync() { PermissionGuard.Demand(_authorization, AppPermission.ReadDoctors); return _inner.GetAllDoctorsAsync(); }
    public Task<DoctorModel?> GetDoctorByIdAsync(int id) { PermissionGuard.Demand(_authorization, AppPermission.ReadDoctors); return _inner.GetDoctorByIdAsync(id); }
    public Task AddDoctorAsync(DoctorModel doctor) { PermissionGuard.Demand(_authorization, AppPermission.ManageDoctors); return _inner.AddDoctorAsync(doctor); }
    public Task UpdateDoctorAsync(DoctorModel doctor) { PermissionGuard.Demand(_authorization, AppPermission.ManageDoctors); return _inner.UpdateDoctorAsync(doctor); }
    public Task DeleteDoctorAsync(int id) { PermissionGuard.Demand(_authorization, AppPermission.ManageDoctors); return _inner.DeleteDoctorAsync(id); }
}

public sealed class AuthorizedAppointmentDataManager : IAppointmentDataManager
{
    private readonly AppointmentDataManager _inner; private readonly IAuthorizationService _authorization;
    public AuthorizedAppointmentDataManager(AppointmentDataManager inner, IAuthorizationService authorization) { _inner = inner; _authorization = authorization; }
    public Task<List<AppointmentModel>> GetPatientVisitsAsync(int patientId)
    {
        PermissionGuard.Demand(_authorization, AppPermission.ReadPatients);
        PermissionGuard.Demand(_authorization, AppPermission.ReadAppointments);
        return _inner.GetPatientVisitsAsync(patientId);
    }
    private AppointmentModel? VisibleVisit(AppointmentModel? visit)
    {
        if (visit is null) return null;
        if (!_authorization.HasPermission(AppPermission.ReadPatients))
        {
            visit.Patient = null;
            visit.PatientId = 0;
            visit.ReasonForVisit = null;
        }
        if (!_authorization.HasPermission(AppPermission.ReadDoctors))
        {
            visit.Doctor = null;
            visit.DoctorId = 0;
            visit.QueueNumber = null;
        }
        return visit;
    }
    public async Task<List<AppointmentModel?>> GetAllAppointmentsAsync()
    {
        PermissionGuard.Demand(_authorization, AppPermission.ReadAppointments);
        return (await _inner.GetAllAppointmentsAsync()).Select(VisibleVisit).ToList();
    }
    public async Task<List<AppointmentModel>> GetTodayAsync()
    {
        PermissionGuard.Demand(_authorization, AppPermission.ReadAppointments);
        return (await _inner.GetTodayAsync()).Select(VisibleVisit).OfType<AppointmentModel>().ToList();
    }
    public async Task<AppointmentModel?> GetAppointmentByIdAsync(int id)
    {
        PermissionGuard.Demand(_authorization, AppPermission.ReadAppointments);
        return VisibleVisit(await _inner.GetAppointmentByIdAsync(id));
    }
    public Task AddAppointmentAsync(AppointmentModel? appointment) { PermissionGuard.Demand(_authorization, AppPermission.ManageAppointments); return _inner.AddAppointmentAsync(appointment); }
    public Task UpdateAppointmentAsync(AppointmentModel? appointment) { PermissionGuard.Demand(_authorization, AppPermission.ManageAppointments); return _inner.UpdateAppointmentAsync(appointment); }
    public Task DeleteAppointmentAsync(int id) { PermissionGuard.Demand(_authorization, AppPermission.ManageAppointments); return _inner.DeleteAppointmentAsync(id); }
    public Task<List<AppointmentChange>> GetChangesAsync(int id)
    {
        PermissionGuard.Demand(_authorization, AppPermission.ReadPatients);
        PermissionGuard.Demand(_authorization, AppPermission.ReadAppointments);
        return _inner.GetChangesAsync(id);
    }
    public Task RecordOutcomeAsync(int id, AppointmentStatus expected, AppointmentStatus outcome, string note)
    {
        PermissionGuard.Demand(_authorization, AppPermission.ManageAppointments);
        return _inner.RecordOutcomeAsync(id, expected, outcome, note);
    }
    public Task<List<DateTime>> BookedTimesAsync(int doctorId, DateTime day, int? excludeId)
    {
        PermissionGuard.Demand(_authorization, AppPermission.ManageAppointments);
        return _inner.BookedTimesAsync(doctorId, day, excludeId);
    }
    public int GetActiveAppointmentsCount() { PermissionGuard.Demand(_authorization, AppPermission.ReadAppointments); return _inner.GetActiveAppointmentsCount(); }
}
