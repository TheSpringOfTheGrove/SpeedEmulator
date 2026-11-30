using System.Globalization;
using System.Reflection;
using System.Text.Json;
using SpeedEmulator.Models;
using SpeedEmulator.Services;
using SpeedEmulator.ViewModels;

internal static class IcbcCorporatePostingInformationTests
{
    private static readonly MethodInfo Apply = typeof(FlowAutoGenerator).GetMethod(
        "ApplyIcbcCorporatePostingInformation", BindingFlags.NonPublic | BindingFlags.Static)!;

    public static void Run()
    {
        TestGeneration();
        TestAccountEdges();
        TestImportedAndOtherBanks();
    }

    private static Bank Bank()
    {
        var bank = new Bank { Id = 104, Name = "工行对公", Type = BankTypes.Corporate };
        typeof(MainViewModel).GetMethod("ConfigureBankColumns", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [bank]);
        return bank;
    }

    private static FlowAutoGenerationRequest Request(Bank bank, string account = "6222002512340000") => new()
    {
        Bank = bank,
        BankUser = new BankUser { Id = 991104, BankId = bank.Id, AccountNo = account, CardNo = "0000009876000000", AutoCalculateInterest = false },
        Config = new(), References = [], ConstItems = []
    };

    private static void TestGeneration()
    {
        var previousSeed = Environment.GetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED");
        try
        {
            Environment.SetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED", "1130104");
            foreach (var mode in new[] { 0, 1, 2 })
            foreach (var interest in new[] { false, true })
            {
                var bank = Bank();
                var postingColumn = bank.FlowColumns.Single(column => column.Name == "记账信息");
                var rules = new[] { Reference(1, true), Reference(2, false) };
                foreach (var rule in rules)
                    Write(rule, bank.ReferenceColumns.Single(column => column.Name == "记账信息").Field!, "old-reference-value");
                var constants = new[] { Fixed(3, true), Fixed(4, false) };
                foreach (var rule in constants)
                    Write(rule, bank.ConstColumns.Single(column => column.Name == "记账信息").Field!, "old-fixed-value");
                var config = new FlowGenerationConfig
                {
                    StartTime = new DateTime(2026, 1, 1), EndTime = new DateTime(2026, 3, 31),
                    OpeningBalance = 100000, AllInMoney = 30000, LastMoney = 5000, SelectIndex = mode,
                    MinInMoneyMonth1 = 10000, MaxInMoneyMonth1 = 10000,
                    MinOutMoneyMonth1 = 25000d / 3, MaxOutMoneyMonth1 = 25000d / 3,
                    MinInMoneyMonth2 = 10000, MaxInMoneyMonth2 = 10000,
                    MinOutMoneyMonth2 = 25000d / 3, MaxOutMoneyMonth2 = 25000d / 3
                };
                if (mode == 2)
                {
                    for (var month = 1; month <= 3; month++)
                        config.MonthGenData.Add(new MonthGenerateRule
                        {
                            StartTime = new DateTime(2026, month, 1),
                            EndTime = new DateTime(2026, month, DateTime.DaysInMonth(2026, month)),
                            InMoney = 10000, OutMoney = 25000d / 3
                        });
                }
                var user = Request(bank).BankUser;
                user.AutoCalculateInterest = interest;
                var request = new FlowAutoGenerationRequest
                {
                    Bank = bank, BankUser = user, Config = config, References = rules, ConstItems = constants,
                    InterestSetting = BankInterestSettingDefaults.CreateDefault(bank)
                };
                var before = JsonSerializer.Serialize(request);
                var result = new FlowAutoGenerator().Generate(request);
                Check(result.Records.Any(row => row.TradeMoney > 0) && result.Records.Any(row => row.TradeMoney < 0), "应覆盖收入和支出");
                Check(result.Records.Any(row => row.ExtraFields.GetValueOrDefault("__GeneratedSourceKind") == "Const"), "应覆盖固定日期项目");
                Check(result.Records.Any(row => row.ExtraFields.GetValueOrDefault("__GeneratedSourceKind") == "Reference"), "应覆盖普通参照");
                if (interest) Check(result.Records.Any(FlowGeneratedRowKinds.IsSystemInterest), "应覆盖自动结息");
                foreach (var row in result.Records)
                {
                    CheckValue(row.TradeExplain, "0251200");
                    Check(Read(row, postingColumn.Field!) == row.TradeExplain, "列表与打印字段必须一致，且覆盖参照旧值");
                }
                Check(JsonSerializer.Serialize(request) == before, "不得改写用户或参照配置");
                Console.WriteLine($"PASS ICBC corporate posting mode={mode} interest={interest} rows={result.Records.Count}");
            }
        }
        finally { Environment.SetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED", previousSeed); }
    }

    private static void TestAccountEdges()
    {
        foreach (var (account, prefix) in new[] { ("", "000"), ("123456789", "000"), ("1234567890", "0789000"), ("1234560012345678", "0001200") })
        {
            var bank = Bank();
            var request = Request(bank, account);
            for (var i = 0; i < 30; i++)
            {
                var row = new FlowRecord { TradeExplain = "old", ProductBrief = "网转", TradeMoney = -5, Account = "0000009999000000" };
                Apply.Invoke(null, [request, row]);
                CheckValue(row.TradeExplain, prefix);
                Check(row.ProductBrief == "网转" && row.TradeMoney == -5 && row.Account == "0000009999000000", "只更新记账信息");
            }
        }
        Console.WriteLine("PASS ICBC corporate posting account boundaries and leading zeros");
    }

    private static void TestImportedAndOtherBanks()
    {
        var bank = Bank();
        var imported = new FlowRecord { IsDocumentImported = true, TradeExplain = "imported-canonical", ExtraFields = new() { ["记账信息"] = "imported-raw" } };
        var before = JsonSerializer.Serialize(imported);
        Apply.Invoke(null, [Request(bank), imported]);
        Check(JsonSerializer.Serialize(imported) == before, "导入流水必须原样保留");
        var count = 0;
        foreach (var (field, type) in new[] { ("LegacyPersonalBankIds", BankTypes.Personal), ("LegacyCorporateBankIds", BankTypes.Corporate) })
        {
            var banks = (IReadOnlyDictionary<string, long>)typeof(MainViewModel).GetField(field, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            foreach (var pair in banks.Where(pair => pair.Key != "工行对公"))
            {
                var other = new Bank { Id = pair.Value, Name = pair.Key, Type = type };
                other.FlowColumns.Add(new ColumnDefinition { Name = "记账信息", Field = "[ExistingPosting]" });
                var row = new FlowRecord { TradeExplain = "original", ExtraFields = new() { ["ExistingPosting"] = "original-extra" } };
                var snapshot = JsonSerializer.Serialize(row);
                Apply.Invoke(null, [Request(other), row]);
                Check(JsonSerializer.Serialize(row) == snapshot, pair.Key + "不应受到影响");
                count++;
            }
        }
        Console.WriteLine($"PASS ICBC corporate posting imports and {count} other bank categories unchanged");
    }

    private static GenerateReferenceRule Reference(int index, bool income) => new()
    {
        Index = index, IsCheck = true, IncomeAttribute = income ? "收入" : "支出",
        MinMoney = income ? 500 : 100, MaxMoney = income ? 3000 : 1500, FloutLength = 0,
        StartDay = 9, EndDay = 17, TradeWeekend = true, TradeHoliday = true,
        ProductBrief = "网转", TradeExplain = "old-canonical", OppositeAccount = "0000009876000000"
    };

    private static GenerateConstRule Fixed(int index, bool income) => new()
    {
        Index = index, IsCheck = true, IncomeAttribute = income ? "收入" : "支出",
        MinMoney = income ? 200 : 5, MaxMoney = income ? 200 : 5, FloutLength = 0,
        StartDay = 12, EndDay = 13, FixDay = "15", ReCnt = "1",
        ProductBrief = income ? "固定收入" : "手续费", TradeExplain = "old-fixed-canonical"
    };

    private static void Write(FlowRuleBase rule, string field, string value)
    {
        if (field.StartsWith('[')) rule[field[1..^1]] = value;
        else typeof(FlowRuleBase).GetProperty(field)!.SetValue(rule, value);
    }

    private static string Read(FlowRecord row, string field) => field.StartsWith('[')
        ? row[field[1..^1]] : (string)typeof(FlowRecord).GetProperty(field)!.GetValue(row)!;

    private static void CheckValue(string value, string prefix)
    {
        Check(value.StartsWith(prefix, StringComparison.Ordinal) && value.Length == prefix.Length + 3
            && value.All(char.IsAsciiDigit), "记账信息组成错误: " + value);
        Check(int.Parse(value[^3..], CultureInfo.InvariantCulture) is >= 0 and <= 999, "尾数必须为三位数字");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
