using CoWorkingSpace.Api.Features.Interfaces;
using System.Security.Cryptography;
using System.Text;

namespace CoWorkingSpace.Api.Features.Services;

public class PinHasher(IConfiguration config) : IPinHasher
{
    // Read once; Program.cs refuses to start when it is missing.
    private readonly byte[] _key = Encoding.UTF8.GetBytes(
        config["Pin:Pepper"] is { Length: > 0 } pepper
            ? pepper
            : throw new InvalidOperationException("Pin:Pepper is not configured."));

    public string Hash(int workspaceId, string pin)
    {
        var data = Encoding.UTF8.GetBytes($"{workspaceId}:{pin}");
        return Convert.ToHexString(HMACSHA256.HashData(_key, data));
    }
}
