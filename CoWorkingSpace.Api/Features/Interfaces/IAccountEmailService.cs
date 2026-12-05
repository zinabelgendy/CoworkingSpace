using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Interfaces;

public interface IAccountEmailService
{
    Task SendConfirmationAsync(ApplicationUser user);
    Task SendPasswordResetAsync(ApplicationUser user);
}
