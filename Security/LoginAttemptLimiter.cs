using System.Threading.RateLimiting;

namespace ChampionsLeagueSimulatorAPI.Security;

/// <summary>
/// Limits failed logins per account, whichever address they come from.
/// The per-address limit alone does not stop a distributed attack on
/// one account. State is per process and resets on restart.
/// </summary>
public sealed class LoginAttemptLimiter : IDisposable
{
    public const int MaxFailures = 20;

    private readonly PartitionedRateLimiter<string> _failures =
        PartitionedRateLimiter.Create<string, string>(email =>
            RateLimitPartition.GetFixedWindowLimiter(
                email,
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = MaxFailures,
                    Window = TimeSpan.FromMinutes(15),
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));

    // Acquiring zero permits only checks whether any remain.
    public bool IsBlocked(string email)
    {
        using var lease = _failures.AttemptAcquire(email, 0);
        return !lease.IsAcquired;
    }

    public void RecordFailure(string email)
    {
        using var lease = _failures.AttemptAcquire(email, 1);
    }

    public void Dispose() => _failures.Dispose();
}
