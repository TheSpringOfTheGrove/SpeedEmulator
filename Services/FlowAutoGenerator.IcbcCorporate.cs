using System.Globalization;
using SpeedEmulator.Models;

namespace SpeedEmulator.Services;

public sealed partial class FlowAutoGenerator
{
    private static void ApplyIcbcCorporatePostingInformation(FlowAutoGenerationRequest request, FlowRecord record)
    {
        if (request.Bank.Type != BankTypes.Corporate
            || !string.Equals(request.Bank.Name, "工行对公", StringComparison.Ordinal)
            || record.IsDocumentImported)
        {
            return;
        }

        var account = FirstNonEmpty(request.BankUser.AccountNo,
            FindBankUserColumnValue(request.Bank, request.BankUser, IsAccountNumberName));
        var segment = account.Length >= 10 ? account.Substring(6, 4) : string.Empty;
        var value = "0" + segment + "00" + Random.Shared.Next(1000).ToString("D3", CultureInfo.InvariantCulture);

        // The native print templates read TradeExplain; existing list/export data
        // uses an independent column. Keep its binding so imports retain their values.
        record.TradeExplain = value;
        foreach (var column in GetNormalizedColumnDefinitions(request.Bank.FlowColumns))
        {
            if (column.Name == "记账信息")
                SetRecordValue(record, column.Field, value);
        }
    }
}
