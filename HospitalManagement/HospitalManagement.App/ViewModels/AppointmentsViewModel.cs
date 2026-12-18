using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class AppointmentEditorRequestedEventArgs : EventArgs
{
    public AppointmentEditorRequestedEventArgs(AppointmentModel? appointment = null, PatientModel? patient = null)
    {
        Appointment = appointment;
        Patient = patient;
    }
    public AppointmentModel? Appointment { get; }
    public PatientModel? Patient { get; }
}

public sealed class AppointmentsViewModel : BaseViewModel
{
    private readonly IAppointmentDataManager _appointments;
    private readonly bool _canManageAppointments;
    private AppointmentModel? _selectedAppointment;
    private string _statusMessage = string.Empty;

    public AppointmentsViewModel(IAppointmentDataManager appointments, IAuthorizationService authorization)
    {
        _appointments = appointments;
        _canManageAppointments = authorization.HasPermission(AppPermission.ManageAppointments);
        _administrator = authorization.HasPermission(AppPermission.AdministerUsers);
        PreviousCommand = new RelayCommand(_ => { _page--; Apply(); }, _ => _page > 1);
        NextCommand = new RelayCommand(_ => { _page++; Apply(); }, _ => _page < _pages);
        ResetCommand = new RelayCommand(_ => Open("All"));
        OutcomeCommand = new AsyncRelayCommand(RecordAsync, () => CanReview);
        ChangesCommand = new AsyncRelayCommand(ShowChangesAsync, () => SelectedAppointment != null && authorization.HasPermission(AppPermission.ReadPatients));
        FollowUpCommand = new RelayCommand(_ => EditorRequested?.Invoke(this,
            new AppointmentEditorRequestedEventArgs(patient: _profile ?? SelectedAppointment?.Patient)),
            _ => _canManageAppointments && (_profile ?? SelectedAppointment?.Patient) != null);
        AddCommand = new RelayCommand(_ => EditorRequested?.Invoke(this, new AppointmentEditorRequestedEventArgs()), _ => _canManageAppointments);
        EditCommand = new RelayCommand(_ => EditorRequested?.Invoke(this, new AppointmentEditorRequestedEventArgs(SelectedAppointment)),
            _ => _canManageAppointments && SelectedAppointment is { } a && a.Status is AppointmentStatus.Pending or AppointmentStatus.Scheduled && !a.NeedsReview(DateTime.Today));
        RefreshCommand = new RelayCommand(_ => _ = RefreshAsync());
        ConfirmCommand = new RelayCommand(_ => _ = ChangeStatusAsync(AppointmentStatus.Scheduled), _ => CanChangeTo(AppointmentStatus.Scheduled));
        CheckInCommand = new RelayCommand(_ => _ = ChangeStatusAsync(AppointmentStatus.CheckedIn), _ => CanChangeTo(AppointmentStatus.CheckedIn));
        StartCommand = new RelayCommand(_ => _ = ChangeStatusAsync(AppointmentStatus.InProgress), _ => CanChangeTo(AppointmentStatus.InProgress));
        CompleteCommand = new RelayCommand(_ => _ = ChangeStatusAsync(AppointmentStatus.Completed), _ => CanChangeTo(AppointmentStatus.Completed));
        NoShowCommand = new RelayCommand(_ => _ = ChangeStatusAsync(AppointmentStatus.NoShow), _ => CanChangeTo(AppointmentStatus.NoShow));
        CancelCommand = new RelayCommand(_ => _ = ChangeStatusAsync(AppointmentStatus.Cancelled), _ => CanChangeTo(AppointmentStatus.Cancelled));
        _ = RefreshAsync();
    }

