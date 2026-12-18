namespace HospitalManagement.Data.DataModels;

public sealed record DoctorQueue(int DoctorId, string DoctorName, string Department, string Serving,
    int Waiting, string Next, int Completed, int Total)
{
    public static bool IsWaiting(AppointmentStatus status) =>
        status is AppointmentStatus.CheckedIn or AppointmentStatus.WalkIn or AppointmentStatus.Active;

    public static IReadOnlyList<DoctorQueue> Build(IEnumerable<DoctorModel> doctors,
        IEnumerable<AppointmentModel> appointments, DateTime today)
    {
        var visits = appointments.Where(a => a.AppointmentDateTime.Date == today.Date).ToLookup(a => a.DoctorId);
        return doctors.Where(d => d.IsActive || visits.Contains(d.Id)).Select(d =>
        {
            var rows = visits[d.Id].OrderBy(a => a.QueueRank).ThenBy(a => a.QueueNumber).ToList();
            var waiting = rows.Where(a => IsWaiting(a.Status)).ToList();
            var current = rows.Where(a => a.Status == AppointmentStatus.InProgress).ToList();
            return new DoctorQueue(d.Id, d.DoctorName, d.Department,
                current.Count == 0 ? "—" : string.Join(", ", current.Select(a => a.QueueLabel)),
                waiting.Count, waiting.FirstOrDefault()?.QueueLabel ?? "—",
                rows.Count(a => a.Status == AppointmentStatus.Completed), rows.Count);
        }).OrderByDescending(q => q.Serving != "—").ThenByDescending(q => q.Waiting)
          .ThenBy(q => q.DoctorName).ThenBy(q => q.DoctorId).ToList();
    }
}

public sealed class QueueConflictException(string message) : InvalidOperationException(message);
