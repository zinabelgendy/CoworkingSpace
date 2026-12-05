using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Domain.Entities;

public class VirtualService
{
    public int Id { get; set; }
    public int SpaceId { get; set; }
    public Space? Space { get; set; }
    public VirtualServiceKind KindId { get; set; }
    public string Name { get; set; } = "";
    public int? Quantity { get; set; }
    public string? Unit { get; set; }
}
