using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Ganss.Xss;
using Markdig;

namespace MDReadEdit;

internal sealed class MarkdownDocumentRenderer
{
    private static readonly MarkdownPipeline MarkdownPipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();
    private static readonly HtmlSanitizer HtmlSanitizer = CreateHtmlSanitizer();
    private static readonly Regex ImageTagPattern = new("<img\\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AnchorTagPattern = new("<a\\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SourceAttributePattern = new("(?<prefix>\\bsrc\\s*=\\s*)(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)'|(?<value>[^\\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HrefAttributePattern = new("(?<prefix>\\bhref\\s*=\\s*)(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)'|(?<value>[^\\s>]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex JsonLinkPattern = new(@"(?<!!)\[(?<text>[^\]\r\n]{1,512})\]\((?<target>[^()\s]{1,2048})\)", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private readonly string? filePath;
    private readonly Dictionary<string, Uri> fileLinks;
    private readonly string readerLinkHost;

    internal MarkdownDocumentRenderer(string? filePath, Dictionary<string, Uri> fileLinks, string readerLinkHost)
    {
        this.filePath = filePath;
        this.fileLinks = fileLinks;
        this.readerLinkHost = readerLinkHost;
    }

    internal string Render(string text)
    {
        var rendered = Markdown.ToHtml(text, MarkdownPipeline);
        fileLinks.Clear();
        // Erst lokale Links zu internen Verweisen umformen, damit auch explizite file:-Links erhalten bleiben.
        var safeHtml = HtmlSanitizer.Sanitize(RewriteRelativeLinks(rendered));
        return RewriteRelativeImages(safeHtml);
    }

    internal string RenderJsonText(string text)
    {
        try
        {
            var output = new StringBuilder();
            var position = 0;
            foreach (Match match in JsonLinkPattern.Matches(text))
            {
                output.Append(WebUtility.HtmlEncode(text[position..match.Index]));
                output.Append("<a href=\"").Append(WebUtility.HtmlEncode(match.Groups["target"].Value)).Append("\">")
                    .Append(WebUtility.HtmlEncode(match.Groups["text"].Value)).Append("</a>");
                position = match.Index + match.Length;
            }
            output.Append(WebUtility.HtmlEncode(text[position..]));
            return HtmlSanitizer.Sanitize(RewriteRelativeLinks(output.ToString()));
        }
        catch (RegexMatchTimeoutException)
        {
            return WebUtility.HtmlEncode(text);
        }
    }

    private string RewriteRelativeImages(string html)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return html;

        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (string.IsNullOrWhiteSpace(baseDirectory))
            return html;

        return ImageTagPattern.Replace(html, match => RewriteImageTag(match.Value, baseDirectory));
    }

    internal static string RewriteImageTag(string tag, string baseDirectory)
    {
        var sourceMatch = SourceAttributePattern.Match(tag);
        if (!sourceMatch.Success)
            return tag;

        var source = WebUtility.HtmlDecode(sourceMatch.Groups["value"].Value).Trim();
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) && (uri.Scheme is "http" or "https" or "data"))
            return tag;

        try
        {
            var pathPart = source.Split('?', '#')[0];
            var decodedPath = Uri.UnescapeDataString(pathPart).Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.GetFullPath(Path.IsPathRooted(decodedPath) ? decodedPath : Path.Combine(baseDirectory, decodedPath));
            if (DocumentLinks.IsNetworkPath(fullPath)) return SourceAttributePattern.Replace(tag, "", 1);
            var file = new FileInfo(fullPath);
            if (!file.Exists || file.Length > 12 * 1024 * 1024)
                return tag;

            var mimeType = Path.GetExtension(fullPath).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".bmp" => "image/bmp",
                ".ico" => "image/x-icon",
                ".svg" => "image/svg+xml",
                _ => null
            };
            if (mimeType is null)
                return tag;

            var dataUri = $"data:{mimeType};base64,{Convert.ToBase64String(File.ReadAllBytes(fullPath))}";
            return SourceAttributePattern.Replace(tag, attribute => attribute.Groups["prefix"].Value + "\"" + WebUtility.HtmlEncode(dataUri) + "\"", 1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or UriFormatException or NotSupportedException)
        {
            return tag;
        }
    }

    private string RewriteRelativeLinks(string html)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return html;

        var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (string.IsNullOrWhiteSpace(baseDirectory))
            return html;

        return AnchorTagPattern.Replace(html, match =>
        {
            var hrefMatch = HrefAttributePattern.Match(match.Value);
            if (!hrefMatch.Success)
                return match.Value;

            var href = WebUtility.HtmlDecode(hrefMatch.Groups["value"].Value).Trim();
            if (href.StartsWith('#') || (Uri.TryCreate(href, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https" or "mailto"))
                return match.Value;

            try
            {
                Uri fileUri;
                if (Uri.TryCreate(href, UriKind.Absolute, out absolute))
                {
                    if (!absolute.IsFile) return match.Value;
                    fileUri = absolute;
                }
                else
                {
                    var pathPart = href.Split('?', '#')[0];
                    var decodedPath = Uri.UnescapeDataString(pathPart).Replace('/', Path.DirectorySeparatorChar);
                    var fullPath = Path.GetFullPath(Path.Combine(baseDirectory, decodedPath));
                    fileUri = new Uri(fullPath);
                }
                if (DocumentLinks.IsNetworkPath(fileUri.LocalPath)) return HrefAttributePattern.Replace(match.Value, "", 1);

                var readerUri = $"https://{readerLinkHost}/{Guid.NewGuid():N}";
                fileLinks[readerUri] = fileUri;
                return HrefAttributePattern.Replace(match.Value, attribute => attribute.Groups["prefix"].Value + "\"" + readerUri + "\"", 1);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or UriFormatException or NotSupportedException)
            {
                return match.Value;
            }
        });
    }

    private static HtmlSanitizer CreateHtmlSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Clear();
        sanitizer.AllowedTags.UnionWith(new[]
        {
            "a", "abbr", "b", "blockquote", "br", "code", "del", "div", "em", "h1", "h2", "h3", "h4", "h5", "h6",
            "hr", "i", "img", "input", "li", "ol", "p", "pre", "s", "span", "strong", "sub", "sup", "table", "tbody",
            "td", "th", "thead", "tr", "u", "ul"
        });
        sanitizer.AllowedAttributes.Clear();
        sanitizer.AllowedAttributes.UnionWith(new[] { "align", "alt", "checked", "class", "colspan", "disabled", "height", "href", "rowspan", "src", "start", "title", "type", "width" });
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.UnionWith(new[] { "http", "https", "mailto" });
        sanitizer.UriAttributes.Clear();
        sanitizer.UriAttributes.UnionWith(new[] { "href", "src" });
        sanitizer.AllowedCssProperties.Clear();
        sanitizer.AllowedAtRules.Clear();
        return sanitizer;
    }

}
