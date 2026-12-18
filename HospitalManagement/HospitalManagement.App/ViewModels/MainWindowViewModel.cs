using System.Collections.ObjectModel;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Security;
using HospitalManagement.App.Styles;
using HospitalManagement.App.Views;

namespace HospitalManagement.App.ViewModels;

public sealed class MainWindowViewModel : BaseViewModel
{
    private readonly ISessionService _session;
    private TabItemModel? _selectedTab;

    public MainWindowViewModel(IAuthorizationService authorization, ISessionService session)
    {
        _session = session;
        Tabs = new ObservableCollection<TabItemModel>();
        if (authorization.HasPermission(AppPermission.ViewDashboard))
            Tabs.Add(new TabItemModel { Title = "Dashboard", Icon = "ViewDashboard", Content = new DashboardView() });
        if (authorization.HasPermission(AppPermission.ReadPatients))
            Tabs.Add(new TabItemModel { Title = "Patients", Icon = "AccountInjury", Content = new PatientsView() });
        if (authorization.HasPermission(AppPermission.ReadDoctors))
            Tabs.Add(new TabItemModel { Title = "Doctors", Icon = "Doctor", Content = new DoctorsView() });
        if (authorization.HasPermission(AppPermission.ReadAppointments))
            Tabs.Add(new TabItemModel { Title = "Appointments", Icon = "Calendar", Content = new AppointmentsView() });
        if (authorization.HasPermission(AppPermission.AdministerUsers))
            Tabs.Add(new TabItemModel { Title = "Accounts", Icon = "AccountKey", Content = new AccountsView() });

        if (authorization.HasPermission(AppPermission.ManageSettings))
            Tabs.Add(new TabItemModel { Title = "Settings", Icon = "Cog", Content = new QueueSettingsView() });
        var visits = Tabs.FirstOrDefault(t => t.Content is AppointmentsView);
        if (visits?.Content.DataContext is AppointmentsViewModel worklist)
        {
            if (Tabs.FirstOrDefault(t => t.Content is DashboardView)?.Content.DataContext is DashboardViewModel dashboard)
                dashboard.VisitsRequested += section => { worklist.Open(section); SelectedTab = visits; };
            if (Tabs.FirstOrDefault(t => t.Content is PatientsView)?.Content.DataContext is PatientsViewModel patients)
                patients.HistoryRequested = patient => { worklist.Open("All", patient); SelectedTab = visits; };
        }
        SelectedTab = Tabs.FirstOrDefault();
        LogoutCommand = new RelayCommand(_ =>
        {
            _session.End();
            LogoutRequested?.Invoke(this, EventArgs.Empty);
        });
    }

    public ObservableCollection<TabItemModel> Tabs { get; }
    public string SignedInUser => $"{_session.CurrentUser?.Username} ({_session.CurrentUser?.Role})";
    public ICommand LogoutCommand { get; }
    public event EventHandler? LogoutRequested;

    public TabItemModel? SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (_selectedTab == value) return;
            _selectedTab = value;
            OnPropertyChanged(nameof(SelectedTab));
            if (value?.Content.DataContext is DashboardViewModel dashboard && !dashboard.IsLoading)
                _ = dashboard.RefreshAsync();
            if (value?.Content.DataContext is AppointmentsViewModel visits)
                _ = visits.RefreshAsync();
        }
    }
}
