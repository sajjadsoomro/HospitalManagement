using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.Security;

public interface IUserAccountService
{
    Task<List<UserModel>> GetAllAsync();
    Task CreateAsync(string username, string password, UserRole role, int? doctorId);
    Task UpdateAsync(int userId, string username, string? newPassword, UserRole role, int? doctorId);
    Task SetActiveAsync(int userId, bool active);
    Task UnlockAsync(int userId);
}

public sealed class UserAccountService : IUserAccountService
{
    private readonly IUserDataManager _users; private readonly IPasswordHasher _hasher; private readonly IAuthorizationService _authorization; private readonly ISessionService _session;
    public UserAccountService(IUserDataManager users, IPasswordHasher hasher, IAuthorizationService authorization, ISessionService session)
    { _users = users; _hasher = hasher; _authorization = authorization; _session = session; }

    public Task<List<UserModel>> GetAllAsync() { Demand(); return _users.GetAllAsync(); }

    public async Task CreateAsync(string username, string password, UserRole role, int? doctorId)
    {
        Demand(); username = username.Trim();
        if (username.Length == 0) throw new ArgumentException("Username is required.");
        if (password.Length < 12) throw new ArgumentException("Password must contain at least 12 characters.");
        if (role == UserRole.Doctor && doctorId is null) throw new ArgumentException("Select the doctor linked to this account.");
        if (role != UserRole.Doctor) doctorId = null;
        if (await _users.GetByUsernameAsync(username) is not null) throw new InvalidOperationException("That username already exists.");
        var hash = _hasher.Hash(password);
        await _users.AddAsync(new UserModel { Username = username, PasswordHash = hash.Hash, PasswordSalt = hash.Salt,
            PasswordIterations = hash.Iterations, Role = role, DoctorId = doctorId, CreatedUtc = DateTime.UtcNow });
    }

    public async Task UpdateAsync(int userId, string username, string? newPassword, UserRole role, int? doctorId)
    {
        Demand(); username = username.Trim();
        if (username.Length == 0) throw new ArgumentException("Username is required.");
        if (!string.IsNullOrEmpty(newPassword) && newPassword.Length < 12) throw new ArgumentException("A new password must contain at least 12 characters.");
        if (role == UserRole.Doctor && doctorId is null) throw new ArgumentException("Select the doctor linked to this account.");
        if (role != UserRole.Doctor) doctorId = null;
        if (_session.CurrentUser?.Id == userId && role != UserRole.Administrator) throw new InvalidOperationException("You cannot remove your own administrator role.");
        var duplicate = await _users.GetByUsernameAsync(username);
        if (duplicate is not null && duplicate.Id != userId) throw new InvalidOperationException("That username already exists.");
        var user = await Required(userId);
        user.Username = username; user.Role = role; user.DoctorId = doctorId;
        if (!string.IsNullOrEmpty(newPassword))
        {
            var hash = _hasher.Hash(newPassword); user.PasswordHash = hash.Hash; user.PasswordSalt = hash.Salt;
            user.PasswordIterations = hash.Iterations; user.FailedLoginAttempts = 0; user.LockedUntilUtc = null;
        }
        await _users.SaveChangesAsync();
    }

    public async Task SetActiveAsync(int userId, bool active) { Demand(); if (!active && _session.CurrentUser?.Id == userId) throw new InvalidOperationException("You cannot deactivate your own account."); var user = await Required(userId); user.IsActive = active; await _users.SaveChangesAsync(); }
    public async Task UnlockAsync(int userId) { Demand(); var user = await Required(userId); user.FailedLoginAttempts = 0; user.LockedUntilUtc = null; await _users.SaveChangesAsync(); }
    private void Demand() => PermissionGuard.Demand(_authorization, AppPermission.AdministerUsers);
    private async Task<UserModel> Required(int id) => await _users.GetByIdAsync(id) ?? throw new InvalidOperationException("Account no longer exists.");
}
