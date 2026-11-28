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
