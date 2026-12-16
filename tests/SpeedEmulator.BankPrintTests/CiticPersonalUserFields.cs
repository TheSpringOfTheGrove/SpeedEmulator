using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestCiticPersonalBankUserFields(List<Entry> catalog, bool renderPdfs)
    {
        var entries = catalog
            .Where(entry => entry.Bank.Name == "中信" && entry.Template.Name.Contains("中信个人", StringComparison.Ordinal))
            .ToArray();
        Equal("4", entries.Length.ToString(), "中信个人系统模板数量");
        foreach (var entry in entries)
        {
            foreach (var exporter in new[] { "VendorBridge", "DefaultQuestPdfExporter", "DefaultStimulsoftExporter" })
            {
                var context = CiticContext(entry, "100.00-500.00");
                var target = ConvertBankUser(context, exporter);
                Equal("收入", ObjectValue(target, "FilterByIncome"), entry.Template.Name + "/收支类型/" + exporter);
                Equal("收入", ObjectValue(target, "FindType"), entry.Template.Name + "/收支类型兼容/" + exporter);
                Equal("山东省地方", ObjectValue(target, "ProductSubType"), entry.Template.Name + "/子产品名称/" + exporter);
                Equal("山东省地方", ObjectValue(target, "ProductType"), entry.Template.Name + "/产品名称兼容/" + exporter);
                if (entry.Template.Name.Contains("纸质版", StringComparison.Ordinal))
                {
                    Equal("山东省地方", ObjectValue(target, "VoucherType"), entry.Template.Name + "/纸质版子产品名称/" + exporter);
                }
                Equal("工资", ObjectValue(target, "FilterByCurrency"), entry.Template.Name + "/币种筛选/" + exporter);
                Equal("工资", ObjectValue(target, "CurrencyNum"), entry.Template.Name + "/币种编号/" + exporter);
                Equal("工资", ObjectValue(target, "Currency"), entry.Template.Name + "/币种/" + exporter);
                Equal("100.00-500.00", ObjectValue(target, "Remark"), entry.Template.Name + "/查询金额区间/" + exporter);

                var blankRemark = ConvertBankUser(CiticContext(entry, string.Empty), exporter);
                Equal("全部", ObjectValue(blankRemark, "Remark"), entry.Template.Name + "/查询金额区间空值/" + exporter);
            }
        }

        var nonCitic = catalog.First(entry => entry.Bank.Name == "建行" && entry.Template.Name.Contains("个人", StringComparison.Ordinal));
        var nonCiticContext = Context(nonCitic, Row(nonCitic, "distinct"));
        nonCiticContext.BankUser.Currency = "工资";
        nonCiticContext.BankUser.Remark = "中信专用值";
        nonCiticContext.BankUser.ExtraFields["产品名称"] = "山东省地方";
        nonCiticContext.BankUser.ExtraFields["收支类型"] = "收入";
        var nonCiticTarget = ConvertBankUser(nonCiticContext, "VendorBridge");
        if (ObjectValue(nonCiticTarget, "ProductSubType") == "山东省地方"
            || ObjectValue(nonCiticTarget, "FilterByIncome") == "收入")
        {
            throw new Exception("中信个人字段映射影响了其他银行");
        }

        if (renderPdfs)
        {
            RenderCiticPersonalBankUserFields(entries);
        }

        Console.WriteLine($"PASS CITIC personal bank-user fields: {entries.Length} templates, 3 exporters, defaults and bank isolation");
    }

    private static PrintRenderContext CiticContext(Entry entry, string remark)
    {
        var row = Row(entry, "distinct");
        var context = Context(entry, row);
        context.BankUser.Currency = "工资";
        context.BankUser.Remark = remark;
        PutBankUserColumn(context.Bank, context.BankUser, "产品名称", "山东省地方");
        PutBankUserColumn(context.Bank, context.BankUser, "收支类型", "收入");
        PutBankUserColumn(context.Bank, context.BankUser, "币种", "工资");
        PutBankUserColumn(context.Bank, context.BankUser, "备注", remark);
        // Reproduce an upgraded record that still has an obsolete extra-field
        // value. The concrete Currency property must remain authoritative.
        context.BankUser.ExtraFields["币种"] = "全部";
        return context;
    }

    private static void PutBankUserColumn(Bank bank, BankUser user, string name, string value)
    {
        var column = bank.Columns.Single(column => column.Name == name);
        var field = (column.Field ?? name).Trim('[', ']');
        var property = typeof(BankUser).GetProperty(field, BindingFlags.Instance | BindingFlags.Public);
        if (property?.CanWrite == true && property.PropertyType == typeof(string))
        {
            property.SetValue(user, value);
            return;
        }

        user.ExtraFields[field] = value;
    }

    private static object ConvertBankUser(PrintRenderContext context, string exporter)
    {
        var core = Assembly.LoadFrom(Path.Combine(Root, "VendorRuntime", "Zhencheng", "caiwu-core.dll"));
        var bankUserType = core.GetType("caiwu_core.entity.BankUser")!;
        var type = Bridge.GetNestedType(exporter, BindingFlags.NonPublic)!;
        var instance = RuntimeHelpers.GetUninitializedObject(type);
        type.GetField("bankUserType", Instance)!.SetValue(instance, bankUserType);
        var methodName = exporter == "VendorBridge" ? "CreateVendorBankUser" : "CreateBankUser";
        return type.GetMethod(methodName, Instance)!.Invoke(instance, [context])!;
    }

    private static string ObjectValue(object source, string property)
        => System.Convert.ToString(source.GetType().GetProperty(property)?.GetValue(source)) ?? string.Empty;

    private static void RenderCiticPersonalBankUserFields(IEnumerable<Entry> entries)
    {
        var directory = Path.Combine(Output, "citic-personal-user-fields");
        Directory.CreateDirectory(directory);
        foreach (var entry in entries)
        {
            var context = CiticContext(entry, "100.00-500.00");
            var path = Path.Combine(directory, entry.Template.Name + ".pdf");
            var previous = Console.Out;
            try
            {
                Console.SetOut(TextWriter.Null);
                new ZhenchengPrintBridgeService().ExportAsync(context, path).GetAwaiter().GetResult();
            }
            finally
            {
                Console.SetOut(previous);
            }

            using var pdf = UglyToad.PdfPig.PdfDocument.Open(path);
            var text = string.Join("\n", pdf.GetPages().Select(page => page.Text));
            var expectedValues = entry.Template.Name.Contains("纸质版", StringComparison.Ordinal)
                ? new[] { "收入", "山东省地方", "工资", "100.00-500.00" }
                : new[] { "工资" };
            foreach (var expected in expectedValues)
            {
                if (!text.Contains(expected, StringComparison.Ordinal))
                {
                    throw new Exception($"{entry.Template.Name} PDF 未显示中信用户字段：{expected}");
                }
            }
            if (!entry.Template.Name.Contains("纸质版", StringComparison.Ordinal)
                && text.Contains("山东省地方", StringComparison.Ordinal))
            {
                throw new Exception($"{entry.Template.Name} 的证明用途被纸质版子产品名称污染");
            }

            Console.WriteLine($"PASS PDF {entry.Template.Name}: {pdf.NumberOfPages} pages");
        }
    }
}
