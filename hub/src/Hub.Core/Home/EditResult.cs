namespace Hub.Core.Home;

/// <summary>The outcome of a layout edit: a new layout, invalid input, or a missing target.</summary>
public abstract record EditResult;

/// <summary>
/// The edit worked. <paramref name="Change"/> is a one-line description for the audit log;
/// <paramref name="Id"/> is the id of the thing created or changed.
/// </summary>
public sealed record Edited(HomeLayout Layout, string Change, string Id) : EditResult;

/// <summary>The input broke a rule. Keys are field names (camelCase, as in the API).</summary>
public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : EditResult
{
    public static Invalid Field(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>The room, lamp, zone or scene named in the request doesn't exist.</summary>
public sealed record Missing(string Kind, string Id) : EditResult;
