using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using static SpeedEmulator.Services.NativePrintDocumentAdapter;

namespace SpeedEmulator.Services;

/// <summary>让工行对公原生印章读取已解析的用户编码，保留印章及页面样式。</summary>
internal static class IcbcCorporatePrintDocumentAdapter
{
    internal static object Prepare(object document, string stampCode)
        => NativePrintDocumentAdapter.Prepare(document, container => BindStamp(container, stampCode));

    private static void BindStamp(object container, string stampCode)
    {
        if (Read(container, "Pages") is not IEnumerable pages) return;
        var methods = new Dictionary<Type, MethodInfo?>();
        foreach (var page in pages.Cast<object>())
        foreach (var region in new[] { "Header", "Content", "Footer", "Background", "Foreground" })
        {
            var nodes = Descendants(Read(page, region), methods).ToArray();
            var tableText = nodes.Where(node => node.GetType().FullName == "QuestPDF.Elements.Table.Table")
                .SelectMany(node => Descendants(node, methods)).ToHashSet(ReferenceEqualityComparer.Instance);
            var stampColumns = nodes.Where(node => node.GetType().FullName == "QuestPDF.Elements.Column")
                .Where(node => ReadText(node, methods).Contains("业务专用章", StringComparison.Ordinal)).ToArray();
            foreach (var column in stampColumns)
            {
                // Only the innermost seal column, never a page-level column
                // containing unrelated account/header text or table data.
                if (Descendants(column, methods).Skip(1).Any(child => stampColumns.Contains(child, ReferenceEqualityComparer.Instance))) continue;
                foreach (var block in Descendants(column, methods).Where(node => node.GetType().FullName == "QuestPDF.Elements.Text.TextBlock"))
                {
                    if (tableText.Contains(block)) continue;
                    var text = ReadText(block, methods);
                    if (Regex.IsMatch(text, "^[A-Z0-9]{9}[0-9]{3}$", RegexOptions.CultureInvariant))
                        WriteText(block, stampCode, methods);
                }
            }
        }
    }
}
