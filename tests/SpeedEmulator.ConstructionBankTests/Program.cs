using System.Globalization;
using System.Text.Json;
using SpeedEmulator.Models;
using SpeedEmulator.Services;

if (args.Contains("--scope-compare", StringComparer.Ordinal))
{
    CcbPartialMonthTests.CompareScope(args[^1], "tmp/ccb-scope-comparison-20261216.json");
    return 0;
}
if (args.Contains("--partial-month", StringComparer.Ordinal))
{
    CcbPartialMonthTests.Run();
    return 0;
}

if (args.Contains("--saved-config", StringComparer.Ordinal))
{
    TestSavedConfiguration(args.Contains("--vary-counts", StringComparer.Ordinal));
    return 0;
}
if (args.Contains("--large-budget", StringComparer.Ordinal))
{
    TestLargeTransferBudget();
    return 0;
}

var tests = new (string Name, Action Run)[]
{
    ("首尾不足整月不补满次数，截图配置及备用分支正确", CcbPartialMonthTests.Run),
    ("个人建行专用入口及四种参照日期组合", TestScopeAndCalendar),
    ("截图同结构20条参照：全区间、独立分布、日期、固定工资及预算", TestReportedRules),
    ("整数收入与整百转账遇到小数预算，含结息及修正仍可生成", TestMixedPrecisionReported),
    ("按月范围及按月明细也处理整数收入的小数预算", TestMixedPrecisionMonths),
    ("固定小数项目参与尾差基准，不破坏其金额", TestFixedFractionOffset),
    ("采样分层不阻止原始范围内可行的必现预算", TestFlexibleTail),
    ("离散金额完整一轮先覆盖各合法值再重复", TestDiscreteUniformity),
    ("两条同名扫码参照保持各自范围及小于10元金额", TestOverlappingRules),
    ("固定日期项目按开关顺延且次数不变", TestFixedDates),
    ("五种固定日期模式在按月生成时次数和日期正确", TestFixedModes),
    ("没有合法日期的每月必现项目明确报错", TestUnavailableDates),
    ("按月明细的金额、日期和次数不被重分配", TestMonthlyDetails),
    ("按月收支范围执行用户设置且修正后每月金额不漂移", TestMonthlyRanges),
    ("负余额修正只改合法时间并保留金额条数", TestNegativeCorrection),
    ("大额总进账的负余额修正不把收入堆到首日", TestIncomeDateConcentration),
    ("日期密度已满时自动补期初且不改金额日期", TestRepairExchange),
    ("利息重算后收支和末余额仍满足预算", TestInterest),
    ("总额不足时参照优先，明确月度预算模式仍保留硬约束", TestImpossibleBudget),
    ("相同种子可复现、不同种子有变化且不改配置", TestReproducibility),
    ("同配置可选明细条数动态，固定项目和必现次数不变", TestDynamicOptionalCounts),
    ("仅一个可选金额区间时也选择不同可行条数", TestSingleFamilyDynamicCounts),
    ("一分尾差可由三笔合法金额共同闭合", TestThreeRowCentClosure),
    ("一年期宽工资范围配置可完成负余额修正", TestWideSalaryYear),
    ("工资前支出可顺延，支出软密度限制不能阻断合法生成", TestExpenseDensityFallback),
    ("三千万元转账预算不放大小额消费笔数，40万及400万期末均可生成", TestLargeTransferBudget)
};
var failed = 0;
foreach (var test in tests)
{
    try { test.Run(); Console.WriteLine("PASS " + test.Name); }
    catch (Exception exception) { failed++; Console.Error.WriteLine($"FAIL {test.Name}: {exception}"); }
}
Console.WriteLine($"{tests.Length - failed}/{tests.Length} CCB tests passed.");
return failed == 0 ? 0 : 1;

static Bank Bank() => new() { Id = 8, Name = "建行", Type = BankTypes.Personal };
static GenerateReferenceRule Rule(int index, double min, double max, int precision, bool income = false) => new()
{
    Index = index, BankId = 8, IsCheck = true, IncomeAttribute = income ? "收入" : "支出",
    MinMoney = min, MaxMoney = max, FloutLength = precision, StartDay = 9, EndDay = 20,
    TradeWeekend = true, TradeHoliday = true, ProductBrief = "消费", TradePlace = "商户" + index
};
static FlowGenerationConfig Config(double income, double last = 1000) => new()
{
    StartTime = new DateTime(2024, 9, 20), EndTime = new DateTime(2026, 9, 23),
    OpeningBalance = 3518.25, AllInMoney = income, LastMoney = last
};
static FlowAutoGenerationRequest Request(FlowGenerationConfig config, IEnumerable<GenerateReferenceRule> rules,
    IEnumerable<GenerateConstRule>? constants = null, bool interest = false) => new()
{
    Bank = Bank(), BankUser = new BankUser { Id = 88, BankId = 8, BankName = "建行", AutoCalculateInterest = interest },
    Config = config, References = rules.ToArray(), ConstItems = constants?.ToArray() ?? [],
    InterestSetting = BankInterestSettingDefaults.CreateDefault(Bank())
};
static FlowAutoGenerationResult Generate(FlowAutoGenerationRequest request, int seed = 1301)
{
    var previous = Environment.GetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED");
    try
    {
        Environment.SetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED", seed.ToString());
        return new FlowAutoGenerator().Generate(request);
    }
    finally { Environment.SetEnvironmentVariable("SPEEDEMULATOR_FLOW_TEST_SEED", previous); }
}
static string Kind(FlowRecord row) => row.ExtraFields.GetValueOrDefault("__GeneratedSourceKind") ?? "";
static int Index(FlowRecord row) => int.Parse(row.ExtraFields["__GeneratedSourceIndex"], CultureInfo.InvariantCulture);
static List<FlowRecord> Source(FlowAutoGenerationResult result, int index, string kind = "Reference") =>
    result.Records.Where(row => Kind(row) == kind && Index(row) == index).ToList();
