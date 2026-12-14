using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.Security;

public interface ISessionService
{
    UserModel? CurrentUser { get; }
    DateTime LastActivityUtc { get; }
    event EventHandler? SessionExpired;
    void Start(UserModel user);
    void RecordActivity();
    void End();
}

public sealed class SessionService : ISessionService, IDisposable
{
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(15);
    private readonly Timer _timer;

    public SessionService() => _timer = new Timer(CheckTimeout, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

    public UserModel? CurrentUser { get; private set; }
    public DateTime LastActivityUtc { get; private set; }
    public event EventHandler? SessionExpired;

    public void Start(UserModel user)
    {
        CurrentUser = user;
        RecordActivity();
    }

    public void RecordActivity()
    {
        if (CurrentUser is not null)
        {
            LastActivityUtc = DateTime.UtcNow;
        }
    }

    public void End() => CurrentUser = null;

    private void CheckTimeout(object? state)
    {
        if (CurrentUser is null || DateTime.UtcNow - LastActivityUtc < IdleTimeout)
        {
            return;
        }

        End();
        SessionExpired?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose() => _timer.Dispose();
}
