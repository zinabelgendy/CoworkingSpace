namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// Stops one person from creating many accounts or trying many emails.
/// A client is its device id (X-Device-Id header from the app) and its IP.
/// - Sign-up: a device with a confirmed account cannot create one for a
///   different email, and one IP can create a few accounts per day.
/// - Login: failed logins for several different emails from one device or
///   IP within 10 minutes block that device and IP for 10 minutes.
/// - The admin account: 5 wrong passwords block that IP for 15 minutes, not
///   the account, so nobody can keep the admin out by guessing.
/// Kept in memory: it resets when the API restarts.
/// </summary>
public sealed class AuthAbuseGuard(IConfiguration config, TimeProvider time)
{
    public static readonly TimeSpan LoginWindow = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan LoginBlock = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan AdminBlock = TimeSpan.FromMinutes(15);
    const int AdminTries = 5;
    static readonly TimeSpan DeviceMemory = TimeSpan.FromDays(30);
    static readonly TimeSpan RegistrationWindow = TimeSpan.FromDays(1);

    readonly Lock _lock = new();
    readonly Dictionary<string, (string Email, DateTimeOffset At)> _deviceAccounts = [];
    // Signed up but not confirmed yet: does not block another sign-up.
    readonly Dictionary<string, (string Email, DateTimeOffset At)> _pendingDevices = [];
    readonly Dictionary<string, List<DateTimeOffset>> _ipRegistrations = [];
    readonly Dictionary<string, List<(string Email, DateTimeOffset At)>> _failedLogins = [];
    readonly Dictionary<string, DateTimeOffset> _blockedUntil = [];

    readonly Dictionary<string, (int Count, DateTimeOffset Last)> _adminFailures = [];

    int MaxRegistrationsPerIp => config.GetValue("Security:MaxRegistrationsPerIpPerDay", 3);
    int DistinctEmailsBeforeBlock => config.GetValue("Security:LoginDistinctEmailsBeforeBlock", 3);

    /// <summary>How long this IP still waits before trying the admin's password again.</summary>
    public TimeSpan? AdminBlockedFor(string ip)
    {
        lock (_lock)
        {
            if (!_adminFailures.TryGetValue(ip, out var failed) || failed.Count < AdminTries) return null;
            var left = failed.Last + AdminBlock - time.GetUtcNow();
            return left > TimeSpan.Zero ? left : null;
        }
    }

    public void RecordAdminLogin(string ip, bool succeeded)
    {
        var now = time.GetUtcNow();
        lock (_lock)
        {
            foreach (var old in _adminFailures.Where(f => now - f.Value.Last >= AdminBlock).ToList())
                _adminFailures.Remove(old.Key);
            if (succeeded) _adminFailures.Remove(ip);
            else _adminFailures[ip] = (_adminFailures.GetValueOrDefault(ip).Count + 1, now);
        }
    }

    /// <summary>Null when this client may register <paramref name="email"/>.</summary>
    public string? CheckRegistration(string? deviceId, string ip, string email)
    {
        var now = time.GetUtcNow();
        email = email.Trim().ToLowerInvariant();
        lock (_lock)
        {
            if (deviceId is not null &&
                _deviceAccounts.TryGetValue(deviceId, out var linked) &&
                now - linked.At < DeviceMemory &&
                linked.Email != email)
                return $"This device already has an account ({Mask(linked.Email)}). Log in with it instead.";

            var recent = Recent(_ipRegistrations, ip, now - RegistrationWindow);
            if (recent.Count >= MaxRegistrationsPerIp)
                return "Too many new accounts from this network today. Try again tomorrow.";
        }
        return null;
    }

    /// <summary>
    /// Counts a new account for this IP. The device is tied to the email
    /// only once the email is confirmed (<paramref name="confirmed"/> for
    /// Google, else <see cref="RecordConfirmation"/>), so someone who signs
    /// up with a mistyped email can still sign up again with the right one.
    /// </summary>
    public void RecordRegistration(string? deviceId, string ip, string email, bool confirmed)
    {
        var now = time.GetUtcNow();
        email = email.Trim().ToLowerInvariant();
        lock (_lock)
        {
            if (deviceId is not null)
            {
                if (confirmed) _deviceAccounts[deviceId] = (email, now);
                else _pendingDevices[deviceId] = (email, now);
            }
            Recent(_ipRegistrations, ip, now - RegistrationWindow).Add(now);
        }
    }

    /// <summary>
    /// The email was just confirmed: ties to it the device it was signed up
    /// on and the device the link was opened on.
    /// </summary>
    public void RecordConfirmation(string? deviceId, string email)
    {
        var now = time.GetUtcNow();
        email = email.Trim().ToLowerInvariant();
        lock (_lock)
        {
            foreach (var (device, pending) in _pendingDevices.ToList())
            {
                if (pending.Email != email) continue;
                _deviceAccounts.TryAdd(device, (email, now));
                _pendingDevices.Remove(device);
            }
            if (deviceId is not null) _deviceAccounts.TryAdd(deviceId, (email, now));
        }
    }

    /// <summary>How long login stays blocked for this client, or null.</summary>
    public TimeSpan? LoginBlockedFor(string? deviceId, string ip)
    {
        var now = time.GetUtcNow();
        lock (_lock)
        {
            TimeSpan? longest = null;
            foreach (var key in Keys(deviceId, ip))
                if (_blockedUntil.TryGetValue(key, out var until) && until > now &&
                    (longest is null || until - now > longest))
                    longest = until - now;
            return longest;
        }
    }

    /// <summary>
    /// Records a failed login. Returns the block length when this failure
    /// made the client reach the different-emails limit.
    /// </summary>
    public TimeSpan? RecordFailedLogin(string? deviceId, string ip, string email)
    {
        var now = time.GetUtcNow();
        email = email.Trim().ToLowerInvariant();
        lock (_lock)
        {
            var blocked = false;
            foreach (var key in Keys(deviceId, ip))
            {
                if (!_failedLogins.TryGetValue(key, out var list))
                    _failedLogins[key] = list = [];
                list.RemoveAll(f => now - f.At > LoginWindow);
                list.Add((email, now));
                if (list.Select(f => f.Email).Distinct().Count() >= DistinctEmailsBeforeBlock)
                {
                    _blockedUntil[key] = now + LoginBlock;
                    list.Clear();
                    blocked = true;
                }
            }
            if (blocked)
                foreach (var key in Keys(deviceId, ip))
                    _blockedUntil[key] = now + LoginBlock;
            return blocked ? LoginBlock : null;
        }
    }

    static IEnumerable<string> Keys(string? deviceId, string ip)
    {
        yield return "ip:" + ip;
        if (deviceId is not null) yield return "dev:" + deviceId;
    }

    static List<DateTimeOffset> Recent(
        Dictionary<string, List<DateTimeOffset>> source, string key, DateTimeOffset since)
    {
        if (!source.TryGetValue(key, out var list))
            source[key] = list = [];
        list.RemoveAll(at => at < since);
        return list;
    }

    /// <summary>"mu***@hotmail.com"</summary>
    static string Mask(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 0) return "***";
        var visible = Math.Min(2, at);
        return email[..visible] + "***" + email[at..];
    }
}
