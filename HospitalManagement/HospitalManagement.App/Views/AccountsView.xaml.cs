using System.Windows.Controls;
using HospitalManagement.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.App.Views;

public partial class AccountsView : UserControl
{
    public AccountsView()
    {
        InitializeComponent();
        DataContext = App.Host.Services.GetRequiredService<AccountsViewModel>();
    }
}
