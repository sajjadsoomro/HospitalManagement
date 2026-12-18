using System.ComponentModel.DataAnnotations;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using static HospitalManagement.App.Security.AppPermission;

static class HospitalApi
{
    static bool Valid(object value) => Validator.TryValidateObject(value, new(value), null, true);

    private static object Identity(PatientModel p) => new
    {
        p.Id, p.FirstName, p.LastName, p.MedicalRecordNumber, p.DoctorId, p.PhoneNumber, p.DateOfBirth
    };

    private static object Visit(AppointmentModel a, IAuthorizationService auth) => new
    {
        a.Id, a.AppointmentDateTime, a.Status, a.QueueRank,
        queueNumber = auth.HasPermission(ReadDoctors) ? a.QueueNumber : null,
        reason = auth.HasPermission(ReadPatients) ? a.ReasonForVisit : null,
        review = a.NeedsReview(DateTime.Today), final = a.Status.IsFinal(),
        patientId = auth.HasPermission(ReadPatients) ? a.PatientId : (int?)null,
        doctorId = auth.HasPermission(ReadDoctors) ? a.DoctorId : (int?)null,
        next = Enum.GetValues<AppointmentStatus>().Where(s => AppointmentLifecycle.CanTransitionOn(a, s, DateTime.Today))
    };

    public static void MapHospital(this RouteGroupBuilder api)
    {
        api.MapGet("/clinic/{id:int}", (int id, IEncounterManager encounters) => encounters.ChartAsync(id));
        api.MapPost("/clinic/{id:int}", async (int id, NoteInput input, IEncounterManager encounters) =>
        {
            try { await encounters.SaveAsync(id, input); }
            catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }
            return Results.NoContent();
        });
        api.MapPost("/clinic/{id:int}/{action}", async (int id, string action, IEncounterManager encounters, AppointmentDataManager visits) =>
        {
            var doctor = await encounters.DoctorAsync();
            var visit = await visits.GetAppointmentByIdAsync(id);
            if (visit == null || visit.DoctorId != doctor) return Results.StatusCode(403);
            if (visit.AppointmentDateTime.Date != DateTime.Today ||
                !(action == "start" && DoctorQueue.IsWaiting(visit.Status) ||
                  action == "finish" && visit.Status == AppointmentStatus.InProgress))
                return Results.BadRequest("This visit has changed. Refresh your worklist.");
            visit.Patient = null;
            visit.Doctor = null;
            visit.Status = action == "start" ? AppointmentStatus.InProgress : AppointmentStatus.Completed;
            await visits.UpdateAppointmentAsync(visit);
            return Results.NoContent();
        });
        api.MapGet("/settings", async (IAuthorizationService auth, IQueueSettingsManager settings) =>
        {
            PermissionGuard.Demand(auth, ManageSettings);
            return await settings.ReadAsync();
        });
        api.MapPost("/settings", async (QueueSettings input, IAuthorizationService auth, IQueueSettingsManager settings) =>
        {
            PermissionGuard.Demand(auth, ManageSettings);
            return await settings.SaveAsync(input);
        });

        api.MapGet("/appointments/rules", async (IAuthorizationService auth, IQueueSettingsManager settings, IDoctorDataManager doctors) =>
        {
            PermissionGuard.Demand(auth, ManageAppointments);
            var rules = await settings.ReadAsync();
            return new
            {
                rules.AllowAdvance,
                modes = (await doctors.GetAllDoctorsAsync()).ToDictionary(d => d.Id, d => rules.ForDoctor(d.Id))
            };
        });

        api.MapGet("/queue", async (IAuthorizationService auth, IDoctorDataManager doctors, IAppointmentDataManager appointments) =>
        {
            PermissionGuard.Demand(auth, ViewDashboard);
            var visits = await appointments.GetTodayAsync();
            return new
            {
                day = DateOnly.FromDateTime(DateTime.Today),
                queues = auth.HasPermission(ReadDoctors) ? DoctorQueue.Build(await doctors.GetAllDoctorsAsync(), visits, DateTime.Today) : null,
                visits = visits.Select(a => Visit(a, auth)),
                patients = auth.HasPermission(ReadPatients) ? visits.Select(a => a.Patient).OfType<PatientModel>().DistinctBy(p => p.Id).Select(Identity) : null
            };
        });

