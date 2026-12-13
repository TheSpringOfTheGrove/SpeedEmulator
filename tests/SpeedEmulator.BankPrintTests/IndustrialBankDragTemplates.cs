using System.IO;
using System.Text.RegularExpressions;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestIndustrialBankDragTemplates(List<Entry> catalog)
    {
        var cibEntries = catalog
            .Where(entry => entry.Bank.Name == "兴业" && entry.Bank.Type == BankTypes.Personal)
            .ToList();
        var dragTemplates = cibEntries
            .Where(entry => entry.Template.Name.StartsWith("兴业个人拖拽版", StringComparison.Ordinal))
            .Select(entry => entry.Template)
            .ToList();
        var bank = cibEntries[0].Bank;

        CheckCibDrag(dragTemplates.Count == 5, "兴业个人应同步 5 个拖拽模板");
        CheckCibDrag(dragTemplates.Count(item => item.Name == "兴业个人拖拽版3") == 1, "拖拽版3 应为 1 个");
        CheckCibDrag(dragTemplates.Count(item => item.Name == "兴业个人拖拽版2") == 2, "拖拽版2 应保留 2 个同名模板");
        CheckCibDrag(dragTemplates.Count(item => item.Name == "兴业个人拖拽版") == 2, "拖拽版应保留 2 个同名模板");
        CheckCibDrag(dragTemplates.Count(item => item.Remark == "最新电子版-倒序") == 3, "倒序电子版备注应为 3 个");
        CheckCibDrag(dragTemplates.Count(item => item.Remark == "电子版15") == 2, "电子版15备注应为 2 个");
        CheckCibDrag(dragTemplates.All(item => item.IsSystem), "5 个拖拽模板都应保持系统模板属性");
        CheckCibDrag(dragTemplates.All(item => item.VendorBankId == 52), "5 个拖拽模板只能绑定兴业个人供应商银行 52");
        CheckCibDrag(dragTemplates.All(item => item.VendorId > 0), "同名拖拽模板必须具有稳定唯一标识");
        CheckCibDrag(dragTemplates.Select(item => item.VendorId).Distinct().Count() == 5, "5 个拖拽模板的唯一标识不得冲突");
        CheckCibDrag(dragTemplates.All(item => item.PageRows == 0), "拖拽模板页行数应保持真诚原值 0");
        CheckCibDrag(dragTemplates.All(item => !string.IsNullOrWhiteSpace(item.PdfData)), "拖拽模板内容必须完整同步");
        CheckCibDrag(cibEntries.Count(entry => !entry.Template.Name.StartsWith("兴业个人拖拽版", StringComparison.Ordinal)) == 30, "现有 30 个非拖拽兴业模板不得变化");

        var visibleColumns = bank.FlowColumns
            .Where(column => column.Show)
            .OrderBy(column => column.Order)
            .ToList();
        var channelColumnIndex = visibleColumns.FindIndex(column => column.Field == nameof(FlowRecord.TradeChannel));
        var placeColumnIndex = visibleColumns.FindIndex(column => column.Field == nameof(FlowRecord.TradePlace));
        CheckCibDrag(channelColumnIndex >= 0, "兴业流水明细应保留交易渠道列");
        CheckCibDrag(placeColumnIndex == channelColumnIndex + 1, "兴业流水明细的交易地点应紧邻交易渠道之后");
        CheckCibDrag(visibleColumns[placeColumnIndex].Name == "交易地点", "兴业流水明细地点列标题不正确");

        var drag3 = dragTemplates.Single(template => template.Name == "兴业个人拖拽版3");
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var importedRow = new FlowRecord
            {
                Id = 1,
                Index = 1,
                BankId = bank.Id,
                BankUserId = 990200,
                IsDocumentImported = true,
                AccountTime = new DateTime(2026, 12, 10, 1, 57, 50),
                TradeMoney = -3308.96,
                Balance = 5035.23,
                ProductName = "个贷还款",
                ProductBrief = "个贷还款",
                TradePlace = "兴业银行潍坊高密支行",
                Usage = "导入用途勿显示"
            };
            var importedTarget = Convert(Context(new Entry(bank, drag3), importedRow), exporter)[0]!;
            CheckCibDrag(Value(importedTarget, nameof(FlowRecord.Usage)) == importedRow.TradePlace, $"{exporter} 未把导入交易地点桥接到模板地点列");

            var generatedRow = new FlowRecord
            {
                Id = 2,
                Index = 2,
                BankId = bank.Id,
                BankUserId = 990200,
                IsDocumentImported = false,
                AccountTime = new DateTime(2026, 12, 11, 10, 0, 0),
                TradeMoney = -100,
                Balance = 4935.23,
                ProductName = "生成流水",
                ProductBrief = "生成流水",
                TradePlace = "生成地点勿借",
                Usage = "生成用途保留"
            };
            var generatedTarget = Convert(Context(new Entry(bank, drag3), generatedRow), exporter)[0]!;
            CheckCibDrag(Value(generatedTarget, nameof(FlowRecord.Usage)) == generatedRow.TradePlace, $"{exporter} 生成流水地点列未使用实际交易地点");

            var missingPlaceRow = new FlowRecord
            {
                Id = 3,
                Index = 3,
                BankId = bank.Id,
                BankUserId = 990200,
                IsDocumentImported = true,
                AccountTime = new DateTime(2026, 12, 12, 10, 0, 0),
                TradeMoney = -50,
                Balance = 4885.23,
                ProductName = "无交易地点",
                ProductBrief = "无交易地点",
                TradePlace = string.Empty,
                Usage = "交易用途不得兜底"
            };
            var missingPlaceTarget = Convert(Context(new Entry(bank, drag3), missingPlaceRow), exporter)[0]!;
            CheckCibDrag(string.IsNullOrEmpty(Value(missingPlaceTarget, nameof(FlowRecord.Usage))), $"{exporter} 交易地点为空时不得使用交易用途兜底");
        }

        var bankUser = new BankUser
        {
            Id = 52,
            BankId = bank.Id,
            BankName = bank.Name,
            AccountName = "兴业模板回归用户",
            AccountNo = "622909123456789012",
            CardNo = "622909123456789012",
            Currency = "人民币",
            StartDate = new DateTime(2026, 1, 1),
            EndDate = new DateTime(2026, 1, 31),
            ExtraFields = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["打印日期"] = "2026-01-13 18:11:27"
            }
        };
        var records = new[]
        {
            new FlowRecord
            {
                Id = 1,
                Index = 1,
                BankId = bank.Id,
                BankUserId = bankUser.Id,
                IsDocumentImported = true,
                AccountTime = new DateTime(2026, 1, 2, 10, 30, 0),
                TradeMoney = -123.45,
                Balance = 9876.55,
                ProductName = "消费",
                ProductBrief = "兴业拖拽模板回归",
                TradePlace = "兴业银行潍坊高密支行",
                OppositeUsername = "测试商户",
                OppositeAccount = "622909000000000001",
                SerialNum = "CIB202601020001",
                Currency = "人民币"
            }
        };
        var output = Path.Combine(Output, "cib-drag-templates");
        Directory.CreateDirectory(output);
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        foreach (var template in dragTemplates)
        {
            var path = Path.Combine(output, $"{template.Name}-{template.VendorId}.pdf");
            new ZhenchengPrintBridgeService().ExportAsync(new PrintRenderContext
            {
                Bank = bank,
                BankUser = bankUser,
                Template = template,
                Records = records
            }, path).GetAwaiter().GetResult();
            CheckCibDrag(File.Exists(path) && new FileInfo(path).Length > 1024, $"{template.Name} 未成功生成 PDF");
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
            var text = string.Join("\n", pdf.GetPages().Select(page => page.Text));
            CheckCibDrag(
                Regex.Matches(text, @"兴业银行\s+2026-01-13\s+18:11:27").Count == 24,
                $"{template.Name} 每页应只保留 24 个真诚样式水印");
            if (template.Name == "兴业个人拖拽版3")
            {
                CheckCibDrag(text.Contains(records[0].TradePlace, StringComparison.Ordinal), "兴业个人拖拽版3 PDF 未显示导入交易地点");
            }
        }

        Console.WriteLine("PASS Industrial Bank drag templates: 5 synced/rendered with one 24-tile watermark layer, place printed without usage fallback, flow-grid place follows channel, 30 existing templates unchanged");
    }

    private static void CheckCibDrag(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
