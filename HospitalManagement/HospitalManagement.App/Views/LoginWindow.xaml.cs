using System.Windows;
using HospitalManagement.App.ViewModels;

namespace HospitalManagement.App.Views;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel _viewModel;

    public LoginWindow(LoginViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += async (_, _) => await _viewModel.InitializeAsync();
        _viewModel.AuthenticationSucceeded += HandleAuthenticationSucceeded;
    }

    private void HandleAuthenticationSucceeded(object? sender, EventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
