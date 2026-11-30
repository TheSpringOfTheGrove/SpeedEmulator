using System.Collections;
using System.Text.Json;
using SpeedEmulator.Models;

internal static partial class Program
{
    private static void TestBocomPersonalPaperFields(List<Entry> catalog)
    {
        var names = new[] { "交通个人纸质版", "交通个人纸质版2" };
        var entries = catalog
            .Where(entry => entry.Bank.Name == "交行" && names.Contains(entry.Template.Name, StringComparer.Ordinal))
            .ToArray();
        if (entries.Length != names.Length)
        {
            throw new Exception($"交行个人纸质模板数量异常：预期 {names.Length}，实际 {entries.Length}");
        }

        foreach (var entry in entries)
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        foreach (var transactionType in new[] { "跨行汇款", string.Empty })
        {
            var row = new FlowRecord
            {
                Id = 1,
                Index = 1,
                BankUserId = 990200,
                AccountTime = new DateTime(2026, 9, 3, 11, 26, 2),
                TradeMoney = -33.40,
                Balance = 8976.32,
                ProductName = transactionType,
                ProductType = "不得兜底的旧产品类型",
                CashCheck = "原交易方式",
                TradeChannel = "原交易渠道"
            };
            var before = JsonSerializer.Serialize(row);
            var target = ((IList)Convert(Context(entry, row), exporter))[0]!;
            var label = entry.Template.Name + "/" + exporter;

            Equal(transactionType, Value(target, nameof(FlowRecord.ProductType)), label + "/交易方式取明细交易类型");
            Equal("原交易方式", Value(target, nameof(FlowRecord.CashCheck)), label + "/不得改写原交易方式");
            Equal("原交易渠道", Value(target, nameof(FlowRecord.TradeChannel)), label + "/不得改写原交易渠道");
            Equal(before, JsonSerializer.Serialize(row), label + "/打印不得修改原流水");
        }

        Console.WriteLine("PASS 交行个人两个纸质模板：交易方式取明细交易类型，空值不兜底。");
    }
}
