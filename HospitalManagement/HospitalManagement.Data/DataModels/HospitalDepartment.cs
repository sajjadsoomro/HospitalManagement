namespace HospitalManagement.Data.DataModels;

public enum HospitalDepartment
{
    GeneralMedicine,
    Surgery,
    Laboratory,
    Cardiology,
    Pediatrics,
    EmergencyMedicine,
    Radiology,
    OutpatientMedicine
}

public static class HospitalDepartmentCatalog
{
    public static IReadOnlyList<(HospitalDepartment Value, string Label)> Options { get; } =
        new List<(HospitalDepartment, string)>
        {
            (HospitalDepartment.GeneralMedicine, "General / Physician Services"),
            (HospitalDepartment.Surgery, "Surgery"),
            (HospitalDepartment.Laboratory, "Laboratory"),
            (HospitalDepartment.Cardiology, "Cardiology"),
            (HospitalDepartment.Pediatrics, "Pediatrics"),
            (HospitalDepartment.EmergencyMedicine, "Emergency Medicine"),
            (HospitalDepartment.Radiology, "Radiology"),
            (HospitalDepartment.OutpatientMedicine, "Outpatient Medicine")
        };

    public static bool IsKnown(string? value) =>
        Options.Any(option => string.Equals(option.Label, value?.Trim(), StringComparison.Ordinal));
}
