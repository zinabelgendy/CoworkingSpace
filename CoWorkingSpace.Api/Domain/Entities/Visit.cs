using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Domain.Entities;

public class Visit : BaseEntity
{
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int SpaceId { get; set; }
    public Space? Space { get; set; }
    public int? BookingId { get; set; }
    public Booking? Booking { get; set; }
    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }
    public DateTime CheckIn { get; set; }
    public DateTime? CheckOut { get; set; }
    public int People { get; set; } = 1;
    public VisitStatus Status { get; set; }
}
