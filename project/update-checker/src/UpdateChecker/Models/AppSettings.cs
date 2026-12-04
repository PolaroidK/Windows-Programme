namespace UpdateChecker.Models;

public sealed class AppSettings
{
    private static string AndroidReleases => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Releases", "Android");
    public string AndroidFolder { get; set; } = AndroidReleases;
    public string SolvexEmail { get; set; } = "";
    public string PublisherIdFilter { get; set; } = "Solvex";
    public bool RememberLogin { get; set; } = true;
    public bool AutoCheck { get; set; } = true;
}
