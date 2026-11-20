using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Domain.Entities;

public class Booking : BaseEntity
{
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int SpaceId { get; set; }
    public Space? Space { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public int People { get; set; } = 1;
    public string? Note { get; set; }
    public BookingStatus Status { get; set; }
}
