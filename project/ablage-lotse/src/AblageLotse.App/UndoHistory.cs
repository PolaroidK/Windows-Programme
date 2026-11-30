namespace AblageLotse.App;

/// <summary>Begrenzter Verlauf rücknehmbarer Dateiaktionen des verbundenen Archivs.</summary>
internal sealed class UndoHistory
{
    internal sealed record Step(string Label, Func<Task> Revert);
    private readonly List<Step> steps = [];
    public bool CanUndo => steps.Count > 0;
    public void Push(string label, Func<Task> revert)
    {
        steps.Add(new(label, revert));
        if (steps.Count > 50) steps.RemoveAt(0);
    }
    public Step? Pop()
    {
        if (steps.Count == 0) return null;
        var step = steps[^1]; steps.RemoveAt(steps.Count - 1); return step;
    }
    public void Clear() => steps.Clear();
}
