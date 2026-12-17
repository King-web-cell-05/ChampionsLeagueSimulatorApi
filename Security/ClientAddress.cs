using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ChampionsLeagueSimulatorAPI.Security;

/// <summary>
/// Resolves the rate-limit key for a request.
/// Browsers reach this API through the Next.js server, so the direct
/// connection address is the same for every user. The Next.js server
/// therefore forwards the real address together with a shared secret.
/// Without a valid secret the forwarded address is ignored, because
/// anyone calling this API directly could otherwise invent one.
/// </summary>
public sealed class ClientAddress
{
    public const string SecretHeader = "X-FootballSim-Proxy-Secret";
    public const string AddressHeader = "X-FootballSim-Client-IP";
    public const string SecretSetting = "Proxy:SharedSecret";

    private const int MinimumSecretLength = 32;

    private readonly byte[]? _secretHash;

    public ClientAddress(IConfiguration configuration)
    {
        var secret = configuration[SecretSetting];

        if (string.IsNullOrWhiteSpace(secret))
            return;

        if (secret.Length < MinimumSecretLength)
        {
            throw new InvalidOperationException(
                $"{SecretSetting} must contain at least " +
                $"{MinimumSecretLength} characters.");
        }

        _secretHash = Hash(secret);
    }

    public bool IsProxyTrustConfigured => _secretHash is not null;

    public string GetPartitionKey(HttpContext context)
    {
        if (_secretHash is not null &&
            context.Request.Headers.TryGetValue(
                SecretHeader, out var secret) &&
            CryptographicOperations.FixedTimeEquals(
                Hash(secret.ToString()), _secretHash) &&
            IPAddress.TryParse(
                context.Request.Headers[AddressHeader].ToString(),
                out var forwarded))
        {
            return $"client:{forwarded}";
        }

        return $"direct:{context.Connection.RemoteIpAddress}";
    }

    private static byte[] Hash(string value) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
