using System.Reflection;
using System.Text.Json;
using SpeedEmulator.Models;
using SpeedEmulator.Services;
using SpeedEmulator.ViewModels;

var tests = new (string Name, Action Run)[]
{
    ("勾选为允许、普通工作日始终可选、重合日期分别满足两个开关", TestCalendar),
    ("未设置的开关按界面未勾选处理", TestUnsetFlags),
    ("固定日期与普通参照均遵守开关，候选缓存不串用", TestCandidateCache),
    ("随机重试耗尽后也不能退回被禁止日期", TestRandomFallback),
    ("旧版前后挪动日期同样过滤节假日", TestLegacyMoves),
    ("个人建行截图首尾月份不补满次数，完整月份及日期许可保留", TestCcbEndingMonth),
    ("34类银行、3种分配模式、4种开关组合均使用统一日期许可", TestBankMatrix),
    ("34类银行三种模式下固定日期按开关顺延，保留金额次数", TestFixedProjects),
    ("固定日期顺延覆盖节假日、跨月、重复次数及五种模式", TestFixedOccurrences),
    ("参照优先及余额修正保留顺延后的固定日期", TestFixedPriority),
    ("2027年官方节假日及调休周末遵循开关", TestHolidayCalendar2027)
};
if (args.Contains("--fixed-rollover"))
    tests = tests.Where(test => test.Name.Contains("固定日期", StringComparison.Ordinal)
        || test.Name.Contains("参照优先", StringComparison.Ordinal)).ToArray();
var failed = 0;
foreach (var (name, run) in tests)
{
    try { run(); Console.WriteLine("PASS " + name); }
    catch (Exception error) { failed++; Console.Error.WriteLine($"FAIL {name}: {error}"); }
}
Console.WriteLine($"{tests.Length - failed}/{tests.Length} calendar tests passed.");
return failed == 0 ? 0 : 1;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static GenerateReferenceRule Rule(int index, bool income, bool? weekend, bool? holiday, int monthly = 0) => new()
{
    Index = index, IsCheck = true, IncomeAttribute = income ? "收入" : "支出",
    MinMoney = income ? 300 : 10, MaxMoney = income ? 1200 : 200,
    FloutLength = 0, PercentMonth = monthly, StartDay = 9, EndDay = 20,
    TradeWeekend = weekend, TradeHoliday = holiday, ProductBrief = "日历测试", OppositeUsername = "TEST-ONLY"
};

static IEnumerable<(bool Weekend, bool Holiday)> Flags() =>
    new[] { (false, false), (false, true), (true, false), (true, true) };

static void TestCalendar()
{
    var weekday = new DateTime(2025, 10, 9);
    var holiday = new DateTime(2025, 10, 2);
    var weekend = new DateTime(2025, 10, 18);
    var overlap = new DateTime(2025, 10, 4);
    foreach (var flags in Flags())
    {
        foreach (var rule in new FlowRuleBase[]
        {
            Rule(1, false, flags.Weekend, flags.Holiday),
            new GenerateConstRule { TradeWeekend = flags.Weekend, TradeHoliday = flags.Holiday }
        })
        foreach (var filter in new Func<DateTime, FlowRuleBase, bool>[]
        {
            FlowGenerationCalendar.IsDateAllowed, ReferenceNaturalGenerationPolicy.IsReferenceDateAllowed,
            ConstructionBankGenerationPolicy.IsReferenceDateAllowed, IcbcGenerationPolicy.IsReferenceDateAllowed
        })
        {
            Check(filter(weekday, rule), "勾选不能排除普通工作日");
            Check(filter(holiday, rule) == flags.Holiday, "工作日节假日的许可错误");
            Check(filter(weekend, rule) == flags.Weekend, "普通周末的许可错误");
            Check(filter(overlap, rule) == (flags.Weekend && flags.Holiday), "周末与节假日重合须两个开关都允许");
        }
    }
}

