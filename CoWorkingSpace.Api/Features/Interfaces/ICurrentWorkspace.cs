namespace CoWorkingSpace.Api.Features.Interfaces;

public interface ICurrentWorkspace
{
    Task<int> IdAsync();
}