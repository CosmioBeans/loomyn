using System.Text.Json;
using System.Text.Json.Nodes;
using Hub.Core.Bulbs;
using Hub.Core.Home;
using Hub.Server.Accounts;
using Hub.Server.Home;

namespace Hub.Server.Api;

/// <summary>
/// A command for a group: exactly one of <c>lampIds</c>, <c>roomId</c>, <c>zoneId</c> or
/// <c>all: true</c> (never implied: an empty target is an error, not "every lamp").
/// </summary>
public sealed record GroupCommand(
    IReadOnlyList<string>? LampIds,
    string? RoomId,
    string? ZoneId,
    bool All,
    BulbCommand Command);

/// <summary>
/// The lamp API: lamps with live state, renaming and moving, commands. Seeing lamps, commands and
/// blinking are light control; renaming, moving and ordering need a signed-in person.
/// </summary>
public static class LampEndpoints
{
    public static IEndpointRouteBuilder MapLampApi(this IEndpointRouteBuilder app)
    {
        var lamps = app.MapGroup("/api/lamps");

        lamps.MapGet("/", (Lamps all) => all.All()).RequireAuthorization(Policies.LightControl);

        lamps.MapGet("/{id}", (string id, Lamps all) =>
            all.Get(id) is { } view ? Results.Ok(view) : ApiResults.NotFound("lamp", id))
            .RequireAuthorization(Policies.LightControl);

        // Rename and/or move: { "name": "Desk lamp" }, { "roomId": "office" }, { "roomId": null } (no room)
        lamps.MapPatch("/{id}", async (string id, JsonObject body, HomeStore home, Lamps all, CancellationToken ct) =>
        {
            if (!TryReadPatch(body, out var name, out var hasRoom, out var roomId, out var problem))
                return ApiResults.BadRequest(problem);

            var result = await home.EditAsync(layout =>
            {
                EditResult step = layout.Lamp(id) is { } lamp ? new Edited(layout, "", lamp.Id) : new Missing("lamp", id);
                if (name is not null) step = step.Then(l => HomeEdits.RenameLamp(l, id, name));
                if (hasRoom) step = step.Then(l => HomeEdits.MoveLamp(l, id, roomId));
                return step;
            }, ct);
            return ApiResults.From(result, e => TypedResults.Ok(all.Get(e.Id)));
        });

        lamps.MapPut("/order", async (OrderBody body, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.OrderLamps(l, body.Ids), ct),
                e => TypedResults.Ok(e.Layout.Lamps.Select(l => l.Id))));

        // Change one lamp: { "power": true, "brightness": 60, "colorTempK": 3000 } or { "hue": 240, "saturation": 100 }
        lamps.MapPost("/{id}/command", async (string id, BulbCommand command, Lamps all, CancellationToken ct) =>
            Answer(id, await all.CommandAsync(id, command, ct)))
            .RequireAuthorization(Policies.LightControl);

        // Blink a lamp three times so you can tell which bulb it is; its light comes back as it was
        lamps.MapPost("/{id}/identify", async (string id, Lamps all, CancellationToken ct) =>
            Answer(id, await all.IdentifyAsync(id, ct)))
            .RequireAuthorization(Policies.LightControl);

        // Change a group: { "roomId": "living-room", "command": { "power": false } }, or lampIds, zoneId, all: true
        lamps.MapPost("/command", async (GroupCommand body, Lamps all, CancellationToken ct) =>
        {
            if (body.Command is null) return ApiResults.BadRequest("Give the change to make as \"command\", such as { \"power\": false }.");
            var (targets, problem) = all.Resolve(new LampTarget(body.LampIds, body.RoomId, body.ZoneId, body.All));
            if (targets is null) return ApiResults.BadRequest(problem!);
            return Results.Ok(await all.CommandManyAsync(targets, body.Command, ct));
        }).RequireAuthorization(Policies.LightControl);

        return app;
    }

    // One lamp after a command: 502 when its bulb didn't answer, 409 when it answered but refused
    // (with the lamp, still online, as "lamp").
    private static IResult Answer(string id, LampView? view) => view switch
    {
        null => ApiResults.NotFound("lamp", id),
        { Error: { } refusal } => TypedResults.Problem(statusCode: StatusCodes.Status409Conflict,
            title: $"{view.Name} refused the command.", detail: refusal,
            extensions: new Dictionary<string, object?> { ["lamp"] = view }),
        { State.Online: false } => Results.Json(view, statusCode: StatusCodes.Status502BadGateway),
        _ => Results.Ok(view),
    };

    // PATCH needs to tell "roomId": null (take it out of its room) from no roomId at all.
    private static bool TryReadPatch(JsonObject body, out string? name, out bool hasRoom, out string? roomId, out string problem)
    {
        name = null;
        roomId = null;
        problem = "";
        hasRoom = body.TryGetPropertyValue("roomId", out var room);
        try
        {
            if (body.TryGetPropertyValue("name", out var n) && n is not null) name = n.GetValue<string>();
            if (room is not null) roomId = room.GetValue<string>();
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException or JsonException)
        {
            problem = "\"name\" and \"roomId\" are strings (roomId may be null).";
            return false;
        }
        if (name is null && !hasRoom)
        {
            problem = "Send \"name\", \"roomId\", or both.";
            return false;
        }
        return true;
    }
}
