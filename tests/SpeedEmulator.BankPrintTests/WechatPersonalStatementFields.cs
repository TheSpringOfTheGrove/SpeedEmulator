using System.Collections;
using System.Reflection;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestWechatPersonalStatementFields(List<Entry> catalog)
    {
        TestWechatMerchantOrderColumnBoundaries();

        var entries = catalog
            .Where(entry => entry.Bank.Name == "微信"
                && entry.Template.Name.Contains("微信", StringComparison.Ordinal)
                && entry.Template.Name.Contains("个人版", StringComparison.Ordinal))
            .ToArray();
        if (entries.Length == 0)
        {
            throw new Exception("缺少微信个人版模板");
        }

        foreach (var entry in entries)
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var row = new FlowRecord
            {
                Id = 1,
                Index = 1,
                BankUserId = 990200,
                AccountTime = new DateTime(2026, 6, 2, 22, 13, 33),
                TradeMoney = -10.10,
                Balance = 90.90,
                ProductName = "商户消费",
                ProductBrief = "支出",
                IncomeAttribute = "支出",
                CashCheck = "零钱",
                SerialNum = "4200010000000001"
            };
            var context = Context(entry, row);
            var target = ((IList)Convert(context, exporter))[0]!;

            Equal("商户消费", Value(target, "ProductType"), entry.Template.Name + "/" + exporter + "/交易类型取明细交易类型");
            Equal("支出", Value(target, "Usage"), entry.Template.Name + "/" + exporter + "/收支其他保持收支方向");
        }

        Console.WriteLine($"PASS 微信个人版交易类型与收支其他分列：{entries.Length} 个模板。");
    }

    private static void TestWechatMerchantOrderColumnBoundaries()
    {
        VerifyWechatMerchantOrderBoundary(
            counterpartyHeaderLeft: 433.92,
            counterpartyHeaderRight: 478.08,
            merchantHeaderLeft: 500.52,
            counterpartyLeft: 436.80,
            counterpartyRight: 472.80,
            merchantLeft: 480.36,
            description: "Microsoft Print to PDF 加宽版");
        VerifyWechatMerchantOrderBoundary(
            counterpartyHeaderLeft: 421.92,
            counterpartyHeaderRight: 466.08,
            merchantHeaderLeft: 488.52,
            counterpartyLeft: 424.80,
            counterpartyRight: 460.80,
            merchantLeft: 468.36,
            description: "原微信版式");
    }

    private static void VerifyWechatMerchantOrderBoundary(
        double counterpartyHeaderLeft,
        double counterpartyHeaderRight,
        double merchantHeaderLeft,
        double counterpartyLeft,
        double counterpartyRight,
        double merchantLeft,
        string description)
    {
        var serviceType = typeof(PdfImportService);
        var wordType = serviceType.GetNestedType("PdfTextWord", BindingFlags.NonPublic)
            ?? throw new Exception("缺少 PdfTextWord 类型");
        var words = (IList)(Activator.CreateInstance(typeof(List<>).MakeGenericType(wordType))
            ?? throw new Exception("无法创建微信坐标词列表"));

        void Add(string text, double left, double right, double top, double bottom)
        {
            words.Add(Activator.CreateInstance(
                wordType,
                new object[] { 1, text, left, right, top, bottom })!);
        }

        Add("交易对方", counterpartyHeaderLeft, counterpartyHeaderRight, 20, 31);
        Add("商户单号", merchantHeaderLeft, merchantHeaderLeft + 44.16, 20, 31);
        Add("24112800075341501820079266", 35, 142, 50, 59);
        Add("2024-11-28 10:53:29", 150, 207, 50, 59);
        Add("商户消费", 215, 255, 50, 59);
        Add("支出", 270, 290, 50, 59);
        Add("工商银行储蓄卡(8059)", 320, 368, 50, 59);
        Add("132.00", 380, 410, 50, 59);
        Add("水果副食", counterpartyLeft, counterpartyRight, 50, 59);
        Add("2411280007534144390666", merchantLeft, merchantLeft + 84, 50, 59);

        var buildRows = serviceType.GetMethod(
            "BuildWechatPositionedRows",
            BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new Exception("缺少微信坐标解析方法");
        var rows = ((IEnumerable)(buildRows.Invoke(null, new object[] { words })
            ?? throw new Exception("微信坐标解析没有返回结果")))
            .Cast<object>()
            .ToArray();
        if (rows.Length != 1)
        {
            throw new Exception($"{description}微信坐标解析行数异常：{rows.Length}");
        }

        var cells = (IReadOnlyDictionary<string, string>)(rows[0].GetType()
            .GetProperty("Cells")!
            .GetValue(rows[0])!);
        Equal("水果副食", cells.GetValueOrDefault("Counterparty"), $"{description}/交易对方不能被切字");
        Equal("2411280007534144390666", cells.GetValueOrDefault("MerchantOrder"), $"{description}/商户单号保持完整");
    }

    private static void TestWechatPdfImport(List<Entry> catalog, string[] args)
    {
        var optionIndex = Array.IndexOf(args, "--wechat-pdf-import");
        if (optionIndex < 0 || optionIndex + 1 >= args.Length)
        {
            throw new Exception("--wechat-pdf-import 后必须提供 PDF 路径");
        }

        var path = args[optionIndex + 1];
        var bank = catalog.First(entry => entry.Bank.Name == "微信").Bank;
        var user = new BankUser
        {
            Id = 990200,
            BankId = bank.Id,
            BankName = bank.Name
        };
        var result = new PdfImportService()
            .ImportFlowRecordsAsync(path, bank, user)
            .GetAwaiter()
            .GetResult();
        if (result.FlowRecords.Count == 0)
        {
            throw new Exception("微信 PDF 没有识别出流水");
        }

        var suspiciousMerchantOrders = result.FlowRecords
            .Where(record => !string.IsNullOrWhiteSpace(record.MerchantName)
                && record.MerchantName.Any(character => character is >= '\u4e00' and <= '\u9fff'))
            .Take(10)
            .Select(record => $"{record.AccountTime:yyyy-MM-dd HH:mm:ss}={record.MerchantName}")
            .ToArray();
        if (suspiciousMerchantOrders.Length > 0)
        {
            throw new Exception($"微信商户单号仍混入交易对方文字：{string.Join("；", suspiciousMerchantOrders)}");
        }

        Console.WriteLine($"PASS 微信 PDF 实际样例导入：{result.FlowRecords.Count} 条流水，商户单号无中文串列，问题 {result.Issues.Count} 条。");
    }
}
