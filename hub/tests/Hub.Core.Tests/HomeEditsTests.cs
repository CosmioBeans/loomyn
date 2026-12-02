using Hub.Core.Bulbs;
using Hub.Core.Home;

namespace Hub.Core.Tests;

public class HomeEditsTests
{
    private static readonly DeviceSummary[] Bulbs = [new("dev-a", "Lamp A"), new("dev-b", "Lamp B"), new("dev-c", "Lamp C")];

    private static HomeLayout NewHome() => HomeEdits.Adopt(HomeLayout.Empty, Bulbs, out _);

    private static HomeLayout Ok(EditResult result) => Assert.IsType<Edited>(result).Layout;

    private static string[] ErrorsFor(EditResult result, string field) => Assert.IsType<Invalid>(result).Errors[field];

    /// <summary>Living room (lamps A and B) and Bedroom (lamp C), with a scene in each.</summary>
    private static HomeLayout Furnished()
    {
        var home = Ok(HomeEdits.AddRoom(NewHome(), "Living room"));
        home = Ok(HomeEdits.AddRoom(home, "Bedroom"));
        home = Ok(HomeEdits.MoveLamp(home, "lamp-a", "living-room"));
        home = Ok(HomeEdits.MoveLamp(home, "lamp-b", "living-room"));
        home = Ok(HomeEdits.MoveLamp(home, "lamp-c", "bedroom"));
        home = Ok(HomeEdits.AddScene(home, "Evening", "living-room",
            [new SceneLight("lamp-a", true, LightMode.White, 40, ColorTempK: 2700), new SceneLight("lamp-b", false, LightMode.White, 10, ColorTempK: 2700)]));
        return Ok(HomeEdits.AddScene(home, "Night", "bedroom", [new SceneLight("lamp-c", true, LightMode.Color, 5, Hue: 20, Saturation: 90)]));
    }

    // ---- lamps from bulbs ----

    [Fact]
    public void Adopt_makes_an_unassigned_lamp_for_each_bulb()
    {
        var home = HomeEdits.Adopt(HomeLayout.Empty, Bulbs, out var added);

        Assert.Equal(3, added.Count);
        Assert.Equal(["lamp-a", "lamp-b", "lamp-c"], home.Lamps.Select(l => l.Id));
        Assert.All(home.Lamps, l => Assert.Null(l.RoomId));
        Assert.Equal("dev-b", home.Lamp("lamp-b")!.DeviceId);
    }

    [Fact]
    public void Adopt_leaves_known_lamps_alone_and_adds_only_new_bulbs()
    {
        var home = Ok(HomeEdits.RenameLamp(NewHome(), "lamp-a", "Reading lamp"));

        var again = HomeEdits.Adopt(home, [.. Bulbs, new DeviceSummary("dev-d", "Lamp A")], out var added);

        Assert.Equal("Reading lamp", again.Lamp("lamp-a")!.Name);
        var lamp = Assert.Single(added);
        Assert.Equal("Lamp A", lamp.Name);   // the name is free again after the rename
        Assert.Equal("lamp-a-2", lamp.Id);   // but ids are never reused
        Assert.Same(home, HomeEdits.Adopt(home, Bulbs, out _));
    }

    [Fact]
    public void Adopt_gives_bulbs_with_the_same_name_different_lamp_names()
    {
        var home = HomeEdits.Adopt(HomeLayout.Empty, [new("d1", "Lamp"), new("d2", "Lamp")], out _);
        Assert.Equal(["Lamp", "Lamp 2"], home.Lamps.Select(l => l.Name));
    }

    [Fact]
    public void A_numbered_name_stays_within_the_length_limit()
    {
        var name = new string('x', Ids.MaxNameLength);

        var home = HomeEdits.Adopt(HomeLayout.Empty, [new("d1", name), new("d2", name)], out _);

        Assert.Equal(name, home.Lamps[0].Name);
        Assert.Equal(new string('x', Ids.MaxNameLength - 2) + " 2", home.Lamps[1].Name);
    }

    // ---- rooms ----

    [Fact]
    public void AddLamp_gives_a_new_device_a_lamp_with_a_unique_name()
    {
        var added = Assert.IsType<Edited>(HomeEdits.AddLamp(NewHome(), "loomyn-02000000000d", "lamp a"));

        Assert.Equal("lamp-a-2", added.Id);
        Assert.Equal(("lamp a 2", "loomyn-02000000000d", null), (added.Layout.Lamp(added.Id)!.Name, added.Layout.Lamp(added.Id)!.DeviceId, added.Layout.Lamp(added.Id)!.RoomId));
    }

