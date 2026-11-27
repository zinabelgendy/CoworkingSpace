using Microsoft.AspNetCore.Mvc;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Services;
using CoWorkingSpace.Api.Domain;
using Microsoft.AspNetCore.Identity;
using CoWorkingSpace.Api.Features.Dto;

namespace CoWorkingSpace.Api.Controllers;

    
[ApiController]
[Route("api/auth")]
public class AuthController(UserManager<ApplicationUser> users, TokenService tokens)
    : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest req)
    {
        var user = new ApplicationUser { UserName = req.Email, Email = req.Email };
        var result = await users.CreateAsync(user, req.Password);
        if (!result.Succeeded)
            return BadRequest(result.Errors.Select(e => e.Description));

        await users.AddToRoleAsync(user, "Owner");
        return Ok(new AuthResponse(tokens.Create(user, ["Owner"])));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest req)
    {
        var user = await users.FindByEmailAsync(req.Email);
        if (user is null || !await users.CheckPasswordAsync(user, req.Password))
            return Unauthorized("Wrong email or password.");

        return Ok(new AuthResponse(tokens.Create(user, await users.GetRolesAsync(user))));
    }
}

