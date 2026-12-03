using System.IO;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestPostalCorporatePdfImports(List<Entry> catalog)
    {
        var fixtures = new[]
        {
            new PsbcFixture(
                Environment.GetEnvironmentVariable("SPEEDEMULATOR_PSBC_CORPORATE_PDF_1"),
                "943009010146958889", "长沙晟均科技有限公司", 192, 43, 149,
                3208760.51d, 3209593.42d, "长沙市红星支行", "40UU6RAYXUY2VXYU"),
            new PsbcFixture(
                Environment.GetEnvironmentVariable("SPEEDEMULATOR_PSBC_CORPORATE_PDF_2"),
                "942013013000800235", "武汉集远科技有限公司", 187, 52, 135,
                32054165.15d, 32040743.37d, "武汉市黄陂区支行", "8071X5XKKY479415"),
            new PsbcFixture(
                Environment.GetEnvironmentVariable("SPEEDEMULATOR_PSBC_CORPORATE_PDF_3"),
                "923119013000372721", "北安市云心商贸有限公司", 64, 16, 48,
                4260009.06d, 4257309.00d, "北安市支行", "17RR95C5CPCCCKXR")
        };
        if (fixtures.Any(item => string.IsNullOrWhiteSpace(item.Path) || !File.Exists(item.Path)))
        {
            throw new InvalidOperationException(
                "Set SPEEDEMULATOR_PSBC_CORPORATE_PDF_1/2/3 to the three postal corporate fixtures.");
        }

        var bank = catalog.First(entry => entry.Bank.Name == "邮政对公").Bank;
        var service = new PdfImportService();
        PdfImportResult? printFixtureResult = null;
        CheckPsbcImport(service.IsBankSupported(bank), "邮政对公 PDF 导入未开放");
        foreach (var fixture in fixtures)
        {
            var result = service.ImportBankUserAndFlowRecordsAsync(
                fixture.Path!,
                bank,
                BankUser.CreateDraft(bank)).GetAwaiter().GetResult();
            CheckPsbcImport(!result.HasBlockingErrors, $"{fixture.AccountName}不得有阻断错误");
            CheckPsbcImport(result.User is not null, $"{fixture.AccountName}用户信息不能为空");
            CheckPsbcImport(result.User!.AccountNo == fixture.AccountNo, $"{fixture.AccountName}账号错误");
            CheckPsbcImport(result.User.AccountName == fixture.AccountName, $"{fixture.AccountName}户名错误");
            CheckPsbcImport(result.User.ChapterBranch == fixture.ChapterBranch, $"{fixture.AccountName}章内支行错误：{result.User.ChapterBranch}");
            CheckPsbcImport(result.User.ChapterCode == fixture.ChapterCode, $"{fixture.AccountName}章内编码错误：{result.User.ChapterCode}");
            CheckPsbcImport(result.FlowRecords.Count == fixture.TotalCount, $"{fixture.AccountName}流水笔数错误");
            CheckPsbcImport(result.FlowRecords.Count(item => item.IncomeAttribute == "收入") == fixture.IncomeCount, $"{fixture.AccountName}收入笔数错误");
            CheckPsbcImport(result.FlowRecords.Count(item => item.IncomeAttribute == "支出") == fixture.ExpenseCount, $"{fixture.AccountName}支出笔数错误");
            CheckPsbcImport(Math.Abs(result.FlowRecords.Sum(item => item.CreditAmount ?? 0d) - fixture.IncomeTotal) <= 0.02d, $"{fixture.AccountName}收入合计错误");
            CheckPsbcImport(Math.Abs(result.FlowRecords.Sum(item => item.DebitAmount ?? 0d) - fixture.ExpenseTotal) <= 0.02d, $"{fixture.AccountName}支出合计错误");
            CheckPsbcImport(result.FlowRecords.Select((item, index) => item.Index == index + 1).All(item => item), $"{fixture.AccountName}序号不连续");
            CheckPsbcImport(result.FlowRecords.All(item => item.ExtraFields.ContainsKey("交易流水号") && item.ExtraFields.ContainsKey("全局路由号")), $"{fixture.AccountName}流水号字段未完整映射");
            CheckPsbcBalances(result.User, result.FlowRecords, fixture.AccountName);
            if (fixture.TotalCount == 64)
            {
                printFixtureResult = result;
            }
        }

        CheckPsbcPrintedGlobalTotals(catalog, bank, printFixtureResult!);

        var unsupportedPath = Environment.GetEnvironmentVariable("SPEEDEMULATOR_PSBC_CORPORATE_UNSUPPORTED_PDF");
        if (!string.IsNullOrWhiteSpace(unsupportedPath) && File.Exists(unsupportedPath))
        {
            try
            {
                _ = service.ImportBankUserAndFlowRecordsAsync(
                    unsupportedPath,
                    bank,
                    BankUser.CreateDraft(bank)).GetAwaiter().GetResult();
                throw new InvalidOperationException("不支持的邮政对公 PDF 格式未被拒绝");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("格式不支持", StringComparison.Ordinal))
            {
            }
        }

        Console.WriteLine("PASS postal corporate PDF imports: 192/187/64 rows, strict 14-column signatures, totals, balances and stamp recognition");
    }

    private static void CheckPsbcPrintedGlobalTotals(
        List<Entry> catalog,
        Bank bank,
        PdfImportResult result)
    {
        var firstRecord = result.FlowRecords[0];
        CheckPsbcImport(firstRecord.ProductBrief == "跨行汇入", "邮政对公首笔摘要导入值错误");
        CheckPsbcImport(firstRecord.ExtraFields.GetValueOrDefault("摘要") == "跨行汇入", "邮政对公首笔原始摘要未保留");
        CheckPsbcImport(firstRecord.ExtraFields.GetValueOrDefault("交易流水号") == "55142852", "邮政对公首笔交易流水号导入值错误");
        CheckPsbcImport(firstRecord.ExtraFields.GetValueOrDefault("全局路由号") == "20250307131558996000201300218592", "邮政对公首笔全局路由号导入值错误");

        var template = catalog.Single(entry => entry.Bank.Name == "邮政对公"
            && entry.Template.Name == "邮政对公电子版2").Template;
        var path = Path.Combine(Output, "psbc-corporate-electronic2-global-totals.pdf");
        new ZhenchengPrintBridgeService().ExportAsync(new PrintRenderContext
        {
            Bank = bank,
            BankUser = result.User!,
            Records = result.FlowRecords,
            Template = template
        }, path).GetAwaiter().GetResult();

        CheckPsbcImport(File.Exists(path), "邮政对公电子版2未生成 PDF");
        using var document = UglyToad.PdfPig.PdfDocument.Open(path);
        CheckPsbcImport(document.NumberOfPages == 8, $"邮政对公电子版2分页错误：{document.NumberOfPages}");
        foreach (var page in document.GetPages())
        {
            CheckPsbcPrintedHeaderValue(page, "4,260,009.06", 145d, 350d, 108d, 121d, "收入总金额");
            CheckPsbcPrintedHeaderValue(page, "4,257,309.00", 530d, 780d, 108d, 121d, "支出总金额");
            CheckPsbcPrintedHeaderValue(page, "16笔", 145d, 350d, 120d, 133d, "收入总笔数");
            CheckPsbcPrintedHeaderValue(page, "48笔", 530d, 780d, 120d, 133d, "支出总笔数");
        }

        var firstPage = document.GetPage(1);
        CheckPsbcPrintedWord(firstPage, "0.00", 159d, 219d, 178d, 199d, 216.5d, 217.5d, true, "支出零值格式/右对齐");
        CheckPsbcPrintedWord(firstPage, "500,000.00", 219d, 281d, 178d, 199d, 278.5d, 279.5d, true, "收入金额右对齐");
        CheckPsbcPrintedWord(firstPage, "500,099.92", 281d, 343d, 178d, 199d, 340.5d, 341.5d, true, "余额右对齐");
        CheckPsbcPrintedWord(firstPage, "6", 343d, 419d, 185d, 201d, 380d, 382d, false, "对方账号居中");
        CheckPsbcPrintedWord(firstPage, "有限公司", 419d, 497d, 185d, 201d, 457d, 459d, false, "对方户名居中");
        CheckPsbcPrintedWord(firstPage, "中国工商银行", 497d, 573d, 176d, 199d, 534d, 536d, false, "对方行名居中");
        CheckPsbcPrintedWord(firstPage, "跨行汇入", 665d, 711d, 176d, 199d, 687d, 689d, false, "摘要字段/居中");
        CheckPsbcPrintedWord(firstPage, "55142852", 711d, 757d, 176d, 199d, 733d, 735d, false, "交易流水号居中");
        CheckPsbcPrintedWord(firstPage, "1558996000", 757d, 803d, 172d, 192d, 779d, 781d, false, "全局路由号字段/居中");
    }

    private static void CheckPsbcPrintedHeaderValue(
        UglyToad.PdfPig.Content.Page page,
        string expected,
        double minLeft,
        double maxLeft,
        double minTop,
        double maxTop,
        string fieldName)
    {
        var found = page.GetWords().Any(word => word.Text == expected
            && word.BoundingBox.Left >= minLeft
            && word.BoundingBox.Left <= maxLeft
            && page.Height - word.BoundingBox.Top >= minTop
            && page.Height - word.BoundingBox.Top <= maxTop);
        CheckPsbcImport(found, $"邮政对公电子版2第 {page.Number} 页{fieldName}未显示全量值 {expected}");
    }

    private static void CheckPsbcPrintedWord(
        UglyToad.PdfPig.Content.Page page,
        string expected,
        double minLeft,
        double maxRight,
        double minTop,
        double maxTop,
        double minHorizontalAnchor,
        double maxHorizontalAnchor,
        bool useRightEdge,
        string fieldName)
    {
        var found = page.GetWords().Any(word => word.Text == expected
            && word.BoundingBox.Left >= minLeft
            && word.BoundingBox.Right <= maxRight
            && page.Height - word.BoundingBox.Top >= minTop
            && page.Height - word.BoundingBox.Top <= maxTop
            && (useRightEdge ? word.BoundingBox.Right : (word.BoundingBox.Left + word.BoundingBox.Right) / 2d) >= minHorizontalAnchor
            && (useRightEdge ? word.BoundingBox.Right : (word.BoundingBox.Left + word.BoundingBox.Right) / 2d) <= maxHorizontalAnchor);
        CheckPsbcImport(found, $"邮政对公电子版2第 {page.Number} 页{fieldName}错误：{expected}");
    }

    private static void CheckPsbcBalances(BankUser user, IReadOnlyList<FlowRecord> rows, string fixtureName)
    {
        var previousBalance = (double)user.OpeningBalance;
        foreach (var row in rows)
        {
            CheckPsbcImport(row.Balance.HasValue, $"{fixtureName}第 {row.Index} 条余额不能为空");
            var expected = Math.Round(previousBalance + (row.TradeMoney ?? 0d), 2, MidpointRounding.AwayFromZero);
            CheckPsbcImport(Math.Abs(row.Balance!.Value - expected) <= 0.02d, $"{fixtureName}第 {row.Index} 条余额不连续");
            previousBalance = row.Balance.Value;
        }
    }

    private static void CheckPsbcImport(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed record PsbcFixture(
        string? Path,
        string AccountNo,
        string AccountName,
        int TotalCount,
        int IncomeCount,
        int ExpenseCount,
        double IncomeTotal,
        double ExpenseTotal,
        string ChapterBranch,
        string ChapterCode);
}
