using System.ComponentModel.DataAnnotations;

namespace HospitalManagement.Data.DataModels
{
    public class DoctorModel
    {
        [Key]
        public int Id { get; set; }  // Primary key
        [Required, MaxLength(150)]
        public string DoctorName { get; set; } = string.Empty;
        [Required, MaxLength(100)]
        public string Department { get; set; } = string.Empty;
        [Required, MaxLength(100)]
        public string Specialization { get; set; } = string.Empty;  // E.g., Cardiologist, Neurologist
        [Required, MaxLength(50)]
        public string PhoneNumber { get; set; } = string.Empty;
        [MaxLength(254)]
        public string Email { get; set; } = string.Empty;
        [MaxLength(500)]
        public string Address { get; set; } = string.Empty;  // Optional
        [Required, MaxLength(200)]
        public string Schedule { get; set; } = string.Empty;
        public bool IsAvailable { get; set; } = true;
        public bool IsActive { get; set; } = true;

        // IsAvailable is the persisted booking switch, independent of the current shift.
        public bool IsAvailableAt(DateTime localTime) =>
            IsActive && IsAvailable && DoctorScheduleFormatter.Parse(Schedule).Any(slot =>
                slot.Day == localTime.DayOfWeek && slot.Start <= localTime.TimeOfDay && localTime.TimeOfDay < slot.End);

        [System.ComponentModel.DataAnnotations.Schema.NotMapped]
        public string AvailabilityNow => !IsActive ? "Inactive" : !IsAvailable ? "Paused" :
            IsAvailableAt(DateTime.Now) ? "Available" : "Off duty";
    }
}
