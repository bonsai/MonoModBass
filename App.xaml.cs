using System.Windows;
using System.IO;
using System.Threading.Tasks;

namespace MonoModBass;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void OnDispatcherUnhandledException(object? sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        WriteErrorFiles(e.Exception, "DispatcherUnhandledException");
        e.Handled = true;
        Shutdown(1);
    }

    private void OnDomainUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString());
        WriteErrorFiles(ex, "AppDomainUnhandledException");
        try { Shutdown(1); } catch { }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteErrorFiles(e.Exception, "UnobservedTaskException");
        e.SetObserved();
    }
    private readonly SynthEngine _synth = new();
    private readonly AppState _state = new();
    private RemoteServer? _remote;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            _state.MacroChanged += (_, macro) => _synth.SetMacro(macro.Name, macro.Value);
            _state.NoteChanged += (_, note) => { if (note.On) _synth.NoteOn(note.Midi); else _synth.NoteOff(note.Midi); };
            _synth.Start();
            // Show a window before awaiting.  With the default WPF shutdown
            // mode, awaiting here while no window exists makes the application
            // close before the remote server has finished starting.
            var window = new MainWindow(_state, "Starting web remote…");
            window.Show();
            _ = Task.Run(() => StartRemoteAsync(window));
        }
        catch (Exception exception)
        {
            WriteErrorFiles(exception, "OnStartup");
            Shutdown(1);
        }
    }

    private async Task StartRemoteAsync(MainWindow window)
    {
        try
        {
            _remote = new RemoteServer(_state);
            await _remote.StartAsync().ConfigureAwait(false);
            await Dispatcher.InvokeAsync(() => window.SetRemoteUrl(_remote.Url));
        }
        catch (Exception exception)
        {
            // The remote UI is optional.  Keep the synth window running so a
            // network/server error cannot prevent sound from playing.
            WriteErrorFiles(exception, "RemoteServer");
            _remote = null;
            await Dispatcher.InvokeAsync(() => window.SetRemoteUrl("Web remote unavailable"));
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_remote is not null) await _remote.StopAsync();
        _synth.Dispose();
        base.OnExit(e);
    }

    private void WriteErrorFiles(Exception exception, string context)
    {
        try
        {
            var logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logsDir);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var txtPath = Path.Combine(logsDir, $"error-{stamp}.txt");
            var htmlPath = Path.Combine(logsDir, $"error-{stamp}.html");
            var header = $"Context: {context}\nTime: {DateTime.Now:O}\n";
            File.WriteAllText(txtPath, header + exception.ToString());
            var html = "<html><head><meta charset=\"utf-8\"><title>MonoModBass Error</title></head><body>" +
                       $"<h2>Error ({context})</h2><pre>{System.Net.WebUtility.HtmlEncode(header + exception.ToString())}</pre></body></html>";
            File.WriteAllText(htmlPath, html);
        }
        catch
        {
            // Swallow any logging exceptions to avoid recursion
        }
    }
}
