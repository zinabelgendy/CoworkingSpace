using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>Kitchen and shop items, with optional stock tracking.</summary>
public class Product : WorkspaceRecord
{
    [Required, MaxLength(120)] public required string Name { get; set; }
    [Range(-1000000, 1000000), Precision(18, 3)] public decimal QuantityOnHand { get; set; }
    [Range(0, 1000000), Precision(18, 3)] public decimal LowStockThreshold { get; set; }
    [Required, MaxLength(30)] public string Unit { get; set; } = "item";
    [MaxLength(64)] public string? Sku { get; set; }
    [Required, MaxLength(60)] public string Category { get; set; } = "Other";
    [Money, Precision(18, 4)] public decimal Price { get; set; }
    [Money, Precision(18, 4)] public decimal Cost { get; set; }
    public bool FreeForMembers { get; set; }
    public bool TracksStock { get; set; } = true;
}
