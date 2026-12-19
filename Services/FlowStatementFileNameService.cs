using SpeedEmulator.Models;

namespace SpeedEmulator.Services;

public static class FlowStatementFileNameService
{
    private const string WechatStatementTitle = "微信支付交易明细证明";

    public static string BuildDefaultFileName(Bank bank, BankUser bankUser, string extension)
    {
        var normalizedExtension = NormalizeExtension(extension);
        if (IsWechatBank(bank))
        {
            return $"{WechatStatementTitle}({bankUser.StartDate:yyyyMMdd}-{bankUser.EndDate:yyyyMMdd}){normalizedExtension}";
        }

        var accountName = string.IsNullOrWhiteSpace(bankUser.AccountName)
            ? bankUser.AccountNo
            : bankUser.AccountName;
        return $"{bank.Name}-{accountName}{normalizedExtension}";
    }

    public static bool IsWechatBank(Bank bank)
    {
        return bank.Name.Contains("微信", StringComparison.Ordinal);
    }

    private static string NormalizeExtension(string extension)
    {
        var value = extension?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value.StartsWith(".", StringComparison.Ordinal) ? value : $".{value}";
    }
}
