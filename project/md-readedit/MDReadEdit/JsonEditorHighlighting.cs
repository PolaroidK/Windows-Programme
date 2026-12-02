using System.IO;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace MDReadEdit;

internal static class JsonEditorHighlighting
{
    internal static IHighlightingDefinition Create(bool dark)
    {
        var key = dark ? "#9FC6F0" : "#235789";
        var text = dark ? "#F5EAD8" : "#273448";
        var number = dark ? "#E7AE62" : "#87500D";
        var literal = dark ? "#D9B6DD" : "#79518E";
        var xml = $$"""
            <SyntaxDefinition name="JSON" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
              <Color name="Key" foreground="{{key}}" />
              <Color name="String" foreground="{{text}}" />
              <Color name="Number" foreground="{{number}}" />
              <Color name="Literal" foreground="{{literal}}" />
              <RuleSet>
                <Rule color="Key">"(\\.|[^"\\])*"(?=\s*:)</Rule>
                <Rule color="String">"(\\.|[^"\\])*"</Rule>
                <Rule color="Number">(?&lt;![\w.])-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?</Rule>
                <Rule color="Literal">\b(?:true|false|null)\b</Rule>
              </RuleSet>
            </SyntaxDefinition>
            """;
        using var reader = XmlReader.Create(new StringReader(xml));
        return HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }
}
