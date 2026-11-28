using WebMan.Hub;

namespace WebMan.Hub.Tests;

public class LobbyStateTests
{
    private static (LobbyState, string dir) NewState()
    {
        var dir = Path.Combine(Path.GetTempPath(), "webman-state-" + Guid.NewGuid());
        return (new LobbyState(new FakeEnv(dir)), dir);
    }

    [Fact]
    public void Ban_blocks_ip_until_expiry()
    {
        var (s, _) = NewState();
        var hash = LobbyState.HashIp("1.2.3.4");
        Assert.False(s.IsBanned(hash));
        s.Ban(hash, 24);
        Assert.True(s.IsBanned(hash));
    }

    [Fact]
    public void Expired_ban_is_lifted()
    {
        var (s, _) = NewState();
        var hash = LobbyState.HashIp("1.2.3.4");
        s.Ban(hash, -1); // already in the past
        Assert.False(s.IsBanned(hash));
    }

    [Fact]
    public void Visits_are_counted_and_persisted()
    {
        var (s, dir) = NewState();
        s.Visit();
        s.Visit();
        var reloaded = new LobbyState(new FakeEnv(dir));
        Assert.Equal(2, reloaded.GetStats().Visits);
    }

    [Fact]
    public void Recent_messages_are_capped_at_50()
    {
        var (s, _) = NewState();
        for (var i = 0; i < 60; i++) s.AddRecent(new ChatMsg(1000 + i, ":)", i));
        var recent = s.GetRecent();
        Assert.Equal(50, recent.Count);
        Assert.Equal(1010, recent[0].From); // oldest 10 dropped
    }
}
