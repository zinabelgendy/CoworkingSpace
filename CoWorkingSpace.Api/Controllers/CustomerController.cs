using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Features.Dto;
namespace CoWorkingSpace.Api.Controllers;

[ApiController]
[Route("api/customers")]
[Authorize]     // owner now; staff will be allowed too once PIN login exists
public class CustomersController(ICustomerService customers) : ApiControllerBase
{
    [HttpGet]                                   // Customers page: search + filter + counts
    public async Task<IActionResult> List([FromQuery] CustomerQuery query) =>
        Ok(await customers.ListAsync(query));

    [HttpGet("search")]                         // check-in: ?q=0102 or ?q=kareem
    public async Task<IActionResult> Search([FromQuery] string? q) =>
        Ok(await customers.SearchAsync(q));

    [HttpGet("match")]                          // "Already a customer?" card
    public async Task<IActionResult> Match([FromQuery] string? name, [FromQuery] string? phone,
                                           [FromQuery] string? phoneCode)
    {
        var match = await customers.FindMatchAsync(name, phone, phoneCode);
        return match is null ? NoContent() : Ok(match);
    }

    [HttpGet("{id:int}")]                       // customer card
    public async Task<IActionResult> Get(int id) => Handle(await customers.GetAsync(id));

    [HttpPost]
    public async Task<IActionResult> Create(CreateCustomerRequest req) =>
        Handle(await customers.CreateAsync(req));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateCustomerRequest req) =>
        Handle(await customers.UpdateAsync(id, req));
}
