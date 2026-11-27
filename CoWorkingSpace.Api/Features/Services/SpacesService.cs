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
            .OrderBy(s => s.Kind).ThenBy(s => s.Name)
            .Select(s => new SpaceDto(s.Id, s.Name, s.Kind, s.Capacity, s.PricePerHour))
            .ToListAsync();
    }

    public async Task<Result> AddAsync(List<SpaceDto> items)
    {
        var id = await ws.IdAsync();
        var valid = items.Where(i => !string.IsNullOrWhiteSpace(i.Name)).ToList();

        if (valid.Any(i => i.Capacity < 1))
            return Result.Fail(ErrorKind.Validation, "Capacity must be at least 1.");

        db.Spaces.AddRange(valid.Select(i => new Space
        {
            WorkspaceId = id,
            Name = i.Name.Trim(),
            Kind = i.Kind,
            Capacity = i.Capacity,
            PricePerHour = i.PricePerHour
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
        var space = await db.Spaces.FirstOrDefaultAsync(s => s.Id == spaceId && s.WorkspaceId == id);
        if (space is null) return Result.Fail(ErrorKind.NotFound, "Space not found.");

        space.Name = dto.Name.Trim();
        space.Capacity = dto.Capacity;
        space.PricePerHour = dto.PricePerHour;
        await db.SaveChangesAsync();
        return Result.Ok();
    }

    public async Task<Result> DeleteAsync(int spaceId)
    {
        var id = await ws.IdAsync();
        var space = await db.Spaces.FirstOrDefaultAsync(s => s.Id == spaceId && s.WorkspaceId == id);
        if (space is null) return Result.Fail(ErrorKind.NotFound, "Space not found.");

        if (await db.Bookings.AnyAsync(b => b.SpaceId == spaceId && b.EndAt > DateTime.UtcNow))
            return Result.Fail(ErrorKind.Conflict, "This space has upcoming bookings.");
        if (await db.Visits.AnyAsync(v => v.SpaceId == spaceId))
            return Result.Fail(ErrorKind.Conflict, "This space has past visits. Keep it for your reports.");

        db.Spaces.Remove(space);
        await db.SaveChangesAsync();
        return Result.Ok();
    }
}