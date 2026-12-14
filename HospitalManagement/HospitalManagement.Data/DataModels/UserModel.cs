using System.ComponentModel.DataAnnotations;

namespace HospitalManagement.Data.DataModels;

public class UserModel
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Username { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string PasswordHash { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string PasswordSalt { get; set; } = string.Empty;

    public int PasswordIterations { get; set; }
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public int FailedLoginAttempts { get; set; }
    public DateTime? LockedUntilUtc { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? LastLoginUtc { get; set; }
    public int? DoctorId { get; set; }
    public DoctorModel? Doctor { get; set; }
}
