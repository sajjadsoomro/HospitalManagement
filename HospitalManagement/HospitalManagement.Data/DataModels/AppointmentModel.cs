using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HospitalManagement.Data.DataModels
{
    public class AppointmentModel
    {
        [Key]
        public int Id { get; set; }  // Primary key

        [Required]
        [ForeignKey("PatientModel")]
        public int PatientId { get; set; }  // Foreign key to PatientModel

        [Required]
        [ForeignKey("DoctorModel")]
        public int DoctorId { get; set; }  // Foreign key to DoctorModel

        [Required]
        public DateTime AppointmentDateTime { get; set; }  // Date and time of the appointment

        public string? ReasonForVisit { get; set; }  // Optional reason for the appointment

        [Required]
        public AppointmentStatus Status { get; set; }  // Scheduled, Completed, Cancelled, etc.

        [NotMapped] public int QueueRank { get; set; }
        [NotMapped] public bool TokenAtCheckIn { get; set; }
        [NotMapped] public int? QueueNumber { get; set; }
        [NotMapped] public string QueueLabel => QueueNumber is int n ? $"#{n:D3}" : "—";

        // Navigation properties (optional but helpful for relationships)
        public virtual PatientModel? Patient { get; set; }
        public virtual DoctorModel? Doctor { get; set; }
    }

    public enum AppointmentStatus
    {
        Scheduled = 1,
        Active = 2,
        Completed = 3,
        Cancelled = 4,
        Pending = 5,
        CheckedIn = 6,
        InProgress = 7,
        NoShow = 8,
        WalkIn = 9
    }

    public static class AppointmentLifecycle
    {
        public static bool CanTransitionOn(AppointmentModel visit, AppointmentStatus next, DateTime today) =>
            CanTransition(visit.Status, next) && (visit.AppointmentDateTime.Date == today.Date ||
                (visit.AppointmentDateTime.Date > today.Date && next is AppointmentStatus.Cancelled or AppointmentStatus.Scheduled));

        public static bool CanTransition(AppointmentStatus current, AppointmentStatus next) =>
            (current, next) switch
            {
                (AppointmentStatus.Pending, AppointmentStatus.Scheduled) => true,
                (AppointmentStatus.Scheduled, AppointmentStatus.CheckedIn) => true,
                (AppointmentStatus.Scheduled, AppointmentStatus.NoShow) => true,
                (AppointmentStatus.Active, AppointmentStatus.InProgress) => true,
                (AppointmentStatus.Active, AppointmentStatus.Completed) => true,
                (AppointmentStatus.CheckedIn, AppointmentStatus.InProgress) => true,
                (AppointmentStatus.WalkIn, AppointmentStatus.InProgress) => true,
                (AppointmentStatus.InProgress, AppointmentStatus.Completed) => true,
                (AppointmentStatus.Pending or AppointmentStatus.Scheduled or AppointmentStatus.Active or AppointmentStatus.CheckedIn or AppointmentStatus.WalkIn, AppointmentStatus.Cancelled) => true,
                _ => false
            };
    }

    public sealed class AppointmentConflictException : InvalidOperationException
    {
        public AppointmentConflictException(string message) : base(message) { }
    }
}