static void CheckMonthlyOccurrences(FlowAutoGenerationRequest request, FlowAutoGenerationResult result, GenerateReferenceRule rule)
{
    var rows = Source(result, rule.Index);
    for (var month = new DateTime(request.Config.StartTime.Year, request.Config.StartTime.Month, 1);
         month <= request.Config.EndTime.Date; month = month.AddMonths(1))
    {
        var actual = rows.Count(row => row.AccountTime!.Value.Year == month.Year && row.AccountTime.Value.Month == month.Month);
        var partial = request.Config.SelectIndex == 0
            && (request.Config.StartTime.Date > month || request.Config.EndTime.Date < month.AddMonths(1).AddDays(-1));
        Check(partial ? actual <= rule.PercentMonth : actual == rule.PercentMonth,
            $"第{rule.Index}行在{month:yyyy-MM}次数错误: {actual}/{rule.PercentMonth}, partial={partial}");
    }
}
static double Amount(FlowRecord row) => Math.Abs(row.TradeMoney ?? 0);
static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
static void Near(double expected, double actual, double tolerance = 0.01) =>
    Check(Math.Abs(expected - actual) <= tolerance, $"expected={expected:F2}, actual={actual:F2}");
static void Throws(Action action, string text)
{
    try { action(); } catch (InvalidOperationException exception) when (exception.Message.Contains(text)) { return; }
    throw new Exception("应明确报告: " + text);
}

static void Validate(FlowAutoGenerationRequest request, FlowAutoGenerationResult result,
    double incomeTolerance = 0.01, double expenseTolerance = 0.01)
{
    if (!FlowAutoGenerator.UsesReferencePriority(request.Config, result.Records))
    {
        Near(request.Config.AllInMoney, result.IncomeTotal, incomeTolerance);
        Near(request.Config.AllInMoney - request.Config.LastMoney, result.ExpenseTotal, expenseTolerance);
        Near(result.OpeningBalance + request.Config.LastMoney, result.FinalBalance);
    }
    foreach (var row in result.Records.Where(row => !FlowGeneratedRowKinds.IsSystemInterest(row)))
    {
        var rule = Kind(row) == "Const" ? (FlowRuleBase)request.ConstItems.Single(rule => rule.Index == Index(row))
            : request.References.Single(rule => rule.Index == Index(row));
        var time = row.AccountTime!.Value;
        Check(time.Date >= request.Config.StartTime.Date && time.Date <= request.Config.EndTime.Date, "日期越界");
        Check(time.Hour >= rule.StartDay && time.Hour <= rule.EndDay, "时段越界");
        if (rule is GenerateReferenceRule)
            Check(ConstructionBankGenerationPolicy.IsReferenceDateAllowed(time, rule), "参照落在未勾选日期");
        Check(Amount(row) >= rule.MinMoney - 0.009 && Amount(row) <= rule.MaxMoney + 0.009, "金额越界");
        var precision = rule.FloutLength ?? 0;
        if (precision > 0 && rule.MinMoney == rule.MaxMoney && Amount(row) == Math.Round(Amount(row))) precision = 0;
        var unit = precision < 0 ? Math.Pow(10, -precision) : Math.Pow(10, -precision);
        Near(Math.Round(Amount(row) / unit), Amount(row) / unit, 0.00001);
        if (precision != 0) Check((long)Math.Round(Amount(row) / unit) % 10 != 0, "既有指定位非零要求改变");
    }
}

