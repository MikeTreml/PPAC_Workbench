namespace PPACWorkbench.Core.Actions;

public sealed class ActionRunner(ActionRegistry registry)
{
    public string RenderPreview(string actionId, IReadOnlyDictionary<string, string> inputs)
    {
        var definition = registry.Get(actionId);
        var preview = definition.Template;

        foreach (var requiredInput in definition.RequiredInputs)
        {
            if (!inputs.TryGetValue(requiredInput, out var value) || string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException($"Missing required input: {requiredInput}");
            }

            preview = preview.Replace("{" + requiredInput + "}", value, StringComparison.OrdinalIgnoreCase);
        }

        return preview;
    }
}
