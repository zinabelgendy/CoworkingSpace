namespace CoWorkingSpace.Api.Domain.Entities;

public class Shift : BaseEntity
{
    public int StaffId { get; set; }
    public Staff? Staff { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime? EndAt { get; set; }
    public decimal StartCash { get; set; }
    public decimal? CountedCash { get; set; }
}
