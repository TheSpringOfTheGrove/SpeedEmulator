using System.Collections;
using System.IO;
using System.Text.Json;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestAlipayPersonalStatementFields(List<Entry> catalog)
    {
        var entry = catalog.Single(item =>
            item.Bank.Name == "支付宝"
            && item.Template.Name == "支付宝个人版");

        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        foreach (var (remark, channel) in new[]
                 {
                     ("备注正确值", "资金渠道正确值"),
                     (string.Empty, string.Empty)
                 })
        {
            var row = new FlowRecord
            {
                Id = 1,
                Index = 1,
                BankUserId = 990200,
                AccountTime = new DateTime(2026, 8, 15, 16, 12, 44),
                TradeMoney = -79,
                Balance = 1200,
                Remark = remark,
                TradeChannel = channel,
                ProductBrief = "不得打印的商品摘要",
                ProductName = "不得打印的商品名称",
                CashCheck = "不得打印的付款方式",
                TradeExplain = "不得打印的交易说明"
            };
            row.ExtraFields["商品说明"] = "不得沿用的旧商品说明";
            row.ExtraFields["收/付款方式"] = "不得沿用的旧付款方式";

            var before = JsonSerializer.Serialize(row);
            var target = ((IList)Convert(Context(entry, row), exporter))[0]!;
            var label = entry.Template.Name + "/" + exporter;

            Equal(remark, Value(target, nameof(FlowRecord.ProductBrief)), label + "/商品说明必须取备注");
            Equal(remark, Value(target, nameof(FlowRecord.ProductName)), label + "/商品名称桥接必须同步备注");
            Equal(remark, Value(target, nameof(FlowRecord.Remark)), label + "/原生模板读取的备注必须保持精确值");
            Equal(channel, Value(target, nameof(FlowRecord.TradeChannel)), label + "/收付款方式必须取资金渠道");
            Equal(channel, Value(target, nameof(FlowRecord.CashCheck)), label + "/付款方式桥接必须同步资金渠道");
            Equal(before, JsonSerializer.Serialize(row), label + "/打印不得修改原流水");
        }

        // 作用域保护：非支付宝银行不能进入支付宝字段覆盖逻辑。
        var otherBank = new Bank
        {
            Id = 990299,
            Name = "测试其他银行",
            Type = BankTypes.Personal
        };
        var otherRow = new FlowRecord
        {
            Remark = "其他银行备注",
            ProductBrief = "其他银行商品说明",
            TradeChannel = "其他银行资金渠道",
            CashCheck = "其他银行付款方式"
        };
        var otherTarget = Convert(Context(new Entry(otherBank, entry.Template), otherRow), "VendorBridge")[0]!;
        Equal("其他银行商品说明", Value(otherTarget, nameof(FlowRecord.ProductBrief)), "支付宝补丁不能影响其他银行商品说明");

        // 实际 PDF 回归：备注为空而旧商品摘要有值时，商品说明必须保持空白。
        var blankRemarkRow = new FlowRecord
        {
            Id = 1,
            Index = 1,
            BankUserId = 990200,
            AccountTime = new DateTime(2025, 8, 15, 14, 29, 22),
            TradeMoney = 1070,
            Balance = 1070,
            Remark = string.Empty,
            ProductBrief = "收钱码收款",
            ProductName = "收钱码收款",
            TradeChannel = string.Empty,
            CashCheck = "转账",
            OppositeUsername = "测试对方",
            SerialNum = "2025081523000848"
        };
        var pdfPath = Path.Combine(Output, "alipay-blank-remark.pdf");
        new ZhenchengPrintBridgeService()
            .ExportAsync(Context(entry, blankRemarkRow), pdfPath)
            .GetAwaiter()
            .GetResult();
        using (var pdf = UglyToad.PdfPig.PdfDocument.Open(pdfPath))
        {
            var text = string.Join("\n", pdf.GetPages().Select(page => page.Text));
            if (text.Contains("收钱码收款", StringComparison.Ordinal)
                || text.Contains("转账", StringComparison.Ordinal))
            {
                throw new Exception("支付宝实际 PDF 仍从旧商品摘要或付款方式兜底");
            }
        }

        Console.WriteLine("PASS 支付宝个人版：商品说明精确取备注，收/付款方式精确取资金渠道，空值不兜底。");
    }

    private static void TestAlipayPdfImport(List<Entry> catalog, string[] args)
    {
        var optionIndex = Array.IndexOf(args, "--alipay-pdf-import");
        if (optionIndex < 0 || optionIndex + 1 >= args.Length || !File.Exists(args[optionIndex + 1]))
        {
            throw new Exception("--alipay-pdf-import 后必须提供支付宝 PDF 路径");
        }

        var path = Path.GetFullPath(args[optionIndex + 1]);
        var entry = catalog.Single(item =>
            item.Bank.Name == "支付宝"
            && item.Template.Name == "支付宝个人版");
        var user = BankUser.CreateDraft(entry.Bank);
        user.Id = 990200;
        var result = new PdfImportService()
            .ImportBankUserAndFlowRecordsAsync(path, entry.Bank, user)
            .GetAwaiter()
            .GetResult();
        if (result.HasBlockingErrors || result.FlowRecords.Count == 0)
        {
            throw new Exception("支付宝 PDF 未成功导入流水：" + result.Summary);
        }

        var productRows = result.FlowRecords
            .Where(row => !string.IsNullOrWhiteSpace(row.ProductBrief))
            .ToArray();
        if (productRows.Length == 0)
        {
            throw new Exception("支付宝 PDF 未识别到商品说明");
        }

        foreach (var row in productRows)
        {
            Equal(row.ProductBrief, row.Remark, "支付宝 PDF 商品说明同步备注");
            Equal(row.ProductBrief, row.ExtraFields.GetValueOrDefault("商品说明") ?? string.Empty, "支付宝 PDF 原商品说明字段");
            Equal(row.ProductBrief, row.ExtraFields.GetValueOrDefault("备注") ?? string.Empty, "支付宝 PDF 备注扩展字段");
        }

        var sample = productRows.First(row => row.ProductBrief.Length <= 12);
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var target = ((IList)Convert(Context(entry, sample), exporter))[0]!;
            Equal(sample.ProductBrief, Value(target, nameof(FlowRecord.ProductBrief)), "支付宝 PDF 商品说明打印/" + exporter);
            Equal(sample.ProductBrief, Value(target, nameof(FlowRecord.Remark)), "支付宝 PDF 备注打印/" + exporter);
        }

        var pdfPath = Path.Combine(Output, "alipay-imported-product-description.pdf");
        new ZhenchengPrintBridgeService()
            .ExportAsync(Context(entry, sample), pdfPath)
            .GetAwaiter()
            .GetResult();
        using (var pdf = UglyToad.PdfPig.PdfDocument.Open(pdfPath))
        {
            var text = string.Join("\n", pdf.GetPages().Select(page => page.Text));
            if (!text.Contains(sample.ProductBrief, StringComparison.Ordinal))
            {
                throw new Exception("支付宝 PDF 导入后的商品说明未显示在打印 PDF");
            }
        }

        Console.WriteLine($"PASS 支付宝 PDF：{result.PageCount} 页 / {result.FlowRecords.Count} 条流水，商品说明同步备注并显示在打印模板。");
    }
}
