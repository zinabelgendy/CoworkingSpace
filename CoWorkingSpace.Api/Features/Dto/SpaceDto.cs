namespace CoWorkingSpace.Api.Features.Dto;


using static CoWorkingSpace.Api.Domain.Enum;

public record SpaceDto(
    int? Id, string Name, SpaceKind Kind, int Capacity, decimal PricePerHour,
    List<VirtualServiceDto>? VirtualServices = null);

public record VirtualServiceDto(
    VirtualServiceKind KindId, string? Name, int? Quantity = null, string? Unit = null);