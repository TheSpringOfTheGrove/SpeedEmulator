using System.IO;
using System.Text.Json;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private const string AgriculturalQrCounterpartyName = "扫一扫二维码付款";
    private const string AgriculturalQrReference = "NA2025120915374031263937264425584";

    private static bool IsAgriculturalPaperEntry(Entry entry) => entry.Bank.Name == "农行"
        && entry.Bank.Type == BankTypes.Personal && entry.Template.Name.Contains("纸质版", StringComparison.Ordinal);

    private static FlowRecord AgriculturalOutletRow(int index, string place, bool imported = false) => new()
    {
        Id = index, Index = index, BankUserId = 990200,
        AccountTime = new DateTime(2026, 3, 1, 9, 0, 0).AddDays(index - 1),
        TradeMoney = 100 + index, CreditAmount = 100 + index, Balance = 1000 + index,
        Currency = "人民币", ProductBrief = "测试摘要", LogNum = $"T{index:00000000}",
        TradePlace = place, AreaNum = "888888", NetNum = "777777", BranchNum = "666666",
        TradeChannel = "超级网银", TradeChannelEn = "IBPS", Remark = "测试附言", IsDocumentImported = imported
    };

    private static void TestAgriculturalOutlets(List<Entry> catalog)
    {
        var count = 0;
        foreach (var entry in catalog.Where(IsAgriculturalPaperEntry))
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        foreach (var imported in new[] { false, true })
        foreach (var place in new[] { "139999", "009999", "" })
        {
            var row = AgriculturalOutletRow(1, place, imported);
            row.ExtraFields["TradePlace"] = "未绑定旧地点";
            var before = JsonSerializer.Serialize(row);
            var rows = Convert(Context(entry, row), exporter);
            var target = rows[0]!;
            var label = entry.Template.Name + "/" + exporter + "/" + imported;
            Equal(place, Value(target, "AreaNum"), label + "/交易网点只取明细地点，包括空值");
            Equal(place, Value(target, "TradePlace"), label + "/保留地点");
            Equal(row.NetNum, Value(target, "NetNum"), label + "/不覆盖独立网点号");
            Equal(row.BranchNum, Value(target, "BranchNum"), label + "/不覆盖机构号");
            Equal(before, JsonSerializer.Serialize(row), label + "/不修改原流水");
            if (rows.Count != 1) throw new Exception(label + "/流水条数改变");
            count++;
        }

        var bank = new Bank { Id = 11, Name = "农行", Type = BankTypes.Personal };
        bank.FlowColumns.Add(new ColumnDefinition { Name = "地点", Field = "[abc-place]" });
        var template = catalog.First(entry => entry.Template.Name == "农行个人纸质版").Template;
        foreach (var place in new[] { "009999", "" })
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var row = AgriculturalOutletRow(1, "隐藏地点");
            row.ExtraFields["abc-place"] = place;
            Equal(place, Value(Convert(Context(new Entry(bank, template), row), exporter)[0]!, "AreaNum"), "农行网点遵循实际绑定，不借用隐藏地点");
            count++;
        }
        foreach (var entry in catalog.Where(entry => entry.Bank.Name.StartsWith("农行", StringComparison.Ordinal) && !IsAgriculturalPaperEntry(entry)))
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var row = AgriculturalOutletRow(1, "139999");
            Equal(row.AreaNum, Value(Convert(Context(entry, row), exporter)[0]!, "AreaNum"), "不影响农行电子版或对公地区字段");
            count++;
        }

        foreach (var entry in catalog.Where(entry => entry.Bank.Name == "农行"
            && entry.Bank.Type == BankTypes.Personal
            && entry.Template.Name.Contains("电子版", StringComparison.Ordinal)))
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        foreach (var imported in new[] { false, true })
        foreach (var counterparty in new[] { "示例交易对方测试名称甲乙丙丁", "9000000000000000808", "" })
        {
            var row = AgriculturalOutletRow(1, "", imported);
            row.OppositeUsername = counterparty;
            row.OppositeAccount = "900000000000101";
            var target = Convert(Context(entry, row), exporter)[0]!;
            var label = $"{entry.Template.Name}/{exporter}/导入={imported}";
            Equal(counterparty.Length == 0 ? "--" : counterparty, Value(target, "OppositeUsername"), label + "/对手信息");
            Equal(counterparty.Length == 0 ? "" : row.OppositeAccount, Value(target, "OppositeAccount"), label + "/对方账号");
            Equal(counterparty, row.OppositeUsername, label + "/原户名");
            count++;
        }

        foreach (var entry in catalog.Where(IsAgriculturalPaperEntry))
        {
            var row = AgriculturalOutletRow(1, "139999");
            row.OppositeAccount = "6228480398401725673";
            row.OppositeUsername = "测试商户";

            var target = Convert(Context(entry, row), "VendorBridge")[0]!;
            Equal(row.OppositeAccount, Value(target, nameof(FlowRecord.OppositeAccount)), entry.Template.Name + "/对方账号不补空格");
            Equal(
                entry.Template.Name == "农行个人纸质版" ? string.Empty : row.OppositeUsername,
                Value(target, nameof(FlowRecord.OppositeUsername)),
                entry.Template.Name + "/对方户名不补空格");
            if (entry.Template.Name == "农行个人纸质版")
            {
                Equal("测试商户 测试附言", Value(target, nameof(FlowRecord.Remark)), entry.Template.Name + "/对方户名仅进入副行宽栏");
            }
            count += entry.Template.Name == "农行个人纸质版" ? 2 : 1;
        }

        const string longCounterpartyName = "中电建安徽长九新材料股份有限公司";
        var basePaperTemplate = catalog.Single(entry => entry.Bank.Name == "农行" && entry.Template.Name == "农行个人纸质版");
        var basePaperRow = AgriculturalOutletRow(1, "139999");
        basePaperRow.OppositeUsername = longCounterpartyName;
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var target = Convert(Context(basePaperTemplate, basePaperRow), exporter)[0]!;
            Equal(string.Empty, Value(target, nameof(FlowRecord.OppositeUsername)), "农行个人纸质版/超长户名不重复进入窄栏/" + exporter);
            Equal(longCounterpartyName + " 测试附言", Value(target, nameof(FlowRecord.Remark)), "农行个人纸质版/完整户名转入副行宽栏/" + exporter);
            count += 2;
        }

        foreach (var duplicateName in new[] { "长旺零食超市", "大润发（池州店）", "小红庙超市（香悦广场店）" })
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var printedDuplicateName = duplicateName.Replace('（', '(').Replace('）', ')');
            var merchantReference = "NA20251222" + printedDuplicateName;
            var row = AgriculturalOutletRow(1, "139999");
            row.OppositeUsername = duplicateName;
            row.MerchantName = duplicateName;
            row.Remark = merchantReference;
            var target = Convert(Context(basePaperTemplate, row), exporter)[0]!;
            Equal(string.Empty, Value(target, nameof(FlowRecord.OppositeUsername)), "农行个人纸质版/户名不重复进入模板窄栏/" + exporter);
            Equal(string.Empty, Value(target, nameof(FlowRecord.MerchantName)), "农行个人纸质版/商户名别名不重复打印/" + exporter);
            Equal(merchantReference, Value(target, nameof(FlowRecord.Remark)), "农行个人纸质版/已含商户名的附言保持真诚原顺序/" + exporter);
            count += 3;
        }

        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            var row = AgriculturalOutletRow(1, "139999");
            row.OppositeUsername = AgriculturalQrCounterpartyName;
            row.MerchantName = AgriculturalQrCounterpartyName;
            row.Remark = AgriculturalQrReference + "二维码付款";
            var target = Convert(Context(basePaperTemplate, row), exporter)[0]!;
            Equal(string.Empty, Value(target, nameof(FlowRecord.OppositeUsername)), "农行个人纸质版/二维码户名不进入模板窄栏/" + exporter);
            Equal(AgriculturalQrReference + "二维码付款", Value(target, nameof(FlowRecord.Remark)), "农行个人纸质版/二维码附言保持真诚原顺序/" + exporter);
            count += 2;
        }

        foreach (var templateName in new[] { "农行个人纸质版7", "农行个人纸质版8", "农行个人纸质版10" })
        {
            var fullNameTemplate = catalog.Single(entry => entry.Bank.Name == "农行" && entry.Template.Name == templateName);
            var fullNameRow = AgriculturalOutletRow(1, "139999");
            fullNameRow.OppositeUsername = longCounterpartyName;
            foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
            {
                Equal(
                    longCounterpartyName,
                    Value(Convert(Context(fullNameTemplate, fullNameRow), exporter)[0]!, nameof(FlowRecord.OppositeUsername)),
                    templateName + "/完整对方户名/" + exporter);
                count++;
            }
        }

        var otherAgriculturalPaper = catalog.Single(entry => entry.Bank.Name == "农行" && entry.Template.Name == "农行个人纸质版6");
        var otherAgriculturalRow = AgriculturalOutletRow(1, "139999");
        otherAgriculturalRow.OppositeUsername = longCounterpartyName;
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            Equal(
                "中电建安徽长",
                Value(Convert(Context(otherAgriculturalPaper, otherAgriculturalRow), exporter)[0]!, nameof(FlowRecord.OppositeUsername)),
                "农行其他纸质版保持原有户名限制/" + exporter);
            count++;
        }

        var otherBankPaper = catalog.First(entry => entry.Bank.Name == "招行" && entry.Template.Name.Contains("纸质版", StringComparison.Ordinal));
        var otherBankRow = AgriculturalOutletRow(1, "139999");
        otherBankRow.OppositeUsername = longCounterpartyName;
        foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
        {
            Equal(
                longCounterpartyName,
                Value(Convert(Context(otherBankPaper, otherBankRow), exporter)[0]!, nameof(FlowRecord.OppositeUsername)),
                "其他银行模板不受农行纸质版、7、8和10修复影响/" + exporter);
            count++;
        }

        Console.WriteLine($"PASS 农行打印字段: {count} field cases (paper outlets, electronic counterparties, 3 exporters, generated/imported)");
    }

    private static void RenderAgriculturalOutlets(List<Entry> catalog)
    {
        var output = Path.Combine(Root, "tmp", "pdfs", "abc-outlet-fix-20261015");
        Directory.CreateDirectory(output);
        var report = new List<object>();
        foreach (var entry in catalog.Where(IsAgriculturalPaperEntry))
        {
            var records = Enumerable.Range(1, 34).Select(index => AgriculturalOutletRow(index,
                index % 3 == 0 ? "" : (index % 2 == 0 ? $"00{index:0000}" : $"13{index:0000}"), index % 2 == 0)).ToArray();
            if (entry.Template.Name is "农行个人纸质版" or "农行个人纸质版7" or "农行个人纸质版8" or "农行个人纸质版10")
            {
                records[0].ProductBrief = "支付宝";
                records[0].OppositeAccount = "215500690";
                records[0].OppositeUsername = "中电建安徽长九新材料股份有限公司";
                records[0].Remark = "工资";
            }
            if (entry.Template.Name == "农行个人纸质版")
            {
                var duplicateNames = new[] { "长旺零食超市", "大润发（池州店）", "小红庙超市（香悦广场店）" };
                for (var index = 0; index < duplicateNames.Length; index++)
                {
                    var row = records[index + 1];
                    row.OppositeAccount = "215500690";
                    row.OppositeUsername = duplicateNames[index];
                    row.MerchantName = duplicateNames[index];
                    row.Remark = "NA2026030" + (index + 2)
                        + duplicateNames[index].Replace('（', '(').Replace('）', ')');
                }

                records[4].OppositeAccount = "2433000133";
                records[4].OppositeUsername = AgriculturalQrCounterpartyName;
                records[4].MerchantName = AgriculturalQrCounterpartyName;
                records[4].Remark = AgriculturalQrReference + "二维码付款";
            }
            var first = Context(entry, records[0]);
            first.BankUser.AccountName = "测试勿作凭证";
            first.BankUser.StartDate = new DateTime(2026, 3, 1);
            first.BankUser.EndDate = new DateTime(2026, 4, 3);
            var context = new PrintRenderContext { Bank = first.Bank, BankUser = first.BankUser, Template = first.Template, Records = records };
            var before = JsonSerializer.Serialize(records);
            var path = Path.Combine(output, entry.Template.Name + ".pdf");
            var previous = Console.Out;
            try { Console.SetOut(TextWriter.Null); new ZhenchengPrintBridgeService().ExportAsync(context, path).GetAwaiter().GetResult(); }
            finally { Console.SetOut(previous); }
            Equal(before, JsonSerializer.Serialize(records), "农行PDF导出不修改原始流水");
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
            var text = string.Join("\n", pdf.GetPages().Select(page => page.Text));
            foreach (var row in records.Where(row => row.TradePlace.Length > 0))
                if (!text.Contains(row.TradePlace)) throw new Exception(entry.Template.Name + "/PDF缺失交易地点 " + row.TradePlace);
            foreach (var forbidden in new[] { "888888", "777777", "666666" })
                if (text.Contains(forbidden)) throw new Exception(entry.Template.Name + "/PDF网点借用了其他字段 " + forbidden);
            if ((entry.Template.Name is "农行个人纸质版" or "农行个人纸质版7" or "农行个人纸质版8" or "农行个人纸质版10")
                && !text.Contains("中电建安徽长九新材料股份有限公司"))
                throw new Exception(entry.Template.Name + "/PDF仍截断完整对方户名");
            if (entry.Template.Name == "农行个人纸质版"
                && text.Split("中电建安徽长九新材料股份有限公司", StringSplitOptions.None).Length - 1 != 1)
                throw new Exception(entry.Template.Name + "/PDF完整对方户名出现次数不是一次");
            if (entry.Template.Name == "农行个人纸质版")
            {
                foreach (var duplicateName in new[] { "长旺零食超市", "大润发（池州店）", "小红庙超市（香悦广场店）" })
                {
                    var printedDuplicateName = duplicateName.Replace('（', '(').Replace('）', ')');
                    if (text.Split(printedDuplicateName, StringSplitOptions.None).Length - 1 != 1)
                        throw new Exception(entry.Template.Name + "/PDF商户名出现次数不是一次: " + duplicateName);
                }
                if (text.Split("二维码付款", StringSplitOptions.None).Length - 1 != 1)
                    throw new Exception(entry.Template.Name + "/PDF二维码付款短语仍重复");
                if (!text.Contains(AgriculturalQrReference, StringComparison.Ordinal))
                    throw new Exception(entry.Template.Name + "/PDF二维码付款附言编号丢失");
            }
            if (pdf.NumberOfPages < 2) throw new Exception(entry.Template.Name + "/未覆盖分页");
            report.Add(new { Template = entry.Template.Name, Path = path, Pages = pdf.NumberOfPages,
                Rows = records.Select(row => new { Date = row.AccountTime!.Value.ToString("yyyyMMdd"), Place = row.TradePlace }).ToArray() });
            Console.WriteLine($"PASS PDF {entry.Template.Name}: {pdf.NumberOfPages} pages, 34 mixed outlet rows");
        }
        File.WriteAllText(Path.Combine(output, "audit.json"), JsonSerializer.Serialize(report, Json));
        Console.WriteLine($"PASS {report.Count} ABC paper PDF templates: source outlets preserved, no location fallback, original data unchanged");
    }
}
