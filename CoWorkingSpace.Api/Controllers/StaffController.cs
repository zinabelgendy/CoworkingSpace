using Microsoft.AspNetCore.Mvc;
using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Features.Dto;
using CoWorkingSpace.Api.Features.Interfaces;
using Microsoft.AspNetCore.Authorization;

namespace CoWorkingSpace.Api.Controllers;

[ApiController]
[Route("api/staff")]
[Authorize(Roles = "Owner")]
public class StaffController(IStaffService staff) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await staff.ListAsync());

    [HttpPost]
    public async Task<IActionResult> Add(AddStaffRequest req) => Handle(await staff.AddAsync(req));
}