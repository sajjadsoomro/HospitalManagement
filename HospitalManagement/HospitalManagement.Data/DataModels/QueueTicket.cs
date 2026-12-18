namespace HospitalManagement.Data.DataModels;

// Retain issued numbers even if a booking is moved to another day or clinician.
public sealed class QueueTicket
{
    public DateOnly Day { get; set; }
    public int DoctorId { get; set; }
    public int Number { get; set; }
    public int AppointmentId { get; set; }
}
