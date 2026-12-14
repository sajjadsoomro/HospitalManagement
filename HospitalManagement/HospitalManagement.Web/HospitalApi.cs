using System.ComponentModel.DataAnnotations;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using static HospitalManagement.App.Security.AppPermission;

static class HospitalApi
{
    static bool Valid(object value) => Validator.TryValidateObject(value, new(value), null, true);

    public static void MapHospital(this RouteGroupBuilder api)
    {
        api.MapGet("/workspace", async (ISessionService session, IAuthorizationService auth,
            IPatientDataManager patients, IDoctorDataManager doctors, IAppointmentDataManager appointments,
            IUserAccountService accounts) =>
        {
            var user = session.CurrentUser!;
            return new
            {
                user.Username, role = user.Role.ToString(),
                permissions = Enum.GetValues<AppPermission>().Where(auth.HasPermission).Select(p => p.ToString()),
                patients = auth.HasPermission(ReadPatients) ? (await patients.GetAllPatientsAsync())
                    .Select(p => new { p.Id, p.FirstName, p.LastName, p.MedicalRecordNumber, p.DoctorId, p.PhoneNumber, p.DateOfBirth }) : null,
                doctors = auth.HasPermission(ReadDoctors) ? (await doctors.GetAllDoctorsAsync()).Select(d => new
                {
                    d.Id, d.DoctorName, d.Department, d.Specialization, d.PhoneNumber, d.Email, d.Address,
                    d.Schedule, d.IsActive, d.IsAvailable,
                    shifts = DoctorScheduleFormatter.Parse(d.Schedule).Select(s => new
                    {
                        s.Day, start = s.Start.TotalMinutes, end = s.End.TotalMinutes
                    })
                }) : null,
                appointments = (await appointments.GetAllAppointmentsAsync()).OfType<AppointmentModel>()
                    .OrderBy(a => a.AppointmentDateTime).Select(a => new
                    {
                        a.Id, a.AppointmentDateTime, a.Status,
                        reason = auth.HasPermission(ReadPatients) ? a.ReasonForVisit : null,
                        review = a.NeedsReview(DateTime.Today), final = a.Status.IsFinal(),
                        patientId = auth.HasPermission(ReadPatients) ? a.PatientId : (int?)null,
                        doctorId = auth.HasPermission(ReadDoctors) ? a.DoctorId : (int?)null,
                        next = Enum.GetValues<AppointmentStatus>().Where(s => AppointmentLifecycle.CanTransition(a.Status, s))
                    }),
                accounts = auth.HasPermission(AdministerUsers) ? (await accounts.GetAllAsync())
                    .Select(u => new { u.Id, u.Username, u.Role, u.IsActive, u.DoctorId, locked = u.LockedUntilUtc > DateTime.UtcNow }) : null,
                departments = HospitalDepartmentCatalog.Options.Select(d => d.Label),
                roles = Enum.GetNames<UserRole>(), statuses = Enum.GetNames<AppointmentStatus>()
            };
        });

        api.MapGet("/patients/{id:int}", async (int id, IPatientDataManager patients) =>
            await patients.GetPatientByIdAsync(id) is { } p ? Results.Ok(p) : Results.NotFound());

        api.MapPost("/patients", async (PatientModel p, IPatientDataManager patients, IDoctorDataManager doctors,
            IAuthorizationService auth) =>
        {
            PermissionGuard.Demand(auth, ManagePatients);
            var original = p.Id == 0 ? null : await patients.GetPatientByIdAsync(p.Id);
            if (p.Id != 0 && original is null) return Results.NotFound();
            p.Doctor = null;
            p.Appointments = [];
            p.MedicalRecordNumber = original?.MedicalRecordNumber ?? $"MRN-{DateTime.UtcNow:yyyy}-{Guid.NewGuid():N}"[..30].ToUpperInvariant();
            p.ConsentCapturedUtc = original?.ConsentCapturedUtc ?? DateTime.UtcNow;
            if (!Valid(p) || !Enum.IsDefined(p.Gender) || !p.ConsentToTreatment ||
                p.DateOfBirth > DateTime.Today || p.DateOfBirth < DateTime.Today.AddYears(-125))
                return Results.BadRequest("Check the patient details, birth date and consent.");
            if (p.DoctorId is int id && id != original?.DoctorId && await doctors.GetDoctorByIdAsync(id) is not { IsActive: true })
                return Results.BadRequest("Select an active doctor.");
            if ((await patients.FindPotentialDuplicatesAsync(p)).Any())
                return Results.BadRequest("A patient already matches this name and birth date or phone number.");
            if (original is null) await patients.AddPatientAsync(p);
            else await patients.UpdatePatientAsync(p);
            return Results.NoContent();
        });

        api.MapPost("/doctors", async (DoctorModel d, IDoctorDataManager doctors) =>
        {
            var slots = DoctorScheduleFormatter.Parse(d.Schedule);
            if (!Valid(d) || !HospitalDepartmentCatalog.IsKnown(d.Department) || slots.Count == 0 ||
                slots.Any(s => s.Start >= s.End) || d.Schedule.Split(';').Any(part => DoctorScheduleFormatter.Parse(part).Count == 0))
                return Results.BadRequest("Check the department and working hours. Use Mon-Fri 08:00-17:00.");
            if (d.Id == 0) await doctors.AddDoctorAsync(d);
            else await doctors.UpdateDoctorAsync(d);
            return Results.NoContent();
        });

        api.MapPost("/appointments", async (Booking input, IAppointmentDataManager appointments,
            IPatientDataManager patients, IDoctorDataManager doctors, IAuthorizationService auth) =>
        {
            PermissionGuard.Demand(auth, ManageAppointments);
            var visit = input.Id == 0 ? new AppointmentModel { Status = input.Status }
                : await appointments.GetAppointmentByIdAsync(input.Id);
            if (visit is null || (input.Id != 0 && (visit.NeedsReview(DateTime.Today) || visit.PatientId != input.PatientId)) || visit.Status is not (AppointmentStatus.Scheduled or AppointmentStatus.Pending or AppointmentStatus.WalkIn)
                || (input.AppointmentDateTime < DateTime.Now && visit.Status != AppointmentStatus.WalkIn)
                || input.AppointmentDateTime == default ||
                await patients.GetPatientByIdAsync(input.PatientId) is null)
                return Results.BadRequest("Check the date, patient and available doctor.");
            var doctor = await doctors.GetDoctorByIdAsync(input.DoctorId);
            if (doctor?.IsAvailableAt(input.AppointmentDateTime) != true)
                return Results.BadRequest("The doctor is unavailable at this time. Check their working hours.");
            visit.Patient = null;
            visit.Doctor = null;
            visit.PatientId = input.PatientId;
            visit.DoctorId = input.DoctorId;
            visit.AppointmentDateTime = input.AppointmentDateTime;
            if (visit.Id == 0) visit.ReasonForVisit = input.ReasonForVisit;
            try
            {
                if (visit.Id == 0) await appointments.AddAppointmentAsync(visit);
                else await appointments.UpdateAppointmentAsync(visit);
                return Results.NoContent();
            }
            catch (AppointmentConflictException) { return Results.BadRequest("That time is already booked for this doctor."); }
        });

        api.MapGet("/appointments/{id:int}/changes", (int id, IAppointmentDataManager appointments) =>
            appointments.GetChangesAsync(id));

        api.MapPost("/outcome", async (Outcome input, IAppointmentDataManager appointments) =>
        {
            try
            {
                await appointments.RecordOutcomeAsync(input.Id, input.Expected, input.Status, input.Note);
                return Results.NoContent();
            }
            catch (InvalidOperationException) { return Results.BadRequest("Check the outcome and reason or refresh the appointment."); }
        });

        api.MapPost("/status", async (Transition input, IAppointmentDataManager appointments) =>
        {
            var visit = await appointments.GetAppointmentByIdAsync(input.Id);
            if (visit is null || visit.NeedsReview(DateTime.Today) || visit.Status != input.Expected || !AppointmentLifecycle.CanTransition(visit.Status, input.Status))
                return Results.BadRequest("This status change is unavailable. Refresh the list.");
            visit.Patient = null;
            visit.Doctor = null;
            visit.Status = input.Status;
            await appointments.UpdateAppointmentAsync(visit);
            return Results.NoContent();
        });

        api.MapPost("/accounts", async (Account input, IUserAccountService accounts) =>
        {
            if (!Enum.IsDefined(input.Role)) return Results.BadRequest("Select a role.");
            try
            {
                if (input.Id == 0) await accounts.CreateAsync(input.Username, input.Password, input.Role, input.DoctorId);
                else await accounts.UpdateAsync(input.Id, input.Username, input.Password, input.Role, input.DoctorId);
                return Results.NoContent();
            }
            catch (ArgumentException) { return Results.BadRequest("Check the username, password length and doctor link."); }
            catch (InvalidOperationException) { return Results.BadRequest("Check for a duplicate username or a change to your own administrator role."); }
        });
        api.MapPost("/accounts/{id:int}/unlock", (int id, IUserAccountService accounts) => accounts.UnlockAsync(id));
        api.MapPost("/accounts/{id:int}/active", (int id, Activation input, IUserAccountService accounts) =>
            accounts.SetActiveAsync(id, input.Active));
    }

    record Booking(int Id, int PatientId, int DoctorId, DateTime AppointmentDateTime, AppointmentStatus Status, string? ReasonForVisit);
    record Transition(int Id, AppointmentStatus Status, AppointmentStatus Expected);
    record Outcome(int Id, AppointmentStatus Expected, AppointmentStatus Status, string Note);
    record Account(int Id, string Username, string Password, UserRole Role, int? DoctorId);
    record Activation(bool Active);
}
