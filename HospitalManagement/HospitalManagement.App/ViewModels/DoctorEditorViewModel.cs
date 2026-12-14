using System.Net.Mail;
using System.Windows.Input;
using HospitalManagement.App.Commands;
using HospitalManagement.Data.DataManagers;
using HospitalManagement.Data.DataModels;
using System.Collections.ObjectModel;

namespace HospitalManagement.App.ViewModels;

public sealed class DoctorEditorViewModel : BaseViewModel
{
    private readonly IDoctorDataManager _doctors;
    private string _statusMessage = string.Empty;
    private bool _isEditing;
    private bool _isAvailable;
    private bool _isActive;

    public DoctorEditorViewModel(IDoctorDataManager doctors)
    {
        _doctors = doctors;
        DepartmentOptions = new ObservableCollection<DepartmentOption>(HospitalDepartmentCatalog.Options
            .Select(option => new DepartmentOption(option.Value, option.Label)));
        AvailabilityDays = new ObservableCollection<DoctorAvailabilityDayViewModel>(
            Enum.GetValues<DayOfWeek>().OrderBy(day => ((int)day + 6) % 7)
                .Select(day => new DoctorAvailabilityDayViewModel(day)));
        SaveCommand = new AsyncRelayCommand(SaveAsync);
        CancelCommand = new RelayCommand(_ => Cancelled?.Invoke(this, EventArgs.Empty));
    }

    public DoctorModel EditableDoctor { get; private set; } = new();
    public ObservableCollection<DepartmentOption> DepartmentOptions { get; }
    public ObservableCollection<DoctorAvailabilityDayViewModel> AvailabilityDays { get; }
    public bool IsEditing { get => _isEditing; private set { _isEditing = value; OnPropertyChanged(); OnPropertyChanged(nameof(Title)); } }
    public bool IsAvailable { get => _isAvailable; set { _isAvailable = value; OnPropertyChanged(); } }
    public bool IsActive { get => _isActive; set { _isActive = value; OnPropertyChanged(); } }
    public string Title => IsEditing ? "Edit clinician" : "Add clinician";
    public string StatusMessage { get => _statusMessage; private set { _statusMessage = value; OnPropertyChanged(); } }
    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public event EventHandler? Saved;
    public event EventHandler? Cancelled;

    public void Initialize(DoctorModel? doctor)
    {
        IsEditing = doctor is not null;
        EditableDoctor = doctor is null ? new DoctorModel() : Copy(doctor);
        OnPropertyChanged(nameof(EditableDoctor));
        IsAvailable = EditableDoctor.IsAvailable;
        IsActive = EditableDoctor.IsActive;
        var legacyDepartment = EditableDoctor.Department.Trim();
        if (!string.IsNullOrEmpty(legacyDepartment) && !DepartmentOptions.Any(option => option.Label == legacyDepartment))
            DepartmentOptions.Add(new DepartmentOption(null, $"Existing: {legacyDepartment}") { Value = legacyDepartment });
        foreach (var day in AvailabilityDays) day.Clear();
        foreach (var slot in DoctorScheduleFormatter.Parse(EditableDoctor.Schedule))
        {
            var day = AvailabilityDays.First(item => item.Day == slot.Day);
            day.IsSelected = true;
            day.StartTime = day.TimeOptions.FirstOrDefault(time => time.Value == slot.Start) ?? day.TimeOptions.First();
            day.EndTime = day.TimeOptions.FirstOrDefault(time => time.Value == slot.End) ?? day.TimeOptions.Last();
        }
        StatusMessage = string.Empty;
    }

