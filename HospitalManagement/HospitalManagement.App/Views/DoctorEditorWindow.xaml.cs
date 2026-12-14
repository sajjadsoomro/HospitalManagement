using System.Windows;
using HospitalManagement.App.ViewModels;
using HospitalManagement.Data.DataModels;

namespace HospitalManagement.App.Views;

public partial class DoctorEditorWindow : Window
{
    private readonly DoctorEditorViewModel _viewModel;

    public DoctorEditorWindow(DoctorEditorViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.Saved += HandleSaved;
        _viewModel.Cancelled += HandleCancelled;
    }

    public bool? ShowFor(DoctorModel? doctor, Window owner)
    {
        Owner = owner;
        _viewModel.Initialize(doctor);
        return ShowDialog();
    }

    private void HandleSaved(object? sender, EventArgs e) { DialogResult = true; Close(); }
    private void HandleCancelled(object? sender, EventArgs e) { DialogResult = false; Close(); }
}
