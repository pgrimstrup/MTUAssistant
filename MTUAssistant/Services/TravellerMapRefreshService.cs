using MTU.Core;

namespace MTUAssistant.Services;

public enum TravellerMapRefreshStatus
{
    Idle,
    Running,
    Completed,
    Cancelled,
    Faulted,
}

/// <summary>Per-circuit view model that runs the TravellerMap refresh and exposes progress to the UI.</summary>
public class TravellerMapRefreshService(
    TravellerMapRefreshWorker worker,
    SystemDataProvider dataProvider,
    SectorDataService sectorData
)
{
    private CancellationTokenSource? _cts;

    public event Action? Changed;

    public bool IsDialogOpen { get; private set; }
    public TravellerMapRefreshStatus Status { get; private set; }
    public TravellerMapRefreshProgress Progress { get; private set; } = new(0, 0, 0, null);
    public string? Error { get; private set; }

    public double Percent => Progress.Total == 0 ? 0 : 100.0 * Progress.Completed / Progress.Total;

    public async Task StartAsync()
    {
        if (Status == TravellerMapRefreshStatus.Running)
        {
            IsDialogOpen = true;
            Changed?.Invoke();
            return;
        }

        _cts = new CancellationTokenSource();
        Status = TravellerMapRefreshStatus.Running;
        Progress = new(0, 0, 0, null);
        Error = null;
        IsDialogOpen = true;
        Changed?.Invoke();

        try
        {
            await worker.RunAsync(
                new SynchronousProgress<TravellerMapRefreshProgress>(p =>
                {
                    Progress = p;
                    Changed?.Invoke();
                }),
                cancellationToken: _cts.Token
            );
            await sectorData.RecordCompletedRefreshAsync(DateTime.UtcNow);
            Status = TravellerMapRefreshStatus.Completed;
        }
        catch (OperationCanceledException)
        {
            Status = TravellerMapRefreshStatus.Cancelled;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Status = TravellerMapRefreshStatus.Faulted;
        }
        finally
        {
            // Even cancellation or a failed sector may follow successful commits.
            try
            {
                await dataProvider.ReloadAsync();
            }
            catch (Exception ex)
            {
                Error = $"{Error} Unable to reload the in-memory catalogue: {ex.Message}".Trim();
                Status = TravellerMapRefreshStatus.Faulted;
            }
            _cts.Dispose();
            _cts = null;
            Changed?.Invoke();
        }
    }

    public void Cancel() => _cts?.Cancel();

    public void CloseDialog()
    {
        // Closing while running hides the dialog but lets the download continue.
        IsDialogOpen = false;
        Changed?.Invoke();
    }

    private sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
