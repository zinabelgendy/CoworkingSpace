namespace CoWorkingSpace.Api.Features.Interfaces;

public interface IPinHasher
{
    string Hash(int workspaceId, string pin);
}