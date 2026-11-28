using WebMan.Hub;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddCors(options => options.AddPolicy("webman", policy => policy
    .WithOrigins(
        "https://isoap.dk",
        "https://www.isoap.dk",
        "http://localhost:5173",
        "http://localhost:5000")
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));
builder.Services.AddSingleton<LobbyState>();

var app = builder.Build();

app.UseCors("webman");

app.MapGet("/health", () => Results.Ok("ok"));
app.MapGet("/api/stats", (LobbyState state) => Results.Json(state.GetStats()));
app.MapHub<LobbyHub>("/lobby");

app.Run();

// for WebApplicationFactory in tests
public partial class Program { }
