using HospitalManagement.App.Security;
using HospitalManagement.App.ViewModels;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using Xunit;

namespace HospitalManagement.Tests;

public sealed class PatientRegistrationTests
{
    [Fact]
    public void MedicalRecordNumberGenerator_CreatesUniqueBoundedNumbers()
    {
        var first = MedicalRecordNumberGenerator.Create();
        var second = MedicalRecordNumberGenerator.Create();

        Assert.NotEqual(first, second);
        Assert.StartsWith("MRN-", first);
        Assert.InRange(first.Length, 1, 30);
    }

    [Fact]
    public async Task Registration_LoadsOnlyActiveDoctorsAndRequiresConsent()
    {
        var doctors = new FakeDoctors(
            new DoctorModel { Id = 1, DoctorName = "Active Doctor", IsActive = true },
            new DoctorModel { Id = 2, DoctorName = "Inactive Doctor", IsActive = false });
        var patients = new FakePatients();
        var viewModel = CreateViewModel(doctors, patients);

        await viewModel.InitializeAsync(null);

        Assert.Single(viewModel.Doctors);
        Assert.Equal("Active Doctor", viewModel.Doctors[0].DoctorName);
        Assert.False(viewModel.CanSave);
        Assert.NotEmpty(viewModel.EditablePatient.MedicalRecordNumber);
    }

    [Fact]
    public async Task Registration_FlagsDuplicateAndAllowsExplicitContinue()
    {
        var duplicate = NewPatient(7, "Alex", "Meyer", "+49 30 555");
        var doctors = new FakeDoctors();
        var patients = new FakePatients(duplicate) { Duplicate = duplicate };
        var viewModel = CreateViewModel(doctors, patients);
        await viewModel.InitializeAsync(null);
        FillRequiredFields(viewModel, "Alex", "Meyer", "+49 30 555");

        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        viewModel.CloseWindow = () => closed.SetResult();
        viewModel.SaveCommand.Execute(null);
        await WaitForAsync(() => viewModel.PotentialDuplicates.Count == 1);

        Assert.Empty(patients.Added);
        Assert.Contains("duplicate", viewModel.StatusMessage, StringComparison.OrdinalIgnoreCase);

        viewModel.ProceedWithDuplicateCommand.Execute(null);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Single(patients.Added);
    }

    [Fact]
    public async Task Registration_CanMergeIntoSelectedExistingRecord()
    {
        var existing = NewPatient(7, "Alex", "Meyer", "+49 30 555");
        var doctors = new FakeDoctors();
        var patients = new FakePatients(existing) { Duplicate = existing };
        var viewModel = CreateViewModel(doctors, patients);
        await viewModel.InitializeAsync(null);
        FillRequiredFields(viewModel, "Alex", "Meyer", "+49 30 555");
        viewModel.EditablePatient.EmergencyContactName = "Jordan Meyer";
        viewModel.EditablePatient.EmergencyContactPhone = "+49 30 777";
        viewModel.EditablePatient.EmergencyContactRelationship = "Sibling";
        viewModel.SaveCommand.Execute(null);
        await WaitForAsync(() => viewModel.PotentialDuplicates.Count == 1);
        viewModel.SelectedDuplicate = viewModel.PotentialDuplicates[0];

        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        viewModel.CloseWindow = () => closed.SetResult();
        viewModel.MergeIntoSelectedCommand.Execute(null);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal("Jordan Meyer", existing.EmergencyContactName);
        Assert.Equal("+49 30 777", existing.EmergencyContactPhone);
        Assert.True(existing.ConsentToTreatment);
        Assert.Empty(patients.Added);
    }

    [Fact]
    public async Task PatientList_PaginatesBeyondTheFirstPage()
    {
        var patients = new FakePatients(Enumerable.Range(1, 26)
            .Select(id => NewPatient(id, $"First{id}", "Patient", $"+49 30 {id}"))
            .ToArray());
        var viewModel = new PatientsViewModel(patients, new AllowAuthorization());

        await WaitForAsync(() => viewModel.Patients.Count == 25);
        Assert.Equal("Page 1 of 2", viewModel.PageStatus);

        viewModel.NextPageCommand.Execute(null);
        await WaitForAsync(() => viewModel.CurrentPage == 2);

        Assert.Single(viewModel.Patients);
        Assert.Equal("First26", viewModel.Patients[0].FirstName);
    }

    [Fact]
    public async Task EditingPatient_PersistsAssignedDoctorIdWithoutDetachedNavigation()
    {
        var doctor = new DoctorModel { Id = 12, DoctorName = "Dr. Assigned", IsActive = true };
        var existing = NewPatient(7, "Alex", "Meyer", "+49 30 555");
        var doctors = new FakeDoctors(doctor);
        var patients = new FakePatients(existing);
        var viewModel = CreateViewModel(doctors, patients);
        await viewModel.InitializeAsync(existing);
        viewModel.EditablePatient.Doctor = doctor;

        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        viewModel.CloseWindow = () => closed.SetResult();
        viewModel.SaveCommand.Execute(null);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var updated = Assert.Single(patients.Updated);
        Assert.Equal(12, updated.DoctorId);
        Assert.Null(updated.Doctor);
    }

