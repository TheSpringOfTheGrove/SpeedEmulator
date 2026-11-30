using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestIcbcCorporatePrinting(List<Entry> catalog, bool renderPdfs = false)
    {
        var entries = catalog.Where(entry => entry.Bank.Name == "工行对公").ToArray();
        if (entries.Length == 0) throw new Exception("没有工行对公模板");
        var resolve = Bridge.GetMethod("ResolveBankUserStampCode", Static)!;
        var codeCases = new[] { "", "254", "A12B34C56026", "COMPLETECODE123456789" };
        foreach (var entry in entries)
        foreach (var configured in codeCases)
        {
            var context = Context(entry, BindingRow(1));
            context.BankUser.ChapterCode = configured;
            var before = JsonSerializer.Serialize(context.BankUser);
            var code = (string)resolve.Invoke(null, [context, context.BankUser, new Dictionary<string, object?>()])!;
            if (configured.Length >= 12) Equal(configured, code, "完整印章编码原样使用");
            else RequireIcbcStamp(code, configured.Length == 3 ? configured : "024");
            foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
            {
                var core = System.Reflection.Assembly.LoadFrom(Path.Combine(Root, "VendorRuntime", "Zhencheng", "caiwu-core.dll"));
                var type = Bridge.GetNestedType(exporter, System.Reflection.BindingFlags.NonPublic)!;
                var instance = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
                type.GetField("bankUserType", Instance)!.SetValue(instance, core.GetType("caiwu_core.entity.BankUser")!);
                var target = type.GetMethod(exporter == "VendorBridge" ? "CreateVendorBankUser" : "CreateBankUser", Instance)!.Invoke(instance, [context])!;
                var printedCode = Value(target, "StampCode");
                if (configured.Length >= 12) Equal(configured, printedCode, exporter + "完整编码原样转换");
                else RequireIcbcStamp(printedCode, configured.Length == 3 ? configured : "024");
            }
            Equal(before, JsonSerializer.Serialize(context.BankUser), "不能改写用户配置");
        }
        Console.WriteLine($"PASS ICBC corporate stamp resolution: {entries.Length} templates, blank/3/full/long");

        var conversions = 0;
        foreach (var entry in entries)
        foreach (var custom in new[] { false, true })
        foreach (var imported in new[] { false, true })
        foreach (var value in new[] { "网银互联", "" })
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var bank = custom ? WithCustomBinding(entry.Bank, "业务产品种类") : entry.Bank;
            var row = BindingRow(1, imported);
            row.ProductCode = "旧产品代码勿借";
            PutColumn(bank, row, "业务产品种类", value);
            var context = Context(new Entry(bank, entry.Template), row);
            var before = JsonSerializer.Serialize(row);
            var target = Convert(context, exporter)[0]!;
            Equal(value, Value(target, nameof(FlowRecord.ProductCode)), "工行对公模板实际读取的业务产品种类");
            Equal(row.ProductBrief, Value(target, nameof(FlowRecord.ProductBrief)), "业务种类不得覆盖摘要");
            Equal(before, JsonSerializer.Serialize(row), "打印转换不得改原始流水");
            conversions++;
        }
        foreach (var entry in catalog.GroupBy(entry => entry.Bank.Name).Select(group => group.First()).Where(entry => entry.Bank.Name != "工行对公"))
        {
            var context = Context(entry, BindingRow(1));
            context.BankUser.ChapterCode = "254";
            var code = (string)resolve.Invoke(null, [context, context.BankUser, new Dictionary<string, object?>()])!;
            var personalElectronic = entry.Bank.Name == "工行" && entry.Template.Name.Contains("个人") && entry.Template.Name.Contains("电子版");
            Equal(personalElectronic ? "" : "254", code, entry.Bank.Name + "印章编码处理不应改变");
            if ((bool)Bridge.GetMethod("IsIcbcCorporatePrintContext", Static)!.Invoke(null, [context])!)
                throw new Exception(entry.Bank.Name + "不应启用工行对公修正");
        }
        Console.WriteLine($"PASS ICBC corporate business column: {conversions} conversions; custom/imported/blanks, other 33 banks unchanged");
        if (!renderPdfs) return;

        var folder = Path.Combine(Root, "tmp", "pdfs", "icbc-corporate-print-20261130");
        Directory.CreateDirectory(folder);
        var report = new List<object>();
        // Verify the paper layouts with editable stamp-code text. Image-only
        // electronic seals have no such text region; conversions remain checked.
        foreach (var entry in entries.Where(entry => entry.Template.Name.Contains("纸质版", StringComparison.Ordinal)))
        foreach (var configured in codeCases)
        {
            var rows = Enumerable.Range(1, 72).Select(index =>
            {
                var row = BindingRow(index, imported: index % 2 == 0);
                row.AccountTime = new DateTime(2026, index <= 36 ? 3 : 4, 21, 10, 0, 0).AddMinutes(index);
                PutColumn(entry.Bank, row, "业务产品种类", index % 3 == 0 ? "" : index % 2 == 0 ? "网银互联" : "汇划发报");
                row.ProductCode = "错误代码不能打印";
                row.TradeExplain = "记账测试";
                return row;
            }).ToArray();
            var first = Context(entry, rows[0]);
            first.BankUser.ChapterCode = configured;
            first.BankUser.ChapterBranch = "测试支行";
            first.BankUser.ShouldPrintSeal = true;
            first.BankUser.EndDate = new DateTime(2026, 4, 30);
            var context = new PrintRenderContext { Bank = entry.Bank, Template = entry.Template, BankUser = first.BankUser, Records = rows };
            var before = JsonSerializer.Serialize(new { context.BankUser, context.Records });
            var label = configured.Length == 0 ? "blank" : configured.Length == 3 ? "suffix" : configured.Length == 12 ? "full" : "long";
            var path = Path.Combine(folder, entry.Template.Name + "-" + label + ".pdf");
            var previous = Console.Out;
            try
            {
                Directory.SetCurrentDirectory(Path.Combine(Root, "VendorRuntime", "Zhencheng"));
                Console.SetOut(TextWriter.Null);
                new ZhenchengPrintBridgeService().ExportAsync(context, path).GetAwaiter().GetResult();
            }
            finally { Console.SetOut(previous); Directory.SetCurrentDirectory(Root); }
            Equal(before, JsonSerializer.Serialize(new { context.BankUser, context.Records }), "PDF导出不改用户和流水");
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
            if (pdf.NumberOfPages < 4) throw new Exception("必须覆盖同月多页和跨月印章");
            var pageCodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var page in pdf.GetPages())
            {
                var text = Regex.Replace(RemoveInvisiblePrintCharacters(page.Text), @"\s+", "");
                var showsBusinessType = text.Contains("业务产品种类") || text.Contains("产品业务种类");
                if (showsBusinessType && (!text.Contains("网银互联") || !text.Contains("汇划发报"))) throw new Exception(entry.Template.Name + "/" + label + ": PDF业务产品种类缺失");
                if (text.Contains("错误代码不能打印")) throw new Exception("仍在使用旧产品代码");
                if (configured.Length >= 12)
                {
                    if (!text.Contains(configured, StringComparison.Ordinal)) throw new Exception(entry.Template.Name + "/" + label + ": PDF未完整显示指定编码");
                }
                else
                {
                    var matches = Regex.Matches(text, @"[A-Z0-9]{9}[0-9]{3}").Cast<Match>()
                        .Select(match => match.Value).Where(value => value.Any(char.IsAsciiLetterUpper)).ToArray();
                    if (!matches.Any()) throw new Exception(entry.Template.Name + "/" + label + ": PDF印章编码未找到");
                    foreach (var code in matches) RequireIcbcStamp(code, configured.Length == 3 ? configured : "024");
                    if (matches.Length != 1 || !pageCodes.Add(matches[0]))
                        throw new Exception(entry.Template.Name + "/" + label + ": 印章随机编码必须每页不同");
                }
            }
            report.Add(new { Template = entry.Template.Name, Case = label, ConfiguredCode = configured, Pages = pdf.NumberOfPages, PageCodes = pageCodes.ToArray(), Path = path });
            Console.WriteLine($"PASS PDF {entry.Template.Name}/{label}: {pdf.NumberOfPages} pages, stamp and business column verified");
        }
        File.WriteAllText(Path.Combine(folder, "report.json"), JsonSerializer.Serialize(report, Json));
    }

    private static void RequireIcbcStamp(string code, string suffix)
    {
        if (code.Length != 12 || !code.EndsWith(suffix, StringComparison.Ordinal)
            || code[..9].Count(char.IsAsciiLetterUpper) != 3 || code[..9].Count(char.IsAsciiDigit) != 6)
            throw new Exception("印章编码不符合预期: " + code);
    }
}
