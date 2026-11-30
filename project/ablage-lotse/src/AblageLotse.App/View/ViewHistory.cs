namespace AblageLotse.App;

internal sealed record ViewState(string Folder, string Query, bool Here, string? Selection, double Scroll, int Filter = 0);

/// <summary>Zurück- und Vorwärtsverlauf mit höchstens 100 Ansichten je Richtung.</summary>
internal sealed class ViewHistory
{
    private readonly List<ViewState> back = [], forward = [];
    public bool CanGoBack => back.Count > 0;
    public bool CanGoForward => forward.Count > 0;
    public IEnumerable<ViewState> All => back.Concat(forward);

    /// <summary>Merkt die verlassene Ansicht; ein neuer Weg verwirft den Vorwärtsverlauf.</summary>
    public void Leave(ViewState state) { Push(back, state); forward.Clear(); }
    public void ClearForward() => forward.Clear();
    public void Clear() { back.Clear(); forward.Clear(); }
    public ViewState? Back(ViewState current) => Step(back, forward, current);
    public ViewState? Forward(ViewState current) => Step(forward, back, current);

    public void Map(Func<string, string> map)
    {
        foreach (var list in new[] { back, forward })
            for (int i = 0; i < list.Count; i++) list[i] = list[i] with { Folder = map(list[i].Folder), Selection = list[i].Selection is { } selection ? map(selection) : null };
    }

    public void RemoveBelow(string area)
    {
        bool Affected(string path) => path.Equals(area, StringComparison.OrdinalIgnoreCase) || path.StartsWith(area + "/", StringComparison.OrdinalIgnoreCase);
        foreach (var list in new[] { back, forward })
        {
            list.RemoveAll(view => Affected(view.Folder));
            for (int i = 0; i < list.Count; i++) if (list[i].Selection is { } selection && Affected(selection)) list[i] = list[i] with { Selection = null };
        }
    }

    private static ViewState? Step(List<ViewState> from, List<ViewState> to, ViewState current)
    {
        if (from.Count == 0) return null;
        Push(to, current);
        var state = from[^1]; from.RemoveAt(from.Count - 1); return state;
    }
    private static void Push(List<ViewState> list, ViewState state) { list.Add(state); if (list.Count > 100) list.RemoveAt(0); }
}
