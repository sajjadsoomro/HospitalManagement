using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class DashboardViewModel : BaseViewModel
{
    private readonly IAppointmentDataManager _appointments;
    private readonly IPatientDataManager _patients;
    private readonly IDoctorDataManager _doctors;
    private readonly bool _canReadPatients;
    private readonly bool _canReadDoctors;
    private int _totalPatients;
    private int _activeClinicians;
    private int _todayAppointments;
    private int _waitingNow;
    private int _inProgressNow;
    private int _completedToday;
    private int _cancelledToday;
    private int _noShowsToday;
    private bool _isLoading;
    private string _statusMessage = string.Empty;
    private string _lastUpdated = string.Empty;
    private int _loadGeneration;

    public DashboardViewModel(
        IAppointmentDataManager appointments,
        IPatientDataManager patients,
        IDoctorDataManager doctors,
        IAuthorizationService authorization)
    {
        _appointments = appointments;
        _patients = patients;
        _doctors = doctors;
        _canReadPatients = authorization.HasPermission(AppPermission.ReadPatients);
        _canReadDoctors = authorization.HasPermission(AppPermission.ReadDoctors);
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsLoading);
        CanBookAppointment = authorization.HasPermission(AppPermission.ManageAppointments);
        NewAppointmentCommand = new RelayCommand(_ =>
        {
            if (!CanBookAppointment || IsLoading) return;
            AppointmentRequested?.Invoke();
            RefreshCommand.Execute(null);
        }, _ => CanBookAppointment && !IsLoading);
        OpenVisitsCommand = new RelayCommand(value => VisitsRequested?.Invoke((string)value));
        _ = RefreshAsync();
    }

    public ObservableCollection<AppointmentModel> TodaySchedule { get; } = new();
    public bool CanBookAppointment { get; }
    public ICommand NewAppointmentCommand { get; }
    public event Action? AppointmentRequested;
    public ICommand RefreshCommand { get; }

    public int TotalPatients { get => _totalPatients; private set { _totalPatients = value; OnPropertyChanged(); } }
    public int ActiveClinicians { get => _activeClinicians; private set { _activeClinicians = value; OnPropertyChanged(); } }
    public int TodayAppointments { get => _todayAppointments; private set { _todayAppointments = value; OnPropertyChanged(); } }
    public int WaitingNow { get => _waitingNow; private set { _waitingNow = value; OnPropertyChanged(); } }
    public int InProgressNow { get => _inProgressNow; private set { _inProgressNow = value; OnPropertyChanged(); } }
    public int CompletedToday { get => _completedToday; private set { _completedToday = value; OnPropertyChanged(); } }
    public int CancelledToday { get => _cancelledToday; private set { _cancelledToday = value; OnPropertyChanged(); } }
    public int NoShowsToday { get => _noShowsToday; private set { _noShowsToday = value; OnPropertyChanged(); } }
    public string PatientTotalDisplay => _canReadPatients ? TotalPatients.ToString("N0") : "Restricted";
    public string ClinicianTotalDisplay => _canReadDoctors ? ActiveClinicians.ToString("N0") : "Restricted";
    public bool IsLoading { get => _isLoading; private set { _isLoading = value; OnPropertyChanged(); CommandManager.InvalidateRequerySuggested(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public string LastUpdated { get => _lastUpdated; private set { _lastUpdated = value; OnPropertyChanged(); } }

    public ICommand OpenVisitsCommand { get; }
    public event Action<string>? VisitsRequested;
    public int NeedsReviewCount { get; private set; }

    public bool CanSeeQueues => _canReadDoctors;
    public IReadOnlyList<DoctorQueue> Queues { get; private set; } = [];
    private DateTime _loadedDay;
    public Task RefreshAsync() => ReloadAsync(false);
    public Task RefreshQueuesAsync() => ReloadAsync(_loadedDay == DateTime.Today);

    private async Task ReloadAsync(bool live)
    {
        var generation = Interlocked.Increment(ref _loadGeneration);
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var appointments = live ? await _appointments.GetTodayAsync() : (await _appointments.GetAllAppointmentsAsync())
                .Where(a => a is not null).Cast<AppointmentModel>().ToList();
            var now = DateTime.Now;
            var today = now.Date;
            var tomorrow = today.AddDays(1);
            var todayItems = appointments.Where(a => a.AppointmentDateTime >= today && a.AppointmentDateTime < tomorrow)
                .OrderBy(a => a.Status == AppointmentStatus.InProgress ? 0 : a.Status.IsFinal() ? 2 : 1)
                .ThenBy(a => a.QueueRank)
                .ThenBy(a => a.QueueNumber ?? int.MaxValue)
                .ThenBy(a => a.AppointmentDateTime)
                .ThenBy(a => a.Id).ToList();

            var patientCount = !live && _canReadPatients ? await _patients.CountAsync() : TotalPatients;
            var clinicians = _canReadDoctors ? (await _doctors.GetAllDoctorsAsync()).ToList() : [];
            if (generation != _loadGeneration) return;

            _loadedDay = today;
            Queues = DoctorQueue.Build(clinicians, todayItems, today);
            OnPropertyChanged(nameof(Queues));
            if (!live) NeedsReviewCount = appointments.Count(a => a.NeedsReview(today));
            OnPropertyChanged(nameof(NeedsReviewCount));
            TotalPatients = patientCount;
            ActiveClinicians = clinicians.Count(d => d.IsActive);
            TodayAppointments = todayItems.Count;
            WaitingNow = todayItems.Count(a => DoctorQueue.IsWaiting(a.Status));
            InProgressNow = todayItems.Count(a => a.Status == AppointmentStatus.InProgress);
            CompletedToday = todayItems.Count(a => a.Status == AppointmentStatus.Completed);
            CancelledToday = todayItems.Count(a => a.Status == AppointmentStatus.Cancelled);
            NoShowsToday = todayItems.Count(a => a.Status == AppointmentStatus.NoShow);

            OnPropertyChanged(nameof(PatientTotalDisplay));
            OnPropertyChanged(nameof(ClinicianTotalDisplay));

            TodaySchedule.Clear();
            foreach (var appointment in todayItems) TodaySchedule.Add(appointment);
            LastUpdated = $"Updated {DateTime.Now:HH:mm:ss} · Refreshes every 15 seconds";
        }
        catch
        {
            LastUpdated = "Refresh failed · Queue may be out of date";
            StatusMessage = "Queue may be out of date. Check the database connection and try again.";
        }
        finally
        {
            if (generation == _loadGeneration) IsLoading = false;
        }
    }

}
