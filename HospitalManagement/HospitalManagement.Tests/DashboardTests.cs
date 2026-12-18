using HospitalManagement.App.Security;
using HospitalManagement.App.ViewModels;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using Xunit;

namespace HospitalManagement.Tests;

public sealed class DashboardTests
{
    [Theory]
    [InlineData(UserRole.Administrator, true)]
    [InlineData(UserRole.Receptionist, true)]
    [InlineData(UserRole.Doctor, false)]
    [InlineData(UserRole.Staff, false)]
    public void BookingShortcutRespectsPermissions(UserRole role, bool allowed)
    {
        using var session = new SessionService();
        session.Start(new UserModel { Role = role });
        var dashboard = new DashboardViewModel(new FakeAppointments(), new FakePatients(0),
            new FakeDoctors(0, 0), new AuthorizationService(session));
        var requested = false;
        dashboard.AppointmentRequested += () => requested = true;
        Assert.Equal(allowed, dashboard.CanBookAppointment);
        Assert.Equal(allowed, dashboard.NewAppointmentCommand.CanExecute(null));
        dashboard.NewAppointmentCommand.Execute(null);
        Assert.Equal(allowed, requested);
    }

    [Fact]
    public async Task Refresh_CalculatesLiveOperationalMetrics()
    {
        var today = DateTime.Today;
        var appointments = new FakeAppointments(
            Appointment(1, today.AddHours(8), AppointmentStatus.Scheduled),
            Appointment(2, today.AddHours(9), AppointmentStatus.CheckedIn),
            Appointment(3, today.AddHours(10), AppointmentStatus.WalkIn),
            Appointment(4, today.AddHours(11), AppointmentStatus.InProgress),
            Appointment(5, today.AddHours(12), AppointmentStatus.Completed),
            Appointment(6, today.AddHours(13), AppointmentStatus.Cancelled),
            Appointment(7, today.AddHours(14), AppointmentStatus.NoShow),
            Appointment(8, today.AddDays(2).AddHours(9), AppointmentStatus.Scheduled));
        var patients = new FakePatients(3);
        var doctors = new FakeDoctors(2, 1);
        var viewModel = new DashboardViewModel(appointments, patients, doctors, new DashboardAuthorization(true, true));

        await viewModel.RefreshAsync();

        Assert.Equal(7, viewModel.TodayAppointments);
        Assert.Equal(2, viewModel.WaitingNow);
        Assert.Equal(1, viewModel.InProgressNow);
        Assert.Equal(1, viewModel.CompletedToday);
        Assert.Equal(1, viewModel.CancelledToday);
        Assert.Equal(1, viewModel.NoShowsToday);
        Assert.Equal("3", viewModel.PatientTotalDisplay);
        Assert.Equal("2", viewModel.ClinicianTotalDisplay);
        Assert.Equal(2, viewModel.Queues.Count);
        Assert.Equal(2, viewModel.Queues.Single(q => q.DoctorId == 1).Waiting);
        Assert.Equal(0, viewModel.Queues.Single(q => q.DoctorId == 2).Total);
    }

    [Fact]
    public async Task Refresh_DoesNotReadRestrictedPatientOrClinicianData()
    {
        var patients = new FakePatients(3) { ThrowIfRead = true };
        var doctors = new FakeDoctors(2, 1) { ThrowIfRead = true };
        var viewModel = new DashboardViewModel(new FakeAppointments(), patients, doctors, new DashboardAuthorization(false, false));

        await viewModel.RefreshAsync();

        Assert.Equal("Restricted", viewModel.PatientTotalDisplay);
        Assert.Equal("Restricted", viewModel.ClinicianTotalDisplay);
        Assert.False(patients.WasRead);
        Assert.False(doctors.WasRead);
        Assert.Empty(viewModel.Queues);
    }

    [Fact]
    public void QueuesUseTicketOrderAndOnlyTodaysArrivals()
    {
        var today = DateTime.Today;
        var scheduled = Appointment(1, today, AppointmentStatus.Scheduled);
        var serving = Appointment(2, today, AppointmentStatus.InProgress);
        var walkIn = Appointment(3, today, AppointmentStatus.WalkIn);
        var waiting = Appointment(4, today, AppointmentStatus.CheckedIn);
        var future = Appointment(5, today.AddDays(1), AppointmentStatus.Scheduled);
        scheduled.QueueNumber = 1;
        serving.QueueNumber = 2;
        walkIn.QueueNumber = 4;
        waiting.QueueNumber = 3;
        var row = Assert.Single(DoctorQueue.Build([new DoctorModel { Id = 1 }],
            [scheduled, serving, walkIn, waiting, future], today));
        Assert.Equal("#002", row.Serving);
        Assert.Equal("#003", row.Next);
        Assert.Equal(2, row.Waiting);
        Assert.Equal(4, row.Total);
        Assert.False(AppointmentLifecycle.CanTransitionOn(future, AppointmentStatus.CheckedIn, today));
    }

