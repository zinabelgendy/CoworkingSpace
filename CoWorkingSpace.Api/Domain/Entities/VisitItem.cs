namespace CoWorkingSpace.Api.Domain.Entities;

public class VisitItem : BaseEntity
{
    public int VisitId { get; set; }
    public Visit? Visit { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Qty { get; set; }
    public decimal Price { get; set; }
}