    public ObservableCollection<AppointmentModel> Appointments { get; } = new();
    public ICommand AddCommand { get; }
    public ICommand EditCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ConfirmCommand { get; }
    public ICommand CheckInCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand CompleteCommand { get; }
    public ICommand NoShowCommand { get; }
    public ICommand CancelCommand { get; }
    public event EventHandler<AppointmentEditorRequestedEventArgs>? EditorRequested;
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }

    public AppointmentModel? SelectedAppointment
    {
        get => _selectedAppointment;
        set
        {
            _selectedAppointment = value;
            Note = ChangeText = "";
            Outcome = null;
            OnPropertyChanged(nameof(SelectedAppointment));
            OnPropertyChanged(nameof(CanReview));
            OnPropertyChanged(nameof(Note));
            OnPropertyChanged(nameof(Outcome));
            OnPropertyChanged(nameof(ChangeText));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    private List<AppointmentModel> _all = [];
    private int _page = 1, _pages = 1;
    private string _section = "Today", _filter = "All statuses", _patient = "", _doctor = "";
    private DateTime? _from, _through;
    private PatientModel? _profile;
    private bool _loading;
    public string[] Sections { get; } = ["Today", "Upcoming", "Needs Review", "History", "All"];
    public string[] Filters { get; } = ["All statuses", "Waiting", "Exceptions", .. Enum.GetNames<AppointmentStatus>()];
    public string Section { get => _section; set { if (value is null) return; _section = value; ResetPage(); OnPropertyChanged(nameof(Section)); } }
    public string Filter { get => _filter; set { _filter = value; ResetPage(); OnPropertyChanged(nameof(Filter)); } }
    public string PatientFilter { get => _patient; set { _patient = value; ResetPage(); OnPropertyChanged(nameof(PatientFilter)); } }
    public string DoctorFilter { get => _doctor; set { _doctor = value; ResetPage(); OnPropertyChanged(nameof(DoctorFilter)); } }
    public DateTime? From { get => _from; set { _from = value; ResetPage(); OnPropertyChanged(nameof(From)); } }
    public DateTime? Through { get => _through; set { _through = value; ResetPage(); OnPropertyChanged(nameof(Through)); } }
    public string Heading => _profile == null ? "Appointments" : $"History · {_profile.FirstName} {_profile.LastName}";
    public ICommand PreviousCommand { get; }
    public ICommand NextCommand { get; }
    public ICommand ResetCommand { get; }
    public ICommand OutcomeCommand { get; }
    public ICommand ChangesCommand { get; }
    public ICommand FollowUpCommand { get; }
    public string Note { get; set; } = "";
    public AppointmentStatus[] Outcomes { get; } = [AppointmentStatus.Completed, AppointmentStatus.NoShow, AppointmentStatus.Cancelled];
    public AppointmentStatus? Outcome { get; set; }
    public bool CanReview => _canManageAppointments && SelectedAppointment is { } a &&
        (a.NeedsReview(DateTime.Today) || (_administrator && a.Status.IsFinal() && a.AppointmentDateTime.Date <= DateTime.Today));
    private readonly bool _administrator;
    public string ChangeText { get; private set; } = "";

    public void Open(string section, PatientModel? patient = null)
    {
        _profile = patient;
        OnPropertyChanged(nameof(Heading));
        From = null;
        Through = section == "Next week" ? DateTime.Today.AddDays(7) : null;
        DoctorFilter = PatientFilter = "";
        Filter = Filters.Contains(section) ? section : Filters[0];
        Section = section == "Next week" ? "Upcoming" : Sections.Contains(section) ? section : "Today";
        _ = RefreshAsync();
    }

    private void ResetPage() { _page = 1; Apply(); }
    private void Apply()
    {
        var today = DateTime.Today;
        var rows = _all.Where(a => Section switch
        {
            "Today" => a.AppointmentDateTime.Date == today,
            "Upcoming" => a.AppointmentDateTime.Date > today && !a.Status.IsFinal(),
            "Needs Review" => a.NeedsReview(today),
            "History" => a.Status.IsFinal(),
            _ => true
        }).Where(a => (_profile is null || a.PatientId == _profile.Id) &&
            (From is null || a.AppointmentDateTime.Date >= From) &&
            (Through is null || a.AppointmentDateTime.Date <= Through) &&
            $"{a.Patient?.FirstName} {a.Patient?.LastName} {a.Patient?.MedicalRecordNumber}".Contains(PatientFilter.Trim(), StringComparison.OrdinalIgnoreCase) &&
            (a.Doctor?.DoctorName ?? "").Contains(DoctorFilter.Trim(), StringComparison.OrdinalIgnoreCase))
          .Where(a => Filter switch
          {
              "All statuses" => true,
              "Waiting" => a.Status is AppointmentStatus.CheckedIn or AppointmentStatus.Active or AppointmentStatus.WalkIn,
              "Exceptions" => a.Status is AppointmentStatus.Cancelled or AppointmentStatus.NoShow,
              _ => a.Status.ToString() == Filter
          }).ToList();
        if (Section == "Today") rows = rows.OrderBy(a => a.Status == AppointmentStatus.InProgress ? 0 : a.Status.IsFinal() ? 2 : 1)
            .ThenBy(a => a.QueueRank).ThenBy(a => a.QueueNumber ?? int.MaxValue).ToList();
        if (Section is "History" or "All") rows.Reverse();
        _pages = Math.Max(1, (rows.Count + 24) / 25);
        _page = Math.Clamp(_page, 1, _pages);
        Appointments.Clear();
        foreach (var a in rows.Skip((_page - 1) * 25).Take(25)) Appointments.Add(a);
        SelectedAppointment = Appointments.FirstOrDefault();
        StatusMessage = $"{rows.Count} appointments · Page {_page} of {_pages}";
    }

    private async Task RecordAsync()
    {
        if (!CanReview || SelectedAppointment is not { } a || Outcome is not { } outcome ||
            !a.CanRecordOutcome(outcome, Note, _administrator, DateTime.Today))
        {
            StatusMessage = "Choose a different outcome and enter a reason.";
            return;
        }
        try
        {
            await _appointments.RecordOutcomeAsync(a.Id, a.Status, outcome, Note);
            await RefreshAsync();
        }
        catch { StatusMessage = "Outcome not recorded. Refresh and check the visit."; }
    }

    private async Task ShowChangesAsync()
    {
        if (SelectedAppointment is not { } a) return;
        try
        {
            var changes = await _appointments.GetChangesAsync(a.Id);
            if (SelectedAppointment != a) return;
            ChangeText = changes.Count == 0 ? "No changes recorded since tracking began." :
                string.Join(Environment.NewLine, changes.Select(c =>
                $"{c.ChangedUtc:g} UTC · {c.Username} · {c.PreviousStatus} → {c.Status} · " +
                (c.PreviousTime.HasValue ? $"{c.PreviousTime:g} (doctor {c.PreviousDoctorId}) → " : "") +
                $"{c.VisitTime:g} (doctor {c.DoctorId}) · {c.Note}"));
            OnPropertyChanged(nameof(ChangeText));
        }
        catch { StatusMessage = "Change history could not be loaded."; }
    }

    public async Task RefreshMissedAsync()
    {
        var now = DateTime.Now;
        if (_loading || !_all.Any(a => a.Status == AppointmentStatus.Scheduled &&
            a.AppointmentDateTime >= now.Date && a.AppointmentDateTime < now)) return;
        _loading = true;
        try
        {
            var today = await _appointments.GetTodayAsync();
            if (!string.IsNullOrEmpty(Note) || Outcome != null || !string.IsNullOrEmpty(ChangeText)) return;
            var statuses = today.ToDictionary(a => a.Id, a => a.Status);
            if (!_all.Any(a => a.Status == AppointmentStatus.Scheduled &&
                statuses.TryGetValue(a.Id, out var status) && status != a.Status)) return;
            var selected = SelectedAppointment?.Id;
            _all = _all.Where(a => a.AppointmentDateTime.Date != now.Date && !statuses.ContainsKey(a.Id))
                .Concat(today).OrderBy(a => a.AppointmentDateTime).ThenBy(a => a.Id).ToList();
            Apply();
            SelectedAppointment = Appointments.FirstOrDefault(a => a.Id == selected);
        }
        catch { StatusMessage = "Unable to update missed appointments. Refresh and try again."; }
        finally { _loading = false; }
    }

    public async Task RefreshAsync()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            _all = (await _appointments.GetAllAppointmentsAsync()).OfType<AppointmentModel>()
                .OrderBy(a => a.AppointmentDateTime).ThenBy(a => a.Id).ToList();
            Apply();
        }
        catch
        {
            _all.Clear();
            Apply();
            StatusMessage = "Appointments could not be loaded.";
        }
        finally { _loading = false; }
    }

    private bool CanChangeTo(AppointmentStatus status) => _canManageAppointments && SelectedAppointment is not null
        && AppointmentLifecycle.CanTransitionOn(SelectedAppointment, status, DateTime.Today);

    private async Task ChangeStatusAsync(AppointmentStatus status)
    {
        if (SelectedAppointment is null) return;
        try
        {
            await _appointments.UpdateStatusAsync(SelectedAppointment.Id, status);
            StatusMessage = $"Appointment marked {status}.";
            await RefreshAsync();
        }
        catch (QueueConflictException ex) { StatusMessage = ex.Message; }
        catch { StatusMessage = "Status could not be changed. Refresh and try again."; }
    }
}