static void TestScopeAndCalendar()
{
    Check(ConstructionBankGenerationPolicy.AppliesTo(Bank()), "个人建行应启用");
    var catalogCount = 0;
    var matchedCount = 0;
    foreach (var field in new[] { "LegacyPersonalBankIds", "LegacyCorporateBankIds" })
    {
        var bankIds = (IReadOnlyDictionary<string, long>)typeof(SpeedEmulator.ViewModels.MainViewModel)
            .GetField(field, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
        foreach (var pair in bankIds)
        {
            var bank = new Bank { Id = pair.Value, Name = pair.Key,
                Type = field.Contains("Personal", StringComparison.Ordinal) ? BankTypes.Personal : BankTypes.Corporate };
            var expected = bank.Type == BankTypes.Personal && bank.Name == "建行";
            Check(ConstructionBankGenerationPolicy.AppliesTo(bank) == expected, "全行目录入口误命中: " + bank.Name);
            catalogCount++;
            if (ConstructionBankGenerationPolicy.AppliesTo(bank)) matchedCount++;
        }
    }
    Check(matchedCount == 1, "全行目录只能命中个人建行");
    Console.WriteLine($"  isolation: {catalogCount} bank categories, {matchedCount} personal CCB match, {catalogCount - matchedCount} bypasses");
    foreach (var name in new[] { "微信", "支付宝", "农行", "招行", "交行", "中行", "建行对公", "个人农商" })
        Check(!ConstructionBankGenerationPolicy.AppliesTo(new Bank { Id = 8, Name = name, Type = BankTypes.Personal }), "不能按ID误命中: " + name);
    Check(!ConstructionBankGenerationPolicy.AppliesTo(new Bank { Name = "建行", Type = BankTypes.Corporate }), "建行对公不启用");
    var weekday = new DateTime(2025, 10, 9);
    var holiday = new DateTime(2025, 10, 2);
    var weekend = new DateTime(2025, 10, 18);
    foreach (var flags in new[] { (false, false), (true, false), (false, true), (true, true) })
    {
        var rule = Rule(1, 5, 50, 1); rule.TradeWeekend = flags.Item1; rule.TradeHoliday = flags.Item2;
        Check(ConstructionBankGenerationPolicy.IsReferenceDateAllowed(weekday, rule), "普通工作日不受勾选开关排除");
        Check(ConstructionBankGenerationPolicy.IsReferenceDateAllowed(holiday, rule) == flags.Item2, "节假日组合");
        Check(ConstructionBankGenerationPolicy.IsReferenceDateAllowed(weekend, rule) == flags.Item1, "周末组合");
    }
    Check(ConstructionBankGenerationPolicy.IsHoliday(new DateTime(2024, 2, 12)), "2024春节");
    Check(ConstructionBankGenerationPolicy.IsHoliday(new DateTime(2025, 10, 8)), "2025国庆中秋");
    Check(ConstructionBankGenerationPolicy.IsHoliday(new DateTime(2026, 2, 23)), "2026春节");
    Throws(() => ConstructionBankGenerationPolicy.IsHoliday(new DateTime(2030, 1, 1)), "尚未收录");
}

static FlowAutoGenerationRequest Reported(bool interest = false)
{
    var rules = new List<GenerateReferenceRule> { Rule(1, 5, 300, 2), Rule(2, 5, 300, 2), Rule(3, 50, 300, 2) };
    rules[2].PercentMonth = 1;
    for (var i = 4; i <= 14; i++)
    {
        var rule = Rule(i, 5000, 10000, i % 2 == 0 ? -2 : -3);
        rule.TradeHoliday = false; rule.EndDay = 18; rules.Add(rule);
    }
    rules.AddRange([Rule(15, 50, 1000, -1), Rule(16, 500, 8000, -2), Rule(17, 10, 200, -1),
        Rule(18, 5, 50, 1), Rule(19, 10, 300, 1), Rule(20, 5, 300, 2)]);
    var salary = new GenerateConstRule
    {
        Index = 1, IsCheck = true, IncomeAttribute = "收入", MinMoney = 8300, MaxMoney = 8700,
        FloutLength = 2, FixDay = "15", StartDay = 15, EndDay = 17,
        TradeHoliday = true, TradeWeekend = true, ProductBrief = "工资"
    };
    return Request(Config(203850.36, 5000), rules, [salary], interest);
}

static void TestReportedRules()
{
    var below10 = 0;
    var runs = Environment.GetEnvironmentVariable("SPEEDEMULATOR_CCB_STRESS") == "1" ? 100 : 5;
    for (var seed = 1301; seed < 1301 + runs; seed++)
    {
        var request = Reported(); var result = Generate(request, seed); Validate(request, result);
        Check(result.MinimumBalance >= -0.009, $"固定工资配置应完成负余额修正: seed={seed}, minimum={result.MinimumBalance:F2}");
        Check(Source(result, 1, "Const").Count == 24 && Source(result, 1, "Const").All(row => row.AccountTime!.Value.Day == 15), "24笔工资日期");
        CheckMonthlyOccurrences(request, result, request.References.Single(rule => rule.Index == 3));
        foreach (var rule in request.References)
            Check(Source(result, rule.Index).Count > 0, "漏掉勾选参照: " + rule.Index);
        foreach (var index in new[] { 1, 2, 20 })
        {
            var rows = Source(result, index);
            Check(rows.Any(row => Amount(row) > 250), "5~300不能压成30以下");
            Check(rows.Any(row => Amount(row) < 50), "下段覆盖");
            below10 += rows.Count(row => Amount(row) < 10);
            var histogram = new int[10];
            foreach (var row in rows) histogram[Math.Clamp((int)((Amount(row) - 5) / 29.5), 0, 9)]++;
            Check(histogram.Max() - histogram.Min() <= 2, "5~300等宽区间笔数不均衡");
        }
        Check(Source(result, 18).Any(row => Amount(row) < 10) && Source(result, 18).Any(row => Amount(row) > 40), "5~50完整上下段");
        var red = Source(result, 17);
        Check(red.Select(Amount).Distinct().Count() >= 15, "红包不能只剩10/20");
        var counts = red.GroupBy(Amount).Select(group => group.Count()).ToArray();
        Check(counts.Max() - counts.Min() <= 1, "红包合法值应均衡轮换");
        if (seed < 1306)
            Console.WriteLine($"  seed={seed} rows={result.Records.Count} red={red.Count}/{red.Select(Amount).Distinct().Count()} values below10={result.Records.Count(row => row.TradeMoney < 0 && Amount(row) < 10)} minBalance={result.MinimumBalance:F2}");
    }
    Check(below10 > 0, "5~300全局小于10元区间不能消失");
    Console.WriteLine($"  fixed salary: {runs} seeds succeeded");
}

static void TestLargeTransferBudget()
{
    var fixture = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "large-transfer-budget.json"));
    var totals = new HashSet<int>();
    foreach (var last in new[] { 400000d, 4000000d })
    foreach (var interest in new[] { false, true })
    foreach (var seed in new[] { 41026, 41027 })
    {
        var snapshot = JsonSerializer.Deserialize<FlowGenerationSnapshot>(fixture)!;
        var config = Config(35375000, last);
        config.StartTime = new DateTime(2025, 11, 24);
        config.EndTime = new DateTime(2026, 11, 24);
        config.OpeningBalance = 105801.03;
        var request = Request(config, snapshot.References, interest: interest);
        var before = JsonSerializer.Serialize(request);
        var result = Generate(request, seed);
        // Income references use ten-yuan steps. Interest rounding is compensated
        // through cent-precision expenses while the requested net stays exact.
        Validate(request, result, interest ? 5.01 : 0.01, interest ? 5.01 : 0.01);
        Check(!FlowAutoGenerator.UsesReferencePriority(config, result.Records), "可行大额配置不能回退为参照优先而丢失预算");
        Check(result.Records.Count < 10000, "小额消费不应膨胀成数十万笔");
        Check(result.MinimumBalance >= -0.009, "大额配置不能留下负余额");
        var transfers = result.Records.Where(row => row.TradeMoney < 0 && Amount(row) >= 30000).Sum(Amount);
        Check(transfers >= result.ExpenseTotal * 0.95, "大额支出应由大额转账参照承担");
        foreach (var rule in request.References)
        {
            var rows = Source(result, rule.Index);
            Check(rows.Count > 0, "不能丢弃勾选参照: " + rule.Index);
            if (rule.PercentMonth > 0)
                CheckMonthlyOccurrences(request, result, rule);
        }
        var small = Source(result, 60);
        Check(small.Count <= 732 && small.Select(Amount).Distinct().Count() == 17, "6～22元应保持合理笔数并覆盖完整整数区间");
        var broad = Source(result, 44);
        Check(broad.Any(row => Amount(row) < 35) && broad.Any(row => Amount(row) > 270), "5～300元参照仍需覆盖完整范围");
        Check(JsonSerializer.Serialize(request) == before, "不能改写客户生成配置");
        totals.Add(result.Records.Count);
        Console.WriteLine($"  large budget: seed={seed} last={last:F0} interest={interest} rows={result.Records.Count} small6to22={small.Count} transferShare={transfers / result.ExpenseTotal:P1}");
    }
    Check(totals.Count > 1, "大额配置生成笔数仍应动态");
}

static void TestDiscreteUniformity()
{
    var request = Request(Config(19000, 0), [Rule(1, 10, 200, -1), Rule(2, 100, 300, 2, true)]);
    var result = Generate(request); Validate(request, result);
    var rows = Source(result, 1);
    Check(rows.Select(Amount).Distinct().Count() == 18, "18个符合现有精度规则的红包金额均需出现");
    var counts = rows.GroupBy(Amount).Select(group => group.Count()).ToArray();
    Check(counts.Max() - counts.Min() <= 1, "离散合法值次数差不能超过1");
}

