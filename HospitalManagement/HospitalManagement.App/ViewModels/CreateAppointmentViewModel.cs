using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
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

    public CreateAppointmentViewModel(IDoctorDataManager doctors, IPatientDataManager patients, IAppointmentDataManager appointments, IAuthorizationService? authorization = null, IQueueSettingsManager? settings = null)
    {
        _settings = settings;
        _doctors = doctors;
        _patients = patients;
        _appointments = appointments;
        Search = new PatientSearchViewModel(patients);
        ChooseTimeCommand = new RelayCommand(value => AppointmentTime = (TimeOnly)value);
        CanRegister = authorization?.HasPermission(AppPermission.ManagePatients) == true;
        RegisterCommand = new RelayCommand(_ => RegistrationRequested?.Invoke(), _ => CanRegister && !IsEditing);
        ChooseCommand = new RelayCommand(item =>
        {
            if (!IsEditing && item is PatientModel match) SelectedPatient = match;
        });
        ChangeCommand = new RelayCommand(_ =>
        {
            ReasonToVisit = "";
            SelectedPatient = null;
        }, _ => !IsEditing);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => SelectedPatient != null);
        CancelCommand = new RelayCommand(_ => Cancelled?.Invoke(this, EventArgs.Empty));
    }

    public ObservableCollection<DoctorModel> Doctors { get; } = new();
    public string[] Departments { get; private set; } = ["All departments"];
    private string _department = "All departments";
    public string Department
    {
        get => _department;
        set
        {
            _department = value ?? "All departments";
            if (SelectedDoctor != null && !MatchingDoctors.Contains(SelectedDoctor)) SelectedDoctor = null;
            OnPropertyChanged(nameof(Department));
            OnPropertyChanged(nameof(MatchingDoctors));
        }
    }
    public IEnumerable<DoctorModel> MatchingDoctors => _department == "All departments" ? Doctors : Doctors.Where(d => d.Department == _department);
    public ObservableCollection<TimeOnly> Suggestions { get; } = new();
    public ICommand ChooseTimeCommand { get; }
    private int _revision;
    private async Task SuggestAsync()
    {
        var version = ++_revision;
        Suggestions.Clear();
        if (SelectedDoctor is not { } doctor || AppointmentDate is not DateTime day) return;
        await _visitsGate.WaitAsync();
        try
        {
            if (version != _revision) return;
            var booked = await _appointments.BookedTimesAsync(doctor.Id, day, _editingAppointmentId);
            if (version != _revision) return;
            foreach (var time in DoctorScheduleFormatter.SuggestedTimes(doctor, day, DateTime.Now, booked))
                Suggestions.Add(TimeOnly.FromDateTime(time));
        }
        catch { StatusMessage = "Could not load time suggestions."; }
        finally { _visitsGate.Release(); }
    }
    public PatientSearchViewModel Search { get; }
    public bool CanRegister { get; }
    public ICommand RegisterCommand { get; }
    public ICommand ChooseCommand { get; }
    public ICommand ChangeCommand { get; }
    public event Action? RegistrationRequested;
    public bool Searching => SelectedPatient == null && !IsEditing;
    public bool HasPatient => SelectedPatient != null;
    public string PatientSummary => SelectedPatient is { } p ?
        $"{p.FirstName} {p.LastName} · DOB {p.DateOfBirth:dd MMM yyyy} · {p.MedicalRecordNumber}" : "";
    public string Upcoming { get; private set; } = "";
    private readonly SemaphoreSlim _visitsGate = new(1, 1);
    private async Task CheckVisitsAsync(PatientModel patient)
    {
        await _visitsGate.WaitAsync();
        try
        {
            if (patient != SelectedPatient) return;
            var next = (await _appointments.GetPatientVisitsAsync(patient.Id))
                .Where(a => a.Id != _editingAppointmentId && !a.Status.IsFinal() && a.AppointmentDateTime > DateTime.Now)
                .OrderBy(a => a.AppointmentDateTime).FirstOrDefault();
            if (patient == SelectedPatient && next != null)
                Upcoming = $"Upcoming appointment · {next.AppointmentDateTime:g} · {next.Doctor?.DoctorName}";
        }
        catch { if (patient == SelectedPatient) Upcoming = "Upcoming visits could not be checked."; }
        finally { _visitsGate.Release(); OnPropertyChanged(nameof(Upcoming)); }
    }
    public ObservableCollection<AppointmentStatus> StatusOptions { get; } = new();
    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public string TokenConfirmation { get; private set; } = "";
    public string? PrintableToken { get; private set; }
    public string TokenVisit { get; private set; } = "";
    public bool CanPrintToken => PrintableToken != null;
    public string BookingDetails { get; private set; } = "";
    public event EventHandler? Saved;
    public event EventHandler? Cancelled;

    public DateTime? AppointmentDate { get => _appointmentDate; set { if (_appointmentDate == value) return; _appointmentDate = value; OnPropertyChanged(nameof(AppointmentDate)); _ = SuggestAsync(); } }
    public TimeOnly AppointmentTime { get => _appointmentTime; set { _appointmentTime = value; OnPropertyChanged(nameof(AppointmentTime)); OnPropertyChanged(nameof(PickerTime)); } }
    public DateTime? PickerTime
    {
        get => DateTime.Today.Add(AppointmentTime.ToTimeSpan());
        set { if (value is DateTime time) AppointmentTime = TimeOnly.FromDateTime(time); }
    }
    private readonly IQueueSettingsManager? _settings;
    private QueueSettings _policy = new();
    public bool UsesTime => Status != AppointmentStatus.WalkIn;
    public bool AllowAdvance => _policy.AllowAdvance;
    public bool CanChangeDate => AllowAdvance || IsEditing;
    public string SaveLabel => UsesTime ? "Confirm appointment" : "Issue token";
    public string VisitHint => UsesTime ? (AllowAdvance ? "Choose an available time." : "Same-day bookings only.") :
        "Arrival is recorded now. The patient joins the waiting list.";
    public AppointmentStatus Status
    {
        get => _status;
        set
        {
            _status = value;
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(UsesTime));
            OnPropertyChanged(nameof(SaveLabel));
            OnPropertyChanged(nameof(VisitHint));
        }
    }

    private bool _forcedWalkIn;
    private void ApplyMode()
    {
        if (IsEditing) return;
        var mode = _policy.ForDoctor(SelectedDoctor?.Id ?? 0);
        var previous = _forcedWalkIn ? AppointmentStatus.Scheduled : Status;
        _forcedWalkIn = mode == BookingMode.WalkIn;
        StatusOptions.Clear();
        if (mode != BookingMode.WalkIn)
        {
            StatusOptions.Add(AppointmentStatus.Scheduled);
            StatusOptions.Add(AppointmentStatus.Pending);
        }
        if (mode != BookingMode.Scheduled) StatusOptions.Add(AppointmentStatus.WalkIn);
        Status = StatusOptions.Contains(previous) ? previous : StatusOptions[0];
    }
    public PatientModel? SelectedPatient
    {
        get => _selectedPatient;
        set
        {
            _selectedPatient = value;
            Upcoming = "";
            StatusMessage = "";
            OnPropertyChanged(nameof(SelectedPatient));
            OnPropertyChanged(nameof(Upcoming));
            OnPropertyChanged(nameof(PatientSummary));
            OnPropertyChanged(nameof(Searching));
            OnPropertyChanged(nameof(HasPatient));
            CommandManager.InvalidateRequerySuggested();
            if (value != null)
            {
                SelectedDoctor ??= Doctors.FirstOrDefault(d => d.Id == value.DoctorId);
                _ = CheckVisitsAsync(value);
            }
        }
    }
    public DoctorModel? SelectedDoctor { get => _selectedDoctor; set { if (_selectedDoctor == value) return; _selectedDoctor = value; OnPropertyChanged(nameof(SelectedDoctor)); ApplyMode(); _ = SuggestAsync(); } }
    public string ReasonToVisit { get => _reasonToVisit; set { _reasonToVisit = value; OnPropertyChanged(nameof(ReasonToVisit)); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(nameof(StatusMessage)); } }
    public bool IsEditing => _editingAppointmentId.HasValue;
    public bool CanChooseInitialStatus => !IsEditing;
    public string Title => IsEditing ? "Edit appointment" : "New appointment";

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
        SelectedPatient = null;

        try
        {
            _policy = _settings == null ? new() : await _settings.ReadAsync();
            OnPropertyChanged(nameof(AllowAdvance));
            OnPropertyChanged(nameof(CanChangeDate));
            if (!_policy.AllowAdvance && !IsEditing) AppointmentDate = DateTime.Today;
            ApplyMode();
            foreach (var doctor in (await _doctors.GetAllDoctorsAsync())
                         .Where(d => (d.IsActive && d.IsAvailable) || d.Id == appointment?.DoctorId)
                         .OrderBy(d => d.DoctorName))
                Doctors.Add(doctor);
            Departments = ["All departments", .. Doctors.Select(d => d.Department).Distinct().Order()];
            OnPropertyChanged(nameof(Departments));
            Department = "All departments";
            SelectedDoctor = Doctors.FirstOrDefault(d => d.Id == (appointment?.DoctorId ?? patient?.DoctorId));
            SelectedPatient = appointment == null ? patient ?? SelectedPatient : appointment.Patient ?? await _patients.GetPatientByIdAsync(appointment.PatientId);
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
        if (UsesTime && !_policy.AllowAdvance && AppointmentDate != DateTime.Today)
        {
            StatusMessage = "Advance booking is disabled. Choose today.";
            return;
        }
        if (UsesTime && AppointmentDate is null) { StatusMessage = "Select an appointment date."; return; }

        var appointmentDateTime = UsesTime ? DateOnly.FromDateTime(AppointmentDate!.Value).ToDateTime(AppointmentTime) : DateTime.Now;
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
            var patientName = $"{SelectedPatient.FirstName} {SelectedPatient.LastName}";
            var doctorName = SelectedDoctor.DoctorName;
            var editableAppointment = new AppointmentModel
            {
                Id = _editingAppointmentId ?? 0,
                AppointmentDateTime = appointmentDateTime,
                Status = Status,
                DoctorId = SelectedDoctor.Id,
                PatientId = SelectedPatient.Id,
                ReasonForVisit = string.IsNullOrWhiteSpace(ReasonToVisit) ? null : ReasonToVisit.Trim()
            };
            await _visitsGate.WaitAsync();
            try
            {
                if (IsEditing) await _appointments.UpdateAppointmentAsync(editableAppointment);
                else await _appointments.AddAppointmentAsync(editableAppointment);
            }
            finally { _visitsGate.Release(); }
            TokenConfirmation = editableAppointment.QueueNumber.HasValue
                ? $"Token {editableAppointment.QueueLabel}"
                : editableAppointment.TokenAtCheckIn ? "Token issued at check-in" : "Token issued on the appointment day";
            PrintableToken = editableAppointment.QueueNumber.HasValue ? editableAppointment.QueueLabel : null;
            TokenVisit = $"{doctorName} · {editableAppointment.AppointmentDateTime:yyyy-MM-dd HH:mm}";
            BookingDetails = $"{patientName} · {TokenVisit}";
            OnPropertyChanged(nameof(CanPrintToken));
            OnPropertyChanged(nameof(TokenConfirmation));
            OnPropertyChanged(nameof(BookingDetails));
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (QueueConflictException ex) { StatusMessage = ex.Message; }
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
