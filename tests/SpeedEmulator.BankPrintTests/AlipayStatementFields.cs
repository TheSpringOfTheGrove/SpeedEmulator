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
}
