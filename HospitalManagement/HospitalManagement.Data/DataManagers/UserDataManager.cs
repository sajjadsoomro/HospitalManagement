using HospitalManagement.Data.DataModels;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace HospitalManagement.Data.DataManagers;

public class UserDataManager : IUserDataManager
{
    private readonly HospitalDbContext _context;

    public UserDataManager(HospitalDbContext context) => _context = context;

    public Task<bool> HasAnyUsersAsync() => _context.Users.AnyAsync();

    public Task<UserModel?> GetByUsernameAsync(string username) =>
        _context.Users.SingleOrDefaultAsync(user => user.Username == username);

    public async Task AddAsync(UserModel user)
    {
        await _context.Users.AddAsync(user);
        await _context.SaveChangesAsync();
    }

    public async Task<bool> TryAddInitialAdministratorAsync(UserModel user)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        // Serialize bootstrap across application processes, not just within this process.
        await _context.Database.ExecuteSqlRawAsync("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = N'HospitalManagement.InitialAdministrator',
                @LockMode = N'Exclusive',
                @LockOwner = N'Transaction',
                @LockTimeout = 10000;
            IF @result < 0
                THROW 51000, 'Could not acquire the initial administrator lock.', 1;
            """);

        if (await _context.Users.AnyAsync())
        {
            await transaction.CommitAsync();
            return false;
        }

        await _context.Users.AddAsync(user);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    public Task<List<UserModel>> GetAllAsync() =>
        _context.Users.Include(user => user.Doctor).OrderBy(user => user.Username).ToListAsync();

    public Task<UserModel?> GetByIdAsync(int id) => _context.Users.FindAsync(id).AsTask();

    public Task SaveChangesAsync() => _context.SaveChangesAsync();
}
