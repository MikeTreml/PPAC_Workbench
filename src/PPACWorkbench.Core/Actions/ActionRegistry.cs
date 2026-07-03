namespace PPACWorkbench.Core.Actions;

public sealed class ActionRegistry
{
    private readonly Dictionary<string, ActionDefinition> actions = new(StringComparer.OrdinalIgnoreCase);

    public ActionRegistry()
    {
        Add(new ActionDefinition(
            "apps.install-or-update",
            "Install or update Dynamics 365 app",
            ActionRunnerKind.Pac,
            ["environmentId", "applicationName"],
            "pac application install --environment {environmentId} --application-name {applicationName}",
            RequiresConfirmation: true));

        Add(new ActionDefinition(
            "packages.deploy-unified",
            "Deploy unified package",
            ActionRunnerKind.Pac,
            ["environment", "package"],
            "pac package deploy --logConsole --environment {environment} --package {package}",
            RequiresConfirmation: true));

        Add(new ActionDefinition(
            "governance.set-protection-level",
            "Set managed environment protection level",
            ActionRunnerKind.PowerShell,
            ["environmentName", "protectionLevel"],
            "Set-AdminPowerAppEnvironmentGovernanceConfiguration",
            RequiresConfirmation: true));

        Add(new ActionDefinition(
            "ppac.open-environment",
            "Open environment in PPAC",
            ActionRunnerKind.OpenUrl,
            ["environmentId"],
            "https://admin.powerplatform.microsoft.com/environments/environment/{environmentId}/hub",
            RequiresConfirmation: false));
    }

    public IReadOnlyCollection<ActionDefinition> All => actions.Values;

    public ActionDefinition Get(string id) => actions[id];

    private void Add(ActionDefinition definition) => actions[definition.Id] = definition;
}
