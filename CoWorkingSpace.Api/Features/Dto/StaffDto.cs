
using static CoWorkingSpace.Api.Domain.Enum;
namespace CoWorkingSpace.Api.Features.Dto;

public record StaffDto(int Id, string Name, StaffRole Role, bool IsPaused);