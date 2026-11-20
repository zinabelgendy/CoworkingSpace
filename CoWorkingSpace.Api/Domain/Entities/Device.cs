namespace CoWorkingSpace.Api.Domain.Entities;

public class Device : BaseEntity
{
    public string Name { get; set; } = "";
    public bool IsFrontDesk { get; set; }
    public DateTime LastSeen { get; set; }
    public bool SignedOut { get; set; }
}
