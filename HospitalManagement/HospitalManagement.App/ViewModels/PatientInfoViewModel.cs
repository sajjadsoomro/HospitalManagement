using System.Collections.ObjectModel;
using System.Net.Mail;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class PatientInfoViewModel : BaseViewModel
{
    private readonly IDoctorDataManager _doctorDataManager;
    private readonly IPatientDataManager _patientDataManager;
    private readonly PatientsViewModel _patientsViewModel;
    private readonly IAuthorizationService _authorization;
    private PatientModel _editablePatient = new();
    private PatientModel? _originalPatient;
    private PatientModel? _selectedDuplicate;
    private string _statusMessage = string.Empty;
    private bool _allowDuplicateSave;
    private readonly IAppointmentDataManager? _visits;
    public ObservableCollection<AppointmentModel> Visits { get; } = new();

    public PatientInfoViewModel(IDoctorDataManager doctorDataManager, IPatientDataManager patientDataManager,
        PatientsViewModel patientsViewModel, IAuthorizationService authorization, IAppointmentDataManager? visits = null)
    {
        _visits = visits;
        _doctorDataManager = doctorDataManager;
        _patientDataManager = patientDataManager;
        _patientsViewModel = patientsViewModel;
        _authorization = authorization;
        SaveCommand = new AsyncRelayCommand(() => SaveForAsync(false), () => CanSave && !_saving);
        SaveAndBookCommand = new AsyncRelayCommand(() => SaveForAsync(true), () => CanSave && CanBook && !_saving);
        ProceedWithDuplicateCommand = new AsyncRelayCommand(ProceedWithDuplicateAsync);
        MergeIntoSelectedCommand = new AsyncRelayCommand(MergeIntoSelectedAsync, () => SelectedDuplicate is not null);
        CancelCommand = new RelayCommand(_ => CloseWindow?.Invoke());
    }

    public ObservableCollection<DoctorModel> Doctors { get; } = new();
    public ObservableCollection<PatientModel> PotentialDuplicates { get; } = new();
    public PatientModel EditablePatient { get => _editablePatient; private set { _editablePatient = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanSave)); } }
    public PatientModel? OriginalPatient { get => _originalPatient; private set { _originalPatient = value; OnPropertyChanged(); } }
    public PatientModel? SelectedDuplicate { get => _selectedDuplicate; set { _selectedDuplicate = value; OnPropertyChanged(); CommandManager.InvalidateRequerySuggested(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public bool IsDuplicateReviewVisible => PotentialDuplicates.Count > 0;
    public bool CanSave => _authorization.HasPermission(AppPermission.ManagePatients) &&
        !string.IsNullOrWhiteSpace(EditablePatient.FirstName) && !string.IsNullOrWhiteSpace(EditablePatient.LastName) &&
        !string.IsNullOrWhiteSpace(EditablePatient.PhoneNumber) && EditablePatient.DateOfBirth.Date <= DateTime.Today &&
        EditablePatient.DateOfBirth.Date >= DateTime.Today.AddYears(-125) && EditablePatient.ConsentToTreatment;
    public Action? CloseWindow { get; set; }
    private bool _saving;
    public PatientModel? SavedPatient { get; private set; }
    public bool BookAfterSave { get; private set; }
    public bool ReturningToBooking { get; private set; }
    public bool CanBook => !ReturningToBooking && OriginalPatient is null && _authorization.HasPermission(AppPermission.ManageAppointments);
    public string SaveLabel => ReturningToBooking ? "Save & Continue" : "Save";
    public ICommand SaveAndBookCommand { get; }
    public ICommand SaveCommand { get; }

    private async Task SaveForAsync(bool book)
    {
        if (_saving) return;
        _saving = true;
        BookAfterSave = book;
        try { await SaveAsync(); }
        finally { _saving = false; }
    }
    public ICommand ProceedWithDuplicateCommand { get; }
    public ICommand MergeIntoSelectedCommand { get; }
    public ICommand CancelCommand { get; }

    public async Task InitializeAsync(PatientModel? patient, bool returning = false, DateTime? birthDate = null)
    {
        Visits.Clear();
        ReturningToBooking = returning;
        SavedPatient = null;
        BookAfterSave = false;
        OriginalPatient = patient;
        OnPropertyChanged(nameof(CanBook));
        OnPropertyChanged(nameof(SaveLabel));
        EditablePatient = patient is null ? new PatientModel { DateOfBirth = birthDate ?? DateTime.Today, MedicalRecordNumber = MedicalRecordNumberGenerator.Create() } : Copy(patient);
        PotentialDuplicates.Clear();
        SelectedDuplicate = null;
        _allowDuplicateSave = false;
        StatusMessage = string.Empty;
        OnPropertyChanged(nameof(IsDuplicateReviewVisible));
        OnPropertyChanged(nameof(CanSave));
        try { await LoadDoctorsAsync(); }
        catch { StatusMessage = "Could not load doctors."; }
        if (patient != null && _visits != null && _authorization.HasPermission(AppPermission.ReadAppointments))
        {
            try
            {
                var history = await _visits.GetPatientVisitsAsync(patient.Id);
                if (OriginalPatient == patient)
                    foreach (var visit in history) Visits.Add(visit);
            }
            catch { StatusMessage = "Appointment history could not be loaded."; }
        }
    }

    public async void Initialize(PatientModel? patient, bool returning = false, DateTime? birthDate = null) => await InitializeAsync(patient, returning, birthDate);

    private async Task SaveAsync()
    {
        try
        {
            if (!Validate()) return;
            if (!_allowDuplicateSave)
            {
                var duplicates = await _patientDataManager.FindPotentialDuplicatesAsync(EditablePatient);
                PotentialDuplicates.Clear();
                foreach (var duplicate in duplicates) PotentialDuplicates.Add(duplicate);
                OnPropertyChanged(nameof(IsDuplicateReviewVisible));
                if (PotentialDuplicates.Count > 0) { StatusMessage = "Potential duplicate records found. Review them before saving."; return; }
            }
            await PersistAsync(EditablePatient);
        }
        catch
        {
            StatusMessage = "The patient could not be saved. Check the database connection and try again.";
        }
    }

    private async Task ProceedWithDuplicateAsync() { _allowDuplicateSave = true; await SaveAsync(); }

    private async Task MergeIntoSelectedAsync()
    {
        try
        {
            if (SelectedDuplicate is null || !Validate()) return;
            var target = await _patientDataManager.GetPatientByIdAsync(SelectedDuplicate.Id);
            if (target is null) { StatusMessage = "The selected duplicate no longer exists."; return; }
            target.FirstName = EditablePatient.FirstName.Trim(); target.LastName = EditablePatient.LastName.Trim();
            target.DateOfBirth = EditablePatient.DateOfBirth; target.Gender = EditablePatient.Gender;
            target.PhoneNumber = EditablePatient.PhoneNumber.Trim(); target.Email = EditablePatient.Email?.Trim();
            target.Address = EditablePatient.Address?.Trim(); target.EmergencyContactName = EditablePatient.EmergencyContactName?.Trim();
            target.EmergencyContactRelationship = EditablePatient.EmergencyContactRelationship?.Trim();
            target.EmergencyContactPhone = EditablePatient.EmergencyContactPhone?.Trim();
            target.ConsentToTreatment = true; target.ConsentCapturedUtc ??= DateTime.UtcNow;
            await _patientDataManager.UpdatePatientAsync(target);
            SavedPatient = target;
            await _patientsViewModel.RefreshAsync(); StatusMessage = "Patient details merged into the selected existing record."; CloseWindow?.Invoke();
        }
        catch
        {
            StatusMessage = "The patient record could not be merged. Check the database connection and try again.";
        }
    }

    private async Task PersistAsync(PatientModel patient)
    {
        patient.FirstName = patient.FirstName.Trim(); patient.LastName = patient.LastName.Trim(); patient.PhoneNumber = patient.PhoneNumber.Trim();
        patient.Email = patient.Email?.Trim(); patient.Address = patient.Address?.Trim(); patient.EmergencyContactName = patient.EmergencyContactName?.Trim();
        patient.EmergencyContactRelationship = patient.EmergencyContactRelationship?.Trim(); patient.EmergencyContactPhone = patient.EmergencyContactPhone?.Trim();
        patient.ConsentCapturedUtc ??= DateTime.UtcNow;
        // Doctor records are loaded by a separate data manager/context. Persist only the
        // foreign-key value so EF does not try to update a detached Doctor entity.
        patient.DoctorId = patient.Doctor?.Id;
        patient.Doctor = null;
        if (OriginalPatient is null) await _patientDataManager.AddPatientAsync(patient); else await _patientDataManager.UpdatePatientAsync(patient);
        SavedPatient = patient;
        await _patientsViewModel.RefreshAsync(); CloseWindow?.Invoke();
    }

    private bool Validate()
    {
        if (!CanSave) { StatusMessage = "Name, date of birth, phone, and treatment consent are required."; return false; }
        if (!string.IsNullOrWhiteSpace(EditablePatient.Email))
        {
            try { _ = new MailAddress(EditablePatient.Email); }
            catch (FormatException) { StatusMessage = "Enter a valid email address or leave email blank."; return false; }
        }
        return true;
    }

    private async Task LoadDoctorsAsync()
    {
        Doctors.Clear();
        foreach (var doctor in await _doctorDataManager.GetAllDoctorsAsync()) if (doctor.IsActive) Doctors.Add(doctor);
    }

    private static PatientModel Copy(PatientModel patient) => new()
    {
        Id = patient.Id, FirstName = patient.FirstName, LastName = patient.LastName, DateOfBirth = patient.DateOfBirth,
        Gender = patient.Gender, PhoneNumber = patient.PhoneNumber, Email = patient.Email, Address = patient.Address,
        MedicalHistory = patient.MedicalHistory, MedicalRecordNumber = patient.MedicalRecordNumber,
        EmergencyContactName = patient.EmergencyContactName, EmergencyContactRelationship = patient.EmergencyContactRelationship,
        EmergencyContactPhone = patient.EmergencyContactPhone, ConsentToTreatment = patient.ConsentToTreatment,
        ConsentCapturedUtc = patient.ConsentCapturedUtc, DoctorId = patient.DoctorId, Doctor = patient.Doctor
    };
}

public static class MedicalRecordNumberGenerator
{
    public static string Create() => $"MRN-{DateTime.UtcNow:yyyy}-{Guid.NewGuid():N}"[..30].ToUpperInvariant();
}
