using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SpeedEmulator.Models;
using SpeedEmulator.Services;
using SpeedEmulator.ViewModels;

internal static class CcbPartialMonthTests
{
    public static void Run()
    {
        TestAttemptDates();
        TestCalendarAndModes();
        TestReportedConfiguration();
        TestFallback();
        Console.WriteLine("4/4 CCB partial-month tests passed.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static FlowAutoGenerationRequest Request(FlowGenerationConfig config,
        GenerateReferenceRule[] rules, GenerateConstRule[]? fixedRules = null, Bank? bank = null, bool interest = false)
    {
        bank ??= new Bank { Id = 8, Name = "建行", Type = BankTypes.Personal };
        foreach (var method in new[] { "ConfigureFlowGenerationColumns", "ConfigureFlowRecordColumns" })
            typeof(MainViewModel).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [bank]);
        return new FlowAutoGenerationRequest
        {
            Bank = bank, BankUser = new BankUser { Id = 9000 + bank.Id, BankId = bank.Id, AutoCalculateInterest = interest },
            Config = config, References = rules, ConstItems = fixedRules ?? [],
            InterestSetting = BankInterestSettingDefaults.CreateDefault(bank)
        };
    }

    private static GenerateReferenceRule Rule(int index, bool income, double min, double max, int count = 0) => new()
    {
        Index = index, IsCheck = true, IncomeAttribute = income ? "收入" : "支出", MinMoney = min, MaxMoney = max,
        PercentMonth = count, FloutLength = 0, StartDay = 9, EndDay = 20,
        TradeWeekend = true, TradeHoliday = true, ProductBrief = "测试", TradePlace = "TEST-" + index
    };

    private static List<(DateTime Start, DateTime? Date)> Windows(FlowAutoGenerationRequest request, Random random)
    {
        var plans = (IEnumerable)typeof(FlowAutoGenerator).GetMethod("CreateCcbRequiredPlans", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [request, request.Config.StartTime.Date, request.Config.EndTime.Date.AddDays(1).AddTicks(-1), random])!;
        return plans.Cast<object>().SelectMany(plan => ((IEnumerable)plan.GetType().GetProperty("Windows")!.GetValue(plan)!).Cast<object>())
            .Select(window => ((DateTime)window.GetType().GetProperty("Start")!.GetValue(window)!,
                (DateTime?)window.GetType().GetProperty("ScheduledDate")!.GetValue(window))).ToList();
    }

    private static void TestAttemptDates()
    {
        var config = new FlowGenerationConfig { StartTime = new(2025, 11, 24), EndTime = new(2026, 1, 5) };
        var request = Request(config, [Rule(1, false, 2, 60, 4)]);
        var before = JsonSerializer.Serialize(request);
        var windows = Windows(request, new DayRandom(1, 24, 25, 30, 1, 5, 6, 31));
        Check(windows.Count == 9, "首尾月份应跳过范围外尝试，不能各补满4次");
        Check(windows.Where(window => window.Start.Month == 11).Select(window => window.Date?.Day).SequenceEqual(new int?[] { 24, 25, 30 }), "首月采样日期未保留");
        Check(windows.Count(window => window.Start.Month == 12) == 4, "完整月份次数不能改变");
        Check(windows.Where(window => window.Start.Month == 1).Select(window => window.Date?.Day).SequenceEqual(new int?[] { 1, 5 }), "尾月采样日期未保留");
        Check(before == JsonSerializer.Serialize(request), "不得改写调用方配置");
        Console.WriteLine("PASS 首尾月份在整月尝试后过滤，完整月份保留次数");
    }

