using FluentAssertions;
using PPACWorkbench.Core.Applications;

namespace PPACWorkbench.Core.Tests;

public sealed class AppUpdateListParserTests
{
    [Fact]
    public void ParseFriendlyNames_returns_only_update_available_app_names()
    {
        var text = string.Join('\n',
            "Invoice Capture for Dynamics 365 Finance",
            "Update available",
            "Microsoft Dynamics 365",
            "AI Builder",
            "Installed",
            "Microsoft Dynamics 365",
            "Business Copilot AI",
            "Update available",
            "Microsoft Dynamics 365");

        var names = AppUpdateListParser.ParseFriendlyNames(text);

        names.Should().Equal("Invoice Capture for Dynamics 365 Finance", "Business Copilot AI");
    }

    [Fact]
    public void ParseFriendlyNames_handles_tab_separated_3_column_rows_and_excludes_publisher()
    {
        var text = string.Join('\n',
            "Invoice Capture for Dynamics 365 Finance\tUpdate available\tMicrosoft Dynamics 365",
            "AI Builder\tInstalled\tMicrosoft Dynamics 365",
            "Business Central Virtual Entity\tUpdate available\tMicrosoft Dynamics SMB");

        var names = AppUpdateListParser.ParseFriendlyNames(text);

        names.Should().Equal("Invoice Capture for Dynamics 365 Finance", "Business Central Virtual Entity");
        names.Should().NotContain("Microsoft Dynamics 365");
    }

    [Fact]
    public void ParseFriendlyNames_handles_inline_single_line_rows_with_spaces()
    {
        // Status inline with the name and publisher on one line, multiple spaces as separators.
        var text = string.Join('\n',
            "Invoice Capture for Dynamics 365 Finance   Update available   Microsoft Dynamics 365",
            "AI Builder   Installed   Microsoft Dynamics 365",
            "Business Copilot AI   Update available   Microsoft Dynamics 365");

        var names = AppUpdateListParser.ParseFriendlyNames(text);

        names.Should().Equal("Invoice Capture for Dynamics 365 Finance", "Business Copilot AI");
        names.Should().NotContain("Microsoft Dynamics 365");
    }

    [Fact]
    public void ParseFriendlyNames_handles_real_admin_center_three_line_paste()
    {
        var text = string.Join("\r\n",
            "Invoice Capture for Dynamics 365 Finance",
            "Update available",
            "Microsoft Dynamics 365",
            "Dynamics 365 Expense Management",
            "Update available",
            "Microsoft Dynamics 365",
            "msdynce_SalesInsights",
            "Update available",
            "Microsoft Dynamics 365",
            "Power Pages Building Permit V2",
            "Update available",
            "Microsoft Power Pages");

        var names = AppUpdateListParser.ParseFriendlyNames(text);

        names.Should().Equal(
            "Invoice Capture for Dynamics 365 Finance",
            "Dynamics 365 Expense Management",
            "msdynce_SalesInsights",
            "Power Pages Building Permit V2");
        names.Should().NotContain("Microsoft Dynamics 365");
        names.Should().NotContain("Microsoft Power Pages");
        names.Should().NotContain("Update available");
    }

    [Fact]
    public void ParseFriendlyNames_ignores_icon_prefixed_status_lines_in_three_line_paste()
    {
        var text = string.Join("\r\n",
            "Invoice Capture for Dynamics 365 Finance",
            "\uf127Update available",
            "Microsoft Dynamics 365",
            "Dynamics 365 Expense Management",
            "\uf127Update available",
            "Microsoft Dynamics 365");

        var names = AppUpdateListParser.ParseFriendlyNames(text);

        names.Should().Equal(
            "Invoice Capture for Dynamics 365 Finance",
            "Dynamics 365 Expense Management");
        names.Should().NotContain("\uf127");
    }

    [Fact]
    public void ParseFriendlyNames_uses_line_positions_for_three_line_paste()
    {
        var text = string.Join("\r\n",
            "App One",
            "\uf127Update available",
            "Publisher One",
            "App Two",
            "Installed",
            "Publisher Two",
            "App Three",
            "\uf127Update available",
            "Publisher Three");

        AppUpdateListParser.ParseFriendlyNames(text).Should().Equal("App One", "App Three");
    }

    [Fact]
    public void ParseFriendlyNames_dedupes_and_ignores_blank_lines()
    {
        var text = "App One\n\nUpdate available\n\nPublisher\nApp One\nUpdate available\nPublisher";

        AppUpdateListParser.ParseFriendlyNames(text).Should().ContainSingle().Which.Should().Be("App One");
    }
}