    [Fact]
    public void AddLamp_leaves_a_device_that_already_has_a_lamp_alone()
    {
        var home = NewHome();

        var edited = Assert.IsType<Edited>(HomeEdits.AddLamp(home, "DEV-B", "Another"));

        Assert.Same(home, edited.Layout);
        Assert.Equal("lamp-b", edited.Id);
    }

    [Fact]
    public void RemoveDevice_takes_its_lamp_out_of_zones_and_scenes_and_drops_emptied_scenes()
    {
        var home = Ok(HomeEdits.AddZone(Furnished(), "Ends", ["lamp-a", "lamp-c"]));

        var edited = Assert.IsType<Edited>(HomeEdits.RemoveDevice(home, "dev-c"));

        Assert.Null(edited.Layout.Lamp("lamp-c"));
        Assert.Equal(["lamp-a"], edited.Layout.Zone("ends")!.LampIds);
        Assert.Null(edited.Layout.Scene("night"));                 // only lamp C was in it
        Assert.Equal(2, edited.Layout.Scene("evening")!.Lights.Count);
        Assert.Same(home, Ok(HomeEdits.RemoveDevice(home, "dev-z")));

        var both = Ok(HomeEdits.RemoveDevice(home, "dev-a"));
        Assert.Equal(["lamp-b"], both.Scene("evening")!.Lights.Select(l => l.LampId));
    }

    [Fact]
    public void AddRoom_makes_the_id_from_the_name()
    {
        var edit = Assert.IsType<Edited>(HomeEdits.AddRoom(NewHome(), "  Living room "));
        Assert.Equal("living-room", edit.Id);
        Assert.Equal(new Room("living-room", "Living room"), edit.Layout.Room("living-room"));
    }

