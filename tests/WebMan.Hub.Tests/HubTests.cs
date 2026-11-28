using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.Http.Connections;

namespace WebMan.Hub.Tests;

public class HubTests : IClassFixture<TestFactory>
{
    private readonly TestFactory _factory;
    public HubTests(TestFactory factory) => _factory = factory;

    private HubConnection NewConnection()
    {
        var handler = _factory.Server.CreateHandler();
        return new HubConnectionBuilder()
            .WithUrl("http://localhost/lobby", o =>
            {
                o.HttpMessageHandlerFactory = _ => handler;
                o.Transports = HttpTransportType.LongPolling; // WebSockets would open a real socket; TestServer only has the in-memory handler
            })
            .Build();
    }

    private static async Task<T> Wait<T>(Task<T> t, string what) =>
        await t.WaitAsync(TimeSpan.FromSeconds(5)) ?? throw new Exception("null " + what);

    private static async Task Wait(Task t, string what) =>
        await t.WaitAsync(TimeSpan.FromSeconds(5));

    [Fact]
    public async Task Welcome_assigns_webman_number_and_emote_palette()
    {
        await using var c = NewConnection();
        var welcome = new TaskCompletionSource<JsonElement>();
        c.On<JsonElement>("Welcome", w => welcome.TrySetResult(w));
        await c.StartAsync();
        var w = await Wait(welcome.Task, "welcome");
        var me = w.GetProperty("me").GetInt32();
        Assert.InRange(me, 1000, 9999);
        Assert.True(w.GetProperty("emotes").GetArrayLength() > 10);
        Assert.Contains(me, w.GetProperty("users").EnumerateArray().Select(u => u.GetInt32()));
    }

    [Fact]
    public async Task Emote_is_broadcast_to_others_free_text_is_dropped()
    {
        await using var a = NewConnection();
        await using var b = NewConnection();
        var welcomeA = new TaskCompletionSource();
        var welcomeB = new TaskCompletionSource();
        var messages = new ConcurrentBag<JsonElement>();
        a.On<JsonElement>("Welcome", _ => welcomeA.TrySetResult());
        b.On<JsonElement>("Welcome", _ => welcomeB.TrySetResult());
        b.On<JsonElement>("Message", m => messages.Add(m));
        await a.StartAsync();
        await b.StartAsync();
        await Task.WhenAll(welcomeA.Task, welcomeB.Task).WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(300); // let the join propagate

        await a.SendAsync("SendEmote", ":D");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (messages.IsEmpty && DateTime.UtcNow < deadline) await Task.Delay(50);
        var msg = Assert.Single(messages);
        Assert.Equal(":D", msg.GetProperty("emote").GetString());

        // free text must be dropped by the whitelist
        await a.SendAsync("SendEmote", "hello free text");
        await Task.Delay(1200);
        Assert.Single(messages); // still only the :D
    }

    [Fact]
    public async Task Paint_broadcasts_and_new_joiner_gets_canvas_snapshot()
    {
        await using var a = NewConnection();
        await using var b = NewConnection();
        var welcomeB = new TaskCompletionSource<JsonElement>();
        var pixelB = new TaskCompletionSource<JsonElement>();
        a.On<JsonElement>("Welcome", _ => { });
        b.On<JsonElement>("Welcome", w => welcomeB.TrySetResult(w));
        b.On<JsonElement>("Pixel", p => pixelB.TrySetResult(p));
        await a.StartAsync();
        await b.StartAsync();
        await Task.WhenAll(welcomeB.Task).WaitAsync(TimeSpan.FromSeconds(5));

        await a.SendAsync("Paint", 5, 7, 2);
        var p = await pixelB.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(5, p.GetProperty("x").GetInt32());
        Assert.Equal(7, p.GetProperty("y").GetInt32());
        Assert.Equal(2, p.GetProperty("c").GetInt32());

        // a fresh joiner sees the painted cell in the Welcome canvas snapshot
        await using var c = NewConnection();
        var welcomeC = new TaskCompletionSource<JsonElement>();
        c.On<JsonElement>("Welcome", w => welcomeC.TrySetResult(w));
        await c.StartAsync();
        var w = await welcomeC.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var canvas = w.GetProperty("canvas").GetString()!;
        Assert.Equal(CanvasColors.Size * CanvasColors.Size, canvas.Length);
        Assert.Equal('2', canvas[7 * CanvasColors.Size + 5]);
        Assert.Equal(9, w.GetProperty("palette").GetArrayLength());
    }

    [Fact]
    public async Task Paint_out_of_bounds_or_bad_color_is_dropped()
    {
        await using var a = NewConnection();
        var welcome = new TaskCompletionSource();
        var pixels = new ConcurrentBag<JsonElement>();
        a.On<JsonElement>("Welcome", _ => welcome.TrySetResult());
        a.On<JsonElement>("Pixel", p => pixels.Add(p));
        await a.StartAsync();
        await Wait(welcome.Task, "welcome");

        await a.SendAsync("Paint", CanvasColors.Size, 0, 1);   // x out of bounds
        await a.SendAsync("Paint", 0, 0, 9);    // color out of range (palette has 9)
        await Task.Delay(1200);
        Assert.Empty(pixels);
    }

    [Fact]
    public async Task Paint_is_rate_limited_to_one_pixel_per_second()
    {
        await using var a = NewConnection();
        var welcome = new TaskCompletionSource();
        var pixels = new ConcurrentBag<JsonElement>();
        a.On<JsonElement>("Welcome", _ => welcome.TrySetResult());
        a.On<JsonElement>("Pixel", p => pixels.Add(p));
        await a.StartAsync();
        await Wait(welcome.Task, "welcome");

        await a.SendAsync("Paint", 1, 1, 1);
        await a.SendAsync("Paint", 2, 2, 1); // within 1 s window: dropped
        await Task.Delay(600);
        Assert.Single(pixels);

        await Task.Delay(600); // now past 1 s
        await a.SendAsync("Paint", 3, 3, 1);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (pixels.Count < 2 && DateTime.UtcNow < deadline) await Task.Delay(50);
        Assert.Equal(2, pixels.Count);
    }

    [Fact]
    public async Task Rate_limit_drops_emotes_sent_too_fast()
    {
        await using var a = NewConnection();
        var welcome = new TaskCompletionSource();
        var messages = new ConcurrentBag<JsonElement>();
        a.On<JsonElement>("Welcome", _ => welcome.TrySetResult());
        a.On<JsonElement>("Message", m => messages.Add(m));
        await a.StartAsync();
        await Wait(welcome.Task, "welcome");

        await a.SendAsync("SendEmote", ":)");   // accepted
        await a.SendAsync("SendEmote", ":D");    // within 300 ms: dropped
        await Task.Delay(1200);
        Assert.Single(messages);
        Assert.Equal(":)", messages.Single().GetProperty("emote").GetString());

        await Task.Delay(400);                   // past the 300 ms window
        await a.SendAsync("SendEmote", ":D");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (messages.Count < 2 && DateTime.UtcNow < deadline) await Task.Delay(50);
        Assert.Equal(2, messages.Count);
    }
}
