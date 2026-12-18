using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using HospitalManagement.App.ViewModels;
using HospitalManagement.App.Security;
using Xunit;

namespace HospitalManagement.Tests;

public sealed class AppointmentLifecycleTests
{
    [Fact]
    public void AutomaticNoShowRequiresOverdueScheduledVisitInProcessingWindow()
    {
        var now = new DateTime(2026, 12, 14, 11, 0, 0);
        var missed = NoShowManager.Missed(now.Date, now).Compile();
        foreach (var status in Enum.GetValues<AppointmentStatus>())
            Assert.Equal(status == AppointmentStatus.Scheduled,
                missed(new AppointmentModel { AppointmentDateTime = now.AddSeconds(-1), Status = status }));
        foreach (var time in new[] { now, now.AddMinutes(1), now.Date.AddMinutes(-1) })
            Assert.False(missed(new AppointmentModel { AppointmentDateTime = time, Status = AppointmentStatus.Scheduled }));
        var beforeMidnight = new AppointmentModel { AppointmentDateTime = now.Date.AddMinutes(-1), Status = AppointmentStatus.Scheduled };
        Assert.True(NoShowManager.Missed(now.Date.AddDays(-1), now).Compile()(beforeMidnight));
    }

    [Theory]
    [InlineData(AppointmentStatus.Scheduled, AppointmentStatus.CheckedIn, true)]
    [InlineData(AppointmentStatus.CheckedIn, AppointmentStatus.InProgress, true)]
    [InlineData(AppointmentStatus.InProgress, AppointmentStatus.Completed, true)]
    [InlineData(AppointmentStatus.Completed, AppointmentStatus.Cancelled, false)]
    [InlineData(AppointmentStatus.Scheduled, AppointmentStatus.Completed, false)]
    [InlineData(AppointmentStatus.Active, AppointmentStatus.Completed, true)]
    public void Lifecycle_EnforcesSafeTransitions(AppointmentStatus current, AppointmentStatus next, bool expected) =>
        Assert.Equal(expected, AppointmentLifecycle.CanTransition(current, next));

    [Fact]
    public async Task DefaultManagerLifecycleMethods_FindConflictsAndUpdateStatus()
    {
        var manager = new FakeAppointments(new AppointmentModel
        {
            Id = 1, DoctorId = 4, PatientId = 7,
            AppointmentDateTime = new DateTime(2026, 9, 4, 9, 0, 0), Status = AppointmentStatus.Scheduled
        });

        var contract = (IAppointmentDataManager)manager;
        Assert.Single(await contract.FindConflictsAsync(new DateTime(2026, 9, 4, 9, 0, 0), 4));
        await contract.UpdateStatusAsync(1, AppointmentStatus.CheckedIn);
        Assert.Equal(AppointmentStatus.CheckedIn, manager.Appointments[0].Status);
    }