    [Fact]
    public async Task EditingPatient_RefreshesThePatientListAfterSave()
    {
        var existing = NewPatient(7, "Alex", "Meyer", "+49 30 555");
        var patients = new FakePatients(existing);
        using var session = new SessionService();
        session.Start(new UserModel { Username = "reception", Role = UserRole.Receptionist });
        var authorization = new AuthorizationService(session);
        var patientsViewModel = new PatientsViewModel(patients, authorization);
        var viewModel = new PatientInfoViewModel(new FakeDoctors(), patients, patientsViewModel, authorization);

        await viewModel.InitializeAsync(existing);
        viewModel.EditablePatient.FirstName = "Updated";

        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        viewModel.CloseWindow = () => closed.SetResult();
        viewModel.SaveCommand.Execute(null);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await WaitForAsync(() => patientsViewModel.Patients.Count == 1 &&
            patientsViewModel.Patients[0].FirstName == "Updated");
    }

    [Fact]
    public async Task Registration_ShowsSaveErrorInsteadOfPropagatingDatabaseException()
    {
        var existing = NewPatient(7, "Alex", "Meyer", "+49 30 555");
        var patients = new FakePatients(existing) { ThrowOnUpdate = true };
        var viewModel = CreateViewModel(new FakeDoctors(), patients);
        await viewModel.InitializeAsync(existing);
        FillRequiredFields(viewModel, "Alex", "Meyer", "+49 30 555");

        viewModel.SaveCommand.Execute(null);
        await WaitForAsync(() => viewModel.StatusMessage.StartsWith("The patient could not be saved", StringComparison.Ordinal));

        Assert.Null(viewModel.CloseWindow);
    }

    private static PatientInfoViewModel CreateViewModel(FakeDoctors doctors, FakePatients patients)
    {
        using var session = new SessionService();
        session.Start(new UserModel { Username = "reception", Role = UserRole.Receptionist });
        var authorization = new AuthorizationService(session);
        var patientsViewModel = new PatientsViewModel(patients, authorization);
        return new PatientInfoViewModel(doctors, patients, patientsViewModel, authorization);
    }

    private static void FillRequiredFields(PatientInfoViewModel viewModel, string firstName, string lastName, string phone)
    {
        viewModel.EditablePatient.FirstName = firstName;
        viewModel.EditablePatient.LastName = lastName;
        viewModel.EditablePatient.DateOfBirth = new DateTime(1990, 1, 1);
        viewModel.EditablePatient.PhoneNumber = phone;
        viewModel.EditablePatient.ConsentToTreatment = true;
    }

    private static PatientModel NewPatient(int id, string firstName, string lastName, string phone) => new()
    {
        Id = id, FirstName = firstName, LastName = lastName, DateOfBirth = new DateTime(1990, 1, 1),
        PhoneNumber = phone, MedicalRecordNumber = $"MRN-{id}", ConsentToTreatment = true
    };

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(10);
        Assert.True(condition());
    }

    private sealed class FakeDoctors : IDoctorDataManager
    {
        public FakeDoctors(params DoctorModel[] doctors) => Doctors.AddRange(doctors);
        public List<DoctorModel> Doctors { get; } = new();
        public Task<IEnumerable<DoctorModel>> GetAllDoctorsAsync() => Task.FromResult<IEnumerable<DoctorModel>>(Doctors);
        public Task<DoctorModel?> GetDoctorByIdAsync(int id) => Task.FromResult(Doctors.SingleOrDefault(doctor => doctor.Id == id));
        public Task AddDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task UpdateDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task DeleteDoctorAsync(int id) => Task.CompletedTask;
    }

    private sealed class FakePatients : IPatientDataManager
    {
        public FakePatients(params PatientModel[] patients) => Patients.AddRange(patients);
        public List<PatientModel> Patients { get; } = new();
        public List<PatientModel> Added { get; } = new();
        public List<PatientModel> Updated { get; } = new();
        public PatientModel? Duplicate { get; init; }
        public bool ThrowOnUpdate { get; set; }
        public Task<IEnumerable<PatientModel>> GetAllPatientsAsync() => Task.FromResult<IEnumerable<PatientModel>>(Patients);
        public Task<PatientModel?> GetPatientByIdAsync(int id) => Task.FromResult(Patients.SingleOrDefault(patient => patient.Id == id));
        public Task<IEnumerable<PatientModel>> FindPotentialDuplicatesAsync(PatientModel patient) =>
            Task.FromResult<IEnumerable<PatientModel>>(Duplicate is null ? [] : [Duplicate]);
        public Task AddPatientAsync(PatientModel patient) { Added.Add(patient); Patients.Add(patient); return Task.CompletedTask; }
        public Task UpdatePatientAsync(PatientModel patient)
        {
            if (ThrowOnUpdate) throw new InvalidOperationException("Simulated database failure.");
            Updated.Add(patient);
            var index = Patients.FindIndex(existing => existing.Id == patient.Id);
            if (index >= 0) Patients[index] = patient;
            return Task.CompletedTask;
        }
        public Task DeletePatientAsync(int id) => Task.CompletedTask;
    }

    private sealed class AllowAuthorization : IAuthorizationService
    {
        public bool HasPermission(AppPermission permission) => true;
    }
}
