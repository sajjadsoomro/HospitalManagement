using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using HospitalManagement.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace HospitalManagement.Tests;

public sealed class SecurityTests
{
    [Fact]
    public void PasswordHasher_UsesSaltAndVerifiesWithoutPlaintextStorage()
    {
        var hasher = new PasswordHasher();
        var first = hasher.Hash("a-strong-password");
        var second = hasher.Hash("a-strong-password");
        Assert.NotEqual(first.Hash, second.Hash);
        Assert.NotEqual(first.Salt, second.Salt);
        Assert.True(hasher.Verify("a-strong-password", first.Hash, first.Salt, first.Iterations));
        Assert.False(hasher.Verify("wrong-password", first.Hash, first.Salt, first.Iterations));
    }

    [Theory]
    [InlineData(UserRole.Administrator, AppPermission.AdministerUsers, true)]
    [InlineData(UserRole.Receptionist, AppPermission.ManagePatients, true)]
    [InlineData(UserRole.Receptionist, AppPermission.ManageAppointments, true)]
    [InlineData(UserRole.Doctor, AppPermission.ReadPatients, true)]
    [InlineData(UserRole.Doctor, AppPermission.ManagePatients, false)]
    [InlineData(UserRole.Nurse, AppPermission.ReadPatients, true)]
    [InlineData(UserRole.Nurse, AppPermission.ManageAppointments, false)]
    [InlineData(UserRole.Staff, AppPermission.AdministerUsers, false)]
    public void AuthorizationMatrix_EnforcesRolePermissions(UserRole role, AppPermission permission, bool expected)
    {
        using var session = new SessionService();
        session.Start(new UserModel { Username = "test", Role = role });
        Assert.Equal(expected, new AuthorizationService(session).HasPermission(permission));
    }

    [Fact]
    public async Task AccountAdministration_RejectsNonAdministrators()
    {
        using var session = new SessionService();
        session.Start(new UserModel { Username = "doctor", Role = UserRole.Doctor });
        var service = new UserAccountService(new FakeUsers(), new PasswordHasher(), new AuthorizationService(session), session);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateAsync("new", "a-strong-password", UserRole.Nurse, null));
    }

    [Fact]
    public async Task Administrator_CanCreateDoctorAccountLinkedToDoctor()
    {
        using var session = new SessionService();
        session.Start(new UserModel { Username = "admin", Role = UserRole.Administrator });
        var users = new FakeUsers();
        var service = new UserAccountService(users, new PasswordHasher(), new AuthorizationService(session), session);
        await service.CreateAsync("doctor1", "a-strong-password", UserRole.Doctor, 42);
        var created = Assert.Single(users.Users);
        Assert.Equal(UserRole.Doctor, created.Role);
        Assert.Equal(42, created.DoctorId);
        Assert.NotEqual("a-strong-password", created.PasswordHash);
    }

    [Fact]
    public async Task Administrator_CanEditAccountAndKeepExistingPassword()
    {
        using var session = new SessionService();
        session.Start(new UserModel { Id = 1, Username = "admin", Role = UserRole.Administrator });
        var users = new FakeUsers();
        users.Users.Add(new UserModel { Id = 2, Username = "old", Role = UserRole.Nurse, PasswordHash = "existing" });
        var service = new UserAccountService(users, new PasswordHasher(), new AuthorizationService(session), session);
        await service.UpdateAsync(2, "new", string.Empty, UserRole.Doctor, 42);
        Assert.Equal("new", users.Users[0].Username);
        Assert.Equal(UserRole.Doctor, users.Users[0].Role);
        Assert.Equal(42, users.Users[0].DoctorId);
        Assert.Equal("existing", users.Users[0].PasswordHash);
    }

    [Fact]
    public async Task DataManagerDecorators_DenyCallsWithoutRequiredPermission()
    {
        using var session = new SessionService();
        session.Start(new UserModel { Username = "staff", Role = UserRole.Staff });
        var authorization = new AuthorizationService(session);
        using var context = new HospitalDbContext(new DbContextOptions<HospitalDbContext>());
        var patients = new AuthorizedPatientDataManager(new PatientDataManager(context), authorization);
        var doctors = new AuthorizedDoctorDataManager(new DoctorDataManager(context), authorization);
        var appointments = new AuthorizedAppointmentDataManager(new AppointmentDataManager(context), authorization);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => patients.GetAllPatientsAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => doctors.GetAllDoctorsAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => appointments.AddAppointmentAsync(new AppointmentModel()));
    }

    [Fact]
    public async Task ConcurrentBootstrapAttempts_CreateOnlyOneAdministrator()
    {
        var users = new FakeUsers();
        var attempts = Enumerable.Range(1, 8).Select(index =>
            users.TryAddInitialAdministratorAsync(new UserModel
            {
                Username = $"admin{index}",
                Role = UserRole.Administrator
            }));

        var results = await Task.WhenAll(attempts);

        Assert.Single(users.Users);
        Assert.Single(results, created => created);
        Assert.Equal(UserRole.Administrator, users.Users[0].Role);
    }

    private sealed class FakeUsers : IUserDataManager
    {
        private readonly SemaphoreSlim _bootstrapLock = new(1, 1);
        public List<UserModel> Users { get; } = new();
        public Task<bool> HasAnyUsersAsync() => Task.FromResult(Users.Count > 0);
        public Task<UserModel?> GetByUsernameAsync(string username) => Task.FromResult(Users.SingleOrDefault(x => x.Username.Equals(username, StringComparison.OrdinalIgnoreCase)));
        public Task AddAsync(UserModel user) { user.Id = Users.Count + 1; Users.Add(user); return Task.CompletedTask; }
        public async Task<bool> TryAddInitialAdministratorAsync(UserModel user)
        {
            await _bootstrapLock.WaitAsync();
            try
            {
                if (Users.Count != 0) return false;
                user.Id = 1;
                Users.Add(user);
                return true;
            }
            finally
            {
                _bootstrapLock.Release();
            }
        }
        public Task<List<UserModel>> GetAllAsync() => Task.FromResult(Users.ToList());
        public Task<UserModel?> GetByIdAsync(int id) => Task.FromResult(Users.SingleOrDefault(x => x.Id == id));
        public Task SaveChangesAsync() => Task.CompletedTask;
    }
}
