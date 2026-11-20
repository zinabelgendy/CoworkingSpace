using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Domain.Entities;

public class Payment : BaseEntity
{
    public int VisitId { get; set; }
    public Visit? Visit { get; set; }
    public int ShiftId { get; set; }
    public Shift? Shift { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public string? ChangeNote { get; set; }      // why the total was changed
}