static void TestUnsetFlags()
{
    var rule = Rule(1, false, null, null);
    Check(FlowGenerationCalendar.IsDateAllowed(new(2026, 1, 5), rule), "空开关不能禁用普通工作日");
    Check(!FlowGenerationCalendar.IsDateAllowed(new(2026, 1, 1), rule), "空节假日开关不能视为已勾选");
    Check(!FlowGenerationCalendar.IsDateAllowed(new(2026, 1, 4), rule), "空周末开关不能视为已勾选");
}

static void TestCandidateCache()
{
    var type = typeof(FlowAutoGenerator).GetNestedType("NativeScheduleState", BindingFlags.NonPublic)!;
    var method = type.GetMethod("GetCandidateDates")!;
    var rule = Rule(1, false, false, false);
    var fixedRule = new GenerateConstRule { Index = 1, StartDay = 9, EndDay = 20, TradeWeekend = false, TradeHoliday = false };
    foreach (var fixedFirst in new[] { false, true })
    {
        var state = Activator.CreateInstance(type, [0])!;
        IReadOnlyList<DateTime> Dates(FlowRuleBase source) => (IReadOnlyList<DateTime>)method.Invoke(state,
            [new DateTime(2026, 1, 1), new DateTime(2026, 1, 7), source])!;
        if (fixedFirst) Dates(fixedRule); else Dates(rule);
        Check(Dates(fixedRule).Select(date => date.Day).SequenceEqual(new[] { 5, 6, 7 }), "固定日期候选不得放行未允许的周末或节假日");
        Check(Dates(rule).Select(date => date.Day).SequenceEqual(new[] { 5, 6, 7 }), "候选缓存使固定项目与普通参照串用日期");
        var permitted = fixedRule.Clone(); permitted.TradeWeekend = permitted.TradeHoliday = true;
        Check(Dates(permitted).Count == 7 && Dates(rule).Count == 3, "不同日期许可不能共享错误候选缓存");
    }
}

static MethodInfo Method(string name) => typeof(FlowAutoGenerator).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic)!;

static void TestRandomFallback()
{
    var rule = Rule(1, false, false, false);
    var time = (DateTime)Method("PickTime").Invoke(null,
        [new DateTime(2026, 1, 1), new DateTime(2026, 1, 5, 23, 59, 59), rule, new FirstDateRandom()])!;
    Check(time.Date == new DateTime(2026, 1, 5) && time.Hour is >= 9 and <= 20, "随机重试后的日期或时段越界");
    try
    {
        Method("PickTime").Invoke(null, [new DateTime(2026, 1, 1), new DateTime(2026, 1, 4, 23, 59, 59), rule, new FirstDateRandom()]);
    }
    catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException)
    {
        return;
    }
    throw new InvalidOperationException("没有合法日期时不能用随机兜底伪造日期");
}

static void TestLegacyMoves()
{
    var rule = Rule(1, false, false, false);
    var before = Method("PickLatestRuleTimeBefore").Invoke(null,
        [rule, new DateTime(2026, 1, 1), new DateTime(2026, 1, 5), new HashSet<DateTime>(), new Random(21), 0]);
    var after = Method("PickLatestRuleTimeAfter").Invoke(null,
        [rule, new DateTime(2026, 1, 1), new DateTime(2026, 1, 4, 23, 59, 59), new HashSet<DateTime>(), new Random(21), 0]);
    Check(before is null && after is null, "日期修复不能挪入被禁止的节假日或周末");
}

