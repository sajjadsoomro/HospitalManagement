using System.Windows.Controls;
using HospitalManagement.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.App.Views;

public partial class QueueSettingsView : UserControl
{
    public QueueSettingsView()
    {
        InitializeComponent();
        DataContext = App.Host.Services.GetRequiredService<QueueSettingsViewModel>();
    }
}
