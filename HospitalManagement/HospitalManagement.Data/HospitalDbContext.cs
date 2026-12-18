using HospitalManagement.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace HospitalManagement.Data
{
    public class HospitalDbContext : DbContext
    {
        public HospitalDbContext(DbContextOptions<HospitalDbContext> options)
            : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            var notes = modelBuilder.Entity<EncounterNote>();
            notes.HasIndex(n => new { n.AppointmentId, n.Revision }).IsUnique();
            notes.HasOne<AppointmentModel>().WithMany().HasForeignKey(n => n.AppointmentId).OnDelete(DeleteBehavior.Restrict);
            notes.HasOne<PatientModel>().WithMany().HasForeignKey(n => n.PatientId).OnDelete(DeleteBehavior.Restrict);
            notes.HasOne<DoctorModel>().WithMany().HasForeignKey(n => n.DoctorId).OnDelete(DeleteBehavior.Restrict);
            notes.HasOne<UserModel>().WithMany().HasForeignKey(n => n.AuthorId).OnDelete(DeleteBehavior.Restrict);

            var tickets = modelBuilder.Entity<QueueTicket>();
            tickets.HasKey(t => new { t.Day, t.DoctorId, t.Number });
            tickets.HasIndex(t => new { t.Day, t.DoctorId, t.AppointmentId }).IsUnique();
            tickets.HasOne<AppointmentModel>().WithMany().HasForeignKey(t => t.AppointmentId).OnDelete(DeleteBehavior.Restrict);
            tickets.HasOne<DoctorModel>().WithMany().HasForeignKey(t => t.DoctorId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<AppointmentModel>().Property(a => a.DoctorId).IsConcurrencyToken();

            // Configure one-to-many relationship between Patient and Appointment
            modelBuilder.Entity<AppointmentModel>()
                .HasOne(a => a.Patient)
                .WithMany(p => p.Appointments)
                .HasForeignKey(a => a.PatientId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AppointmentChange>()
                .HasOne<AppointmentModel>().WithMany()
                .HasForeignKey(change => change.AppointmentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<AppointmentModel>().Property(a => a.Status).IsConcurrencyToken();
            modelBuilder.Entity<AppointmentModel>().Property(a => a.AppointmentDateTime).IsConcurrencyToken();

            modelBuilder.Entity<AppointmentModel>()
                .HasOne(a => a.Doctor)
                .WithMany()
                .HasForeignKey(a => a.DoctorId)
                .OnDelete(DeleteBehavior.Restrict); // Optional: Prevent deletion of a doctor if appointments exist

            modelBuilder.Entity<UserModel>()
                .HasIndex(user => user.Username)
                .IsUnique();

            modelBuilder.Entity<UserModel>()
                .Property(user => user.Username)
                .UseCollation("Latin1_General_100_CI_AS");

            modelBuilder.Entity<UserModel>()
                .HasOne(user => user.Doctor)
                .WithOne()
                .HasForeignKey<UserModel>(user => user.DoctorId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<UserModel>()
                .HasIndex(user => user.DoctorId)
                .IsUnique()
                .HasFilter("[DoctorId] IS NOT NULL");

            modelBuilder.Entity<PatientModel>()
                .HasIndex(patient => patient.MedicalRecordNumber)
                .IsUnique();

            modelBuilder.Entity<DoctorModel>().HasData(
                new DoctorModel
                {
                    Id = -1001,
                    DoctorName = "[DEMO] Dr. Ava",
                    Department = "Outpatient Medicine",
                    Specialization = "General Medicine",
                    PhoneNumber = "+1-555-0101",
                    Email = "ava.demo@example.invalid",
                    Address = "Demo Clinic, Training Wing",
                    Schedule = "Mon-Fri 09:00-17:00"
                },
                new DoctorModel
                {
                    Id = -1002,
                    DoctorName = "[DEMO] Dr. Noah",
                    Department = "Cardiology",
                    Specialization = "Cardiology",
                    PhoneNumber = "+1-555-0102",
                    Email = "noah.sample@example.invalid",
                    Address = "Demo Clinic, Training Wing",
                    Schedule = "Mon-Wed 09:00-15:00"
                },
                new DoctorModel
                {
                    Id = -1003,
                    DoctorName = "[DEMO] Dr. Mia",
                    Department = "Pediatrics",
                    Specialization = "Pediatrics",
                    PhoneNumber = "+1-555-0103",
                    Email = "mia.test@example.invalid",
                    Address = "Demo Clinic, Training Wing",
                    Schedule = "Tue-Sat 10:00-18:00"
                });

            modelBuilder.Entity<PatientModel>().HasData(
                new PatientModel
                {
                    Id = -2001,
                    MedicalRecordNumber = "MRN-DEMO-0001",
                    FirstName = "Ava",
                    LastName = "Demo",
                    DateOfBirth = new DateTime(1988, 4, 12),
                    Gender = Gender.Female,
                    PhoneNumber = "+1-555-0201",
                    Email = "ava.demo@example.invalid",
                    Address = "Demo Clinic Training Address",
                    EmergencyContactName = "Jordan Demo",
                    EmergencyContactRelationship = "Sibling",
                    EmergencyContactPhone = "+1-555-0291",
                    ConsentToTreatment = true,
                    ConsentCapturedUtc = new DateTime(2026, 1, 15, 10, 0, 0, DateTimeKind.Utc)
                },
                new PatientModel
                {
                    Id = -2002,
                    MedicalRecordNumber = "MRN-DEMO-0002",
                    FirstName = "Noah",
                    LastName = "Sample",
                    DateOfBirth = new DateTime(1976, 9, 3),
                    Gender = Gender.Male,
                    PhoneNumber = "+1-555-0202",
                    Email = "noah.sample@example.invalid",
                    Address = "Demo Clinic Training Address",
                    EmergencyContactName = "Casey Sample",
                    EmergencyContactRelationship = "Partner",
                    EmergencyContactPhone = "+1-555-0292",
                    ConsentToTreatment = true,
                    ConsentCapturedUtc = new DateTime(2026, 2, 10, 11, 30, 0, DateTimeKind.Utc)
                },
                new PatientModel
                {
                    Id = -2003,
                    MedicalRecordNumber = "MRN-DEMO-0003",
                    FirstName = "Mia",
                    LastName = "Test",
                    DateOfBirth = new DateTime(2012, 11, 21),
                    Gender = Gender.Female,
                    PhoneNumber = "+1-555-0203",
                    Email = "mia.test@example.invalid",
                    Address = "Demo Clinic Training Address",
                    EmergencyContactName = "Taylor Test",
                    EmergencyContactRelationship = "Parent",
                    EmergencyContactPhone = "+1-555-0293",
                    ConsentToTreatment = true,
                    ConsentCapturedUtc = new DateTime(2026, 3, 5, 9, 15, 0, DateTimeKind.Utc)
                });
        }

        public DbSet<QueueSettingsRevision> QueueSettingsRevisions => Set<QueueSettingsRevision>();
        public DbSet<PatientModel> Patients { get; set; }  // DbSet for Patient
        public DbSet<DoctorModel> Doctors { get; set; }    // DbSet for Doctor
        public DbSet<AppointmentModel> Appointments { get; set; }  // DbSet for Appointment
        public DbSet<UserModel> Users { get; set; }
        public DbSet<QueueTicket> QueueTickets => Set<QueueTicket>();
        public DbSet<AppointmentChange> AppointmentChanges => Set<AppointmentChange>();
        public DbSet<EncounterNote> EncounterNotes => Set<EncounterNote>();
    }
}
