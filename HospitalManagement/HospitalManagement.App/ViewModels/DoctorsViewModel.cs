using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class DoctorEditorRequestedEventArgs : EventArgs
{
    public DoctorEditorRequestedEventArgs(DoctorModel? doctor) => Doctor = doctor;
    public DoctorModel? Doctor { get; }
}

public sealed class DoctorsViewModel : BaseViewModel
{
    private readonly IDoctorDataManager _doctorDataManager;
    private readonly ObservableCollection<DoctorModel> _allDoctors = new();
    private string _searchTerm = string.Empty;
    private string _statusMessage = string.Empty;
    private DoctorModel? _selectedDoctor;
    private int _loadGeneration;

    public DoctorsViewModel(IDoctorDataManager doctorDataManager)
    {
        _doctorDataManager = doctorDataManager;
        Doctors = new ObservableCollection<DoctorModel>();
        AddCommand = new RelayCommand(_ => EditorRequested?.Invoke(this, new DoctorEditorRequestedEventArgs(null)));
        EditCommand = new RelayCommand(value => EditorRequested?.Invoke(this, new DoctorEditorRequestedEventArgs((DoctorModel)value)));
        DeactivateCommand = new AsyncRelayCommand(DeactivateSelectedAsync, () => SelectedDoctor is { IsActive: true });
        ReactivateCommand = new AsyncRelayCommand(ReactivateSelectedAsync, () => SelectedDoctor is { IsActive: false });
        _ = LoadDoctorsAsync();
    }

    public ObservableCollection<DoctorModel> Doctors { get; }
    public ICommand AddCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand DeactivateCommand { get; }
    public ICommand ReactivateCommand { get; }
    public event EventHandler<DoctorEditorRequestedEventArgs>? EditorRequested;

    public string SearchTerm
    {
        get => _searchTerm;
        set { _searchTerm = value; OnPropertyChanged(); ApplyFilter(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set { _statusMessage = value; OnPropertyChanged(); }
    }

    public DoctorModel? SelectedDoctor
    {
        get => _selectedDoctor;
        set { _selectedDoctor = value; OnPropertyChanged(); CommandManager.InvalidateRequerySuggested(); }
    }

    public async Task RefreshAsync() => await LoadDoctorsAsync();

    private async Task LoadDoctorsAsync()
    {
        try
        {
            var generation = Interlocked.Increment(ref _loadGeneration);
            var doctors = (await _doctorDataManager.GetAllDoctorsAsync()).ToList();
            if (generation != _loadGeneration) return;
            _allDoctors.Clear();
            foreach (var doctor in doctors) _allDoctors.Add(doctor);
            ApplyFilter();
            StatusMessage = string.Empty;
        }
        catch
        {
            StatusMessage = "Clinicians could not be loaded. Check the database connection and try again.";
        }
    }

    private void ApplyFilter()
    {
        var term = SearchTerm.Trim();
        Doctors.Clear();
        foreach (var doctor in _allDoctors
                     .Where(doctor => term.Length == 0 ||
                     doctor.DoctorName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                     doctor.Department.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                     doctor.Specialization.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                     doctor.Email.Contains(term, StringComparison.OrdinalIgnoreCase))
                     .OrderByDescending(doctor => doctor.IsActive)
                     .ThenBy(doctor => doctor.DoctorName))
        {
            Doctors.Add(doctor);
        }
    }

    private async Task DeactivateSelectedAsync()
    {
        if (SelectedDoctor is not { IsActive: true } doctor) return;

        try
        {
            var existing = await _doctorDataManager.GetDoctorByIdAsync(doctor.Id);
            if (existing is null) { StatusMessage = "The clinician no longer exists."; return; }
            existing.IsActive = false;
            existing.IsAvailable = false;
            await _doctorDataManager.UpdateDoctorAsync(existing);
            SelectedDoctor = null;
            StatusMessage = "Clinician deactivated. Existing records were preserved.";
            await LoadDoctorsAsync();
        }
        catch
        {
            StatusMessage = "The clinician could not be deactivated. Check the database connection and try again.";
        }
    }

    private async Task ReactivateSelectedAsync()
    {
        if (SelectedDoctor is not { IsActive: false } doctor) return;

        try
        {
            var existing = await _doctorDataManager.GetDoctorByIdAsync(doctor.Id);
            if (existing is null) { StatusMessage = "The clinician no longer exists."; return; }
            existing.IsActive = true;
            existing.IsAvailable = true;
            await _doctorDataManager.UpdateDoctorAsync(existing);
            SelectedDoctor = null;
            StatusMessage = "Clinician reactivated and made available.";
            await LoadDoctorsAsync();
        }
        catch
        {
            StatusMessage = "The clinician could not be reactivated. Check the database connection and try again.";
        }
    }
}
