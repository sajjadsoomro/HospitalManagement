using System.ComponentModel.DataAnnotations;

namespace HospitalManagement.Data.DataModels;

public sealed class AppointmentChange
{
    public int Id { get; set; }
    public int AppointmentId { get; set; }
    public DateTime ChangedUtc { get; set; }
    public int UserId { get; set; }
    [MaxLength(100)] public string Username { get; set; } = "";
    public AppointmentStatus? PreviousStatus { get; set; }
    public AppointmentStatus Status { get; set; }
    public DateTime? PreviousTime { get; set; }
    public DateTime VisitTime { get; set; }
    public int? PreviousDoctorId { get; set; }
    public int DoctorId { get; set; }
    public string? PreviousReasonForVisit { get; set; }
    [MaxLength(500)] public string? Note { get; set; }
}

public static class AppointmentHistory
{
    public static bool IsFinal(this AppointmentStatus status) =>
        status is AppointmentStatus.Completed or AppointmentStatus.Cancelled or AppointmentStatus.NoShow;

    public static bool NeedsReview(this AppointmentModel visit, DateTime today) =>
        visit.AppointmentDateTime < today.Date && !visit.Status.IsFinal();

    public static bool CanRecordOutcome(this AppointmentModel visit, AppointmentStatus outcome,
        string? note, bool administrator, DateTime today) =>
        (visit.NeedsReview(today) || (administrator && visit.Status.IsFinal())) &&
        outcome.IsFinal() && visit.Status != outcome &&
        (visit.AppointmentDateTime.Date <= today.Date || outcome == AppointmentStatus.Cancelled) &&
        !string.IsNullOrWhiteSpace(note) && note.Length <= 500;
}