static FlowAutoGenerationRequest MixedPrecisionReported(bool interest)
{
    var options = new (double Min, double Max, int Precision, int Monthly, int Start, int End)[]
    {
        (5, 80, 0, 3, 9, 22), (2, 50, 0, 8, 8, 22), (200, 1000, 0, 1, 8, 22),
        (100, 200, 1, 2, 9, 22), (500, 3000, 0, 1, 9, 22), (2, 60, 0, 2, 9, 20),
        (2, 80, 0, 3, 9, 20), (150, 800, 2, 1, 9, 22), (2, 80, 0, 2, 9, 22),
        (100, 200, 1, 1, 19, 21), (20, 200, 0, 2, 9, 20), (5, 60, 0, 2, 9, 22),
        (2, 20, 0, 2, 9, 22), (8, 100, 2, 1, 9, 20), (5, 40, 2, 1, 9, 22),
        (2, 60, 0, 1, 9, 22), (5, 60, 0, 1, 8, 22), (12, 20, 0, 1, 7, 8),
        (15, 80, 0, 1, 9, 20), (3000, 30000, -2, 0, 9, 17), (3000, 30000, -2, 0, 9, 17)
    };
    var rules = options.Select((option, i) =>
    {
        var rule = Rule(i + 1, option.Min, option.Max, option.Precision, i is 4 or 20);
        rule.PercentMonth = option.Monthly; rule.StartDay = option.Start; rule.EndDay = option.End;
        return rule;
    }).ToArray();
    return Request(Config(203850.36, 5000), rules, interest: interest);
}

static void TestMixedPrecisionReported()
{
    var runs = Environment.GetEnvironmentVariable("SPEEDEMULATOR_CCB_STRESS") == "1" ? 100 : 5;
    foreach (var interest in new[] { false, true })
    for (var i = 0; i < runs; i++)
    {
        var request = MixedPrecisionReported(interest); var result = Generate(request, 41026 + i);
        Validate(request, result, 0.51, 0.51);
        foreach (var rule in request.References.Where(rule => rule.PercentMonth > 0))
            CheckMonthlyOccurrences(request, result, rule);
        Check(result.MinimumBalance >= -0.009, "新截图不能产生负余额");
        if (i == 0)
        {
            Console.WriteLine($"  mixed interest={interest} rows={result.Records.Count} income={result.IncomeTotal:F2} expense={result.ExpenseTotal:F2} final={result.FinalBalance:F2}");
            Validate(request, new FlowAutoGenerator().ApplyFinalBalanceCorrection(request, result), 0.51, 0.51);
        }
    }
    Console.WriteLine($"  mixed precision: {runs * 2} runs succeeded (interest on/off)");
}

static void TestMixedPrecisionMonths()
{
    foreach (var mode in new[] { 1, 2 })
    {
        var request = MixedPrecisionReported(false); var config = request.Config;
        config.SelectIndex = mode;
        config.MinInMoneyMonth2 = config.MinOutMoneyMonth2 = 5000;
        config.MaxInMoneyMonth2 = config.MaxOutMoneyMonth2 = 10000;
        if (mode == 2)
        {
            for (var i = 0; i < 25; i++)
            {
                var month = new DateTime(2024, 9, 1).AddMonths(i);
                config.MonthGenData.Add(new MonthGenerateRule
                {
                    StartTime = month, EndTime = month.AddMonths(1).AddDays(-1),
                    InMoney = i == 24 ? 8154.12 : 8154.01,
                    OutMoney = i == 24 ? 7954.12 : 7954.01
                });
            }
        }
        var result = Generate(request); Validate(request, result, 0.51, 0.51);
        Validate(request, new FlowAutoGenerator().ApplyFinalBalanceCorrection(request, result), 0.51, 0.51);
    }
}

static void TestFixedFractionOffset()
{
    var config = Config(1015.36, 500);
    config.StartTime = new DateTime(2025, 10, 1); config.EndTime = new DateTime(2025, 10, 31);
    var fixedRow = new GenerateConstRule
    {
        Index = 1, IsCheck = true, IncomeAttribute = "收入", MinMoney = 15.15, MaxMoney = 15.15,
        FloutLength = 2, FixDay = "15", StartDay = 9, EndDay = 17
    };
    var request = Request(config, [Rule(1, 100, 200, 0, true), Rule(2, 5, 50, 2)], [fixedRow]);
    var result = Generate(request); Validate(request, result, 0.51, 0.51);
    Near(1015.15, result.IncomeTotal);
    Near(15.15, Amount(Source(result, 1, "Const").Single()));
}

static void TestFlexibleTail()
{
    var config = Config(1000, 968);
    config.StartTime = new DateTime(2025, 10, 1); config.EndTime = new DateTime(2025, 10, 31);
    var expense = Rule(1, 5, 10, 0); expense.PercentMonth = 5;
    var request = Request(config, [expense, Rule(2, 100, 300, 2, true)]);
    var result = Generate(request); Validate(request, result);
    Check(Source(result, 1).Count == 5, "不能增删必现笔数解决采样约束");
    Near(32, Source(result, 1).Sum(Amount));
    Validate(request, new FlowAutoGenerator().ApplyFinalBalanceCorrection(request, result));
}

static void TestOverlappingRules()
{
    var a = Rule(1, 5, 50, 1); var b = Rule(2, 5, 300, 2);
    a.TradePlace = b.TradePlace = "扫码付款"; a.OppositeAccount = b.OppositeAccount = "1000107101";
    var request = Request(Config(120000, 1000), [a, b, Rule(3, 1000, 2000, 2, true)]);
    var result = Generate(request); Validate(request, result);
    foreach (var index in new[] { 1, 2 }) Check(Source(result, index).Any(row => Amount(row) < 10), "同名参照独立低段");
    Check(Source(result, 1).All(row => Amount(row) <= 50), "小区间不能借用大区间金额");
    Check(Source(result, 2).Any(row => Amount(row) > 250), "大区间高段必须存在");
}

