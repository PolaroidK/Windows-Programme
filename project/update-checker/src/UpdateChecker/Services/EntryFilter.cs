using UpdateChecker.Models;

namespace UpdateChecker.Services;

public static class EntryFilter
{
    public static bool Matches(UpdateEntry entry, string? platform, string? status, string? search)
    {
        if (platform is "Windows" or "Android" && entry.Platform != platform) return false;
        if (!string.IsNullOrEmpty(status) && status != "Alle Status" && status != "Alle Stati" && entry.Status != status
            && !(status == "Datei fehlt" && entry.Status == "Installationsdatei fehlt")) return false;
        search = search?.Trim();
        return string.IsNullOrEmpty(search) || entry.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || entry.Detail.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }
}
