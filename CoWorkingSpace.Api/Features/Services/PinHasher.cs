using CoWorkingSpace.Api.Features.Interfaces;
using System.Security.Cryptography;
using System.Text;

namespace CoWorkingSpace.Api.Features.Services;

public class PinHasher(IConfiguration config) : IPinHasher
{
    public string Hash(int workspaceId, string pin)
    {
        var key = Encoding.UTF8.GetBytes(config["Pin:Pepper"]!);
        var data = Encoding.UTF8.GetBytes($"{workspaceId}:{pin}");
        return Convert.ToHexString(HMACSHA256.HashData(key, data));
    }
}