static void TestFixedDates()
{
    var config = Config(1000, 1000); config.StartTime = new DateTime(2026, 8, 1); config.EndTime = new DateTime(2026, 8, 4);
    var fixedRow = new GenerateConstRule { Index = 1, IsCheck = true, IncomeAttribute = "收入", MinMoney = 1000,
        MaxMoney = 1000, FloutLength = 0, FixDay = "1", StartDay = 15, EndDay = 17, TradeHoliday = false, TradeWeekend = false };
    var request = Request(config, [], [fixedRow]);
    var result = Generate(request); Validate(request, result);
    Check(result.Records.Single().AccountTime!.Value.Date == new DateTime(2026, 8, 3), "固定日期项目必须顺延到允许日期");
}

static void TestUnavailableDates()
{
    var config = Config(100, 0); config.StartTime = config.EndTime = new DateTime(2025, 10, 1);
    config.SelectIndex = 1;
    var rule = Rule(1, 5, 50, 1); rule.PercentMonth = 1; rule.TradeHoliday = false;
    Throws(() => Generate(Request(config, [rule])), "没有符合");
}

static void TestFixedModes()
{
    var config = Config(144, 144); config.StartTime = new DateTime(2025, 1, 1); config.EndTime = new DateTime(2025, 2, 28);
    config.SelectIndex = 2;
    config.MonthGenData.Add(new MonthGenerateRule { StartTime = config.StartTime, EndTime = new DateTime(2025, 1, 31), InMoney = 75, OutMoney = 0 });
    config.MonthGenData.Add(new MonthGenerateRule { StartTime = new DateTime(2025, 2, 1), EndTime = config.EndTime, InMoney = 69, OutMoney = 0 });
    var rules = new[] { ("+", "59", 59), ("*", "3", 6), ("=", "1", 59), ("5-8", "4", 8), ("15", "6", 12) };
    var constants = rules.Select((item, i) => new GenerateConstRule
    {
        Index = i + 1, IsCheck = true, IncomeAttribute = "收入", MinMoney = 1, MaxMoney = 1,
        FloutLength = 0, FixDay = item.Item1, ReCnt = item.Item2, StartDay = 9, EndDay = 10,
        TradeWeekend = true, TradeHoliday = true
    }).ToArray();
    var request = Request(config, [], constants);
    var result = Generate(request); Validate(request, result);
    for (var i = 0; i < rules.Length; i++) Check(Source(result, i + 1, "Const").Count == rules[i].Item3, "固定模式次数改变: " + rules[i].Item1);
    Check(Source(result, 4, "Const").All(row => row.AccountTime!.Value.Day is >= 5 and <= 8), "日期区间模式越界");
    Check(Source(result, 5, "Const").All(row => row.AccountTime!.Value.Day == 15), "固定15日越界");
}

static void TestMonthlyDetails()
{
    var config = Config(4000, 1000); config.SelectIndex = 2;
    config.StartTime = new DateTime(2025, 1, 1); config.EndTime = new DateTime(2025, 2, 28);
    config.MonthGenData.Add(new MonthGenerateRule { StartTime = config.StartTime, EndTime = new DateTime(2025, 1, 31), InMoney = 2000, OutMoney = 1000 });
    config.MonthGenData.Add(new MonthGenerateRule { StartTime = new DateTime(2025, 2, 1), EndTime = config.EndTime, InMoney = 2000, OutMoney = 2000 });
    var request = Request(config, [Rule(1, 5, 50, 1), Rule(2, 100, 300, 2, true)]);
    var result = Generate(request); Validate(request, result);
    Near(2000, result.Records.Where(row => row.AccountTime!.Value.Month == 1 && row.TradeMoney > 0).Sum(row => row.TradeMoney ?? 0));
    Near(1000, -result.Records.Where(row => row.AccountTime!.Value.Month == 1 && row.TradeMoney < 0).Sum(row => row.TradeMoney ?? 0));
    Near(2000, -result.Records.Where(row => row.AccountTime!.Value.Month == 2 && row.TradeMoney < 0).Sum(row => row.TradeMoney ?? 0));
}

static void TestNegativeCorrection()
{
    var request = Request(Config(10000, 1000), [Rule(1, 5, 50, 1), Rule(2, 200, 300, 2, true)]);
    var original = Generate(request);
    foreach (var row in original.Records) row.AccountTime = row.TradeMoney < 0 ? new DateTime(2025, 1, 4, 9, 0, 0) : new DateTime(2025, 10, 18, 9, 0, 0);
    var amounts = original.Records.Select(row => row.TradeMoney).ToArray();
    var corrected = new FlowAutoGenerator().ApplyNegativeBalanceCorrection(request, original);
    Validate(request, corrected);
    Check(corrected.MinimumBalance >= -0.009, "应在合法日期内修正负余额");
    Check(corrected.Records.Count == original.Records.Count, "不能靠增删条数修正");
    Check(corrected.Records.Select(Amount).Order().SequenceEqual(original.Records.Select(Amount).Order()), "修正不能破坏金额分布");
    Check(amounts.SequenceEqual(original.Records.Select(row => row.TradeMoney)), "不修改源结果");
}

static void TestIncomeDateConcentration()
{
    var runs = Environment.GetEnvironmentVariable("SPEEDEMULATOR_CCB_STRESS") == "1" ? 100 : 5;
    for (var seed = 41026; seed < 41026 + runs; seed++)
    {
        var request = MixedPrecisionReported(true); request.Config.AllInMoney = 2003850.36;
        var result = Generate(request, seed); Validate(request, result, 0.51, 0.51);
        Check(result.MinimumBalance >= -0.009, "大额配置仍须消除负余额");
        var income = result.Records.Where(row => row.TradeMoney > 0 && !FlowGeneratedRowKinds.IsSystemInterest(row)).ToList();
        var dayCounts = income.GroupBy(row => row.AccountTime!.Value.Date).Select(group => group.Count()).ToArray();
        Check(dayCounts.Max() <= 2, $"同日普通收入不应由修正堆积: seed={seed}, max={dayCounts.Max()}");
        var months = income.GroupBy(row => row.AccountTime!.Value.ToString("yyyy-MM")).ToList();
        Check(months.Count >= 22, "收入仍应覆盖大部分配置月份");
        Check(months.Max(group => group.Sum(Amount)) / result.IncomeTotal < 0.15,
            $"不能把多个月的收入提前到一个月: seed={seed}, share={months.Max(group => group.Sum(Amount)) / result.IncomeTotal:P1}");
        foreach (var rule in request.References.Where(rule => rule.PercentMonth > 0))
            CheckMonthlyOccurrences(request, result, rule);
        if (seed == 41026)
        {
            var firstDate = result.Records.Min(row => row.AccountTime!.Value.Date);
            var firstIncome = income.Where(row => row.AccountTime!.Value.Date == firstDate).ToList();
            var largestAdvance = income.Max(row => (DateTime.Parse(row.ExtraFields["__CcbScheduledTime"], CultureInfo.InvariantCulture) - row.AccountTime!.Value).TotalDays);
            Console.WriteLine($"  concentration rows={result.Records.Count} maxIncomePerDay={dayCounts.Max()} firstDayIncomeCount={firstIncome.Count} firstDayIncome={firstIncome.Sum(Amount):F2} maxIncomeAdvanceDays={largestAdvance:F1} minBalance={result.MinimumBalance:F2}");
            var before = result.Records.Select(row => row.Clone()).ToArray();
            var corrected = new FlowAutoGenerator().ApplyNegativeBalanceCorrection(request, result);
            Validate(request, corrected, 0.51, 0.51);
            Check(corrected.Records.Count == before.Length, "二次修正不能增删条数");
            Check(before.Select(Amount).Order().SequenceEqual(corrected.Records.Select(Amount).Order()), "稳定结果修正不改金额");
        }
    }
    Console.WriteLine($"  concentration: {runs} seeds succeeded");
}

