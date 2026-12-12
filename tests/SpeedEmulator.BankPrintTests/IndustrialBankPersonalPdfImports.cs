using System.IO;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestIndustrialBankPersonalPdfImports(List<Entry> catalog)
    {
        var legacyPath = Environment.GetEnvironmentVariable("SPEEDEMULATOR_CIB_PERSONAL_OLD_PDF");
        var detailsPath = Environment.GetEnvironmentVariable("SPEEDEMULATOR_CIB_PERSONAL_NEW_PDF");
        if (string.IsNullOrWhiteSpace(legacyPath) || !File.Exists(legacyPath)
            || string.IsNullOrWhiteSpace(detailsPath) || !File.Exists(detailsPath))
        {
            throw new InvalidOperationException(
                "Set SPEEDEMULATOR_CIB_PERSONAL_OLD_PDF and SPEEDEMULATOR_CIB_PERSONAL_NEW_PDF to the two Industrial Bank personal fixtures.");
        }

        var bank = catalog.First(entry => entry.Bank.Name == "兴业").Bank;
        var service = new PdfImportService();

        var legacy = service.ImportBankUserAndFlowRecordsAsync(
            legacyPath!, bank, BankUser.CreateDraft(bank)).GetAwaiter().GetResult();
        CheckCibImport(!legacy.HasBlockingErrors, "旧版交易流水不得有阻断错误");
        CheckCibImport(legacy.FlowRecords.Count == 448, "旧版交易流水应继续导入 448 条");
        CheckCibImport(legacy.FlowRecords.Count(item => item.IncomeAttribute == "支出") == 62, "旧版支出应为 62 条");
        CheckCibImport(legacy.FlowRecords.Count(item => item.IncomeAttribute == "收入") == 386, "旧版收入应为 386 条");
        CheckCibImport(legacy.User?.AccountName == "赖文强", "旧版户名应保持不变");
        CheckCibImport(legacy.User?.AccountNo == "622908343099741017", "旧版账号应保持不变");

        var details = service.ImportBankUserAndFlowRecordsAsync(
            detailsPath!, bank, BankUser.CreateDraft(bank)).GetAwaiter().GetResult();
        CheckCibImport(!details.HasBlockingErrors, "新版交易明细不得有阻断错误");
        CheckCibImport(details.Issues.Count == 0, "新版交易明细不得产生漏行警告");
        CheckCibImport(details.FlowRecords.Count == 1218, "新版交易明细应导入 1218 条");
        CheckCibImport(details.FlowRecords.Count(item => item.IncomeAttribute == "支出") == 936, "新版支出应为 936 条");
        CheckCibImport(details.FlowRecords.Count(item => item.IncomeAttribute == "收入") == 282, "新版收入应为 282 条");
        CheckCibImport(Math.Abs(details.FlowRecords.Where(item => item.TradeMoney < 0).Sum(item => item.TradeMoney ?? 0d) + 1965980.30d) < 0.01d, "新版支出合计应与 PDF 一致");
        CheckCibImport(Math.Abs(details.FlowRecords.Where(item => item.TradeMoney > 0).Sum(item => item.TradeMoney ?? 0d) - 1938117.38d) < 0.01d, "新版收入合计应与 PDF 一致");
        CheckCibImport(details.User?.AccountName == "胡胜南", "新版户名应识别为胡胜南");
        CheckCibImport(details.User?.AccountNo == "622908373065910114", "新版账户账号应完整识别");
        CheckCibImport(details.User?.Currency == "人民币", "新版币种应识别为人民币");
        CheckCibImport(details.User?["账户类型"] == "活期储蓄存款-现钞", "新版账户类型应完整识别");

        var first = details.FlowRecords.Single(item => item.AccountTime == new DateTime(2026, 12, 10, 1, 57, 50));
        CheckCibImport(first.AccountTime == new DateTime(2026, 12, 10, 1, 57, 50), "新版首笔交易时间不正确");
        CheckCibImport(first.ProductBrief == "个贷还款", "新版首笔摘要不正确");
        CheckCibImport(Math.Abs((first.TradeMoney ?? 0d) + 3308.96d) < 0.001d, "新版首笔金额不正确");
        CheckCibImport(first.TradePlace == "兴业银行潍坊高密支行", "新版首笔交易地点不正确");
        CheckCibImport(string.IsNullOrWhiteSpace(first.OppositeUsername), "新版首笔空对方户名不得被交易地点污染");
        CheckCibImport(first.OppositeAccount == "377050163599003440", "新版首笔对方账号不正确");
        CheckCibImport(first.OppositeBank == "兴业银行潍坊高密支行", "新版首笔对方银行不正确");

        var spacedSign = details.FlowRecords.Single(item => item.AccountTime == new DateTime(2026, 5, 30, 13, 15, 46));
        CheckCibImport(Math.Abs((spacedSign.TradeMoney ?? 0d) + 150000d) < 0.001d, "负号与金额分开的流水不得漏掉");

        var processingCenter = details.FlowRecords.Single(item => item.AccountTime == new DateTime(2026, 12, 1, 13, 42, 36));
        CheckCibImport(processingCenter.TradePlace == "兴业银行长春分行专业处理中心", "专业处理中心交易地点不得截断");
        CheckCibImport(processingCenter.OppositeUsername == "微信支付", "专业处理中心流水对方户名不正确");

        var last = details.FlowRecords.Single(item => item.AccountTime == new DateTime(2026, 1, 1, 8, 48, 18));
        CheckCibImport(last.AccountTime == new DateTime(2026, 1, 1, 8, 48, 18), "新版末笔交易时间不正确");
        CheckCibImport(last.ProductBrief == "快捷支付", "新版末笔摘要不正确");
        CheckCibImport(last.OppositeUsername == "中国移动", "新版末笔对方户名不正确");
        CheckCibImport(last.OppositeAccount == "20884412931794330156", "新版末笔对方账号不正确");

        var unsupportedPath = Environment.GetEnvironmentVariable("SPEEDEMULATOR_CIB_PERSONAL_UNSUPPORTED_PDF");
        if (!string.IsNullOrWhiteSpace(unsupportedPath) && File.Exists(unsupportedPath))
        {
            try
            {
                _ = service.ImportBankUserAndFlowRecordsAsync(
                    unsupportedPath!, bank, BankUser.CreateDraft(bank)).GetAwaiter().GetResult();
                throw new InvalidOperationException("不支持的兴业个人 PDF 格式未被前置拒绝");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("格式不支持", StringComparison.Ordinal))
            {
            }
        }

        Console.WriteLine("PASS Industrial Bank personal PDF imports: legacy 448 rows, details 1218 rows, totals, first/last records, strict signatures");
    }

    private static void CheckCibImport(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
