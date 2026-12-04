using System.Text.RegularExpressions;
using System.Windows;
using ICSharpCode.AvalonEdit;

namespace MDReadEdit;

internal sealed class MarkdownEditorCommands
{
    private static readonly Regex MarkdownListMarkerPattern = new("^(?<indent>[ \\t]*)(?<marker>[-+*]|\\d+[.)])\\s+(?<task>\\[[ xX]\\]\\s+)?", RegexOptions.Compiled);
    private static readonly Regex MarkdownQuotePrefixPattern = new("^(?<prefix>[ \\t]*(?:>\\s*)+)", RegexOptions.Compiled);
    private readonly TextEditor editor;
    private readonly Window owner;
    private readonly Func<bool> isDark;

    internal MarkdownEditorCommands(TextEditor editor, Window owner, Func<bool> isDark)
    {
        this.editor = editor;
        this.owner = owner;
        this.isDark = isDark;
    }

    internal bool ContinueBlock()
    {
        if (editor.SelectionLength > 0)
            return false;

        var document = editor.Document;
        var caret = editor.CaretOffset;
        var line = document.GetLineByOffset(caret);
        var lineText = document.GetText(line);
        var caretInLine = caret - line.Offset;
        var textBeforeCaret = lineText[..caretInLine];
        var textAfterCaret = lineText[caretInLine..];
        var listMarker = MarkdownListMarkerPattern.Match(lineText);

        if (listMarker.Success && textBeforeCaret.StartsWith(listMarker.Value, StringComparison.Ordinal))
        {
            var itemTextBeforeCaret = textBeforeCaret[listMarker.Length..];
            if (string.IsNullOrWhiteSpace(itemTextBeforeCaret) && string.IsNullOrWhiteSpace(textAfterCaret))
            {
                document.Remove(line.Offset, listMarker.Length);
                editor.CaretOffset = line.Offset;
                return true;
            }

            var marker = listMarker.Groups["marker"].Value;
            var nextMarker = marker;
            if (char.IsDigit(marker[0]))
            {
                var numberText = Regex.Match(marker, "\\d+").Value;
                if (int.TryParse(numberText, out var number))
                    nextMarker = marker.Replace(numberText, (number + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
            }

            if (listMarker.Groups["task"].Success)
                nextMarker += " [ ]";

            var prefix = listMarker.Groups["indent"].Value + nextMarker + " ";
            var insertion = Environment.NewLine + prefix;
            document.Insert(caret, insertion);
            editor.CaretOffset = caret + insertion.Length;
            return true;
        }

        var quotePrefix = MarkdownQuotePrefixPattern.Match(lineText);
        if (quotePrefix.Success && textBeforeCaret.StartsWith(quotePrefix.Value, StringComparison.Ordinal))
        {
            var quoteTextBeforeCaret = textBeforeCaret[quotePrefix.Length..];
            if (string.IsNullOrWhiteSpace(quoteTextBeforeCaret) && string.IsNullOrWhiteSpace(textAfterCaret))
            {
                document.Remove(line.Offset, quotePrefix.Length);
                editor.CaretOffset = line.Offset;
                return true;
            }

            var insertion = Environment.NewLine + quotePrefix.Value;
            document.Insert(caret, insertion);
            editor.CaretOffset = caret + insertion.Length;
            return true;
        }

        return false;
    }

    internal void Apply(string format)
    {
        switch (format)
        {
            case "h1": ApplyHeading(1); break;
            case "h2": ApplyHeading(2); break;
            case "h3": ApplyHeading(3); break;
            case "bold": WrapSelection("**", "**", "fetter Text"); break;
            case "italic": WrapSelection("*", "*", "kursiver Text"); break;
            case "strike": WrapSelection("~~", "~~", "durchgestrichener Text"); break;
            case "link": InsertLink(); break;
            case "image": InsertImage(); break;
            case "quote": PrefixLines("> "); break;
            case "bullet": PrefixLines("- ", toggleWhenAllMatch: true); break;
            case "numbered": PrefixNumberedLines(); break;
            case "task": PrefixLines("- [ ] ", toggleWhenAllMatch: true); break;
            case "inlineCode": WrapSelection("`", "`", "Code"); break;
            case "code": InsertCodeBlock(); break;
            case "table": InsertTable(); break;
            case "rule": InsertHorizontalRule(); break;
        }
    }

    internal void WrapSelection(string prefix, string suffix, string placeholder)
    {
        var start = editor.SelectionStart;
        var selected = editor.SelectedText;
        var content = selected.Length == 0 ? placeholder : selected;
        var replacement = prefix + content + suffix;
        editor.Select(start, editor.SelectionLength);
        editor.SelectedText = replacement;
        var contentStart = start + prefix.Length;
        editor.Select(contentStart, content.Length);
        editor.Focus();
    }

    internal void InsertLink()
    {
        var start = editor.SelectionStart;
        var selected = editor.SelectedText;
        var label = selected.Length == 0 ? "Linktext" : selected;
        var url = "https://example.com";
        var replacement = $"[{label}]({url})";
        editor.Select(start, editor.SelectionLength);
        editor.SelectedText = replacement;
        var urlStart = start + label.Length + 3;
        editor.Select(urlStart, url.Length);
        editor.Focus();
    }

    private void InsertImage()
    {
        var start = editor.SelectionStart;
        var alt = editor.SelectedText.Length == 0 ? "Alternativtext" : editor.SelectedText;
        var path = "bilder/bild.png";
        var replacement = $"![{alt}]({path})";
        editor.Select(start, editor.SelectionLength);
        editor.SelectedText = replacement;
        editor.Select(start + 2, alt.Length);
        editor.Focus();
    }

    internal void InsertCodeBlock()
    {
        var start = editor.SelectionStart;
        var selected = editor.SelectedText;
        var newline = Environment.NewLine;
        var content = selected.Length == 0 ? string.Empty : selected;
        var replacement = $"```{newline}{content}{newline}```";
        editor.Select(start, editor.SelectionLength);
        editor.SelectedText = replacement;
        var contentStart = start + 3 + newline.Length;
        editor.Select(contentStart, content.Length);
        editor.Focus();
    }

    private void InsertTable()
    {
        var dialog = new TableDialog { Owner = owner, IsDarkTheme = isDark() };
        if (dialog.ShowDialog() != true)
            return;

        var start = editor.SelectionStart;
        var selectionLength = editor.SelectionLength;
        var text = editor.Text;
        var end = start + selectionLength;
        var prefix = start == 0 || text[..start].EndsWith("\n\n", StringComparison.Ordinal)
            ? string.Empty
            : text[..start].EndsWith('\n') ? "\n" : "\n\n";
        var suffix = end == text.Length || text[end..].StartsWith("\n\n", StringComparison.Ordinal)
            ? string.Empty
            : text[end..].StartsWith('\n') ? "\n" : "\n\n";
        var headers = Enumerable.Range(1, dialog.ColumnCount).Select(index => $"Spalte {index}");
        var separator = Enumerable.Repeat("---", dialog.ColumnCount);
        var data = Enumerable.Range(1, dialog.RowCount)
            .Select(_ => string.Join(" | ", Enumerable.Repeat("Inhalt", dialog.ColumnCount)));
        var table = $"| {string.Join(" | ", headers)} |\n| {string.Join(" | ", separator)} |\n" +
                    string.Join("\n", data.Select(row => $"| {row} |"));

        editor.Select(start, selectionLength);
        editor.SelectedText = prefix + table + suffix;
        var headerStart = start + prefix.Length + 2;
        editor.Select(headerStart, "Spalte 1".Length);
        editor.Focus();
    }

    private void InsertHorizontalRule()
    {
        var start = editor.SelectionStart;
        var selectedLength = editor.SelectionLength;
        var text = editor.Text;
        var prefix = start > 0 && text[start - 1] != '\n' ? Environment.NewLine : string.Empty;
        var suffix = start + selectedLength < text.Length && text[start + selectedLength] != '\n' ? Environment.NewLine : string.Empty;
        var insertion = $"{prefix}---{suffix}";
        editor.Select(start, selectedLength);
        editor.SelectedText = insertion;
        editor.Select(start + insertion.Length, 0);
        editor.Focus();
    }

    private void ApplyHeading(int level)
    {
        TransformSelectedLines(line =>
        {
            var indentLength = line.Length - line.TrimStart().Length;
            var indent = line[..indentLength];
            var content = line[indentLength..].TrimEnd('\r');
            content = Regex.Replace(content, "^#{1,6}\\s*", string.Empty);
            var carriageReturn = line.EndsWith('\r') ? "\r" : string.Empty;
            return $"{indent}{new string('#', level)} {content}{carriageReturn}";
        });
    }

    private void PrefixLines(string prefix, bool toggleWhenAllMatch = false)
    {
        TransformSelectedLines(line =>
        {
            var indentLength = line.Length - line.TrimStart().Length;
            var indent = line[..indentLength];
            var body = line[indentLength..];
            return $"{indent}{prefix}{body}";
        }, toggleWhenAllMatch ? prefix : null);
    }

    private void PrefixNumberedLines()
    {
        var number = 1;
        TransformSelectedLines(line =>
        {
            var indentLength = line.Length - line.TrimStart().Length;
            var indent = line[..indentLength];
            var body = line[indentLength..];
            return $"{indent}{number++}. {body}";
        });
    }

    private void TransformSelectedLines(Func<string, string> transform, string? togglePrefix = null)
    {
        var text = editor.Text;
        var selectionStart = editor.SelectionStart;
        var selectionEnd = selectionStart + editor.SelectionLength;
        var hadSelection = editor.SelectionLength > 0;
        var lineStart = selectionStart == 0 ? 0 : text.LastIndexOf('\n', selectionStart - 1) + 1;
        var endProbe = selectionEnd > lineStart ? selectionEnd - 1 : selectionEnd;
        var lineEnd = text.IndexOf('\n', Math.Min(endProbe, text.Length));
        if (lineEnd < 0)
            lineEnd = text.Length;

        var segment = text[lineStart..lineEnd];
        var lines = segment.Split('\n');
        var meaningfulLines = lines.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        var allMatch = togglePrefix is not null && meaningfulLines.Length > 0 && meaningfulLines.All(line =>
        {
            var body = line.TrimStart();
            return body.StartsWith(togglePrefix, StringComparison.Ordinal);
        });

        var updated = string.Join("\n", lines.Select(line =>
        {
            if (allMatch && togglePrefix is not null)
            {
                var indentLength = line.Length - line.TrimStart().Length;
                var indent = line[..indentLength];
                var body = line[indentLength..];
                return indent + body[togglePrefix.Length..];
            }

            return transform(line);
        }));

        editor.Select(lineStart, lineEnd - lineStart);
        editor.SelectedText = updated;
        if (!hadSelection)
        {
            var caret = Math.Min(lineStart + updated.Length, editor.Text.Length);
            editor.Select(caret, 0);
        }
        else
        {
            editor.Select(lineStart, updated.Length);
        }

        editor.Focus();
    }


}
