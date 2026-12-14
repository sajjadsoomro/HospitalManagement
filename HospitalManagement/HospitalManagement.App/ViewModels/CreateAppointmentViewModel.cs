using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class CreateAppointmentViewModel : BaseViewModel
{
    private readonly IDoctorDataManager _doctors;
    private readonly IPatientDataManager _patients;
    private readonly IAppointmentDataManager _appointments;
    private DateTime? _appointmentDate = DateTime.Today;
    private TimeOnly _appointmentTime = new(9, 0);
    private AppointmentStatus _status = AppointmentStatus.Scheduled;
    private DoctorModel? _selectedDoctor;
    private PatientModel? _selectedPatient;
    private string _reasonToVisit = string.Empty;
    private string _statusMessage = string.Empty;
    private int? _editingAppointmentId;

    public CreateAppointmentViewModel(IDoctorDataManager doctors, IPatientDataManager patients, IAppointmentDataManager appointments)
    {
        _doctors = doctors;
        _patients = patients;
        _appointments = appointments;
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        CancelCommand = new RelayCommand(_ => Cancelled?.Invoke(this, EventArgs.Empty));
    }

    public ObservableCollection<DoctorModel> Doctors { get; } = new();
    public ObservableCollection<PatientModel> Patients { get; } = new();
    public ObservableCollection<AppointmentStatus> StatusOptions { get; } = new();
    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public event EventHandler? Saved;
    public event EventHandler? Cancelled;

    public DateTime? AppointmentDate { get => _appointmentDate; set { _appointmentDate = value; OnPropertyChanged(); } }
    public TimeOnly AppointmentTime { get => _appointmentTime; set { _appointmentTime = value; OnPropertyChanged(); } }
    public AppointmentStatus Status { get => _status; set { _status = value; OnPropertyChanged(); } }
    public PatientModel? SelectedPatient { get => _selectedPatient; set { _selectedPatient = value; OnPropertyChanged(); } }
    public DoctorModel? SelectedDoctor { get => _selectedDoctor; set { _selectedDoctor = value; OnPropertyChanged(); } }
    public string ReasonToVisit { get => _reasonToVisit; set { _reasonToVisit = value; OnPropertyChanged(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public bool IsEditing => _editingAppointmentId.HasValue;
    public bool CanChooseInitialStatus => !IsEditing;
    public string Title => IsEditing ? "Edit appointment" : "Appointment details";

    public async void Initialize(AppointmentModel? appointment, PatientModel? patient)
    {
        _editingAppointmentId = appointment?.Id;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(CanChooseInitialStatus));
        OnPropertyChanged(nameof(Title));
        StatusMessage = string.Empty;
        AppointmentDate = appointment?.AppointmentDateTime.Date ?? DateTime.Today;
        AppointmentTime = appointment is null ? new TimeOnly(9, 0) : TimeOnly.FromDateTime(appointment.AppointmentDateTime);
        Status = appointment is null
            ? AppointmentStatus.Scheduled
            : NormalizeStatus(appointment.Status);
        ReasonToVisit = appointment?.ReasonForVisit ?? string.Empty;
        StatusOptions.Clear();
        foreach (var option in new[] { AppointmentStatus.Scheduled, AppointmentStatus.Pending, AppointmentStatus.WalkIn })
            StatusOptions.Add(option);
        if (appointment is not null && !StatusOptions.Contains(appointment.Status))
            StatusOptions.Add(appointment.Status);
        Doctors.Clear();
        Patients.Clear();

        try
        {
            foreach (var doctor in (await _doctors.GetAllDoctorsAsync())
                         .Where(d => (d.IsActive && d.IsAvailable) || d.Id == appointment?.DoctorId)
                         .OrderBy(d => d.DoctorName))
                Doctors.Add(doctor);
            foreach (var availablePatient in (await _patients.GetAllPatientsAsync()).OrderBy(p => p.LastName).ThenBy(p => p.FirstName))
                Patients.Add(availablePatient);

            var patientId = appointment?.PatientId ?? patient?.Id;
            var doctorId = appointment?.DoctorId ?? patient?.DoctorId;
            SelectedPatient = patientId is int selectedPatientId ? Patients.FirstOrDefault(p => p.Id == selectedPatientId) ?? patient : null;
            SelectedDoctor = doctorId is int selectedDoctorId ? Doctors.FirstOrDefault(d => d.Id == selectedDoctorId) : null;
        }
        catch
        {
            StatusMessage = "Appointment details could not be loaded. Check the database connection and try again.";
        }
    }

    private static AppointmentStatus NormalizeStatus(AppointmentStatus status) =>
        Enum.IsDefined(status) ? status : AppointmentStatus.Pending;

    private async Task SaveAsync()
    {
        StatusMessage = string.Empty;
        if (SelectedPatient is null) { StatusMessage = "Select a patient."; return; }
        if (SelectedDoctor is null) { StatusMessage = "Select an available clinician."; return; }
        if (AppointmentDate is null) { StatusMessage = "Select an appointment date."; return; }

        var appointmentDateTime = DateOnly.FromDateTime(AppointmentDate.Value).ToDateTime(AppointmentTime);
        if (appointmentDateTime < DateTime.Now && Status != AppointmentStatus.WalkIn)
        {
            StatusMessage = "Scheduled appointments must be in the future.";
            return;
        }

        try
        {
            if (!SelectedDoctor.IsAvailableAt(appointmentDateTime))
            {
                StatusMessage = $"Choose a time during the clinician's booking hours: {SelectedDoctor.Schedule}";
                return;
            }
            var editableAppointment = new AppointmentModel
            {
                Id = _editingAppointmentId ?? 0,
                AppointmentDateTime = appointmentDateTime,
                Status = Status,
                DoctorId = SelectedDoctor.Id,
                PatientId = SelectedPatient.Id,
                ReasonForVisit = string.IsNullOrWhiteSpace(ReasonToVisit) ? null : ReasonToVisit.Trim()
            };
            if (IsEditing)
                await _appointments.UpdateAppointmentAsync(editableAppointment);
            else
                await _appointments.AddAppointmentAsync(editableAppointment);
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (AppointmentConflictException)
        {
            StatusMessage = "That clinician already has an appointment at the selected time.";
        }
        catch
        {
            StatusMessage = "The appointment could not be saved. Check the database connection and try again.";
        }
    }
}
