namespace CoWorkingSpace.Api.Features.Dto;

public record CreateWorkspaceRequest(
    string OwnerName, string WorkspaceName,
    string Phone, string PhoneCode,
    int CountryId, int StateId, int? CityId, string? Area,
    bool EveryDaySameHours,
    bool Open24Hours, List<OpeningHourDto> OpeningHours,
    // The same for every try at adding one branch, so a retry after a lost
    // answer gets the branch made the first time instead of a second one.
    Guid? AddKey = null);

public record OpeningHourDto(DayOfWeek Day, bool IsClosed, TimeOnly OpensAt, TimeOnly ClosesAt);

public record UpdateWorkspaceRequest(
    string Name, string Phone, string PhoneCode,
    int CountryId, int StateId, int? CityId, string? Area,
    bool EveryDaySameHours,
    bool Open24Hours, List<OpeningHourDto> OpeningHours);
