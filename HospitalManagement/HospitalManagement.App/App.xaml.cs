using System;
using System.Configuration;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using HospitalManagement.Data;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.App.ViewModels;
using HospitalManagement.App.Views;
using Microsoft.Extensions.Hosting;
using LiveChartsCore;

namespace HospitalManagement.App
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        public static IHost Host = null!;

        // The application's entry point
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Create and build the host
            Host = CreateHostBuilder(e.Args).Build();

            // Apply the checked-in schema before any login or clinician operation. This keeps
            // existing databases intact while making new installations and pending migrations usable.
            try
            {
                using var scope = Host.Services.CreateScope();
                scope.ServiceProvider.GetRequiredService<HospitalDbContext>().Database.Migrate();
                Host.Start();
            }
            catch (Exception)
            {
                MessageBox.Show("The hospital database could not be opened or upgraded. Verify that SQL Server Express is running and that the HospitalDBContext connection is available.",
                    "Database connection", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown();
                return;
            }

            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            ShowLogin();
        }

        // Override OnExit to stop the host when the application exits
        protected override void OnExit(ExitEventArgs e)
        {
            Host?.StopAsync().GetAwaiter().GetResult();
            Host?.Dispose();
            base.OnExit(e);
        }

        // Configure the host and services
        public static IHostBuilder CreateHostBuilder(string[] args) =>
            Microsoft.Extensions.Hosting.Host.CreateDefaultBuilder(args)
                .ConfigureServices((context, services) =>
                {
                    var connectionString = ConfigurationManager.ConnectionStrings["HospitalDBContext"]?.ConnectionString
                        ?? throw new ConfigurationErrorsException("The HospitalDBContext connection string is missing.");
                    // Add the DbContext and configure it with a connection string
                    services.AddDbContext<HospitalDbContext>(options =>
                        options.UseSqlServer(connectionString), ServiceLifetime.Transient);

                    // Register the DataManagers (services) to the DI container
                    services.AddTransient<PatientDataManager>();
                    services.AddTransient<DoctorDataManager>();
                    services.AddTransient<Func<HospitalManagement.Data.DataModels.UserModel?>>(sp =>
                        () => sp.GetRequiredService<Security.ISessionService>().CurrentUser);
                    services.AddTransient<AppointmentDataManager>();
                    services.AddScoped<INoShowManager, NoShowManager>();
                    services.AddHostedService<Services.NoShowWorker>();
                    services.AddTransient<IQueueSettingsManager, QueueSettingsManager>();
                    services.AddTransient<IPatientDataManager, Security.AuthorizedPatientDataManager>();
                    services.AddTransient<IDoctorDataManager, Security.AuthorizedDoctorDataManager>();
                    services.AddTransient<IAppointmentDataManager, Security.AuthorizedAppointmentDataManager>();
                    services.AddTransient<IUserDataManager, UserDataManager>();
                    services.AddSingleton<Security.IPasswordHasher, Security.PasswordHasher>();
                    services.AddSingleton<Security.ISessionService, Security.SessionService>();
                    services.AddSingleton<Security.IAuthorizationService, Security.AuthorizationService>();
                    services.AddTransient<Security.IUserAccountService, Security.UserAccountService>();

                    RegisterViews(services);

                    RegisterViewModels(services);

                });


        private static void RegisterViews(IServiceCollection services)
        {
            // Register Windows
            services.AddTransient<MainWindow>();
            services.AddTransient<CreateAppointmentWindow>();
            services.AddSingleton<DashboardView>();
            services.AddSingleton<PatientsView>();
                    services.AddSingleton<DoctorsView>();
                    services.AddSingleton<AppointmentsView>();
            services.AddSingleton<PatientInfoWindow>();
            services.AddTransient<LoginWindow>();
            services.AddTransient<AccountsView>();
            services.AddTransient<DoctorEditorWindow>();
        }

        private static void RegisterViewModels(IServiceCollection services)
        {
            // Register ViewModel
            services.AddTransient<MainWindowViewModel>();
            services.AddTransient<CreateAppointmentViewModel>();
                    services.AddTransient<QueueSettingsViewModel>();
                    services.AddTransient<QueueSettingsView>();
            services.AddTransient<DashboardViewModel>();
            services.AddSingleton<PatientsViewModel>();
                    services.AddSingleton<DoctorsViewModel>();
                    services.AddTransient<AppointmentsViewModel>();
            services.AddTransient<PatientInfoViewModel>();
            services.AddTransient<LoginViewModel>();
            services.AddTransient<AccountsViewModel>();
            services.AddTransient<DoctorEditorViewModel>();
        }

        private void ShowLogin()
        {
            var loginWindow = Host.Services.GetRequiredService<LoginWindow>();
            if (loginWindow.ShowDialog() != true)
            {
                Shutdown();
                return;
            }

            var mainWindow = Host.Services.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            mainWindow.Show();
        }
    }
}
