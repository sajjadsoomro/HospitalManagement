using HospitalManagement.Data.DataModels;
using Microsoft.EntityFrameworkCore;

namespace HospitalManagement.Data.DataManagers
{
    public class PatientDataManager : IPatientDataManager
    {
        private readonly HospitalDbContext _context;

        public PatientDataManager(HospitalDbContext context)
        {
            _context = context;
        }

        public Task<int> CountAsync() => _context.Patients.CountAsync();

        public async Task<PatientPage> SearchAsync(string term, DateTime? birthDate, int page, int size, CancellationToken token = default)
        {
            var query = PatientSearch.Filter(_context.Patients.AsNoTracking(), term, birthDate);
            var total = await query.CountAsync(token);
            var items = await query.OrderBy(p => p.LastName).ThenBy(p => p.FirstName).ThenBy(p => p.Id)
                .Skip((page - 1) * size).Take(size)
                .Select(p => new PatientModel
                {
                    Id = p.Id, MedicalRecordNumber = p.MedicalRecordNumber,
                    FirstName = p.FirstName, LastName = p.LastName, DateOfBirth = p.DateOfBirth,
                    PhoneNumber = p.PhoneNumber, DoctorId = p.DoctorId, ConsentToTreatment = p.ConsentToTreatment,
                    Doctor = p.Doctor == null ? null : new DoctorModel { Id = p.Doctor.Id, DoctorName = p.Doctor.DoctorName }
                }).ToListAsync(token);
            return new PatientPage(items, total);
        }

        // Get all patients with related doctor information
        public async Task<IEnumerable<PatientModel>> GetAllPatientsAsync()
        {
            return await _context.Patients
                .Include(p => p.Doctor). // Include the related Doctor
                ToListAsync();
        }

        // Get a patient by ID with related doctor information
        public async Task<PatientModel?> GetPatientByIdAsync(int id)
        {
            return await _context.Patients
                .Include(p => p.Doctor) // Include the related Doctor
                .FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task<IEnumerable<PatientModel>> FindPotentialDuplicatesAsync(PatientModel patient)
        {
            var firstName = patient.FirstName.Trim();
            var lastName = patient.LastName.Trim();
            var phone = patient.PhoneNumber.Trim();
            return await _context.Patients
                .Include(p => p.Doctor)
                .Where(p => p.Id != patient.Id &&
                    ((p.FirstName == firstName && p.LastName == lastName && p.DateOfBirth.Date == patient.DateOfBirth.Date) ||
                     (!string.IsNullOrWhiteSpace(phone) && p.PhoneNumber == phone)))
                .OrderBy(p => p.LastName).ThenBy(p => p.FirstName)
                .ToListAsync();
        }

        // Add a new patient
        public async Task AddPatientAsync(PatientModel patient)
        {
            await _context.Patients.AddAsync(patient);
            await _context.SaveChangesAsync();
        }

        // Update an existing patient
        public async Task UpdatePatientAsync(PatientModel patient)
        {
            // Update the tracked row rather than attaching a detached graph. The patient
            // editor loads doctors through another context, and attaching that graph can
            // make EF track two PatientModel instances with the same key.
            var tracked = await _context.Patients.FindAsync(patient.Id)
                ?? throw new InvalidOperationException("The patient no longer exists.");
            tracked.FirstName = patient.FirstName;
            tracked.LastName = patient.LastName;
            tracked.DateOfBirth = patient.DateOfBirth;
            tracked.Gender = patient.Gender;
            tracked.PhoneNumber = patient.PhoneNumber;
            tracked.Email = patient.Email;
            tracked.Address = patient.Address;
            tracked.MedicalHistory = patient.MedicalHistory;
            tracked.MedicalRecordNumber = patient.MedicalRecordNumber;
            tracked.EmergencyContactName = patient.EmergencyContactName;
            tracked.EmergencyContactRelationship = patient.EmergencyContactRelationship;
            tracked.EmergencyContactPhone = patient.EmergencyContactPhone;
            tracked.ConsentToTreatment = patient.ConsentToTreatment;
            tracked.ConsentCapturedUtc = patient.ConsentCapturedUtc;
            tracked.DoctorId = patient.DoctorId;
            await _context.SaveChangesAsync();
        }

        // Delete a patient by ID
        public async Task DeletePatientAsync(int id)
        {
            var patient = await _context.Patients.FindAsync(id);
            if (patient != null)
            {
                _context.Patients.Remove(patient);
                await _context.SaveChangesAsync();
            }
        }
    }
}
