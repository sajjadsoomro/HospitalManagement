using System.Windows;
using System.Windows.Controls;
using HospitalManagement.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.App.Views;

public partial class DoctorsView : UserControl
{
    private readonly DoctorsViewModel _viewModel;

    public DoctorsView()
    {
        InitializeComponent();
        _viewModel = App.Host.Services.GetRequiredService<DoctorsViewModel>();
        DataContext = _viewModel;
        _viewModel.EditorRequested += HandleEditorRequested;
        var clock = new System.Windows.Threading.DispatcherTimer();
        void RefreshAvailability()
        {
            Clinicians.Items.Refresh();
            var now = DateTime.Now;
            clock.Interval = TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(now.Ticks % TimeSpan.TicksPerMinute);
        }
        clock.Tick += (_, _) => RefreshAvailability();
        Loaded += (_, _) => { RefreshAvailability(); clock.Start(); };
        Unloaded += (_, _) => clock.Stop();
    }

    private async void HandleEditorRequested(object? sender, DoctorEditorRequestedEventArgs e)
    {
        var editor = App.Host.Services.GetRequiredService<DoctorEditorWindow>();
        var owner = Window.GetWindow(this);
        if (owner is null) return;

        if (editor.ShowFor(e.Doctor, owner) == true)
            await _viewModel.RefreshAsync();
    }
}
