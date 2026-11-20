namespace CoWorkingSpace.Api.Dto;


public record CreateWorkspaceRequest(string OwnerName, string WorkspaceName);

public record OpeningHourDto(DayOfWeek Day, bool IsClosed, TimeOnly OpensAt, TimeOnly ClosesAt);

public record UpdateWorkspaceRequest(
    string Name, string Phone, string PhoneCode,
    string Country, string City, string? Area,
    bool Open24Hours, List<OpeningHourDto> OpeningHours);