static void TestRepairExchange()
{
    var config = Config(240, 40); config.OpeningBalance = 0;
    config.StartTime = new DateTime(2025, 10, 18); config.EndTime = new DateTime(2025, 10, 19);
    var income = Rule(1, 10, 110, 0, true); income.PercentMonth = 4; income.EndDay = 10;
    var fixedExpense = new GenerateConstRule
    {
        Index = 1, IsCheck = true, IncomeAttribute = "支出", MinMoney = 200, MaxMoney = 200,
        FloutLength = 0, FixDay = "18", StartDay = 15, EndDay = 15
    };
    var request = Request(config, [income], [fixedExpense]);
    var rows = new List<FlowRecord>();
    foreach (var (amount, time) in new[]
    {
        (10d, new DateTime(2025, 10, 18, 9, 0, 0)), (20d, new DateTime(2025, 10, 18, 9, 10, 0)),
        (100d, new DateTime(2025, 10, 19, 9, 0, 0)), (110d, new DateTime(2025, 10, 19, 9, 10, 0)),
        (-200d, new DateTime(2025, 10, 18, 15, 0, 0))
    })
    {
        rows.Add(new FlowRecord
        {
            AccountTime = time, TradeMoney = amount,
            ExtraFields = new Dictionary<string, string>
            {
                ["__GeneratedSourceKind"] = amount > 0 ? "Reference" : "Const", ["__GeneratedSourceIndex"] = "1",
                ["__CcbStratumMin"] = amount > 0 ? "10" : "200", ["__CcbStratumMax"] = amount > 0 ? "110" : "200",
                ["__CcbWindowStart"] = config.StartTime.ToString("O"),
                ["__CcbWindowEnd"] = (amount > 0 ? config.EndTime : config.StartTime).AddDays(1).AddSeconds(-1).ToString("O"),
                ["__CcbFixedDate"] = (amount < 0).ToString(), ["__CcbScheduledTime"] = time.ToString("O")
            }
        });
    }
    var source = new FlowAutoGenerationResult
    {
        Records = rows, OpeningBalance = 0, IncomeTotal = 240, ExpenseTotal = 200, FinalBalance = 40,
        MinimumBalance = -170, RequiresOpeningBalanceCorrection = true, RequiredOpeningBalance = 170
    };
    var before = rows.Select(row => (row.AccountTime, row.TradeMoney)).ToArray();
    var result = new FlowAutoGenerator().ApplyNegativeBalanceCorrection(request, source); Validate(request, result);
    Check(result.MinimumBalance >= -0.009, "自动补初应消除固定支出造成的负余额");
    Check(result.Records.Count == 5 && result.Records.Select(row => row.TradeMoney).Order()
        .SequenceEqual(rows.Select(row => row.TradeMoney).Order()), "不能靠改金额和条数代替对调");
    Check(result.Records.Where(row => row.ExtraFields.GetValueOrDefault("__GeneratedSourceKind") == "Reference").All(row=>row.AccountTime!.Value.Date>=config.StartTime.Date&&row.AccountTime.Value.Date<=config.EndTime.Date), "只能在原交易窗口内提前收入");
    Check(Math.Abs(result.OpeningBalance)<.009,"有可提前的普通收入时不能补期初");
    Check(Source(result, 1, "Const").Single().AccountTime == new DateTime(2025, 10, 18, 15, 0, 0), "固定支出时间不动");
    Check(result.Records.Select(row => row.AccountTime).Distinct().Count() == 5, "对调不能制造重叠时间");
    Check(before.SequenceEqual(rows.Select(row => (row.AccountTime, row.TradeMoney))), "不修改源流水");
}

static void TestMonthlyRanges()
{
    var config = Config(4000, 1000); config.SelectIndex = 1;
    config.StartTime = new DateTime(2025, 1, 1); config.EndTime = new DateTime(2025, 2, 28);
    config.MinInMoneyMonth2 = 1500; config.MaxInMoneyMonth2 = 2500;
    config.MinOutMoneyMonth2 = 1000; config.MaxOutMoneyMonth2 = 2000;
    var request = Request(config, [Rule(1, 5, 50, 1), Rule(2, 100, 300, 2, true)]);
    var result = Generate(request); Validate(request, result);
    var corrected = new FlowAutoGenerator().ApplyFinalBalanceCorrection(request, result);
    foreach (var month in new[] { 1, 2 })
    {
        var income = result.Records.Where(row => row.AccountTime!.Value.Month == month && row.TradeMoney > 0).Sum(row => row.TradeMoney ?? 0);
        var expense = -result.Records.Where(row => row.AccountTime!.Value.Month == month && row.TradeMoney < 0).Sum(row => row.TradeMoney ?? 0);
        Check(income is >= 1500 and <= 2500 && expense is >= 1000 and <= 2000, "月度范围");
        Near(income, corrected.Records.Where(row => row.AccountTime!.Value.Month == month && row.TradeMoney > 0).Sum(row => row.TradeMoney ?? 0));
        Near(expense, -corrected.Records.Where(row => row.AccountTime!.Value.Month == month && row.TradeMoney < 0).Sum(row => row.TradeMoney ?? 0));
    }
}

