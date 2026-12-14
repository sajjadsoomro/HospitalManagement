using HospitalManagement.Data.DataModels;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HospitalManagement.Data.DataManagers;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.App.Views;
using HospitalManagement.App.Security;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalManagement.App.ViewModels
{
    public class PatientsViewModel : BaseViewModel
    {
        private IPatientDataManager _patientDataManager;
        private ObservableCollection<PatientModel> _patients;
        private readonly ObservableCollection<PatientModel> _allPatients = new();
        private readonly List<PatientModel> _filteredPatients = new();
        private string _searchTerm = string.Empty;
        private int _currentPage = 1;
        private const int PageSize = 25;
        // Command for Add Patient button
        public ICommand EditPatientInfoCommand { get; }

        public ICommand AddAppointmentInfoCommand { get; }
        public Action<PatientModel>? HistoryRequested { get; set; }
        public ICommand HistoryCommand { get; }
        public ICommand PreviousPageCommand { get; }
        public ICommand NextPageCommand { get; }

        public PatientsViewModel(IPatientDataManager patientDataManager, IAuthorizationService authorization)
        {
            _patientDataManager = patientDataManager;
            _ = LoadPatientsAsync();

            HistoryCommand = new RelayCommand(value => HistoryRequested?.Invoke((PatientModel)value),
                _ => authorization.HasPermission(AppPermission.ReadAppointments));
            EditPatientInfoCommand = new RelayCommand(EditPatientInfo, _ => authorization.HasPermission(AppPermission.ManagePatients));
            AddAppointmentInfoCommand = new RelayCommand(AddAppointmentInfo, _ => authorization.HasPermission(AppPermission.ManageAppointments));
            PreviousPageCommand = new RelayCommand(_ => { CurrentPage--; ApplyFilter(); }, _ => CurrentPage > 1);
            NextPageCommand = new RelayCommand(_ => { CurrentPage++; ApplyFilter(); }, _ => CurrentPage < TotalPages);
        }

        public ObservableCollection<PatientModel> Patients
        {
            get => _patients;
            set
            {
                _patients = value;
                OnPropertyChanged();
            }
        }

        public string SearchTerm
        {
            get => _searchTerm;
            set { _searchTerm = value; CurrentPage = 1; OnPropertyChanged(); ApplyFilter(); }
        }

        public int CurrentPage { get => _currentPage; private set { _currentPage = value; OnPropertyChanged(); } }
        public int TotalPages => Math.Max(1, (int)Math.Ceiling(_filteredPatients.Count / (double)PageSize));
        public string PageStatus => $"Page {CurrentPage} of {TotalPages}";

        public Task RefreshAsync()
        {
            return LoadPatientsAsync();
        }

        // Method to load doctors from the database
        private async Task LoadPatientsAsync()
        {
            try
            {
                _allPatients.Clear();
                foreach (var patient in await _patientDataManager.GetAllPatientsAsync()) _allPatients.Add(patient);
                CurrentPage = 1;
                ApplyFilter();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading doctors: {ex.Message}");
            }
        }

        private void ApplyFilter()
        {
            var term = SearchTerm.Trim();
            _filteredPatients.Clear();
            _filteredPatients.AddRange(_allPatients.Where(patient =>
                term.Length == 0 ||
                patient.MedicalRecordNumber.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                patient.FirstName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                patient.LastName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                patient.PhoneNumber.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (patient.Email?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)));
            if (CurrentPage > TotalPages) CurrentPage = TotalPages;
            Patients = new ObservableCollection<PatientModel>(_filteredPatients.Skip((CurrentPage - 1) * PageSize).Take(PageSize));
            OnPropertyChanged(nameof(TotalPages));
            OnPropertyChanged(nameof(PageStatus));
            CommandManager.InvalidateRequerySuggested();
        }
        private async void EditPatientInfo(object param)
        {
            if (param is int patientId)
            {
                // Example: Logic to open an edit dialog for the patient
                var patientToEdit = await _patientDataManager.GetPatientByIdAsync(patientId);
                if (patientToEdit != null)
                {
                    // Open an Edit window (e.g., passing the patient data)
                    var editWindow = new PatientInfoWindow(patientToEdit);
                    editWindow.ShowDialog();
                    await RefreshAsync();
                    return;
                }
            }

            var addPatientInfo = new PatientInfoWindow(null);
            addPatientInfo.ShowDialog();
            await RefreshAsync();


        }

        private async void AddAppointmentInfo(object param)
        {
            if (param is int patientId)
            {
                // Example: Logic to open an edit dialog for the patient
                var patient = await _patientDataManager.GetPatientByIdAsync(patientId);
                if (patient != null)
                {
                    // Open an Edit window (e.g., passing the patient data)
                    var createAppointmentWindow = App.Host.Services.GetRequiredService<CreateAppointmentWindow>();
                    var owner = System.Windows.Application.Current.MainWindow;
                    if (owner is not null)
                        createAppointmentWindow.ShowFor(null, patient, owner);
                }
            }
        }

    }
}
