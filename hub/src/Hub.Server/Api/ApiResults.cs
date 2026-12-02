using System.Diagnostics;
using Hub.Core.Devices;
using Hub.Core.Home;

namespace Hub.Server.Api;

/// <summary>Turns layout and device edit results into HTTP answers (RFC 9457 problem details for failures).</summary>
internal static class ApiResults
{
    public static IResult From(EditResult result, Func<Edited, IResult> ok) => result switch
    {
        Edited edited => ok(edited),
        Invalid invalid => TypedResults.ValidationProblem(new Dictionary<string, string[]>(invalid.Errors)),
        Missing missing => NotFound(missing.Kind, missing.Id),
        _ => throw new UnreachableException($"Unexpected edit result {result.GetType().Name}."),
    };

    public static IResult From(DeviceEdit result, Func<DevicesChanged, IResult> ok) => result switch
    {
        DevicesChanged changed => ok(changed),
        DeviceRefused refused => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [refused.Field] = [refused.Message] }),
        DeviceMissing missing => NotFound("device", missing.Id),
        _ => throw new UnreachableException($"Unexpected device edit result {result.GetType().Name}."),
    };

    public static IResult NotFound(string kind, string id) =>
        TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: $"There's no {kind} \"{id}\".");

    public static IResult BadRequest(string detail) =>
        TypedResults.Problem(statusCode: StatusCodes.Status400BadRequest, title: "That request can't be done.", detail: detail);
}
