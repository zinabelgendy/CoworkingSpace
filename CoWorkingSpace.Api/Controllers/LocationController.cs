using CoWorkingSpace.Api.Features.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoWorkingSpace.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/location")]
public class LocationController(LocationCatalog locationCatalog) : ControllerBase
{
    [HttpGet("countries")]
    public IActionResult GetCountries() => Ok(locationCatalog.Countries);

    [HttpGet("countries/{countryId:int}/states")]
    public IActionResult GetStates(int countryId)
    {
        if (!locationCatalog.TryGetStates(countryId, out var states))
            return NotFound("Country ID was not found.");

        return Ok(states);
    }

    [HttpGet("states/{stateId:int}/cities")]
    public IActionResult GetCities(int stateId)
    {
        if (!locationCatalog.TryGetCities(stateId, out var cities))
            return NotFound("State ID was not found.");

        return Ok(cities);
    }
}