    [Fact]
    public void Room_names_are_unique_ignoring_case()
    {
        var home = Ok(HomeEdits.AddRoom(NewHome(), "Office"));
        Assert.Contains("already used", ErrorsFor(HomeEdits.AddRoom(home, "office"), "name")[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Renaming_keeps_the_id_and_a_new_room_with_the_old_name_gets_a_new_id()
    {
        var home = Ok(HomeEdits.AddRoom(NewHome(), "Office"));
        home = Ok(HomeEdits.RenameRoom(home, "office", "Study"));
        home = Ok(HomeEdits.AddRoom(home, "Office"));

        Assert.Equal(["office", "office-2"], home.Rooms.Select(r => r.Id));
        Assert.Equal(["Study", "Office"], home.Rooms.Select(r => r.Name));
    }

    [Fact]
    public void DeleteRoom_unassigns_its_lamps_and_deletes_its_scenes()
    {
        var home = Ok(HomeEdits.DeleteRoom(Furnished(), "living-room"));

        Assert.Null(home.Room("living-room"));
        Assert.Null(home.Lamp("lamp-a")!.RoomId);
        Assert.Null(home.Lamp("lamp-b")!.RoomId);
        Assert.Equal("bedroom", home.Lamp("lamp-c")!.RoomId);
        Assert.Equal(["night"], home.Scenes.Select(s => s.Id));
    }

    [Fact]
    public void OrderRooms_needs_every_room_exactly_once()
    {
        var home = Furnished();
        Assert.Equal(["bedroom", "living-room"], Ok(HomeEdits.OrderRooms(home, ["bedroom", "living-room"])).Rooms.Select(r => r.Id));
        ErrorsFor(HomeEdits.OrderRooms(home, ["bedroom"]), "ids");
        ErrorsFor(HomeEdits.OrderRooms(home, ["bedroom", "bedroom"]), "ids");
        ErrorsFor(HomeEdits.OrderRooms(home, ["bedroom", "garage"]), "ids");
    }

    [Fact]
    public void Missing_targets_are_reported_as_missing()
    {
        var home = Furnished();
        Assert.Equal(new Missing("room", "garage"), HomeEdits.RenameRoom(home, "garage", "Shed"));
        Assert.Equal(new Missing("lamp", "lamp-z"), HomeEdits.MoveLamp(home, "lamp-z", null));
        Assert.Equal(new Missing("scene", "party"), HomeEdits.DeleteScene(home, "party"));
    }

    // ---- lamps ----

    [Fact]
    public void Moving_a_lamp_takes_it_out_of_its_old_rooms_scenes()
    {
        var home = Ok(HomeEdits.MoveLamp(Furnished(), "lamp-a", "bedroom"));

        Assert.Equal("bedroom", home.Lamp("lamp-a")!.RoomId);
        Assert.Equal(["lamp-b"], home.Scene("evening")!.Lights.Select(l => l.LampId));
        Assert.Equal(["lamp-c"], home.Scene("night")!.Lights.Select(l => l.LampId));
    }

    [Fact]
    public void Moving_away_the_only_lamp_of_a_rooms_scene_deletes_the_scene()
    {
        var edited = Assert.IsType<Edited>(HomeEdits.MoveLamp(Furnished(), "lamp-c", null));

        Assert.Null(edited.Layout.Scene("night"));
        Assert.Equal("moved lamp lamp-c from bedroom to no room (1 empty scene deleted)", edited.Change);
    }

    [Fact]
    public void Edits_that_change_nothing_return_the_same_layout()
    {
        var home = Ok(HomeEdits.AddZone(Furnished(), "Ends", ["lamp-a", "lamp-c"]));

        Assert.Same(home, Ok(HomeEdits.RenameRoom(home, "bedroom", " Bedroom ")));
        Assert.Same(home, Ok(HomeEdits.RenameLamp(home, "lamp-a", "Lamp A")));
        Assert.Same(home, Ok(HomeEdits.OrderRooms(home, ["LIVING-ROOM", "bedroom"])));
        Assert.Same(home, Ok(HomeEdits.OrderLamps(home, ["lamp-a", "lamp-b", "lamp-c"])));
        Assert.Same(home, Ok(HomeEdits.UpdateZone(home, "ends", "Ends", ["LAMP-A", "lamp-c"])));
        Assert.Same(home, Ok(HomeEdits.UpdateScene(home, "night", "Night",
            [new SceneLight("lamp-c", true, LightMode.Color, 5, Hue: 20, Saturation: 90)])));
        Assert.NotSame(home, Ok(HomeEdits.RenameLamp(home, "lamp-a", "lamp a")));   // a change of case is a change
    }

    [Fact]
    public void Moving_a_lamp_where_it_already_is_changes_nothing()
    {
        var home = Furnished();
        Assert.Same(home, Ok(HomeEdits.MoveLamp(home, "lamp-a", "LIVING-ROOM")));
    }

    [Fact]
    public void Moving_a_lamp_to_a_room_that_doesnt_exist_is_invalid()
    {
        ErrorsFor(HomeEdits.MoveLamp(Furnished(), "lamp-a", "garage"), "roomId");
    }

    // ---- zones ----

    [Fact]
    public void Zones_take_lamps_from_any_room_but_not_unknown_lamps()
    {
        var home = Ok(HomeEdits.AddZone(Furnished(), "Desk lights", ["lamp-a", "LAMP-C", "lamp-a"]));
        Assert.Equal(["lamp-a", "lamp-c"], home.Zone("desk-lights")!.LampIds);

        ErrorsFor(HomeEdits.AddZone(home, "Upstairs", ["lamp-z"]), "lampIds");
        ErrorsFor(HomeEdits.UpdateZone(home, "desk-lights", null, ["lamp-z"]), "lampIds");
    }

    // ---- scenes ----

    [Fact]
    public void A_room_scene_only_takes_lamps_in_that_room()
    {
        var result = HomeEdits.AddScene(Furnished(), "Mixed", "bedroom",
            [new SceneLight("lamp-a", true, LightMode.White, 50, ColorTempK: 3000)]);
        Assert.Contains("isn't in this scene's room", ErrorsFor(result, "lights[0].lampId")[0], StringComparison.Ordinal);
    }

    [Fact]
    public void A_whole_home_scene_takes_any_lamps()
    {
        var home = Ok(HomeEdits.AddScene(Furnished(), "Everything warm", null,
            [new SceneLight("lamp-a", true, LightMode.White, 80, ColorTempK: 2700), new SceneLight("lamp-c", true, LightMode.White, 80, ColorTempK: 2700)]));
        Assert.Null(home.Scene("everything-warm")!.RoomId);
    }

    [Fact]
    public void Scene_lights_are_checked_and_tidied()
    {
        var home = Furnished();

        ErrorsFor(HomeEdits.AddScene(home, "Empty", null, []), "lights");
        ErrorsFor(HomeEdits.AddScene(home, "Dim", null, [new SceneLight("lamp-a", true, LightMode.White, 0, ColorTempK: 2700)]), "lights[0].brightness");
        ErrorsFor(HomeEdits.AddScene(home, "No temp", null, [new SceneLight("lamp-a", true, LightMode.White, 50)]), "lights[0].colorTempK");
        ErrorsFor(HomeEdits.AddScene(home, "No sat", null, [new SceneLight("lamp-a", true, LightMode.Color, 50, Hue: 10)]), "lights[0].hue");
        ErrorsFor(HomeEdits.AddScene(home, "Other", null, [new SceneLight("lamp-a", true, LightMode.Other, 50)]), "lights[0].mode");
        ErrorsFor(HomeEdits.AddScene(home, "Twice", null,
            [new SceneLight("lamp-a", true, LightMode.White, 50, ColorTempK: 3000), new SceneLight("LAMP-A", true, LightMode.White, 50, ColorTempK: 3000)]), "lights[1].lampId");

        var tidied = Ok(HomeEdits.AddScene(home, "Tidy", null, [new SceneLight("LAMP-A", true, LightMode.White, 50, ColorTempK: 3000, Hue: 99, Saturation: 99)]));
        Assert.Equal(new SceneLight("lamp-a", true, LightMode.White, 50, ColorTempK: 3000), tidied.Scene("tidy")!.Lights[0]);
    }

    [Fact]
    public void Scene_names_are_unique_within_their_room_only()
    {
        var home = Furnished();
        ErrorsFor(HomeEdits.AddScene(home, "evening", "living-room", [new SceneLight("lamp-a", false, LightMode.White, 10, ColorTempK: 2700)]), "name");

        var edit = Assert.IsType<Edited>(HomeEdits.AddScene(home, "Evening", "bedroom", [new SceneLight("lamp-c", false, LightMode.White, 10, ColorTempK: 2700)]));
        Assert.Equal("evening-2", edit.Id);
    }

    // ---- repair and chaining ----

    [Fact]
    public void Repair_drops_references_to_things_that_are_gone()
    {
        var broken = Furnished() with { Rooms = [new Room("bedroom", "Bedroom")] };   // living-room vanished

        var home = HomeEdits.Repair(broken, out var fixes);

        Assert.Null(home.Lamp("lamp-a")!.RoomId);
        Assert.Null(home.Scene("evening"));
        Assert.Equal(3, fixes.Count);   // two lamps unassigned, one scene deleted
        Assert.Same(home, HomeEdits.Repair(home, out var none));
        Assert.Empty(none);
    }

    [Fact]
    public void Repair_deletes_a_scene_whose_lamps_are_all_gone()
    {
        var home = Furnished();
        var broken = home with { Lamps = [.. home.Lamps.Where(l => l.Id != "lamp-c")] };

        var repaired = HomeEdits.Repair(broken, out var fixes);

        Assert.Null(repaired.Scene("night"));
        Assert.Equal(["scene night had no lamps left; deleted"], fixes);
    }

    [Fact]
    public void Problems_finds_empty_entries_and_ids_listed_twice()
    {
        var home = Furnished();
        Assert.Empty(HomeEdits.Problems(home));

        var twice = home with { Lamps = [.. home.Lamps, home.Lamps[0] with { Id = "LAMP-A", DeviceId = "dev-z" }] };
        Assert.Equal(["lamp LAMP-A is listed twice"], HomeEdits.Problems(twice));

        var empty = home with { Rooms = [.. home.Rooms, null!], Scenes = [home.Scenes[0] with { Lights = [null!] }] };
        Assert.Equal(["a room entry is empty", "scene evening has an empty light"], HomeEdits.Problems(empty));
    }

    [Fact]
    public void Then_combines_changes_and_stops_at_the_first_failure()
    {
        var home = Furnished();

        var both = Assert.IsType<Edited>(HomeEdits.RenameLamp(home, "lamp-a", "Desk").Then(l => HomeEdits.MoveLamp(l, "lamp-a", "bedroom")));
        Assert.Equal("renamed lamp lamp-a to \"Desk\"; moved lamp lamp-a from living-room to bedroom", both.Change);

        var failed = HomeEdits.RenameLamp(home, "lamp-a", "").Then(l => HomeEdits.MoveLamp(l, "lamp-a", "bedroom"));
        Assert.IsType<Invalid>(failed);
    }
}