static void TestInterest()
{
    var request = Reported(interest: true); var result = Generate(request); Validate(request, result);
    Check(result.Records.Any(FlowGeneratedRowKinds.IsInterest), "应保留银行系统结息");
    var copy = result.Records.Select(row => row.Clone()).ToList();
    BankInterestCalculationService.Recalculate(request.Bank, request.BankUser, request.InterestSetting,
        copy, result.OpeningBalance, request.Config.StartTime, request.Config.EndTime);
    Near(copy.Where(FlowGeneratedRowKinds.IsInterest).Sum(row => row.TradeMoney ?? 0),
        result.Records.Where(FlowGeneratedRowKinds.IsInterest).Sum(row => row.TradeMoney ?? 0));
}

static void TestImpossibleBudget()
{
    var request = Reported(); request.Config.AllInMoney = 1000;
    var result = Generate(request); Validate(request, result);
    Check(FlowAutoGenerator.UsesReferencePriority(request.Config, result.Records), "总额冲突未启用参照优先");
    Check(Source(result, 1, "Const").Count == 24 && Source(result, 1, "Const").All(row => row.AccountTime!.Value.Day == 15), "固定工资日期和次数不能丢失");
    request.Config.SelectIndex = 1;
    request.Config.MinInMoneyMonth1 = request.Config.MaxInMoneyMonth1 = 40;
    Throws(() => Generate(request), "范围");
}

static void TestReproducibility()
{
    var request = Reported(); var before = JsonSerializer.Serialize(request);
    var a = Generate(request, 1301); var b = Generate(request, 1301); var c = Generate(request, 1302);
    Check(a.Records.Select(row => (row.AccountTime, row.TradeMoney)).SequenceEqual(b.Records.Select(row => (row.AccountTime, row.TradeMoney))), "同种子应复现");
    Check(!a.Records.Select(row => (row.AccountTime, row.TradeMoney)).SequenceEqual(c.Records.Select(row => (row.AccountTime, row.TradeMoney))), "不同种子不能固定取值");
    Check(before == JsonSerializer.Serialize(request), "不能改写用户参照或配置");
}

static void TestDynamicOptionalCounts()
{
    var totals = new HashSet<int>();
    var smallRangeCounts = new HashSet<int>();
    for (var seed = 78001; seed < 78013; seed++)
    {
        var request = Reported(); var result = Generate(request, seed); Validate(request, result);
        Check(result.MinimumBalance >= -0.009, "动态笔数不能留下负余额");
        totals.Add(result.Records.Count); smallRangeCounts.Add(Source(result, 18).Count);
        Check(Source(result, 1, "Const").Count == 24, "动态笔数不能改固定工资次数");
        CheckMonthlyOccurrences(request, result, request.References.Single(rule => rule.Index == 3));
    }
    Console.WriteLine($"  dynamic counts: totals=[{string.Join(',', totals.Order())}], small-range counts=[{string.Join(',', smallRangeCounts.Order())}]");
    Check(totals.Count >= 5, "同配置总条数不能固定或仅偶尔相差一条");
    Check(smallRangeCounts.Count >= 5, "可选明细自己的条数也应动态");
}

static void TestSingleFamilyDynamicCounts()
{
    var counts = new HashSet<int>();
    for (var seed = 79001; seed < 79021; seed++)
    {
        var request = Request(Config(19000, 0), [Rule(1, 10, 200, -1), Rule(2, 100, 300, 2, true)]);
        var result = Generate(request, seed); Validate(request, result);
        counts.Add(Source(result, 1).Count);
        var frequencies = Source(result, 1).GroupBy(Amount).Select(group => group.Count()).ToArray();
        Check(frequencies.Max() - frequencies.Min() <= 1, "单一区间动态笔数仍保留合法金额均匀覆盖");
    }
    Check(counts.Count > 1, "仅一个可选金额区间也不应固定为唯一估计笔数");
    Console.WriteLine($"  single-family counts=[{string.Join(',', counts.Order())}]");
    var forced = Request(Config(1000, 0), [Rule(1, 100, 100, 0), Rule(2, 100, 100, 0, true)]);
    var forcedResult = Generate(forced); Validate(forced, forcedResult);
    Check(Source(forcedResult, 1).Count == 10 && Source(forcedResult, 2).Count == 10,
        "金额及预算只允许唯一条数时不能强行随机增删");
}

static void TestThreeRowCentClosure()
{
    for (var seed = 79501; seed < 79521; seed++)
    {
        var config = Config(10, 1.99);
        config.StartTime = new DateTime(2025, 10, 1); config.EndTime = new DateTime(2025, 10, 31);
        var rules = new[] { Rule(1, 1, 10, 0), Rule(2, 0.01, 0.99, 2), Rule(3, 0.01, 0.99, 2), Rule(4, 10, 10, 0, true) };
        foreach (var rule in rules) rule.PercentMonth = 1;
        var request = Request(config, rules); var result = Generate(request, seed); Validate(request, result);
        Check(result.Records.Count == 4, "不能用增删必现行解决一分尾差");
    }
}

static void TestWideSalaryYear()
{
    var runs = Environment.GetEnvironmentVariable("SPEEDEMULATOR_CCB_STRESS") == "1" ? 100 : 10;
    for (var seed = 41026; seed < 41026 + runs; seed++)
    {
        var request = Reported(interest: true);
        request.Config.StartTime = new DateTime(2025, 9, 20);
        request.Config.EndTime = new DateTime(2026, 9, 23);
        request.ConstItems[0].MaxMoney = 27000;
        var result = Generate(request, seed); Validate(request, result);
        Check(result.MinimumBalance >= -0.009, $"一年期宽工资范围出现负余额: seed={seed}, minimum={result.MinimumBalance:F2}");
        Check(Source(result, 1, "Const").Count == 12 && Source(result, 1, "Const").All(row => row.AccountTime!.Value.Day == 15),
            "一年期固定工资日期或次数改变");
        CheckMonthlyOccurrences(request, result, request.References.Single(rule => rule.Index == 3));
    }
    Console.WriteLine($"  wide salary/year: {runs} seeds succeeded");
}

