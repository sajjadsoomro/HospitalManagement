using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;

namespace HospitalManagement.Data.DataModels
{
    public class PatientModel
    {
        [Key]
        public int Id { get; set; }  // Primary key
        [Required, StringLength(50, ErrorMessage = "First Name cannot exceed 50 characters.")]
        public string FirstName { get; set; } = string.Empty;
        [Required, StringLength(50, ErrorMessage = "Last Name cannot exceed 50 characters.")]
        public string LastName { get; set; } = string.Empty;
        [Required]
        public DateTime DateOfBirth { get; set; }
        [Required]
        public Gender Gender { get; set; }
        [Required]
        [StringLength(50)]
        public string PhoneNumber { get; set; } = string.Empty;
        [StringLength(254)]
        public string? Email { get; set; }
        [StringLength(500)]
        public string? Address { get; set; }
        public string? MedicalHistory { get; set; }

        [Required, StringLength(30)]
        public string MedicalRecordNumber { get; set; } = string.Empty;
        [StringLength(100)]
        public string? EmergencyContactName { get; set; }
        [StringLength(50)]
        public string? EmergencyContactRelationship { get; set; }
        [StringLength(50)]
        public string? EmergencyContactPhone { get; set; }
        public bool ConsentToTreatment { get; set; }
        public DateTime? ConsentCapturedUtc { get; set; }

        // Foreign key to DoctorModel
        [ForeignKey("DoctorModel")]
        public int? DoctorId { get; set; }

        // Navigation property
        public virtual DoctorModel? Doctor { get; set; }

        // Collection of appointments (one-to-many)
        public virtual ICollection<AppointmentModel> Appointments { get; set; } = new List<AppointmentModel>();
    }

    public enum Gender
    {
        Male,
        Female
    }
}
