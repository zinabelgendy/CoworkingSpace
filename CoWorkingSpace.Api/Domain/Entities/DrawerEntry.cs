using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Domain.Entities;

public class DrawerEntry : BaseEntity
{
    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }
    public DrawerEntryType Type { get; set; }
    public decimal Amount { get; set; }
    public string? Note { get; set; }
}
