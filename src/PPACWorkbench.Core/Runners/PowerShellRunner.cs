using System.Management.Automation;

namespace PPACWorkbench.Core.Runners;

public sealed class PowerShellRunner
{
    public async Task<IReadOnlyList<string>> InvokeAsync(string script, CancellationToken cancellationToken)
    {
        using var powerShell = PowerShell.Create();
        powerShell.AddScript(script);

        using var registration = cancellationToken.Register(powerShell.Stop);

        PSDataCollection<PSObject> output;
        try
        {
            output = await Task.Factory.FromAsync(powerShell.BeginInvoke(), powerShell.EndInvoke);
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