    private static void TestCalendarAndModes()
    {
        var rule = Rule(1, false, 2, 60, 4); rule.TradeWeekend = rule.TradeHoliday = false;
        var config = new FlowGenerationConfig { StartTime = new(2026, 1, 1), EndTime = new(2026, 1, 5) };
        var windows = Windows(Request(config, [rule]), new DayRandom(1, 2, 4, 5));
        Check(windows.Count == 1 && windows[0].Date == new DateTime(2026, 1, 5), "未勾选的节假日和周末不能重抽补足");
        config.EndTime = new(2026, 1, 3);
        Check(Windows(Request(config, [rule]), new DayRandom(1, 2, 3, 31)).Count == 0, "首尾月份没有合法日期应跳过");
        config.AllInMoney = 1000; config.LastMoney = 500; config.OpeningBalance = 10000;
        using (var scope = new SeedScope(41026))
        {
            var result = new FlowAutoGenerator().Generate(Request(config, [rule, Rule(2, true, 100, 500), Rule(3, false, 10, 100)]));
            Check(result.Records.Count > 0 && result.MinimumBalance >= -.009
                && !result.Records.Any(row => row.ExtraFields.GetValueOrDefault("__GeneratedSourceIndex") == "1"),
                "没有可用日期的首尾月份参照应跳过并继续生成其余项目");
        }
        config.StartTime = new(2025, 11, 24); config.EndTime = new(2025, 11, 30);
        foreach (var mode in new[] { 1, 2 })
        {
            config.SelectIndex = mode;
            Check(Windows(Request(config, [rule]), new DayRandom()).Count == 4, "显式按月模式不能减少次数");
        }
        Console.WriteLine("PASS 日期权限、没有合法日期及其他生成模式隔离");
    }

