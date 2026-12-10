namespace CoWorkingSpace.Api.Domain.Entities;
public class Customer : BaseEntity
{
    public string Name { get; set; } = "";
    public string PhoneCode { get; set; } = "+20";
    public string Phone { get; set; } = "";        // digits only, as typed (Egypt: 01012345678)
    public decimal Balance { get; set; }           // old balance (Pay later)

    // search helpers, filled by the service, never by the client
    public string NameKey { get; set; } = "";      // normalized name
    public string NameSkeleton { get; set; } = ""; // Latin "sounds-like" key (Karim = Kareem = Careem)

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}