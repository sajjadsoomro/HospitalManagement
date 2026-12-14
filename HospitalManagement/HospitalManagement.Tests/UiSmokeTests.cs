using System.Windows;
using System.Windows.Controls;
using HospitalManagement.App.Security;
using HospitalManagement.App.ViewModels;
using HospitalManagement.App.Views;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;
using HospitalApp = HospitalManagement.App.App;
using MainWindow = HospitalManagement.App.MainWindow;

namespace HospitalManagement.Tests;

public sealed class UiSmokeTests
{
    [Fact]
    public void MainWindow_LoadsAfterAdministratorLogin()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var application = new HospitalApp();
                application.InitializeComponent();
                using var host = Host.CreateDefaultBuilder()
                    .ConfigureServices(services =>
                    {
                        services.AddSingleton<ISessionService, SessionService>();
                        services.AddSingleton<IAuthorizationService, SmokeAuthorization>();
                        services.AddSingleton<IAppointmentDataManager, EmptyAppointments>();
                        services.AddSingleton<IPatientDataManager, EmptyPatients>();
                        services.AddSingleton<IDoctorDataManager, EmptyDoctors>();
                        services.AddSingleton<DashboardViewModel>();
                        services.AddSingleton<AppointmentsViewModel>();
                        services.AddSingleton<PatientsViewModel>();
                        services.AddTransient<PatientInfoViewModel>();
                        services.AddSingleton<DoctorsViewModel>();
                        services.AddTransient<DoctorEditorViewModel>();
                        services.AddTransient<DoctorEditorWindow>();
                        services.AddSingleton<CreateAppointmentViewModel>();
                        services.AddTransient<MainWindowViewModel>();
                        services.AddTransient<MainWindow>();
                        services.AddTransient<CreateAppointmentWindow>();
                    })
                    .Build();
                HospitalApp.Host = host;
                host.Services.GetRequiredService<ISessionService>().Start(new UserModel
                {
                    Username = "ui-smoke-test",
                    Role = UserRole.Administrator,
                    IsActive = true
                });

                var window = host.Services.GetRequiredService<MainWindow>();
                window.ShowActivated = false;
                window.WindowState = WindowState.Normal;
                window.Left = -10000;
                window.Top = -10000;
                window.Width = 1440;
                window.Height = 900;
                window.Show();
                window.UpdateLayout();

                var shell = (MainWindowViewModel)window.DataContext;
                var dashboard = host.Services.GetRequiredService<DashboardViewModel>();
                dashboard.OpenVisitsCommand.Execute("Needs Review");
                Assert.Equal("Appointments", shell.SelectedTab?.Title);
                Assert.Equal("Needs Review", host.Services.GetRequiredService<AppointmentsViewModel>().Section);
                host.Services.GetRequiredService<PatientsViewModel>().HistoryCommand.Execute(new PatientModel { Id = 1, FirstName = "Test" });
                Assert.Contains("Test", host.Services.GetRequiredService<AppointmentsViewModel>().Heading);
                var editorViewModel = host.Services.GetRequiredService<CreateAppointmentViewModel>();
                editorViewModel.Initialize(new AppointmentModel
                {
                    Id = 42,
                    AppointmentDateTime = DateTime.Today.AddDays(1),
                    PatientId = 1,
                    DoctorId = 1,
                    Status = (AppointmentStatus)0
                }, null);
                Assert.Equal(AppointmentStatus.Pending, editorViewModel.Status);

