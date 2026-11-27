namespace CoWorkingSpace.Api.Domain.Entities;

public class Workspace
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";          // only our team sees it
    public string PhoneCode { get; set; } = "+20";
    public int? CountryId { get; set; }
    public int? StateId { get; set; }
    public int? CityId { get; set; }
    public string? Area { get; set; }                // becomes the branch name
    public string Currency { get; set; } = "EGP";    // set from the country
    public bool Open24Hours { get; set; }
    public bool EveryDaySameHours { get; set; }

    public string OwnerUserId { get; set; } = "";    // the Identity user who created it
    public bool SetupCompleted { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<OpeningHour> OpeningHours { get; set; } = [];
}