        api.MapGet("/workspace", async (ISessionService session, IAuthorizationService auth,
            IPatientDataManager patients, IDoctorDataManager doctors, IAppointmentDataManager appointments,
            IUserAccountService accounts, IQueueSettingsManager settings, IEncounterManager encounters,
            AppointmentDataManager clinicalVisits) =>
        {
            var user = session.CurrentUser!;
            if (user.Role == UserRole.Doctor)
            {
                var doctorId = await encounters.DoctorAsync();
                var doctor = await doctors.GetDoctorByIdAsync(doctorId);
                var mine = await clinicalVisits.DoctorVisitsAsync(doctorId);
                return (object)new
                {
                    user.Username, role = "Doctor", doctorName = doctor?.DoctorName, department = doctor?.Department,
                    appointments = mine.Select(a => Visit(a, auth)),
                    patients = mine.Select(a => a.Patient).OfType<PatientModel>().DistinctBy(p => p.Id)
                        .Select(p => new { p.Id, p.FirstName, p.LastName, p.MedicalRecordNumber, p.DateOfBirth }),
                    statuses = Enum.GetNames<AppointmentStatus>()
                };
            }
            var clinicians = auth.HasPermission(ReadDoctors) ? (await doctors.GetAllDoctorsAsync()).ToList() : null;
            var visits = (await appointments.GetAllAppointmentsAsync()).OfType<AppointmentModel>().ToList();
            return new
            {
                user.Username, role = user.Role.ToString(),
                booking = auth.HasPermission(ManageSettings) ? await settings.ReadAsync() : null,
                permissions = Enum.GetValues<AppPermission>().Where(auth.HasPermission).Select(p => p.ToString()),
                patientCount = auth.HasPermission(ReadPatients) ? await patients.CountAsync() : 0,
                patients = auth.HasPermission(ReadPatients) ? visits.Select(a => a.Patient).OfType<PatientModel>()
                    .DistinctBy(p => p.Id).Select(Identity) : null,
                queues = clinicians == null ? null : DoctorQueue.Build(clinicians, visits, DateTime.Today),
                doctors = clinicians?.Select(d => new
                {
                    d.Id, d.DoctorName, d.Department, d.Specialization, d.PhoneNumber, d.Email, d.Address,
                    d.Schedule, d.IsActive, d.IsAvailable,
                    shifts = DoctorScheduleFormatter.Parse(d.Schedule).Select(s => new
                    {
                        s.Day, start = s.Start.TotalMinutes, end = s.End.TotalMinutes
                    })
                }),
                appointments = visits.OrderBy(a => a.AppointmentDateTime).ThenBy(a => a.Id).Select(a => Visit(a, auth)),
                accounts = auth.HasPermission(AdministerUsers) ? (await accounts.GetAllAsync())
                    .Select(u => new { u.Id, u.Username, u.Role, u.IsActive, u.DoctorId, locked = u.LockedUntilUtc > DateTime.UtcNow }) : null,
                departments = HospitalDepartmentCatalog.Options.Select(d => d.Label),
                roles = Enum.GetNames<UserRole>(), statuses = Enum.GetNames<AppointmentStatus>()
            };
        });

        // Keep names, phone numbers and birth dates out of URLs and access logs.
        api.MapPost("/patients/search", async (Lookup input, IPatientDataManager patients, CancellationToken token) =>
        {
            if (input.Page is < 1 or > 1000000 || input.Term is null || input.Term.Length > 254)
                return Results.BadRequest("Check the search criteria.");
            var matches = await patients.SearchAsync(input.Term, input.BirthDate, input.Page, 10, token);
            return Results.Ok(new { matches.Total, items = matches.Items.Select(Identity) });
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
            return Results.Ok(Identity(p));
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

        api.MapPost("/appointments/times", async (Availability input, IDoctorDataManager doctors,
            IAppointmentDataManager appointments, IAuthorizationService auth) =>
        {
            PermissionGuard.Demand(auth, ManageAppointments);
            var doctor = await doctors.GetDoctorByIdAsync(input.DoctorId);
            if (doctor == null || input.Day.Date == DateTime.MaxValue.Date) return Results.BadRequest();
            var booked = await appointments.BookedTimesAsync(input.DoctorId, input.Day, input.ExcludeId);
            return Results.Ok(DoctorScheduleFormatter.SuggestedTimes(doctor, input.Day, DateTime.Now, booked)
                .Select(t => t.ToString("HH:mm")));
        });

        api.MapPost("/appointments", async (Booking input, IAppointmentDataManager appointments,
            IPatientDataManager patients, IDoctorDataManager doctors, IAuthorizationService auth) =>
        {
            PermissionGuard.Demand(auth, ManageAppointments);
            if (input.Id == 0 && input.Status == AppointmentStatus.WalkIn)
                input = input with { AppointmentDateTime = DateTime.Now };
            var visit = input.Id == 0 ? new AppointmentModel { Status = input.Status }
                : await appointments.GetAppointmentByIdAsync(input.Id);
            if (visit is null || (input.Id != 0 && (visit.Status == AppointmentStatus.WalkIn || visit.NeedsReview(DateTime.Today) || visit.PatientId != input.PatientId)) || visit.Status is not (AppointmentStatus.Scheduled or AppointmentStatus.Pending or AppointmentStatus.WalkIn)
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
                return Results.Ok(new { visit.QueueNumber, visit.TokenAtCheckIn, visit.AppointmentDateTime });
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
            if (visit is null || visit.NeedsReview(DateTime.Today) || (input.DoctorId.HasValue && (input.DoctorId != visit.DoctorId || input.QueueNumber != visit.QueueNumber)) || visit.Status != input.Expected || !AppointmentLifecycle.CanTransitionOn(visit, input.Status, DateTime.Today))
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

    record Availability(int DoctorId, DateTime Day, int? ExcludeId);
    record Lookup(string Term, DateTime? BirthDate, int Page);
    record Booking(int Id, int PatientId, int DoctorId, DateTime AppointmentDateTime, AppointmentStatus Status, string? ReasonForVisit);
    record Transition(int Id, AppointmentStatus Status, AppointmentStatus Expected, int? DoctorId, int? QueueNumber);
    record Outcome(int Id, AppointmentStatus Expected, AppointmentStatus Status, string Note);
    record Account(int Id, string Username, string Password, UserRole Role, int? DoctorId);
    record Activation(bool Active);
}
