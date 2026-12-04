using Hub.Core.Accounts;
using Hub.Core.Devices;

namespace Hub.Core.Tests;

public sealed class AccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    // A cheap stand-in: these tests are about the list's rules, not hashing.
    private static readonly PasswordHash SomeHash = new(Passwords.Algorithm, 1, Convert.ToBase64String(new byte[16]), Convert.ToBase64String(new byte[32]));

    private static AccountList With(params string[] names) =>
        names.Aggregate(AccountList.Empty, (list, name) => ((AccountsChanged)AccountEdits.Add(list, name, SomeHash, Now)).List);

    // ---------------------------------------------------------------- passwords

    [Fact]
    public void A_password_hash_checks_the_password_and_nothing_else()
    {
        var hash = Passwords.Hash("lights");

        Assert.Equal((Passwords.Algorithm, Passwords.Iterations), (hash.Algorithm, hash.Iterations));
        Assert.True(Passwords.Verify("lights", hash));
        Assert.False(Passwords.Verify("Lights", hash));
        Assert.False(Passwords.Verify("", hash));
        Assert.NotEqual(hash.Salt, Passwords.Hash("lights").Salt);
        Assert.False(Passwords.NeedsRehash(hash));
    }

    [Fact]
    public void Any_password_is_allowed_up_to_256_characters()
    {
        Assert.Null(Passwords.Check("1"));
        Assert.Null(Passwords.Check("password"));
        Assert.Null(Passwords.Check(new string('x', Passwords.MaxLength)));
        Assert.NotNull(Passwords.Check(""));
        Assert.NotNull(Passwords.Check(null));
        Assert.NotNull(Passwords.Check(new string('x', Passwords.MaxLength + 1)));
        Assert.NotNull(Passwords.Check("bad \ud800 text"));   // a lone surrogate, which JSON can carry
    }

    [Fact]
    public void The_same_characters_typed_another_way_still_match()
    {
        var hash = Passwords.Hash("café");               // é as one character
        Assert.True(Passwords.Verify("café", hash));   // e and a combining accent
    }

    [Fact]
    public void A_hash_this_hub_cannot_read_never_matches()
    {
        var hash = Passwords.Hash("lights");
        Assert.False(Passwords.Verify("lights", hash with { Algorithm = "argon2id" }));
        Assert.False(Passwords.Verify("lights", hash with { Salt = "not base64!" }));
        Assert.False(Passwords.Verify("lights", hash with { Hash = Convert.ToBase64String(new byte[8]) }));
        Assert.True(Passwords.NeedsRehash(hash with { Iterations = 100_000 }));
    }

    // ---------------------------------------------------------------- the account list

    [Fact]
    public void Names_are_unique_ignoring_case_and_make_the_id()
    {
        var list = With("Alex");
        Assert.Equal("alex", Assert.Single(list.Accounts).Id);
        Assert.Equal("name", Assert.IsType<AccountRefused>(AccountEdits.Add(list, " ALEX ", SomeHash, Now)).Field);
        Assert.Equal("name", Assert.IsType<AccountRefused>(AccountEdits.Add(list, "", SomeHash, Now)).Field);
        Assert.Equal("alex", list.Named("  alex")?.Id);
    }

    [Fact]
    public void The_first_account_only_while_there_is_none()
    {
        Assert.IsType<AccountsChanged>(AccountEdits.AddFirst(AccountList.Empty, "Alex", SomeHash, Now));
        Assert.IsType<AccountConflict>(AccountEdits.AddFirst(With("Alex"), "Sam", SomeHash, Now));
    }

    [Fact]
    public void The_last_account_cannot_be_removed()
    {
        Assert.IsType<AccountConflict>(AccountEdits.Remove(With("Alex"), "alex"));
        var removed = Assert.IsType<AccountsChanged>(AccountEdits.Remove(With("Alex", "Sam"), "SAM"));
        Assert.Equal(["Alex"], removed.List.Accounts.Select(a => a.Name));
        Assert.IsType<AccountMissing>(AccountEdits.Remove(With("Alex"), "sam"));
    }

    [Fact]
    public void A_new_password_is_dated_and_logged_without_the_hash()
    {
        var changed = Assert.IsType<AccountsChanged>(AccountEdits.SetPassword(With("Alex"), "alex", SomeHash with { Iterations = 2 }, Now.AddDays(1)));
        Assert.Equal(Now.AddDays(1), changed.Account.PasswordChanged);
        Assert.Equal("new password for Alex (alex)", changed.Change);
    }

    [Fact]
    public void A_list_from_a_file_is_checked()
    {
        var list = With("Alex", "Sam");
        Assert.Empty(AccountEdits.Problems(list));
        Assert.NotEmpty(AccountEdits.Problems(list with { Accounts = [list.Accounts[0], list.Accounts[0]] }));
        Assert.NotEmpty(AccountEdits.Problems(list with { Accounts = [list.Accounts[0] with { Password = SomeHash with { Hash = "" } }] }));
        Assert.Empty(AccountEdits.Problems(list with { Accounts = [list.Accounts[0] with { Password = null }] }));   // passkeys only, later
    }

    // ---------------------------------------------------------------- device labels

    [Theory]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1", "Safari on iPhone")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36", "Chrome on Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36 Edg/142.0.0.0", "Edge on Windows")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 14.6; rv:133.0) Gecko/20100101 Firefox/133.0", "Firefox on Mac")]
    [InlineData("Mozilla/5.0 (Linux; Android 15; Pixel 9) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Mobile Safari/537.36", "Chrome on Android")]
    [InlineData("curl/8.9.1", "curl/8.9.1")]
    [InlineData("", "Unknown device")]
    [InlineData(null, "Unknown device")]
    public void A_device_is_labeled_from_its_user_agent(string? userAgent, string label) =>
        Assert.Equal(label, DeviceLabels.From(userAgent));

    // ---------------------------------------------------------------- the home network

    [Theory]
    [InlineData("loomyn", "192.168.1.40", "192.168.1.40")]
    [InlineData("loomyn", "192.168.1.40:80", "192.168.1.40")]
    [InlineData("loomyn", "10.20.30.40", "10.20.30.40")]
    [InlineData("loomyn", "172.31.0.9", "172.31.0.9")]
    [InlineData("loomyn", "169.254.10.1", "169.254.10.1")]
    [InlineData("loomyn", "[fd12:3456::40]", "[fd12:3456::40]")]
    [InlineData("loomyn", "[fd12:3456::40]:80", "[fd12:3456::40]")]
    [InlineData("loomyn", "loomyn-a1b2c3.local", "loomyn-a1b2c3.local")]
    [InlineData("tuya", "lamp.lan", "lamp.lan")]
    public void Devices_can_be_added_at_home_network_addresses(string driver, string address, string clean)
    {
        Assert.Null(DeviceEdits.CheckLanAddress(driver, address, out var result));
        Assert.Equal(clean, result);
    }

    [Theory]
    [InlineData("loomyn", "8.8.8.8")]               // the internet
    [InlineData("loomyn", "172.32.0.1")]            // just past 172.16/12
    [InlineData("loomyn", "127.0.0.1")]             // the hub's own computer
    [InlineData("loomyn", "[::1]")]
    [InlineData("loomyn", "[2001:db8::1]")]
    [InlineData("loomyn", "localhost")]
    [InlineData("loomyn", "lamp.example.com")]
    [InlineData("loomyn", "192.168.1.40:8080")]     // not the lamps' port
    [InlineData("loomyn", "010.0.0.1")]             // octal-looking, read differently by different tools
    [InlineData("tuya", "192.168.1.40:6668")]
    public void Addresses_elsewhere_are_refused(string driver, string address) =>
        Assert.NotNull(DeviceEdits.CheckLanAddress(driver, address, out _));
}
