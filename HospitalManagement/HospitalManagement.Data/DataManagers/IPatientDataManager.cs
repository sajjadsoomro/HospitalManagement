// In the Data Access Project (e.g., HospitalManagement.Data)

using HospitalManagement.Data.DataModels;

namespace HospitalManagement.Data.DataManagers
{
    public interface IPatientDataManager
    {
        Task<IEnumerable<PatientModel>> GetAllPatientsAsync();
        async Task<PatientPage> SearchAsync(string term, DateTime? birthDate, int page, int size, CancellationToken token = default)
        {
            var results = PatientSearch.Filter((await GetAllPatientsAsync()).AsQueryable(), term, birthDate);
            return new PatientPage(results.Skip((page - 1) * size).Take(size).ToList(), results.Count());
        }
        async Task<int> CountAsync() => (await GetAllPatientsAsync()).Count();
        Task<PatientModel?> GetPatientByIdAsync(int id);
        Task<IEnumerable<PatientModel>> FindPotentialDuplicatesAsync(PatientModel patient);
        Task AddPatientAsync(PatientModel patient);
        Task UpdatePatientAsync(PatientModel patient);
        Task DeletePatientAsync(int id);
    }
}
