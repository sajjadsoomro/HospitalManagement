using System.Windows.Controls;
using HospitalManagement.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.App.Views;

public partial class AppointmentsView : UserControl
{
    private readonly AppointmentsViewModel _viewModel;

    public AppointmentsView()
    {
        InitializeComponent();
        _viewModel = App.Host.Services.GetRequiredService<AppointmentsViewModel>();
        DataContext = _viewModel;
        _viewModel.EditorRequested += HandleEditorRequested;
        var clock = new System.Windows.Threading.DispatcherTimer();
        void ScheduleMidnight()
        {
            clock.Interval = DateTime.Today.AddDays(1) - DateTime.Now + TimeSpan.FromSeconds(1);
            clock.Start();
        }
        clock.Tick += (_, _) => { _viewModel.RefreshCommand.Execute(null); ScheduleMidnight(); };
        var missed = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        missed.Tick += async (_, _) =>
        {
            if (IsVisible && System.Windows.Window.GetWindow(this)?.IsEnabled == true)
                await _viewModel.RefreshMissedAsync();
        };
        Loaded += (_, _) => { ScheduleMidnight(); missed.Start(); };
        Unloaded += (_, _) => { clock.Stop(); missed.Stop(); };
    }

    private async void HandleEditorRequested(object? sender, AppointmentEditorRequestedEventArgs e)
    {
        var editor = App.Host.Services.GetRequiredService<CreateAppointmentWindow>();
        var owner = System.Windows.Window.GetWindow(this);
        if (owner is not null && editor.ShowFor(e.Appointment, e.Patient, owner) == true)
            await _viewModel.RefreshAsync();
    }
}
