using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Helpers;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Features.Services;

public partial class CustomerService(AppDbContext db, ICurrentWorkspace ws) : ICustomerService
{
    static DateOnly Today() => DateOnly.FromDateTime(DateTime.UtcNow);

    [GeneratedRegex(@"^[\d\u0660-\u0669\u06F0-\u06F9\s+\-]+$")]
    private static partial Regex PhoneLike();

    // ---------- list (Customers page) ----------
    public async Task<CustomerListResponse> ListAsync(CustomerQuery query)
    {
        var wsId = await ws.IdAsync();
        var today = Today();
        var all = db.Customers.AsNoTracking().Where(c => c.WorkspaceId == wsId);

        var q = all;
        if (query.Search is { Length: >= 3 }) q = ApplySearch(q, query.Search);

        q = query.Filter switch
        {
            CustomerFilter.OnPlan => q.Where(c => db.Memberships.Any(m =>
                m.CustomerId == c.Id && m.StartDate <= today && m.EndDate >= today)),
            CustomerFilter.WalkIn => q.Where(c => !db.Memberships.Any(m =>
                m.CustomerId == c.Id && m.StartDate <= today && m.EndDate >= today)),
            CustomerFilter.Owes => q.Where(c => c.Balance > 0),
            _ => q
        };

        var page = Math.Max(query.Page, 1);
        var size = Math.Clamp(query.PageSize, 1, 200);

        var rows = await q.OrderBy(c => c.Name).Skip((page - 1) * size).Take(size).ToListAsync();

        return new CustomerListResponse(
            Items: await ToDtosAsync(rows),
            Matching: await q.CountAsync(),
            Total: await all.CountAsync(),
            OnPlan: await all.CountAsync(c => db.Memberships.Any(m =>
                m.CustomerId == c.Id && m.StartDate <= today && m.EndDate >= today)),
            Owing: await all.CountAsync(c => c.Balance > 0));
    }

    // ---------- check-in search ----------
    public async Task<List<CustomerDto>> SearchAsync(string? q)
    {
        if (q is null || q.Trim().Length < 3) return [];

        var wsId = await ws.IdAsync();
        var rows = await ApplySearch(db.Customers.AsNoTracking().Where(c => c.WorkspaceId == wsId), q)
            .OrderBy(c => c.Name).Take(10).ToListAsync();

        return (await ToDtosAsync(rows))
            .OrderByDescending(c => c.IsInNow).ThenBy(c => c.Name).ToList();   // "In now" first
    }

    // ---------- "Already a customer?" while typing a new one ----------
    public async Task<CustomerMatchDto?> FindMatchAsync(string? name, string? phone, string? phoneCode)
    {
        var wsId = await ws.IdAsync();
        var code = string.IsNullOrWhiteSpace(phoneCode) ? "+20" : phoneCode.Trim();
        var digits = TextNormalizer.Digits(phone);
        var baseQ = db.Customers.AsNoTracking().Where(c => c.WorkspaceId == wsId);

        // 4+ digits typed: the phone decides (a different number hides the match)
        if (digits.Length >= 4)
        {
            var same = await baseQ.FirstOrDefaultAsync(c => c.PhoneCode == code && c.Phone == digits);
            return same is null ? null : new CustomerMatchDto((await ToDtosAsync([same]))[0], "SamePhone");
        }

        var key = TextNormalizer.Name(name);
        if (key.Length < 3) return null;

        var similar = await ApplySearch(baseQ, name!).OrderBy(c => c.Name).FirstOrDefaultAsync();
        return similar is null ? null : new CustomerMatchDto((await ToDtosAsync([similar]))[0], "SimilarName");
    }

    // ---------- the customer card ----------
    public async Task<Result<CustomerDto>> GetAsync(int id)
    {
        var wsId = await ws.IdAsync();
        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.WorkspaceId == wsId);
        if (c is null) return Result<CustomerDto>.Fail(ErrorKind.NotFound, "Customer not found.");

