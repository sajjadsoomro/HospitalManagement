namespace HospitalManagement.Data.DataModels;

public enum BookingMode { Hybrid, Scheduled, WalkIn }
public enum ServingOrder { Ticket, Arrival, ScheduledFirst }

public sealed class QueueSettings
{
    public int Version { get; set; }
    public BookingMode Mode { get; set; }
    public ServingOrder Order { get; set; }
    public bool SharedNumbers { get; set; }
    public bool AllowAdvance { get; set; } = true;
    public int FirstNumber { get; set; } = 1;
    public Dictionary<int, BookingMode> Overrides { get; set; } = [];

    public BookingMode ForDoctor(int id) => Overrides.GetValueOrDefault(id, Mode);

    public void Validate()
    {
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(Order) || FirstNumber is < 1 or > 999 ||
            Overrides is null || Overrides.Values.Any(v => !Enum.IsDefined(v)))
            throw new QueueConflictException("Choose valid queue settings and a starting number from 1 to 999.");
    }

    public void CheckBooking(AppointmentModel visit, DateTime now)
    {
        var mode = ForDoctor(visit.DoctorId);
        if (visit.Status == AppointmentStatus.WalkIn)
        {
            if (mode == BookingMode.Scheduled)
                throw new QueueConflictException("This doctor accepts scheduled appointments only.");
            visit.AppointmentDateTime = now;
            return;
        }
        if (mode == BookingMode.WalkIn)
            throw new QueueConflictException("This doctor accepts walk-ins only.");
        if (!AllowAdvance && visit.AppointmentDateTime.Date != now.Date)
            throw new QueueConflictException("Advance booking is disabled. Choose today.");
        if (visit.AppointmentDateTime < now)
            throw new QueueConflictException("Choose a future appointment time.");
    }
}

public sealed class QueueSettingsRevision
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public DateTime ChangedUtc { get; set; }
    public required string Configuration { get; set; }
}
