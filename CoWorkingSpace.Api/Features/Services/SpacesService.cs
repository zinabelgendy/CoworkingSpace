using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Features.Services;

public class SpacesService(AppDbContext db, ICurrentWorkspace ws) : ISpacesService
{
    const string ComputerPrefix = "Computer ";

    public async Task<List<SpaceDto>> ListAsync()
    {
        var id = await ws.IdAsync();
        return await db.Spaces.Where(s => s.WorkspaceId == id)
            .Include(s => s.VirtualServices)
            .OrderBy(s => s.Kind).ThenBy(s => s.Name)
            .Select(s => new SpaceDto(s.Id, s.Name, s.Kind, s.Capacity, s.PricePerHour,
                s.VirtualServices.Select(service => new VirtualServiceDto(
                    service.KindId, service.Name, service.Quantity, service.Unit)).ToList()))
            .ToListAsync();
    }

    public async Task<Result> AddAsync(List<SpaceDto> items)
    {
        var id = await ws.IdAsync();
        // Rows left blank in the setup form are skipped on purpose.
        var valid = items.Where(i => !string.IsNullOrWhiteSpace(i.Name)).ToList();
        if (valid.Count == 0)
            return Result.Fail(ErrorKind.Validation, "Add at least one space with a name.");

        foreach (var item in valid)
        {
            var validationError = ValidateSpace(item);
            if (validationError is not null)
                return Result.Fail(ErrorKind.Validation, validationError);
        }

        var names = valid.Select(i => i.Name.Trim()).ToList();
        var repeated = names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (repeated is not null)
            return Result.Fail(ErrorKind.Validation, $"The name \"{repeated.Key}\" is used more than once.");

        var taken = await ExistingNamesAsync(id);
        var clash = names.FirstOrDefault(taken.Contains);
        if (clash is not null)
            return Result.Fail(ErrorKind.Conflict, $"There is already a space named \"{clash}\".");

        db.Spaces.AddRange(valid.Select(i => new Space
        {
            WorkspaceId = id,
            Name = i.Name.Trim(),
            Kind = i.Kind,
            Capacity = i.Capacity,
            PricePerHour = i.PricePerHour,
            VirtualServices = CreateVirtualServices(i)
        }));
        await db.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> AddComputersAsync(AddComputersRequest req)
    {
        var id = await ws.IdAsync();
        if (req.Count is < 1 or > 200)
            return Result.Fail(ErrorKind.Validation, "Count must be between 1 and 200.");
        if (req.PricePerHour < 0)
            return Result.Fail(ErrorKind.Validation, "Price per hour cannot be negative.");

        var taken = await ExistingNamesAsync(id);
        // Auto names continue after the highest existing "Computer N".
        var next = taken
            .Select(n => Regex.Match(n, $"^{ComputerPrefix}(\\d+)$", RegexOptions.IgnoreCase))
            .Where(m => m.Success && int.TryParse(m.Groups[1].Value, out _))
            .Select(m => int.Parse(m.Groups[1].Value))
            .DefaultIfEmpty(0).Max() + 1;

        var newNames = new List<string>();
        for (var i = 0; i < req.Count; i++)
        {
            var given = req.Names?.ElementAtOrDefault(i)?.Trim();
            string name;
            if (string.IsNullOrEmpty(given))
            {
                do name = $"{ComputerPrefix}{next++}";
                while (taken.Contains(name));
            }
            else
            {
                if (given.Length > InputLimits.Name)
                    return Result.Fail(ErrorKind.Validation, $"Names can be at most {InputLimits.Name} characters.");
                if (taken.Contains(given))
                    return Result.Fail(ErrorKind.Conflict, $"There is already a space named \"{given}\".");
                name = given;
            }
            taken.Add(name);   // also catches the same name twice in this request
            newNames.Add(name);
        }

        db.Spaces.AddRange(newNames.Select(name => new Space
        {
            WorkspaceId = id,
            Name = name,
            Kind = SpaceKind.Computer,
            Capacity = 1,
            PricePerHour = req.PricePerHour
        }));
        await db.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> UpdateAsync(int spaceId, SpaceDto dto)
    {
        var id = await ws.IdAsync();
        var space = await db.Spaces.Include(s => s.VirtualServices)
            .FirstOrDefaultAsync(s => s.Id == spaceId && s.WorkspaceId == id);
        if (space is null) return Result.Fail(ErrorKind.NotFound, "Space not found.");

        if (string.IsNullOrWhiteSpace(dto.Name))
            return Result.Fail(ErrorKind.Validation, "Space name is required.");

        var validationError = ValidateSpace(dto);
        if (validationError is not null)
            return Result.Fail(ErrorKind.Validation, validationError);

        var name = dto.Name.Trim();
        var taken = await ExistingNamesAsync(id, exceptSpaceId: spaceId);
        if (taken.Contains(name))
            return Result.Fail(ErrorKind.Conflict, $"There is already a space named \"{name}\".");

        space.Name = name;
        space.Kind = dto.Kind;
        space.Capacity = dto.Capacity;
        space.PricePerHour = dto.PricePerHour;
        db.VirtualServices.RemoveRange(space.VirtualServices);
        space.VirtualServices = CreateVirtualServices(dto);
        await db.SaveChangesAsync();
        return Result.Ok();
    }

    async Task<HashSet<string>> ExistingNamesAsync(int workspaceId, int? exceptSpaceId = null)
    {
        var names = await db.Spaces
            .Where(s => s.WorkspaceId == workspaceId && s.Id != exceptSpaceId)
            .Select(s => s.Name)
            .ToListAsync();
        return names.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string? ValidateSpace(SpaceDto item)
    {
        if (!Enum.IsDefined(item.Kind))
            return "Space kind is invalid.";
        if (item.Name.Trim().Length > InputLimits.Name)
            return $"Space names can be at most {InputLimits.Name} characters.";
        if (item.Kind != SpaceKind.VirtualOffice && item.Capacity < 1)
            return "Capacity must be at least 1 for physical spaces.";
        if (item.Capacity < 0)
            return "Capacity cannot be negative.";
        if (item.PricePerHour < 0)
            return "Price per hour cannot be negative.";
        return ValidateVirtualServices(item);
    }

    private static string? ValidateVirtualServices(SpaceDto item)
    {
        var services = item.VirtualServices ?? [];

        if (item.Kind != SpaceKind.VirtualOffice && services.Count > 0)
            return "Virtual services can only be added to a virtual office.";

        if (services.Any(service => !Enum.IsDefined(service.KindId)))
            return "Virtual service kind is invalid.";

        if (services.Where(service => service.KindId != VirtualServiceKind.Other)
            .GroupBy(service => service.KindId).Any(group => group.Count() > 1))
            return "A virtual service kind can only be selected once.";

        if (services.Any(service => service.KindId == VirtualServiceKind.Other &&
            string.IsNullOrWhiteSpace(service.Name)))
            return "A name is required for an Other virtual service.";

        if (services.Any(service => (service.Name?.Trim().Length ?? 0) > InputLimits.Name))
            return $"Virtual service names can be at most {InputLimits.Name} characters.";

        if (services.Any(service => (service.Unit?.Trim().Length ?? 0) > InputLimits.Unit))
            return $"Virtual service units can be at most {InputLimits.Unit} characters.";

        if (services.Any(service => service.Quantity is <= 0))
            return "Virtual service quantity must be greater than zero.";

        return null;
    }

    private static List<VirtualService> CreateVirtualServices(SpaceDto item) =>
        item.Kind == SpaceKind.VirtualOffice
            ? (item.VirtualServices ?? []).Select(service => new VirtualService
            {
                KindId = service.KindId,
                Name = service.KindId == VirtualServiceKind.Other
                    ? service.Name!.Trim()
                    : service.KindId.ToString(),
                Quantity = service.Quantity,
                Unit = service.Unit?.Trim()
            }).ToList()
            : [];

    public async Task<Result> DeleteAsync(int spaceId)
    {
        var id = await ws.IdAsync();
        var space = await db.Spaces.Include(s => s.VirtualServices)
            .FirstOrDefaultAsync(s => s.Id == spaceId && s.WorkspaceId == id);
        if (space is null) return Result.Fail(ErrorKind.NotFound, "Space not found.");

        var now = DateTimeOffset.UtcNow;
        if (await db.Bookings.AnyAsync(b => b.WorkspaceId == id && b.SpaceName == space.Name &&
                (b.EndsAt > now || (b.Until != null && b.Until > now)) &&
                b.Status != BookingStatus.Cancelled && b.Status != BookingStatus.Completed))
            return Result.Fail(ErrorKind.Conflict, "This space has upcoming bookings.");
        if (await db.Visits.AnyAsync(v => v.WorkspaceId == id && v.SpaceName == space.Name))
            return Result.Fail(ErrorKind.Conflict, "This space has past visits. Keep it for your reports.");

        db.VirtualServices.RemoveRange(space.VirtualServices);
        db.Spaces.Remove(space);
        await db.SaveChangesAsync();
        return Result.Ok();
    }
}
