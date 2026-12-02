namespace MDReadEdit;

internal sealed record ReaderPalette(
        string ColorScheme, string Page, string Surface, string Text, string Muted, string Accent, string Link,
        string Border, string InlineCodeBackground, string InlineCodeText, string CodeText,
        string JsonString, string JsonNumber, string JsonBoolean, string JsonLiteral);

internal static class ReaderPageRenderer
{
    internal static string Build(string body, ReaderPalette palette)
    {
        var html = $$"""
            <!doctype html>
            <html lang="de">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src data: https: http:; style-src 'unsafe-inline'; font-src 'none'; base-uri 'none'; form-action 'none'">
              <style>
                :root {
                  color-scheme: {{palette.ColorScheme}};
                  --page: {{palette.Page}}; --surface: {{palette.Surface}}; --ink: {{palette.Text}};
                  --muted: {{palette.Muted}}; --accent: {{palette.Accent}}; --link: {{palette.Link}};
                  --line: {{palette.Border}}; --inline-code: {{palette.InlineCodeBackground}};
                  --inline-code-text: {{palette.InlineCodeText}}; --code-text: {{palette.CodeText}};
                  --json-string: {{palette.JsonString}}; --json-number: {{palette.JsonNumber}};
                  --json-boolean: {{palette.JsonBoolean}}; --json-literal: {{palette.JsonLiteral}};
                }
                * { box-sizing: border-box; }
                body { margin: 0; background: var(--page); color: var(--ink); font: 16px/1.6 -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif; }
                main { max-width: 1012px; margin: 16px auto; padding: 32px 40px 48px; border: 1px solid var(--line); border-radius: 6px; background: var(--page); overflow-wrap: anywhere; }
                h1, h2, h3, h4 { color: var(--ink); line-height: 1.25; letter-spacing: -.02em; margin: 1.5em 0 .6em; }
                h1 { font-size: 2em; margin-top: .15em; padding-bottom: .38em; border-bottom: 1px solid var(--line); }
                h2 { font-size: 1.5em; padding-bottom: .3em; border-bottom: 1px solid var(--line); }
                h3 { font-size: 1.25em; }
                p { margin: 0 0 16px; }
                p[align="center"], h1[align="center"], div[align="center"] { text-align: center; }
                a { color: var(--link); text-decoration-thickness: 1px; text-underline-offset: 3px; }
                blockquote { margin: 1.4em 0; padding: .25em 1.2em; border-left: 3px solid var(--line); color: var(--muted); }
                ul, ol { padding-left: 1.5em; }
                li { padding-left: .25em; margin: .25em 0; }
                ul.contains-task-list { padding-left: .1em; }
                li.task-list-item { list-style: none; margin-left: 0; }
                li.task-list-item input[type="checkbox"] { margin: 0 .55em 0 0; accent-color: var(--link); vertical-align: -1px; }
                code { padding: .12em .38em; border-radius: 6px; background: var(--inline-code); color: var(--inline-code-text); font: .9em "Cascadia Code", Consolas, monospace; }
                pre { overflow: auto; padding: 16px; border: 1px solid var(--line); border-radius: 6px; background: var(--surface); color: var(--code-text); line-height: 1.5; }
                pre code { padding: 0; background: transparent; color: inherit; }
                table { width: 100%; border-collapse: collapse; margin: 1.2em 0; }
                th, td { padding: .55em .7em; border: 1px solid var(--line); text-align: left; }
                th { background: var(--surface); }
                hr { border: 0; border-top: 1px solid var(--line); margin: 2em 0; }
                img { max-width: 100%; border-radius: 6px; }
                .json-heading { margin: 0 0 32px; padding: 0 0 20px; border-bottom: 1px solid var(--line); }
                .json-heading .json-eyebrow { color: var(--muted); font-size: .75em; font-weight: 650; letter-spacing: .06em; text-transform: uppercase; }
                .json-heading h1 { margin: 8px 0 0; padding: 0; border: 0; font-size: 1.8em; line-height: 1.3; }
                .json-heading p { margin: 10px 0 0; color: var(--muted); }
                .json-tree { max-width: 860px; }
                .json-content, .json-section-body { display: grid; gap: 20px; }
                .json-section { border-left: 2px solid var(--line); padding-left: 20px; min-width: 0; }
                .json-section > summary { cursor: pointer; color: var(--accent); padding: 4px 0 8px; border-bottom: 1px solid var(--line); }
                .json-section-title { color: var(--ink); font-size: 1.2em; font-weight: 700; overflow-wrap: anywhere; }
                .json-meta { color: var(--muted); font-size: .75em; font-weight: 400; margin-left: .75em; white-space: nowrap; }
                .json-section-body { padding: 18px 0 4px; }
                .json-field { min-width: 0; }
                .json-field-key { color: var(--ink); font-size: .95em; font-weight: 650; margin-bottom: 6px; overflow-wrap: anywhere; }
                .json-value, .json-list-items li > span { overflow-wrap: anywhere; white-space: pre-wrap; line-height: 1.7; }
                .json-list-items { padding-left: 1.8em; margin: 12px 0 4px; }
                .json-list-items li { padding-left: .35em; margin: .55em 0; line-height: 1.7; }
                .json-list-items li::marker { color: var(--muted); }
                .json-string { color: var(--ink); }
                .json-number { color: var(--json-number); font-weight: 650; }
                .json-boolean { color: var(--json-boolean); font-weight: 650; }
                .json-null { color: var(--muted); font-style: italic; }
                .json-source { margin-top: 18px; border-top: 1px solid var(--line); padding-top: 14px; }
                .json-source > summary { color: var(--muted); cursor: pointer; font-weight: 650; }
                .json-code-key { color: var(--accent); }
                .json-code-string { color: var(--json-string); }
                .json-code-number { color: var(--json-number); }
                .json-code-literal { color: var(--json-literal); }
                .json-error { color: #f85149 !important; font-weight: 600; }
                @media (max-width: 700px) { body { font-size: 14px; } main { margin: 8px; padding: 24px 18px 36px; } h1 { font-size: 1.8em; } }
              </style>
            </head>
            <body><main>{{body}}</main></body>
            </html>
            """;
        return html;
    }

}
