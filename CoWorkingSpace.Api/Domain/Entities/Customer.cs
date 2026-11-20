namespace CoWorkingSpace.Api.Domain.Entities;

public class Customer : BaseEntity
{
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public decimal Balance { get; set; }         // old balance (Pay later)
}
