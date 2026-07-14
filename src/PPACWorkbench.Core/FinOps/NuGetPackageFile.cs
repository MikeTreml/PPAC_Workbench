namespace PPACWorkbench.Core.FinOps;

/// <summary>A .nupkg on disk with the id/version parsed from its file name.</summary>
public sealed record NuGetPackageFile(string FilePath, string Id, string Version)
{
    public string FileName => Path.GetFileName(FilePath);
}
