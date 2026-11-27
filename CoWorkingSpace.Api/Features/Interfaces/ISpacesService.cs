
using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Features.Dto;

namespace CoWorkingSpace.Api.Features.Interfaces;   

public interface ISpacesService
{
    Task<List<SpaceDto>> ListAsync();
    Task<Result> AddAsync(List<SpaceDto> items);
    Task<Result> AddComputersAsync(AddComputersRequest req);
    Task<Result> UpdateAsync(int spaceId, SpaceDto dto);
    Task<Result> DeleteAsync(int spaceId);
}