namespace UpdateChecker.Models;

public sealed class UpdateEntry
{
    public string Platform { get; init; } = "";
    public string Name { get; init; } = "";
    public string Variant { get; init; } = "";
    public string InstalledVersion { get; init; } = "";
    public string AvailableVersion { get; init; } = "";
    public string Status { get; init; } = "";
    public string Detail { get; init; } = "";
    public string SourcePath { get; init; } = "";
    public string StoreUrl { get; init; } = "";
}
