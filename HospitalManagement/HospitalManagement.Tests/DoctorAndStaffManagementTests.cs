using HospitalManagement.App.Security;
using HospitalManagement.App.ViewModels;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using Xunit;

namespace HospitalManagement.Tests;

public sealed class DoctorAndStaffManagementTests
{
    [Fact]
    public async Task DoctorEditor_CreatesDoctorWithSelectedSchedule()
    {
        var doctors = new FakeDoctors();
        var viewModel = new DoctorEditorViewModel(doctors);
        viewModel.Initialize(null);
        viewModel.EditableDoctor.DoctorName = "Dr. Ada Lovelace";
        viewModel.EditableDoctor.Department = "Cardiology";
        viewModel.EditableDoctor.Specialization = "Interventional Cardiology";
        viewModel.EditableDoctor.PhoneNumber = "+49 30 123456";
        viewModel.EditableDoctor.Email = "ada@example.test";
        viewModel.AvailabilityDays.Single(day => day.Day == DayOfWeek.Monday).IsSelected = true;

        var saved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        viewModel.Saved += (_, _) => saved.SetResult();
        viewModel.SaveCommand.Execute(null);
        await saved.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var created = Assert.Single(doctors.Doctors);
        Assert.Equal("Dr. Ada Lovelace", created.DoctorName);
        Assert.Equal("Cardiology", created.Department);
        Assert.Contains("Mon 09:00-17:00", created.Schedule);
    }

    [Fact]
    public async Task DoctorEditor_RejectsInvalidEmailWithoutSaving()
    {
        var doctors = new FakeDoctors();
        var viewModel = new DoctorEditorViewModel(doctors);
        viewModel.Initialize(null);
        viewModel.EditableDoctor.DoctorName = "Dr. Invalid";
        viewModel.EditableDoctor.Department = "Cardiology";
        viewModel.EditableDoctor.Specialization = "Cardiology";
        viewModel.EditableDoctor.PhoneNumber = "+49 30 123456";
        viewModel.EditableDoctor.Email = "not-an-email";
        viewModel.AvailabilityDays[0].IsSelected = true;

        viewModel.SaveCommand.Execute(null);
        await Task.Delay(50);

        Assert.Empty(doctors.Doctors);
        Assert.Equal("Enter a valid email address or leave email blank.", viewModel.StatusMessage);
    }

    [Fact]
    public async Task DoctorsViewModel_SearchFiltersByClinicianFields()
    {
        var doctors = new FakeDoctors(
            NewDoctor(1, "Dr. Ada Lovelace", "Cardiology", "Interventional Cardiology"),
            NewDoctor(2, "Dr. Grace Hopper", "Laboratory", "Pathology"));
        var viewModel = new DoctorsViewModel(doctors);
        await viewModel.RefreshAsync();

        viewModel.SearchTerm = "pathology";

        var result = Assert.Single(viewModel.Doctors);
        Assert.Equal("Dr. Grace Hopper", result.DoctorName);
    }

    [Fact]
    public async Task DoctorsViewModel_DeactivatesAndReactivatesClinician()
    {
        var doctor = NewDoctor(1, "Dr. Ada Lovelace", "Cardiology", "Cardiology");
        var doctors = new FakeDoctors(doctor);
        var viewModel = new DoctorsViewModel(doctors);
        await viewModel.RefreshAsync();

        viewModel.SelectedDoctor = viewModel.Doctors.Single();
        viewModel.DeactivateCommand.Execute(null);
        await WaitForAsync(() => !doctors.Doctors[0].IsActive);

        Assert.False(doctors.Doctors[0].IsActive);
        Assert.False(doctors.Doctors[0].IsAvailable);

        viewModel.SelectedDoctor = viewModel.Doctors.Single();
        viewModel.ReactivateCommand.Execute(null);
        await WaitForAsync(() => doctors.Doctors[0].IsActive);

        Assert.True(doctors.Doctors[0].IsActive);
        Assert.True(doctors.Doctors[0].IsAvailable);
    }

    [Fact]
    public async Task StaffAccount_CanBeDeactivatedAndUnlockedByAdministrator()
    {
        using var session = new SessionService();
        session.Start(new UserModel { Id = 1, Username = "admin", Role = UserRole.Administrator });
        var staff = new UserModel
        {
            Id = 2,
            Username = "reception",
            Role = UserRole.Receptionist,
            IsActive = true,
            FailedLoginAttempts = 3,
            LockedUntilUtc = DateTime.UtcNow.AddMinutes(5)
        };
        var users = new FakeUsers(staff);
        var service = new UserAccountService(users, new PasswordHasher(), new AuthorizationService(session), session);

        await service.SetActiveAsync(staff.Id, false);
        await service.UnlockAsync(staff.Id);

        Assert.False(staff.IsActive);
        Assert.Equal(0, staff.FailedLoginAttempts);
        Assert.Null(staff.LockedUntilUtc);
    }

    private static DoctorModel NewDoctor(int id, string name, string department, string specialization) => new()
    {
        Id = id,
        DoctorName = name,
        Department = department,
        Specialization = specialization,
        PhoneNumber = "+49 30 123456",
        Email = $"doctor{id}@example.test",
        Schedule = "Mon-Fri 09:00-17:00"
    };

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(10);
        Assert.True(condition());
    }

    private sealed class FakeDoctors : IDoctorDataManager
    {
        public FakeDoctors(params DoctorModel[] doctors) => Doctors.AddRange(doctors);
        public List<DoctorModel> Doctors { get; } = new();
        public Task<IEnumerable<DoctorModel>> GetAllDoctorsAsync() => Task.FromResult<IEnumerable<DoctorModel>>(Doctors.ToList());
        public Task<DoctorModel?> GetDoctorByIdAsync(int id) => Task.FromResult(Doctors.SingleOrDefault(doctor => doctor.Id == id));
        public Task AddDoctorAsync(DoctorModel doctor) { doctor.Id = Doctors.Count == 0 ? 1 : Doctors.Max(item => item.Id) + 1; Doctors.Add(doctor); return Task.CompletedTask; }
        public Task UpdateDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task DeleteDoctorAsync(int id) { Doctors.RemoveAll(doctor => doctor.Id == id); return Task.CompletedTask; }
    }

    private sealed class FakeUsers : IUserDataManager
    {
        public FakeUsers(params UserModel[] users) => Users.AddRange(users);
        public List<UserModel> Users { get; } = new();
        public Task<bool> HasAnyUsersAsync() => Task.FromResult(Users.Count > 0);
        public Task<UserModel?> GetByUsernameAsync(string username) => Task.FromResult(Users.SingleOrDefault(user => user.Username.Equals(username, StringComparison.OrdinalIgnoreCase)));
        public Task AddAsync(UserModel user) { Users.Add(user); return Task.CompletedTask; }
        public Task<bool> TryAddInitialAdministratorAsync(UserModel user) => Task.FromResult(false);
        public Task<List<UserModel>> GetAllAsync() => Task.FromResult(Users.ToList());
        public Task<UserModel?> GetByIdAsync(int id) => Task.FromResult(Users.SingleOrDefault(user => user.Id == id));
        public Task SaveChangesAsync() => Task.CompletedTask;
    }
}
