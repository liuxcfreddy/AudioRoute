using System.Threading;

namespace AudioRoute.App.Shell;

/// <summary>Named mutex + named events for single-instance activation (show main / show flyout / exit).</summary>
public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = @"Local\AudioRoute.SingleInstance.v1";
    private const string ShowMainEventName = @"Local\AudioRoute.ShowMain.v1";
    private const string ShowFlyoutEventName = @"Local\AudioRoute.ShowFlyout.v1";
    private const string ExitEventName = @"Local\AudioRoute.Exit.v1";

    private readonly Mutex _mutex;
    private EventWaitHandle? _showMainEvent;
    private EventWaitHandle? _showFlyoutEvent;
    private EventWaitHandle? _exitEvent;
    private readonly List<RegisteredWaitHandle> _waits = new();
    private bool _disposed;

    public SingleInstanceService()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        IsFirstInstance = createdNew;
    }

    public bool IsFirstInstance { get; }

    public void StartListening(Action showMain, Action showFlyout, Action exit)
    {
        if (!IsFirstInstance) return;
        _showMainEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowMainEventName);
        _showFlyoutEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowFlyoutEventName);
        _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
        Register(_showMainEvent, showMain);
        Register(_showFlyoutEvent, showFlyout);
        Register(_exitEvent, exit);
    }

    public void SignalShowMain() => Signal(ShowMainEventName);
    public void SignalShowFlyout() => Signal(ShowFlyoutEventName);
    public void SignalExit() => Signal(ExitEventName);

    private static void Signal(string name)
    {
        try
        {
            using var ev = EventWaitHandle.OpenExisting(name);
            ev.Set();
        }
        catch
        {
            // First instance is not ready or already exited.
        }
    }

    private void Register(EventWaitHandle ev, Action callback)
    {
        var handle = ThreadPool.RegisterWaitForSingleObject(
            ev,
            (_, _) => { try { callback(); } catch { /* callback handles its own errors */ } },
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
        _waits.Add(handle);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var wait in _waits)
        {
            try { wait.Unregister(null); } catch { }
        }

        _showMainEvent?.Dispose();
        _showFlyoutEvent?.Dispose();
        _exitEvent?.Dispose();
        try
        {
            if (IsFirstInstance) _mutex.ReleaseMutex();
        }
        catch
        {
            // ignore
        }

        _mutex.Dispose();
    }
}
