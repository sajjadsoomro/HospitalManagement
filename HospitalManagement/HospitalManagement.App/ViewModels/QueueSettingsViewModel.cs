using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.ViewModels;

public sealed class DoctorModeRow
{
    public required DoctorModel Doctor { get; init; }
    public int Selection { get; set; }
    public string[] Choices { get; } = ["Use hospital mode", "Hybrid", "Scheduled only", "Walk-in only"];
}

public sealed class QueueSettingsViewModel : BaseViewModel
{
    private readonly IQueueSettingsManager _manager;
    private readonly IDoctorDataManager _doctors;
    private bool _busy;
    private int _version;
    public string[] Modes { get; } = ["Hybrid", "Scheduled only", "Walk-in only"];
    public string[] Orders { get; } = ["Ticket number", "First come, first served", "Scheduled arrivals first"];
    public int Mode { get; set; }
    public int Order { get; set; }
    public bool Shared { get; set; }
    public bool Advance { get; set; }
    public string First { get; set; } = "";
    public string Message { get; private set; } = "";
    public bool Ready { get; private set; }
    public List<DoctorModeRow> Rows { get; private set; } = [];
    public ICommand ReloadCommand { get; }
    public ICommand SaveCommand { get; }

    public QueueSettingsViewModel(IQueueSettingsManager manager, IDoctorDataManager doctors, IAuthorizationService auth)
    {
        PermissionGuard.Demand(auth, AppPermission.ManageSettings);
        _manager = manager;
        _doctors = doctors;
        ReloadCommand = new AsyncRelayCommand(() => UpdateAsync(false), () => !_busy);
        SaveCommand = new AsyncRelayCommand(() => UpdateAsync(true), () => Ready && !_busy);
        _ = UpdateAsync(false);
    }

    private async Task UpdateAsync(bool save)
    {
        _busy = true;
        Ready = false;
        OnPropertyChanged(nameof(Ready));
        try
        {
            if (save)
            {
                var settings = new QueueSettings
                {
                    Version = _version, Mode = (BookingMode)Mode, Order = (ServingOrder)Order,
                    SharedNumbers = Shared, AllowAdvance = Advance,
                    FirstNumber = int.TryParse(First, out var first) ? first : 0,
                    Overrides = Rows.Where(r => r.Selection > 0).ToDictionary(r => r.Doctor.Id, r => (BookingMode)(r.Selection - 1))
                };
                _version = (await _manager.SaveAsync(settings)).Version;
                Message = "Settings saved.";
            }
            else
            {
                var settings = await _manager.ReadAsync();
                _version = settings.Version;
                Mode = (int)settings.Mode;
                Order = (int)settings.Order;
                Shared = settings.SharedNumbers;
                Advance = settings.AllowAdvance;
                First = settings.FirstNumber.ToString();
                Rows = (await _doctors.GetAllDoctorsAsync()).OrderBy(d => d.DoctorName).Select(d => new DoctorModeRow
                {
                    Doctor = d, Selection = settings.Overrides.TryGetValue(d.Id, out var mode) ? (int)mode + 1 : 0
                }).ToList();
                Message = "";
            }
            Ready = true;
        }
        catch (QueueConflictException ex) { Message = ex.Message; Ready = save; }
        catch { Message = "Unable to update settings. Reload and try again."; }
        finally
        {
            _busy = false;
            OnPropertyChanged();
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