    [Fact]
    public async Task Worklist_SelectsFirstAppointmentAndEnablesItsValidAction()
    {
        var manager = new FakeAppointments(new AppointmentModel
        {
            Id = 1, DoctorId = 4, PatientId = 7,
            AppointmentDateTime = DateTime.Today.AddHours(9), Status = AppointmentStatus.Scheduled
        });

        var viewModel = new AppointmentsViewModel(manager, new AllowAuthorization());
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (viewModel.SelectedAppointment is null && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        Assert.NotNull(viewModel.SelectedAppointment);
        Assert.True(viewModel.CheckInCommand.CanExecute(null));
        Assert.True(viewModel.CancelCommand.CanExecute(null));
    }

    [Fact]
    public async Task EditingAppointment_SavesAndReloadsTheUpdatedValues()
    {
        var doctor = new DoctorModel { Id = 4, DoctorName = "Dr. Rivera", Schedule = "Mon-Sun 09:00-17:00" };
        var patient = new PatientModel { Id = 7, MedicalRecordNumber = "MRN-7", FirstName = "Sam", LastName = "Patient" };
        var existing = new AppointmentModel
        {
            Id = 1, DoctorId = doctor.Id, PatientId = patient.Id, Doctor = doctor, Patient = patient,
            AppointmentDateTime = DateTime.Today.AddDays(1).AddHours(9),
            ReasonForVisit = "Old reason", Status = AppointmentStatus.Scheduled
        };
        var manager = new FakeAppointments(existing);
        var editor = new CreateAppointmentViewModel(new FakeDoctors(doctor), new FakePatients(patient), manager);
        editor.Initialize(existing, null);
        await WaitForAsync(() => editor.SelectedPatient is not null && editor.SelectedDoctor is not null);
        editor.ReasonToVisit = "Updated reason";
        editor.AppointmentDate = DateTime.Today.AddDays(2);
        editor.AppointmentTime = new TimeOnly(17, 0);
        editor.SaveCommand.Execute(null);
        Assert.Contains("booking hours", editor.StatusMessage);
        editor.AppointmentTime = new TimeOnly(9, 0);

        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        editor.Saved += (_, _) => saved.SetResult();
        editor.SaveCommand.Execute(null);
        await saved.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var worklist = new AppointmentsViewModel(manager, new AllowAuthorization());
        worklist.Section = "Upcoming";
        await WaitForAsync(() => worklist.SelectedAppointment?.ReasonForVisit == "Updated reason");
        Assert.Equal(DateTime.Today.AddDays(2).AddHours(9), worklist.SelectedAppointment!.AppointmentDateTime);
    }

    [Fact]
    public void PastVisitsRequireAnExplicitOutcomeAndFinalCorrectionsRequireAnAdministrator()
    {
        var today = DateTime.Today;
        var past = new AppointmentModel { AppointmentDateTime = today.AddMinutes(-1), Status = AppointmentStatus.Scheduled };
        Assert.True(past.NeedsReview(today));
        Assert.False(past.CanRecordOutcome(AppointmentStatus.Completed, " ", false, today));
        Assert.True(past.CanRecordOutcome(AppointmentStatus.NoShow, "Reviewed", false, today));
        past.Status = AppointmentStatus.NoShow;
        Assert.False(past.NeedsReview(today));
        Assert.False(past.CanRecordOutcome(AppointmentStatus.Completed, "Correction", false, today));
        Assert.True(past.CanRecordOutcome(AppointmentStatus.Completed, "Correction", true, today));
        Assert.False(past.CanRecordOutcome(AppointmentStatus.Pending, "Correction", true, today));
    }

    [Fact]
    public void WorklistSeparatesDatesAndPagesWithoutChangingAttendance()
    {
        var past = Enumerable.Range(1, 26).Select(n => new AppointmentModel
        {
            Id = n, PatientId = n, Status = AppointmentStatus.InProgress,
            AppointmentDateTime = DateTime.Today.AddDays(-n)
        }).ToArray();
        var manager = new FakeAppointments(past);
        manager.Appointments.Add(new AppointmentModel { AppointmentDateTime = DateTime.Today, Status = AppointmentStatus.Completed });
        manager.Appointments.Add(new AppointmentModel { AppointmentDateTime = DateTime.Today.AddDays(1), Status = AppointmentStatus.Scheduled });
        var vm = new AppointmentsViewModel(manager, new AllowAuthorization());
        Assert.Equal(AppointmentStatus.Completed, Assert.Single(vm.Appointments).Status);
        vm.Section = "Needs Review";
        Assert.Equal(25, vm.Appointments.Count);
        Assert.False(vm.CompleteCommand.CanExecute(null));
        vm.NextCommand.Execute(null);
        Assert.Single(vm.Appointments);
        Assert.All(past, a => Assert.Equal(AppointmentStatus.InProgress, a.Status));
        vm.Section = "Upcoming";
        Assert.Equal(AppointmentStatus.Scheduled, Assert.Single(vm.Appointments).Status);
        vm.Section = "History";
        Assert.Single(vm.Appointments);
        vm.Open("All", new PatientModel { Id = 13 });
        Assert.Equal(13, Assert.Single(vm.Appointments).PatientId);
        vm.From = DateTime.Today;
        Assert.Empty(vm.Appointments);
    }

    [Fact]
    public async Task BookingSearchRequiresSelectionAndRetainsIdentityUntilChanged()
    {
        var patients = new FakePatients(
            new PatientModel { Id = 1, FirstName = "Alex", LastName = "Sample", DateOfBirth = new(1990, 5, 1),
                MedicalRecordNumber = "MRN-A", PhoneNumber = "+49 (30) 123-456" },
            new PatientModel { Id = 2, FirstName = "Alex", LastName = "Sample", DateOfBirth = new(1991, 5, 1),
                MedicalRecordNumber = "MRN-B", PhoneNumber = "999" });
        var vm = new CreateAppointmentViewModel(new FakeDoctors(), patients, new FakeAppointments(), new AllowAuthorization());
        vm.Initialize(null, null);
        vm.Search.SearchTerm = "samp";
        vm.Search.BirthDate = new DateTime(1991, 5, 1);
        await vm.Search.RefreshAsync();
        Assert.Null(vm.SelectedPatient);
        Assert.False(vm.SaveCommand.CanExecute(null));
        vm.ChooseCommand.Execute(Assert.Single(vm.Search.Patients));
        Assert.Contains("MRN-B", vm.PatientSummary);
        vm.ChangeCommand.Execute(null);
        Assert.True(vm.Searching);
        Assert.Equal("samp", vm.Search.SearchTerm);
        vm.Search.BirthDate = null;
        foreach (var query in new[] { "4930123456", "mrn-a", "Alex Sample" })
        {
            vm.Search.SearchTerm = query;
            await vm.Search.RefreshAsync();
            Assert.Equal(query == "Alex Sample" ? 2 : 1, vm.Search.Patients.Count);
            Assert.Null(vm.SelectedPatient);
        }
    }

    [Fact]
    public void SuggestionsExcludePastTimesExistingBookingsAndShiftEnd()
    {
        var day = new DateTime(2030, 1, 7);
        var doctor = new DoctorModel { Schedule = "Mon 09:00-11:00" };
        var times = DoctorScheduleFormatter.SuggestedTimes(doctor, day, day.AddHours(9.25), [day.AddHours(10)]);
        Assert.Equal(new[] { day.AddHours(9.5), day.AddHours(10.5) }, times);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(10);
        Assert.True(condition());
    }

    private sealed class FakeAppointments : IAppointmentDataManager
    {
        public FakeAppointments(params AppointmentModel[] appointments) => Appointments.AddRange(appointments);
        public List<AppointmentModel> Appointments { get; } = new();
        public Task<List<AppointmentModel?>> GetAllAppointmentsAsync() => Task.FromResult(Appointments.Cast<AppointmentModel?>().ToList());
        public Task<AppointmentModel?> GetAppointmentByIdAsync(int id) => Task.FromResult<AppointmentModel?>(Appointments.SingleOrDefault(a => a.Id == id));
        public Task AddAppointmentAsync(AppointmentModel? appointment)
        {
            if (appointment is not null) Appointments.Add(appointment);
            return Task.CompletedTask;
        }
        public Task UpdateAppointmentAsync(AppointmentModel? appointment)
        {
            if (appointment is null) return Task.CompletedTask;
            var index = Appointments.FindIndex(item => item.Id == appointment.Id);
            if (index >= 0) Appointments[index] = appointment;
            return Task.CompletedTask;
        }
        public Task DeleteAppointmentAsync(int id) => Task.CompletedTask;
        public int GetActiveAppointmentsCount() => Appointments.Count(a => a.Status == AppointmentStatus.Active);
    }

    private sealed class AllowAuthorization : IAuthorizationService
    {
        public bool HasPermission(AppPermission permission) => true;
    }

    private sealed class FakeDoctors(params DoctorModel[] doctors) : IDoctorDataManager
    {
        public Task<IEnumerable<DoctorModel>> GetAllDoctorsAsync() => Task.FromResult<IEnumerable<DoctorModel>>(doctors);
        public Task<DoctorModel?> GetDoctorByIdAsync(int id) => Task.FromResult(doctors.SingleOrDefault(d => d.Id == id));
        public Task AddDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task UpdateDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task DeleteDoctorAsync(int id) => Task.CompletedTask;
    }

    private sealed class FakePatients(params PatientModel[] patients) : IPatientDataManager
    {
        public Task<IEnumerable<PatientModel>> GetAllPatientsAsync() => Task.FromResult<IEnumerable<PatientModel>>(patients);
        public Task<PatientModel?> GetPatientByIdAsync(int id) => Task.FromResult(patients.SingleOrDefault(p => p.Id == id));
        public Task<IEnumerable<PatientModel>> FindPotentialDuplicatesAsync(PatientModel patient) => Task.FromResult<IEnumerable<PatientModel>>([]);
        public Task AddPatientAsync(PatientModel patient) => Task.CompletedTask;
        public Task UpdatePatientAsync(PatientModel patient) => Task.CompletedTask;
        public Task DeletePatientAsync(int id) => Task.CompletedTask;
    }
}
