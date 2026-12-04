using Hub.Core.Devices;
using Hub.Server.Bulbs;

namespace Hub.Server.Api;

public sealed record AddressBody(string? Address);

/// <summary>
/// The device API: the bulbs the hub talks to, with their addresses, MACs and drivers. Keys go in
/// (adding a device) and never come out. Names and rooms are the lamps' (<c>/api/lamps</c>). All of it
/// needs a signed-in person.
/// </summary>
public static class DeviceEndpoints
{
    public static IEndpointRouteBuilder MapDeviceApi(this IEndpointRouteBuilder app)
    {
        var devices = app.MapGroup("/api/devices");

        devices.MapGet("/", (DeviceManager manager) => manager.All());

        devices.MapGet("/{id}", (string id, DeviceManager manager) =>
            manager.Get(id) is { } view ? Results.Ok(view) : ApiResults.NotFound("device", id));

        // Add a lamp on Loomyn's firmware: { "address": "192.168.1.40", "key": "<64 hex digits>", "name": "Desk lamp" }
        // or a stock bulb: { "driver": "tuya", "id": "<device id>", "address": "192.168.1.41", "key": "<local key>" }.
        // 201 for a new device; 200 when the hub already knew it (same MAC or id): new key, same lamp.
        devices.MapPost("/", async (NewDevice body, DeviceManager manager, CancellationToken ct) =>
            ApiResults.From(await manager.AddAsync(body, ct), changed =>
            {
                var view = manager.Get(changed.Device.Id);
                return changed.Previous is null
                    ? TypedResults.Created($"/api/devices/{changed.Device.Id}", view)
                    : TypedResults.Ok(view);
            }));

        // Move a device to another address: { "address": "192.168.1.42" }
        devices.MapPatch("/{id}", async (string id, AddressBody body, DeviceManager manager, CancellationToken ct) =>
            ApiResults.From(await manager.ChangeAddressAsync(id, body.Address, ct),
                changed => TypedResults.Ok(manager.Get(changed.Device.Id))));

        // Remove a device, and its lamp from rooms, zones and scenes.
        devices.MapDelete("/{id}", async (string id, DeviceManager manager, CancellationToken ct) =>
            await manager.RemoveAsync(id, ct) ? Results.NoContent() : ApiResults.NotFound("device", id));

        return app;
    }
}
