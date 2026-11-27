using Microsoft.AspNetCore.Mvc;

using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.AspNetCore.Authorization;

namespace CoWorkingSpace.Api.Controllers;
[ApiController]
[Route("api/spaces")]
[Authorize(Roles = "Owner")]
public class SpacesController(ISpacesService spaces) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await spaces.ListAsync());

    [HttpPost]
    public async Task<IActionResult> Add(List<SpaceDto> items) => Handle(await spaces.AddAsync(items));

    [HttpPost("computers")]
    public async Task<IActionResult> AddComputers(AddComputersRequest req) =>
        Handle(await spaces.AddComputersAsync(req));

    [HttpPut("{spaceId:int}")]
    public async Task<IActionResult> Update(int spaceId, SpaceDto dto) =>
        Handle(await spaces.UpdateAsync(spaceId, dto));

    [HttpDelete("{spaceId:int}")]
    public async Task<IActionResult> Delete(int spaceId) => Handle(await spaces.DeleteAsync(spaceId));
}