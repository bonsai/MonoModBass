using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using System.IO;

namespace MonoModBass;

public sealed class RemoteServer
{
    private readonly AppState _state;
    private readonly LocalAiService _ai = new();
    private WebApplication? _app;
    public string Url { get; private set; } = "http://localhost:17890";
    public RemoteServer(AppState state) => _state = state;
    public async Task StartAsync()
    {
        // The web root must be supplied when the builder is created.  Setting it
        // afterwards throws and makes the WPF app exit immediately (including
        // the already-opened audio device).
        var root = Path.Combine(AppContext.BaseDirectory, "web-remote");
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
        {
            WebRootPath = root
        });
        builder.WebHost.UseUrls("http://0.0.0.0:17890");
        _app = builder.Build();
        _app.UseDefaultFiles(); _app.UseStaticFiles();
        _app.MapGet("/api/state", () => Results.Json(_state.Snapshot()));
        _app.MapPost("/api/macro/{name}", async (string name, HttpRequest request) =>
        {
            var body = await request.ReadFromJsonAsync<MacroRequest>(); if (body is null) return Results.BadRequest();
            _state.SetMacro(name, body.Value, body.Fixed); return Results.Ok(_state.Snapshot());
        });
        _app.MapPost("/api/note/{midi:int}/{on:bool}", (int midi, bool on) => { _state.SendNote(midi, on); return Results.Ok(); });
        _app.MapPost("/api/suggest", () => Results.Json(_state.Suggest()));
        _app.MapPost("/api/ai-suggest", async () =>
        {
            var proposal = _state.Suggest(); var chords = await _ai.TryGenerateAsync(proposal.Seed);
            if (chords is not null) _state.ReplaceChords(chords, "local-ai");
            return Results.Json(_state.Snapshot());
        });
        _app.MapPost("/api/chord/{id}", (string id) => { _state.SelectChord(id); return Results.Ok(_state.Snapshot()); });
        _app.MapPost("/api/confirm", () => { try { return Results.Ok(new { path = _state.Confirm() }); } catch (Exception e) { return Results.BadRequest(new { error = e.Message }); } });
        await _app.StartAsync();
        Url = $"http://{GetLocalAddress()}:17890";
    }
    public Task StopAsync() => _app?.StopAsync() ?? Task.CompletedTask;
    private static string GetLocalAddress()
    {
        try { return System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName()).AddressList.FirstOrDefault(x => x.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(x))?.ToString() ?? "localhost"; }
        catch { return "localhost"; }
    }
    private sealed record MacroRequest(float Value, bool? Fixed);
}
