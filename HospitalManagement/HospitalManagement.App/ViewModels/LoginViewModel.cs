using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class LoginViewModel : BaseViewModel
{
    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private readonly IUserDataManager _users;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ISessionService _session;
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _confirmPassword = string.Empty;
    private string _statusMessage = string.Empty;
    private bool _isBootstrapRequired;

    public LoginViewModel(IUserDataManager users, IPasswordHasher passwordHasher, ISessionService session)
    {
        _users = users;
        _passwordHasher = passwordHasher;
        _session = session;
        SubmitCommand = new AsyncRelayCommand(SubmitAsync);
    }

    public event EventHandler? AuthenticationSucceeded;
    public ICommand SubmitCommand { get; }
    public string SubmitLabel => IsBootstrapRequired ? "Create account" : "Sign in";
    public string PasswordHint => IsBootstrapRequired ? "Password (minimum 12 characters)" : "Password";
    public string Instructions => IsBootstrapRequired
        ? "No accounts exist. Create the initial administrator account."
        : "Sign in with your staff account.";

    public string Username
    {
        get => _username;
        set { _username = value; OnPropertyChanged(); }
    }

    public string Password
    {
        get => _password;
        set { _password = value; OnPropertyChanged(); }
    }

    public string ConfirmPassword
    {
        get => _confirmPassword;
        set { _confirmPassword = value; OnPropertyChanged(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set { _statusMessage = value; OnPropertyChanged(); }
    }

    public bool IsBootstrapRequired
    {
        get => _isBootstrapRequired;
        private set
        {
            _isBootstrapRequired = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SubmitLabel));
            OnPropertyChanged(nameof(Instructions));
            OnPropertyChanged(nameof(PasswordHint));
        }
    }

    public async Task InitializeAsync()
    {
        try { IsBootstrapRequired = !await _users.HasAnyUsersAsync(); }
        catch (Exception)
        {
            StatusMessage = "The user database is unavailable. Check the database connection and try again.";
        }
    }

    private async Task SubmitAsync()
    {
        StatusMessage = string.Empty;
        if (!ValidateInputs()) return;
        try
        {
            if (IsBootstrapRequired)
            {
                await CreateInitialAdministratorAsync();
                return;
            }

            var normalizedUsername = Username.Trim();
            var user = await _users.GetByUsernameAsync(normalizedUsername);
            if (user is null || !user.IsActive)
            {
                StatusMessage = "Login details are incorrect.";
                return;
            }

            if (user.LockedUntilUtc > DateTime.UtcNow)
            {
                StatusMessage = "This account is temporarily locked. Try again later.";
                return;
            }

            if (!_passwordHasher.Verify(Password, user.PasswordHash, user.PasswordSalt, user.PasswordIterations))
            {
                user.FailedLoginAttempts++;
                if (user.FailedLoginAttempts >= MaxFailedAttempts)
                {
                    user.FailedLoginAttempts = 0;
                    user.LockedUntilUtc = DateTime.UtcNow.Add(LockoutDuration);
                }
                await _users.SaveChangesAsync();
                StatusMessage = "Login details are incorrect.";
                Password = string.Empty;
                return;
            }

            user.FailedLoginAttempts = 0;
            user.LockedUntilUtc = null;
            user.LastLoginUtc = DateTime.UtcNow;
            await _users.SaveChangesAsync();
            CompleteAuthentication(user);
        }
        catch (Exception)
        {
            StatusMessage = "Sign-in could not be completed. Check the database connection and try again.";
        }
    }

    private bool ValidateInputs()
    {
        if (!IsBootstrapRequired)
        {
            if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password))
            {
                StatusMessage = "Login details are incorrect.";
                return false;
            }
            return true;
        }

        if (string.IsNullOrWhiteSpace(Username))
        {
            StatusMessage = "Enter a username.";
            return false;
        }
        if (Password.Length < 12)
        {
            StatusMessage = $"Password must contain at least 12 characters. You entered {Password.Length}.";
            return false;
        }
        if (IsBootstrapRequired && string.IsNullOrEmpty(ConfirmPassword))
        {
            StatusMessage = "Enter the password again in Confirm password.";
            return false;
        }
        if (IsBootstrapRequired && Password != ConfirmPassword)
        {
            StatusMessage = "Password and Confirm password do not match.";
            return false;
        }
        return true;
    }

    private async Task CreateInitialAdministratorAsync()
    {
        var result = _passwordHasher.Hash(Password);
        var user = new UserModel
        {
            Username = Username.Trim(),
            PasswordHash = result.Hash,
            PasswordSalt = result.Salt,
            PasswordIterations = result.Iterations,
            Role = UserRole.Administrator,
            CreatedUtc = DateTime.UtcNow,
            LastLoginUtc = DateTime.UtcNow
        };
        if (!await _users.TryAddInitialAdministratorAsync(user))
        {
            IsBootstrapRequired = false;
            Password = string.Empty;
            ConfirmPassword = string.Empty;
            StatusMessage = "An account was created by another session. Sign in instead.";
            return;
        }
        CompleteAuthentication(user);
    }

    private void CompleteAuthentication(UserModel user)
    {
        Password = string.Empty;
        ConfirmPassword = string.Empty;
        _session.Start(user);
        AuthenticationSucceeded?.Invoke(this, EventArgs.Empty);
    }
}
