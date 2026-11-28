using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace WebMan.Hub;

public record User(string ConnectionId, int Number, string IpHash, long Joined);
public record ChatMsg(int From, string Emote, long Ts);
public record Stats(long Visits, int Online);

public class LobbyState
{
    private readonly ConcurrentDictionary<string, User> _users = new();
    private readonly List<ChatMsg> _recent = new();
    private readonly object _lock = new();
    private readonly string _dataDir;
    private Dictionary<string, long> _bans = new(); // ipHash -> ban-until unix ms
    private long _visits;

    public LobbyState(IWebHostEnvironment env)
    {
        _dataDir = Path.Combine(env.ContentRootPath, "data");
        Directory.CreateDirectory(_dataDir);
        Load();
    }

    public static string HashIp(string ip)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(ip + "webman-plaza-salt"));
        return Convert.ToHexString(bytes)[..16];
    }

    public ConcurrentDictionary<string, User> Users => _users;

    public void Visit() { lock (_lock) { _visits++; Save(); } }

    public bool IsBanned(string ipHash)
    {
        lock (_lock)
        {
            if (_bans.TryGetValue(ipHash, out var until))
            {
                if (until > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return true;
                _bans.Remove(ipHash);
                Save();
            }
            return false;
        }
    }

    public void Ban(string ipHash, int hours)
    {
        lock (_lock)
        {
            _bans[ipHash] = DateTimeOffset.UtcNow.AddHours(hours).ToUnixTimeMilliseconds();
            Save();
        }
    }

    public void AddRecent(ChatMsg msg)
    {
        lock (_lock)
        {
            _recent.Add(msg);
            if (_recent.Count > 50) _recent.RemoveAt(0);
        }
    }

    public List<ChatMsg> GetRecent() { lock (_lock) return _recent.ToList(); }

    public Stats GetStats() { lock (_lock) return new Stats(_visits, _users.Count); }

    private void Load()
    {
        try
        {
            var f = Path.Combine(_dataDir, "state.json");
            if (File.Exists(f))
            {
                var s = JsonSerializer.Deserialize<SavedState>(File.ReadAllText(f));
                if (s is not null) { _visits = s.Visits; _bans = s.Bans ?? new(); }
            }
        }
        catch { /* start fresh on corrupt state */ }
    }

    private void Save()
    {
        var f = Path.Combine(_dataDir, "state.json");
        File.WriteAllText(f, JsonSerializer.Serialize(new SavedState(_visits, _bans)));
    }

    private record SavedState(long Visits, Dictionary<string, long> Bans);
}
