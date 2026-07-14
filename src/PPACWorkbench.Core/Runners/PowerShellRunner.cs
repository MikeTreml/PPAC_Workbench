using System.Management.Automation;

namespace PPACWorkbench.Core.Runners;

public sealed class PowerShellRunner
{
    public Task<IReadOnlyList<string>> InvokeAsync(string script, CancellationToken cancellationToken) =>
        InvokeAsync(script, null, cancellationToken);

    /// <summary>
    /// Runs a script, streaming pipeline output plus Write-Host/warning lines to
    /// <paramref name="progress"/> as they arrive - needed for long-running scripts
    /// (e.g. environment provisioning polls) so the UI shows liveness.
    /// </summary>
    public async Task<IReadOnlyList<string>> InvokeAsync(
        string script,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        using var powerShell = PowerShell.Create();
        powerShell.AddScript(script);

        if (progress is not null)
        {
            powerShell.Streams.Information.DataAdded += (sender, e) =>
                progress.Report(((PSDataCollection<InformationRecord>)sender!)[e.Index].ToString());
            powerShell.Streams.Warning.DataAdded += (sender, e) =>
                progress.Report($"WARNING: {((PSDataCollection<WarningRecord>)sender!)[e.Index]}");
        }

        var input = new PSDataCollection<PSObject>();
        var output = new PSDataCollection<PSObject>();
        if (progress is not null)
        {
            output.DataAdded += (sender, e) =>
            {
                var text = ((PSDataCollection<PSObject>)sender!)[e.Index]?.ToString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    progress.Report(text);
                }
            };
        }

        using var registration = cancellationToken.Register(powerShell.Stop);

        try
        {
            await Task.Factory.FromAsync(
                powerShell.BeginInvoke(input, output),
                powerShell.EndInvoke);
        }
        catch (PipelineStoppedException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (powerShell.HadErrors)
        {
            // Keep any pipeline output in the message - the cmdlet may have partially succeeded.
            var details = powerShell.Streams.Error.Select(error => error.ToString())
                .Concat(output.Select(item => item?.ToString()).Where(text => !string.IsNullOrWhiteSpace(text))!);
            throw new InvalidOperationException(string.Join(Environment.NewLine, details));
        }

        return output.Select(item => item?.ToString() ?? string.Empty).ToArray();
    }
}
