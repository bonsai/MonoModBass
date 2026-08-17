using System.Net.Http.Json;
using System.Net.Http;
using System.Text.Json;
using System.IO;

namespace MonoModBass;

public sealed class LocalAiService
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly string _baseUrl;
    public LocalAiService()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "data", "settings.json");
        _baseUrl = "http://127.0.0.1:11434/v1";
        if (File.Exists(path))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            if (json.RootElement.TryGetProperty("localAiBaseUrl", out var url)) _baseUrl = url.GetString() ?? _baseUrl;
        }
    }
    public async Task<IReadOnlyList<ChordCandidate>?> TryGenerateAsync(int seed, CancellationToken cancellationToken = default)
    {
        var request = new { model = "local", temperature = 0.9, messages = new[] { new { role = "user", content = $"Generate three emotional jazz-citypop bass chord progressions. Japanese city pop with jazz harmony: use maj7, m9, m7b5, 13, 7sus4, 6, chromatic passing chords, and keep each progression unfolding for 8 bars without resolving too early. Return only JSON: {{\"progressions\":[[\"Am9\",\"Dm9\",\"G13\",\"Cmaj7\",\"Fmaj7\",\"Bm7b5\",\"E7\",\"Am9\"],[...],[...]]}}. Seed: {seed}" } } };
        try
        {
            using var response = await _http.PostAsJsonAsync($"{_baseUrl.TrimEnd('/')}/chat/completions", request, cancellationToken);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var content = document.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
            content = content.Replace("```json", "", StringComparison.OrdinalIgnoreCase).Replace("```", "").Trim();
            using var generated = JsonDocument.Parse(content);
            var result = generated.RootElement.GetProperty("progressions").EnumerateArray().Take(3).Select((p, i) =>
            {
                var chords = p.EnumerateArray().Select(x => x.GetString() ?? "Am").Where(x => x.Length > 0).ToArray();
                return new ChordCandidate($"p{i + 1}", string.Join(" – ", chords), chords, "local-ai");
            }).Where(x => x.Chords.Length > 0).ToArray();
            return result.Length == 3 ? result : null;
        }
        catch { return null; }
    }
}
