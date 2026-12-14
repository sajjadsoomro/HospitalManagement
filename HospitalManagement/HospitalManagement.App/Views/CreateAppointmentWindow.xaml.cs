using System.Windows;
using HospitalManagement.App.ViewModels;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.Views;

public partial class CreateAppointmentWindow : Window
{
    private readonly CreateAppointmentViewModel _viewModel;

    public CreateAppointmentWindow(CreateAppointmentViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.Saved += HandleSaved;
        _viewModel.Cancelled += HandleCancelled;
    }

    public bool? ShowFor(AppointmentModel? appointment, PatientModel? patient, Window owner)
    {
        Owner = owner;
        _viewModel.Initialize(appointment, patient);
        return ShowDialog();
    }

    private void HandleSaved(object? sender, EventArgs e) { DialogResult = true; Close(); }
    private void HandleCancelled(object? sender, EventArgs e) { DialogResult = false; Close(); }
}
