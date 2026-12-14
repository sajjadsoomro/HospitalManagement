using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class AccountsViewModel : BaseViewModel
{
    private readonly IUserAccountService _accounts;
    private string _username = string.Empty, _password = string.Empty, _statusMessage = string.Empty;
    private UserRole _selectedRole = UserRole.Doctor;
    private DoctorModel? _selectedDoctor;
    private int? _editingAccountId;

    public AccountsViewModel(IUserAccountService accounts, IDoctorDataManager doctors)
    {
        _accounts = accounts;
        Roles = Enum.GetValues<UserRole>();
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        EditCommand = new RelayCommand(value => BeginEdit((UserModel)value));
        CancelEditCommand = new RelayCommand(_ => CancelEdit());
        ToggleActiveCommand = new RelayCommand(async value => await ToggleActiveAsync((UserModel)value));
        UnlockCommand = new RelayCommand(async value => await UnlockAsync((UserModel)value));
        _ = InitializeAsync(doctors);
    }

    public ObservableCollection<UserModel> Accounts { get; } = new();
    public ObservableCollection<DoctorModel> Doctors { get; } = new();
    public IReadOnlyList<UserRole> Roles { get; }
    public ICommand SaveCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand CancelEditCommand { get; }
    public ICommand ToggleActiveCommand { get; }
    public ICommand UnlockCommand { get; }
    public bool IsEditing => _editingAccountId is not null;
    public string SubmitLabel => IsEditing ? "Update account" : "Create account";
    public string PasswordHint => IsEditing ? "New password (leave blank to keep current)" : "Temporary password (12+ characters)";
    public string Username { get => _username; set { _username = value; OnPropertyChanged(); } }
    public string Password { get => _password; set { _password = value; OnPropertyChanged(); } }
    public UserRole SelectedRole
    {
        get => _selectedRole;
        set
        {
            _selectedRole = value;
            if (value != UserRole.Doctor) SelectedDoctor = null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDoctorRole));
        }
    }
    public bool IsDoctorRole => SelectedRole == UserRole.Doctor;
    public DoctorModel? SelectedDoctor { get => _selectedDoctor; set { _selectedDoctor = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }

    private async Task InitializeAsync(IDoctorDataManager doctors)
    {
        try
        {
            foreach (var doctor in await doctors.GetAllDoctorsAsync()) Doctors.Add(doctor);
            await RefreshAsync();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    private async Task SaveAsync()
    {
        try
        {
            if (_editingAccountId is int accountId)
            {
                await _accounts.UpdateAsync(accountId, Username, Password, SelectedRole, SelectedDoctor?.Id);
                StatusMessage = "Account updated successfully.";
            }
            else
            {
                await _accounts.CreateAsync(Username, Password, SelectedRole, SelectedDoctor?.Id);
                StatusMessage = "Account created successfully.";
            }
            ClearForm(); await RefreshAsync();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }

    private void BeginEdit(UserModel user)
    {
        _editingAccountId = user.Id; Username = user.Username; Password = string.Empty; SelectedRole = user.Role;
        SelectedDoctor = user.DoctorId is int doctorId ? Doctors.FirstOrDefault(doctor => doctor.Id == doctorId) : null;
        StatusMessage = "Editing account. Leave the password blank to keep the current password.";
        NotifyEditState();
    }

    private void CancelEdit() { ClearForm(); StatusMessage = "Edit cancelled."; }
    private void ClearForm()
    {
        _editingAccountId = null; Username = string.Empty; Password = string.Empty; SelectedRole = UserRole.Doctor; SelectedDoctor = null; NotifyEditState();
    }
    private void NotifyEditState() { OnPropertyChanged(nameof(IsEditing)); OnPropertyChanged(nameof(SubmitLabel)); OnPropertyChanged(nameof(PasswordHint)); }

    private async Task ToggleActiveAsync(UserModel user)
    { try { await _accounts.SetActiveAsync(user.Id, !user.IsActive); StatusMessage = user.IsActive ? "Account deactivated." : "Account activated."; await RefreshAsync(); } catch (Exception ex) { StatusMessage = ex.Message; } }
    private async Task UnlockAsync(UserModel user)
    { try { await _accounts.UnlockAsync(user.Id); StatusMessage = "Account unlocked."; await RefreshAsync(); } catch (Exception ex) { StatusMessage = ex.Message; } }
    private async Task RefreshAsync()
    { Accounts.Clear(); foreach (var account in await _accounts.GetAllAsync()) Accounts.Add(account); }
}
