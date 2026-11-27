namespace CoWorkingSpace.Api.Features.Dto;


using static CoWorkingSpace.Api.Domain.Enum;

public record SpaceDto(int? Id, string Name, SpaceKind Kind, int Capacity, decimal PricePerHour);