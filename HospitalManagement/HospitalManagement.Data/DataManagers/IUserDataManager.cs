using HospitalManagement.Data.DataModels;

namespace HospitalManagement.Data.DataManagers;

public interface IUserDataManager
{
    Task<bool> HasAnyUsersAsync();
    Task<UserModel?> GetByUsernameAsync(string username);
    Task AddAsync(UserModel user);
    Task<bool> TryAddInitialAdministratorAsync(UserModel user);
    Task<List<UserModel>> GetAllAsync();
    Task<UserModel?> GetByIdAsync(int id);
    Task SaveChangesAsync();
}
