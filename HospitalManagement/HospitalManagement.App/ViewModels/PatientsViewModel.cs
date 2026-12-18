using HospitalManagement.Data.DataModels;
using System;
using HospitalManagement.Data.DataManagers;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Views;
using HospitalManagement.App.Security;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.App.ViewModels
{
    public class PatientsViewModel : PatientSearchViewModel
    {
        private readonly IPatientDataManager _patientDataManager;
        public ICommand EditPatientInfoCommand { get; }

        public ICommand AddAppointmentInfoCommand { get; }
        public Action<PatientModel>? HistoryRequested { get; set; }
        public ICommand HistoryCommand { get; }
        public PatientsViewModel(IPatientDataManager patientDataManager, IAuthorizationService authorization)
            : base(patientDataManager, directory: true)
        {
            _patientDataManager = patientDataManager;
            HistoryCommand = new RelayCommand(value => HistoryRequested?.Invoke((PatientModel)value),
                _ => authorization.HasPermission(AppPermission.ReadAppointments));
            EditPatientInfoCommand = new RelayCommand(EditPatientInfo, _ => authorization.HasPermission(AppPermission.ManagePatients));
            AddAppointmentInfoCommand = new RelayCommand(AddAppointmentInfo, _ => authorization.HasPermission(AppPermission.ManageAppointments));
        }

        private async void EditPatientInfo(object param)
        {
            if (param is int patientId)
            {
                var patientToEdit = await _patientDataManager.GetPatientByIdAsync(patientId);
                if (patientToEdit != null)
                {
                    var editWindow = new PatientInfoWindow(patientToEdit);
                    editWindow.ShowDialog();
                    await RefreshAsync();
                    return;
                }
                return;
            }

            var owner = System.Windows.Application.Current.MainWindow;
            var registration = new PatientInfoWindow(null, birthDate: BirthDate) { Owner = owner };
            registration.ShowDialog();
            if (registration.BookAfterSave && registration.SavedPatient is { } saved)
                App.Host.Services.GetRequiredService<CreateAppointmentWindow>().ShowFor(null, saved, owner);
        }

        private async void AddAppointmentInfo(object param)
        {
            if (param is int patientId)
            {
                var patient = await _patientDataManager.GetPatientByIdAsync(patientId);
                if (patient != null)
                {
                    var createAppointmentWindow = App.Host.Services.GetRequiredService<CreateAppointmentWindow>();
                    var owner = System.Windows.Application.Current.MainWindow;
                    if (owner is not null)
                        createAppointmentWindow.ShowFor(null, patient, owner);
                }
            }
        }

    }
}
