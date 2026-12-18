using System.ComponentModel.DataAnnotations;

namespace HospitalManagement.Data.DataModels;

// Each row is an immutable revision of one visit's clinical record.
public sealed class EncounterNote
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public int PatientId { get; set; }
    public int DoctorId { get; set; }
    public int AuthorId { get; set; }
    [MaxLength(100)] public required string Author { get; set; }
    public int Revision { get; set; }
    public DateTime RecordedUtc { get; set; }
    public bool Signed { get; set; }
    [MaxLength(4000)] public required string History { get; set; }
    [MaxLength(4000)] public required string Findings { get; set; }
    [MaxLength(4000)] public required string Assessment { get; set; }
    [MaxLength(4000)] public required string Plan { get; set; }
    [MaxLength(500)] public string? AmendmentReason { get; set; }
}

public record NoteInput(int PatientId, int Revision, bool Sign, string History, string Findings,
    string Assessment, string Plan, string? AmendmentReason)
{
    public void Validate(int latest, bool signed)
    {
        if (Revision != latest)
            throw new QueueConflictException("A newer note exists. Reopen this chart to review it before saving.");
        string[] fields = [History, Findings, Assessment, Plan];
        if (fields.Any(s => s == null || s.Length > 4000) || fields.All(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Enter a note, with up to 4,000 characters per field.");
        if (Sign && (string.IsNullOrWhiteSpace(History) || string.IsNullOrWhiteSpace(Assessment) || string.IsNullOrWhiteSpace(Plan)))
            throw new ArgumentException("Enter history, assessment and plan before signing.");
        if (signed && (!Sign || string.IsNullOrWhiteSpace(AmendmentReason) || AmendmentReason.Length > 500))
            throw new ArgumentException("Signed records require a signed amendment and a reason.");
    }
}
