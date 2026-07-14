namespace PPACWorkbench.Core.Lookup;

/// <summary>One resolved identity for a GUID: which table matched, on which attribute, and its display name.</summary>
public sealed record GuidLookupMatch(
    Guid Value,
    string Entity,
    string MatchedAttribute,
    string DisplayName,
    string Details);
