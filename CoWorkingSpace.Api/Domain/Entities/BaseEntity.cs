using Microsoft.AspNetCore.Identity;

namespace CoWorkingSpace.Api.Domain.Entities;


public abstract class BaseEntity
{
    public int Id { get; set; }
    public int WorkspaceId { get; set; }   // needed for multi-branch later
}

