using System.Windows.Threading;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AblageLotse.UiTests;

/// <summary>Erstellt die Vorschauen nur auf ausdrücklichen Aufruf.</summary>
internal sealed class Vorschau
{
    internal Task Ansicht(string name, string theme, string folder, string? select, bool compact, bool busy, string? dropTarget) =>
        WpfHost.WithWindowAsync(theme, async window =>
        {
            var checks = new LayoutChecks(window);
            checks.Show(folder, select);
            int width = compact ? 980 : 1360, height = compact ? 650 : 900;
            checks.ShowBusy(busy);
            var content = Rendering.Prepare(window, width, height);
            checks.ShowDropTarget(dropTarget);
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            // Die eingebettete Vorschau lädt bewusst verzögert.
            if (select != null) { await Task.Delay(800); content.UpdateLayout(); }
            checks.CheckLayout();
            Rendering.Save(content, width, height, Testarchiv.ImagePath(window.SettingsStore.DirectoryPath, "ablagelotse-" + name));
        });
}
