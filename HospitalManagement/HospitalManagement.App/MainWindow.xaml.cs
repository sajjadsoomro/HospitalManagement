using System.Windows;
using HospitalManagement.App.Security;
using HospitalManagement.App.ViewModels;
using HospitalManagement.App.Views;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.App;

public partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;
    private readonly ISessionService _session;

    public MainWindow(MainWindowViewModel viewModel, ISessionService session)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _session = session;
        DataContext = viewModel;
        _viewModel.LogoutRequested += HandleLogoutRequested;
        _session.SessionExpired += HandleSessionExpired;
        PreviewKeyDown += (_, _) => _session.RecordActivity();
        PreviewMouseDown += (_, _) => _session.RecordActivity();
    }

    private void HandleSessionExpired(object? sender, EventArgs e) => Dispatcher.Invoke(() => ReturnToLogin(true));
    private void HandleLogoutRequested(object? sender, EventArgs e) => ReturnToLogin(false);

    private void ReturnToLogin(bool expired)
    {
        _viewModel.LogoutRequested -= HandleLogoutRequested;
        _session.SessionExpired -= HandleSessionExpired;
        Hide();
        var login = App.Host.Services.GetRequiredService<LoginWindow>();
        if (expired)
            MessageBox.Show("Your session expired due to inactivity. Sign in again.", "Session expired",
                MessageBoxButton.OK, MessageBoxImage.Information);

        if (login.ShowDialog() == true)
        {
            var replacement = App.Host.Services.GetRequiredService<MainWindow>();
            Application.Current.MainWindow = replacement;
            replacement.Show();
        }
        Close();
    }
}
