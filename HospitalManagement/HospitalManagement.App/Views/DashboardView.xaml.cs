using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using HospitalManagement.App.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.App.Views
{
    /// <summary>
    /// Interaction logic for DashboardView.xaml
    /// </summary>
    public partial class DashboardView : UserControl
    {
        public DashboardView()
        {
            InitializeComponent();
            var dashboard = App.Host.Services.GetRequiredService<DashboardViewModel>();
            DataContext = dashboard;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            timer.Tick += async (_, _) =>
            {
                if (IsVisible && !dashboard.IsLoading && Window.GetWindow(this)?.IsEnabled == true)
                    await dashboard.RefreshQueuesAsync();
            };
            Loaded += (_, _) => timer.Start();
            Unloaded += (_, _) => timer.Stop();
            dashboard.AppointmentRequested += () =>
            {
                var editor = App.Host.Services.GetRequiredService<CreateAppointmentWindow>();
                editor.ShowFor(null, null, Window.GetWindow(this));
            };
        }
    }
}