                var editor = host.Services.GetRequiredService<CreateAppointmentWindow>();
                editor.Owner = window;
                editor.ShowActivated = false;
                editor.WindowStartupLocation = WindowStartupLocation.Manual;
                editor.Left = -10000;
                editor.Top = -10000;
                editor.Show();
                editor.UpdateLayout();
                editor.Close();
                var patientWindow = new PatientInfoWindow(new PatientModel { Id = 1, FirstName = "Test" })
                {
                    WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000,
                    ShowActivated = false
                };
                patientWindow.Show();
                patientWindow.UpdateLayout();
                patientWindow.Close();
                var visits = new AppointmentsView();
                window.Content = visits;
                window.UpdateLayout();
                var worklist = (AppointmentsViewModel)visits.DataContext;
                worklist.Section = "Needs Review";
                window.UpdateLayout();
                Assert.Equal("Needs Review", worklist.Section);
                window.Content = new PatientsView();
                window.UpdateLayout();
                var doctors = new DoctorsView();
                var doctor = new DoctorModel { DoctorName = "Test clinician", Schedule = "Mon-Fri 09:00-17:00", IsAvailable = false };
                host.Services.GetRequiredService<DoctorsViewModel>().Doctors.Add(doctor);
                window.Content = doctors;
                window.UpdateLayout();
                var grid = Assert.IsType<DataGrid>(doctors.FindName("Clinicians"));
                var availability = grid.Columns.Single(c => c.Header?.ToString() == "Availability now");
                Assert.Equal("Paused", Assert.IsType<TextBlock>(availability.GetCellContent(doctor)).Text);
                var clinician = host.Services.GetRequiredService<DoctorEditorWindow>();
                clinician.WindowStartupLocation = WindowStartupLocation.Manual;
                clinician.Left = -10000;
                clinician.Top = -10000;
                clinician.Loaded += (_, _) => ((DoctorEditorViewModel)clinician.DataContext).CancelCommand.Execute(null);
                Assert.False(clinician.ShowFor(doctor, window));
                window.Close();
                application.Shutdown();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The main window did not finish loading within 30 seconds.");
        Assert.Null(failure);
    }

    private sealed class SmokeAuthorization : IAuthorizationService
    {
        public bool HasPermission(AppPermission permission) => permission is AppPermission.ViewDashboard or AppPermission.ReadAppointments or AppPermission.ReadPatients;
    }

    private sealed class EmptyAppointments : IAppointmentDataManager
    {
        public Task<List<AppointmentModel>> GetPatientVisitsAsync(int patientId) => Task.FromResult<List<AppointmentModel>>([]);
        public Task<List<AppointmentModel?>> GetAllAppointmentsAsync() => Task.FromResult<List<AppointmentModel?>>([]);
        public Task<AppointmentModel?> GetAppointmentByIdAsync(int id) => Task.FromResult<AppointmentModel?>(null);
        public Task AddAppointmentAsync(AppointmentModel? appointment) => Task.CompletedTask;
        public Task UpdateAppointmentAsync(AppointmentModel? appointment) => Task.CompletedTask;
        public Task DeleteAppointmentAsync(int id) => Task.CompletedTask;
        public int GetActiveAppointmentsCount() => 0;
    }

    private sealed class EmptyPatients : IPatientDataManager
    {
        public Task<IEnumerable<PatientModel>> GetAllPatientsAsync() => Task.FromResult<IEnumerable<PatientModel>>([]);
        public Task<PatientModel?> GetPatientByIdAsync(int id) => Task.FromResult<PatientModel?>(null);
        public Task<IEnumerable<PatientModel>> FindPotentialDuplicatesAsync(PatientModel patient) => Task.FromResult<IEnumerable<PatientModel>>([]);
        public Task AddPatientAsync(PatientModel patient) => Task.CompletedTask;
        public Task UpdatePatientAsync(PatientModel patient) => Task.CompletedTask;
        public Task DeletePatientAsync(int id) => Task.CompletedTask;
    }

    private sealed class EmptyDoctors : IDoctorDataManager
    {
        public Task<IEnumerable<DoctorModel>> GetAllDoctorsAsync() => Task.FromResult<IEnumerable<DoctorModel>>([]);
        public Task<DoctorModel?> GetDoctorByIdAsync(int id) => Task.FromResult<DoctorModel?>(null);
        public Task AddDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task UpdateDoctorAsync(DoctorModel doctor) => Task.CompletedTask;
        public Task DeleteDoctorAsync(int id) => Task.CompletedTask;
    }
}
