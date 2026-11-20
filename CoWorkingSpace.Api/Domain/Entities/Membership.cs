namespace CoWorkingSpace.Api.Domain.Entities;

public class Membership : BaseEntity
{
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int PlanId { get; set; }
    public Plan? Plan { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}
