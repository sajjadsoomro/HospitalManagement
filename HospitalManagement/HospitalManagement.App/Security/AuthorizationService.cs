using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.Security;

public enum AppPermission
{
    ViewDashboard,
    ReadPatients,
    ManagePatients,
    ReadDoctors,
    ManageDoctors,
    ReadAppointments,
    ManageAppointments,
    AdministerUsers,
    ManageSettings
}

public interface IAuthorizationService
{
    bool HasPermission(AppPermission permission);
}

public sealed class AuthorizationService : IAuthorizationService
{
    private readonly ISessionService _session;

    public AuthorizationService(ISessionService session) => _session = session;

    public bool HasPermission(AppPermission permission)
    {
        var role = _session.CurrentUser?.Role;
        if (role == UserRole.Administrator)
        {
            return true;
        }

        return role switch
        {
            UserRole.Receptionist => permission is AppPermission.ViewDashboard or AppPermission.ReadPatients
                or AppPermission.ManagePatients or AppPermission.ReadDoctors or AppPermission.ReadAppointments or AppPermission.ManageAppointments,
            UserRole.Doctor => permission is AppPermission.ViewDashboard or AppPermission.ReadPatients
                or AppPermission.ReadDoctors or AppPermission.ReadAppointments,
            UserRole.Nurse => permission is AppPermission.ViewDashboard or AppPermission.ReadPatients
                or AppPermission.ReadDoctors or AppPermission.ReadAppointments,
            UserRole.Staff => permission is AppPermission.ViewDashboard or AppPermission.ReadAppointments,
            _ => false
        };
    }
}
