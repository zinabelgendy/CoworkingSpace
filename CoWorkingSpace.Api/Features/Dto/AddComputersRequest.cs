namespace CoWorkingSpace.Api.Features.Dto;

public record AddComputersRequest(int Count, List<string>? Names, decimal PricePerHour);