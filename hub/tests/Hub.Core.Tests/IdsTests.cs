using Hub.Core.Home;

namespace Hub.Core.Tests;

public class IdsTests
{
    [Theory]
    [InlineData("Living room", "living-room")]
    [InlineData("  Café   lights!! ", "cafe-lights")]
    [InlineData("Lamp 2", "lamp-2")]
    [InlineData("Ünïcödé", "unicode")]
    [InlineData("---", "")]
    public void Slug_keeps_letters_and_digits_joined_by_hyphens(string name, string expected)
    {
        Assert.Equal(expected, Ids.Slug(name));
    }

    [Fact]
    public void Make_adds_a_number_when_the_id_is_taken()
    {
        Assert.Equal("living-room-2", Ids.Make("Living Room", "room", ["living-room"]));
        Assert.Equal("living-room-3", Ids.Make("Living Room", "room", ["living-room", "LIVING-ROOM-2"]));
    }

    [Fact]
    public void Make_falls_back_when_the_name_has_no_letters_or_digits()
    {
        Assert.Equal("room", Ids.Make("!!!", "room", []));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a\tb")]
    [InlineData("This name is far too long for any room or lamp")]
    public void CleanName_rejects_empty_long_and_control_characters(string raw)
    {
        var (name, problem) = Ids.CleanName(raw);
        Assert.Null(name);
        Assert.NotNull(problem);
    }

    [Fact]
    public void CleanName_trims()
    {
        Assert.Equal("Office", Ids.CleanName("  Office ").Name);
    }
}