static Bank[] Banks() => new[] { "LegacyPersonalBankIds", "LegacyCorporateBankIds" }.SelectMany(field =>
    ((IReadOnlyDictionary<string, long>)typeof(MainViewModel).GetField(field, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!)
    .Select(pair => new Bank { Id = pair.Value, Name = pair.Key, Type = field.Contains("Personal") ? BankTypes.Personal : BankTypes.Corporate })).ToArray();

static FlowGenerationConfig Config(int mode = 0) => new()
{
    StartTime = new(2026, 1, 1), EndTime = new(2026, 1, 31), OpeningBalance = 1000000,
    AllInMoney = 10000, LastMoney = 5000, SelectIndex = mode,
    MinInMoneyMonth2 = 10000, MaxInMoneyMonth2 = 10000, MinOutMoneyMonth2 = 5000, MaxOutMoneyMonth2 = 5000,
    MonthGenData = [new MonthGenerateRule { StartTime = new(2026, 1, 1), EndTime = new(2026, 1, 31), InMoney = 10000, OutMoney = 5000 }]
};

static FlowAutoGenerationRequest Request(Bank bank, FlowGenerationConfig config, GenerateReferenceRule[] rules, GenerateConstRule[]? fixedRules = null) => new()
{
    Bank = bank, BankUser = new BankUser { Id = 990008, BankId = bank.Id, BankName = bank.Name, AutoCalculateInterest = false },
    Config = config, References = rules, ConstItems = fixedRules ?? []
};

static void Validate(FlowAutoGenerationRequest request, FlowAutoGenerationResult result)
{
    Check(result.Records.Count > 0, "未生成任何测试数据");
    foreach (var row in result.Records.Where(row => row.ExtraFields.GetValueOrDefault("__GeneratedSourceKind") == "Reference"))
    {
        var rule = request.References.Single(rule => rule.Index.ToString() == row.ExtraFields["__GeneratedSourceIndex"]);
        Check(row.AccountTime is { } date && date.Date >= request.Config.StartTime.Date && date.Date <= request.Config.EndTime.Date
            && FlowGenerationCalendar.IsDateAllowed(date, rule), $"{request.Bank.Name}的模式{request.Config.SelectIndex}生成了被排除日期：{row.AccountTime}");
        Check(row.AccountTime!.Value.Hour >= rule.StartDay && row.AccountTime.Value.Hour <= rule.EndDay, "交易时段越界");
        var amount = Math.Abs(row.TradeMoney ?? 0);
        Check(amount >= rule.MinMoney - .009 && amount <= rule.MaxMoney + .009, "日期调整改变了金额范围");
    }
    Check(result.MinimumBalance >= -.009, "生成出现负余额");
}

static void TestCcbEndingMonth()
{
    var config = Config(); config.StartTime = new(2025, 11, 4); config.EndTime = new(2026, 12, 4);
    config.AllInMoney = 100000; config.LastMoney = 5000;
    var monthly = Rule(1, false, true, true, 1); monthly.MinMoney = 2; monthly.MaxMoney = 60;
    var request = Request(new Bank { Id = 8, Name = "建行", Type = BankTypes.Personal }, config,
        [monthly, Rule(2, false, true, true), Rule(3, true, true, true)]);
    using var seed = new CalendarSeed(44061);
    var result = new FlowAutoGenerator().Generate(request); Validate(request, result);
    var required = result.Records.Where(row => row.ExtraFields.GetValueOrDefault("__GeneratedSourceKind") == "Reference"
        && row.ExtraFields.GetValueOrDefault("__GeneratedSourceIndex") == "1").ToArray();
    Check(required.Length is >= 12 and <= 14
        && required.GroupBy(row => (row.AccountTime!.Value.Year, row.AccountTime.Value.Month)).All(group => group.Count() == 1), "首尾月份不得补满，完整月份不能漏次数");
    for (var month = new DateTime(2025, 12, 1); month < new DateTime(2026, 12, 1); month = month.AddMonths(1))
        Check(required.Count(row => row.AccountTime!.Value.Year == month.Year && row.AccountTime.Value.Month == month.Month) == 1, "完整月份次数丢失");
}

static void TestBankMatrix()
{
    var count = 0;
    var failures = new List<string>();
    foreach (var bank in Banks())
    foreach (var mode in new[] { 0, 1, 2 })
    foreach (var flags in Flags())
    {
        try
        {
            using var seed = new CalendarSeed(73061);
            var request = Request(bank, Config(mode), [Rule(1, true, flags.Weekend, flags.Holiday), Rule(2, false, flags.Weekend, flags.Holiday)]);
            var before = JsonSerializer.Serialize(request);
            var result = new FlowAutoGenerator().Generate(request); Validate(request, result);
            Check(JsonSerializer.Serialize(request) == before, "生成修改了原配置");
            count++;
        }
        catch (Exception error) { failures.Add($"{bank.Name}/mode={mode}/weekend={flags.Weekend}/holiday={flags.Holiday}: {error.Message}"); }
    }
    Console.WriteLine($"  Bank matrix: {count}/408 successful");
    Check(failures.Count == 0, string.Join(Environment.NewLine, failures));
}

static void TestFixedProjects()
{
    var count = 0;
    foreach (var bank in Banks())
    foreach (var mode in new[] { 0, 1, 2 })
    foreach (var flags in Flags())
    {
        using var seed = new CalendarSeed(73062);
        var config = Config(mode); config.StartTime = new(2026, 8, 1); config.EndTime = new(2026, 8, 31);
        config.AllInMoney = config.LastMoney = 2000;
        config.MinInMoneyMonth1 = config.MaxInMoneyMonth1 = config.MinInMoneyMonth2 = config.MaxInMoneyMonth2 = 2000;
        config.MinOutMoneyMonth1 = config.MaxOutMoneyMonth1 = config.MinOutMoneyMonth2 = config.MaxOutMoneyMonth2 = 0;
        config.MonthGenData = [new MonthGenerateRule { StartTime = config.StartTime, EndTime = config.EndTime, InMoney = 2000, OutMoney = 0 }];
        var rule = new GenerateConstRule { Index = 1, IsCheck = true, IncomeAttribute = "收入", MinMoney = 1000, MaxMoney = 1000,
            FloutLength = 0, FixDay = "1", ReCnt = "2", StartDay = 9, EndDay = 20, TradeWeekend = flags.Weekend, TradeHoliday = flags.Holiday };
        var request = Request(bank, config, [], [rule]); var before = JsonSerializer.Serialize(request);
        var result = new FlowAutoGenerator().Generate(request);
        var expected = new DateTime(2026, 8, flags.Weekend ? 1 : 3);
        Check(result.Records.Count == 2 && result.Records.All(row => row.AccountTime!.Value.Date == expected && row.TradeMoney == 1000
            && row.AccountTime.Value.Hour is >= 9 and <= 20), $"{bank.Name}/mode={mode} 固定日、次数、时段或金额错误");
        Check(before == JsonSerializer.Serialize(request), "不得修改调用方开关或规则");
        count++;
    }
    Console.WriteLine($"  Fixed bank matrix: {count}/408 successful");
}

static void TestFixedOccurrences()
{
    var cases = new[]
    {
        ("周末顺延", "1", false, true, "", new DateTime(2026,8,1), new DateTime(2026,8,31), new[] { new DateTime(2026,8,3) }),
        ("周末允许", "1", true, false, "", new DateTime(2026,8,1), new DateTime(2026,8,31), new[] { new DateTime(2026,8,1) }),
        ("元旦及周末连续顺延", "1", false, false, "", new DateTime(2026,1,1), new DateTime(2026,1,31), new[] { new DateTime(2026,1,5) }),
        ("2027年元旦顺延", "1", false, false, "1", new DateTime(2027,1,1), new DateTime(2027,1,31), new[] { new DateTime(2027,1,4) }),
        ("2027年春节及调休周日顺延", "5", false, false, "1", new DateTime(2027,2,1), new DateTime(2027,2,28), new[] { new DateTime(2027,2,15) }),
        ("仅允许周末", "1", true, false, "1", new DateTime(2026,1,1), new DateTime(2026,1,31), new[] { new DateTime(2026,1,4) }),
        ("仅允许节假日", "3", false, true, "1", new DateTime(2026,1,1), new DateTime(2026,1,31), new[] { new DateTime(2026,1,5) }),
        ("两个都允许", "3", true, true, "1", new DateTime(2026,1,1), new DateTime(2026,1,31), new[] { new DateTime(2026,1,3) }),
        ("跨月保留两次", "31", false, false, "2", new DateTime(2026,1,31), new DateTime(2026,2,5), new[] { new DateTime(2026,2,2), new DateTime(2026,2,2) }),
        ("区间内休息日顺延且不丢次数", "1-2", false, true, "2", new DateTime(2026,8,1), new DateTime(2026,8,4), new[] { new DateTime(2026,8,3), new DateTime(2026,8,3) }),
        ("顺延超出总结束日期跳过", "1", false, false, "1", new DateTime(2026,8,1), new DateTime(2026,8,2), Array.Empty<DateTime>())
    };
    foreach (var (label, fixDay, weekend, holiday, repeat, start, end, expected) in cases)
    {
        var rule = new GenerateConstRule { FixDay = fixDay, ReCnt = repeat, StartDay = 9, EndDay = 20, TradeWeekend = weekend, TradeHoliday = holiday };
        var before = JsonSerializer.Serialize(rule);
        var actual = Occurrences(rule, start, end);
        Check(actual.SequenceEqual(expected), label + ": " + string.Join(",", actual.Select(day => day.ToString("yyyy-MM-dd"))));
        var ccb = CcbOccurrences(rule, start, end);
        Check(ccb.SequenceEqual(expected), "建行" + label + ": " + string.Join(",", ccb.Select(day => day.ToString("yyyy-MM-dd"))));
        Check(before == JsonSerializer.Serialize(rule), "日期计算不得改写开关");
    }
    foreach (var mode in new[] { "*", "+", "=" })
    {
        var rule = new GenerateConstRule { FixDay = mode, ReCnt = "2", StartDay = 9, EndDay = 20, TradeWeekend = false, TradeHoliday = false };
        var actual = Occurrences(rule, new(2026, 8, 1), new(2026, 8, 4));
        Check(actual.Count == (mode == "=" ? 8 : 2) && actual.All(day => day.Day is 3 or 4), "模式" + mode + "顺延后不应减次数或回到周末");
        var ccb = CcbOccurrences(rule, new(2026, 8, 1), new(2026, 8, 4));
        Check(ccb.Count == (mode == "=" ? 8 : 2) && ccb.All(day => day.Day is 3 or 4), "建行模式" + mode + "顺延次数或日期错误");
    }

    static IReadOnlyList<DateTime> Occurrences(GenerateConstRule rule, DateTime start, DateTime end)
    {
        var type = typeof(FlowAutoGenerator).GetNestedType("NativeScheduleState", BindingFlags.NonPublic)!;
        return (IReadOnlyList<DateTime>)Method("ResolveNativeFixedOccurrences").Invoke(null,
            [rule, start, end, new Random(73063), Activator.CreateInstance(type, [0])!, new Dictionary<DateTime, int>()])!;
    }

    static IReadOnlyList<DateTime> CcbOccurrences(GenerateConstRule source, DateTime start, DateTime end)
    {
        var rule = source.Clone(); rule.Index = 1; rule.IsCheck = true; rule.IncomeAttribute = "收入";
        rule.MinMoney = rule.MaxMoney = 1000; rule.FloutLength = 0;
        var bank = Banks().Single(bank => bank.Name == "建行");
        var config = Config(); config.StartTime = start; config.EndTime = end;
        var request = Request(bank, config, [], [rule]);
        var normalizedEnd = end.Date.AddDays(1).AddSeconds(-1);
        var plans = (System.Collections.IEnumerable)Method("CreateCcbRequiredPlans").Invoke(null, [request, start, normalizedEnd, new Random(73063)])!;
        var dates = new List<DateTime>();
        foreach (var plan in plans.Cast<object>())
        foreach (var window in ((System.Collections.IEnumerable)plan.GetType().GetProperty("Windows")!.GetValue(plan)!).Cast<object>())
            dates.Add((DateTime)(window.GetType().GetProperty("ScheduledDate")!.GetValue(window)
                ?? window.GetType().GetProperty("Start")!.GetValue(window)!));
        if (dates.Count > 0)
        {
            config.AllInMoney = config.LastMoney = dates.Count * 1000;
            var result = new FlowAutoGenerator().Generate(request);
            Check(result.Records.Count == dates.Count && result.Records.All(row => row.AccountTime is { } time
                && FlowGenerationCalendar.IsDateAllowed(time, source) && row.TradeMoney == 1000), "建行实际生成不应改次数、金额或回到禁止日期");
        }
        return dates.Select(date => date.Date).ToArray();
    }
}

static void TestFixedPriority()
{
    foreach (var bank in Banks().Where(bank => bank.Name is "工行" or "建行" or "个人农商" or "民生对公"))
    {
        using var seed = new CalendarSeed(73064);
        var config = Config(); config.StartTime = new(2026, 8, 1); config.EndTime = new(2026, 8, 31);
        config.AllInMoney = 3000; config.LastMoney = 2000; config.OpeningBalance = 0;
        var rule = new GenerateConstRule { Index = 1, IsCheck = true, IncomeAttribute = "收入", MinMoney = 1000, MaxMoney = 1000,
            FloutLength = 0, FixDay = "1", ReCnt = "1", StartDay = 9, EndDay = 20, TradeWeekend = false, TradeHoliday = false };
        var request = Request(bank, config, [Rule(2, true, true, true, 1), Rule(3, false, true, true)], [rule]);
        var generator = new FlowAutoGenerator(); var result = generator.Generate(request);
        foreach (var actual in new[] { result, generator.ApplyNegativeBalanceCorrection(request, result), generator.ApplyFinalBalanceCorrection(request, result) })
        {
            var fixedRow = actual.Records.Single(row => row.ExtraFields.GetValueOrDefault("__GeneratedSourceKind") == "Const");
            Check(fixedRow.AccountTime!.Value.Date == new DateTime(2026, 8, 3) && fixedRow.TradeMoney == 1000, bank.Name + "参照优先或余额修正改变了顺延日期");
        }
    }
}

static void TestHolidayCalendar2027()
{
    Check(FlowGenerationCalendar.HasHolidayCalendar(2027), "明年必须有节假日日历");
    var periods = new[] { (new DateTime(2027,1,1),3), (new DateTime(2027,2,5),9), (new DateTime(2027,4,3),3),
        (new DateTime(2027,5,1),5), (new DateTime(2027,6,9),1), (new DateTime(2027,9,15),1), (new DateTime(2027,10,1),7) };
    var expected = periods.SelectMany(period => Enumerable.Range(0, period.Item2).Select(offset => period.Item1.AddDays(offset))).ToHashSet();
    for (var day = new DateTime(2027,1,1); day.Year == 2027; day = day.AddDays(1))
        Check(FlowGenerationCalendar.IsHoliday(day) == expected.Contains(day), "2027年假期边界错误: " + day.ToString("yyyy-MM-dd"));
    var fixedRule = new GenerateConstRule { TradeHoliday = false, TradeWeekend = false };
    Check(!FlowGenerationCalendar.IsDateAllowed(new(2027,2,14), fixedRule), "未允许周末时调休周日仍应排除");
    fixedRule.TradeWeekend = true;
    Check(FlowGenerationCalendar.IsDateAllowed(new(2027,2,14), fixedRule), "允许周末时调休周日可以生成");
}

sealed class FirstDateRandom : Random
{
    public override int Next(int minValue, int maxValue) => minValue;
}

sealed class CalendarSeed : IDisposable
{
    private readonly string? previous = Environment.GetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED");
    public CalendarSeed(int seed) => Environment.SetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED", seed.ToString());
    public void Dispose() => Environment.SetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED", previous);
}