    [Fact]
    public async Task SchedulePrioritizesCurrentVisitsThenTicketsThenFinalOutcomes()
    {
        var today = DateTime.Today;
        var completed = Appointment(1, today.AddHours(8), AppointmentStatus.Completed);
        var scheduled = Appointment(2, today.AddHours(9), AppointmentStatus.Scheduled);
        var waiting = Appointment(3, today.AddHours(10), AppointmentStatus.CheckedIn);
        var serving = Appointment(4, today.AddHours(11), AppointmentStatus.InProgress);
        var otherDoctor = Appointment(5, today.AddHours(12), AppointmentStatus.Scheduled);
        otherDoctor.DoctorId = 2;
        completed.QueueNumber = 1;
        scheduled.QueueNumber = 10;
        waiting.QueueNumber = otherDoctor.QueueNumber = 2;
        serving.QueueNumber = 3;
        var dashboard = new DashboardViewModel(
            new FakeAppointments(completed, scheduled, otherDoctor, waiting, serving),
            new FakePatients(1), new FakeDoctors(2, 0), new DashboardAuthorization(true, true));

        Assert.Equal(new[] { 4, 3, 5, 2, 1 }, dashboard.TodaySchedule.Select(a => a.Id));
        serving.Status = AppointmentStatus.Completed;
        await dashboard.RefreshQueuesAsync();
        Assert.Equal(new[] { 3, 5, 2, 1, 4 }, dashboard.TodaySchedule.Select(a => a.Id));
    }

    private static AppointmentModel Appointment(int id, DateTime date, AppointmentStatus status) => new()
    {
        Id = id, AppointmentDateTime = date, Status = status, DoctorId = 1, PatientId = 1,
        Doctor = new DoctorModel { Id = 1, DoctorName = "Dr. Test" },
        Patient = new PatientModel { Id = 1, FirstName = "Demo", LastName = "Patient", MedicalRecordNumber = "MRN-1" }
    };

    private sealed class DashboardAuthorization(bool readPatients, bool readDoctors) : IAuthorizationService
    {
        public bool HasPermission(AppPermission permission) => permission switch
        {
            AppPermission.ReadPatients => readPatients,
            AppPermission.ReadDoctors => readDoctors,
            _ => true
        };
    }

    private sealed class FakeAppointments(params AppointmentModel[] appointments) : IAppointmentDataManager
    {
        public Task<List<AppointmentModel?>> GetAllAppointmentsAsync() => Task.FromResult(appointments.Cast<AppointmentModel?>().ToList());
        public Task<AppointmentModel?> GetAppointmentByIdAsync(int id) => Task.FromResult<AppointmentModel?>(appointments.SingleOrDefault(a => a.Id == id));
        public Task AddAppointmentAsync(AppointmentModel? appointment) => Task.CompletedTask;
        public Task UpdateAppointmentAsync(AppointmentModel? appointment) => Task.CompletedTask;
        public Task DeleteAppointmentAsync(int id) => Task.CompletedTask;
        public int GetActiveAppointmentsCount() => 0;
    }

    private sealed class FakePatients(int count) : IPatientDataManager
    {
        public bool ThrowIfRead { get; init; }
        public bool WasRead { get; private set; }
        public Task<IEnumerable<PatientModel>> GetAllPatientsAsync()
        {
            WasRead = true;
            if (ThrowIfRead) throw new InvalidOperationException();
            return Task.FromResult<IEnumerable<PatientModel>>(Enumerable.Range(1, count).Select(id => new PatientModel { Id = id }));
        }
        public Task<PatientModel?> GetPatientByIdAsync(int id) => Task.FromResult<PatientModel?>(null);
        public Task<IEnumerable<PatientModel>> FindPotentialDuplicatesAsync(PatientModel patient) => Task.FromResult<IEnumerable<PatientModel>>([]);
        public Task AddPatientAsync(PatientModel patient) => Task.CompletedTask;
        public Task UpdatePatientAsync(PatientModel patient) => Task.CompletedTask;
        public Task DeletePatientAsync(int id) => Task.CompletedTask;
    }

    private sealed class FakeDoctors(int active, int inactive) : IDoctorDataManager
    {
        public bool ThrowIfRead { get; init; }
        public bool WasRead { get; private set; }
        public Task<IEnumerable<DoctorModel>> GetAllDoctorsAsync()
        {
            WasRead = true;
            if (ThrowIfRead) throw new InvalidOperationException();
            var doctors = Enumerable.Range(1, active).Select(id => new DoctorModel { Id = id, IsActive = true })
                .Concat(Enumerable.Range(active + 1, inactive).Select(id => new DoctorModel { Id = id, IsActive = false }));
            return Task.FromResult(doctors);
        }
        public Task<DoctorModel?> GetDoctorByIdAsync(int id) => Task.FromResult<DoctorModel?>(null);
        public Task AddDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task UpdateDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task DeleteDoctorAsync(int id) => Task.CompletedTask;
    }
}
