using Microsoft.AspNetCore.SignalR;

namespace WebMan.Hub;

/// <summary>
/// The open lobby. Clients may only call SendEmote with a whitelisted emote;
/// everything else (numbers, avatars, bans) is decided server-side.
/// </summary>
public class LobbyHub : Microsoft.AspNetCore.SignalR.Hub
{
    private const int MinEmoteIntervalMs = 300;
    private const int PaintIntervalMs = 1000; // one pixel per 1 s per connection

    private readonly LobbyState _state;

    public LobbyHub(LobbyState state) => _state = state;

    public override async Task OnConnectedAsync()
    {
        var ip = Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var ipHash = LobbyState.HashIp(ip);
        if (_state.IsBanned(ipHash))
        {
            Context.Abort();
            return;
        }

        _state.Visit();

        int number;
        do { number = Random.Shared.Next(1000, 10000); }
        while (_state.Users.Values.Any(u => u.Number == number));

        var user = new User(Context.ConnectionId, number, ipHash,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _state.Users[Context.ConnectionId] = user;

        await Clients.Caller.SendAsync("Welcome", new
        {
            me = number,
            emotes = Emotes.Palette,
            users = _state.Users.Values.Select(u => u.Number).OrderBy(n => n).ToList(),
            recent = _state.GetRecent(),
            canvas = _state.GetCanvas(),
            palette = CanvasColors.Hex,
        });
        await Clients.Others.SendAsync("Joined", number);

        await base.OnConnectedAsync();
    }

    public async Task SendEmote(string emote)
    {
        if (!Emotes.All.Contains(emote)) return; // not a known emote: drop silently

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var last = (long)(Context.Items["lastEmote"] ?? 0L);
        if (now - last < MinEmoteIntervalMs) return;
        Context.Items["lastEmote"] = now;

        if (!_state.Users.TryGetValue(Context.ConnectionId, out var user)) return;

        var msg = new ChatMsg(user.Number, emote, now);
        _state.AddRecent(msg);
        await Clients.All.SendAsync("Message", msg);
    }

    public async Task Paint(int x, int y, int color)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var last = (long)(Context.Items["lastPaint"] ?? 0L);
        if (now - last < PaintIntervalMs) return;
        if (!_state.TryPaint(x, y, color)) return;
        Context.Items["lastPaint"] = now;
        await Clients.All.SendAsync("Pixel", new { x, y, c = color });
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (_state.Users.TryRemove(Context.ConnectionId, out var user))
            await Clients.All.SendAsync("Left", user.Number);
        await base.OnDisconnectedAsync(exception);
    }
}