    private static void TestReportedConfiguration()
    {
        var fixture = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "partial-month-consumption.json"));
        var firstMonthCounts = new List<int>(); var totals = new HashSet<int>();
        foreach (var seed in new[] { 41026, 41027, 41028, 41029, 41030 })
        {
            var snapshot = JsonSerializer.Deserialize<FlowGenerationSnapshot>(fixture)!;
            var request = Request(snapshot.Config, snapshot.References.ToArray(), snapshot.ConstItems.ToArray(), interest: true);
            var before = JsonSerializer.Serialize(request);
            using var scope = new SeedScope(seed);
            var generator = new FlowAutoGenerator(); var result = generator.Generate(request);
            var consumers = result.Records.Where(row => row.ProductBrief == "消费").ToArray();
            var firstMonth = consumers.Count(row => row.AccountTime!.Value.Year == 2025 && row.AccountTime.Value.Month == 11);
            Check(firstMonth < 30, "首月7天仍被塞入完整44笔消费");
            var firstPeak = consumers.Where(row => row.AccountTime!.Value.Year == 2025 && row.AccountTime.Value.Month == 11)
                .GroupBy(row => row.AccountTime!.Value.Date).Select(group => group.Count()).DefaultIfEmpty(0).Max();
            for (var month = new DateTime(2025, 12, 1); month < new DateTime(2026, 11, 1); month = month.AddMonths(1))
                Check(consumers.Count(row => row.AccountTime!.Value.Year == month.Year && row.AccountTime.Value.Month == month.Month) == 44, "完整月份消费次数改变");
            Check(Math.Abs(result.IncomeTotal - 300000) < 5.01 && Math.Abs(result.ExpenseTotal - 260000) < 5.01,
                "消费减少后的差额须在现有转账范围内完成收口");
            Check(Math.Abs(result.FinalBalance - result.OpeningBalance - 40000) < .01 && result.MinimumBalance >= -.009, "期末或最低余额错误");
            Check(result.Records.Count(row => row.ProductBrief == "短信服务费") == 12, "固定日期项目次数改变");
            foreach (var row in result.Records.Where(row => row.ExtraFields.GetValueOrDefault("__GeneratedSourceKind") == "Reference"))
            {
                var rule = request.References.Single(rule => rule.Index.ToString() == row.ExtraFields["__GeneratedSourceIndex"]);
                Check(Math.Abs(row.TradeMoney!.Value) >= rule.MinMoney - .009 && Math.Abs(row.TradeMoney.Value) <= rule.MaxMoney + .009,
                    "金额超出原参照范围");
            }
            var corrected = generator.ApplyFinalBalanceCorrection(request, result);
            Check(corrected.Records.Count(row => row.ProductBrief == "消费") == consumers.Length, "最终收口重新补回消费次数");
            Check(before == JsonSerializer.Serialize(request), "实际配置被改写");
            firstMonthCounts.Add(firstMonth); totals.Add(result.Records.Count);
            Console.WriteLine($"  partial seed={seed} rows={result.Records.Count} consumption={consumers.Length} first7days={firstMonth} peak={firstPeak} final={result.FinalBalance:F2}");
        }
        Check(firstMonthCounts.Distinct().Count() > 1 && totals.Count > 1, "首月次数和总条数应随随机样本变化");
        Console.WriteLine("PASS 截图48条参照配置：日期、金额收口、固定项目及多种子变化");
    }

    private static void TestFallback()
    {
        var config = new FlowGenerationConfig { StartTime = new(2025, 11, 24), EndTime = new(2026, 1, 5) };
        var rule = Rule(1, false, 100, 200, 40);
        var request = Request(config, [rule]); var start = config.StartTime.Date; var end = config.EndTime.Date.AddDays(1).AddTicks(-1);
        foreach (var seed in new[] { 1, 2, 3 })
        {
            var expected = Windows(request, new Random(seed));
            var rows = new List<FlowRecord>();
            var state = Activator.CreateInstance(typeof(FlowAutoGenerator).GetNestedType("NativeScheduleState", BindingFlags.NonPublic)!, [0])!;
            typeof(FlowAutoGenerator).GetMethod("GenerateBudgetFallbackRequiredReferences", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [request, start, end, seed, new Random(seed), rows, state]);
            Check(rows.Count == expected.Count && rows.Count(row => row.AccountTime!.Value.Month == 12) == 40, "备用分支重新补满首尾月份次数");
            foreach (var month in new[] { 11, 1 })
                Check(rows.Where(row => row.AccountTime!.Value.Month == month).Select(row => row.AccountTime!.Value.Date).Order()
                    .SequenceEqual(expected.Where(window => window.Start.Month == month).Select(window => window.Date!.Value).Order()), "备用分支丢失整月尝试选中的日期");
        }
        Console.WriteLine("PASS 备用生成分支沿用同一份次数和采样日期计划");
    }

    public static void CompareScope(string baselinePath, string path)
    {
        var comparisons = new SortedDictionary<string, ScopeComparison>();
        var context = new AssemblyLoadContext("ccb-before-change", isCollectible: true);
        var baseline = context.LoadFromAssemblyPath(Path.GetFullPath(baselinePath));
        var probe = Request(new FlowGenerationConfig { StartTime = new(2025, 11, 24), EndTime = new(2025, 11, 30) },
            [Rule(1, false, 2, 60, 44)]);
        int CountPlan(object input, Assembly assembly)
        {
            var plans = (IEnumerable)assembly.GetType(typeof(FlowAutoGenerator).FullName!)!
                .GetMethod("CreateCcbRequiredPlans", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, [input, probe.Config.StartTime.Date, probe.Config.EndTime.Date.AddDays(1).AddTicks(-1), new Random(1)])!;
            return plans.Cast<object>().Sum(plan => (int)plan.GetType().GetProperty("Count")!.GetValue(plan)!);
        }
        var originalCount = CountPlan(ScopeInput(probe, baseline), baseline);
        var updatedCount = CountPlan(probe, typeof(FlowAutoGenerator).Assembly);
        Check(originalCount == 44 && updatedCount < 44, "必须对比修改前后不同的构建，防止误用同一份程序集");
        Console.WriteLine($"CCB_PARTIAL_PLAN original={originalCount} updated={updatedCount}");
        var banks = new[] { "LegacyPersonalBankIds", "LegacyCorporateBankIds" }.SelectMany(field =>
            ((IReadOnlyDictionary<string, long>)typeof(MainViewModel).GetField(field, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!)
            .Select(pair => new Bank { Id = pair.Value, Name = pair.Key, Type = field.Contains("Personal") ? BankTypes.Personal : BankTypes.Corporate }));
        foreach (var bank in banks)
        foreach (var mode in new[] { 0, 1, 2 })
        foreach (var seed in new[] { 41026, 41027 })
        {
            if (ConstructionBankGenerationPolicy.AppliesTo(bank) && mode == 0) continue;
            var config = new FlowGenerationConfig { SelectIndex = mode, StartTime = new(2025, 11, 24), EndTime = new(2026, 1, 24),
                OpeningBalance = 100000, AllInMoney = 6000, LastMoney = 1000,
                MinInMoneyMonth2 = 2000, MaxInMoneyMonth2 = 2000, MinOutMoneyMonth2 = 0, MaxOutMoneyMonth2 = 5000 };
            foreach (var month in new[] { new DateTime(2025, 11, 1), new DateTime(2025, 12, 1), new DateTime(2026, 1, 1) })
                config.MonthGenData.Add(new MonthGenerateRule { StartTime = month, EndTime = month.AddMonths(1).AddDays(-1), InMoney = 2000, OutMoney = month.Month == 1 ? 1000 : 2000 });
            var request = Request(config, [Rule(1, true, 500, 1500), Rule(2, false, 10, 2000), Rule(3, false, 10, 80, 4)], bank: bank);
            using var scope = new SeedScope(seed);
            var key = $"{bank.Id}/{mode}/{seed}";
            var current = ScopeResult(request, typeof(FlowAutoGenerator).Assembly);
            var original = ScopeResult(request, baseline);
            comparisons[key] = new ScopeComparison(current, original);
        }
        File.WriteAllText(path, JsonSerializer.Serialize(comparisons, new JsonSerializerOptions { WriteIndented = true }));
        var different = comparisons.Where(pair => !pair.Value.Equal).Select(pair => pair.Key).ToArray();
        Check(different.Length == 0, "隔离回归结果变化: " + string.Join(",", different));
        Console.WriteLine($"SCOPE_UNCHANGED {comparisons.Count}/{comparisons.Count} (same process, same seeds) -> {path}");
    }

    private static object ScopeInput(FlowAutoGenerationRequest request, Assembly assembly)
    {
        if (assembly == typeof(FlowAutoGenerator).Assembly) return request;
        var requestType = assembly.GetType(typeof(FlowAutoGenerationRequest).FullName!)!;
        var input = JsonSerializer.Deserialize(JsonSerializer.Serialize(request), requestType)!;
        var bank = requestType.GetProperty("Bank")!.GetValue(input);
        foreach (var method in new[] { "ConfigureFlowGenerationColumns", "ConfigureFlowRecordColumns" })
            assembly.GetType(typeof(MainViewModel).FullName!)!.GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [bank]);
        return input;
    }

    private sealed record ScopeComparison(string Current, string Original)
    {
        public bool Equal => Current == Original;
    }

    private static string ScopeResult(FlowAutoGenerationRequest request, Assembly assembly)
    {
        try
        {
            var generatorType = assembly.GetType(typeof(FlowAutoGenerator).FullName!)!;
            var input = ScopeInput(request, assembly);
            var generator = Activator.CreateInstance(generatorType);
            var result = generatorType.GetMethod("Generate")!.Invoke(generator, [input])!;
            result = generatorType.GetMethod("ApplyFinalBalanceCorrection")!.Invoke(generator, [input, result])!;
            var resultType = result.GetType();
            var rows = ((IEnumerable)resultType.GetProperty("Records")!.GetValue(result)!).Cast<object>();
            var serialized = JsonSerializer.Serialize(new
            {
                Totals = new[] { "OpeningBalance", "IncomeTotal", "ExpenseTotal", "FinalBalance", "MinimumBalance" }.Select(name => resultType.GetProperty(name)!.GetValue(result)),
                Rows = rows.Select(row => new
                {
                    Time = row.GetType().GetProperty("AccountTime")!.GetValue(row), Money = row.GetType().GetProperty("TradeMoney")!.GetValue(row),
                    Kind = ((IReadOnlyDictionary<string, string>)row.GetType().GetProperty("ExtraFields")!.GetValue(row)!).GetValueOrDefault("__GeneratedSourceKind"),
                    Source = ((IReadOnlyDictionary<string, string>)row.GetType().GetProperty("ExtraFields")!.GetValue(row)!).GetValueOrDefault("__GeneratedSourceIndex")
                })
            });
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serialized)));
        }
        catch (Exception error)
        {
            while (error is TargetInvocationException { InnerException: not null }) error = error.InnerException;
            return "ERROR " + error.GetType().Name + ": " + error.Message;
        }
    }

    private sealed class DayRandom(params int[] days) : Random
    {
        private int index;
        public override int Next(int maxValue) => index < days.Length ? days[index++] - 1 : 0;
    }

    private sealed class SeedScope : IDisposable
    {
        private readonly string? previous = Environment.GetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED");
        public SeedScope(int seed) => Environment.SetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED", seed.ToString(CultureInfo.InvariantCulture));
        public void Dispose() => Environment.SetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED", previous);
    }
}
