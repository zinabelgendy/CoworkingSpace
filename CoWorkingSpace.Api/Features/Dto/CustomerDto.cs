namespace CoWorkingSpace.Api.Features.Dto;

public record CreateCustomerRequest(string Name, string Phone, string? PhoneCode);
public record UpdateCustomerRequest(string Name, string Phone, string? PhoneCode);
public enum CustomerFilter { All, OnPlan, WalkIn, Owes }
public record CustomerQuery(
    string? Search,
    CustomerFilter Filter = CustomerFilter.All,
    int Page = 1,
    int PageSize = 50);

public record CustomerDto(
    int Id,
    string Name,
    string PhoneCode,
    string Phone,
    string? PlanName,          // null = walk-in
    int? PlanDay,              // "Day 8 of 30"
    int? PlanDays,
    DateOnly? PlanEndDate,
    int Visits,
    DateTime? LastVisit,
    bool IsInNow,
    DateTime? InSince,
    decimal Owes);

public record CustomerListResponse(
    List<CustomerDto> Items,
    int Matching,    // "Showing 5 of 19"
    int Total,       // "19 customers"
    int OnPlan,      // "8 on a plan"
    int Owing);      // "2 owe money"
public record CustomerMatchDto(CustomerDto Customer, string Reason);   // "SamePhone" or "SimilarName"
