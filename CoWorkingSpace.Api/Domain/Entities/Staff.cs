using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Domain.Entities;

public class Staff : BaseEntity
{
    public string Name { get; set; } = "";
    public StaffRole Role { get; set; }
    public string PinHash { get; set; } = "";
    public bool IsPaused { get; set; }
    public string Language { get; set; } = "ar";
    public string? UserId { get; set; }          // filled for the owner only
}
