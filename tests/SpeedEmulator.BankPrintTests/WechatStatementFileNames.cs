using SpeedEmulator.Models;
using SpeedEmulator.Services;

internal static partial class Program
{
    private static void TestWechatStatementFileNames()
    {
        var bank = new Bank { Name = "微信", Type = BankTypes.Personal };
        var user = new BankUser
        {
            AccountName = "测试用户",
            AccountNo = "wx-test",
            StartDate = new DateTime(2024, 5, 14, 8, 30, 0),
            EndDate = new DateTime(2025, 5, 14, 23, 59, 59)
        };

        const string expectedBaseName = "微信支付交易明细证明(20240514-20250514)";
        AssertEqual(
            $"{expectedBaseName}.pdf",
            FlowStatementFileNameService.BuildDefaultFileName(bank, user, ".pdf"),
            "微信 PDF 默认文件名");
        AssertEqual(
            $"{expectedBaseName}.xlsx",
            FlowStatementFileNameService.BuildDefaultFileName(bank, user, "xlsx"),
            "微信 Excel 默认文件名");

        var otherBank = new Bank { Name = "建行", Type = BankTypes.Personal };
        AssertEqual(
            "建行-测试用户.pdf",
            FlowStatementFileNameService.BuildDefaultFileName(otherBank, user, ".pdf"),
            "其他银行原文件名");

        Console.WriteLine($"PASS 微信打印及导出文件名：{expectedBaseName}");
    }

    private static void AssertEqual(string expected, string actual, string label)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{label}不正确：期望 {expected}，实际 {actual}");
        }
    }
}
