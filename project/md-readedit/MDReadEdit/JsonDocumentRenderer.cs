using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MDReadEdit;

internal static class JsonDocumentRenderer
{
    private static readonly Regex JsonTokenPattern = new("(?<string>\"(?:\\\\.|[^\"\\\\])*\")(?<space>\\s*)(?<colon>:)?|(?<number>-?(?:0|[1-9]\\d*)(?:\\.\\d+)?(?:[eE][+-]?\\d+)?)|(?<literal>\\b(?:true|false|null)\\b)", RegexOptions.Compiled);

    internal static string Render(string text, string? currentFilePath, Func<string, string>? formatText = null)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var titleProperty = GetTitleProperty(document.RootElement);
            var title = titleProperty is { } property ? WebUtility.HtmlEncode(property.Value.GetString()) : "JSON-Dokument";
            var titleLabel = titleProperty is { } named ? $"<div class=\"json-eyebrow\" title=\"JSON-Schlüssel: {WebUtility.HtmlEncode(named.Name)}\">{DisplayName(named.Name)}</div>" : "<div class=\"json-eyebrow\">JSON-DOKUMENT</div>";
            return $$"""
                <header class="json-heading">
                  {{titleLabel}}
                  <h1>{{title}}</h1>
                </header>
                <section class="json-tree">{{RenderElement(document.RootElement, null, 0, true, titleProperty?.Name, formatText)}}</section>
                <details class="json-source">
                  <summary>Ursprünglichen JSON-Quelltext anzeigen</summary>
                  <pre><code>{{HighlightJson(text)}}</code></pre>
                </details>
                """;
        }
        catch (JsonException ex)
        {
            var location = ex.LineNumber is long line ? $"Zeile {line + 1}" : "unbekannte Zeile";
            return $$"""
                <header class="json-heading">
                  <div class="json-eyebrow">JSON-DATEI</div>
                  <h1>JSON konnte nicht gelesen werden</h1>
                  <p class="json-error">{{WebUtility.HtmlEncode($"{location}: {ex.Message}")}}</p>
                  <p>Der unveränderte Quelltext ist unten sichtbar und kann im Editor berichtigt werden.</p>
                </header>
                <pre><code>{{HighlightJson(text)}}</code></pre>
                """;
        }
    }

    private static JsonProperty? GetTitleProperty(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        var properties = element.EnumerateObject().ToArray();
        foreach (var key in new[] { "title", "name" })
        {
            var matches = properties.Where(p => p.Name.Equals(key, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || matches[0].Value.ValueKind != JsonValueKind.String) continue;
            var value = matches[0].Value.GetString();
            if (!string.IsNullOrWhiteSpace(value) && value.Length <= 180 && !value.Contains('\n') && !value.Contains('\r')) return matches[0];
        }
        return null;
    }

    private static string DisplayName(string name)
    {
        var label = JsonFieldLabels.Find(name);
        if (label is not null) return WebUtility.HtmlEncode(label);
        if (Regex.IsMatch(name, @"^[^/\\]+\.[A-Za-z0-9]{1,10}$")) return WebUtility.HtmlEncode(name);
        var words = Regex.Replace(name.Replace('_', ' ').Replace('-', ' '), @"(?<=[\p{Ll}\p{Nd}])(?=\p{Lu})", " ").Trim();
        if (words.Length == 0) return WebUtility.HtmlEncode(name.Length == 0 ? "(Leerer Schlüssel)" : name);
        return WebUtility.HtmlEncode(char.ToUpperInvariant(words[0]) + words[1..]);
    }

    private static string RenderElement(JsonElement element, string? key, int depth, bool root = false, string? titleKey = null, Func<string, string>? formatText = null)
    {
        var name = DisplayName(key ?? (root ? "Inhalt" : "Eintrag"));
        var originalKey = key is null ? "" : $" title=\"JSON-Schlüssel: {WebUtility.HtmlEncode(key)}\"";
        if (element.ValueKind == JsonValueKind.Object)
        {
            var properties = element.EnumerateObject().ToArray();
            var itemTitle = !root && key is null ? GetTitleProperty(element) : null;
            var skipKey = root ? titleKey : itemTitle?.Name;
            if (itemTitle is { } named)
            {
                name = WebUtility.HtmlEncode(named.Value.GetString());
                originalKey = $" title=\"JSON-Schlüssel: {WebUtility.HtmlEncode(named.Name)}\"";
            }
            if (itemTitle is null && !root && key is null)
            {
                var versions = properties.Where(p => p.Name.Equals("version", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (versions.Length == 1 && versions[0].Value.ValueKind == JsonValueKind.Number)
                    name = "Version " + WebUtility.HtmlEncode(versions[0].Value.GetRawText());
            }
            var content = new StringBuilder();
            foreach (var property in properties)
            {
                if (skipKey is not null && property.Name == skipKey) continue;
                content.Append(RenderElement(property.Value, property.Name, depth + 1, formatText: formatText));
            }
            if (root)
                return $"<div class=\"json-content\">{content}</div>";
            var open = depth == 1 ? " open" : "";
            return $$"""
                <details class="json-section"{{open}}>
                  <summary{{originalKey}}><span class="json-section-title">{{name}}</span><span class="json-meta">{{properties.Length}} Felder</span></summary>
                  <div class="json-section-body">{{content}}</div>
                </details>
                """;
        }
        if (element.ValueKind == JsonValueKind.Array)
        {
            var items = element.EnumerateArray().ToArray();
            var content = new StringBuilder();
            foreach (var item in items)
            {
                content.Append("<li>");
                content.Append(item.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                    ? RenderElement(item, null, depth + 1, formatText: formatText)
                    : RenderValue(item, formatText));
                content.Append("</li>");
            }
            var title = root ? "Liste" : name;
            var open = depth <= 1 || (depth == 2 && items.All(item => item.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))) ? " open" : "";
            return $$"""
                <details class="json-section json-list"{{open}}>
                  <summary{{originalKey}}><span class="json-section-title">{{title}}</span><span class="json-meta">{{items.Length}} Einträge</span></summary>
                  <ol class="json-list-items">{{content}}</ol>
                </details>
                """;
        }
        var value = RenderValue(element, formatText);
        if (root) return $"<div class=\"json-value\">{value}</div>";
        return $$"""
            <div class="json-field">
              <div class="json-field-key"{{originalKey}}>{{name}}</div>
              <div class="json-value">{{value}}</div>
            </div>
            """;
    }

    private static string RenderValue(JsonElement element, Func<string, string>? formatText)
    {
        var (value, css) = element.ValueKind switch
        {
            JsonValueKind.String => (element.GetString() ?? string.Empty, "json-string"),
            JsonValueKind.Number => (element.GetRawText(), "json-number"),
            JsonValueKind.True => ("true", "json-boolean"),
            JsonValueKind.False => ("false", "json-boolean"),
            _ => ("null", "json-null")
        };
        var content = element.ValueKind == JsonValueKind.String && formatText is not null ? formatText(value) : WebUtility.HtmlEncode(value);
        return $"<span class=\"{css}\">{content}</span>";
    }

    private static string HighlightJson(string source)
    {
        var result = new StringBuilder(source.Length + 128);
        var position = 0;
        foreach (Match match in JsonTokenPattern.Matches(source))
        {
            result.Append(WebUtility.HtmlEncode(source[position..match.Index]));
            if (match.Groups["string"].Success)
            {
                var cssClass = match.Groups["colon"].Success ? "json-code-key" : "json-code-string";
                result.Append("<span class=\"").Append(cssClass).Append("\">")
                    .Append(WebUtility.HtmlEncode(match.Groups["string"].Value)).Append("</span>")
                    .Append(WebUtility.HtmlEncode(match.Groups["space"].Value))
                    .Append(WebUtility.HtmlEncode(match.Groups["colon"].Value));
            }
            else
            {
                var cssClass = match.Groups["number"].Success ? "json-code-number" : "json-code-literal";
                result.Append("<span class=\"").Append(cssClass).Append("\">")
                    .Append(WebUtility.HtmlEncode(match.Value)).Append("</span>");
            }
            position = match.Index + match.Length;
        }
        result.Append(WebUtility.HtmlEncode(source[position..]));
        return result.ToString();
    }
}
