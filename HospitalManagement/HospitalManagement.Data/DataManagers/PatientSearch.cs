using HospitalManagement.Data.DataModels;

namespace HospitalManagement.Data.DataManagers;

public sealed record PatientPage(IReadOnlyList<PatientModel> Items, int Total);

public static class PatientSearch
{
    // Keep filters translatable by EF so paging happens before materialization.
    public static IQueryable<PatientModel> Filter(IQueryable<PatientModel> source, string term, DateTime? birthDate)
    {
        if (birthDate is DateTime date)
            source = source.Where(p => p.DateOfBirth.Date == date.Date);
        var text = string.Join(" ", term.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        if (text.Length == 0) return source;
        var phone = text.Replace(" ", "").Replace("+", "").Replace("-", "")
            .Replace("(", "").Replace(")", "").Replace(".", "").Replace("/", "");
        var digits = phone.Length > 0 && phone.All(char.IsDigit);
        return source.Where(p =>
            (p.FirstName + " " + p.LastName).ToLower().Contains(text) ||
            (p.LastName + " " + p.FirstName).ToLower().Contains(text) ||
            p.MedicalRecordNumber.ToLower().Contains(text) ||
            (p.Email != null && p.Email.ToLower().Contains(text)) ||
            (digits && p.PhoneNumber.Replace(" ", "").Replace("+", "").Replace("-", "")
                .Replace("(", "").Replace(")", "").Replace(".", "").Replace("/", "").Contains(phone)));
    }
}