static void TestExpenseDensityFallback()
{
    var config = Config(1000, 0); config.OpeningBalance = 0;
    config.SelectIndex = 1;
    config.MinInMoneyMonth2 = config.MaxInMoneyMonth2 = 1000;
    config.MinOutMoneyMonth2 = config.MaxOutMoneyMonth2 = 1000;
    config.StartTime = new DateTime(2025, 10, 1); config.EndTime = new DateTime(2025, 10, 16);
    var expense = Rule(1, 100, 200, 0); expense.PercentMonth = 7; expense.TradeHoliday = false;
    var salary = new GenerateConstRule
    {
        Index = 1, IsCheck = true, IncomeAttribute = "收入", MinMoney = 1000, MaxMoney = 1000,
        FloutLength = 0, FixDay = "15", StartDay = 15, EndDay = 17
    };
    for (var seed = 79601; seed < 79606; seed++)
    {
        var request = Request(config, [expense], [salary]); var result = Generate(request, seed); Validate(request, result);
        var rows = Source(result, 1);
        Check(result.MinimumBalance >= -0.009 && result.OpeningBalance == 0, "不能用负余额或增加期初余额绕过缺口");
        Check(rows.Count == 7 && rows.All(row => row.AccountTime!.Value.Day is 15 or 16
            && FlowGenerationCalendar.IsDateAllowed(row.AccountTime.Value, expense)), "7笔必现支出须在工资后且保留统一日期限制");
        Check(rows.GroupBy(row => row.AccountTime!.Value.Date).Max(group => group.Count()) >= 4,
            "不能把自动密度上限3笔当成用户硬限制");
        var pay = Source(result, 1, "Const").Single();
        Check(pay.AccountTime!.Value.Day == 15 && pay.TradeMoney == 1000, "工资固定日期和金额不能改动");
    }
}

static void TestSavedConfiguration(bool varyCounts = false)
{
    var root = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpeedEmulator");
    var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
    var snapshots = JsonSerializer.Deserialize<Dictionary<string, FlowGenerationSnapshot>>(
        System.IO.File.ReadAllText(System.IO.Path.Combine(root, "flow-generation-config.json")), options)!;
    var snapshot = snapshots["8:bank"];
    var users = JsonSerializer.Deserialize<List<BankUser>>(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "bank-users.json")), options)!;
    var user = users.Single(user => user.BankId == 8 && user.Id == 1549);
    var settings = JsonSerializer.Deserialize<Dictionary<string, BankInterestSetting>>(
        System.IO.File.ReadAllText(System.IO.Path.Combine(root, "bank-interest-settings.json")), options)!;
    var bank = Bank();
    foreach (var method in new[] { "ConfigureFlowGenerationColumns", "ConfigureFlowRecordColumns" })
        typeof(SpeedEmulator.ViewModels.MainViewModel).GetMethod(method,
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [bank]);
    var request = new FlowAutoGenerationRequest
    {
        Bank = bank, BankUser = user, Config = snapshot.Config, References = snapshot.References,
        ConstItems = snapshot.ConstItems, InterestSetting = settings.GetValueOrDefault("8") ?? BankInterestSettingDefaults.CreateDefault(bank)
    };
    var before = JsonSerializer.Serialize(request);
    var result = Generate(request, 41026); Validate(request, result, 0.51, 0.51);
    Check(before == JsonSerializer.Serialize(request), "实际配置不能被改写");
    Console.WriteLine($"ACTUAL_CONFIG rows={result.Records.Count} income={result.IncomeTotal:F2} expense={result.ExpenseTotal:F2} ending={result.FinalBalance:F2} minimum={result.MinimumBalance:F2}");
    if (result.MinimumBalance < -0.009)
    {
        var negative = result.Records.First(row => row.Balance < -0.009);
        var firstPay = result.Records.Where(row => row.TradeMoney > 0 && !FlowGeneratedRowKinds.IsSystemInterest(row))
            .Min(row => row.AccountTime!.Value);
        Console.WriteLine($"NEGATIVE_AUDIT first={negative.AccountTime:yyyy-MM-dd HH:mm:ss} amount={negative.TradeMoney:F2} balance={negative.Balance:F2} source={Kind(negative)}#{negative.ExtraFields.GetValueOrDefault("__GeneratedSourceIndex", "system")} firstPay={firstPay:yyyy-MM-dd HH:mm:ss}");
        var correction = new FlowAutoGenerator().ApplyNegativeBalanceCorrection(request, result);
        Console.WriteLine($"NEGATIVE_AFTER_CORRECTION minimum={correction.MinimumBalance:F2}");
    }
    var ordinaryIncome = result.Records.Where(row => row.TradeMoney > 0 && !FlowGeneratedRowKinds.IsSystemInterest(row)).ToList();
    var firstDate = result.Records.Min(row => row.AccountTime!.Value.Date);
    Console.WriteLine($"DATE_AUDIT maxIncomePerDay={ordinaryIncome.GroupBy(row => row.AccountTime!.Value.Date).Max(group => group.Count())} firstDayIncomeCount={ordinaryIncome.Count(row => row.AccountTime!.Value.Date == firstDate)} maxMonthIncomeShare={ordinaryIncome.GroupBy(row => row.AccountTime!.Value.ToString("yyyy-MM")).Max(group => group.Sum(Amount)) / result.IncomeTotal:P1}");
    foreach (var index in new[] { 1, 2, 3, 17, 18, 19, 20 })
    {
        var rows = Source(result, index);
        Console.WriteLine($"rule={index} count={rows.Count} min={rows.Min(Amount):F2} max={rows.Max(Amount):F2} below10={rows.Count(row => Amount(row) < 10)} distinct={rows.Select(Amount).Distinct().Count()}");
    }
    if (varyCounts)
    {
        var totals = new List<int> { result.Records.Count };
        for (var seed = 41027; seed < 41031; seed++)
        {
            var variation = Generate(request, seed); Validate(request, variation, 0.51, 0.51);
            Check(variation.MinimumBalance >= -0.009, "实际配置动态笔数不能出现负余额");
            Check(Source(variation, 1, "Const").Count == Source(result, 1, "Const").Count, "实际固定工资次数改变");
            CheckMonthlyOccurrences(request, variation, request.References.Single(rule => rule.Index == 3));
            totals.Add(variation.Records.Count);
        }
        Check(totals.Distinct().Count() > 1, "实际配置总条数仍然固定");
        Check(before == JsonSerializer.Serialize(request), "多次生成不能改写实际配置");
        Console.WriteLine($"ACTUAL_COUNT_VARIATION totals=[{string.Join(',', totals)}]");
    }
    Console.WriteLine("READ_ONLY_AUDIT: no repository save, no app restart, no user data written.");
}
