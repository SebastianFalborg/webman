#!/usr/bin/env dotnet
// bonsai-mcp: minimal MCP stdio server (newline-delimited JSON-RPC 2.0).
// Tools to inspect/control the local LLM stack (systemd user unit
// bonsai.service, OpenAI-compatible server on 127.0.0.1:8080) and GPU VRAM.
// Run: dotnet bonsai-mcp.dll
using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;

const string ServerName = "bonsai-mcp";
const string ServerVersion = "1.0.0";

var uid = Run("id", "-u").Trim();
var xdgDir = $"/run/user/{uid}";

string Run(string file, string args, string? xdg = null, int timeoutMs = 15000)
{
    try
    {
        var psi = new ProcessStartInfo(ResolveBin(file) ?? file, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        if (xdg is not null && !psi.Environment.ContainsKey("XDG_RUNTIME_DIR"))
            psi.Environment["XDG_RUNTIME_DIR"] = xdg;
        using var p = Process.Start(psi)!;
        var so = p.StandardOutput.ReadToEnd();
        var se = p.StandardError.ReadToEnd();
        if (!p.WaitForExit(timeoutMs))
        {
            p.Kill();
            return $"TIMEOUT after {timeoutMs}ms\n{so}{se}".TrimEnd();
        }
        return $"exit={p.ExitCode}\n{so}{se}".TrimEnd();
    }
    catch (Exception e)
    {
        return $"error: {e.Message}";
    }
}

static bool PortOpen(int port)
{
    try
    {
        using var c = new TcpClient();
        var ar = c.BeginConnect("127.0.0.1", port, null, null);
        if (!ar.AsyncWaitHandle.WaitOne(1000)) return false;
        c.EndConnect(ar);
        return true;
    }
    catch { return false; }
}

string BonsaiStatus()
{
    var state = Run("systemctl", "--user is-active bonsai.service", xdgDir).Trim();
    var port = PortOpen(8080) ? "open" : "closed";
    var models = "n/a";
    if (port == "open")
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            var json = http.GetStringAsync("http://127.0.0.1:8080/v1/models").GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(json);
            models = string.Join(", ", doc.RootElement.GetProperty("data")
                .EnumerateArray().Select(m => m.GetProperty("id").GetString()));
        }
        catch (Exception e) { models = $"unreachable ({e.Message})"; }
    }
    return $"bonsai.service: {state}\nport 8080: {port}\nmodels: {models}";
}

string? ResolveBin(string name)
{
    var path = Environment.GetEnvironmentVariable("PATH") ?? "";
    var dirs = path.Split(':').Where(d => d.Length > 0)
        .Concat(new[] { "/usr/local/bin", "/usr/bin", "/bin", "/opt/bin" });
    foreach (var dir in dirs)
    {
        var cand = Path.Combine(dir.Trim(), name);
        if (File.Exists(cand)) return cand;
    }
    return null;
}

string GpuStats()
{
    var smi = ResolveBin("nvidia-smi");
    if (smi is null) return "nvidia-smi not found on PATH - no NVIDIA driver/GPU visible in this environment";
    var gpu = Run(smi,
        "--query-gpu=name,memory.used,memory.total,utilization.gpu,temperature.gpu --format=csv,noheader");
    var apps = Run(smi,
        "--query-compute-apps=pid,process_name,used_memory --format=csv,noheader");
    return $"GPU: {gpu}\ncompute apps: {(apps.Contains("No running processes") || apps.StartsWith("exit=0") && string.IsNullOrWhiteSpace(apps.Split('\n').LastOrDefault()) ? "none" : apps)}";
}

JsonObject Tool(string name, string desc) => new()
{
    ["name"] = name,
    ["description"] = desc,
    ["inputSchema"] = new JsonObject
    {
        ["type"] = "object",
        ["properties"] = new JsonObject(),
    },
};

var tools = new JsonArray
{
    Tool("bonsai_status", "Status of the local LLM stack: systemd user unit bonsai.service, port 8080, and the loaded model(s) from http://127.0.0.1:8080/v1/models."),
    Tool("bonsai_on", "Start the bonsai.service user unit (local LLM server on :8080). A 27B model takes minutes to load; check with bonsai_status."),
    Tool("bonsai_off", "Stop the bonsai.service user unit."),
    Tool("gpu_stats", "GPU name, VRAM used/total, utilization, temperature, and running compute processes (nvidia-smi)."),
};

void Respond(JsonNode? id, JsonNode result)
{
    var msg = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id?.DeepClone(), ["result"] = result };
    Console.Out.WriteLine(msg.ToJsonString());
    Console.Out.Flush();
}

void RespondError(JsonNode? id, int code, string message)
{
    var msg = new JsonObject
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };
    Console.Out.WriteLine(msg.ToJsonString());
    Console.Out.Flush();
}

JsonObject CallResult(string text, bool isError = false) => new()
{
    ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
    ["isError"] = isError,
};

while (await Console.In.ReadLineAsync() is { } line)
{
    if (string.IsNullOrWhiteSpace(line)) continue;
    JsonObject req;
    try { req = JsonNode.Parse(line)!.AsObject(); }
    catch { continue; }

    var method = req["method"]?.GetValue<string>();
    var id = req["id"];

    switch (method)
    {
        case "initialize":
            var pv = req["params"]?["protocolVersion"]?.GetValue<string>() ?? "2024-11-05";
            Respond(id, new JsonObject
            {
                ["protocolVersion"] = pv,
                ["capabilities"] = new JsonObject
                {
                    ["tools"] = new JsonObject { ["listChanged"] = false },
                },
                ["serverInfo"] = new JsonObject { ["name"] = ServerName, ["version"] = ServerVersion },
            });
            break;
        case "notifications/initialized":
            break; // notification: no response
        case "ping":
            Respond(id, new JsonObject());
            break;
        case "tools/list":
            Respond(id, new JsonObject { ["tools"] = tools.DeepClone() });
            break;
        case "resources/list":
            Respond(id, new JsonObject { ["resources"] = new JsonArray() });
            break;
        case "prompts/list":
            Respond(id, new JsonObject { ["prompts"] = new JsonArray() });
            break;
        case "tools/call":
        {
            var name = req["params"]?["name"]?.GetValue<string>();
            var text = name switch
            {
                "bonsai_status" => BonsaiStatus(),
                "bonsai_on" => Run("systemctl", "--user start bonsai.service", xdgDir) +
                                "\nstarted; 27B model loads in the background (minutes) - re-check with bonsai_status",
                "bonsai_off" => Run("systemctl", "--user stop bonsai.service", xdgDir) + "\nstopped",
                "gpu_stats" => GpuStats(),
                _ => $"unknown tool: {name}",
            };
            Respond(id, CallResult(text, name is null || !tools.Any(t => t!["name"]!.GetValue<string>() == name)));
            break;
        }
        default:
            if (id is not null) RespondError(id, -32601, $"Method not found: {method}");
            break;
    }
}
