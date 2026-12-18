using System.Text.Json;
using HospitalManagement.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace HospitalManagement.Data.DataManagers;

public interface IQueueSettingsManager
{
    Task<QueueSettings> ReadAsync();
    Task<QueueSettings> SaveAsync(QueueSettings settings);
}

public sealed class QueueSettingsManager(HospitalDbContext context, Func<UserModel?> actor) : IQueueSettingsManager
{
    internal static Task LockAsync(HospitalDbContext db) => db.Database.ExecuteSqlRawAsync("""
        DECLARE @result int;
        EXEC @result = sys.sp_getapplock @Resource = N'HospitalManagement.DailyQueues',
            @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 5000;
        IF @result < 0 THROW 51001, 'Queue is busy.', 1;
        """);

    internal static async Task<QueueSettings> CurrentAsync(HospitalDbContext db)
    {
        var last = await db.QueueSettingsRevisions.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync();
        if (last == null) return new();
        var settings = JsonSerializer.Deserialize<QueueSettings>(last.Configuration)!;
        settings.Version = last.Id;
        return settings;
    }

    public Task<QueueSettings> ReadAsync()
    {
        if (actor()?.Role is not (UserRole.Administrator or UserRole.Receptionist))
            throw new UnauthorizedAccessException();
        return CurrentAsync(context);
    }

    public async Task<QueueSettings> SaveAsync(QueueSettings settings)
    {
        var user = actor();
        if (user?.Role != UserRole.Administrator) throw new UnauthorizedAccessException();
        settings.Validate();
        await using var tx = await context.Database.BeginTransactionAsync();
        await LockAsync(context);
        var current = await CurrentAsync(context);
        if (settings.Version != current.Version)
            throw new QueueConflictException("Settings changed elsewhere. Reload before saving.");
        var ids = settings.Overrides.Keys.ToArray();
        if (ids.Length > 0 && await context.Doctors.CountAsync(d => ids.Contains(d.Id)) != ids.Length)
            throw new QueueConflictException("Unknown doctor. Reload before saving.");
        var revision = new QueueSettingsRevision
        {
            UserId = user.Id, ChangedUtc = DateTime.UtcNow, Configuration = JsonSerializer.Serialize(settings)
        };
        context.QueueSettingsRevisions.Add(revision);
        try
        {
            await context.SaveChangesAsync();
            await tx.CommitAsync();
            settings.Version = revision.Id;
            return settings;
        }
        finally { context.Entry(revision).State = EntityState.Detached; }
    }
}
