using Hub.Core.Home;
using Hub.Server.Accounts;
using Hub.Server.Home;

namespace Hub.Server.Api;

public sealed record NameBody(string? Name);

public sealed record OrderBody(IReadOnlyList<string>? Ids);

public sealed record ZoneBody(string? Name, IReadOnlyList<string>? LampIds);

/// <summary>A new scene: give <c>lights</c>, or <c>capture: true</c> to save the lamps' current light.</summary>
public sealed record SceneBody(string? Name, string? RoomId, IReadOnlyList<SceneLight>? Lights, bool Capture = false);

/// <summary>A scene change: any of name, lights, or <c>capture: true</c> to re-save its lamps' light now.</summary>
public sealed record SceneChange(string? Name, IReadOnlyList<SceneLight>? Lights, bool Capture = false);

/// <summary>
/// The home layout API: the whole layout, rooms, zones and scenes. Seeing the layout and applying a scene
/// are light control; every change needs a signed-in person.
/// </summary>
public static class HomeEndpoints
{
    public static IEndpointRouteBuilder MapHomeApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/home", (HomeStore home) => home.Current).RequireAuthorization(Policies.LightControl);

        // ---- Rooms ----
        var rooms = api.MapGroup("/rooms");
        rooms.MapPost("/", async (NameBody body, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.AddRoom(l, body.Name), ct),
                e => TypedResults.Created($"/api/rooms/{e.Id}", e.Layout.Room(e.Id))));
        rooms.MapPatch("/{id}", async (string id, NameBody body, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.RenameRoom(l, id, body.Name), ct),
                e => TypedResults.Ok(e.Layout.Room(e.Id))));
        rooms.MapDelete("/{id}", async (string id, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.DeleteRoom(l, id), ct), _ => TypedResults.NoContent()));
        rooms.MapPut("/order", async (OrderBody body, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.OrderRooms(l, body.Ids), ct),
                e => TypedResults.Ok(e.Layout.Rooms)));

        // ---- Zones ----
        var zones = api.MapGroup("/zones");
        zones.MapPost("/", async (ZoneBody body, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.AddZone(l, body.Name, body.LampIds ?? []), ct),
                e => TypedResults.Created($"/api/zones/{e.Id}", e.Layout.Zone(e.Id))));
        zones.MapPatch("/{id}", async (string id, ZoneBody body, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.UpdateZone(l, id, body.Name, body.LampIds), ct),
                e => TypedResults.Ok(e.Layout.Zone(e.Id))));
        zones.MapDelete("/{id}", async (string id, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.DeleteZone(l, id), ct), _ => TypedResults.NoContent()));

        // ---- Scenes ----
        var scenes = api.MapGroup("/scenes");
        scenes.MapPost("/", async (SceneBody body, HomeStore home, Lamps lamps, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l =>
                {
                    var lights = body.Capture ? lamps.Capture(LampsInScope(l, body.RoomId)) : body.Lights;
                    return HomeEdits.AddScene(l, body.Name, body.RoomId, lights);
                }, ct),
                e => TypedResults.Created($"/api/scenes/{e.Id}", e.Layout.Scene(e.Id))));
        scenes.MapPatch("/{id}", async (string id, SceneChange body, HomeStore home, Lamps lamps, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l =>
                {
                    var lights = body.Capture && l.Scene(id) is { } scene
                        ? lamps.Capture(scene.Lights.Select(x => l.Lamp(x.LampId)).OfType<Lamp>())
                        : body.Lights;
                    return HomeEdits.UpdateScene(l, id, body.Name, lights);
                }, ct),
                e => TypedResults.Ok(e.Layout.Scene(e.Id))));
        scenes.MapDelete("/{id}", async (string id, HomeStore home, CancellationToken ct) =>
            ApiResults.From(await home.EditAsync(l => HomeEdits.DeleteScene(l, id), ct), _ => TypedResults.NoContent()));
        scenes.MapPost("/{id}/activate", async (string id, Lamps lamps, CancellationToken ct) =>
            await lamps.ApplySceneAsync(id, ct) is { } results
                ? TypedResults.Ok(results)
                : ApiResults.NotFound("scene", id))
            .RequireAuthorization(Policies.LightControl);

        return app;
    }

    // A room scene captures that room's lamps; a whole-home scene captures every lamp.
    private static IEnumerable<Lamp> LampsInScope(HomeLayout layout, string? roomId) =>
        roomId is null
            ? layout.Lamps
            : layout.Lamps.Where(l => l.RoomId is { } r && string.Equals(r, roomId, StringComparison.OrdinalIgnoreCase));
}
