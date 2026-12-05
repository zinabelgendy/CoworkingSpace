using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.EntityFrameworkCore;
using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Features.Services;

public class SpacesService(AppDbContext db, ICurrentWorkspace ws) : ISpacesService
{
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
        var valid = items.Where(i => !string.IsNullOrWhiteSpace(i.Name)).ToList();

        if (valid.Any(i => i.Kind != SpaceKind.VirtualOffice && i.Capacity < 1))
            return Result.Fail(ErrorKind.Validation, "Capacity must be at least 1 for physical spaces.");

        foreach (var item in valid)
        {
            var validationError = ValidateVirtualServices(item);
            if (validationError is not null)
                return Result.Fail(ErrorKind.Validation, validationError);
        }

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

        for (var i = 0; i < req.Count; i++)
        {
            var name = req.Names?.ElementAtOrDefault(i);
            db.Spaces.Add(new Space
            {
                WorkspaceId = id,
                Name = string.IsNullOrWhiteSpace(name) ? $"Computer {i + 1}" : name.Trim(),
                Kind = SpaceKind.Computer,
                Capacity = 1,
                PricePerHour = req.PricePerHour
            });
        }
        await db.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> UpdateAsync(int spaceId, SpaceDto dto)
    {
        var id = await ws.IdAsync();
        var space = await db.Spaces.Include(s => s.VirtualServices)
            .FirstOrDefaultAsync(s => s.Id == spaceId && s.WorkspaceId == id);
        if (space is null) return Result.Fail(ErrorKind.NotFound, "Space not found.");

        if (dto.Kind != SpaceKind.VirtualOffice && dto.Capacity < 1)
            return Result.Fail(ErrorKind.Validation, "Capacity must be at least 1 for physical spaces.");

        var validationError = ValidateVirtualServices(dto);
        if (validationError is not null)
            return Result.Fail(ErrorKind.Validation, validationError);

        space.Name = dto.Name.Trim();
        space.Kind = dto.Kind;
        space.Capacity = dto.Capacity;
        space.PricePerHour = dto.PricePerHour;
        db.VirtualServices.RemoveRange(space.VirtualServices);
        space.VirtualServices = CreateVirtualServices(dto);
        await db.SaveChangesAsync();
        return Result.Ok();
    }

    private static string? ValidateVirtualServices(SpaceDto item)
    {
        var services = item.VirtualServices ?? [];
        if (!Enum.IsDefined(item.Kind))
            return "Space kind is invalid.";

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

        if (await db.Bookings.AnyAsync(b => b.SpaceId == spaceId && b.EndAt > DateTime.UtcNow))
            return Result.Fail(ErrorKind.Conflict, "This space has upcoming bookings.");
        if (await db.Visits.AnyAsync(v => v.SpaceId == spaceId))
            return Result.Fail(ErrorKind.Conflict, "This space has past visits. Keep it for your reports.");

        db.VirtualServices.RemoveRange(space.VirtualServices);
        db.Spaces.Remove(space);
        await db.SaveChangesAsync();
        return Result.Ok();
    }
}