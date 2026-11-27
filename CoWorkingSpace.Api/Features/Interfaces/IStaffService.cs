
using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Features.Dto;

namespace CoWorkingSpace.Api.Features.Interfaces;

public interface IStaffService
{
    Task<List<StaffDto>> ListAsync();
    Task<Result> AddAsync(AddStaffRequest req);
}
