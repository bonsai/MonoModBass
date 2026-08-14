using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;

namespace MonoModBass;

public partial class MainWindow : Window
{
    private readonly AppState _state;
    private readonly DispatcherTimer _arpTimer;
    private readonly Dictionary<int, Button> _keys = [];
    private readonly Dictionary<Key, int> _computerKeys = new()
    {
        [Key.Z] = 48, [Key.S] = 49, [Key.X] = 50, [Key.D] = 51, [Key.C] = 52, [Key.V] = 53,
        [Key.G] = 54, [Key.B] = 55, [Key.H] = 56, [Key.N] = 57, [Key.J] = 58, [Key.M] = 59, [Key.OemComma] = 60
    };
    private readonly HashSet<Key> _heldComputerKeys = [];
    private int[] _arpNotes = [];
    private string[] _loopChords = [];
    private int _arpStep, _activeNote;
    private int _currentChordIndex = -1;
    private bool _arpGate;
    private bool _updating;
    public MainWindow(AppState state, string remoteUrl)
    {
        InitializeComponent(); _state = state; RemoteUrlText.Text = remoteUrl;
        foreach (var macro in state.Macros) SetSlider(macro);
        state.Changed += (_, _) => Dispatcher.Invoke(Refresh);
        state.NoteChanged += (_, note) => Dispatcher.BeginInvoke(() => SetKeyLit(note.Midi, note.On));
        _arpTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(125) };
        _arpTimer.Tick += (_, _) => AdvanceArpeggio();
        Closed += (_, _) => StopLoop();
        PreviewKeyDown += ComputerKeyDown;
        PreviewKeyUp += ComputerKeyUp;
        CreateKeyboard(); Refresh();
    }
    public void SetRemoteUrl(string url) => RemoteUrlText.Text = url;
    private void CreateKeyboard()
    {
        const int firstMidi = 36, lastMidi = 64;
        const double whiteWidth = 36, whiteHeight = 112, blackWidth = 22, blackHeight = 70;
        var whiteIndex = 0;
        for (var midi = firstMidi; midi <= lastMidi; midi++)
        {
            if (!IsWhiteKey(midi)) continue;
            var note = midi;
            var button = MakeKey(note, NoteName(note), whiteWidth, whiteHeight, Brushes.Ivory, Brushes.Black);
            Canvas.SetLeft(button, whiteIndex++ * whiteWidth); Canvas.SetTop(button, 0);
            Keyboard.Children.Add(button); _keys[note] = button;
        }
        for (var midi = firstMidi; midi <= lastMidi; midi++)
        {
            if (IsWhiteKey(midi)) continue;
            var note = midi;
            var precedingWhites = Enumerable.Range(firstMidi, note - firstMidi).Count(IsWhiteKey);
            var button = MakeKey(note, string.Empty, blackWidth, blackHeight, Brushes.Black, Brushes.White);
            Canvas.SetLeft(button, precedingWhites * whiteWidth - blackWidth / 2); Canvas.SetTop(button, 0);
            Panel.SetZIndex(button, 1); Keyboard.Children.Add(button); _keys[note] = button;
        }
    }
    private Button MakeKey(int midi, string label, double width, double height, Brush background, Brush foreground)
    {
        var button = new Button { Content = label, Width = width, Height = height, Tag = background, Background = background, Foreground = foreground, VerticalContentAlignment = VerticalAlignment.Bottom, Padding = new Thickness(0, 0, 0, 8), BorderBrush = Brushes.DimGray };
        button.PreviewMouseLeftButtonDown += (_, _) => { button.CaptureMouse(); _state.SendNote(midi, true); };
        button.PreviewMouseLeftButtonUp += (_, _) => { _state.SendNote(midi, false); button.ReleaseMouseCapture(); };
        button.MouseLeave += (_, _) => _state.SendNote(midi, false);
        return button;
    }
    private void ComputerKeyDown(object sender, KeyEventArgs e)
    {
        if (!_computerKeys.TryGetValue(e.Key, out var midi) || !_heldComputerKeys.Add(e.Key)) return;
        _state.SendNote(midi, true); e.Handled = true;
    }
    private void ComputerKeyUp(object sender, KeyEventArgs e)
    {
        if (!_computerKeys.TryGetValue(e.Key, out var midi) || !_heldComputerKeys.Remove(e.Key)) return;
        _state.SendNote(midi, false); e.Handled = true;
    }
    private void SetKeyLit(int midi, bool on)
    {
        if (on)
        {
            foreach (var key in _keys.Values) key.Background = key.Tag as Brush ?? Brushes.Ivory;
            if (_keys.TryGetValue(midi, out var lit)) { lit.Background = Brushes.MediumAquamarine; lit.Foreground = Brushes.Black; }
        }
        else if (_keys.TryGetValue(midi, out var key)) key.Background = key.Tag as Brush ?? Brushes.Ivory;
    }
    private static bool IsWhiteKey(int midi) => midi % 12 is 0 or 2 or 4 or 5 or 7 or 9 or 11;
    private static string NoteName(int midi)
    {
        var names = new[] { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        return $"{names[midi % 12]}{midi / 12 - 1}";
    }
    private void MacroChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating || sender is not Slider slider) return; _state.SetMacro(slider.Name, (float)slider.Value); SetValueLabel(slider.Name, slider.Value);
    }
    private void LockChanged(object sender, RoutedEventArgs e)
    {
        if (_updating || sender is not CheckBox box) return; _state.SetFixed(box.Name.Replace("Lock", ""), box.IsChecked == true);
    }
    private void SuggestClick(object sender, RoutedEventArgs e) { StopLoop(); var p = _state.Suggest(); Status.Text = "候補を生成しました。気に入ったマクロは Lock して再提案できます。"; ShowProposal(p); }
    private async void AiSuggestClick(object sender, RoutedEventArgs e)
    {
        var p = _state.Suggest(); Status.Text = "ローカルAIへコード候補を依頼中…";
        var chords = await new LocalAiService().TryGenerateAsync(p.Seed);
        if (chords is null) Status.Text = "ローカルAIに接続できないため、規則ベース候補を表示しています。"; else { _state.ReplaceChords(chords, "local-ai"); Status.Text = "ローカルAIのコード候補を表示しています。"; }
    }
    private void ChordSelected(object sender, SelectionChangedEventArgs e)
    {
        if (Chords.SelectedItem is not ChordCandidate chord) return;
        _state.SelectChord(chord.Id);
        ShowProgression(chord.Chords, 0);
        if (_arpTimer.IsEnabled) StartLoop(chord.Chords);
    }
    private void LoopPlayClick(object sender, RoutedEventArgs e)
    {
        if (_arpTimer.IsEnabled) { StopLoop(); return; }
        var proposal = _state.CurrentProposal ?? _state.Suggest();
        var chord = proposal.Chords.FirstOrDefault(x => x.Id == proposal.SelectedId) ?? proposal.Chords.FirstOrDefault();
        if (chord is null) { Status.Text = "再生するコードがありません。"; return; }
        _state.SelectChord(chord.Id);
        StartLoop(chord.Chords);
    }
    private void StartLoop(IEnumerable<string> chords)
    {
        if (_arpGate) _state.SendNote(_activeNote, false);
        _loopChords = chords.ToArray();
        _arpNotes = _loopChords.SelectMany(ToArpeggio).ToArray();
        if (_arpNotes.Length == 0) return;
        _arpStep = 0; _arpGate = false; _currentChordIndex = -1;
        _arpTimer.Start(); AdvanceArpeggio();
        LoopPlayButton.Content = "STOP LOOP";
        Status.Text = "アルペジオをループ再生中（120 BPM）";
    }
    private void StopLoop()
    {
        _arpTimer?.Stop();
        if (_arpGate) _state.SendNote(_activeNote, false);
        _arpGate = false;
        if (LoopPlayButton is not null) LoopPlayButton.Content = "LOOP PLAY";
    }
    private void AdvanceArpeggio()
    {
        if (_arpNotes.Length == 0) return;
        if (_arpGate) { _state.SendNote(_activeNote, false); _arpGate = false; return; }
        _activeNote = _arpNotes[_arpStep++ % _arpNotes.Length];
        _currentChordIndex = ((_arpStep - 1) / 4) % _loopChords.Length;
        ShowProgression(_loopChords, _currentChordIndex);
        _state.SendNote(_activeNote, true); _arpGate = true;
    }
    private static IEnumerable<int> ToArpeggio(string chord)
    {
        var root = RootMidi(chord);
        if (root is null) yield break;
        yield return root.Value;
        yield return root.Value + 12;
        yield return root.Value + 19;
        yield return root.Value + 12;
    }
    private static int? RootMidi(string chord)
    {
        var roots = new Dictionary<char, int> { ['C'] = 36, ['D'] = 38, ['E'] = 40, ['F'] = 41, ['G'] = 43, ['A'] = 45, ['B'] = 47 };
        if (string.IsNullOrWhiteSpace(chord) || !roots.TryGetValue(char.ToUpperInvariant(chord[0]), out var root)) return null;
        if (chord.Length > 1 && chord[1] == '#') root++;
        if (chord.Length > 1 && chord[1] == 'b') root--;
        return root;
    }
    private void ProgressionGraphSizeChanged(object sender, SizeChangedEventArgs e) => DrawProgression();
    private void ShowProgression(IEnumerable<string> chords, int activeIndex)
    {
        _loopChords = chords.ToArray(); _currentChordIndex = activeIndex;
        CurrentChordText.Text = activeIndex >= 0 && activeIndex < _loopChords.Length ? $"{_loopChords[activeIndex]}  ({activeIndex + 1}/{_loopChords.Length})" : "コードを選択してください";
        DrawProgression();
    }
    private void DrawProgression()
    {
        if (ProgressionGraph is null) return;
        ProgressionGraph.Children.Clear();
        if (_loopChords.Length == 0) return;
        var width = Math.Max(ProgressionGraph.ActualWidth, 260);
        const double top = 28, bottom = 94;
        var roots = _loopChords.Select(x => RootMidi(x) ?? 36).ToArray();
        var low = roots.Min() - 1; var high = Math.Max(roots.Max() + 1, low + 2);
        var points = new PointCollection();
        for (var i = 0; i < roots.Length; i++)
        {
            var x = roots.Length == 1 ? width / 2 : 18 + i * (width - 36) / (roots.Length - 1);
            var y = bottom - (roots[i] - low) * (bottom - top) / (high - low);
            points.Add(new Point(x, y));
        }
        ProgressionGraph.Children.Add(new Polyline { Points = points, Stroke = Brushes.SlateGray, StrokeThickness = 2 });
        for (var i = 0; i < points.Count; i++)
        {
            var active = i == _currentChordIndex;
            var dot = new Ellipse { Width = active ? 16 : 11, Height = active ? 16 : 11, Fill = active ? Brushes.MediumAquamarine : Brushes.Gainsboro, Stroke = Brushes.Black, StrokeThickness = 1 };
            Canvas.SetLeft(dot, points[i].X - dot.Width / 2); Canvas.SetTop(dot, points[i].Y - dot.Height / 2); ProgressionGraph.Children.Add(dot);
            var label = new TextBlock { Text = _loopChords[i], Foreground = active ? Brushes.MediumAquamarine : Brushes.Gainsboro, FontWeight = active ? FontWeights.Bold : FontWeights.Normal };
            Canvas.SetLeft(label, Math.Clamp(points[i].X - 14, 2, width - 34)); Canvas.SetTop(label, 4); ProgressionGraph.Children.Add(label);
        }
    }
    private void ConfirmClick(object sender, RoutedEventArgs e) { try { Status.Text = $"保存しました: {_state.Confirm()}"; } catch (Exception ex) { Status.Text = ex.Message; } }
    private void Refresh() { foreach (var m in _state.Macros) SetSlider(m); if (_state.CurrentProposal is { } p) ShowProposal(p); }
    private void ShowProposal(Proposal proposal) { SeedText.Text = $"seed: {proposal.Seed}"; Chords.ItemsSource = proposal.Chords; Chords.SelectedItem = proposal.Chords.FirstOrDefault(x => x.Id == proposal.SelectedId); }
    private void SetSlider(MacroValue m) { _updating = true; var slider = FindName(m.Name) as Slider; if (slider is not null) { slider.Value = m.Value; SetValueLabel(m.Name, m.Value); } var check = FindName(m.Name + "Lock") as CheckBox; if (check is not null) check.IsChecked = m.Fixed; _updating = false; }
    private void SetValueLabel(string name, double value) { if (FindName(name + "Value") is TextBlock text) text.Text = $"{value:0}"; }
}
