using Hub.Core.Accounts;

namespace Hub.Server.Accounts;

/// <summary>
/// Source-generated log messages for accounts and sign-in. Event IDs: 50xx the files, 51xx sign-in
/// and sessions, 52xx setup and reset codes, 53xx refused requests. Every sign-in, failure, reset and
/// account change is logged: together these lines are the audit trail. Never a password or a session
/// token; the setup and reset codes appear only in the lines that hand them out.
/// </summary>
internal static partial class AccountLog
{
    // ---- files ----

    [LoggerMessage(EventId = 5001, Level = LogLevel.Information, Message = "Accounts loaded from {Path}: {Count} accounts")]
    public static partial void AccountsLoaded(this ILogger logger, string path, int count);

    [LoggerMessage(EventId = 5002, Level = LogLevel.Error, Message = "{Path} can't be read; kept it as {MovedTo}")]
    public static partial void StateFileUnreadable(this ILogger logger, string path, string movedTo, Exception exception);

    [LoggerMessage(EventId = 5003, Level = LogLevel.Warning, Message = "Restored from the backup {Path}")]
    public static partial void StateFileRestored(this ILogger logger, string path);

    [LoggerMessage(EventId = 5004, Level = LogLevel.Warning, Message = "{Path} was readable by others; now by the hub only (0600)")]
    public static partial void StateFileTightened(this ILogger logger, string path);

    [LoggerMessage(EventId = 5005, Level = LogLevel.Warning,
        Message = "{Path} is gone, so the hub starts with no accounts; its old backup was kept as {MovedTo}")]
    public static partial void AccountsStartOver(this ILogger logger, string path, string movedTo);

    [LoggerMessage(EventId = 5006, Level = LogLevel.Information, Message = "Sessions loaded from {Path}: {Count} signed in")]
    public static partial void SessionsLoaded(this ILogger logger, string path, int count);

    [LoggerMessage(EventId = 5010, Level = LogLevel.Information, Message = "Accounts: {Change}")]
    public static partial void AccountsChanged(this ILogger logger, string change);

    // ---- sign-in and sessions ----

    [LoggerMessage(EventId = 5101, Level = LogLevel.Information, Message = "{Account} signed in from {Address} ({Device})")]
    public static partial void SignedIn(this ILogger logger, Account account, Client address, string device);

    [LoggerMessage(EventId = 5102, Level = LogLevel.Warning, Message = "Sign-in to {Account} from {Address} failed: wrong password")]
    public static partial void WrongPassword(this ILogger logger, Account account, Client address);

    // The name isn't logged: people sometimes type their password into the name field.
    [LoggerMessage(EventId = 5103, Level = LogLevel.Warning, Message = "Sign-in from {Address} failed: no account has that name")]
    public static partial void UnknownAccount(this ILogger logger, Client address);

    [LoggerMessage(EventId = 5104, Level = LogLevel.Warning,
        Message = "{What} from {Address} refused for {Seconds} s after too many failures")]
    public static partial void Throttled(this ILogger logger, string what, Client address, int seconds);

    [LoggerMessage(EventId = 5105, Level = LogLevel.Information, Message = "{Account} signed out ({Device})")]
    public static partial void SignedOut(this ILogger logger, Account account, string device);

    [LoggerMessage(EventId = 5106, Level = LogLevel.Information, Message = "{By} signed out {Account}'s session on {Device}")]
    public static partial void SessionEnded(this ILogger logger, Account by, string account, string device);

    [LoggerMessage(EventId = 5107, Level = LogLevel.Information, Message = "{Count} sessions unused for {Days} days ended")]
    public static partial void SessionsExpired(this ILogger logger, int count, int days);

    [LoggerMessage(EventId = 5108, Level = LogLevel.Information,
        Message = "{Account} changed their password from {Address}; {Count} other sessions signed out")]
    public static partial void PasswordChanged(this ILogger logger, Account account, Client address, int count);

    [LoggerMessage(EventId = 5109, Level = LogLevel.Warning, Message = "{Account} gave the wrong current password from {Address}")]
    public static partial void PasswordChangeRefused(this ILogger logger, Account account, Client address);

    // ---- setup and reset codes ----

    [LoggerMessage(EventId = 5201, Level = LogLevel.Warning,
        Message = "No account yet. Open the dashboard and create the first one with the setup code {Code} (a new code at every start)")]
    public static partial void SetupCode(this ILogger logger, string code);

    [LoggerMessage(EventId = 5202, Level = LogLevel.Information, Message = "First account {Account} created from {Address}; the setup code is used up")]
    public static partial void SetUp(this ILogger logger, Account account, Client address);

    [LoggerMessage(EventId = 5203, Level = LogLevel.Warning, Message = "Wrong setup code from {Address}")]
    public static partial void WrongSetupCode(this ILogger logger, Client address);

    [LoggerMessage(EventId = 5204, Level = LogLevel.Warning,
        Message = "Password reset code for {Account}: {Code}, valid until {Until:HH:mm} UTC (asked from {Address})")]
    public static partial void ResetCode(this ILogger logger, Account account, string code, DateTimeOffset until, Client address);

    [LoggerMessage(EventId = 5205, Level = LogLevel.Warning, Message = "Password reset asked from {Address} for a name no account has")]
    public static partial void ResetForUnknownAccount(this ILogger logger, Client address);

    [LoggerMessage(EventId = 5206, Level = LogLevel.Warning,
        Message = "Password of {Account} reset from {Address}; {Count} sessions signed out")]
    public static partial void PasswordReset(this ILogger logger, Account account, Client address, int count);

    [LoggerMessage(EventId = 5207, Level = LogLevel.Warning, Message = "Wrong or expired reset code from {Address}")]
    public static partial void WrongResetCode(this ILogger logger, Client address);

    // ---- refused requests ----

    [LoggerMessage(EventId = 5301, Level = LogLevel.Warning,
        Message = "Refused requests for the host name {Host}: not a local name and not in Hub:AllowedHosts")]
    public static partial void HostRefused(this ILogger logger, string host);

    [LoggerMessage(EventId = 5302, Level = LogLevel.Warning, Message = "Refused a {Method} {Path} sent from another site ({Origin})")]
    public static partial void CrossSiteRefused(this ILogger logger, string method, string path, string origin);
}
