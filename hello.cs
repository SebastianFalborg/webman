#!/usr/bin/env dotnet
// File-based app: run with `dotnet run hello.cs` or directly as `./hello.cs`
Console.WriteLine($"Hello from .NET {Environment.Version}!");
Console.WriteLine($"Args: {string.Join(", ", args)}");
