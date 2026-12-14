using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class DashboardStatusSummary
{
    public required string Label { get; init; }
    public required string Color { get; init; }
    public int Count { get; init; }
    public int Total { get; init; }
    public double Percentage => Total == 0 ? 0 : Count * 100d / Total;
    public string PercentageLabel => $"{Percentage:0}%";
}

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
    private int _upcomingSevenDays;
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
        OpenVisitsCommand = new RelayCommand(value => VisitsRequested?.Invoke((string)value));
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsLoading);
        _ = RefreshAsync();
    }

    public ObservableCollection<AppointmentModel> TodaySchedule { get; } = new();
    public ObservableCollection<AppointmentModel> UpcomingAppointments { get; } = new();
    public ObservableCollection<DashboardStatusSummary> TodayStatus { get; } = new();
    public ICommand RefreshCommand { get; }

    public int TotalPatients { get => _totalPatients; private set { _totalPatients = value; OnPropertyChanged(); } }
    public int ActiveClinicians { get => _activeClinicians; private set { _activeClinicians = value; OnPropertyChanged(); } }
    public int TodayAppointments { get => _todayAppointments; private set { _todayAppointments = value; OnPropertyChanged(); } }
    public int WaitingNow { get => _waitingNow; private set { _waitingNow = value; OnPropertyChanged(); } }
    public int InProgressNow { get => _inProgressNow; private set { _inProgressNow = value; OnPropertyChanged(); } }
    public int CompletedToday { get => _completedToday; private set { _completedToday = value; OnPropertyChanged(); } }
    public int CancelledToday { get => _cancelledToday; private set { _cancelledToday = value; OnPropertyChanged(); } }
    public int NoShowsToday { get => _noShowsToday; private set { _noShowsToday = value; OnPropertyChanged(); } }
    public int UpcomingSevenDays { get => _upcomingSevenDays; private set { _upcomingSevenDays = value; OnPropertyChanged(); } }
    public string PatientTotalDisplay => _canReadPatients ? TotalPatients.ToString("N0") : "Restricted";
    public string ClinicianTotalDisplay => _canReadDoctors ? ActiveClinicians.ToString("N0") : "Restricted";
    public bool IsLoading { get => _isLoading; private set { _isLoading = value; OnPropertyChanged(); CommandManager.InvalidateRequerySuggested(); } }
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public string LastUpdated { get => _lastUpdated; private set { _lastUpdated = value; OnPropertyChanged(); } }

    public ICommand OpenVisitsCommand { get; }
    public event Action<string>? VisitsRequested;
    public int NeedsReviewCount { get; private set; }

    public async Task RefreshAsync()
    {
        var generation = Interlocked.Increment(ref _loadGeneration);
        IsLoading = true;
        StatusMessage = string.Empty;
        try
        {
            var appointments = (await _appointments.GetAllAppointmentsAsync())
                .Where(a => a is not null).Cast<AppointmentModel>().ToList();
            var now = DateTime.Now;
            var today = now.Date;
            var tomorrow = today.AddDays(1);
            var nextWeek = today.AddDays(8);
            var todayItems = appointments.Where(a => a.AppointmentDateTime >= today && a.AppointmentDateTime < tomorrow)
                .OrderBy(a => a.AppointmentDateTime).ToList();

            var patientCount = _canReadPatients ? (await _patients.GetAllPatientsAsync()).Count() : 0;
            var clinicianCount = _canReadDoctors ? (await _doctors.GetAllDoctorsAsync()).Count(d => d.IsActive) : 0;
            if (generation != _loadGeneration) return;

            NeedsReviewCount = appointments.Count(a => a.NeedsReview(today));
            OnPropertyChanged(nameof(NeedsReviewCount));
            TotalPatients = patientCount;
            ActiveClinicians = clinicianCount;
            TodayAppointments = todayItems.Count;
            WaitingNow = todayItems.Count(a => a.Status is AppointmentStatus.CheckedIn or AppointmentStatus.WalkIn or AppointmentStatus.Active);
            InProgressNow = todayItems.Count(a => a.Status == AppointmentStatus.InProgress);
            CompletedToday = todayItems.Count(a => a.Status == AppointmentStatus.Completed);
            CancelledToday = todayItems.Count(a => a.Status == AppointmentStatus.Cancelled);
            NoShowsToday = todayItems.Count(a => a.Status == AppointmentStatus.NoShow);
            UpcomingSevenDays = appointments.Count(a => a.AppointmentDateTime >= tomorrow && a.AppointmentDateTime < nextWeek
                && a.Status is not AppointmentStatus.Cancelled and not AppointmentStatus.Completed and not AppointmentStatus.NoShow);
            OnPropertyChanged(nameof(PatientTotalDisplay));
            OnPropertyChanged(nameof(ClinicianTotalDisplay));

            TodaySchedule.Clear();
            foreach (var appointment in todayItems) TodaySchedule.Add(appointment);
            UpcomingAppointments.Clear();
            foreach (var appointment in appointments
                         .Where(a => a.AppointmentDateTime >= now && a.Status is not AppointmentStatus.Cancelled and not AppointmentStatus.Completed and not AppointmentStatus.NoShow)
                         .OrderBy(a => a.AppointmentDateTime).Take(8))
                UpcomingAppointments.Add(appointment);

            TodayStatus.Clear();
            AddStatus("Scheduled", "#5B67D8", todayItems.Count(a => a.Status is AppointmentStatus.Scheduled or AppointmentStatus.Pending), todayItems.Count);
            AddStatus("Waiting", "#F59E0B", WaitingNow, todayItems.Count);
            AddStatus("In progress", "#0EA5A4", InProgressNow, todayItems.Count);
            AddStatus("Completed", "#16A36A", CompletedToday, todayItems.Count);
            AddStatus("Cancelled", "#DC5A5A", CancelledToday, todayItems.Count);
            AddStatus("No show", "#7C6F9E", NoShowsToday, todayItems.Count);
            LastUpdated = $"Updated {DateTime.Now:HH:mm}";
        }
        catch
        {
            StatusMessage = "Dashboard data could not be loaded. Check the database connection and try again.";
        }
        finally
        {
            if (generation == _loadGeneration) IsLoading = false;
        }
    }

    private void AddStatus(string label, string color, int count, int total) =>
        TodayStatus.Add(new DashboardStatusSummary { Label = label, Color = color, Count = count, Total = total });
}
