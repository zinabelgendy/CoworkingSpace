using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using static CoWorkingSpace.Api.Domain.Enum;

namespace CoWorkingSpace.Api.Features.Services;

public class StaffService(AppDbContext db, ICurrentWorkspace ws, IPinHasher hasher) : IStaffService
{
    public async Task<List<StaffDto>> ListAsync()
    {
        var id = await ws.IdAsync();
        return await db.Staff.Where(s => s.WorkspaceId == id)
            .Select(s => new StaffDto(s.Id, s.Name, s.Role, s.IsPaused))
            .ToListAsync();                                   // PINs are never returned
    }

    public async Task<Result> AddAsync(AddStaffRequest req)
    {
        var id = await ws.IdAsync();
        var name = req.Name?.Trim() ?? "";

        if (name.Length < 2)
            return Result.Fail(ErrorKind.Validation, "Enter a name.");
        if (name.Length > InputLimits.Name)
            return Result.Fail(ErrorKind.Validation, $"Names can be at most {InputLimits.Name} characters.");
        if (!Regex.IsMatch(req.Pin ?? "", @"^\d{4}$"))
            return Result.Fail(ErrorKind.Validation, "PIN must be 4 digits.");

        if (await db.Staff.AnyAsync(s => s.WorkspaceId == id && s.Name == name))
            return Result.Fail(ErrorKind.Conflict, "There is already someone with this name.");

        var hash = hasher.Hash(id, req.Pin);
        if (await db.Staff.AnyAsync(s => s.WorkspaceId == id && s.PinHash == hash))
            return Result.Fail(ErrorKind.Conflict, "This PIN is taken. Pick another.");

        db.Staff.Add(new Staff { WorkspaceId = id, Name = name, Role = StaffRole.Staff, PinHash = hash });
        await db.SaveChangesAsync();
        return Result.Ok();
    }
}