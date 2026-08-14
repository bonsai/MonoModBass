using System.Text.Json;
using System.IO;
using MonoModBass.Core;

namespace MonoModBass;

public sealed record MacroValue(string Name, float Value, bool Fixed = false);
public sealed record NoteEvent(int Midi, bool On);
public sealed record ChordCandidate(string Id, string Name, string[] Chords, string Source);
public sealed record Proposal(int Seed, IReadOnlyList<MacroValue> Macros, IReadOnlyList<ChordCandidate> Chords, string? SelectedId = null);
public sealed record SavedPreset(int SchemaVersion, string Name, int Seed, IReadOnlyList<MacroValue> Macros, ChordCandidate? Progression);

public sealed class AppState
{
    private readonly object _gate = new();
    private readonly Dictionary<string, MacroValue> _macros = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Tone"] = new("Tone", 46), ["Bite"] = new("Bite", 24), ["Motion"] = new("Motion", 18), ["Weight"] = new("Weight", 68)
    };
    public Proposal? CurrentProposal { get; private set; }
    public event EventHandler<MacroValue>? MacroChanged;
    public event EventHandler<NoteEvent>? NoteChanged;
    public event EventHandler? Changed;

    public IReadOnlyList<MacroValue> Macros { get { lock (_gate) return _macros.Values.ToArray(); } }
    public void SetMacro(string name, float value, bool? fixedValue = null)
    {
        MacroValue updated;
        lock (_gate)
        {
            if (!_macros.TryGetValue(name, out var old)) return;
            updated = new MacroValue(old.Name, Math.Clamp(value, 0, 100), fixedValue ?? old.Fixed);
            _macros[name] = updated;
        }
        MacroChanged?.Invoke(this, updated); Changed?.Invoke(this, EventArgs.Empty);
    }
    public void SetFixed(string name, bool value) => SetMacro(name, _macros[name].Value, value);
    public void SendNote(int midi, bool on) => NoteChanged?.Invoke(this, new NoteEvent(Math.Clamp(midi, 24, 96), on));
    public Proposal Suggest()
    {
        var seed = Random.Shared.Next(); var random = new Random(seed);
        foreach (var macro in Macros.Where(x => !x.Fixed)) SetMacro(macro.Name, random.Next(8, 93));
        var chords = RuleBasedProgression.Create(seed);
        lock (_gate) CurrentProposal = new Proposal(seed, Macros, chords);
        Changed?.Invoke(this, EventArgs.Empty); return CurrentProposal;
    }
    public void SelectChord(string id)
    {
        lock (_gate) if (CurrentProposal is not null) CurrentProposal = CurrentProposal with { SelectedId = id };
        Changed?.Invoke(this, EventArgs.Empty);
    }
    public void ReplaceChords(IReadOnlyList<ChordCandidate> chords, string source)
    {
        lock (_gate)
        {
            if (CurrentProposal is null) return;
            CurrentProposal = CurrentProposal with { Chords = chords.Select((x, i) => x with { Id = $"p{i + 1}", Source = source }).ToArray(), SelectedId = null };
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
    public string Confirm(string name = "Confirmed Bass")
    {
        Proposal? proposal; lock (_gate) proposal = CurrentProposal;
        if (proposal is null) throw new InvalidOperationException("提案を作成してから確定してください。");
        var selected = proposal.Chords.FirstOrDefault(x => x.Id == proposal.SelectedId) ?? proposal.Chords[0];
        var preset = new SavedPreset(1, name, proposal.Seed, Macros, selected);
        var directory = Path.Combine(AppContext.BaseDirectory, "data", "presets"); Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{DateTime.Now:yyyyMMdd-HHmmss}-confirmed.json");
        File.WriteAllText(path, JsonSerializer.Serialize(preset, new JsonSerializerOptions { WriteIndented = true }));
        return path;
    }
    public object Snapshot() => new { macros = Macros, proposal = CurrentProposal };
}

public static class RuleBasedProgression
{
    public static IReadOnlyList<ChordCandidate> Create(int seed)
    {
        var proposal = SuggestionEngine.Create(seed, MacroSet.Default);
        return proposal.Progressions.Select((p, i) => new ChordCandidate($"p{i + 1}", p.Name, p.Chords, p.Source)).ToArray();
    }
}
