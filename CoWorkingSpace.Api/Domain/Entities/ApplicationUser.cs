using Microsoft.AspNetCore.Identity;

namespace CoWorkingSpace.Api.Domain.Entities
{
    public class ApplicationUser : IdentityUser 
    { }   // owner login only
   
}