        return Result<CustomerDto>.Ok((await ToDtosAsync([c]))[0]);
    }

    // ---------- create ----------
    public async Task<Result<CustomerDto>> CreateAsync(CreateCustomerRequest req)
    {
        var wsId = await ws.IdAsync();
        var name = req.Name?.Trim() ?? "";
        var code = string.IsNullOrWhiteSpace(req.PhoneCode) ? "+20" : req.PhoneCode.Trim();
        var phone = TextNormalizer.Digits(req.Phone);

        if (name.Length < 2)
            return Result<CustomerDto>.Fail(ErrorKind.Validation, "Enter the customer's name.");
        if (PhoneRules.Validate(code, phone) is { } phoneError)
            return Result<CustomerDto>.Fail(ErrorKind.Validation, phoneError);

        if (await db.Customers.AnyAsync(c => c.WorkspaceId == wsId && c.PhoneCode == code && c.Phone == phone))
            return Result<CustomerDto>.Fail(ErrorKind.Conflict, "A customer with this phone number already exists.");

        var customer = new Customer
        {
            WorkspaceId = wsId,
            Name = name,
            PhoneCode = code,
            Phone = phone,
            NameKey = TextNormalizer.Name(name),
            NameSkeleton = TextNormalizer.Skeleton(name)
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync();

        return Result<CustomerDto>.Ok((await ToDtosAsync([customer]))[0]);
    }

    // ---------- update ----------
    public async Task<Result> UpdateAsync(int id, UpdateCustomerRequest req)
    {
        var wsId = await ws.IdAsync();
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id && c.WorkspaceId == wsId);
        if (customer is null) return Result.Fail(ErrorKind.NotFound, "Customer not found.");

        var name = req.Name?.Trim() ?? "";
        var code = string.IsNullOrWhiteSpace(req.PhoneCode) ? "+20" : req.PhoneCode.Trim();
        var phone = TextNormalizer.Digits(req.Phone);

        if (name.Length < 2) return Result.Fail(ErrorKind.Validation, "Enter the customer's name.");
        if (PhoneRules.Validate(code, phone) is { } phoneError)
            return Result.Fail(ErrorKind.Validation, phoneError);

        if (await db.Customers.AnyAsync(c => c.WorkspaceId == wsId && c.Id != id &&
                                             c.PhoneCode == code && c.Phone == phone))
            return Result.Fail(ErrorKind.Conflict, "Another customer already has this phone number.");

        customer.Name = name; customer.PhoneCode = code; customer.Phone = phone;
        customer.NameKey = TextNormalizer.Name(name);
        customer.NameSkeleton = TextNormalizer.Skeleton(name);
        await db.SaveChangesAsync();
        return Result.Ok();
    }

    // ---------- private helpers ----------
    static IQueryable<Customer> ApplySearch(IQueryable<Customer> q, string search)
    {
        var s = search.Trim();

        if (PhoneLike().IsMatch(s))                          // looks like a phone number
        {
            var digits = TextNormalizer.Digits(s);
            return q.Where(c => c.Phone.Contains(digits));
        }

        var key = TextNormalizer.Name(s);
        if (TextNormalizer.LatinLetters(key) >= 3)           // Latin: forgive spelling
        {
            var skel = TextNormalizer.Skeleton(s);
            return q.Where(c => c.NameKey.Contains(key) || c.NameSkeleton.Contains(skel));
        }

        return q.Where(c => c.NameKey.Contains(key));        // Arabic or short: normalized match only
    }

    // Loads plan, visit stats and "in now" for a set of customers in 3 queries, then builds the DTOs.
    async Task<List<CustomerDto>> ToDtosAsync(List<Customer> customers)
    {
        var ids = customers.Select(c => c.Id).ToList();
        var today = Today();

        var plans = (await db.Memberships.AsNoTracking()
                .Where(m => ids.Contains(m.CustomerId) && m.StartDate <= today && m.EndDate >= today)
                .Select(m => new { m.CustomerId, PlanName = m.Plan!.Name, Days = m.Plan!.Days, m.StartDate, m.EndDate })
                .ToListAsync())
            .GroupBy(m => m.CustomerId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.EndDate).First());

        var stats = await db.Visits.AsNoTracking()
            .Where(v => ids.Contains(v.CustomerId) && (v.Status == VisitStatus.In || v.Status == VisitStatus.Out))
            .GroupBy(v => v.CustomerId)
            .Select(g => new { CustomerId = g.Key, Count = g.Count(), Last = g.Max(v => v.CheckIn) })
            .ToDictionaryAsync(x => x.CustomerId);

        var inNow = await db.Visits.AsNoTracking()
            .Where(v => ids.Contains(v.CustomerId) && v.Status == VisitStatus.In)
            .Select(v => new { v.CustomerId, v.CheckIn })
            .ToListAsync();

        return customers.Select(c =>
        {
            plans.TryGetValue(c.Id, out var p);
            stats.TryGetValue(c.Id, out var st);
            var now = inNow.FirstOrDefault(v => v.CustomerId == c.Id);

            return new CustomerDto(
                c.Id, c.Name, c.PhoneCode, c.Phone,
                p?.PlanName,
                p is null ? null : today.DayNumber - p.StartDate.DayNumber + 1,
                p?.Days, p?.EndDate,
                st?.Count ?? 0, st?.Last,
                now is not null, now?.CheckIn,
                c.Balance);
        }).ToList();
    }
}