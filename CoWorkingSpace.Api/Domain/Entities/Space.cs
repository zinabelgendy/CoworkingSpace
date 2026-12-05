using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Domain.Entities;

public class Space : BaseEntity
{
    public string Name { get; set; } = "";
    public SpaceKind Kind { get; set; }
    public int Capacity { get; set; }
    public decimal PricePerHour { get; set; }
    public List<VirtualService> VirtualServices { get; set; } = [];
}