    private async Task SaveAsync()
    {
        if (!Validate()) return;

        try
        {
            if (IsEditing)
            {
                var existing = await _doctors.GetDoctorByIdAsync(EditableDoctor.Id);
                if (existing is null) { StatusMessage = "The clinician no longer exists."; return; }
                CopyInto(EditableDoctor, existing);
                await _doctors.UpdateDoctorAsync(existing);
            }
            else
            {
                await _doctors.AddDoctorAsync(Copy(EditableDoctor));
            }
            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch
        {
            StatusMessage = "The clinician could not be saved. Check the database connection and try again.";
        }
    }

    private bool Validate()
    {
        EditableDoctor.IsAvailable = IsAvailable;
        EditableDoctor.IsActive = IsActive;
        EditableDoctor.Department = EditableDoctor.Department?.Trim() ?? string.Empty;
        if (!DepartmentOptions.Any(option => option.Value.Equals(EditableDoctor.Department, StringComparison.Ordinal)))
        {
            StatusMessage = "Select a department from the list.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(EditableDoctor.DoctorName) ||
            string.IsNullOrWhiteSpace(EditableDoctor.Department) ||
            string.IsNullOrWhiteSpace(EditableDoctor.Specialization) ||
            string.IsNullOrWhiteSpace(EditableDoctor.PhoneNumber))
        {
            StatusMessage = "Name, department, specialization, and phone are required.";
            return false;
        }

        var selectedDays = AvailabilityDays.Where(day => day.IsSelected).ToList();
        if (selectedDays.Count == 0 || selectedDays.Any(day => day.StartTime is null || day.EndTime is null || day.EndTime.Value <= day.StartTime.Value))
        {
            StatusMessage = "Select at least one available day and a valid start/end time for each selected day.";
            return false;
        }

        EditableDoctor.Schedule = DoctorScheduleFormatter.Format(selectedDays
            .Select(day => new DoctorScheduleSlot(day.Day, day.StartTime!.Value, day.EndTime!.Value)));

        if (!string.IsNullOrWhiteSpace(EditableDoctor.Email))
        {
            try { _ = new MailAddress(EditableDoctor.Email); }
            catch (FormatException) { StatusMessage = "Enter a valid email address or leave email blank."; return false; }
        }
        return true;
    }

    private static DoctorModel Copy(DoctorModel doctor) => new()
    {
        Id = doctor.Id, DoctorName = doctor.DoctorName, Department = doctor.Department,
        Specialization = doctor.Specialization, PhoneNumber = doctor.PhoneNumber,
        Email = doctor.Email, Address = doctor.Address, Schedule = doctor.Schedule,
        IsAvailable = doctor.IsAvailable, IsActive = doctor.IsActive
    };

    private static void CopyInto(DoctorModel source, DoctorModel target)
    {
        target.DoctorName = source.DoctorName.Trim(); target.Department = source.Department.Trim();
        target.Specialization = source.Specialization.Trim(); target.PhoneNumber = source.PhoneNumber.Trim();
        target.Email = source.Email.Trim(); target.Address = source.Address.Trim(); target.Schedule = source.Schedule.Trim();
        target.IsAvailable = source.IsAvailable; target.IsActive = source.IsActive;
    }
}

public sealed class DepartmentOption
{
    public DepartmentOption(HospitalDepartment? value, string label) { EnumValue = value; Label = label; Value = label; }
    public HospitalDepartment? EnumValue { get; }
    public string Label { get; }
    public string Value { get; set; }
}

public sealed class TimeOption
{
    public TimeOption(TimeSpan value) { Value = value; Label = DateTime.Today.Add(value).ToString("h:mm tt"); }
    public TimeSpan Value { get; }
    public string Label { get; }
}

public sealed class DoctorAvailabilityDayViewModel : BaseViewModel
{
    private bool _isSelected;
    private TimeOption? _startTime;
    private TimeOption? _endTime;

    public DoctorAvailabilityDayViewModel(DayOfWeek day)
    {
        Day = day;
        DayLabel = day.ToString();
        TimeOptions = new ObservableCollection<TimeOption>(Enumerable.Range(0, 48).Select(index => new TimeOption(TimeSpan.FromMinutes(index * 30))));
        _startTime = TimeOptions[18];
        _endTime = TimeOptions[34];
    }

    public DayOfWeek Day { get; }
    public string DayLabel { get; }
    public ObservableCollection<TimeOption> TimeOptions { get; }
    public bool IsSelected { get => _isSelected; set { _isSelected = value; OnPropertyChanged(); } }
    public TimeOption? StartTime { get => _startTime; set { _startTime = value; OnPropertyChanged(); } }
    public TimeOption? EndTime { get => _endTime; set { _endTime = value; OnPropertyChanged(); } }
    public void Clear() { IsSelected = false; StartTime = TimeOptions[18]; EndTime = TimeOptions[34]; }
}
