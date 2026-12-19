using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Xml;
using PdfSharpCore.Pdf.Advanced;
using PdfSharpCore.Pdf.Content;
using PdfSharpCore.Pdf.Content.Objects;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.IO;
using PdfSharpCore.Drawing;
using PdfDocument = PdfSharpCore.Pdf.PdfDocument;
using SpeedEmulator.Models;
using Stimulsoft.Report;
using Stimulsoft.Report.Components;
using Stimulsoft.Report.Design;
using Stimulsoft.Report.Dictionary;
using Stimulsoft.Report.Events;
using UglyToad.PdfPig;

namespace SpeedEmulator.Services;

public sealed class ZhenchengPrintBridgeService : IPrintPdfService
{
    private static readonly object SyncRoot = new();
    private static readonly object CcbPersonalStampCodeSyncRoot = new();
    private static readonly Dictionary<string, string> CcbPersonalStampCodesByUser = new(StringComparer.Ordinal);
    private static readonly HashSet<string> IssuedCcbPersonalStampCodes = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> DesignerBankUserFieldsByAlias = new(StringComparer.Ordinal)
    {
        ["ID"] = "Id",
        ["起始日期"] = "StartTime",
        ["开始日期"] = "StartTime",
        ["开始时间"] = "StartTime",
        ["开始对账日期"] = "StartTime",
        ["查询起日"] = "StartTime",
        ["起息日期"] = "StartTime",
        ["终止日期"] = "EndTime",
        ["结束日期"] = "EndTime",
        ["结束时间"] = "EndTime",
        ["结束对账日期"] = "EndTime",
        ["查询止日"] = "EndTime",
        ["截止日期"] = "EndTime",
        ["户名"] = "Username",
        ["姓名"] = "Username",
        ["客户姓名"] = "Username",
        ["客户名称"] = "Username",
        ["公司名称"] = "Username",
        ["单位名称"] = "Username",
        ["账户名"] = "Username",
        ["账户名称"] = "Username",
        ["户口名称"] = "Username",
        ["客户户名"] = "Username",
        ["存款人名称"] = "Username",
        ["姓名英文"] = "UsernameEn",
        ["客户英文名"] = "UsernameEn",
        ["编号"] = "AccountNum",
        ["支付宝账户"] = "AccountNum",
        ["账号卡号"] = "AccountNum",
        ["账户账号"] = "AccountNum",
        ["账号"] = "Account",
        ["客户账号"] = "Account",
        ["客户账口"] = "Account",
        ["户口号"] = "Account",
        ["旧账号"] = "OtherAccount",
        ["卡号"] = "CardNum",
        ["借记卡号"] = "CardNum",
        ["主卡卡号"] = "OtherAccount",
        ["打印卡号"] = "TransactionCode",
        ["身份证"] = "IdNum",
        ["身份证号"] = "IdNum",
        ["证件号"] = "IdNum",
        ["证件编号"] = "IdNum",
        ["证件号码"] = "IdNum",
        ["序号"] = "UserNum",
        ["账号序号"] = "UserNum",
        ["账户序号"] = "UserNum",
        ["客户号"] = "UserNum",
        ["客户编号"] = "UserNum",
        ["客口号"] = "UserNum",
        ["微信号"] = "UserNum",
        ["操作地区"] = "OperationArea",
        ["地区号"] = "OperationArea",
        ["部门"] = "OperationArea",
        ["机构"] = "OperationArea",
        ["打印日期"] = "PrintTime",
        ["打印时间"] = "PrintTime",
        ["查询日期"] = "PrintTime",
        ["查询时间"] = "PrintTime",
        ["制表日期"] = "PrintTime",
        ["日期"] = "PrintTime",
        ["打印机构"] = "PrintBranch",
        ["打印网点"] = "PrintBranch",
        ["打印渠道"] = "PrintBranch",
        ["网点号"] = "PrintBranch",
        ["操作柜员"] = "Operator",
        ["操作员"] = "Operator",
        ["查询柜员"] = "Operator",
        ["打印柜员"] = "Operator",
        ["打印经办"] = "Operator",
        ["经办"] = "Operator",
        ["柜员号"] = "OperatorNum",
        ["授权柜员号"] = "Authorizer",
        ["交易柜员"] = "Authorizer",
        ["凭证种类"] = "VoucherType",
        ["证件种类"] = "VoucherType",
        ["账户类型"] = "VoucherType",
        ["账号类型"] = "AccountType",
        ["开户日期"] = "OpenTime",
        ["开户行"] = "OpenBranch",
        ["开户银行"] = "OpenBranch",
        ["开户网点"] = "OpenBranch",
        ["开户机构"] = "OpenBranch",
        ["开户机构名称"] = "OpenBranch",
        ["网点名称"] = "OpenBranch",
        ["支行名称"] = "OpenBranch",
        ["分行"] = "OpenBranch",
        ["客户行"] = "OpenBranch",
        ["开户机构号"] = "OpenBranchNum",
        ["机构号"] = "OpenBranchNum",
        ["抬头"] = "BankTitle",
        ["交易类型"] = "QueryType",
        ["查询类型"] = "QueryType",
        ["交易名称"] = "QueryType",
        ["受理行"] = "AcceptBranch",
        ["操作网点"] = "AcceptBranch",
        ["发卡行"] = "AcceptBranch",
        ["产品名称"] = "ProductType",
        ["存款种类"] = "ProductType",
        ["存期"] = "InterestTime",
        ["交易日期"] = "PrintTime",
        ["到期日"] = "ExpireTime",
        ["活期一本通"] = "PassbookNum",
        ["币种"] = "CurrencyNum",
        ["币别"] = "CurrencyNum",
        ["货币"] = "Currency",
        ["验证码"] = "VerificationCode",
        ["校验码"] = "TransactionCode",
        ["验证列表"] = "VerificationCode",
        ["交易码"] = "TransactionCode",
        ["设备编号"] = "DeviceNum",
        ["经办设备"] = "DeviceNum",
        ["页码"] = "DeviceNum",
        ["申请日期"] = "ApplyTime",
        ["截止日期列表"] = "ApplyTime",
        ["回单编号"] = "ReceiptNum",
        ["结单号"] = "ReceiptNum",
        ["清单编号"] = "ReceiptNum",
        ["印章流水"] = "ReceiptNum",
        ["核心流水号"] = "ReceiptNum",
        ["流水号"] = "ReceiptNum",
        ["柜员流水号"] = "UserNum",
        ["钞汇"] = "CashCheck",
        ["钞汇标志"] = "CashCheck",
        ["卡级别"] = "CardLevel",
        ["上次交易日"] = "StampTime",
        ["章内日期"] = "StampTime",
        ["余额"] = "Deposit",
        ["截止可用余额"] = "Deposit",
        ["二维码"] = "QrCode",
        ["二维码1"] = "QrCode",
        ["邮编"] = "PostCode",
        ["邮政编码"] = "PostCode",
        ["账单地址"] = "BillAddress",
        ["地址"] = "BillAddress",
        ["开户行地址"] = "BillAddress",
        ["存款人地址"] = "BillAddress",
        ["记录状态"] = "RecordStatus",
        ["打印次数"] = "RecordStatus",
        ["转存方式"] = "DepositMethod",
        ["收支类型"] = "FindType",
        ["按收支筛选"] = "FilterByIncome",
        ["按货币筛选"] = "FilterByCurrency",
        ["年份"] = "Year",
        ["截止月列表"] = "ProductSubType",
        ["章内支行"] = "StampBranch",
        ["章内编码"] = "StampCode",
        ["章内编码2"] = "TransactionCode",
        ["是否打印章"] = "IsPrintStamp",
        ["备注"] = "Remark",
        ["期初余额"] = "InitialBalance",
        ["自动计算利息"] = "IsAutoInterest",
        ["科目"] = "AccountType"
    };
    private const string DefaultIcbcQrCodeValue = "https://www.gjxxbankk.com/check.html";
    private const string PrintDiagnosticsWrittenDataKey = "SpeedEmulator.PrintDiagnosticsWritten";
    private const string PrintDiagnosticPathDataKey = "SpeedEmulator.PrintDiagnosticPath";
    private const string PrintDiagnosticSummaryDataKey = "SpeedEmulator.PrintDiagnosticSummary";
    private const string AgriculturalPersonalImportedBlankTimeMarker = "__ABC_IMPORTED_BLANK_TIME__";
    private static readonly HashSet<string> AgriculturalPaperWideDetailPropertyNames = new(StringComparer.Ordinal)
    {
        "AccountNameAndNumber",
        "AccountAndName",
        "OppositeAccountAndName",
        "CounterpartyAccountAndName",
        "AccountNameAndRemark",
        "AccountAndRemark",
        "OppositeAccountAndRemark",
        "CounterpartyAccountAndRemark",
        "OppositeAccountNameAndRemark",
        "OppositeAccountNameRemark",
        "CounterpartyNameAndRemark",
        "OppositeInfo",
        "CounterpartyInfo",
        "CounterpartySummary",
        "CounterpartyDetail",
        "SubRemark",
        "SubDetail",
        "DetailRemark",
        "WideDetail",
        "Postscript",
        "AdditionalInfo",
        "AttachedInfo",
        "AppendInfo"
    };
    private static readonly string[] SpdbPersonalElectronicSummaryPropertyNames =
    [
        nameof(FlowRecord.Remark),
        "\u6458\u8981",
        "\u4EA4\u6613\u6458\u8981",
        "Summary",
        "TransactionSummary",
        "TradeSummary"
    ];

    private static VendorBridge? bridge;

    private readonly IPrintPdfService? fallbackService;

    public ZhenchengPrintBridgeService(IPrintPdfService? fallbackService = null)
    {
        this.fallbackService = fallbackService ?? new QuestPdfPrintService();
    }

    public async Task<string> GeneratePreviewAsync(PrintRenderContext context)
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SpeedEmulator",
            "print-preview");
        Directory.CreateDirectory(directory);

        string fileName;
        if (FlowStatementFileNameService.IsWechatBank(context.Bank))
        {
            directory = Path.Combine(directory, $"wechat-{DateTime.Now:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(directory);
            fileName = FlowStatementFileNameService.BuildDefaultFileName(context.Bank, context.BankUser, ".pdf");
        }
        else
        {
            fileName = $"{SanitizeFileName(context.Bank.Name)}-{SanitizeFileName(context.BankUser.AccountName)}-{DateTime.Now:yyyyMMddHHmmss}.pdf";
        }

        var path = Path.Combine(directory, fileName);
        await ExportInternalAsync(context, path);
        return path;
    }

    public Task ExportAsync(PrintRenderContext context, string path)
    {
        return ExportInternalAsync(context, path);
    }

    public void OpenTemplateDesigner(PrintRenderContext context, PrintTemplate template)
    {
        if (string.IsNullOrWhiteSpace(template.PdfData))
        {
            throw new InvalidOperationException("模板未找到");
        }

        DefaultStimulsoftExporter.OpenTemplateDesigner(ResolveVendorDir(), context, template);
    }

    private static string ResolveDesignerVendorBankUserProperty(Bank bank, ColumnDefinition column)
    {
        var alias = column.Name?.Trim() ?? string.Empty;
        var bankName = bank.Name?.Trim() ?? string.Empty;
        var bankSpecificProperty = (bankName, alias) switch
        {
            ("农行", "卡号") or ("农行对公", "卡号") => "Account",
            ("建行", "卡号") => "Account",
            ("农行", "抬头") => "OpenBranch",
            ("农行", "流水号") or ("农行对公", "流水号") => "VoucherType",
            ("微信", "币种") => "Currency",
            ("工行", "交易日期") => "PrintTime",
            ("工行对公", "交易日期") => "InterestTime",
            ("工行", "截止日期") => "EndTime",
            ("工行对公", "截止日期") => "ExpireTime",
            ("浦发对公", "年份") => "UserNum",
            ("兴业对公", "年份") => "Year",
            ("建行对公", "证件号码") => "CardNum",
            ("平安", "清单编号") => "VoucherType",
            ("民生", "活期一本通") => "PassbookNum",
            ("民生对公", "打印渠道") => "DepositMethod",
            ("交行对公", "支行名称") => "PrintBranch",
            _ => string.Empty
        };
        if (!string.IsNullOrWhiteSpace(bankSpecificProperty))
        {
            return bankSpecificProperty;
        }

        if (DesignerBankUserFieldsByAlias.TryGetValue(alias, out var propertyName))
        {
            return propertyName;
        }

        return NormalizeFieldName(column.Field ?? string.Empty) switch
        {
            nameof(BankUser.Id) => "Id",
            nameof(BankUser.AccountName) => "Username",
            nameof(BankUser.AccountNo) => "AccountNum",
            nameof(BankUser.CardNo) => "CardNum",
            nameof(BankUser.IdNumber) => "IdNum",
            nameof(BankUser.UserCode) => "UserNum",
            nameof(BankUser.OpenBranch) => "OpenBranch",
            nameof(BankUser.Balance) => "Balance",
            nameof(BankUser.TransactionType) => "QueryType",
            nameof(BankUser.Currency) => "Currency",
            nameof(BankUser.ChapterCode) => "StampCode",
            nameof(BankUser.ChapterBranch) => "StampBranch",
            nameof(BankUser.ShouldPrintSeal) => "IsPrintStamp",
            nameof(BankUser.Remark) => "Remark",
            nameof(BankUser.OpeningBalance) => "InitialBalance",
            nameof(BankUser.AutoCalculateInterest) => "IsAutoInterest",
            nameof(BankUser.StartDate) => "StartTime",
            nameof(BankUser.EndDate) => "EndTime",
            _ => string.Empty
        };
    }

    private static void ApplyConfiguredDesignerBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        foreach (var column in context.Bank.Columns.OrderBy(column => column.Order))
        {
            var propertyName = ResolveDesignerVendorBankUserProperty(context.Bank, column);
            if (string.IsNullOrWhiteSpace(propertyName) || string.IsNullOrWhiteSpace(column.Name))
            {
                continue;
            }

            // The corporate stamp resolver already reads the configured column
            // and expands a three-character suffix into a complete code.
            if (propertyName == "StampCode" && IsIcbcCorporatePrintContext(context))
            {
                continue;
            }

            var value = GetBankUserColumnValue(context, values, column.Name);
            if (!string.IsNullOrWhiteSpace(value))
            {
                Set(target, propertyName, value);
            }
        }
    }

    public bool TryCreateBlankTemplate(PrintTemplate template)
    {
        return DefaultStimulsoftExporter.TryCreateBlankTemplate(ResolveVendorDir(), template);
    }

    public bool TryHydrateTemplate(PrintRenderContext context, PrintTemplate template, bool requirePdfData = true)
    {
        if (!string.IsNullOrWhiteSpace(template.PdfData))
        {
            return true;
        }

        try
        {
            return GetBridge().TryHydrateTemplate(context, template, requirePdfData);
        }
        catch
        {
            return false;
        }
    }

    public static string GetPrintDiagnosticMessage(Exception exception)
    {
        var current = exception;
        while (current is not null)
        {
            var summary = ReadExceptionData(current, PrintDiagnosticSummaryDataKey);
            var path = ReadExceptionData(current, PrintDiagnosticPathDataKey);
            if (!string.IsNullOrWhiteSpace(summary) || !string.IsNullOrWhiteSpace(path))
            {
                var builder = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(summary))
                {
                    builder.Append("调试定位：").Append(summary);
                }

                if (!string.IsNullOrWhiteSpace(path))
                {
                    if (builder.Length > 0)
                    {
                        builder.Append(Environment.NewLine);
                    }

                    builder.Append("诊断文件：").Append(path);
                }

                return builder.ToString();
            }

            current = current.InnerException;
        }

        return string.Empty;
    }

    public static string GetPrintDiagnosticMessageForUi(Exception exception)
    {
        var current = exception;
        while (current is not null)
        {
            var summary = ReadExceptionData(current, PrintDiagnosticSummaryDataKey);
            var path = ReadExceptionData(current, PrintDiagnosticPathDataKey);
            if (!string.IsNullOrWhiteSpace(summary) || !string.IsNullOrWhiteSpace(path))
            {
                var builder = new StringBuilder();
                if (!string.IsNullOrWhiteSpace(summary))
                {
                    builder.Append("Debug: ").Append(summary);
                }

                if (!string.IsNullOrWhiteSpace(path))
                {
                    if (builder.Length > 0)
                    {
                        builder.Append(Environment.NewLine);
                    }

                    builder.Append("File: ").Append(path);
                }

                return builder.ToString();
            }

            current = current.InnerException;
        }

        return string.Empty;
    }

    private async Task ExportInternalAsync(PrintRenderContext context, string path)
    {
        try
        {
            await ExportInternalCoreAsync(context, path);
            AddIndustrialPersonalDragTemplateWatermark(context, path);
        }
        catch (Exception ex)
        {
            if (!HasPrintDiagnosticsWritten(ex))
            {
                TryWritePrintFailureDiagnostic(context, path, ex, renderBranch: "outer");
            }

            throw;
        }
    }

    private static void AddIndustrialPersonalDragTemplateWatermark(
        PrintRenderContext context,
        string path)
    {
        if (!ShouldAddIndustrialPersonalDragTemplateWatermark(context)
            || !File.Exists(path)
            || new FileInfo(path).Length == 0)
        {
            return;
        }

        var values = CreateValueMap(context.BankUser);
        var printTime = ResolveBankUserPrintTime(context, values);
        if (printTime is null)
        {
            foreach (var key in new[] { "打印时间", "打印日期", "制表日期", "查询时间" })
            {
                if (TryConvertDateTime(context.BankUser[key], out var directPrintTime))
                {
                    printTime = directPrintTime;
                    break;
                }
            }
        }

        printTime ??= DateTime.Now;
        var watermark = $"兴业银行 {printTime:yyyy-MM-dd HH:mm:ss}";

        try
        {
            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            var font = new XFont(
                "FangSong",
                11d,
                XFontStyle.Regular,
                XPdfFontOptions.UnicodeDefault);
            var brush = new XSolidBrush(XColor.FromArgb(0xAF, 0xAF, 0xAF));

            foreach (var page in document.Pages)
            {
                using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Prepend);
                var horizontalScale = page.Width.Point / 595.276d;
                var verticalScale = page.Height.Point / 841.89d;
                for (var rowIndex = 0; rowIndex < 8; rowIndex++)
                {
                    for (var columnIndex = 0; columnIndex < 3; columnIndex++)
                    {
                        var state = graphics.Save();
                        graphics.TranslateTransform(
                            (43.746d + columnIndex * 180d) * horizontalScale,
                            (79.162d + rowIndex * 100d) * verticalScale);
                        graphics.RotateTransform(-22d);
                        graphics.DrawString(
                            watermark,
                            font,
                            brush,
                            new XPoint(0d, 0d));
                        graphics.Restore(state);
                    }
                }
            }

            document.Save(path);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("兴业个人拖拽模板水印生成失败。", ex);
        }
    }

    private static bool ShouldAddIndustrialPersonalDragTemplateWatermark(PrintRenderContext context)
    {
        // Both "兴业个人拖拽版" vendor records already render their own 24-tile
        // watermark. Only versions 2 and 3 lost that layer during synchronization.
        return context.Bank.Type == BankTypes.Personal
            && IsIndustrialBank(context.Bank)
            && context.Template.Name is
                "兴业个人拖拽版2" or
                "兴业个人拖拽版3";
    }

    private async Task ExportInternalCoreAsync(PrintRenderContext context, string path)
    {
        // Editable Stimulsoft templates own their DataBand sort definition. Keep
        // the local bridge setting in sync before it prepares the source list;
        // otherwise a designer-saved DESC sort is overwritten by the stale
        // Config.Descending value during preview/export.
        SynchronizeEditableTemplateAccountTimeSort(context.Template);

        // Apply the template ordering once before selecting a renderer. Vendor,
        // dedicated QuestPDF and fallback templates must all honour the same
        // Descending setting from the template-settings dialog.
        context = context.ApplyTemplateRecordOrder();

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (IsIndustrialBank(context.Bank)
            && string.Equals(context.Template.Name, "兴业个人电子版11", StringComparison.Ordinal))
        {
            QuestPdfPrintService.ExportIndustrialPersonalElectronicVersion11(context, path);
            return;
        }

        if (IsCcbPersonalPaperBottomAlignedTemplate(context))
        {
            var bankUserValues = CreateValueMap(context.BankUser);
            var stampCode = ResolveBankUserStampCode(context, context.BankUser, bankUserValues);
            var stampBranch = FirstNotBlank(
                context.BankUser.ChapterBranch,
                GetValue(bankUserValues, "StampBranch"),
                GetValue(bankUserValues, "ChapterBranch"),
                context.BankUser.OpenBranch);
            QuestPdfPrintService.ExportConstructionPersonalPaper(
                context,
                path,
                stampCode,
                stampBranch);
            return;
        }

        var forceVendorRenderer = ShouldForceVendorRenderer(context);
        if (fallbackService is not null
            && !forceVendorRenderer
            && ShouldUseEditableQuestPdfRenderer(context.Template))
        {
            await fallbackService.ExportAsync(context, path);
            return;
        }

        VendorBridge currentBridge;
        try
        {
            currentBridge = GetBridge();
        }
        catch when (fallbackService is not null
            && !forceVendorRenderer
            && CanUseQuestPdfFallback(context.Template))
        {
            await fallbackService.ExportAsync(context, path);
            return;
        }

        if (currentBridge.TryExport(context, path))
        {
            NormalizeAgriculturalPersonalElectronicBlankTimes(context, path);
            NormalizeCgbPersonalElectronicBlankPages(context, path);
            NormalizeCgbPersonalElectronicFooterPdf(context, path);
            NormalizeMinshengPersonalVoucherColumns(context, path);
            NormalizeBocomCorporateElectronic2CurrentPageCounts(context, path);
            NormalizePsbcCorporateElectronic2Pdf(context, path);
            NormalizeCcbPersonalElectronic13TableBorders(context, path);
            NormalizeCiticPersonalHeaderPdf(context, path);
            return;
        }

        if (fallbackService is not null
            && !forceVendorRenderer
            && CanUseQuestPdfFallback(context.Template))
        {
            await fallbackService.ExportAsync(context, path);
            return;
        }

        throw new InvalidOperationException("模板未找到");
    }

    private static bool ShouldApplyLocalPdfConfig(PrintRenderContext context)
    {
        return !context.Template.IsSystem || context.Template.IsPageRowsOverride || context.Template.IsConfigOverride;
    }

    private static void TryWritePrintFailureDiagnostic(
        PrintRenderContext context,
        string path,
        Exception exception,
        IEnumerable? transformedRecords = null,
        object? transformedBankUser = null,
        string? renderBranch = null)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SpeedEmulator",
                "print-debug");
            Directory.CreateDirectory(directory);

            var filePath = Path.Combine(directory, $"print-error-{DateTime.Now:yyyyMMddHHmmssfff}.json");
            var sourceLongestTextValues = GetLongestFlowTextValues(context.Records);
            var transformedLongestTextValues = GetLongestObjectTextValues(transformedRecords);
            var suspectedOverflowTextValues = GetSuspectedOverflowTextValues(transformedRecords);
            var sourceSuspectedOverflowTextValues = GetSuspectedOverflowTextValues(context.Records);
            var payload = new
            {
                generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                outputPath = path,
                renderBranch,
                bank = new
                {
                    context.Bank.Id,
                    context.Bank.Name,
                    context.Bank.Type
                },
                user = new
                {
                    context.BankUser.Id,
                    context.BankUser.BankId,
                    context.BankUser.BankName,
                    context.BankUser.AccountName,
                    context.BankUser.AccountNo,
                    context.BankUser.ChapterCode,
                    context.BankUser.ChapterBranch
                },
                template = new
                {
                    context.Template.Id,
                    context.Template.BankId,
                    context.Template.VendorId,
                    context.Template.VendorBankId,
                    context.Template.IsSystem,
                    context.Template.Name,
                    context.Template.PageRows,
                    context.Template.Remark
                },
                recordCount = context.Records.Count,
                localConfig = new
                {
                    context.Template.Config.RowCount,
                    context.Template.Config.MarginLeft,
                    context.Template.Config.MarginTop,
                    context.Template.Config.MarginRight,
                    context.Template.Config.MarginBottom,
                    context.Template.Config.FontFamily,
                    context.Template.Config.ColumnMinHeight,
                    context.Template.Config.SealLeft,
                    context.Template.Config.SealTop,
                    context.Template.Config.SealRight,
                    context.Template.Config.SealBottom,
                    context.Template.Config.SealWidth,
                    columnCount = context.Template.Config.Columns.Count
                },
                longestTextValues = sourceLongestTextValues,
                sourceSuspectedOverflowTextValues,
                sourceRecordSamples = GetObjectRecordSnapshots(context.Records, 8),
                transformedBankUser = GetObjectRecordSnapshots(transformedBankUser is null ? null : new[] { transformedBankUser }, 1).FirstOrDefault(),
                transformedLongestTextValues,
                suspectedOverflowTextValues,
                transformedRecordSamples = GetObjectRecordSnapshots(transformedRecords, 8),
                exception = exception.ToString()
            };

            File.WriteAllText(
                filePath,
                JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }),
                Encoding.UTF8);
            SetPrintDiagnosticExceptionData(
                exception,
                filePath,
                suspectedOverflowTextValues,
                transformedLongestTextValues,
                sourceSuspectedOverflowTextValues,
                sourceLongestTextValues);
        }
        catch
        {
            // Diagnostics must never hide the original print/rendering error.
        }
    }

    private static void TryWritePrintRenderProbe(
        PrintRenderContext context,
        string path,
        IEnumerable? transformedRecords,
        string? renderBranch = null,
        object? transformedBankUser = null)
    {
        if (!ShouldWriteVerbosePrintDiagnostics(context))
        {
            return;
        }

        try
        {
            var suspectedOverflowValues = GetSuspectedOverflowTextValues(transformedRecords);
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SpeedEmulator",
                "print-debug");
            Directory.CreateDirectory(directory);

            var filePath = Path.Combine(directory, $"print-probe-{DateTime.Now:yyyyMMddHHmmssfff}.json");
            var payload = new
            {
                generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                outputPath = path,
                renderBranch,
                bank = new
                {
                    context.Bank.Id,
                    context.Bank.Name,
                    context.Bank.Type
                },
                user = new
                {
                    context.BankUser.Id,
                    context.BankUser.AccountName,
                    context.BankUser.AccountNo
                },
                transformedBankUser = GetObjectRecordSnapshots(
                    transformedBankUser is null ? null : new[] { transformedBankUser },
                    1).FirstOrDefault(),
                template = new
                {
                    context.Template.Id,
                    context.Template.VendorId,
                    context.Template.VendorBankId,
                    context.Template.Name,
                    context.Template.PageRows
                },
                sourceLongestTextValues = GetLongestFlowTextValues(context.Records),
                suspectedOverflowTextValues = suspectedOverflowValues,
                sourceRecordSamples = GetObjectRecordSnapshots(context.Records, 8),
                transformedLongestTextValues = GetLongestObjectTextValues(transformedRecords),
                transformedRecordSamples = GetObjectRecordSnapshots(transformedRecords, 8)
            };

            File.WriteAllText(
                filePath,
                JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }),
                Encoding.UTF8);
        }
        catch
        {
            // Diagnostics must never block print rendering.
        }
    }

    private static bool ShouldWriteVerbosePrintDiagnostics(PrintRenderContext context)
    {
        if (IsPrintBridgeDebugEnabledGlobal())
        {
            return true;
        }

        var templateName = context.Template.Name ?? string.Empty;
        return templateName.Contains("\u7EB8\u8D28\u7248", StringComparison.Ordinal);
    }

    private static void MarkPrintDiagnosticsWritten(Exception exception)
    {
        try
        {
            exception.Data[PrintDiagnosticsWrittenDataKey] = true;
        }
        catch
        {
            // Best-effort marker only.
        }
    }

    private static bool HasPrintDiagnosticsWritten(Exception exception)
    {
        var current = exception;
        while (current is not null)
        {
            try
            {
                if (current.Data.Contains(PrintDiagnosticsWrittenDataKey))
                {
                    return true;
                }
            }
            catch
            {
                return false;
            }

            current = current.InnerException;
        }

        return false;
    }

    private static void SetPrintDiagnosticExceptionData(
        Exception exception,
        string filePath,
        IReadOnlyList<object> suspectedOverflowTextValues,
        IReadOnlyList<object> transformedLongestTextValues,
        IReadOnlyList<object> sourceSuspectedOverflowTextValues,
        IReadOnlyList<object> sourceLongestTextValues)
    {
        try
        {
            exception.Data[PrintDiagnosticPathDataKey] = filePath;
            var summary = BuildPrintDiagnosticSummaryAscii(
                suspectedOverflowTextValues,
                transformedLongestTextValues,
                sourceSuspectedOverflowTextValues,
                sourceLongestTextValues);
            if (!string.IsNullOrWhiteSpace(summary))
            {
                exception.Data[PrintDiagnosticSummaryDataKey] = summary;
            }
        }
        catch
        {
            // Best-effort diagnostics only.
        }
    }

    private static string BuildPrintDiagnosticSummaryAscii(params IReadOnlyList<object>[] diagnosticGroups)
    {
        var items = diagnosticGroups
            .Where(group => group.Count > 0)
            .SelectMany(group => group)
            .Select(FormatDiagnosticItemAscii)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.Ordinal)
            .Take(5)
            .ToList();

        return string.Join("; ", items);
    }

    private static string FormatDiagnosticItemAscii(object item)
    {
        var row = Convert.ToString(GetPropertyValue(item, "Row"), CultureInfo.InvariantCulture);
        var field = Convert.ToString(GetPropertyValue(item, "Field"), CultureInfo.InvariantCulture);
        var length = Convert.ToString(GetPropertyValue(item, "Length"), CultureInfo.InvariantCulture);
        var longestRun = Convert.ToString(GetPropertyValue(item, "LongestRun"), CultureInfo.InvariantCulture);
        var value = Convert.ToString(GetPropertyValue(item, "Value"), CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(field) && string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(row))
        {
            builder.Append("Row ").Append(row).Append(' ');
        }

        builder.Append("Field ").Append(string.IsNullOrWhiteSpace(field) ? "<unknown>" : field);
        if (!string.IsNullOrWhiteSpace(length))
        {
            builder.Append(" Length ").Append(length);
        }

        if (!string.IsNullOrWhiteSpace(longestRun))
        {
            builder.Append(" LongestRun ").Append(longestRun);
        }

        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.Append(" Value: ").Append(value);
        }

        return builder.ToString();
    }

    private static string BuildPrintDiagnosticSummary(params IReadOnlyList<object>[] diagnosticGroups)
    {
        var items = diagnosticGroups
            .Where(group => group.Count > 0)
            .SelectMany(group => group)
            .Select(FormatDiagnosticItem)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.Ordinal)
            .Take(5)
            .ToList();

        return string.Join("；", items);
    }

    private static string FormatDiagnosticItem(object item)
    {
        var row = Convert.ToString(GetPropertyValue(item, "Row"), CultureInfo.InvariantCulture);
        var field = Convert.ToString(GetPropertyValue(item, "Field"), CultureInfo.InvariantCulture);
        var length = Convert.ToString(GetPropertyValue(item, "Length"), CultureInfo.InvariantCulture);
        var longestRun = Convert.ToString(GetPropertyValue(item, "LongestRun"), CultureInfo.InvariantCulture);
        var value = Convert.ToString(GetPropertyValue(item, "Value"), CultureInfo.InvariantCulture);
        if (string.IsNullOrWhiteSpace(field) && string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(row))
        {
            builder.Append("第 ").Append(row).Append(" 行 ");
        }

        builder.Append(string.IsNullOrWhiteSpace(field) ? "未知字段" : field);
        if (!string.IsNullOrWhiteSpace(length))
        {
            builder.Append(" 长度 ").Append(length);
        }

        if (!string.IsNullOrWhiteSpace(longestRun))
        {
            builder.Append(" 连续字符 ").Append(longestRun);
        }

        if (!string.IsNullOrWhiteSpace(value))
        {
            builder.Append(" 值：").Append(value);
        }

        return builder.ToString();
    }

    private static string? ReadExceptionData(Exception exception, string key)
    {
        try
        {
            return exception.Data.Contains(key)
                ? Convert.ToString(exception.Data[key], CultureInfo.CurrentCulture)
                : null;
        }
        catch
        {
            return null;
        }
    }

    private static IReadOnlyList<object> GetLongestFlowTextValues(IReadOnlyList<FlowRecord> records)
    {
        var properties = typeof(FlowRecord)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.PropertyType == typeof(string) && property.GetIndexParameters().Length == 0)
            .ToList();

        var values = new List<(int Row, string Field, string Value)>();
        for (var index = 0; index < records.Count; index++)
        {
            var record = records[index];
            var row = record.Index > 0 ? record.Index : index + 1;
            foreach (var property in properties)
            {
                if (property.GetValue(record) is string value && !string.IsNullOrWhiteSpace(value))
                {
                    values.Add((row, property.Name, value));
                }
            }

            foreach (var item in record.ExtraFields)
            {
                if (!string.IsNullOrWhiteSpace(item.Value))
                {
                    values.Add((row, item.Key, item.Value));
                }
            }
        }

        return values
            .OrderByDescending(item => item.Value.Length)
            .ThenBy(item => item.Row)
            .Take(25)
            .Select(item => new
            {
                item.Row,
                item.Field,
                Length = item.Value.Length,
                Value = TruncateForDiagnostic(item.Value, 160)
            })
            .Cast<object>()
            .ToList();
    }

    private static IReadOnlyList<object> GetLongestObjectTextValues(IEnumerable? records)
    {
        if (records is null)
        {
            return [];
        }

        var values = ReadObjectTextValues(records);
        return values
            .OrderByDescending(item => NormalizeSingleLinePrintText(item.Value).Length)
            .ThenBy(item => item.Row)
            .Take(40)
            .Select(item => new
            {
                item.Row,
                item.Field,
                Length = NormalizeSingleLinePrintText(item.Value).Length,
                Value = TruncateForDiagnostic(item.Value, 220)
            })
            .Cast<object>()
            .ToList();
    }

    private static IReadOnlyList<object> GetSuspectedOverflowTextValues(IEnumerable? records)
    {
        if (records is null)
        {
            return [];
        }

        var values = ReadObjectTextValues(records);
        return values
            .Select(item => new
            {
                item.Row,
                item.Field,
                Value = NormalizeSingleLinePrintText(item.Value)
            })
            .Where(item => LooksLikeLongPaperDetail(item.Value) || HasLongContinuousTextRun(item.Value, 16))
            .OrderByDescending(item => item.Value.Length)
            .ThenBy(item => item.Row)
            .Take(40)
            .Select(item => new
            {
                item.Row,
                item.Field,
                Length = item.Value.Length,
                LongestRun = GetLongestContinuousTextRunLength(item.Value),
                Value = TruncateForDiagnostic(item.Value, 220)
            })
            .Cast<object>()
            .ToList();
    }

    private static List<(int Row, string Field, string Value)> ReadObjectTextValues(IEnumerable records)
    {
        var values = new List<(int Row, string Field, string Value)>();
        var index = 0;
        foreach (var record in records)
        {
            index++;
            if (record is null || record is string)
            {
                continue;
            }

            var row = ReadDiagnosticRow(record, index);
            foreach (var property in record.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length != 0 || !property.CanRead)
                {
                    continue;
                }

                object? value;
                try
                {
                    value = property.GetValue(record);
                }
                catch
                {
                    continue;
                }

                if (value is string text && !string.IsNullOrWhiteSpace(text))
                {
                    values.Add((row, property.Name, text));
                    continue;
                }

                if (string.Equals(property.Name, nameof(FlowRecord.ExtraFields), StringComparison.Ordinal)
                    || string.Equals(property.Name, "ExtraFields", StringComparison.Ordinal))
                {
                    ReadDiagnosticExtraFields(value, row, values);
                }
            }
        }

        return values;
    }

    private static IReadOnlyList<object> GetObjectRecordSnapshots(IEnumerable? records, int take)
    {
        if (records is null || take <= 0)
        {
            return [];
        }

        var snapshots = new List<object>();
        var index = 0;
        foreach (var record in records)
        {
            index++;
            if (record is null || record is string)
            {
                continue;
            }

            var fields = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in record.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetIndexParameters().Length != 0 || !property.CanRead)
                {
                    continue;
                }

                object? value;
                try
                {
                    value = property.GetValue(record);
                }
                catch
                {
                    continue;
                }

                if (string.Equals(property.Name, nameof(FlowRecord.ExtraFields), StringComparison.Ordinal)
                    || string.Equals(property.Name, "ExtraFields", StringComparison.Ordinal))
                {
                    AddDiagnosticExtraFields(value, fields);
                    continue;
                }

                var text = Convert.ToString(value, CultureInfo.CurrentCulture);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    fields[property.Name] = TruncateForDiagnostic(text, 220);
                }
            }

            snapshots.Add(new
            {
                Row = ReadDiagnosticRow(record, index),
                Fields = fields
            });

            if (snapshots.Count >= take)
            {
                break;
            }
        }

        return snapshots;
    }

    private static int ReadDiagnosticRow(object record, int fallback)
    {
        foreach (var propertyName in new[] { "Index", "Id" })
        {
            var property = record.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property is null || !property.CanRead || property.GetIndexParameters().Length != 0)
            {
                continue;
            }

            try
            {
                var value = property.GetValue(record);
                if (value is not null && int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var row) && row > 0)
                {
                    return row;
                }
            }
            catch
            {
                // Best-effort diagnostics only.
            }
        }

        return fallback;
    }

    private static void AddDiagnosticExtraFields(object? extraFields, IDictionary<string, string> fields)
    {
        if (extraFields is null)
        {
            return;
        }

        if (extraFields is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                var key = Convert.ToString(entry.Key, CultureInfo.CurrentCulture) ?? string.Empty;
                var value = Convert.ToString(entry.Value, CultureInfo.CurrentCulture) ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(value))
                {
                    fields[$"ExtraFields.{key}"] = TruncateForDiagnostic(value, 220);
                }
            }

            return;
        }

        if (extraFields is not IEnumerable enumerable || extraFields is string)
        {
            return;
        }

        foreach (var item in enumerable)
        {
            if (item is null)
            {
                continue;
            }

            var key = Convert.ToString(GetPropertyValue(item, "Key"), CultureInfo.CurrentCulture) ?? string.Empty;
            var value = Convert.ToString(GetPropertyValue(item, "Value"), CultureInfo.CurrentCulture) ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(value))
            {
                fields[$"ExtraFields.{key}"] = TruncateForDiagnostic(value, 220);
            }
        }
    }

    private static void ReadDiagnosticExtraFields(
        object? extraFields,
        int row,
        ICollection<(int Row, string Field, string Value)> values)
    {
        if (extraFields is null)
        {
            return;
        }

        if (extraFields is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                var key = Convert.ToString(entry.Key, CultureInfo.CurrentCulture) ?? string.Empty;
                var value = Convert.ToString(entry.Value, CultureInfo.CurrentCulture) ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    values.Add((row, $"ExtraFields.{key}", value));
                }
            }

            return;
        }

        if (extraFields is not IEnumerable enumerable || extraFields is string)
        {
            return;
        }

        foreach (var item in enumerable)
        {
            if (item is null)
            {
                continue;
            }

            var key = Convert.ToString(GetPropertyValue(item, "Key"), CultureInfo.CurrentCulture) ?? string.Empty;
            var value = Convert.ToString(GetPropertyValue(item, "Value"), CultureInfo.CurrentCulture) ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(value))
            {
                values.Add((row, $"ExtraFields.{key}", value));
            }
        }
    }

    private static bool HasLongContinuousTextRun(string text, int minRunLength)
    {
        return GetLongestContinuousTextRunLength(text) >= minRunLength;
    }

    private static int GetLongestContinuousTextRunLength(string text)
    {
        var maxRun = 0;
        var currentRun = 0;
        foreach (var character in text)
        {
            if (char.IsLetterOrDigit(character))
            {
                currentRun++;
                maxRun = Math.Max(maxRun, currentRun);
            }
            else
            {
                currentRun = 0;
            }
        }

        return maxRun;
    }

    private static string TruncateForDiagnostic(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength] + "...";
    }

    private static VendorBridge GetBridge()
    {
        lock (SyncRoot)
        {
            if (bridge is not null)
            {
                return bridge;
            }

            var vendorDir = ResolveVendorDir();
            bridge = new VendorBridge(vendorDir);
            return bridge;
        }
    }

    private static string ResolveVendorDir()
    {
        return ZhenchengRuntimeLocator.ResolveRequired();
    }

    private static string SanitizeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var sanitized = new string((string.IsNullOrWhiteSpace(value) ? "print" : value)
            .Select(character => invalid.Contains(character) ? '_' : character)
            .ToArray());
        return string.IsNullOrWhiteSpace(sanitized) ? "print" : sanitized;
    }

    private sealed class VendorBridge
    {
        private readonly string vendorDir;
        private readonly VendorLoadContext loadContext;
        private readonly Assembly mainAssembly;
        private readonly IReadOnlyList<Assembly> runtimeAssemblies;
        private readonly Type bankUserType;
        private readonly Type flowType;
        private readonly Type templateType;
        private readonly Type configType;
        private readonly Type? pRectType;
        private readonly Type flowListType;
        private readonly MethodInfo configFactory;
        private readonly MethodInfo renderFactory;
        private readonly MethodInfo? vendorGeneratePdfFileMethod;
        private readonly MethodInfo? vendorGeneratePdfDocumentMethod;
        private readonly MethodInfo? stimulsoftExportMethod;
        private readonly MethodInfo? stimulsoftImportTemplateDataMethod;
        private readonly MethodInfo? vendorApplicationExportMethod;
        private readonly MethodInfo? vendorSignedPdfMethod;
        private readonly MethodInfo? vendorEveryPageSignedPdfMethod;
        private readonly MethodInfo? vendorWechatLastPageSignedPdfMethod;
        private readonly MethodInfo? templateListMethod;
        private readonly MethodInfo generatePdfMethod;

        public VendorBridge(string vendorDir)
        {
            this.vendorDir = vendorDir;
            var mainDll = Path.Combine(vendorDir, ZhenchengRuntimeLocator.MainDllName);
            var previousDirectory = Directory.GetCurrentDirectory();

            try
            {
                Directory.SetCurrentDirectory(vendorDir);
                Environment.SetEnvironmentVariable(
                    "PATH",
                    vendorDir + Path.PathSeparator + (Environment.GetEnvironmentVariable("PATH") ?? string.Empty));
                loadContext = new VendorLoadContext(mainDll);
                mainAssembly = loadContext.LoadFromAssemblyPath(mainDll);
                if (mainAssembly.EntryPoint?.DeclaringType is { } entryPointType)
                {
                    RuntimeHelpers.RunClassConstructor(entryPointType.TypeHandle);
                }
                var coreAssembly = LoadVendorAssemblyIfPresent("caiwu-core.dll");
                foreach (var stimulsoftDll in Directory.EnumerateFiles(vendorDir, "Stimulsoft*.dll"))
                {
                    LoadVendorAssemblyIfPresent(Path.GetFileName(stimulsoftDll));
                }
                runtimeAssemblies = loadContext.Assemblies
                    .Append(mainAssembly)
                    .Concat(coreAssembly is null ? [] : [coreAssembly])
                    .Distinct()
                    .ToList();
                bankUserType = ResolveRuntimeType(runtimeAssemblies, "MainEntry.entity.BankUser", "caiwu_core.entity.BankUser");
                flowType = ResolveRuntimeType(runtimeAssemblies, "MainEntry.entity.GenerateFlowRecord", "caiwu_core.entity.GenerateFlowRecord");
                templateType = ResolveRuntimeType(runtimeAssemblies, "MainEntry.entity.PDFTemplate", "caiwu_core.entity.PDFTemplate");
                configType = ResolveRuntimeType(runtimeAssemblies, "MainEntry.entity.PdfConfig.PDFConfig", "caiwu_core.entity.PdfConfig.PDFConfig");
                pRectType = ResolveRuntimeTypeOrDefault(runtimeAssemblies, "MainEntry.entity.PRect", "caiwu_core.entity.PRect");
                flowListType = typeof(List<>).MakeGenericType(flowType);

                var types = GetRuntimeTypes(runtimeAssemblies).ToList();
                vendorApplicationExportMethod = GetLoadableTypes(mainAssembly)
                    .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    .FirstOrDefault(IsVendorApplicationExportMethod);
                vendorSignedPdfMethod = pRectType is null
                    ? null
                    : types.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                        .Where(IsVendorSignedPdfMethod)
                        // Prefer the runtime's standard five-argument signer;
                        // the WeChat last-page-only path is resolved separately
                        // below and therefore does not alter other templates.
                        .FirstOrDefault(method => method.Name.Length == 1 && method.Name[0] == '\u0006')
                        ?? types.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                            .Where(IsVendorSignedPdfMethod)
                            .FirstOrDefault(method => method.Name.Length == 1 && method.Name[0] == '\u0008')
                        ?? types.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                            .FirstOrDefault(IsVendorSignedPdfMethod);
                vendorEveryPageSignedPdfMethod = vendorSignedPdfMethod?.DeclaringType?
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(method => method.Name.Length == 1
                        && method.Name[0] == '\u0002'
                        && IsVendorSignedPdfMethod(method));
                vendorWechatLastPageSignedPdfMethod = pRectType is null
                    ? null
                    : types.SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                        .FirstOrDefault(method => method.Name.Length == 1
                            && method.Name[0] == '\u0006'
                            && IsVendorShortSignedPdfMethod(method));
                templateListMethod = FindTemplateListMethod(types);
                configFactory = types
                    .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    .FirstOrDefault(method =>
                        method.ReturnType == configType
                        && method.GetParameters() is [{ ParameterType: var parameterType }]
                        && parameterType == typeof(string))
                    ?? throw new MissingMethodException("PDFConfig factory was not found.");

                renderFactory = FindRenderFactory(types)
                    ?? throw new MissingMethodException("PDF render factory was not found.");
                var pdfUtilType = ResolveRuntimeTypeOrDefault(
                    runtimeAssemblies,
                    "MainEntry.utils.PdfUtil",
                    "caiwu_core.utils.PdfUtil");
                vendorGeneratePdfFileMethod = FindVendorGeneratePdfFileMethod(
                    pdfUtilType is null ? types : types.Prepend(pdfUtilType).ToList());
                vendorGeneratePdfDocumentMethod = pdfUtilType?
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(method => method.Name == "GeneratePDFDocument"
                        && method.ReturnType.FullName == "QuestPDF.Infrastructure.IDocument"
                        && method.GetParameters() is var parameters
                        && parameters.Length == 3
                        && parameters[0].ParameterType == bankUserType
                        && parameters[1].ParameterType == flowListType
                        && parameters[2].ParameterType == templateType);
                var isolatedPdfEditorType = ResolveRuntimeTypeOrDefault(
                    runtimeAssemblies,
                    "MainEntry.utils.PdfEditorCoreUtil",
                    "caiwu_core.utils.PdfEditorCoreUtil");
                stimulsoftExportMethod = isolatedPdfEditorType?
                    .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    .FirstOrDefault(DefaultStimulsoftExporter.IsStimulsoftExportMethod)
                    ?? types
                    .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    .FirstOrDefault(DefaultStimulsoftExporter.IsStimulsoftExportMethod);
                stimulsoftImportTemplateDataMethod = isolatedPdfEditorType?
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(method => method.Name == "ImportTemplateData"
                        && method.ReturnType == typeof(string)
                        && method.GetParameters() is [{ ParameterType: var parameterType }]
                        && parameterType == typeof(byte[]));

                var questPdfAssembly = LoadQuestPdfAssembly();
                SetQuestPdfLicense(questPdfAssembly);
                ConfigureQuestPdfFonts(questPdfAssembly, vendorDir);
                PrimeVendorDynamicImageCache(mainAssembly, vendorDir);
                generatePdfMethod = FindGeneratePdfMethod(questPdfAssembly);
            }
            finally
            {
                if (Directory.Exists(previousDirectory))
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }
            }
        }

        private bool IsVendorSignedPdfMethod(MethodInfo method)
        {
            if (pRectType is null)
            {
                return false;
            }

            var parameters = method.GetParameters();
            return parameters.Length == 5
                && method.DeclaringType?.Assembly == pRectType.Assembly
                && parameters[0].ParameterType == typeof(Stream)
                && parameters[1].ParameterType == typeof(Stream).MakeByRefType()
                && parameters[2].ParameterType == pRectType
                && parameters[3].ParameterType == typeof(string)
                && parameters[4].ParameterType == typeof(string);
        }

        private bool IsVendorShortSignedPdfMethod(MethodInfo method)
        {
            if (pRectType is null)
            {
                return false;
            }

            var parameters = method.GetParameters();
            return method.DeclaringType?.Assembly == pRectType.Assembly
                && parameters.Length == 4
                && parameters[0].ParameterType == typeof(Stream)
                && parameters[1].ParameterType == typeof(Stream).MakeByRefType()
                && parameters[2].ParameterType == pRectType
                && parameters[3].ParameterType == typeof(string);
        }

        public bool TryExport(PrintRenderContext context, string path)
        {
            var previousDirectory = Directory.GetCurrentDirectory();
            using var renderDirectory = CreateVendorRenderDirectory(context);
            Directory.SetCurrentDirectory(renderDirectory?.Path ?? vendorDir);
            try
            {
                var resolvedTemplate = ResolveTemplate(context);
                if (resolvedTemplate is null)
                {
                    return false;
                }

                if (resolvedTemplate.Config is null)
                {
                    if (string.IsNullOrWhiteSpace(context.Template.PdfData)
                        && string.IsNullOrWhiteSpace(resolvedTemplate.PdfData))
                    {
                        return false;
                    }

                    try
                    {
                        if (DefaultStimulsoftExporter.ExportOrThrow(
                                vendorDir,
                                CreateRenderContext(context, resolvedTemplate),
                                path))
                        {
                            return true;
                        }

                        if (stimulsoftExportMethod is not null)
                        {
                            InitializeVendorExportType(stimulsoftExportMethod);
                            var vendorBankUser = CreateVendorBankUser(context);
                            var vendorRecords = CreateVendorFlowRecords(context);
                            ApplyTemplateSpecificBankUserFieldsFromVendorRecords(context, vendorBankUser, vendorRecords);
                            TryWritePrintRenderProbe(context, path, vendorRecords, "vendor-stimulsoft-direct", vendorBankUser);
                            var vendorTemplate = resolvedTemplate.Template
                                ?? CreateVendorTemplate(context, resolvedTemplate, resolvedTemplate.PageRows);
                            var sourcePdfData = PrepareStimulsoftPdfData(
                                context,
                                FirstNotBlank(resolvedTemplate.PdfData, context.Template.PdfData));
                            Set(vendorTemplate, "PdfData", sourcePdfData);
                            stimulsoftExportMethod.Invoke(null, [vendorBankUser, vendorRecords, vendorTemplate, path]);
                            return File.Exists(path) && new FileInfo(path).Length > 0;
                        }

                        return DefaultStimulsoftExporter.ExportOrThrow(
                            vendorDir,
                            CreateRenderContext(context, resolvedTemplate),
                            path);
                    }
                    catch (Exception ex)
                    {
                        TryWritePrintFailureDiagnostic(context, path, ex, renderBranch: "vendor-stimulsoft");
                        var wrapped = CreateRenderException("Stimulsoft", context.Template, ex);
                        MarkPrintDiagnosticsWritten(wrapped);
                        throw wrapped;
                    }
                }

                using var registrationScope = IsIcbcPersonalElectronicTemplate(context)
                    ? IcbcElectronicRegistrationFallback.BeginScope(
                        runtimeAssemblies,
                        ResolveIcbcQrCodeValue(context, CreateValueMap(context.BankUser)))
                    : null;
                var vendorContext = CreateVendorPrintContext(context);
                var bankUser = CreateVendorBankUser(vendorContext);
                var records = CreateVendorFlowRecords(vendorContext);
                ApplyTemplateSpecificBankUserFieldsFromVendorRecords(vendorContext, bankUser, records);
                TryWritePrintRenderProbe(context, path, records, "vendor-records-created", bankUser);
                try
                {
                    PrimeVendorDynamicImageCache(mainAssembly, vendorDir);
                    if (!IsDefaultQuestPdfBridgeDisabled()
                        && !IsAgriculturalBankPersonalPaperTemplate(context)
                        && !IsCcbPersonalBlackStampTemplate(context)
                        && !ShouldBypassDefaultQuestPdfBridge(context)
                        && !HasLocalPageRowsOverride(context, resolvedTemplate)
                        && !ShouldUseIcbcFallbackStampCode(context))
                    {
                        try
                        {
                            if (DefaultQuestPdfExporter.ExportOrThrow(vendorDir, vendorContext, path))
                            {
                                NormalizeImportedDocumentSerialNumbersInPdf(context, path);
                                return true;
                            }
                        }
                        catch (Exception)
                        {
                            if (IsPrintBridgeDebugEnabled())
                            {
                                throw;
                            }

                            // Keep the isolated vendor context as a fallback. Some
                            // older templates are sensitive to the exact assembly
                            // loading path, so a default-context miss should not
                            // block templates that already render successfully.
                        }
                    }

                    return TryExportWithVendorQuestPdf(vendorContext, resolvedTemplate, bankUser, records, path);
                }
                catch (Exception ex)
                {
                    TryWritePrintFailureDiagnostic(context, path, ex, records, bankUser, "vendor-questpdf");
                    var wrapped = CreateRenderException("QuestPDF", context.Template, ex);
                    MarkPrintDiagnosticsWritten(wrapped);
                    throw wrapped;
                }
            }
            finally
            {
                if (Directory.Exists(previousDirectory))
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }
            }
        }

        public bool TryHydrateTemplate(PrintRenderContext context, PrintTemplate template, bool requirePdfData)
        {
            var previousDirectory = Directory.GetCurrentDirectory();
            Directory.SetCurrentDirectory(vendorDir);
            try
            {
                var resolvedTemplate = ResolveTemplate(context);
                if (resolvedTemplate is null)
                {
                    return false;
                }

                HydrateTemplate(resolvedTemplate, template);
                return requirePdfData
                    ? !string.IsNullOrWhiteSpace(template.PdfData)
                    : resolvedTemplate.Config is not null
                        || resolvedTemplate.Template is not null
                        || !string.IsNullOrWhiteSpace(template.PdfData);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (Directory.Exists(previousDirectory))
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }
            }
        }

        private static void HydrateTemplate(ResolvedTemplate resolvedTemplate, PrintTemplate target)
        {
            if (string.IsNullOrWhiteSpace(target.Name))
            {
                target.Name = resolvedTemplate.Name;
            }

            if (resolvedTemplate.PageRows > 0)
            {
                target.PageRows = resolvedTemplate.PageRows;
            }

            if (!string.IsNullOrWhiteSpace(resolvedTemplate.PdfData))
            {
                target.PdfData = resolvedTemplate.PdfData;
            }

            if (resolvedTemplate.Template is null)
            {
                return;
            }

            target.VendorId = ReadLong(resolvedTemplate.Template, "Id", target.VendorId);
            target.VendorBankId = ReadLong(resolvedTemplate.Template, "BankId", target.VendorBankId);
            var fallbackRows = ReadLong(resolvedTemplate.Template, "PageSize", target.PageRows);
            target.PageRows = resolvedTemplate.Config is null
                ? (int)fallbackRows
                : (int)ReadLong(resolvedTemplate.Config, "RowCount", fallbackRows);
            target.Remark = ReadString(resolvedTemplate.Template, "Remark", target.Remark);
            target.PdfData = ReadString(resolvedTemplate.Template, "PdfData", target.PdfData);
        }

        private VendorRenderDirectory? CreateVendorRenderDirectory(PrintRenderContext context)
        {
            if (!IsPostalPersonalElectronicPrintContext(context))
            {
                return null;
            }

            var sourcePath = ResolveVendorSignedStampPath(context);
            if (!File.Exists(sourcePath))
            {
                return null;
            }

            try
            {
                return new VendorRenderDirectory(sourcePath);
            }
            catch
            {
                return null;
            }
        }

        private sealed class VendorRenderDirectory : IDisposable
        {
            public string Path { get; }

            public VendorRenderDirectory(string sourcePath)
            {
                Path = System.IO.Path.Combine(
                    System.IO.Path.GetTempPath(),
                    "SpeedEmulator",
                    "vendor-render",
                    Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path);
                File.Copy(sourcePath, System.IO.Path.Combine(Path, "BankUser.ZhangImg"));
            }

            public void Dispose()
            {
                try
                {
                    Directory.Delete(Path, recursive: true);
                }
                catch
                {
                    // The directory is only a short-lived rendering compatibility cache.
                }
            }
        }

        private ResolvedTemplate? ResolveTemplate(PrintRenderContext context)
        {
            var hasPdfData = !string.IsNullOrWhiteSpace(context.Template.PdfData);
            var hasQuestPdfLayout = !context.Template.IsSystem
                && !hasPdfData
                && PrintTemplateQuestPdfConversionService.HasQuestPdfLayout(context.Template);
            // 微信个人版 must stay on the native QuestPDF route even when a
            // Stimulsoft payload was persisted with the template. The vendor
            // Stimulsoft exporter signs every page internally, whereas this
            // statement requires its certificate signature on the final page
            // only.
            if (hasPdfData
                && !hasQuestPdfLayout
                && !ShouldUseNativeWechatLastPageSignature(context))
            {
                return new ResolvedTemplate(context.Template.Name, null, null, context.Template.PdfData, context.Template.PageRows);
            }

            var candidateNames = GetCandidateTemplateNames(context.Template.Name).ToList();
            var preferNameMatch = HasPreferredTemplateAlias(context.Template.Name);

            var vendorTemplate = LoadVendorTemplate(context, candidateNames, preferNameMatch);
            if (vendorTemplate is not null)
            {
                var vendorName = ReadString(vendorTemplate, "Name", context.Template.Name);
                var vendorPdfData = ReadString(vendorTemplate, "PdfData", string.Empty);
                var vendorPageRows = (int)ReadLong(vendorTemplate, "PageSize", context.Template.PageRows);
                var applyLocalConfig = ShouldApplyLocalPdfConfig(context);
                var effectivePageRows = applyLocalConfig && context.Template.PageRows > 0
                    ? context.Template.PageRows
                    : vendorPageRows > 0
                        ? vendorPageRows
                        : context.Template.PageRows;
                var vendorConfig = templateType.GetProperty("PdfConfig", BindingFlags.Public | BindingFlags.Instance)?.GetValue(vendorTemplate)
                    ?? CreateVendorConfig(candidateNames.Prepend(vendorName));
                if (vendorConfig is null)
                {
                    return string.IsNullOrWhiteSpace(vendorPdfData)
                        ? null
                        : new ResolvedTemplate(vendorName, null, vendorTemplate, vendorPdfData, effectivePageRows);
                }

                if (applyLocalConfig)
                {
                    ApplyLocalPdfConfigToVendorConfig(vendorConfig, context.Template.Config, context.Template.PageRows);
                }
                DisableVendorSecondarySort(vendorConfig);
                Set(vendorTemplate, "PdfConfig", vendorConfig);
                return new ResolvedTemplate(vendorName, vendorConfig, vendorTemplate, vendorPdfData, effectivePageRows);
            }

            foreach (var name in candidateNames)
            {
                var config = CreateVendorConfig([name]);
                if (config is not null)
                {
                    if (ShouldApplyLocalPdfConfig(context))
                    {
                        ApplyLocalPdfConfigToVendorConfig(config, context.Template.Config, context.Template.PageRows);
                    }
                    DisableVendorSecondarySort(config);
                    var pageRows = context.Template.PageRows > 0
                        ? context.Template.PageRows
                        : (int)ReadLong(config, "RowCount", 0);
                    return new ResolvedTemplate(name, config, null, string.Empty, pageRows);
                }
            }

            if (hasPdfData
                && !hasQuestPdfLayout
                && !ShouldUseNativeWechatLastPageSignature(context))
            {
                return new ResolvedTemplate(context.Template.Name, null, null, context.Template.PdfData, context.Template.PageRows);
            }

            return null;
        }

        private object? CreateVendorConfig(IEnumerable<string> names)
        {
            foreach (var name in names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.Ordinal))
            {
                try
                {
                    if (configFactory.Invoke(null, [name]) is { } config)
                    {
                        return config;
                    }
                }
                catch
                {
                    // Not every display name has a matching hard-coded config.
                    // Continue with aliases so one miss does not block preview.
                }
            }

            return null;
        }

        private object? LoadVendorTemplate(
            PrintRenderContext context,
            IReadOnlyCollection<string> candidateNames,
            bool preferNameMatch)
        {
            if (templateListMethod is null)
            {
                return null;
            }

            var parameterType = templateListMethod.GetParameters()[0].ParameterType;
            foreach (var bankId in GetVendorTemplateBankIds(context))
            {
                try
                {
                    var argument = Convert.ChangeType(bankId, parameterType, CultureInfo.InvariantCulture);
                    if (templateListMethod.Invoke(null, [argument]) is not IEnumerable enumerable)
                    {
                        continue;
                    }

                    var templates = enumerable.Cast<object>().ToList();
                    if (!preferNameMatch)
                    {
                        var byId = context.Template.VendorId > 0
                            ? templates.FirstOrDefault(item => ReadLong(item, "Id", 0) == context.Template.VendorId)
                            : null;
                        if (byId is not null)
                        {
                            return byId;
                        }
                    }

                    var byName = candidateNames
                        .Select(candidate => templates.FirstOrDefault(item =>
                            string.Equals(ReadString(item, "Name", string.Empty), candidate, StringComparison.Ordinal)))
                        .FirstOrDefault(item => item is not null);
                    if (byName is not null)
                    {
                        return byName;
                    }
                }
                catch
                {
                    // Some vendor bank ids can fail if the local template store is incomplete.
                }
            }

            return null;
        }

        private static IEnumerable<long> GetVendorTemplateBankIds(PrintRenderContext context)
        {
            var ids = new List<long>
            {
                context.Template.VendorBankId,
                context.Template.BankId,
                context.Bank.Id
            };

            if (context.Template.Name.StartsWith("\u519c\u5546\u94f6\u884c\u5bf9\u516c\u7248", StringComparison.Ordinal))
            {
                ids.Add(109);
            }

            if (context.Bank.Id == 104
                || context.Template.BankId == 104
                || context.Template.Name.StartsWith("\u5de5\u884c\u5bf9\u516c", StringComparison.Ordinal))
            {
                ids.Add(108);
            }

            return ids.Where(id => id > 0).Distinct();
        }

        private static InvalidOperationException CreateRenderException(string renderer, PrintTemplate template, Exception ex)
        {
            var root = UnwrapReflectionException(ex);
            var rawMessage = string.IsNullOrWhiteSpace(root.Message) ? ex.Message : root.Message;
            var templateName = string.IsNullOrWhiteSpace(template.Name) ? "未命名模板" : template.Name;

            if (string.Equals(renderer, "QuestPDF", StringComparison.OrdinalIgnoreCase)
                && rawMessage.Contains("conflicting size constraints", StringComparison.OrdinalIgnoreCase))
            {
                return new InvalidOperationException(
                    $"模板“{templateName}”走 QuestPDF 硬编码模板，当前字段或数据长度与模板页面尺寸冲突。请先换同银行其它模板，或缩短过长字段后再生成。原始错误：{rawMessage}",
                    root);
            }

            if (string.Equals(renderer, "Stimulsoft", StringComparison.OrdinalIgnoreCase))
            {
                return new InvalidOperationException(
                    $"模板“{templateName}”走 Stimulsoft 模板流，渲染失败。请检查模板数据、运行时文件和授权环境是否完整。原始错误：{rawMessage}",
                    root);
            }

            return new InvalidOperationException($"模板“{templateName}”渲染失败：{rawMessage}", root);
        }

        private static Exception UnwrapReflectionException(Exception ex)
        {
            var current = ex;
            while (current is TargetInvocationException && current.InnerException is not null)
            {
                current = current.InnerException;
            }

            return current.GetBaseException();
        }

        private static bool IsDefaultQuestPdfBridgeDisabled()
        {
            return string.Equals(
                Environment.GetEnvironmentVariable("SPEEDEMULATOR_DISABLE_DEFAULT_QUESTPDF_BRIDGE"),
                "1",
                StringComparison.Ordinal);
        }

        private static bool IsPrintBridgeDebugEnabled()
        {
            return string.Equals(
                Environment.GetEnvironmentVariable("SPEEDEMULATOR_PRINT_BRIDGE_DEBUG"),
                "1",
                StringComparison.Ordinal);
        }

        private object CreateVendorBankUser(PrintRenderContext context)
        {
            var target = Activator.CreateInstance(bankUserType) ?? throw new InvalidOperationException("Cannot create vendor BankUser.");
            var values = CreateValueMap(context.BankUser);
            ApplyMatchingProperties(target, values);

            Set(target, "Id", context.BankUser.Id);
            Set(target, "BankId", GetVendorBankId(context));
            Set(target, "Username", FirstNotBlank(context.BankUser.AccountName, GetValue(values, "Username"), GetValue(values, "AccountName")));
            var accountNumber = NormalizePrintNumber(context, FirstNotBlank(context.BankUser.AccountNo, context.BankUser.CardNo, GetValue(values, "AccountNum"), GetValue(values, "Account"), GetValue(values, "CardNum")));
            var userNumber = NormalizePrintNumber(context, ResolveBankUserNumber(context, values));
            var customerNo = FirstNotBlank(GetValue(values, "CustomerNo"), userNumber);
            var printNo = FirstNotBlank(GetValue(values, "PrintNo"), userNumber);
            if (IsAgriculturalBankPersonalPaperTemplate(context))
            {
                userNumber = ResolveAgriculturalPersonalPaperSequence(context, values);
                customerNo = userNumber;
                printNo = userNumber;
            }

            Set(target, "UserNum", userNumber);
            Set(target, "AccountNum", accountNumber);
            Set(target, "Account", accountNumber);
            Set(target, "CardNum", accountNumber);
            Set(target, "CustomerNo", customerNo);
            Set(target, "PrintNo", printNo);
            Set(target, "IdNum", FirstNotBlank(context.BankUser.IdNumber, GetValue(values, "IdNum")));
            Set(target, "StartTime", context.BankUser.StartDate);
            Set(target, "EndTime", context.BankUser.EndDate);
            Set(target, "OpenBranch", ResolveVendorOpenBranch(context, values));
            Set(target, "Currency", NormalizeCurrency(FirstNotBlank(context.BankUser.Currency, GetValue(values, "Currency"))));
            Set(target, "Remark", context.BankUser.Remark);
            Set(target, "InitialBalance", (double)context.BankUser.OpeningBalance);
            Set(target, "IsAutoInterest", context.BankUser.AutoCalculateInterest);
            ApplyVendorBankUserStampFields(context, target, context.BankUser, values);
            Set(target, "BankTitle", context.Bank.Name);
            ApplyConfiguredDesignerBankUserFields(context, target, values);
            ApplyTemplateSpecificBankUserFields(context, target, values);
            ApplyAgriculturalElectronicReceiptNumber(context, target, values);
            return target;
        }

        private IList CreateVendorFlowRecords(PrintRenderContext context)
        {
            var records = (IList)(Activator.CreateInstance(flowListType) ?? throw new InvalidOperationException("Cannot create vendor flow list."));
            var printRecords = GetVendorPrintRecords(context);
            for (var index = 0; index < printRecords.Count; index++)
            {
                var source = printRecords[index];
                var target = Activator.CreateInstance(flowType) ?? throw new InvalidOperationException("Cannot create vendor flow record.");
                var values = CreateFlowRecordPrintValues(context.Bank, source);
                ApplyPrintFieldFallbacks(context.Bank, source, values);
                ApplyMatchingProperties(target, values);

                var tradeMoney = source.TradeMoney ?? ParseNullableDouble(GetValue(values, "TradeMoney")) ?? 0d;
                Set(target, "Index", ResolveVendorPrintRecordIndex(context, source, index));
                Set(target, "Id", source.Id);
                Set(target, "BankId", GetVendorBankId(context));
                Set(target, "BankUserId", context.BankUser.Id);
                var accountNumber = NormalizePrintNumber(context, FirstNotBlank(
                    GetValue(values, "AccountNum"),
                    GetValue(values, "Account"),
                    context.BankUser.AccountNo));
                var serialNumber = ResolveVendorPrintSerialNumber(context, source, values);
                var logNumber = FirstNotBlank(source.LogNum, GetValue(values, "LogNum"));
                Set(target, "AccountNum", accountNumber);
                Set(target, "Account", accountNumber);
                Set(target, "SequenceNum", ResolveVendorPrintSequenceNumber(context, values, serialNumber));
                Set(target, "SerialNum", serialNumber);
                if (IsAgriculturalBank(context.Bank))
                {
                    Set(target, "LogNum", logNumber);
                }
                Set(target, "OppositeAccount", ResolveVendorOppositeAccount(context, source, values));
                Set(target, "AccountTime", source.AccountTime);
                Set(target, "TradeMoney", tradeMoney);
                Set(target, "Balance", source.Balance);
                Set(target, "IncomeAttribute", FirstNotBlank(source.IncomeAttribute, tradeMoney >= 0 ? "\u6536\u5165" : "\u652F\u51FA"));
                Set(target, "CreditAmount", source.CreditAmount ?? (tradeMoney > 0 ? tradeMoney : null));
                Set(target, "DebitAmount", source.DebitAmount ?? (tradeMoney < 0 ? Math.Abs(tradeMoney) : null));
                ApplyResolvedFlowTextFields(target, context, context.Bank, source, values);
                ApplyTemplateSpecificFlowTextLimits(context, source, values, target);
                records.Add(target);
            }

            return records;
        }

        private bool TryExportWithVendorQuestPdf(
            PrintRenderContext context,
            ResolvedTemplate resolvedTemplate,
            object bankUser,
            IList records,
            string path)
        {
            PrepareAgriculturalElectronicVersion2Counterparties(context, resolvedTemplate.Name, records);
            Exception? lastLayoutException = null;
            foreach (var pageRows in GetVendorQuestPdfPageRowAttempts(context, resolvedTemplate))
            {
                try
                {
                    var template = IsCcbPersonalBlackStampTemplate(context) && resolvedTemplate.Template is not null
                        ? resolvedTemplate.Template
                        : CreateVendorTemplate(context, resolvedTemplate, pageRows);
                    if (IsCcbPersonalBlackStampTemplate(context))
                    {
                        if (vendorGeneratePdfDocumentMethod is null)
                        {
                            throw new MissingMethodException("Vendor PDF document factory was not found.");
                        }

                        var nativeDocument = vendorGeneratePdfDocumentMethod.Invoke(null, [bankUser, records, template]);
                        if (nativeDocument is null)
                        {
                            throw new InvalidOperationException("Vendor PDF document factory returned null.");
                        }

                        generatePdfMethod.Invoke(null, [nativeDocument, path]);
                        return File.Exists(path) && new FileInfo(path).Length > 0;
                    }

                    if (ShouldUseVendorCompletePdfPipeline(context)
                        && TryGenerateWithVendorCompletePdfPipeline(bankUser, records, template, path))
                    {
                        NormalizeEverbrightPersonalElectronicFooterPdf(context, path);
                        return true;
                    }

                    var document = renderFactory.Invoke(null, [bankUser, records, template]);
                    if (document is null)
                    {
                        return false;
                    }

                    NormalizeVendorDynamicImageDocument(context, document);
                    document = PrepareVendorPrintDocument(context, document, bankUser);
                    generatePdfMethod.Invoke(null, [document, path]);
                    NormalizeEverbrightPersonalElectronicFooterPdf(context, path);
                    NormalizeImportedDocumentSerialNumbersInPdf(context, path);
                    ApplyVendorDigitalSignature(context, path);
                    return true;
                }
                catch (Exception ex) when (ShouldRetryVendorQuestPdfWithFewerRows(context, ex, pageRows))
                {
                    lastLayoutException = ex;
                    TryDeleteFile(path);
                }
            }

            if (lastLayoutException is not null)
            {
                throw lastLayoutException;
            }

            return false;
        }

        private bool TryGenerateWithVendorCompletePdfPipeline(
            object bankUser,
            object records,
            object template,
            string path)
        {
            if (vendorGeneratePdfFileMethod is null)
            {
                return false;
            }

            var result = vendorGeneratePdfFileMethod.Invoke(null, [bankUser, records, template, path]);
            if (result is false)
            {
                throw new InvalidOperationException("Vendor complete PDF pipeline returned false.");
            }

            if (!File.Exists(path) || new FileInfo(path).Length == 0)
            {
                throw new InvalidOperationException("Vendor complete PDF pipeline did not create a PDF file.");
            }

            return true;
        }

        private void ApplyVendorDigitalSignature(PrintRenderContext context, string path)
        {
            if (!ShouldUseVendorCompletePdfPipeline(context)
                && !ShouldUseNativeWechatLastPageSignature(context))
            {
                return;
            }

            var signedPdfMethod = ShouldUseNativeWechatLastPageSignature(context)
                ? vendorWechatLastPageSignedPdfMethod ?? vendorSignedPdfMethod
                : vendorSignedPdfMethod;
            if (signedPdfMethod is null || pRectType is null)
            {
                throw new MissingMethodException("Vendor digital signature method was not found.");
            }

            if (!File.Exists(path))
            {
                throw new FileNotFoundException("PDF to be digitally signed was not found.", path);
            }

            var stampPath = ResolveVendorSignedStampPath(context);
            if (string.IsNullOrWhiteSpace(stampPath))
            {
                throw new FileNotFoundException("Vendor signed stamp image was not found.");
            }

            var rect = Activator.CreateInstance(pRectType)
                ?? throw new InvalidOperationException("Vendor signature rectangle was not created.");
            var useWechatFinalPageSignature = ShouldUseNativeWechatLastPageSignature(context);
            var width = useWechatFinalPageSignature
                ? 126d
                : context.Template.Config.SealWidth > 0
                ? context.Template.Config.SealWidth
                : 86d;
            Set(rect, "X", useWechatFinalPageSignature
                // The native signer accepts coordinates from the top-left.
                // The statement's ordinary seal occupies PDF rect
                // [436, 70, 562, 196] (right-bottom), i.e. top-left
                // coordinates (436, 646) on an A4 page.
                ? 436d
                : context.Template.Config.SealRight > 0
                ? context.Template.Config.SealRight
                : 70d);
            Set(rect, "Y", useWechatFinalPageSignature ? 646d : Math.Max(0d, context.Template.Config.SealBottom));
            Set(rect, "Width", width);
            Set(rect, "Height", width);

            var tempPath = path + ".signed-" + Guid.NewGuid().ToString("N") + ".pdf";
            try
            {
                Stream signedStream;
                using (var input = File.OpenRead(path))
                {
                    object?[] arguments = signedPdfMethod.GetParameters().Length == 4
                        ? [input, null, rect, stampPath]
                        : [input, null, rect, stampPath, "电子签章"];
                    signedPdfMethod.Invoke(null, arguments);
                    signedStream = arguments[1] as Stream
                        ?? throw new InvalidOperationException("Vendor signature pipeline did not return a PDF stream.");
                }

                using (signedStream)
                using (var output = File.Create(tempPath))
                {
                    signedStream.Position = 0;
                    signedStream.CopyTo(output);
                }

                File.Move(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteFile(tempPath);
            }
        }

        private static void InitializeVendorExportType(MethodInfo method)
        {
            if (method.DeclaringType is not { } declaringType)
            {
                return;
            }

            RuntimeHelpers.RunClassConstructor(declaringType.TypeHandle);
            foreach (var initializer in declaringType
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Where(candidate => !candidate.IsSpecialName
                    && candidate.ReturnType == typeof(void)
                    && candidate.GetParameters().Length == 0))
            {
                try
                {
                    initializer.Invoke(null, null);
                }
                catch
                {
                }
            }
        }

        private static bool ShouldUseVendorCompletePdfPipeline(PrintRenderContext context)
        {
            var templateName = context.Template.Name;
            if (IsCiticPersonalElectronic3PrintContext(context))
            {
                return true;
            }

            var isPostal = templateName.Contains("邮政", StringComparison.Ordinal)
                || context.Bank.Name.Contains("邮政", StringComparison.Ordinal)
                || context.BankUser.BankName.Contains("邮政", StringComparison.Ordinal);
            return isPostal
                && templateName.Contains("个人", StringComparison.Ordinal)
                && templateName.Contains("电子", StringComparison.Ordinal);
        }

        private static bool ShouldStampWechatPersonalStatementOnEveryPage(PrintRenderContext context)
        {
            return IsWechatBank(context.Bank)
                && (string.Equals(context.Template.Name, "微信个人版", StringComparison.Ordinal)
                    || string.Equals(context.Template.Name, "微信个人版2", StringComparison.Ordinal));
        }

        private static bool ShouldUseNativeWechatLastPageSignature(PrintRenderContext context)
        {
            return IsWechatBank(context.Bank)
                && string.Equals(context.Template.Name, "微信个人版", StringComparison.Ordinal);
        }

        private static bool ShouldBypassDefaultQuestPdfBridge(PrintRenderContext context)
        {
            return ShouldUseVendorCompletePdfPipeline(context)
                || ShouldUseNativeWechatLastPageSignature(context)
                || IsEverbrightCorporateElectronicTemplate(context);
        }

        private static bool HasLocalPageRowsOverride(
            PrintRenderContext context,
            ResolvedTemplate resolvedTemplate)
        {
            if (context.Template.PageRows <= 0)
            {
                return false;
            }

            var vendorRows = ReadLong(
                resolvedTemplate.Template ?? new object(),
                "PageSize",
                0);
            return context.Template.IsPageRowsOverride;
        }

        private static bool IsEverbrightCorporateElectronicTemplate(PrintRenderContext context)
        {
            return IsEverbrightCorporatePrintContext(context)
                && context.Template.Name.Contains("光大对公电子版", StringComparison.Ordinal);
        }

        private static bool IsBocomCorporateElectronicTemplate(PrintRenderContext context)
        {
            return (context.Bank.Name.Contains("交行对公", StringComparison.Ordinal)
                    || context.BankUser.BankName.Contains("交行对公", StringComparison.Ordinal))
                && context.Template.Name.Contains("交行对公电子版", StringComparison.Ordinal);
        }

        private static IEnumerable<int?> GetVendorQuestPdfPageRowAttempts(
            PrintRenderContext context,
            ResolvedTemplate resolvedTemplate)
        {
            var pageRows = resolvedTemplate.PageRows > 0 ? resolvedTemplate.PageRows : context.Template.PageRows;
            if (pageRows <= 0)
            {
                yield return null;
                yield break;
            }

            // The vendor Everbright corporate electronic template reserves one
            // configured row for its repeating page structure. Passing all 17
            // configured rows makes QuestPDF place row 17 alone on a spill page,
            // while the vendor paginator still starts the next 17-row batch on a
            // new page. Use the actual printable capacity for this template.
            if (IsEverbrightCorporateElectronicTemplate(context) && pageRows == 17)
            {
                pageRows = 16;
            }

            // The 22nd row fills the last table slot and pushes the statement
            // cutoff footer onto a page of its own. Keep one slot for that footer
            // so the following vendor batch does not start after an empty page.
            if (IsBocomCorporateElectronicTemplate(context) && pageRows == 22)
            {
                pageRows = 21;
            }

            yield return pageRows;

            if (!IsPaperPrintTemplate(context))
            {
                yield break;
            }

            for (var rows = pageRows - 1; rows >= 1; rows--)
            {
                yield return rows;
            }
        }

        private static bool ShouldRetryVendorQuestPdfWithFewerRows(PrintRenderContext context, Exception ex, int? pageRows)
        {
            return pageRows > 1
                && IsPaperPrintTemplate(context)
                && IsQuestPdfLayoutConflict(ex);
        }

        private static bool IsQuestPdfLayoutConflict(Exception ex)
        {
            for (Exception? current = ex; current is not null; current = current.InnerException)
            {
                var typeName = current.GetType().FullName ?? string.Empty;
                var message = current.Message ?? string.Empty;
                if (typeName.Contains("DocumentLayoutException", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("conflicting size constraints", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("Decoration slot", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("more space than is available", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            var root = UnwrapReflectionException(ex);
            var rootTypeName = root.GetType().FullName ?? string.Empty;
            var rootMessage = root.Message ?? string.Empty;
            return rootTypeName.Contains("DocumentLayoutException", StringComparison.OrdinalIgnoreCase)
                || rootMessage.Contains("conflicting size constraints", StringComparison.OrdinalIgnoreCase)
                || rootMessage.Contains("Decoration slot", StringComparison.OrdinalIgnoreCase)
                || rootMessage.Contains("more space than is available", StringComparison.OrdinalIgnoreCase);
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Ignore intermediate render artifacts; the next attempt can
                // normally overwrite the same preview path.
            }
        }

        private object CreateVendorTemplate(PrintRenderContext context, ResolvedTemplate resolvedTemplate)
        {
            return CreateVendorTemplate(context, resolvedTemplate, null);
        }

        private object CreateVendorTemplate(PrintRenderContext context, ResolvedTemplate resolvedTemplate, int? pageRowsOverride)
        {
            var target = Activator.CreateInstance(templateType) ?? throw new InvalidOperationException("Cannot create vendor PDFTemplate.");
            var source = resolvedTemplate.Template;
            Set(target, "Id", source is null ? context.Template.VendorId : ReadLong(source, "Id", context.Template.VendorId));
            Set(target, "BankId", source is null ? GetVendorBankId(context) : ReadLong(source, "BankId", GetVendorBankId(context)));
            Set(target, "IsSystem", source is null ? context.Template.IsSystem : ReadBoolean(source, "IsSystem", context.Template.IsSystem));
            Set(target, "Name", resolvedTemplate.Name);
            Set(target, "PageSize", pageRowsOverride ?? (source is null ? resolvedTemplate.PageRows : ReadLong(source, "PageSize", resolvedTemplate.PageRows)));
            Set(target, "Remark", source is null ? context.Template.Remark : ReadString(source, "Remark", context.Template.Remark));
            Set(target, "PdfConfig", resolvedTemplate.Config);
            Set(target, "PdfData", FirstNotBlank(source is null ? null : ReadString(source, "PdfData", string.Empty), resolvedTemplate.PdfData, context.Template.PdfData));
            return target;
        }

        private static long GetVendorBankId(PrintRenderContext context)
        {
            return context.Template.VendorBankId > 0 ? context.Template.VendorBankId : context.Bank.Id;
        }

        private Assembly LoadQuestPdfAssembly()
        {
            var loaded = loadContext.Assemblies.FirstOrDefault(item => item.GetName().Name == "QuestPDF");
            return loaded ?? loadContext.LoadFromAssemblyPath(Path.Combine(vendorDir, "QuestPDF.dll"));
        }

        private static void SetQuestPdfLicense(Assembly questPdfAssembly)
        {
            var settingsType = questPdfAssembly.GetType("QuestPDF.Settings");
            var licenseProperty = settingsType?.GetProperty("License", BindingFlags.Public | BindingFlags.Static);
            if (licenseProperty is null)
            {
                return;
            }

            var licenseType = Nullable.GetUnderlyingType(licenseProperty.PropertyType) ?? licenseProperty.PropertyType;
            if (!licenseType.IsEnum)
            {
                return;
            }

            var value = Enum.Parse(licenseType, "Community");
            licenseProperty.SetValue(null, value);

            var debugProperty = settingsType?.GetProperty("EnableDebugging", BindingFlags.Public | BindingFlags.Static);
            if (debugProperty?.PropertyType == typeof(bool) && debugProperty.CanWrite)
            {
                debugProperty.SetValue(null, IsPrintBridgeDebugEnabledGlobal());
            }
        }

        private static void ConfigureQuestPdfFonts(Assembly questPdfAssembly, string vendorDir)
        {
            var bundledFontsDir = Path.Combine(vendorDir, "static", "fonts");
            var legacyFontsDir = Path.Combine(vendorDir, "fonts");
            var fontsDir = Directory.Exists(bundledFontsDir) ? bundledFontsDir : legacyFontsDir;
            var fontPath = Path.Combine(fontsDir, "wryh2.ttf");
            if (!Directory.Exists(fontsDir))
            {
                return;
            }

            try
            {
                var settingsType = questPdfAssembly.GetType("QuestPDF.Settings");
                var fontDiscoveryPaths = settingsType?.GetProperty("FontDiscoveryPaths", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var clearMethod = fontDiscoveryPaths?.GetType().GetMethod("Clear", Type.EmptyTypes);
                var addMethod = fontDiscoveryPaths?.GetType().GetMethod("Add", [typeof(string)]);
                clearMethod?.Invoke(fontDiscoveryPaths, null);
                addMethod?.Invoke(fontDiscoveryPaths, [fontsDir]);
            }
            catch
            {
                // Font discovery is best-effort. The renderer can still work
                // with system fonts if the bundled font API changes.
            }

            if (!File.Exists(fontPath))
            {
                return;
            }

            try
            {
                var fontManagerType = questPdfAssembly.GetType("QuestPDF.Drawing.FontManager")
                    ?? questPdfAssembly.GetTypes().FirstOrDefault(type => type.Name == "FontManager");
                var registerMethod = fontManagerType?
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(method =>
                    {
                        if (method.Name != "RegisterFontWithCustomName")
                        {
                            return false;
                        }

                        var parameters = method.GetParameters();
                        return parameters.Length == 2
                            && parameters[0].ParameterType == typeof(string)
                            && parameters[1].ParameterType == typeof(Stream);
                    });

                if (registerMethod is not null)
                {
                    using var stream = File.OpenRead(fontPath);
                    registerMethod.Invoke(null, ["微信", stream]);
                }
            }
            catch
            {
                // Registering the exact vendor font improves print parity, but
                // should not prevent preview generation if the font was already
                // registered or the QuestPDF API changed.
            }
        }

        private static MethodInfo FindGeneratePdfMethod(Assembly questPdfAssembly)
        {
            return questPdfAssembly.GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .FirstOrDefault(method =>
                {
                    if (method.Name != "GeneratePdf")
                    {
                        return false;
                    }

                    var parameters = method.GetParameters();
                    return parameters.Length == 2
                        && parameters[0].ParameterType.FullName == "QuestPDF.Infrastructure.IDocument"
                        && parameters[1].ParameterType == typeof(string);
                })
                ?? throw new MissingMethodException("QuestPDF GeneratePdf extension was not found.");
        }

        private MethodInfo? FindRenderFactory(IReadOnlyCollection<Type> types)
        {
            static IEnumerable<MethodInfo> StaticMethods(Type type)
            {
                return type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            }

            bool IsRenderFactory(MethodInfo method)
            {
                var parameters = method.GetParameters();
                return parameters.Length == 3
                    && parameters[0].ParameterType == bankUserType
                    && parameters[1].ParameterType == flowListType
                    && parameters[2].ParameterType == templateType
                    && method.ReturnType.FullName == "QuestPDF.Infrastructure.IDocument";
            }

            var vendorPrintFactory = types
                .Where(type => string.Equals(type.Name, "_0003_001A_0016", StringComparison.Ordinal))
                .SelectMany(StaticMethods)
                .FirstOrDefault(IsRenderFactory);

            return vendorPrintFactory
                ?? types.SelectMany(StaticMethods).FirstOrDefault(IsRenderFactory);
        }

        private MethodInfo? FindTemplateListMethod(IReadOnlyCollection<Type> types)
        {
            var listTemplateType = typeof(List<>).MakeGenericType(templateType);
            return types
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                .FirstOrDefault(method =>
                {
                    var parameters = method.GetParameters();
                    return parameters.Length == 1
                        && (parameters[0].ParameterType == typeof(long) || parameters[0].ParameterType == typeof(int))
                        && method.ReturnType == listTemplateType;
                });
        }

        private static string ReadString(object source, string propertyName, string fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            var text = Convert.ToString(value, CultureInfo.CurrentCulture);
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }

        private static long ReadLong(object source, string propertyName, long fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            if (value is long number)
            {
                return number;
            }

            if (value is int integer)
            {
                return integer;
            }

            return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : fallback;
        }

        private static bool ReadBoolean(object source, string propertyName, bool fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            if (value is bool boolean)
            {
                return boolean;
            }

            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var parsed)
                ? parsed
                : fallback;
        }

        private Assembly? LoadVendorAssemblyIfPresent(string assemblyFileName)
        {
            var path = Path.Combine(vendorDir, assemblyFileName);
            if (!File.Exists(path))
            {
                return null;
            }

            var assemblyName = AssemblyName.GetAssemblyName(path).Name;
            return loadContext.Assemblies.FirstOrDefault(assembly =>
                string.Equals(assembly.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase))
                ?? loadContext.LoadFromAssemblyPath(path);
        }

        private MethodInfo? FindVendorGeneratePdfFileMethod(IReadOnlyCollection<Type> types)
        {
            return types
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .FirstOrDefault(method =>
                {
                    if (!string.Equals(method.Name, "GeneratePDFFile", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    var parameters = method.GetParameters();
                    return parameters.Length == 4
                        && parameters[0].ParameterType == bankUserType
                        && parameters[1].ParameterType == flowListType
                        && parameters[2].ParameterType == templateType
                        && parameters[3].ParameterType == typeof(string);
                });
        }

        private bool IsVendorApplicationExportMethod(MethodInfo method)
        {
            var parameters = method.GetParameters();
            return method.ReturnType == typeof(void)
                && parameters.Length == 4
                && parameters[0].ParameterType == bankUserType
                && parameters[1].ParameterType == flowListType
                && parameters[2].ParameterType == templateType
                && parameters[3].ParameterType == typeof(string);
        }

        private static PrintRenderContext CreateRenderContext(PrintRenderContext context, ResolvedTemplate resolvedTemplate)
        {
            if (string.IsNullOrWhiteSpace(resolvedTemplate.PdfData))
            {
                return context;
            }

            var template = context.Template.Clone();
            template.Name = resolvedTemplate.Name;
            template.PdfData = resolvedTemplate.PdfData;
            template.PageRows = resolvedTemplate.PageRows;

            return new PrintRenderContext
            {
                Bank = context.Bank,
                BankUser = context.BankUser,
                Records = context.Records,
                Template = template
            };
        }

        private sealed record ResolvedTemplate(string Name, object? Config, object? Template, string PdfData = "", int PageRows = 0);
    }

    private sealed class DefaultQuestPdfExporter
    {
        private static readonly object ExporterSyncRoot = new();
        private static readonly HashSet<string> ResolverDirectories = new(StringComparer.OrdinalIgnoreCase);
        private static DefaultQuestPdfExporter? current;

        private readonly string vendorDir;
        private readonly Assembly mainAssembly;
        private readonly Type bankUserType;
        private readonly Type flowType;
        private readonly Type templateType;
        private readonly Type configType;
        private readonly Type flowListType;
        private readonly MethodInfo configFactory;
        private readonly MethodInfo renderFactory;
        private readonly MethodInfo? templateListMethod;
        private readonly MethodInfo generatePdfMethod;

        private DefaultQuestPdfExporter(string vendorDir)
        {
            this.vendorDir = vendorDir;
            RegisterResolver(vendorDir);
            LoadOptionalAssemblies(vendorDir, "caiwu-core.dll");
            LoadOptionalAssemblies(vendorDir, "QuestPDF.dll");
            LoadOptionalAssemblies(vendorDir, "QuestPdfSkia.dll");
            LoadOptionalAssemblies(vendorDir, "SkiaSharp*.dll");
            LoadOptionalAssemblies(vendorDir, "HarfBuzzSharp.dll");
            LoadOptionalAssemblies(vendorDir, "SixLabors*.dll");

            var mainDll = Path.Combine(vendorDir, ZhenchengRuntimeLocator.MainDllName);
            mainAssembly = AssemblyLoadContext.Default.Assemblies.FirstOrDefault(assembly =>
            {
                try
                {
                    return string.Equals(assembly.Location, mainDll, StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return false;
                }
            }) ?? AssemblyLoadContext.Default.LoadFromAssemblyPath(mainDll);
            if (mainAssembly.EntryPoint?.DeclaringType is { } entryPointType)
            {
                RuntimeHelpers.RunClassConstructor(entryPointType.TypeHandle);
            }

            var runtimeAssemblies = AssemblyLoadContext.Default.Assemblies.Append(mainAssembly).Distinct().ToList();
            bankUserType = ResolveRuntimeType(runtimeAssemblies, "MainEntry.entity.BankUser", "caiwu_core.entity.BankUser");
            flowType = ResolveRuntimeType(runtimeAssemblies, "MainEntry.entity.GenerateFlowRecord", "caiwu_core.entity.GenerateFlowRecord");
            templateType = ResolveRuntimeType(runtimeAssemblies, "MainEntry.entity.PDFTemplate", "caiwu_core.entity.PDFTemplate");
            configType = ResolveRuntimeType(runtimeAssemblies, "MainEntry.entity.PdfConfig.PDFConfig", "caiwu_core.entity.PdfConfig.PDFConfig");
            flowListType = typeof(List<>).MakeGenericType(flowType);

            var types = GetRuntimeTypes(runtimeAssemblies).ToList();
            templateListMethod = FindTemplateListMethod(types);
            configFactory = types
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                .FirstOrDefault(method =>
                    method.ReturnType == configType
                    && method.GetParameters() is [{ ParameterType: var parameterType }]
                    && parameterType == typeof(string))
                ?? throw new MissingMethodException("PDFConfig factory was not found.");

            renderFactory = FindRenderFactory(types)
                ?? throw new MissingMethodException("PDF render factory was not found.");

            var questPdfAssembly = AssemblyLoadContext.Default.Assemblies.FirstOrDefault(item => item.GetName().Name == "QuestPDF")
                ?? AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(vendorDir, "QuestPDF.dll"));
            SetQuestPdfLicense(questPdfAssembly);
            ConfigureQuestPdfFonts(questPdfAssembly, vendorDir);
            PrimeVendorDynamicImageCache(mainAssembly, vendorDir);
            generatePdfMethod = FindGeneratePdfMethod(questPdfAssembly);
        }

        public static bool ExportOrThrow(string vendorDir, PrintRenderContext context, string path)
        {
            if (!string.IsNullOrWhiteSpace(context.Template.PdfData))
            {
                return false;
            }

            var previousDirectory = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(vendorDir);
                var exporter = Get(vendorDir);
                return exporter.Export(context, path);
            }
            finally
            {
                if (Directory.Exists(previousDirectory))
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }
            }
        }

        private static DefaultQuestPdfExporter Get(string vendorDir)
        {
            lock (ExporterSyncRoot)
            {
                if (current is not null && string.Equals(current.vendorDir, vendorDir, StringComparison.OrdinalIgnoreCase))
                {
                    return current;
                }

                current = new DefaultQuestPdfExporter(vendorDir);
                return current;
            }
        }

        private bool Export(PrintRenderContext context, string path)
        {
            var resolvedTemplate = ResolveTemplate(context);
            if (resolvedTemplate is null || resolvedTemplate.Config is null)
            {
                return false;
            }

            if (!context.Template.IsSystem
                && !string.IsNullOrWhiteSpace(context.Template.PdfData)
                && !PrintTemplateQuestPdfConversionService.HasQuestPdfLayout(context.Template)
                && resolvedTemplate.Template is null)
            {
                return false;
            }

            using var registrationScope = IsIcbcPersonalElectronicTemplate(context)
                ? IcbcElectronicRegistrationFallback.BeginScope(
                    AssemblyLoadContext.Default.Assemblies,
                    ResolveIcbcQrCodeValue(context, CreateValueMap(context.BankUser)))
                : null;
            var bankUser = CreateBankUser(context);
            var records = CreateFlowRecords(context);
            ApplyTemplateSpecificBankUserFieldsFromVendorRecords(context, bankUser, records);
            PrepareAgriculturalElectronicVersion2Counterparties(context, resolvedTemplate.Name, records);
            TryWritePrintRenderProbe(context, path, records, "default-questpdf", bankUser);
            PrimeVendorDynamicImageCache(mainAssembly, vendorDir);
            var template = resolvedTemplate.Template ?? CreateTemplate(context, resolvedTemplate);
            var document = renderFactory.Invoke(null, [bankUser, records, template]);
            if (document is null)
            {
                return false;
            }

            NormalizeVendorDynamicImageDocument(context, document);
            document = PrepareVendorPrintDocument(context, document, bankUser);
            generatePdfMethod.Invoke(null, [document, path]);
            NormalizeEverbrightPersonalElectronicFooterPdf(context, path);
            NormalizeImportedDocumentSerialNumbersInPdf(context, path);
            return File.Exists(path);
        }

        private ResolvedTemplate? ResolveTemplate(PrintRenderContext context)
        {
            var candidateNames = GetCandidateTemplateNames(context.Template.Name).ToList();
            var preferNameMatch = HasPreferredTemplateAlias(context.Template.Name);

            var vendorTemplate = LoadVendorTemplate(context, candidateNames, preferNameMatch);
            if (vendorTemplate is not null)
            {
                var vendorName = ReadString(vendorTemplate, "Name", context.Template.Name);
                var vendorConfig = templateType.GetProperty("PdfConfig", BindingFlags.Public | BindingFlags.Instance)?.GetValue(vendorTemplate)
                    ?? CreateConfig(candidateNames.Prepend(vendorName));
                if (vendorConfig is null)
                {
                    return null;
                }

                if (ShouldApplyLocalPdfConfig(context))
                {
                    ApplyLocalPdfConfigToVendorConfig(vendorConfig, context.Template.Config, context.Template.PageRows);
                }
                DisableVendorSecondarySort(vendorConfig);
                Set(vendorTemplate, "PdfConfig", vendorConfig);
                return new ResolvedTemplate(vendorName, vendorConfig, vendorTemplate);
            }

            foreach (var name in candidateNames)
            {
                var config = CreateConfig([name]);
                if (config is not null)
                {
                    if (ShouldApplyLocalPdfConfig(context))
                    {
                        ApplyLocalPdfConfigToVendorConfig(config, context.Template.Config, context.Template.PageRows);
                    }
                    DisableVendorSecondarySort(config);
                    return new ResolvedTemplate(name, config, null);
                }
            }

            return null;
        }

        private object? CreateConfig(IEnumerable<string> names)
        {
            foreach (var name in names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.Ordinal))
            {
                try
                {
                    if (configFactory.Invoke(null, [name]) is { } config)
                    {
                        return config;
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private object? LoadVendorTemplate(
            PrintRenderContext context,
            IReadOnlyCollection<string> candidateNames,
            bool preferNameMatch)
        {
            if (templateListMethod is null)
            {
                return null;
            }

            var parameterType = templateListMethod.GetParameters()[0].ParameterType;
            foreach (var bankId in GetVendorTemplateBankIds(context))
            {
                try
                {
                    var argument = Convert.ChangeType(bankId, parameterType, CultureInfo.InvariantCulture);
                    if (templateListMethod.Invoke(null, [argument]) is not IEnumerable enumerable)
                    {
                        continue;
                    }

                    var templates = enumerable.Cast<object>().ToList();
                    if (!preferNameMatch)
                    {
                        var byId = context.Template.VendorId > 0
                            ? templates.FirstOrDefault(item => ReadLong(item, "Id", 0) == context.Template.VendorId)
                            : null;
                        if (byId is not null)
                        {
                            return byId;
                        }
                    }

                    var byName = candidateNames
                        .Select(candidate => templates.FirstOrDefault(item =>
                            string.Equals(ReadString(item, "Name", string.Empty), candidate, StringComparison.Ordinal)))
                        .FirstOrDefault(item => item is not null);
                    if (byName is not null)
                    {
                        return byName;
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private object CreateBankUser(PrintRenderContext context)
        {
            var target = Activator.CreateInstance(bankUserType) ?? throw new InvalidOperationException("Cannot create vendor BankUser.");
            var values = CreateValueMap(context.BankUser);
            ApplyMatchingProperties(target, values);

            Set(target, "Id", context.BankUser.Id);
            Set(target, "BankId", GetVendorBankId(context));
            Set(target, "Username", FirstNotBlank(context.BankUser.AccountName, GetValue(values, "Username"), GetValue(values, "AccountName")));
            var accountNumber = NormalizePrintNumber(context, FirstNotBlank(context.BankUser.AccountNo, context.BankUser.CardNo, GetValue(values, "AccountNum"), GetValue(values, "Account"), GetValue(values, "CardNum")));
            var userNumber = NormalizePrintNumber(context, ResolveBankUserNumber(context, values));
            var customerNo = FirstNotBlank(GetValue(values, "CustomerNo"), userNumber);
            var printNo = FirstNotBlank(GetValue(values, "PrintNo"), userNumber);
            if (IsAgriculturalBankPersonalPaperTemplate(context))
            {
                userNumber = ResolveAgriculturalPersonalPaperSequence(context, values);
                customerNo = userNumber;
                printNo = userNumber;
            }

            Set(target, "UserNum", userNumber);
            Set(target, "AccountNum", accountNumber);
            Set(target, "Account", accountNumber);
            Set(target, "CardNum", accountNumber);
            Set(target, "CustomerNo", customerNo);
            Set(target, "PrintNo", printNo);
            Set(target, "IdNum", FirstNotBlank(context.BankUser.IdNumber, GetValue(values, "IdNum")));
            Set(target, "StartTime", context.BankUser.StartDate);
            Set(target, "EndTime", context.BankUser.EndDate);
            Set(target, "OpenBranch", ResolveVendorOpenBranch(context, values));
            Set(target, "Currency", NormalizeCurrency(FirstNotBlank(context.BankUser.Currency, GetValue(values, "Currency"))));
            Set(target, "Remark", context.BankUser.Remark);
            Set(target, "InitialBalance", (double)context.BankUser.OpeningBalance);
            Set(target, "IsAutoInterest", context.BankUser.AutoCalculateInterest);
            ApplyVendorBankUserStampFields(context, target, context.BankUser, values);
            Set(target, "BankTitle", context.Bank.Name);
            ApplyConfiguredDesignerBankUserFields(context, target, values);
            ApplyTemplateSpecificBankUserFields(context, target, values);
            ApplyAgriculturalElectronicReceiptNumber(context, target, values);
            return target;
        }

        private IList CreateFlowRecords(PrintRenderContext context)
        {
            var records = (IList)(Activator.CreateInstance(flowListType) ?? throw new InvalidOperationException("Cannot create vendor flow list."));
            var printRecords = GetVendorPrintRecords(context);
            for (var index = 0; index < printRecords.Count; index++)
            {
                var source = printRecords[index];
                var target = Activator.CreateInstance(flowType) ?? throw new InvalidOperationException("Cannot create vendor flow record.");
                var values = CreateFlowRecordPrintValues(context.Bank, source);
                ApplyPrintFieldFallbacks(context.Bank, source, values);
                ApplyMatchingProperties(target, values);

                var tradeMoney = source.TradeMoney ?? ParseNullableDouble(GetValue(values, "TradeMoney")) ?? 0d;
                Set(target, "Index", ResolveVendorPrintRecordIndex(context, source, index));
                Set(target, "Id", source.Id);
                Set(target, "BankId", GetVendorBankId(context));
                Set(target, "BankUserId", context.BankUser.Id);
                var accountNumber = NormalizePrintNumber(context, FirstNotBlank(
                    GetValue(values, "AccountNum"),
                    GetValue(values, "Account"),
                    context.BankUser.AccountNo));
                var serialNumber = ResolveVendorPrintSerialNumber(context, source, values);
                var logNumber = FirstNotBlank(source.LogNum, GetValue(values, "LogNum"));
                Set(target, "AccountNum", accountNumber);
                Set(target, "Account", accountNumber);
                Set(target, "SequenceNum", ResolveVendorPrintSequenceNumber(context, values, serialNumber));
                Set(target, "SerialNum", serialNumber);
                if (IsAgriculturalBank(context.Bank))
                {
                    Set(target, "LogNum", logNumber);
                }
                Set(target, "OppositeAccount", ResolveVendorOppositeAccount(context, source, values));
                Set(target, "AccountTime", source.AccountTime);
                Set(target, "TradeMoney", tradeMoney);
                Set(target, "Balance", source.Balance);
                Set(target, "IncomeAttribute", FirstNotBlank(source.IncomeAttribute, tradeMoney >= 0 ? "\u6536\u5165" : "\u652F\u51FA"));
                Set(target, "CreditAmount", source.CreditAmount ?? (tradeMoney > 0 ? tradeMoney : null));
                Set(target, "DebitAmount", source.DebitAmount ?? (tradeMoney < 0 ? Math.Abs(tradeMoney) : null));
                ApplyResolvedFlowTextFields(target, context, context.Bank, source, values);
                ApplyTemplateSpecificFlowTextLimits(context, source, values, target);
                records.Add(target);
            }

            return records;
        }

        private object CreateTemplate(PrintRenderContext context, ResolvedTemplate resolvedTemplate)
        {
            var target = Activator.CreateInstance(templateType) ?? throw new InvalidOperationException("Cannot create vendor PDFTemplate.");
            var source = resolvedTemplate.Template;
            Set(target, "Id", source is null ? context.Template.VendorId : ReadLong(source, "Id", context.Template.VendorId));
            Set(target, "BankId", source is null ? GetVendorBankId(context) : ReadLong(source, "BankId", GetVendorBankId(context)));
            Set(target, "IsSystem", source is null ? context.Template.IsSystem : ReadBoolean(source, "IsSystem", context.Template.IsSystem));
            Set(target, "Name", resolvedTemplate.Name);
            Set(target, "PageSize", source is null ? context.Template.PageRows : ReadLong(source, "PageSize", context.Template.PageRows));
            Set(target, "Remark", source is null ? context.Template.Remark : ReadString(source, "Remark", context.Template.Remark));
            Set(target, "PdfConfig", resolvedTemplate.Config);
            Set(target, "PdfData", source is null ? context.Template.PdfData : ReadString(source, "PdfData", context.Template.PdfData));
            return target;
        }

        private MethodInfo? FindRenderFactory(IReadOnlyCollection<Type> types)
        {
            static IEnumerable<MethodInfo> StaticMethods(Type type)
            {
                return type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            }

            bool IsRenderFactory(MethodInfo method)
            {
                var parameters = method.GetParameters();
                return parameters.Length == 3
                    && parameters[0].ParameterType == bankUserType
                    && parameters[1].ParameterType == flowListType
                    && parameters[2].ParameterType == templateType
                    && method.ReturnType.FullName == "QuestPDF.Infrastructure.IDocument";
            }

            var vendorPrintFactory = types
                .Where(type => string.Equals(type.Name, "_0003_001A_0016", StringComparison.Ordinal))
                .SelectMany(StaticMethods)
                .FirstOrDefault(IsRenderFactory);

            return vendorPrintFactory
                ?? types.SelectMany(StaticMethods).FirstOrDefault(IsRenderFactory);
        }

        private MethodInfo? FindTemplateListMethod(IReadOnlyCollection<Type> types)
        {
            var listTemplateType = typeof(List<>).MakeGenericType(templateType);
            return types
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                .FirstOrDefault(method =>
                {
                    var parameters = method.GetParameters();
                    return parameters.Length == 1
                        && (parameters[0].ParameterType == typeof(long) || parameters[0].ParameterType == typeof(int))
                        && method.ReturnType == listTemplateType;
                });
        }

        private static IEnumerable<long> GetVendorTemplateBankIds(PrintRenderContext context)
        {
            var ids = new List<long>
            {
                context.Template.VendorBankId,
                context.Template.BankId,
                context.Bank.Id
            };

            if (context.Template.Name.StartsWith("\u519c\u5546\u94f6\u884c\u5bf9\u516c\u7248", StringComparison.Ordinal))
            {
                ids.Add(109);
            }

            if (context.Bank.Id == 104
                || context.Template.BankId == 104
                || context.Template.Name.StartsWith("\u5de5\u884c\u5bf9\u516c", StringComparison.Ordinal))
            {
                ids.Add(108);
            }

            return ids.Where(id => id > 0).Distinct();
        }

        private static long GetVendorBankId(PrintRenderContext context)
        {
            return context.Template.VendorBankId > 0 ? context.Template.VendorBankId : context.Bank.Id;
        }

        private static string ReadString(object source, string propertyName, string fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            var text = Convert.ToString(value, CultureInfo.CurrentCulture);
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }

        private static long ReadLong(object source, string propertyName, long fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            if (value is long number)
            {
                return number;
            }

            if (value is int integer)
            {
                return integer;
            }

            return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : fallback;
        }

        private static bool ReadBoolean(object source, string propertyName, bool fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            if (value is bool boolean)
            {
                return boolean;
            }

            return bool.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var parsed)
                ? parsed
                : fallback;
        }

        private static void RegisterResolver(string vendorDir)
        {
            lock (ResolverDirectories)
            {
                if (!ResolverDirectories.Add(vendorDir))
                {
                    return;
                }
            }

            AssemblyLoadContext.Default.Resolving += (_, assemblyName) =>
            {
                foreach (var directory in ResolverDirectories)
                {
                    var candidate = Path.Combine(directory, assemblyName.Name + ".dll");
                    if (!File.Exists(candidate))
                    {
                        continue;
                    }

                    try
                    {
                        return AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate);
                    }
                    catch
                    {
                        return null;
                    }
                }

                return null;
            };
        }

        private static void LoadOptionalAssemblies(string vendorDir, string searchPattern)
        {
            foreach (var file in Directory.EnumerateFiles(vendorDir, searchPattern))
            {
                try
                {
                    var assemblyName = AssemblyName.GetAssemblyName(file).Name;
                    if (AssemblyLoadContext.Default.Assemblies.Any(item => string.Equals(item.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
                }
                catch
                {
                }
            }
        }

        private static void SetQuestPdfLicense(Assembly questPdfAssembly)
        {
            var settingsType = questPdfAssembly.GetType("QuestPDF.Settings");
            var licenseProperty = settingsType?.GetProperty("License", BindingFlags.Public | BindingFlags.Static);
            if (licenseProperty is null)
            {
                return;
            }

            var licenseType = Nullable.GetUnderlyingType(licenseProperty.PropertyType) ?? licenseProperty.PropertyType;
            if (!licenseType.IsEnum)
            {
                return;
            }

            var value = Enum.Parse(licenseType, "Community");
            licenseProperty.SetValue(null, value);

            var debugProperty = settingsType?.GetProperty("EnableDebugging", BindingFlags.Public | BindingFlags.Static);
            if (debugProperty?.PropertyType == typeof(bool) && debugProperty.CanWrite)
            {
                debugProperty.SetValue(null, IsPrintBridgeDebugEnabledGlobal());
            }
        }

        private static void ConfigureQuestPdfFonts(Assembly questPdfAssembly, string vendorDir)
        {
            var bundledFontsDir = Path.Combine(vendorDir, "static", "fonts");
            var legacyFontsDir = Path.Combine(vendorDir, "fonts");
            var fontsDir = Directory.Exists(bundledFontsDir) ? bundledFontsDir : legacyFontsDir;
            var fontPath = Path.Combine(fontsDir, "wryh2.ttf");
            if (!Directory.Exists(fontsDir))
            {
                return;
            }

            try
            {
                var settingsType = questPdfAssembly.GetType("QuestPDF.Settings");
                var fontDiscoveryPaths = settingsType?.GetProperty("FontDiscoveryPaths", BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                var clearMethod = fontDiscoveryPaths?.GetType().GetMethod("Clear", Type.EmptyTypes);
                var addMethod = fontDiscoveryPaths?.GetType().GetMethod("Add", [typeof(string)]);
                clearMethod?.Invoke(fontDiscoveryPaths, null);
                addMethod?.Invoke(fontDiscoveryPaths, [fontsDir]);
            }
            catch
            {
            }

            if (!File.Exists(fontPath))
            {
                return;
            }

            try
            {
                var fontManagerType = questPdfAssembly.GetType("QuestPDF.Drawing.FontManager")
                    ?? questPdfAssembly.GetTypes().FirstOrDefault(type => type.Name == "FontManager");
                var registerMethod = fontManagerType?
                    .GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(method =>
                    {
                        if (method.Name != "RegisterFontWithCustomName")
                        {
                            return false;
                        }

                        var parameters = method.GetParameters();
                        return parameters.Length == 2
                            && parameters[0].ParameterType == typeof(string)
                            && parameters[1].ParameterType == typeof(Stream);
                    });

                if (registerMethod is not null)
                {
                    using var stream = File.OpenRead(fontPath);
                    registerMethod.Invoke(null, ["微信", stream]);
                }
            }
            catch
            {
            }
        }

        private static MethodInfo FindGeneratePdfMethod(Assembly questPdfAssembly)
        {
            return questPdfAssembly.GetTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .FirstOrDefault(method =>
                {
                    if (method.Name != "GeneratePdf")
                    {
                        return false;
                    }

                    var parameters = method.GetParameters();
                    return parameters.Length == 2
                        && parameters[0].ParameterType.FullName == "QuestPDF.Infrastructure.IDocument"
                        && parameters[1].ParameterType == typeof(string);
                })
                ?? throw new MissingMethodException("QuestPDF GeneratePdf extension was not found.");
        }

        private sealed record ResolvedTemplate(string Name, object? Config, object? Template);
    }

    private sealed class DefaultStimulsoftExporter
    {
        private static readonly object ExporterSyncRoot = new();
        private static readonly HashSet<string> ResolverDirectories = new(StringComparer.OrdinalIgnoreCase);
        private static DefaultStimulsoftExporter? current;

        private readonly string vendorDir;
        private readonly Type bankUserType;
        private readonly Type flowType;
        private readonly Type templateType;
        private readonly Type flowListType;
        private readonly MethodInfo exportMethod;
        private readonly MethodInfo? templateDesignerMethod;
        private readonly MethodInfo? templateCreatorMethod;
        private readonly IReadOnlyList<FieldInfo> vendorBankListFields;
        private readonly Type? vendorBankType;
        private readonly Type? vendorColumnType;
        private readonly Assembly mainAssembly;
        private static readonly object DesignerBankRegistrationSync = new();

        private DefaultStimulsoftExporter(string vendorDir)
        {
            this.vendorDir = vendorDir;
            EnsureOfficialStimulsoftRuntimeLoaded();
            RegisterResolver(vendorDir);
            LoadOptionalAssemblies(vendorDir, "caiwu-core.dll");

            var mainDll = Path.Combine(vendorDir, ZhenchengRuntimeLocator.MainDllName);
            mainAssembly = AssemblyLoadContext.Default.Assemblies.FirstOrDefault(assembly =>
            {
                try
                {
                    return string.Equals(assembly.Location, mainDll, StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    return false;
                }
            }) ?? AssemblyLoadContext.Default.LoadFromAssemblyPath(mainDll);
            if (mainAssembly.EntryPoint?.DeclaringType is { } entryPointType)
            {
                RuntimeHelpers.RunClassConstructor(entryPointType.TypeHandle);
            }

            var runtimeAssemblies = AssemblyLoadContext.Default.Assemblies.Append(mainAssembly).Distinct().ToList();
            var types = GetRuntimeTypes(runtimeAssemblies).ToList();
            var pdfEditorType = ResolveRuntimeTypeOrDefault(
                runtimeAssemblies,
                "MainEntry.utils.PdfEditorCoreUtil",
                "caiwu_core.utils.PdfEditorCoreUtil");
            exportMethod = (pdfEditorType is null
                    ? null
                    : pdfEditorType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                        .FirstOrDefault(IsStimulsoftExportMethod))
                ?? types
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                .FirstOrDefault(IsStimulsoftExportMethod)
                ?? throw new MissingMethodException("Vendor Stimulsoft export method was not found.");
            var exportParameters = exportMethod.GetParameters();
            bankUserType = exportParameters[0].ParameterType;
            flowListType = exportParameters[1].ParameterType;
            flowType = flowListType.GetGenericArguments()[0];
            templateDesignerMethod = ResolveStimulsoftTemplateDesignerMethod(types, exportMethod);
            templateCreatorMethod = ResolveStimulsoftTemplateCreatorMethod(types, templateDesignerMethod);
            vendorBankListFields = ResolveVendorBankListFields(types);
            vendorBankType = vendorBankListFields.FirstOrDefault()?.FieldType.GetGenericArguments()[0];
            vendorColumnType = ResolveVendorColumnType(vendorBankType);
            templateType = templateDesignerMethod?.GetParameters()[0].ParameterType
                ?? templateCreatorMethod?.ReturnType
                ?? (typeof(Stream).IsAssignableFrom(exportParameters[2].ParameterType)
                    ? typeof(object)
                    : exportParameters[2].ParameterType);
            InitializeStimulsoftPrintRuntime();
        }

        private static void EnsureOfficialStimulsoftRuntimeLoaded()
        {
            // This compile-time reference deliberately loads the NuGet runtime before
            // any vendor assembly is inspected. It prevents AssemblyLoadContext from
            // binding the vendor bridge to an obsolete Stimulsoft DLL left by an old
            // installation or runtime synchronization.
            _ = typeof(StiReport).Assembly;
        }

        internal static bool IsStimulsoftExportMethod(MethodInfo method)
        {
            var parameters = method.GetParameters();
            var usesTemplateStream = parameters.Length == 4
                && typeof(Stream).IsAssignableFrom(parameters[2].ParameterType);
            var signatureMatches = method.ReturnType == typeof(void)
                && parameters.Length == 4
                && (usesTemplateStream || string.Equals(method.Name, "Generate", StringComparison.Ordinal))
                && string.Equals(parameters[0].ParameterType.Name, "BankUser", StringComparison.Ordinal)
                && parameters[1].ParameterType.FullName?.Contains("GenerateFlowRecord", StringComparison.Ordinal) == true
                && (string.Equals(parameters[2].ParameterType.Name, "PDFTemplate", StringComparison.Ordinal)
                    || usesTemplateStream)
                && parameters[3].ParameterType == typeof(string);
            if (!signatureMatches || !usesTemplateStream)
            {
                return signatureMatches;
            }

            return method.DeclaringType?.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Any(candidate => candidate.ReturnType == typeof(void)
                    && candidate.GetParameters() is [{ ParameterType.Name: "PDFTemplate" }]) == true;
        }

        internal static bool IsStimulsoftTemplateDesignerMethod(MethodInfo method)
        {
            var parameters = method.GetParameters();
            return method.ReturnType == typeof(void)
                && parameters.Length == 1
                && string.Equals(parameters[0].ParameterType.Name, "PDFTemplate", StringComparison.Ordinal);
        }

        internal static bool IsStimulsoftTemplateCreatorMethod(MethodInfo method)
        {
            var parameters = method.GetParameters();
            return string.Equals(method.ReturnType.Name, "PDFTemplate", StringComparison.Ordinal)
                && parameters.Length == 4
                && string.Equals(parameters[0].ParameterType.Name, "BankUser", StringComparison.Ordinal)
                && parameters[1].ParameterType.FullName?.Contains("GenerateFlowRecord", StringComparison.Ordinal) == true
                && parameters[2].ParameterType == typeof(long)
                && parameters[3].ParameterType == typeof(string);
        }

        private static bool IsStimulsoftTemplateExportSignature(MethodInfo method)
        {
            var parameters = method.GetParameters();
            return method.ReturnType == typeof(void)
                && parameters.Length == 4
                && string.Equals(parameters[0].ParameterType.Name, "BankUser", StringComparison.Ordinal)
                && parameters[1].ParameterType.FullName?.Contains("GenerateFlowRecord", StringComparison.Ordinal) == true
                && string.Equals(parameters[2].ParameterType.Name, "PDFTemplate", StringComparison.Ordinal)
                && parameters[3].ParameterType == typeof(string);
        }

        private static MethodInfo? ResolveStimulsoftTemplateDesignerMethod(
            IReadOnlyCollection<Type> runtimeTypes,
            MethodInfo exportMethod)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var directMethod = exportMethod.DeclaringType?
                .GetMethods(flags)
                .FirstOrDefault(IsStimulsoftTemplateDesignerMethod);
            if (directMethod is not null)
            {
                return directMethod;
            }

            // Newer vendor runtimes keep the stable export facade in caiwu-core,
            // while the native Stimulsoft designer entry remains on an obfuscated
            // wrapper in the main application assembly. Pair the one-argument
            // PDFTemplate method with its four-argument export sibling so that a
            // repository delete method with the same signature is never selected.
            return runtimeTypes
                .Where(type => type.GetMethods(flags).Any(IsStimulsoftTemplateExportSignature))
                .SelectMany(type => type.GetMethods(flags))
                .FirstOrDefault(IsStimulsoftTemplateDesignerMethod);
        }

        private static MethodInfo? ResolveStimulsoftTemplateCreatorMethod(
            IReadOnlyCollection<Type> runtimeTypes,
            MethodInfo? designerMethod)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var directMethod = designerMethod?.DeclaringType?
                .GetMethods(flags)
                .FirstOrDefault(IsStimulsoftTemplateCreatorMethod);
            if (directMethod is not null)
            {
                return directMethod;
            }

            return runtimeTypes
                .Where(type => type.GetMethods(flags).Any(IsStimulsoftTemplateDesignerMethod))
                .SelectMany(type => type.GetMethods(flags))
                .FirstOrDefault(IsStimulsoftTemplateCreatorMethod);
        }

        private static IReadOnlyList<FieldInfo> ResolveVendorBankListFields(IEnumerable<Type> runtimeTypes)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            return runtimeTypes
                .SelectMany(type => type.GetFields(flags))
                .Where(field => field.FieldType.IsGenericType
                    && field.FieldType.GetGenericTypeDefinition() == typeof(List<>)
                    && string.Equals(field.FieldType.GetGenericArguments()[0].Name, "Bank", StringComparison.Ordinal))
                .ToList();
        }

        private static Type? ResolveVendorColumnType(Type? bankType)
        {
            var columnsType = bankType?
                .GetProperty("Columns", BindingFlags.Public | BindingFlags.Instance)?
                .PropertyType;
            return columnsType?.IsGenericType == true
                ? columnsType.GetGenericArguments()[0]
                : null;
        }

        public static bool TryExport(string vendorDir, PrintRenderContext context, string path)
        {
            if (string.IsNullOrWhiteSpace(context.Template.PdfData))
            {
                return false;
            }

            try
            {
                var exporter = Get(vendorDir);
                exporter.Export(context, path);
                return File.Exists(path);
            }
            catch
            {
                return false;
            }
        }

        public static bool ExportOrThrow(string vendorDir, PrintRenderContext context, string path)
        {
            if (string.IsNullOrWhiteSpace(context.Template.PdfData))
            {
                return false;
            }

            var previousDirectory = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(vendorDir);
                var exporter = Get(vendorDir);
                exporter.Export(context, path);
                return File.Exists(path);
            }
            finally
            {
                if (Directory.Exists(previousDirectory))
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }
            }
        }

        public static void OpenTemplateDesigner(string vendorDir, PrintRenderContext context, PrintTemplate template)
        {
            if (string.IsNullOrWhiteSpace(template.PdfData))
            {
                throw new InvalidOperationException("模板未找到");
            }

            var previousDirectory = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(vendorDir);
                var exporter = Get(vendorDir);
                exporter.OpenTemplateDesigner(context, template);
            }
            finally
            {
                if (Directory.Exists(previousDirectory))
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }
            }
        }

        public static bool TryCreateBlankTemplate(string vendorDir, PrintTemplate template)
        {
            var previousDirectory = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(vendorDir);
                var exporter = Get(vendorDir);
                exporter.CreateBlankTemplate(template);
                return !string.IsNullOrWhiteSpace(template.PdfData);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (Directory.Exists(previousDirectory))
                {
                    Directory.SetCurrentDirectory(previousDirectory);
                }
            }
        }

        private static DefaultStimulsoftExporter Get(string vendorDir)
        {
            lock (ExporterSyncRoot)
            {
                if (current is not null && string.Equals(current.vendorDir, vendorDir, StringComparison.OrdinalIgnoreCase))
                {
                    return current;
                }

                current = new DefaultStimulsoftExporter(vendorDir);
                return current;
            }
        }

        private static void RegisterResolver(string vendorDir)
        {
            lock (ResolverDirectories)
            {
                if (!ResolverDirectories.Add(vendorDir))
                {
                    return;
                }
            }

            AssemblyLoadContext.Default.Resolving += (_, assemblyName) =>
            {
                // Stimulsoft is supplied by the official NuGet packages in the
                // application directory. Never fall back to vendor-bundled copies,
                // including stale files left by an older installation.
                if (assemblyName.Name?.StartsWith("Stimulsoft.", StringComparison.OrdinalIgnoreCase) == true)
                {
                    return null;
                }

                foreach (var directory in ResolverDirectories)
                {
                    var candidate = Path.Combine(directory, assemblyName.Name + ".dll");
                    if (!File.Exists(candidate))
                    {
                        continue;
                    }

                    try
                    {
                        return AssemblyLoadContext.Default.LoadFromAssemblyPath(candidate);
                    }
                    catch
                    {
                        return null;
                    }
                }

                return null;
            };
        }

        private static void LoadOptionalAssemblies(string vendorDir, string searchPattern)
        {
            foreach (var file in Directory.EnumerateFiles(vendorDir, searchPattern))
            {
                try
                {
                    var assemblyName = AssemblyName.GetAssemblyName(file).Name;
                    if (AssemblyLoadContext.Default.Assemblies.Any(item => string.Equals(item.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    AssemblyLoadContext.Default.LoadFromAssemblyPath(file);
                }
                catch
                {
                }
            }
        }

        private void InitializeStimulsoftPrintRuntime()
        {
            ConfigureStimulsoftLicense();

            if (exportMethod.DeclaringType is { } exportType)
            {
                RuntimeHelpers.RunClassConstructor(exportType.TypeHandle);
                foreach (var method in exportType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    .Where(method => !method.IsSpecialName
                        && method.ReturnType == typeof(void)
                        && method.GetParameters().Length == 0))
                {
                    try
                    {
                        method.Invoke(null, null);
                    }
                    catch
                    {
                    }
                }
            }

            RegisterStimulsoftTemplateFonts();
            RegisterReportUtilityFunctions();
        }

        private void ConfigureStimulsoftLicense()
        {
            var licenseType = AssemblyLoadContext.Default.Assemblies
                .Select(assembly => assembly.GetType("Stimulsoft.Base.StiLicense", false))
                .FirstOrDefault(type => type is not null);
            if (licenseType is null)
            {
                return;
            }

            var loadFromAssembly = licenseType.GetMethod(
                "LoadFromAssembly",
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                [typeof(Assembly), typeof(string)],
                modifiers: null);
            if (loadFromAssembly is not null)
            {
                foreach (var assembly in new[] { mainAssembly, Assembly.GetEntryAssembly() }.Where(assembly => assembly is not null).Distinct())
                {
                    try
                    {
                        loadFromAssembly.Invoke(null, [assembly!, "license.key"]);
                    }
                    catch
                    {
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(Convert.ToString(licenseType.GetProperty("Key", BindingFlags.Public | BindingFlags.Static)?.GetValue(null))))
            {
                return;
            }

            var loadFromFile = licenseType.GetMethod(
                "LoadFromFile",
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                [typeof(string)],
                modifiers: null);
            if (loadFromFile is null)
            {
                return;
            }

            var configuredPath = Environment.GetEnvironmentVariable("SPEEDEMULATOR_STIMULSOFT_LICENSE_PATH");
            var licensePaths = new[]
            {
                configuredPath,
                Path.Combine(AppContext.BaseDirectory, "license.key"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Stimulsoft", "license.key")
            };
            foreach (var licensePath in licensePaths.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!File.Exists(licensePath))
                {
                    continue;
                }

                try
                {
                    loadFromFile.Invoke(null, [licensePath]);
                    if (!string.IsNullOrWhiteSpace(Convert.ToString(licenseType.GetProperty("Key", BindingFlags.Public | BindingFlags.Static)?.GetValue(null))))
                    {
                        return;
                    }
                }
                catch
                {
                }
            }
        }

        private void RegisterStimulsoftTemplateFonts()
        {
            var fontCollectionType = AssemblyLoadContext.Default.Assemblies
                .Select(assembly => assembly.GetType("Stimulsoft.Base.StiFontCollection", false))
                .FirstOrDefault(type => type is not null);
            var addFontFile = fontCollectionType?
                .GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(method => method.Name == "AddFontFile"
                    && method.GetParameters() is [{ ParameterType: var parameterType }, _, _]
                    && parameterType == typeof(string));
            if (addFontFile is null)
            {
                return;
            }

            foreach (var directory in new[]
            {
                Path.Combine(vendorDir, "static", "fonts"),
                Path.Combine(vendorDir, "LatoFont")
            })
            {
                if (!Directory.Exists(directory))
                {
                    continue;
                }

                foreach (var fontPath in Directory.EnumerateFiles(directory)
                    .Where(path => path.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                        || path.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)
                        || path.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        addFontFile.Invoke(null, [fontPath, null, null]);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private void RegisterReportUtilityFunctions()
        {
            var reportUtilsType = ResolveRuntimeTypeOrDefault(
                AssemblyLoadContext.Default.Assemblies.Append(mainAssembly),
                "MainEntry.utils.ReportUtils",
                "caiwu_core.utils.ReportUtils");
            if (reportUtilsType is null)
            {
                return;
            }

            var functionsType = AssemblyLoadContext.Default.Assemblies
                .Select(assembly => assembly.GetType("Stimulsoft.Report.Dictionary.StiFunctions"))
                .FirstOrDefault(type => type is not null);
            if (functionsType is null)
            {
                return;
            }

            var addFunction = functionsType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(method =>
                {
                    if (method.Name != "AddFunction")
                    {
                        return false;
                    }

                    var parameters = method.GetParameters();
                    return parameters.Length == 10
                        && parameters[0].ParameterType == typeof(string)
                        && parameters[3].ParameterType == typeof(string)
                        && parameters[4].ParameterType == typeof(Type)
                        && parameters[5].ParameterType == typeof(Type);
                });
            if (addFunction is null)
            {
                return;
            }

            foreach (var function in reportUtilsType.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                var parameters = function.GetParameters();
                RegisterReportFunction(addFunction, function, parameters, "ReportUtils", reportUtilsType);
                RegisterReportFunction(addFunction, function, parameters, "string", reportUtilsType);
            }
        }

        private static void RegisterReportFunction(MethodInfo addFunction, MethodInfo function, ParameterInfo[] parameters, string category, Type ownerType)
        {
            try
            {
                addFunction.Invoke(null,
                [
                    category,
                    category,
                    function.Name,
                    function.Name,
                    ownerType,
                    function.ReturnType,
                    string.Empty,
                    parameters.Select(parameter => parameter.ParameterType).ToArray(),
                    parameters.Select(parameter => parameter.Name ?? string.Empty).ToArray(),
                    parameters.Select(parameter => parameter.Name ?? string.Empty).ToArray()
                ]);
            }
            catch
            {
            }
        }

        private void Export(PrintRenderContext context, string path)
        {
            var bankUser = CreateBankUser(context);
            var records = CreateFlowRecords(context);
            ApplyTemplateSpecificBankUserFieldsFromVendorRecords(context, bankUser, records);
            TryWritePrintRenderProbe(context, path, records, "default-stimulsoft", bankUser);
            var pdfData = NormalizeDesignerBusinessObjectColumns(
                context,
                context.Template,
                PrepareStimulsoftPdfData(context, context.Template.PdfData));
            if (typeof(Stream).IsAssignableFrom(exportMethod.GetParameters()[2].ParameterType))
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(pdfData));
                exportMethod.Invoke(null, [bankUser, records, stream, path]);
            }
            else
            {
                var template = CreateTemplate(context.Template);
                Set(template, "PdfData", pdfData);
                exportMethod.Invoke(null, [bankUser, records, template, path]);
            }
        }

        private void OpenTemplateDesigner(PrintRenderContext context, PrintTemplate template)
        {
            SynchronizeEditableTemplateAccountTimeSort(template);
            WarmUpStimulsoftDesignerFonts();

            if (IsBlankDesignerTemplate(template))
            {
                if (templateCreatorMethod is null || templateDesignerMethod is null)
                {
                    throw new MissingMethodException("Vendor Stimulsoft template creator or designer method was not found.");
                }

                var bankUser = CreateBankUser(context);
                var records = CreateFlowRecords(context);
                ApplyTemplateSpecificBankUserFieldsFromVendorRecords(context, bankUser, records);
                EnsureDesignerBankRegistered(context);
                var createdVendorTemplate = templateCreatorMethod.Invoke(
                        null,
                        [bankUser, records, GetDesignerVendorBankId(context), template.Name])
                    ?? throw new InvalidOperationException("Vendor Stimulsoft template creator returned no template.");
                CopyTemplateBack(createdVendorTemplate, template);
                template.PdfData = NormalizeDesignerBusinessObjectColumns(context, template, template.PdfData);

                var editableVendorTemplate = CreateTemplate(template);
                using var designerDefaults = new DesignerFlowBusinessObjectScope();
                templateDesignerMethod.Invoke(null, [editableVendorTemplate]);
                CopyTemplateBack(editableVendorTemplate, template);
                template.PdfData = NormalizeDesignerBusinessObjectColumns(context, template, template.PdfData);
                SynchronizeEditableTemplateAccountTimeSort(template);
                return;
            }

            if (templateDesignerMethod is null)
            {
                throw new MissingMethodException("Vendor Stimulsoft template designer method was not found.");
            }

            template.PdfData = NormalizeDesignerBusinessObjectColumns(context, template, template.PdfData);
            var vendorTemplate = CreateTemplate(template);
            using var existingTemplateDesignerDefaults = new DesignerFlowBusinessObjectScope();
            templateDesignerMethod.Invoke(null, [vendorTemplate]);
            CopyTemplateBack(vendorTemplate, template);
            template.PdfData = NormalizeDesignerBusinessObjectColumns(context, template, template.PdfData);
            SynchronizeEditableTemplateAccountTimeSort(template);
        }

        private static void WarmUpStimulsoftDesignerFonts()
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher is not null && !dispatcher.CheckAccess())
            {
                dispatcher.Invoke(WarmUpStimulsoftDesignerFontsCore);
                return;
            }

            WarmUpStimulsoftDesignerFontsCore();
        }

        private static void WarmUpStimulsoftDesignerFontsCore()
        {
            // The WPF font helper creates its font-list controls in its static
            // initializer. If that happens only when the user first opens the
            // font picker, the picker refreshes after the click and discards the
            // first selection. Initialize both the WPF and custom-font lists on
            // the UI thread before the designer window is shown.
            _ = Stimulsoft.Report.Wpf.StiFontHelper.GetSystemFonts();
            _ = Stimulsoft.Base.StiFontCollection.GetFontFamilies();
        }

        private sealed class DesignerFlowBusinessObjectScope : IDisposable
        {
            public DesignerFlowBusinessObjectScope()
            {
                StiOptions.Engine.GlobalEvents.LoadedDesigner += BindUnassignedDataBands;
                StiOptions.Engine.GlobalEvents.ReportChangedInDesigner += BindUnassignedDataBands;
                StiOptions.Engine.GlobalEvents.ComponentCreated += BindCreatedDataBand;
            }

            public void Dispose()
            {
                StiOptions.Engine.GlobalEvents.LoadedDesigner -= BindUnassignedDataBands;
                StiOptions.Engine.GlobalEvents.ReportChangedInDesigner -= BindUnassignedDataBands;
                StiOptions.Engine.GlobalEvents.ComponentCreated -= BindCreatedDataBand;
            }

            private static void BindUnassignedDataBands(object? sender, EventArgs args)
            {
                if (sender is not IStiDesignerBase designer || designer.Report is null)
                {
                    return;
                }

                BindUnassignedDataBands(designer.Report);
            }

            private static void BindCreatedDataBand(object? sender, StiComponentCreationEventArgs args)
            {
                if (args.Component is not StiDataBand dataBand || args.Designer.Report is null)
                {
                    return;
                }

                BindDataBandToFlow(args.Designer.Report, dataBand);
            }

            private static void BindUnassignedDataBands(StiReport report)
            {
                foreach (var dataBand in report.GetComponents().OfType<StiDataBand>())
                {
                    BindDataBandToFlow(report, dataBand);
                }
            }

            private static void BindDataBandToFlow(StiReport report, StiDataBand dataBand)
            {
                var flowBusinessObject = report.Dictionary.BusinessObjects["流水"];
                if (flowBusinessObject is null || string.IsNullOrWhiteSpace(flowBusinessObject.Guid))
                {
                    return;
                }

                if (dataBand.DataSource is null
                    && dataBand.BusinessObject is null
                    && string.IsNullOrWhiteSpace(dataBand.BusinessObjectGuid))
                {
                    dataBand.BusinessObjectGuid = flowBusinessObject.Guid;
                }
            }
        }

        private void CreateBlankTemplate(PrintTemplate template)
        {
            using var report = new StiReport();
            template.PdfData = report.SaveToString();
            template.PageSize = "A4Portrait";
            template.PageRows = 0;
            template.Remark = string.Empty;
            template.VendorId = 0;
            template.IsSystem = false;
        }

        private static bool IsBlankDesignerTemplate(PrintTemplate template)
        {
            var data = template.PdfData;
            return template.VendorId <= 0
                && data.Length < 20_000
                && data.Contains("<Components isList=\"true\" count=\"0\"", StringComparison.Ordinal)
                && !data.Contains("StiText", StringComparison.Ordinal)
                && !data.Contains("DataBand", StringComparison.Ordinal);
        }

        private static long GetDesignerVendorBankId(PrintRenderContext context)
        {
            if (context.Template.VendorBankId > 0)
            {
                return context.Template.VendorBankId;
            }

            throw new InvalidOperationException($"未找到银行“{context.Bank.Name}{context.Bank.GetBankType()}”对应的真诚银行标识，无法创建匹配字段的数据源。");
        }

        private void EnsureDesignerBankRegistered(PrintRenderContext context)
        {
            if (vendorBankType is null || vendorColumnType is null || vendorBankListFields.Count == 0)
            {
                throw new MissingMemberException("Vendor bank field configuration was not found.");
            }

            var vendorBankId = GetDesignerVendorBankId(context);
            lock (DesignerBankRegistrationSync)
            {
                foreach (var field in vendorBankListFields)
                {
                    var banks = field.GetValue(null) as IList;
                    if (banks is null)
                    {
                        banks = (IList)(Activator.CreateInstance(field.FieldType)
                            ?? throw new InvalidOperationException("Cannot create vendor bank list."));
                        field.SetValue(null, banks);
                    }

                    var vendorBank = banks
                        .Cast<object>()
                        .FirstOrDefault(item => ReadLong(item, "Id", 0) == vendorBankId);
                    if (vendorBank is null)
                    {
                        vendorBank = Activator.CreateInstance(vendorBankType)
                            ?? throw new InvalidOperationException("Cannot create vendor bank configuration.");
                        banks.Add(vendorBank);
                    }

                    ApplyDesignerBankConfiguration(vendorBank, context, vendorBankId);
                }
            }
        }

        private void ApplyDesignerBankConfiguration(object vendorBank, PrintRenderContext context, long vendorBankId)
        {
            Set(vendorBank, "Id", vendorBankId);
            Set(vendorBank, "BankId", vendorBankId);
            Set(vendorBank, "Name", context.Bank.Name);
            Set(vendorBank, "Title", context.Bank.Name);
            Set(vendorBank, "BankTitle", context.Bank.Name);
            Set(vendorBank, "Type", context.Bank.Type);
            if (context.Bank.Rate.HasValue)
            {
                Set(vendorBank, "Rate", context.Bank.Rate.Value);
                Set(vendorBank, "Rame", context.Bank.Rate.Value);
            }

            Set(vendorBank, "Columns", CreateDesignerVendorColumns(
                context.Bank.Columns,
                column => ToDesignerVendorBankUserColumnField(context.Bank, column)));
            Set(vendorBank, "ReferenceColumns", CreateDesignerVendorColumns(context.Bank.ReferenceColumns));
            Set(vendorBank, "ConstColumms", CreateDesignerVendorColumns(context.Bank.ConstColumns));
            Set(vendorBank, "FlowColumns", CreateDesignerVendorColumns(
                context.Bank.FlowColumns,
                excludeNativeFlowColumns: true));
        }

        private IList CreateDesignerVendorColumns(
            IEnumerable<ColumnDefinition> columns,
            Func<ColumnDefinition, string>? fieldResolver = null,
            bool excludeNativeFlowColumns = false)
        {
            var list = (IList)(Activator.CreateInstance(typeof(List<>).MakeGenericType(vendorColumnType!))
                ?? throw new InvalidOperationException("Cannot create vendor column list."));
            foreach (var column in columns)
            {
                if (excludeNativeFlowColumns && IsNativeDesignerFlowColumn(column.Field))
                {
                    continue;
                }

                var vendorColumn = Activator.CreateInstance(vendorColumnType!)
                    ?? throw new InvalidOperationException("Cannot create vendor column configuration.");
                Set(vendorColumn, "Type", NormalizeDesignerVendorColumnType(column.Type));
                Set(vendorColumn, "Name", column.Name ?? string.Empty);
                Set(vendorColumn, "Field", fieldResolver?.Invoke(column)
                    ?? ToDesignerVendorColumnField(column.Field));
                Set(vendorColumn, "Width", column.Width);
                Set(vendorColumn, "Order", column.Order);
                Set(vendorColumn, "Show", column.Show);
                list.Add(vendorColumn);
            }

            return list;
        }

        private static bool IsNativeDesignerFlowColumn(string? field)
        {
            return ToDesignerVendorColumnField(field) switch
            {
                "account_time" or "trade_money" or "balance" => true,
                _ => false
            };
        }

        private static string ToDesignerVendorBankUserColumnField(Bank bank, ColumnDefinition column)
        {
            var canonicalField = ResolveDesignerVendorBankUserProperty(bank, column);

            return string.IsNullOrWhiteSpace(canonicalField)
                ? string.Empty
                : ToDesignerVendorColumnField(canonicalField);
        }

        private static string NormalizeDesignerBusinessObjectColumns(
            PrintRenderContext context,
            PrintTemplate template,
            string pdfData)
        {
            if (string.IsNullOrWhiteSpace(pdfData)
                || !pdfData.Contains("<BusinessObjects", StringComparison.Ordinal)
                || !pdfData.Contains("<Columns", StringComparison.Ordinal))
            {
                return pdfData;
            }

            try
            {
                var document = new XmlDocument { PreserveWhitespace = true };
                document.LoadXml(pdfData);
                var columnGroups = document.SelectNodes(
                    "//*[local-name()='BusinessObjects']//*[local-name()='Columns']");
                if (columnGroups is null)
                {
                    return pdfData;
                }

                var migrateAgriculturalCustomUserSchema = !template.IsSystem
                    && IsAgriculturalBank(context.Bank);
                var migrateCustomUserSchema = !template.IsSystem;
                var normalizeCustomDateColumns = !template.IsSystem;
                var userFieldReplacements = new Dictionary<string, string>(StringComparer.Ordinal);
                var changed = false;
                foreach (XmlElement columns in columnGroups.OfType<XmlElement>())
                {
                    var groupChanged = false;
                    var businessObject = columns.ParentNode as XmlElement;
                    var businessObjectName = businessObject?
                        .SelectSingleNode("./*[local-name()='Name']")?
                        .InnerText;
                    var isUserBusinessObject = string.Equals(
                        businessObjectName ?? businessObject?.LocalName,
                        "用户",
                        StringComparison.Ordinal);
                    var values = columns.ChildNodes
                        .OfType<XmlElement>()
                        .Where(element => string.Equals(element.LocalName, "value", StringComparison.Ordinal))
                        .ToList();
                    var seenFields = new HashSet<string>(StringComparer.Ordinal);
                    for (var index = values.Count - 1; index >= 0; index--)
                    {
                        var serializedColumn = values[index].InnerText;
                        var parts = serializedColumn.Split(',', 3);
                        var field = parts[0];
                        if (parts.Length == 3)
                        {
                            if (migrateCustomUserSchema && isUserBusinessObject)
                            {
                                var configuredColumn = context.Bank.Columns.FirstOrDefault(column =>
                                    string.Equals(column.Name, parts[1], StringComparison.Ordinal));
                                var canonicalUserField = configuredColumn is null
                                    ? string.Empty
                                    : ResolveDesignerVendorBankUserProperty(context.Bank, configuredColumn);
                                if (!string.IsNullOrWhiteSpace(canonicalUserField)
                                    && !string.Equals(field, canonicalUserField, StringComparison.Ordinal))
                                {
                                    userFieldReplacements[field] = canonicalUserField;
                                    field = canonicalUserField;
                                    parts[0] = field;
                                }
                            }

                            if (migrateAgriculturalCustomUserSchema
                                && isUserBusinessObject
                                && string.Equals(field, "VoucherType", StringComparison.Ordinal)
                                && string.Equals(parts[1], "流水号", StringComparison.Ordinal))
                            {
                                field = "ReceiptNum";
                                parts[0] = field;
                            }

                            if (normalizeCustomDateColumns
                                && IsDesignerDateColumn(
                                    context,
                                    isUserBusinessObject,
                                    field,
                                    parts[1])
                                && !string.Equals(parts[2], "System.DateTime", StringComparison.Ordinal))
                            {
                                parts[2] = "System.DateTime";
                            }

                            var normalizedColumn = string.Join(',', parts);
                            if (!string.Equals(serializedColumn, normalizedColumn, StringComparison.Ordinal))
                            {
                                values[index].InnerText = normalizedColumn;
                                groupChanged = true;
                                changed = true;
                            }
                        }

                        if (seenFields.Add(field))
                        {
                            continue;
                        }

                        columns.RemoveChild(values[index]);
                        groupChanged = true;
                        changed = true;
                    }

                    if (groupChanged && columns.HasAttribute("count"))
                    {
                        columns.SetAttribute(
                            "count",
                            columns.ChildNodes.OfType<XmlElement>()
                                .Count(element => string.Equals(element.LocalName, "value", StringComparison.Ordinal))
                                .ToString(CultureInfo.InvariantCulture));
                    }
                }

                if (ReplaceDesignerBusinessObjectFieldReferences(document, userFieldReplacements))
                {
                    changed = true;
                }

                if (migrateAgriculturalCustomUserSchema)
                {
                    var textNodes = document.SelectNodes("//text()[contains(., '用户.VoucherType')]");
                    if (textNodes is not null)
                    {
                        foreach (XmlText textNode in textNodes.OfType<XmlText>())
                        {
                            var value = textNode.Value;
                            if (string.IsNullOrEmpty(value))
                            {
                                continue;
                            }

                            var normalizedValue = value.Replace(
                                "用户.VoucherType",
                                "用户.ReceiptNum",
                                StringComparison.Ordinal);
                            if (!string.Equals(value, normalizedValue, StringComparison.Ordinal))
                            {
                                textNode.Value = normalizedValue;
                                changed = true;
                            }
                        }
                    }

                    if (BindAgriculturalCustomReceiptNumber(document))
                    {
                        changed = true;
                    }
                }

                return changed ? document.OuterXml : pdfData;
            }
            catch (XmlException)
            {
                return pdfData;
            }
        }

        private static bool ReplaceDesignerBusinessObjectFieldReferences(
            XmlDocument document,
            IReadOnlyDictionary<string, string> replacements)
        {
            if (replacements.Count == 0)
            {
                return false;
            }

            var textNodes = document.SelectNodes("//text()");
            if (textNodes is null)
            {
                return false;
            }

            var changed = false;
            foreach (var textNode in textNodes.OfType<XmlText>())
            {
                var value = textNode.Value;
                if (string.IsNullOrEmpty(value))
                {
                    continue;
                }

                var normalizedValue = value;
                foreach (var replacement in replacements)
                {
                    foreach (var token in GetDesignerBusinessObjectFieldTokens(replacement.Key))
                    {
                        normalizedValue = Regex.Replace(
                            normalizedValue,
                            Regex.Escape(token),
                            replacement.Value,
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    }
                }

                if (!string.Equals(value, normalizedValue, StringComparison.Ordinal))
                {
                    textNode.Value = normalizedValue;
                    changed = true;
                }
            }

            return changed;
        }

        private static IReadOnlyCollection<string> GetDesignerBusinessObjectFieldTokens(string field)
        {
            var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { field };
            var core = field;
            if (core.StartsWith("_x005B_", StringComparison.OrdinalIgnoreCase)
                && core.EndsWith("_x005D_", StringComparison.OrdinalIgnoreCase))
            {
                core = core[7..^7];
            }
            else
            {
                core = core.Trim('[', ']');
            }

            if (!string.IsNullOrWhiteSpace(core))
            {
                tokens.Add($"_{core}_");
                var identifier = new string(core.Where(char.IsLetterOrDigit).ToArray());
                if (!string.IsNullOrWhiteSpace(identifier))
                {
                    tokens.Add($"_{identifier}_");
                }
            }

            return tokens.OrderByDescending(token => token.Length).ToArray();
        }

        private static bool IsDesignerDateColumn(
            PrintRenderContext context,
            bool isUserBusinessObject,
            string field,
            string alias)
        {
            IEnumerable<ColumnDefinition> configuredColumns = isUserBusinessObject
                ? context.Bank.Columns
                : context.Bank.ReferenceColumns
                    .Concat(context.Bank.ConstColumns)
                    .Concat(context.Bank.FlowColumns);
            if (configuredColumns.Any(column =>
                    string.Equals(column.Name, alias, StringComparison.Ordinal)
                    && IsDesignerDateColumnType(column.Type)))
            {
                return true;
            }

            return field.EndsWith("Date", StringComparison.OrdinalIgnoreCase)
                || field.EndsWith("Time", StringComparison.OrdinalIgnoreCase)
                || alias.Contains("日期", StringComparison.Ordinal)
                || alias.Contains("时间", StringComparison.Ordinal)
                || alias.EndsWith("日", StringComparison.Ordinal);
        }

        private static bool IsDesignerDateColumnType(string? type)
        {
            return (type ?? string.Empty).Trim().ToLowerInvariant() is "date" or "datetime" or "time";
        }

        private static bool BindAgriculturalCustomReceiptNumber(XmlDocument document)
        {
            var labelNodes = document.SelectNodes(
                "//*[local-name()='Text' and (normalize-space(.)='电子流水号：' or normalize-space(.)='电子流水号:' or normalize-space(.)='流水号：' or normalize-space(.)='流水号:')]");
            if (labelNodes is null)
            {
                return false;
            }

            var changed = false;
            foreach (XmlElement labelText in labelNodes.OfType<XmlElement>())
            {
                if (labelText.ParentNode is not XmlElement labelComponent
                    || labelComponent.ParentNode is not XmlElement componentContainer
                    || !TryReadStimulsoftClientRectangle(labelComponent, out var labelRectangle))
                {
                    continue;
                }

                var target = componentContainer.ChildNodes
                    .OfType<XmlElement>()
                    .Where(component => !ReferenceEquals(component, labelComponent))
                    .Select(component => new
                    {
                        Component = component,
                        Text = component.SelectSingleNode("./*[local-name()='Text']") as XmlElement,
                        IsTextComponent = string.Equals(component.GetAttribute("type"), "Text", StringComparison.Ordinal)
                            || component.SelectSingleNode("./*[local-name()='TextBrush']") is not null,
                        HasRectangle = TryReadStimulsoftClientRectangle(component, out var rectangle),
                        Rectangle = rectangle
                    })
                    .Where(candidate => candidate.IsTextComponent
                        && (candidate.Text is null || string.IsNullOrWhiteSpace(candidate.Text.InnerText))
                        && candidate.HasRectangle
                        && Math.Abs(candidate.Rectangle.Y - labelRectangle.Y) < 0.01d
                        && candidate.Rectangle.X >= labelRectangle.X + labelRectangle.Width - 0.01d
                        && candidate.Rectangle.X <= labelRectangle.X + labelRectangle.Width + 5d)
                    .OrderBy(candidate => candidate.Rectangle.X)
                    .FirstOrDefault();
                if (target is null)
                {
                    continue;
                }

                var targetText = target.Text;
                if (targetText is null)
                {
                    targetText = document.CreateElement("Text");
                    var textBrush = target.Component.SelectSingleNode("./*[local-name()='TextBrush']");
                    target.Component.InsertBefore(targetText, textBrush);
                }

                targetText.InnerText = "{用户.ReceiptNum}";
                changed = true;
            }

            return changed;
        }

        private static bool TryReadStimulsoftClientRectangle(
            XmlElement component,
            out (double X, double Y, double Width, double Height) rectangle)
        {
            rectangle = default;
            var serialized = component
                .SelectSingleNode("./*[local-name()='ClientRectangle']")?
                .InnerText;
            var parts = serialized?.Split(',', StringSplitOptions.TrimEntries);
            if (parts is not { Length: 4 }
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
                || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var width)
                || !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var height))
            {
                return false;
            }

            rectangle = (x, y, width, height);
            return true;
        }

        private static string NormalizeDesignerVendorColumnType(string? type)
        {
            return (type ?? string.Empty).Trim().ToLowerInvariant() switch
            {
                "int" or "integer" or "number" => "int",
                "double" or "decimal" or "money" or "float" => "double",
                "date" or "datetime" or "time" => "date",
                "bool" or "boolean" => "bool",
                _ => "string"
            };
        }

        private static string ToDesignerVendorColumnField(string? field)
        {
            if (string.IsNullOrWhiteSpace(field)
                || field.Contains('_', StringComparison.Ordinal)
                || field.StartsWith("[", StringComparison.Ordinal))
            {
                return field ?? string.Empty;
            }

            var builder = new StringBuilder(field.Length + 8);
            for (var index = 0; index < field.Length; index++)
            {
                var character = field[index];
                if (char.IsUpper(character)
                    && index > 0
                    && (char.IsLower(field[index - 1])
                        || char.IsDigit(field[index - 1])
                        || (index + 1 < field.Length && char.IsLower(field[index + 1]))))
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(character));
            }

            return builder.ToString();
        }

        private object CreateTemplate(PrintTemplate source)
        {
            var target = Activator.CreateInstance(templateType) ?? throw new InvalidOperationException("Cannot create vendor PDFTemplate.");
            Set(target, "Id", source.VendorId > 0 ? source.VendorId : source.Id);
            Set(target, "BankId", source.VendorBankId > 0 ? source.VendorBankId : source.BankId);
            Set(target, "IsSystem", false);
            Set(target, "Name", source.Name);
            Set(target, "PageSize", source.PageRows);
            Set(target, "Remark", source.Remark);
            Set(target, "PdfData", source.PdfData);
            return target;
        }

        private static void CopyTemplateBack(object vendorTemplate, PrintTemplate target)
        {
            target.Name = ReadString(vendorTemplate, "Name", target.Name);
            target.PageRows = ReadInt(vendorTemplate, "PageSize", target.PageRows);
            target.Remark = ReadString(vendorTemplate, "Remark", target.Remark);
            target.PdfData = ReadString(vendorTemplate, "PdfData", target.PdfData);
            target.IsSystem = false;

            var vendorId = ReadLong(vendorTemplate, "Id", target.VendorId);
            if (vendorId > 0)
            {
                target.VendorId = vendorId;
            }

            var vendorBankId = ReadLong(vendorTemplate, "BankId", target.VendorBankId);
            if (vendorBankId > 0)
            {
                target.VendorBankId = vendorBankId;
            }
        }

        private object CreateBankUser(PrintRenderContext context)
        {
            var target = Activator.CreateInstance(bankUserType) ?? throw new InvalidOperationException("Cannot create vendor BankUser.");
            var values = CreateValueMap(context.BankUser);
            ApplyMatchingProperties(target, values);

            Set(target, "Id", context.BankUser.Id);
            Set(target, "BankId", GetVendorBankId(context));
            Set(target, "Username", FirstNotBlank(context.BankUser.AccountName, GetValue(values, "Username"), GetValue(values, "AccountName")));
            var accountNumber = NormalizePrintNumber(context, FirstNotBlank(context.BankUser.AccountNo, context.BankUser.CardNo, GetValue(values, "AccountNum"), GetValue(values, "Account"), GetValue(values, "CardNum")));
            var userNumber = NormalizePrintNumber(context, ResolveBankUserNumber(context, values));
            var customerNo = FirstNotBlank(GetValue(values, "CustomerNo"), userNumber);
            var printNo = FirstNotBlank(GetValue(values, "PrintNo"), userNumber);
            if (IsAgriculturalBankPersonalPaperTemplate(context))
            {
                userNumber = ResolveAgriculturalPersonalPaperSequence(context, values);
                customerNo = userNumber;
                printNo = userNumber;
            }

            Set(target, "UserNum", userNumber);
            Set(target, "AccountNum", accountNumber);
            Set(target, "Account", accountNumber);
            Set(target, "CardNum", accountNumber);
            Set(target, "CustomerNo", customerNo);
            Set(target, "PrintNo", printNo);
            Set(target, "IdNum", FirstNotBlank(context.BankUser.IdNumber, GetValue(values, "IdNum")));
            Set(target, "StartTime", context.BankUser.StartDate);
            Set(target, "EndTime", context.BankUser.EndDate);
            Set(target, "OpenBranch", ResolveVendorOpenBranch(context, values));
            Set(target, "Currency", NormalizeCurrency(FirstNotBlank(context.BankUser.Currency, GetValue(values, "Currency"))));
            Set(target, "Remark", context.BankUser.Remark);
            Set(target, "InitialBalance", (double)context.BankUser.OpeningBalance);
            Set(target, "IsAutoInterest", context.BankUser.AutoCalculateInterest);
            ApplyVendorBankUserStampFields(context, target, context.BankUser, values);
            Set(target, "BankTitle", context.Bank.Name);
            ApplyConfiguredDesignerBankUserFields(context, target, values);
            ApplyTemplateSpecificBankUserFields(context, target, values);
            ApplyAgriculturalElectronicReceiptNumber(context, target, values);
            return target;
        }

        private IList CreateFlowRecords(PrintRenderContext context)
        {
            var records = (IList)(Activator.CreateInstance(flowListType) ?? throw new InvalidOperationException("Cannot create vendor flow list."));
            var printRecords = GetVendorPrintRecords(context);
            for (var index = 0; index < printRecords.Count; index++)
            {
                var source = printRecords[index];
                var target = Activator.CreateInstance(flowType) ?? throw new InvalidOperationException("Cannot create vendor flow record.");
                var values = CreateFlowRecordPrintValues(context.Bank, source);
                ApplyPrintFieldFallbacks(context.Bank, source, values);
                ApplyMatchingProperties(target, values);

                var tradeMoney = source.TradeMoney ?? ParseNullableDouble(GetValue(values, "TradeMoney")) ?? 0d;
                Set(target, "Index", ResolveVendorPrintRecordIndex(context, source, index));
                Set(target, "Id", source.Id);
                Set(target, "BankId", GetVendorBankId(context));
                Set(target, "BankUserId", context.BankUser.Id);
                var accountNumber = NormalizePrintNumber(context, FirstNotBlank(
                    GetValue(values, "AccountNum"),
                    GetValue(values, "Account"),
                    context.BankUser.AccountNo));
                var serialNumber = ResolveVendorPrintSerialNumber(context, source, values);
                var logNumber = FirstNotBlank(source.LogNum, GetValue(values, "LogNum"));
                Set(target, "AccountNum", accountNumber);
                Set(target, "Account", accountNumber);
                Set(target, "SequenceNum", ResolveVendorPrintSequenceNumber(context, values, serialNumber));
                Set(target, "SerialNum", serialNumber);
                if (IsAgriculturalBank(context.Bank))
                {
                    Set(target, "LogNum", logNumber);
                }
                Set(target, "OppositeAccount", ResolveVendorOppositeAccount(context, source, values));
                Set(target, "AccountTime", source.AccountTime);
                Set(target, "TradeMoney", tradeMoney);
                Set(target, "Balance", source.Balance);
                Set(target, "IncomeAttribute", FirstNotBlank(source.IncomeAttribute, tradeMoney >= 0 ? "\u6536\u5165" : "\u652F\u51FA"));
                Set(target, "CreditAmount", source.CreditAmount ?? (tradeMoney > 0 ? tradeMoney : null));
                Set(target, "DebitAmount", source.DebitAmount ?? (tradeMoney < 0 ? Math.Abs(tradeMoney) : null));
                ApplyResolvedFlowTextFields(target, context, context.Bank, source, values);
                ApplyTemplateSpecificFlowTextLimits(context, source, values, target);
                records.Add(target);
            }

            return records;
        }

        private static string ReadString(object source, string propertyName, string fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            var text = Convert.ToString(value, CultureInfo.CurrentCulture);
            return string.IsNullOrWhiteSpace(text) ? fallback : text;
        }

        private static int ReadInt(object source, string propertyName, int fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            if (value is int number)
            {
                return number;
            }

            return int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : fallback;
        }

        private static long ReadLong(object source, string propertyName, long fallback)
        {
            var value = source.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(source);
            if (value is long number)
            {
                return number;
            }

            if (value is int integer)
            {
                return integer;
            }

            return long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : fallback;
        }

        private static long GetVendorBankId(PrintRenderContext context)
        {
            return context.Template.VendorBankId > 0 ? context.Template.VendorBankId : context.Bank.Id;
        }
    }

    private sealed class VendorLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver resolver;
        private readonly string runtimeDirectory;

        public VendorLoadContext(string mainAssemblyPath)
            : base(isCollectible: false)
        {
            resolver = new AssemblyDependencyResolver(mainAssemblyPath);
            runtimeDirectory = Path.GetDirectoryName(mainAssemblyPath)
                ?? throw new ArgumentException("Vendor runtime path has no directory.", nameof(mainAssemblyPath));
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            var path = resolver.ResolveAssemblyToPath(assemblyName);
            if (path is not null)
            {
                return LoadFromAssemblyPath(path);
            }

            var siblingPath = Path.Combine(runtimeDirectory, assemblyName.Name + ".dll");
            return File.Exists(siblingPath) ? LoadFromAssemblyPath(siblingPath) : null;
        }

        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        {
            var path = resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
        }
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(type => type is not null)!;
        }
    }

    private static IEnumerable<Type> GetRuntimeTypes(IEnumerable<Assembly> assemblies)
    {
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var assembly in assemblies)
        {
            var key = GetAssemblyIdentityKey(assembly);
            if (!visited.Add(key))
            {
                continue;
            }

            foreach (var type in GetLoadableTypes(assembly))
            {
                yield return type;
            }
        }
    }

    private static Type ResolveRuntimeType(IEnumerable<Assembly> assemblies, params string[] fullNames)
    {
        return ResolveRuntimeTypeOrDefault(assemblies, fullNames)
            ?? throw new TypeLoadException(string.Join(" / ", fullNames));
    }

    private static Type? ResolveRuntimeTypeOrDefault(IEnumerable<Assembly> assemblies, params string[] fullNames)
    {
        var names = fullNames.Where(name => !string.IsNullOrWhiteSpace(name)).ToArray();
        foreach (var assembly in assemblies.Distinct())
        {
            foreach (var fullName in names)
            {
                var type = assembly.GetType(fullName, throwOnError: false);
                if (type is not null)
                {
                    return type;
                }
            }
        }

        return null;
    }

    private static IReadOnlyList<Assembly> CollectRuntimeAssemblies(Assembly anchor)
    {
        var assemblies = new List<Assembly> { anchor };
        if (AssemblyLoadContext.GetLoadContext(anchor) is { } loadContext)
        {
            assemblies.AddRange(loadContext.Assemblies);
        }

        return assemblies.Distinct().ToList();
    }

    private static string GetAssemblyIdentityKey(Assembly assembly)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(assembly.Location)
                ? assembly.Location
                : assembly.FullName ?? assembly.GetName().Name ?? RuntimeHelpers.GetHashCode(assembly).ToString(CultureInfo.InvariantCulture);
        }
        catch
        {
            return RuntimeHelpers.GetHashCode(assembly).ToString(CultureInfo.InvariantCulture);
        }
    }

    private static bool IsVendorPdfConfigType(Type type)
    {
        return string.Equals(type.FullName, "MainEntry.entity.PdfConfig.PDFConfig", StringComparison.Ordinal)
            || string.Equals(type.FullName, "caiwu_core.entity.PdfConfig.PDFConfig", StringComparison.Ordinal);
    }

    private static Dictionary<string, object?> CreateValueMap(object source)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in source.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length != 0)
            {
                continue;
            }

            values[property.Name] = property.GetValue(source);
        }

        if (source.GetType().GetProperty("ExtraFields")?.GetValue(source) is IDictionary<string, string> extraFields)
        {
            foreach (var item in extraFields)
            {
                var key = NormalizeFieldName(item.Key);
                if (!string.IsNullOrWhiteSpace(key))
                {
                    values[key] = item.Value;
                }
            }
        }

        return values;
    }

    private static IReadOnlyList<FlowRecord> GetVendorPrintRecords(PrintRenderContext context)
    {
        IEnumerable<FlowRecord> records = context.Records;
        if (IsConstructionBank(context.Bank))
        {
            records = records.Select(CreateConstructionBankPrintRecord);
        }

        // The vendor runtime does not consistently honour PDFConfig.Desc across
        // all template engines. Sort the bridge data as well, so every template
        // observes the same setting as the template-settings dialog.
        return context.Template.Config.Descending
            ? records
                .OrderByDescending(record => record.AccountTime ?? DateTime.MinValue)
                .ThenByDescending(record => record.Index)
                .ToArray()
            : records
                .OrderBy(record => record.AccountTime ?? DateTime.MinValue)
                .ThenBy(record => record.Index)
                .ToArray();
    }

    private static int ResolveVendorPrintRecordIndex(PrintRenderContext context, FlowRecord source, int printIndex)
    {
        // Several vendor templates sort their received list by Index before
        // rendering. The bridge has already applied Config.Descending, so Index
        // must describe that prepared order instead of the persisted order.
        return printIndex + 1;
    }

    private static PrintRenderContext CreateVendorPrintContext(PrintRenderContext context)
    {
        if (!IsConstructionBank(context.Bank) || !context.Records.Any(record => record.IsDocumentImported))
        {
            return context;
        }

        return new PrintRenderContext
        {
            Bank = context.Bank,
            BankUser = context.BankUser,
            Records = GetVendorPrintRecords(context),
            Template = context.Template
        };
    }

    private static FlowRecord CreateConstructionBankPrintRecord(FlowRecord source)
    {
        if (!source.IsDocumentImported)
        {
            return source;
        }

        // The imported PDF row number is not the bank transaction serial. Keep
        // the real SerialNum and remove only the row-number aliases before the
        // native templates inspect the record.
        var printRecord = source.Clone();
        printRecord.SequenceNum = string.Empty;
        printRecord.ExtraFields.Remove("序号");
        return printRecord;
    }

    private static string PrepareStimulsoftPdfData(PrintRenderContext context, string pdfData)
    {
        if (string.IsNullOrWhiteSpace(pdfData))
        {
            return pdfData;
        }

        var normalizedPdfData = NormalizeStimulsoftTemplateSortDirection(
            pdfData,
            context.Template.Config.Descending);
        normalizedPdfData = NormalizeCcbPersonalElectronic37BodyLayout(context, normalizedPdfData);
        normalizedPdfData = NormalizeAgriculturalPersonalLatestBalanceFormat(context, normalizedPdfData);
        return NormalizeAgriculturalPersonalLatestTimeFormat(context, normalizedPdfData);
    }

    private static string NormalizeCcbPersonalElectronic37BodyLayout(
        PrintRenderContext context,
        string pdfData)
    {
        if (!IsCcbPersonalElectronic37Template(context))
        {
            return pdfData;
        }

        foreach (var componentName in new[]
                 {
                     "Text17", "Text18", "Text19", "Text20", "Text21", "Text22", "Text23"
                 })
        {
            pdfData = RewriteStimulsoftComponentProperty(
                pdfData,
                componentName,
                "VertAlignment",
                "Bottom");
            pdfData = RewriteStimulsoftComponentProperty(
                pdfData,
                componentName,
                "Margins",
                "2,0,0,1");
        }

        foreach (var componentName in new[] { "Text19", "Text20" })
        {
            pdfData = RewriteStimulsoftComponentProperty(
                pdfData,
                componentName,
                "Font",
                "Times New Roman,9");
        }

        return pdfData;
    }

    private static string RewriteStimulsoftComponentProperty(
        string pdfData,
        string componentName,
        string propertyName,
        string propertyValue)
    {
        var escapedComponentName = Regex.Escape(componentName);
        var componentPattern = $@"(?<open><{escapedComponentName}\b[^>]*>)(?<body>.*?)(?<close></{escapedComponentName}>)";
        return Regex.Replace(
            pdfData,
            componentPattern,
            componentMatch =>
            {
                var body = componentMatch.Groups["body"].Value;
                var escapedPropertyName = Regex.Escape(propertyName);
                var propertyPattern = $@"(<{escapedPropertyName}>).*?(</{escapedPropertyName}>)";
                var rewrittenBody = Regex.Replace(
                    body,
                    propertyPattern,
                    propertyMatch => propertyMatch.Groups[1].Value
                        + propertyValue
                        + propertyMatch.Groups[2].Value,
                    RegexOptions.CultureInvariant | RegexOptions.Singleline,
                    TimeSpan.FromSeconds(1));
                return componentMatch.Groups["open"].Value
                    + rewrittenBody
                    + componentMatch.Groups["close"].Value;
            },
            RegexOptions.CultureInvariant | RegexOptions.Singleline,
            TimeSpan.FromSeconds(1));
    }

    private static void SynchronizeEditableTemplateAccountTimeSort(PrintTemplate template)
    {
        if (template.IsSystem
            || string.IsNullOrWhiteSpace(template.PdfData)
            || !TryReadStimulsoftAccountTimeSortDirection(template.PdfData, out var descending))
        {
            return;
        }

        template.Config ??= new PrintPdfConfig();
        template.Config.Descending = descending;
    }

    private static bool TryReadStimulsoftAccountTimeSortDirection(string pdfData, out bool descending)
    {
        descending = false;
        if (string.IsNullOrWhiteSpace(pdfData))
        {
            return false;
        }

        var sortBlocks = Regex.Matches(
            pdfData,
            @"<Sort\b[^>]*>(?<body>.*?)</Sort>",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        foreach (Match sortBlock in sortBlocks)
        {
            var accountTimeSort = Regex.Match(
                sortBlock.Groups["body"].Value,
                @"<value>\s*(?<direction>ASC|DESC)\s*</value>\s*<value>\s*(?:流水\.)?AccountTime\s*</value>",
                RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!accountTimeSort.Success)
            {
                continue;
            }

            descending = string.Equals(
                accountTimeSort.Groups["direction"].Value,
                "DESC",
                StringComparison.OrdinalIgnoreCase);
            return true;
        }

        return false;
    }

    private static string NormalizeAgriculturalPersonalLatestBalanceFormat(
        PrintRenderContext context,
        string pdfData)
    {
        if (!IsAgriculturalPersonalLatestElectronicTemplate(context))
        {
            return pdfData;
        }

        const string balanceText = "<Text>{流水.Balance}</Text>";
        const string formattedBalanceText = "<Text>{(流水.Balance).ToString(\"0.00\")}</Text>";
        return pdfData.Replace(balanceText, formattedBalanceText, StringComparison.Ordinal);
    }

    private static string NormalizeAgriculturalPersonalLatestTimeFormat(
        PrintRenderContext context,
        string pdfData)
    {
        if (!IsAgriculturalPersonalLatestElectronicTemplate(context))
        {
            return pdfData;
        }

        const string sourceTimeText = "<Text>{IIF(流水.ProductBrief == \"结息\" || 流水.ProductBrief == \"利息税\" || 流水.ProductBrief == \"短信费\", \"\",流水.AccountTime.ToString(\"HHmmss\"))}</Text>";
        var importedTimeText = $"<Text>{{IIF(流水.CashCheck == \"{AgriculturalPersonalImportedBlankTimeMarker}\" || 流水.ProductBrief == \"结息\" || 流水.ProductBrief == \"利息税\" || 流水.ProductBrief == \"短信费\", \"\",流水.AccountTime.ToString(\"HHmmss\"))}}</Text>";
        return pdfData.Replace(sourceTimeText, importedTimeText, StringComparison.Ordinal);
    }

    private static string NormalizeStimulsoftTemplateSortDirection(string pdfData, bool descending)
    {
        const string accountTimeSortPattern = @"(<Sort isList=""true"" count=""2"">\s*<value>)(?:ASC|DESC)(</value>\s*<value>AccountTime</value>\s*</Sort>)";
        return Regex.Replace(
            pdfData,
            accountTimeSortPattern,
            descending ? "$1DESC$2" : "$1ASC$2",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    }

    private static void ApplyMatchingProperties(object target, IReadOnlyDictionary<string, object?> values)
    {
        foreach (var property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanWrite || property.GetIndexParameters().Length != 0)
            {
                continue;
            }

            if (values.TryGetValue(property.Name, out var value))
            {
                Set(target, property, value);
            }
        }
    }

    private static void ApplyVendorBankUserStampFields(
        PrintRenderContext context,
        object target,
        BankUser bankUser,
        IReadOnlyDictionary<string, object?> values)
    {
        var signedStampPath = ResolveVendorSignedStampPath(context);
        var defaultStampPath = ResolveVendorDefaultStampPath(context);
        // Every page retains the template's ordinary visual stamp. The separate
        // vendor certificate signature is added to the final page afterwards.
        const bool shouldPrintStamp = true;
        var stampCode = ResolveBankUserStampCode(context, bankUser, values);
        var stampBranch = FirstNotBlank(
            bankUser.ChapterBranch,
            GetValue(values, "StampBranch"),
            GetValue(values, "ChapterBranch"),
            GetValue(values, "OpenBranch"));
        var printBranch = ResolveBankUserPrintBranch(context, values);

        if (IsAgriculturalBankPersonalPaperTemplate(context))
        {
            stampCode = NormalizeAgriculturalPaperStampCode(stampCode);
            stampBranch = NormalizeAgriculturalPaperStampBranch(stampBranch);
            printBranch = NormalizeAgriculturalPaperPrintBranch(printBranch);
        }

        Set(target, "IsPrintStamp", shouldPrintStamp);
        Set(target, "ZhangImg", FirstNotBlank(
            bankUser.SealImagePath,
            GetValue(values, "ZhangImg"),
            signedStampPath,
            defaultStampPath));
        Set(target, "StampCode", stampCode);
        Set(target, "StampBranch", stampBranch);
        Set(target, "ChapterCode", stampCode);
        Set(target, "ChapterBranch", stampBranch);
        Set(target, "ZhangCode", stampCode);
        if (IsCcbPersonalBlackStampTemplate(context))
        {
            // The vendor CCB black-stamp documents use these strings directly in
            // their QuestPDF column composition. Their properties default to null,
            // and an empty local value is otherwise converted back to null by the
            // generic bridge. Keep blank stamp text visually blank but non-null.
            SetVendorStringNotNull(target, "StampBranch", stampBranch);
            SetVendorStringNotNull(target, "ChapterBranch", stampBranch);
        }
        var resolvedPrintBranch = FirstNotBlank(printBranch, IsAgriculturalBankPersonalPaperTemplate(context) ? string.Empty : stampBranch);
        Set(target, "PrintBranch", resolvedPrintBranch);
        Set(target, "PrintAgency", resolvedPrintBranch);
        Set(target, "PrintOrg", resolvedPrintBranch);
        Set(target, "PrintInstitution", resolvedPrintBranch);
        Set(target, "PrintNet", resolvedPrintBranch);
        Set(target, "PrintNetwork", resolvedPrintBranch);
    }

    private static void RemoveWechatBuiltInStamp(PrintRenderContext context, string path)
    {
        if (!IsWechatBank(context.Bank)
            || !string.Equals(context.Template.Name, "微信个人版2", StringComparison.Ordinal))
        {
            return;
        }

        // Version 2 embeds another opaque copy on the first/last pages and
        // ignores IsPrintStamp. Match the original image's dimensions and full
        // alpha mask, not an unstable PDF resource name. Remove only its paint
        // operation while the PDF is still unsigned; signing adds one shared
        // translucent appearance per page below.
        BitmapSource source;
        using (var input = File.OpenRead(ResolveVendorSignedStampPath(context)))
        {
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            source = new FormatConvertedBitmap(decoder.Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0d);
            source.Freeze();
        }
        var stride = checked(source.PixelWidth * 4);
        var pixels = new byte[checked(stride * source.PixelHeight)];
        source.CopyPixels(pixels, stride, 0);
        var expectedAlpha = new byte[checked(source.PixelWidth * source.PixelHeight)];
        for (var i = 0; i < expectedAlpha.Length; i++) expectedAlpha[i] = pixels[i * 4 + 3];

        using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
        var changed = false;
        foreach (var page in document.Pages)
        {
            var objects = page.Resources?.Elements.GetDictionary("/XObject");
            if (objects is null) continue;
            var stampNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var name in objects.Elements.KeyNames)
            {
                var image = objects.Elements.GetDictionary(name.Value);
                var mask = image?.Elements.GetDictionary("/SMask");
                if (image?.Elements.GetName("/Subtype") == "/Image"
                    && image.Elements.GetInteger("/Width") == source.PixelWidth
                    && image.Elements.GetInteger("/Height") == source.PixelHeight
                    && mask?.Elements.GetInteger("/BitsPerComponent") == 8
                    && mask.Stream is not null
                    && mask.Stream.UnfilteredValue.AsSpan().SequenceEqual(expectedAlpha))
                {
                    stampNames.Add(name.Value);
                }
            }
            if (stampNames.Count == 0) continue;
            var sequence = ContentReader.ReadContent(page);
            var removed = false;
            for (var i = sequence.Count - 1; i >= 0; i--)
            {
                if (sequence[i] is COperator { OpCode.Name: "Do" } operation
                    && operation.Operands.Count == 1
                    && operation.Operands[0] is CName name
                    && stampNames.Contains(name.Name))
                {
                    sequence.RemoveAt(i);
                    removed = true;
                }
            }
            if (!removed) continue;
            page.Contents.ReplaceContent(sequence);
            foreach (var name in stampNames) objects.Elements.Remove(name);
            changed = true;
        }
        if (!changed) return;
        var tempPath = path + ".wechat-unstamped-" + Guid.NewGuid().ToString("N") + ".pdf";
        try
        {
            document.Save(tempPath);
            document.Close();
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            TryDeleteLocalFile(tempPath);
        }
    }

    private static void CreateWechatTranslucentStampImage(string sourcePath, string outputPath)
    {
        const double opacity = 0.90d;
        BitmapSource source;
        using (var input = File.OpenRead(sourcePath))
        {
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            source = new FormatConvertedBitmap(decoder.Frames[0], System.Windows.Media.PixelFormats.Bgra32, null, 0d);
            source.Freeze();
        }

        var stride = checked(source.PixelWidth * 4);
        var pixels = new byte[checked(stride * source.PixelHeight)];
        source.CopyPixels(pixels, stride, 0);
        for (var offset = 3; offset < pixels.Length; offset += 4)
        {
            pixels[offset] = (byte)Math.Round(pixels[offset] * opacity, MidpointRounding.AwayFromZero);
        }

        var image = BitmapSource.Create(
            source.PixelWidth, source.PixelHeight,
            source.DpiX > 0d ? source.DpiX : 96d,
            source.DpiY > 0d ? source.DpiY : 96d,
            System.Windows.Media.PixelFormats.Bgra32, null, pixels, stride);
        image.Freeze();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(outputPath);
        encoder.Save(output);
    }

    private static string ResolveVendorSignedStampPath(PrintRenderContext context)
    {
        string? fileName = null;
        if (context.Template.Name.Contains("微信个人版", StringComparison.Ordinal))
        {
            fileName = "微信.png";
        }
        else if (IsCiticPersonalElectronic3PrintContext(context))
        {
            fileName = "中信电子章.png";
        }
        else if ((context.Template.Name.Contains("邮政", StringComparison.Ordinal)
                || context.Bank.Name.Contains("邮政", StringComparison.Ordinal)
                || context.BankUser.BankName.Contains("邮政", StringComparison.Ordinal))
            && context.Template.Name.Contains("个人", StringComparison.Ordinal)
            && context.Template.Name.Contains("电子", StringComparison.Ordinal))
        {
            fileName = "邮政个人电子版.png";
        }

        if (fileName is null)
        {
            return string.Empty;
        }

        var path = Path.Combine(ZhenchengRuntimeLocator.ResolveRequired(), "static", "bank", fileName);
        return File.Exists(path) ? path : string.Empty;
    }

    private static string ResolveVendorDefaultStampPath(PrintRenderContext context)
    {
        if (!string.Equals(context.Template.Name, "招行个人纸质版", StringComparison.Ordinal))
        {
            return string.Empty;
        }

        var path = Path.Combine(
            ZhenchengRuntimeLocator.ResolveRequired(),
            "static",
            "bank",
            "招行个人纸质版默认印章.png");
        return File.Exists(path) ? path : string.Empty;
    }

    private static bool IsCcbPersonalBlackStampTemplate(PrintRenderContext context)
        => IsCcbPersonalBlackStampTemplateName(context.Template.Name);

    private static bool IsCcbPersonalBlackStampTemplateName(string name)
    {
        return name switch
        {
            "建行个人电子版23" or "建行个人电子版24" or "建行个人电子版25" or
            "建行个人电子版26" or "建行个人电子版27" or "建行个人电子版28" or
            "建行个人电子版29" or "建行个人电子版32" or "建行个人电子版33" or
            "建行个人电子版34" or "建行个人电子版35" or "建行个人电子版36" => true,
            _ => false
        };
    }

    private static string ResolveBankUserStampCode(
        PrintRenderContext context,
        BankUser bankUser,
        IReadOnlyDictionary<string, object?> values)
    {
        if (IsIcbcPersonalElectronicTemplate(context))
        {
            // The genuine ICBC electronic statements generate their stamp code
            // per page and do not consume the user-configured stamp code.
            return string.Empty;
        }

        var configured = ResolveConfiguredBankUserStampCode(context, bankUser, values);
        if (IsIcbcCorporatePrintContext(context))
        {
            var code = NormalizeSingleLinePrintText(configured);
            var suffix = ResolveIcbcCorporateRandomStampSuffix(code);
            // Complete codes (12 or more characters) and other explicit values
            // are printed as supplied, without truncation or random replacement.
            return suffix is null ? code : CreateMixedIcbcStampCodePrefix() + suffix;
        }
        if (IsCcbPersonalPrintContext(context) && string.IsNullOrWhiteSpace(configured))
        {
            return ResolveCcbPersonalFallbackStampCode(context, bankUser);
        }

        if (!IsIcbcPrintContext(context))
        {
            return configured;
        }

        configured = NormalizeSingleLinePrintText(configured);
        return IsIcbcStampCodePlaceholder(configured)
            ? CreateIcbcFallbackStampCode()
            : configured;
    }

    private static string? ResolveIcbcCorporateRandomStampSuffix(string code)
        => IsIcbcStampCodePlaceholder(code) ? "024" : code.Length == 3 ? code : null;

    private static Func<string> CreateIcbcCorporatePageStampCodeFactory(PrintRenderContext context, string resolvedCode)
    {
        var configured = NormalizeSingleLinePrintText(ResolveConfiguredBankUserStampCode(
            context, context.BankUser, CreateValueMap(context.BankUser)));
        var suffix = ResolveIcbcCorporateRandomStampSuffix(configured);
        if (suffix is null) return () => resolvedCode;

        var issuedCodes = new HashSet<string>(StringComparer.Ordinal);
        return () =>
        {
            string code;
            do { code = CreateMixedIcbcStampCodePrefix() + suffix; }
            while (!issuedCodes.Add(code));
            return code;
        };
    }

    private static string ResolveConfiguredBankUserStampCode(
        PrintRenderContext context,
        BankUser bankUser,
        IReadOnlyDictionary<string, object?> values)
    {
        return FirstNotBlank(
            GetBankUserColumnValue(
                context,
                values,
                "\u7AE0\u5185\u7F16\u7801",
                "\u7AE0\u5185\u7F16\u78012",
                "\u5370\u7AE0\u7F16\u7801",
                "\u7AE0\u5185\u4EE3\u7801"),
            bankUser.ChapterCode,
            GetValue(values, "StampCode"),
            GetValue(values, "ChapterCode"),
            GetValue(values, "ZhangCode"));
    }

    private static bool IsCcbPersonalPrintContext(PrintRenderContext context)
    {
        return context.Bank.Type == BankTypes.Personal
            && IsConstructionBank(context.Bank);
    }

    private static bool IsCcbPersonalElectronic37Template(PrintRenderContext context)
    {
        return IsCcbPersonalPrintContext(context)
            && string.Equals(
                context.Template.Name,
                "建行2026电子版37",
                StringComparison.Ordinal);
    }

    private static bool IsCcbPersonalPaperBottomAlignedTemplate(PrintRenderContext context)
    {
        return IsCcbPersonalPrintContext(context)
            && string.Equals(
                context.Template.Name,
                "建行个人纸质版",
                StringComparison.Ordinal);
    }

    private static string ResolveCcbPersonalFallbackStampCode(
        PrintRenderContext context,
        BankUser bankUser)
    {
        var userKey = CreateCcbPersonalStampCodeUserKey(context, bankUser);

        lock (CcbPersonalStampCodeSyncRoot)
        {
            if (CcbPersonalStampCodesByUser.TryGetValue(userKey, out var existingCode))
            {
                return existingCode;
            }

            string code;
            do
            {
                code = CreateCcbPersonalFallbackStampCode();
            }
            while (!IssuedCcbPersonalStampCodes.Add(code));

            CcbPersonalStampCodesByUser[userKey] = code;
            return code;
        }
    }

    private static string CreateCcbPersonalStampCodeUserKey(
        PrintRenderContext context,
        BankUser bankUser)
    {
        var bankKey = context.Bank.Id > 0
            ? context.Bank.Id.ToString(CultureInfo.InvariantCulture)
            : NormalizeSingleLinePrintText(context.Bank.Name);

        if (bankUser.Id > 0)
        {
            return $"{bankKey}|local:{bankUser.Id.ToString(CultureInfo.InvariantCulture)}";
        }

        if (bankUser.BackendId > 0)
        {
            return $"{bankKey}|backend:{bankUser.BackendId.ToString(CultureInfo.InvariantCulture)}";
        }

        var naturalKey = string.Join(
            "|",
            NormalizeSingleLinePrintText(bankUser.UserCode),
            NormalizeSingleLinePrintText(bankUser.AccountNo),
            NormalizeSingleLinePrintText(bankUser.CardNo),
            NormalizeSingleLinePrintText(bankUser.IdNumber),
            NormalizeSingleLinePrintText(bankUser.AccountName));
        if (!string.IsNullOrWhiteSpace(naturalKey.Replace("|", string.Empty, StringComparison.Ordinal)))
        {
            return $"{bankKey}|natural:{naturalKey}";
        }

        return $"{bankKey}|runtime:{RuntimeHelpers.GetHashCode(bankUser).ToString(CultureInfo.InvariantCulture)}";
    }

    private static string CreateCcbPersonalFallbackStampCode()
    {
        var chars = new char[12];
        for (var index = 0; index < 6; index++)
        {
            chars[index] = CreateRandomDigit();
        }

        for (var index = 6; index < chars.Length; index++)
        {
            chars[index] = CreateRandomUpperLetter();
        }

        return new string(chars);
    }

    private static bool ShouldUseIcbcFallbackStampCode(PrintRenderContext context)
    {
        if (!IsIcbcPrintContext(context))
        {
            return false;
        }

        var values = CreateValueMap(context.BankUser);
        return IsIcbcStampCodePlaceholder(ResolveConfiguredBankUserStampCode(context, context.BankUser, values));
    }

    private static bool IsIcbcStampCodePlaceholder(string? value)
    {
        var text = NormalizeSingleLinePrintText(value ?? string.Empty);
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        return string.Equals(text, "ICBC", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "SSSS", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "SSSSS", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "\u7AE0\u5185\u7F16\u7801", StringComparison.Ordinal)
            || string.Equals(text, "ChapterCode", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "StampCode", StringComparison.OrdinalIgnoreCase)
            || string.Equals(text, "ZhangCode", StringComparison.OrdinalIgnoreCase);
    }

    private static string CreateIcbcFallbackStampCode()
    {
        return CreateIcbcFallbackStampCode(existingCodes: null);
    }

    private static string CreateIcbcFallbackStampCode(ISet<string>? existingCodes)
    {
        string code;
        do
        {
            code = CreateMixedIcbcStampCodePrefix() + "026";
        }
        while (existingCodes is not null && existingCodes.Contains(code));

        existingCodes?.Add(code);
        return code;
    }

    private static string CreateMixedIcbcStampCodePrefix()
    {
        var chars = new char[9];
        var letterPositions = new HashSet<int>();
        while (letterPositions.Count < 3)
        {
            var position = RandomNumberGenerator.GetInt32(0, chars.Length);
            if (letterPositions.Contains(position)
                || letterPositions.Contains(position - 1)
                || letterPositions.Contains(position + 1))
            {
                continue;
            }

            letterPositions.Add(position);
        }

        for (var index = 0; index < chars.Length; index++)
        {
            chars[index] = letterPositions.Contains(index)
                ? CreateRandomUpperLetter()
                : CreateRandomDigit();
        }

        return new string(chars);
    }

    private static char CreateRandomUpperLetter()
    {
        const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        return letters[RandomNumberGenerator.GetInt32(0, letters.Length)];
    }

    private static char CreateRandomDigit()
    {
        return (char)('0' + RandomNumberGenerator.GetInt32(0, 10));
    }

    private static void ApplyTemplateSpecificBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        ApplyConfiguredBankUserPrintFields(context, target, values);

        if (IsIcbcPrintContext(context))
        {
            ApplyIcbcBankUserFields(context, target, values);

            SetVendorStringNotNull(target, "OperationArea", FlowPrintFieldValues.IcbcOperationArea(context));
        }

        if (IsAgriculturalBankPersonalPaperTemplate(context))
        {
            ApplyAgriculturalPersonalPaperBankUserFields(context, target, values);
        }
        else if (IsAgriculturalBank(context.Bank))
        {
            ApplyAgriculturalBankUserFields(context, target, values);
        }

        if (IsPostalBank(context.Bank))
        {
            ApplyPostalBankUserFields(context, target, values);
        }

        if (string.Equals(context.Bank.Name, "中行", StringComparison.Ordinal)
            && context.Bank.Type == BankTypes.Personal)
        {
            ApplyBocPersonalBankUserFields(context, target, values);
        }

        if (IsPingAnPrintContext(context))
        {
            ApplyPingAnBankUserFields(context, target, values);
        }

        if (IsEverbrightPersonalElectronicPrintContext(context))
        {
            ApplyEverbrightPersonalElectronicBankUserFields(context, target, values);
        }

        if (IsMinshengBank(context.Bank))
        {
            ApplyMinshengBankUserFields(context, target, values);
            ApplyMinshengCorporatePrintFooterFields(context, target, values);
        }

        if (IsIndustrialBank(context.Bank))
        {
            ApplyIndustrialBankUserFields(context, target, values);
        }

        if (IsSpdbPersonalElectronicPrintContext(context))
        {
            ApplySpdbPersonalElectronicBankUserFields(context, target, values);
        }

        if (IsCiticPersonalElectronicPrintContext(context))
        {
            var englishName = NormalizeSingleLinePrintText(FirstNotBlank(
                GetBankUserColumnValue(context, values, "\u5BA2\u6237\u82F1\u6587\u540D"),
                GetValue(values, "UsernameEn")));
            if (!string.IsNullOrWhiteSpace(englishName))
            {
                Set(target, "UsernameEn", englishName);
            }
        }

        if (IsCiticPersonalPrintContext(context))
        {
            ApplyCiticPersonalBankUserFields(context, target, values);
        }

        if (IsBocomCorporateElectronicPrintContext(context))
        {
            ApplyBocomCorporateBankUserFields(context, target, values);
        }

        if (IsBocomPersonalElectronicPrintContext(context))
        {
            ApplyBocomPersonalElectronicBankUserFields(context, target, values);
        }

        if (IsWechatPersonalStatementPrintContext(context))
        {
            ApplyWechatPersonalStatementBankUserFields(context, target, values);
        }

        if (IsWechatTransferCertificatePrintContext(context))
        {
            // The vendor certificate binds “申请方微信号” to UserNum. The local
            // WeChat import stores that id in AccountNo; UserCode is a statement id.
            Set(target, "UserNum", NormalizeSingleLinePrintText(FirstNotBlank(
                context.BankUser.AccountNo,
                GetBankUserColumnValue(context, values, "微信号"),
                GetValue(values, "UserNum"))));
        }

        if (IsAlipayPrintContext(context))
        {
            ApplyAlipayPersonalStatementBankUserFields(context, target, values);
        }

        if (IsSpdbCorporatePrintContext(context))
        {
            ApplySpdbCorporateBankUserFields(context, target, values);
        }

        if (IsChinaMerchantsCorporatePrintContext(context))
        {
            ApplyChinaMerchantsCorporateBankUserFields(context, target, values);
        }

        if (IsHuaxiaPersonalElectronicPrintContext(context))
        {
            ApplyHuaxiaPersonalElectronicBankUserFields(context, target, values);
        }

        if (IsChinaMerchantsBank(context.Bank))
        {
            ApplyChinaMerchantsBankUserFields(context, target, values);
        }
    }

    private static void ApplySpdbCorporateBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var accountNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.AccountNo,
            GetBankUserColumnValue(context, values, "\u8D26\u53F7", "\u8D26\u6237\u8D26\u53F7", "\u5BA2\u6237\u8D26\u53F7"),
            GetValue(values, "AccountNum"),
            GetValue(values, "Account"),
            GetValue(values, "AccountNo"),
            GetValue(values, "\u8D26\u53F7")));
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            Set(target, "AccountNum", accountNumber);
            Set(target, "Account", accountNumber);
            Set(target, "AccountNo", accountNumber);
            Set(target, "BankAccount", accountNumber);
            Set(target, "BankAccountNo", accountNumber);
            Set(target, "CardNum", accountNumber);
        }

        var customerNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetValue(values, "\u5BA2\u6237\u7F16\u53F7"),
            GetValue(values, "\u5BA2\u6237\u53F7"),
            GetValue(values, "CustomerNo"),
            GetValue(values, "CustomerNumber"),
            GetBankUserColumnValue(context, values, "\u5BA2\u6237\u7F16\u53F7", "\u5BA2\u6237\u53F7"),
            context.BankUser.UserCode));
        if (!string.IsNullOrWhiteSpace(customerNumber))
        {
            Set(target, "UserNum", customerNumber);
            Set(target, "CustomerNo", customerNumber);
            Set(target, "CustomerNumber", customerNumber);
            Set(target, "CustomerCode", customerNumber);
            Set(target, "PrintNo", customerNumber);

            // The vendor Stimulsoft template named “浦发对公电子版（新版）”
            // binds its Customer Number label to BankUser.Remark.
            if (string.Equals(context.Template.Name, "浦发对公电子版（新版）", StringComparison.Ordinal))
            {
                Set(target, "Remark", customerNumber);
            }
        }
    }

    private static void ApplyBocPersonalBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var debitCardNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.CardNo,
            GetBankUserColumnValue(context, values, "借记卡号"),
            GetValue(values, "CardNum")));
        if (!string.IsNullOrWhiteSpace(debitCardNumber))
        {
            // BOC personal templates bind “借记卡号” to Account.
            Set(target, "Account", debitCardNumber);
        }

        var accountNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.AccountNo,
            GetBankUserColumnValue(context, values, "账号"),
            GetValue(values, "Account")));
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            // BOC personal templates bind the separately labelled “账号” to CardNum.
            Set(target, "AccountNum", accountNumber);
            Set(target, "AccountNo", accountNumber);
            Set(target, "CardNum", accountNumber);
        }
    }

    private static void ApplyChinaMerchantsCorporateBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var accountNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.AccountNo,
            GetBankUserColumnValue(context, values, "\u8D26\u53F7", "\u6237\u53E3\u53F7", "\u8D26\u6237\u4EE3\u7801"),
            GetValue(values, "AccountNum"),
            GetValue(values, "Account"),
            GetValue(values, "AccountNo"),
            GetValue(values, "\u8D26\u53F7")));
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            Set(target, "AccountNum", accountNumber);
            Set(target, "Account", accountNumber);
            Set(target, "AccountNo", accountNumber);
            Set(target, "BankAccount", accountNumber);
            Set(target, "BankAccountNo", accountNumber);
            Set(target, "CardNum", accountNumber);
        }

        var openBranch = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.OpenBranch,
            GetBankUserColumnValue(context, values, "\u5F00\u6237\u94F6\u884C", "\u7F51\u70B9\u540D\u79F0"),
            GetValue(values, "OpenBranch")));
        if (!string.IsNullOrWhiteSpace(openBranch))
        {
            Set(target, "OpenBranch", openBranch);
            // The vendor CMB corporate electronic templates bind the label
            // "开户银行" to BankUser.OperationArea. The paper template uses
            // OpenBranch, so both properties must stay aligned.
            Set(target, "OperationArea", openBranch);
            Set(target, "PrintBranch", openBranch);
            Set(target, "PrintAgency", openBranch);
            Set(target, "PrintOrg", openBranch);
            Set(target, "PrintInstitution", openBranch);
            Set(target, "PrintNet", openBranch);
            Set(target, "PrintNetwork", openBranch);
        }
    }

    private static void ApplyAlipayPersonalStatementBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var statementNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u7F16\u53F7", "\u7535\u5B50\u6D41\u6C34\u53F7", "\u8BC1\u660E\u7F16\u53F7"),
            context.BankUser.UserCode));
        var idNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u8EAB\u4EFD\u8BC1", "\u8EAB\u4EFD\u8BC1\u53F7", "\u8BC1\u4EF6\u53F7\u7801", "\u8BC1\u4EF6\u53F7", "\u8BC1\u4EF6\u7F16\u53F7"),
            context.BankUser.IdNumber));
        var alipayAccount = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u652F\u4ED8\u5B9D\u8D26\u6237", "\u652F\u4ED8\u5B9D\u8D26\u53F7"),
            context.BankUser.AccountNo));

        foreach (var propertyName in new[]
        {
            "IdNum", "IdNumber", "IdCardNo", "IdentityNo", "CertNo", "CertificateNo"
        })
        {
            Set(target, propertyName, statementNumber);
        }

        foreach (var propertyName in new[]
        {
            "UserNum", "CustomerNo", "PrintNo", "UserCode"
        })
        {
            Set(target, propertyName, idNumber);
        }

        foreach (var propertyName in new[]
        {
            "AccountNum", "Account", "AccountNo", "CardNum", "CardNo",
            "BankAccount", "BankAccountNo", "AlipayAccount", "AliPayAccount"
        })
        {
            Set(target, propertyName, alipayAccount);
        }
    }

    private static void ApplyWechatPersonalStatementBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var statementNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u7F16\u53F7", "\u7535\u5B50\u6D41\u6C34\u53F7", "\u8BC1\u660E\u7F16\u53F7"),
            context.BankUser.UserCode,
            GetValue(values, nameof(BankUser.UserCode)),
            GetValue(values, "UserNum"),
            GetValue(values, "CustomerNo"),
            GetValue(values, "PrintNo"),
            GetValue(values, "SerialNum")));
        var wechatId = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u5FAE\u4FE1\u53F7"),
            context.BankUser.AccountNo,
            GetValue(values, nameof(BankUser.AccountNo)),
            GetValue(values, "AccountNo"),
            GetValue(values, "Account"),
            GetValue(values, "AccountNum"),
            GetValue(values, "CardNum")));

        if (!string.IsNullOrWhiteSpace(statementNumber))
        {
            Set(target, "AccountNum", statementNumber);
            Set(target, "Account", statementNumber);
            Set(target, "AccountNo", statementNumber);
            Set(target, "CardNum", statementNumber);
            Set(target, "CardNo", statementNumber);
        }

        if (!string.IsNullOrWhiteSpace(wechatId))
        {
            Set(target, "UserNum", wechatId);
            Set(target, "CustomerNo", wechatId);
            Set(target, "PrintNo", wechatId);
            Set(target, "WechatNo", wechatId);
            Set(target, "WeChatNo", wechatId);
            Set(target, "WechatId", wechatId);
            Set(target, "WeChatId", wechatId);
        }
    }

    private static void ApplyIcbcBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var accountNumber = ResolveIcbcAccountNumber(context, values);
        var cardNumber = ResolveIcbcCardNumber(context, values);

        if (IsIcbcPersonalStatementTemplate(context))
        {
            Set(target, "AccountNum", cardNumber);
            Set(target, "CardNum", cardNumber);
            Set(target, "CardNo", cardNumber);
            Set(target, "Card", cardNumber);
            Set(target, "BankCardNo", cardNumber);

            Set(target, "Account", accountNumber);
            Set(target, "AccountNo", accountNumber);
            Set(target, "BankAccount", accountNumber);
            Set(target, "BankAccountNo", accountNumber);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(cardNumber))
            {
                Set(target, "AccountNum", cardNumber);
                Set(target, "CardNum", cardNumber);
                Set(target, "CardNo", cardNumber);
                Set(target, "Card", cardNumber);
                Set(target, "BankCardNo", cardNumber);
            }

            if (!string.IsNullOrWhiteSpace(accountNumber))
            {
                Set(target, "Account", accountNumber);
                Set(target, "AccountNo", accountNumber);
                Set(target, "BankAccount", accountNumber);
                Set(target, "BankAccountNo", accountNumber);
            }
        }

        if (IsIcbcPersonalStatementTemplate(context))
        {
            var qrCode = ResolveIcbcQrCodeValue(context, values);
            Set(target, "QrCode", qrCode);
        }

        SetIcbcPrintTimeAliases(target, ResolveIcbcBankUserPrintTime(context, values));
    }

    private static string ResolveIcbcQrCodeValue(
        PrintRenderContext context,
        IReadOnlyDictionary<string, object?> values)
    {
        return NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "二维码"),
            GetValue(values, "QrCode"),
            DefaultIcbcQrCodeValue));
    }

    private static void ApplyIcbcFlowRecordAccountFields(PrintRenderContext context, object target)
    {
        var values = CreateValueMap(context.BankUser);
        var accountNumber = ResolveIcbcAccountNumber(context, values);
        var cardNumber = ResolveIcbcCardNumber(context, values);

        if (IsIcbcPersonalStatementTemplate(context))
        {
            Set(target, nameof(FlowRecord.AccountNum), accountNumber);
            Set(target, nameof(FlowRecord.Account), accountNumber);
            Set(target, "AccountNo", accountNumber);
            Set(target, "BankAccount", accountNumber);
            Set(target, "BankAccountNo", accountNumber);

            Set(target, "CardNum", cardNumber);
            Set(target, "CardNo", cardNumber);
            Set(target, "Card", cardNumber);
            Set(target, "BankCardNo", cardNumber);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(accountNumber))
            {
                Set(target, nameof(FlowRecord.AccountNum), accountNumber);
                Set(target, nameof(FlowRecord.Account), accountNumber);
                Set(target, "AccountNo", accountNumber);
                Set(target, "BankAccount", accountNumber);
                Set(target, "BankAccountNo", accountNumber);
            }

            if (!string.IsNullOrWhiteSpace(cardNumber))
            {
                Set(target, "CardNum", cardNumber);
                Set(target, "CardNo", cardNumber);
                Set(target, "Card", cardNumber);
                Set(target, "BankCardNo", cardNumber);
            }
        }
    }

    private static void ApplyIcbcPersonalFlowFields(
        PrintRenderContext context,
        FlowRecord source,
        object target)
    {
        var values = CreateIcbcPersonalPrintValues(context.Bank, source);
        // 工行明细的空值和短编号也是真实数据，不能借用摘要或补造账号。
        foreach (var property in typeof(FlowRecord).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.PropertyType == typeof(string) && property.GetIndexParameters().Length == 0)
            {
                Set(target, property.Name, GetValue(values, property.Name) ?? string.Empty);
            }
        }

        var account = GetValue(values, nameof(FlowRecord.Account)) ?? string.Empty;
        foreach (var property in new[] { "Account", "AccountNum", "AccountNo", "BankAccount", "BankAccountNo" })
        {
            Set(target, property, account);
        }

        var sequence = GetValue(values, nameof(FlowRecord.SequenceNum)) ?? string.Empty;
        Set(target, nameof(FlowRecord.SerialNum), sequence);
        Set(target, nameof(FlowRecord.SequenceNum), sequence);
        SetVendorStringNotNull(target, nameof(FlowRecord.AreaNum), FlowPrintFieldValues.IcbcOperationArea(context));

        if ((IcbcPrintDocumentAdapter.SupportsTemplate(context.Template.Name) && string.IsNullOrWhiteSpace(context.Template.PdfData))
            || context.Template.Name == "工行个人纸质版（工资）")
        {
            // 原生模板的“摘要”使用 Remark/ProductBrief，来源只能是明细“注释”。
            var comment = GetValue(values, nameof(FlowRecord.TradeExplain)) ?? string.Empty;
            Set(target, nameof(FlowRecord.Remark), comment);
            Set(target, nameof(FlowRecord.ProductBrief), comment);
        }
    }

    private static object PrepareIcbcPersonalDocument(PrintRenderContext context, object document)
    {
        if (!IsIcbcPersonalPrintContext(context)
            || !IcbcPrintDocumentAdapter.SupportsTemplate(context.Template.Name)
            || !string.IsNullOrWhiteSpace(context.Template.PdfData))
        {
            return document;
        }

        var rows = GetVendorPrintRecords(context).Select(source =>
        {
            var values = CreateIcbcPersonalPrintValues(context.Bank, source);
            values[nameof(FlowRecord.AreaNum)] = FlowPrintFieldValues.IcbcOperationArea(context);
            return (IReadOnlyDictionary<string, object?>)values;
        }).ToArray();
        return IcbcPrintDocumentAdapter.Prepare(document, context.Template.Name, rows);
    }

    private static object PrepareVendorPrintDocument(PrintRenderContext context, object document, object bankUser)
    {
        document = PrepareIcbcPersonalDocument(context, document);
        if (IsIcbcCorporatePrintContext(context))
        {
            var code = Convert.ToString(bankUser.GetType().GetProperty("StampCode")?.GetValue(bankUser), CultureInfo.InvariantCulture)
                ?? string.Empty;
            document = IcbcCorporatePrintDocumentAdapter.Prepare(document, CreateIcbcCorporatePageStampCodeFactory(context, code));
        }
        if (IsSpdbPersonalElectronicPrintContext(context) && context.Template.Name == "浦发个人电子版"
            && string.IsNullOrWhiteSpace(context.Template.PdfData))
        {
            document = SpdbPrintDocumentAdapter.Prepare(document, context.Bank, GetVendorPrintRecords(context));
        }
        return document;
    }

    private static Dictionary<string, object?> CreateIcbcPersonalPrintValues(Bank bank, FlowRecord source)
        => CreateFlowRecordPrintValues(bank, source);

    private static Dictionary<string, object?> CreateFlowRecordPrintValues(Bank bank, FlowRecord source)
        => FlowPrintFieldValues.Create(bank, source);

    private static string ResolveIcbcAccountNumber(
        PrintRenderContext context,
        IReadOnlyDictionary<string, object?> values)
    {
        return NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u8D26\u53F7", "\u5E10\u53F7", "\u8D26\u6237\u8D26\u53F7", "\u8D26\u6237\u53F7", "\u5BA2\u6237\u8D26\u53F7"),
            context.BankUser.AccountNo,
            GetValue(values, nameof(BankUser.AccountNo)),
            GetValue(values, "AccountNo"),
            GetValue(values, "Account"),
            GetValue(values, "BankAccount"),
            GetValue(values, "BankAccountNo")));
    }

    private static string ResolveIcbcCardNumber(
        PrintRenderContext context,
        IReadOnlyDictionary<string, object?> values)
    {
        return NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u5361\u53F7", "\u501F\u8BB0\u5361\u53F7", "\u6253\u5370\u5361\u53F7", "\u4E3B\u5361\u5361\u53F7"),
            context.BankUser.CardNo,
            GetValue(values, nameof(BankUser.CardNo)),
            GetValue(values, "CardNo"),
            GetValue(values, "CardNum"),
            GetValue(values, "BankCardNo")));
    }

    private static DateTime ResolveIcbcBankUserPrintTime(
        PrintRenderContext context,
        IReadOnlyDictionary<string, object?> values)
    {
        return ResolveBankUserDateTime(
                context,
                values,
                "\u6253\u5370\u65F6\u95F4",
                "\u6253\u5370\u65E5\u671F",
                "\u4EA4\u6613\u65E5\u671F",
                "\u4E0B\u5355\u65F6\u95F4",
                "\u5236\u8868\u65E5\u671F",
                "\u67E5\u8BE2\u65F6\u95F4")
            ?? DateTime.Now;
    }

    private static void SetIcbcPrintTimeAliases(object target, DateTime printTime)
    {
        var text = printTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        foreach (var propertyName in new[]
        {
            "PrintTime",
            "StampTime",
            "BillTime",
            "PrintDate",
            "PrintDateTime",
            "OrderTime",
            "OrderDate",
            "DownloadTime",
            "CreateTime"
        })
        {
            Set(target, propertyName, printTime);
        }

        foreach (var propertyName in new[]
        {
            "PrintTimeText",
            "StampTimeText",
            "BillTimeText",
            "PrintDateText",
            "OrderTimeText",
            "DownloadTimeText"
        })
        {
            Set(target, propertyName, text);
        }
    }

    private static void ApplyConfiguredBankUserPrintFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var printTime = ResolveBankUserPrintTime(context, values);
        if (printTime is { } resolvedPrintTime)
        {
            SetTargetValueIfBlank(target, "PrintTime", resolvedPrintTime);
            SetTargetValueIfBlank(target, "StampTime", resolvedPrintTime);
            SetTargetValueIfBlank(target, "BillTime", resolvedPrintTime);
        }

        var printBranch = ResolveBankUserPrintBranch(context, values);
        if (IsAgriculturalBankPersonalPaperTemplate(context))
        {
            printBranch = NormalizeAgriculturalPaperPrintBranch(printBranch);
        }

        if (!string.IsNullOrWhiteSpace(printBranch))
        {
            SetBankUserPrintBranchAliases(target, printBranch, includeOpenBranch: false);
        }

        var currency = NormalizeCurrency(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u5E01\u79CD", "\u8D27\u5E01", "\u5E01\u522B"),
            context.BankUser.Currency,
            GetValue(values, "Currency")));
        if (!string.IsNullOrWhiteSpace(currency))
        {
            Set(target, "Currency", currency);
        }

        ApplyBankUserFilterPrintFields(context, target, values);

        var verificationCode = FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u9A8C\u8BC1\u7801", "\u6821\u9A8C\u7801", "\u9A8C\u8BC1\u5217\u8868"),
            GetValue(values, "VerificationCode"));
        if (!string.IsNullOrWhiteSpace(verificationCode))
        {
            Set(target, "VerificationCode", verificationCode);
        }

    }

    private static void ApplyBocomCorporateBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var branchTitle = NormalizeSingleLinePrintText(FirstNotBlank(
            GetValue(values, "UserField_98AAFDC02E92"),
            context.BankUser.ExtraFields.TryGetValue("UserField_98AAFDC02E92", out var configuredBranchTitle)
                ? configuredBranchTitle
                : string.Empty,
            context.BankUser.OpenBranch));
        if (!string.IsNullOrWhiteSpace(branchTitle))
        {
            // The native BOCOM corporate electronic document prefixes its title
            // with BankUser.VoucherType (for example, "北京支行明细对账单").
            Set(target, "VoucherType", branchTitle);
        }

        var accountName = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.AccountName,
            GetBankUserColumnValue(context, values, "存款人名称", "单位名称", "户名", "账户名称"),
            GetValue(values, "Username")));
        if (!string.IsNullOrWhiteSpace(accountName))
        {
            Set(target, "Username", accountName);
            // The vendor BOCOM corporate electronic templates bind the header
            // labelled "户名" to BankUser.OperationArea rather than Username.
            Set(target, "OperationArea", accountName);
        }

        var branchName = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "支行名称", "开户机构", "开户行"),
            context.BankUser.OpenBranch,
            GetValue(values, "PrintBranch"),
            GetValue(values, "OpenBranch")));
        if (!string.IsNullOrWhiteSpace(branchName))
        {
            // The vendor BOCOM corporate templates bind "开户机构" to
            // BankUser.PrintBranch. Keep OpenBranch aligned for sibling templates.
            Set(target, "PrintBranch", branchName);
            Set(target, "OpenBranch", branchName);
        }

        var openingBalance = context.BankUser.OpeningBalance;
        if (openingBalance == 0)
        {
            openingBalance = ParseNullableDecimal(GetBankUserColumnValue(context, values, "期初余额")) ?? 0m;
        }

        Set(target, "InitialBalance", (double)openingBalance);
    }

    private static bool IsBocomCorporateElectronicPrintContext(PrintRenderContext context)
    {
        return (context.Bank.Name.Contains("交行对公", StringComparison.Ordinal)
                || context.BankUser.BankName.Contains("交行对公", StringComparison.Ordinal))
            && context.Template.Name.Contains("交行对公电子版", StringComparison.Ordinal);
    }

    private static bool IsBocomPersonalElectronicPrintContext(PrintRenderContext context)
    {
        return context.Bank.Type == BankTypes.Personal
            && string.Equals(context.Bank.Name, "交行", StringComparison.Ordinal)
            && (context.Template.Name.Contains("交行个人电子版", StringComparison.Ordinal)
                || context.Template.Name.Contains("交通个人电子版", StringComparison.Ordinal));
    }

    private static bool IsBocomPersonalPaperPrintContext(PrintRenderContext context)
    {
        return context.Bank.Type == BankTypes.Personal
            && string.Equals(context.Bank.Name, "交行", StringComparison.Ordinal)
            && context.Template.Name is "交通个人纸质版" or "交通个人纸质版2";
    }

    private static void ApplyBocomPersonalElectronicBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var idNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "证件号码", "证件号", "身份证号", "身份证"),
            context.BankUser.IdNumber,
            GetValue(values, "IdNum")));

        // The vendor BOCOM personal electronic template labels CardNum as
        // "ID Number", while its account/card header reads AccountNum.
        // Keep the account aliases untouched and override only the field used
        // by this one template's certificate-number label.
        Set(target, "IdNum", idNumber);
        Set(target, "IdNumber", idNumber);
        Set(target, "CardNum", idNumber);
        Set(target, "CardNo", idNumber);
    }

    private static void ApplyPingAnBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var listNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u6E05\u5355\u7F16\u53F7"),
            GetValue(values, "UserNum")));
        if (!string.IsNullOrWhiteSpace(listNumber))
        {
            // Ping An personal templates bind "\u6E05\u5355\u7F16\u53F7 / List Number"
            // to the vendor BankUser.VoucherType property.
            Set(target, "VoucherType", listNumber);
        }

        var accountNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.AccountNo,
            GetBankUserColumnValue(context, values, "\u8D26\u53F7", "\u5361\u53F7", "\u5361\u53F7/\u8D26\u53F7"),
            GetValue(values, "AccountNum"),
            GetValue(values, "Account"),
            GetValue(values, "CardNum")));
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            // Electronic template 4 places the account in a fixed-width QuestPDF cell.
            // Its vendor layout clips a 19-digit unbreakable word down to the last glyph.
            // Soft hyphens provide invisible wrap opportunities while preserving the number.
            var printableAccountNumber = IsPingAnPersonalElectronic4Template(context)
                ? InsertInvisiblePrintBreaks(accountNumber, 4)
                : accountNumber;
            Set(target, "AccountNum", printableAccountNumber);
            Set(target, "Account", printableAccountNumber);
            Set(target, "CardNum", printableAccountNumber);
        }

        var acceptBranch = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u53D7\u7406\u884C", "\u53D7\u7406\u7F51\u70B9", "\u64CD\u4F5C\u7F51\u70B9"),
            GetValue(values, "AcceptBranch"),
            GetValue(values, "PrintBranch")));
        if (!string.IsNullOrWhiteSpace(acceptBranch))
        {
            Set(target, "AcceptBranch", acceptBranch);
        }
    }

    private static bool IsPingAnPersonalElectronic4Template(PrintRenderContext context)
    {
        return IsPingAnPrintContext(context)
            && context.Template.Name.Contains("\u5E73\u5B89\u4E2A\u4EBA\u7535\u5B50\u72484", StringComparison.Ordinal);
    }

    private static string InsertInvisiblePrintBreaks(string value, int groupSize)
    {
        if (string.IsNullOrEmpty(value) || groupSize <= 0 || value.Length <= groupSize)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + (value.Length / groupSize));
        for (var index = 0; index < value.Length; index++)
        {
            if (index > 0 && index % groupSize == 0)
            {
                builder.Append('\u00AD');
            }

            builder.Append(value[index]);
        }

        return builder.ToString();
    }

    private static void ApplyEverbrightPersonalElectronicBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var cashCheck = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u949E\u6C47\u6807\u5FD7", "\u949E\u6C47"),
            GetValue(values, "CashCheck")));
        if (!string.IsNullOrWhiteSpace(cashCheck))
        {
            Set(target, "CashCheck", cashCheck);
        }
    }

    private static void ApplyMinshengBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var printOperator = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u6D3B\u671F\u4E00\u672C\u901A"),
            GetValue(values, "UserField_4E9C8544738C")));
        if (!string.IsNullOrWhiteSpace(printOperator))
        {
            // Minsheng stores the value shown as "\u6253\u5370\u67DC\u5458" in the
            // local user column named "\u6D3B\u671F\u4E00\u672C\u901A". Vendor templates
            // bind that output to BankUser.PassbookNum.
            Set(target, "PassbookNum", printOperator);
        }

        var cashExchange = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u949E\u6C47\u6807\u5FD7", "\u949E\u6C47"),
            GetValue(values, "CashCheck"),
            GetValue(values, "CashExchange")));
        if (string.IsNullOrWhiteSpace(cashExchange))
        {
            return;
        }

        // Minsheng's electronic templates use the vendor BankUser cash/exchange
        // property. The generic bridge only populated currency, leaving this header
        // blank even though the local BankUser column contained "\u949E".
        Set(target, "CashCheck", cashExchange);
        Set(target, "CashExchange", cashExchange);
    }

    private static void ApplyMinshengCorporatePrintFooterFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        if (!context.Bank.Name.Contains("\u5BF9\u516C", StringComparison.Ordinal))
        {
            return;
        }

        var printChannel = NormalizeSingleLinePrintText(
            GetBankUserColumnValue(context, values, "\u6253\u5370\u6E20\u9053"));
        if (!string.IsNullOrWhiteSpace(printChannel))
        {
            Set(target, "DepositMethod", printChannel);
        }

        var printOperator = NormalizeSingleLinePrintText(
            GetBankUserColumnValue(context, values, "\u6253\u5370\u67DC\u5458"));
        if (!string.IsNullOrWhiteSpace(printOperator))
        {
            Set(target, "Operator", printOperator);
            Set(target, "OperatorNum", printOperator);
            Set(target, "PassbookNum", printOperator);
        }

        if (ResolveBankUserPrintTime(context, values) is { } printTime)
        {
            Set(target, "PrintTime", printTime);
            Set(target, "PrintDate", printTime);
            Set(target, "PrintDateTime", printTime);
        }

    }

    private static void ApplyIndustrialBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var englishName = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "姓名英文", "英文姓名", "客户英文名"),
            GetValue(values, "UsernameEn")));
        if (!string.IsNullOrWhiteSpace(englishName))
        {
            Set(target, "UsernameEn", englishName);
        }

        var tellerSerial = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "柜员流水号", "柜员流水", "打印流水号"),
            GetValue(values, "UserField_864A3ADB322C"),
            GetValue(values, "柜员流水号"),
            GetValue(values, "UserNum")));
        if (!string.IsNullOrWhiteSpace(tellerSerial))
        {
            // Industrial Bank's watermark formatter reads Operator as its
            // leading text and combines it with PrintTime. The genuine runtime
            // stores the bank title and teller serial together in that field.
            Set(target, "UserNum", tellerSerial);
            Set(target, "Operator", $"兴业银行 {tellerSerial}");
            Set(target, "VerificationCode", tellerSerial);
        }

        var institutionNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "机构号", "机构编号", "开户机构号"),
            GetValue(values, "UserField_95DC96719D7A"),
            GetValue(values, "机构号"),
            GetValue(values, "OpenBranchNum")));
        if (!string.IsNullOrWhiteSpace(institutionNumber))
        {
            Set(target, "OpenBranchNum", institutionNumber);
        }

        var printTime = ResolveBankUserPrintTime(context, values);
        if (printTime is not { } resolvedPrintTime)
        {
            return;
        }

        Set(target, "PrintTime", resolvedPrintTime);
        Set(target, "StampTime", resolvedPrintTime);
        Set(target, "BillTime", resolvedPrintTime);
    }

    private static void ApplySpdbPersonalElectronicBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var englishName = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u59D3\u540D\u62FC\u97F3", "\u59D3\u540D\u82F1\u6587", "\u5BA2\u6237\u82F1\u6587\u540D"),
            GetValue(values, "UsernameEn")));
        if (!string.IsNullOrWhiteSpace(englishName))
        {
            Set(target, "UsernameEn", englishName);
            Set(target, "NameEn", englishName);
            // The vendor SPDB personal electronic template binds its "Name"
            // header to CardLevel instead of UsernameEn.
            Set(target, "CardLevel", englishName);
        }

        var cashExchange = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u949E\u6C47\u6807\u5FD7", "\u949E\u6C47"),
            GetValue(values, "CashCheck"),
            GetValue(values, "CashExchange")));
        if (!string.IsNullOrWhiteSpace(cashExchange))
        {
            Set(target, "CashCheck", cashExchange);
            Set(target, "CashExchange", cashExchange);
        }

        // The vendor SPDB stamp layer renders its date from PrintTime (not EndTime).
        // A bank statement uses its query end date as the electronic-seal date.
        Set(target, "PrintTime", context.BankUser.EndDate);
        Set(target, "StampTime", context.BankUser.EndDate);

    }

    private static void ApplyCiticPersonalBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var incomeExpenseType = NormalizeSingleLinePrintText(
            GetBankUserColumnValue(context, values, "\u6536\u652F\u7C7B\u578B"));
        if (!string.IsNullOrWhiteSpace(incomeExpenseType))
        {
            // CITIC personal templates label this value as "\u6536\u652F\u7C7B\u578B" but bind it to
            // FilterByIncome. Keep FindType aligned for the sibling templates.
            Set(target, "FilterByIncome", incomeExpenseType);
            Set(target, "FindType", incomeExpenseType);
        }

        var productName = NormalizeSingleLinePrintText(
            GetBankUserColumnValue(context, values, "\u4EA7\u54C1\u540D\u79F0"));
        if (!string.IsNullOrWhiteSpace(productName))
        {
            // The paper template labels this value as "\u5B50\u4EA7\u54C1\u540D\u79F0" but reads VoucherType.
            if (context.Template.Name.Contains("\u7EB8\u8D28\u7248", StringComparison.Ordinal))
            {
                Set(target, "VoucherType", productName);
            }
            Set(target, "ProductSubType", productName);
            Set(target, "ProductType", productName);
        }

        // Prefer the concrete BankUser.Currency value. Older local records may still
        // carry a stale extra-field value named "\u5E01\u79CD" (commonly "\u5168\u90E8"), which
        // must not override the value currently shown in the user editor.
        var currency = NormalizeCurrency(NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.Currency,
            GetValue(values, nameof(BankUser.Currency)),
            GetValue(values, "Currency"),
            GetBankUserColumnValue(context, values, "\u5E01\u79CD"))));
        if (!string.IsNullOrWhiteSpace(currency))
        {
            // Different CITIC personal layouts use different currency aliases.
            Set(target, "FilterByCurrency", currency);
            Set(target, "CurrencyNum", currency);
            Set(target, "Currency", currency);
        }

        var amountRange = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u5907\u6CE8"),
            context.BankUser.Remark,
            GetValue(values, "Remark")));
        Set(target, "Remark", string.IsNullOrWhiteSpace(amountRange) ? "\u5168\u90E8" : amountRange);
    }

    private static void ApplyBankUserFilterPrintFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var incomeExpenseFilter = GetBankUserColumnValue(context, values, "按收支筛选", "收支筛选");
        SetBankUserPrintFieldAliases(
            context,
            target,
            incomeExpenseFilter,
            new[] { "按收支筛选", "收支筛选" },
            // caiwu_core.entity.BankUser uses this concrete property in the BOC templates.
            "FilterByIncome",
            "IncomeExpenseFilter",
            "IncomeFilter",
            "InOutFilter");

        var currencyFilter = GetBankUserColumnValue(context, values, "按货币筛选", "按币种筛选", "币种筛选");
        SetBankUserPrintFieldAliases(
            context,
            target,
            currencyFilter,
            new[] { "按货币筛选", "按币种筛选", "币种筛选" },
            // caiwu_core.entity.BankUser uses this concrete property in the BOC templates.
            "FilterByCurrency",
            "FindType",
            "CurrencyFilter",
            "CurrencyTypeFilter");
    }

    private static void SetBankUserPrintFieldAliases(
        PrintRenderContext context,
        object target,
        string value,
        IReadOnlyCollection<string> columnNames,
        params string[] aliases)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        foreach (var fieldName in columnNames.Concat(aliases))
        {
            SetPrintFieldAlias(target, fieldName, value);
        }

        foreach (var column in context.Bank.Columns.Where(column =>
                     columnNames.Any(name =>
                         string.Equals(column.Name, name, StringComparison.Ordinal)
                         || string.Equals(column.Field, name, StringComparison.Ordinal))))
        {
            if (!string.IsNullOrWhiteSpace(column.Name))
            {
                SetPrintFieldAlias(target, column.Name!, value);
            }

            if (!string.IsNullOrWhiteSpace(column.Field))
            {
                SetPrintFieldAlias(target, column.Field!, value);
            }
        }
    }

    private static void ApplyAgriculturalBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        if (IsAgriculturalBankPersonalPaperTemplate(context))
        {
            return;
        }

        var receiptNum = ResolveAgriculturalElectronicReceiptNumber(context, values);

        Set(target, "ReceiptNum", receiptNum);
        Set(target, "VoucherType", receiptNum);
        if (!IsAgriculturalBankPersonalPaperTemplate(context))
        {
            Set(target, "UserNum", receiptNum);
            Set(target, "CustomerNo", receiptNum);
            Set(target, "PrintNo", receiptNum);
        }
    }

    private static void ApplyAgriculturalElectronicReceiptNumber(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        if (!IsAgriculturalBank(context.Bank) || IsAgriculturalBankPersonalPaperTemplate(context))
        {
            return;
        }

        var receiptNum = ResolveAgriculturalElectronicReceiptNumber(context, values);
        Set(target, "ReceiptNum", receiptNum);
        Set(target, "VoucherType", receiptNum);
        Set(target, "UserNum", receiptNum);
        Set(target, "CustomerNo", receiptNum);
        Set(target, "PrintNo", receiptNum);
    }

    private static string ResolveAgriculturalElectronicReceiptNumber(
        PrintRenderContext context,
        IReadOnlyDictionary<string, object?> values)
    {
        var receiptNum = FirstUsableAgriculturalReceiptNumber(
            GetBankUserColumnValue(context, values, "\u6D41\u6C34\u53F7", "\u7535\u5B50\u6D41\u6C34\u53F7", "\u4EA4\u6613\u6D41\u6C34\u53F7"),
            GetValue(values, "ReceiptNum"),
            GetValue(values, "UserNum"));
        if (!string.IsNullOrWhiteSpace(receiptNum))
        {
            return receiptNum;
        }

        var seedTime = ResolveBankUserPrintTime(context, values) ?? DateTime.Now;
        return CreateTimestampRandomNumber(seedTime, 6);
    }

    private static string FirstUsableAgriculturalReceiptNumber(params string?[] values)
    {
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value) || IsAgriculturalReceiptPlaceholder(value))
            {
                continue;
            }

            return value.Trim();
        }

        return string.Empty;
    }

    private static bool IsAgriculturalReceiptPlaceholder(string value)
    {
        var text = value.Trim();
        foreach (var prefix in new[] { "\u6D41\u6C34\u53F7", "\u7535\u5B50\u6D41\u6C34\u53F7", "\u4EA4\u6613\u6D41\u6C34\u53F7" })
        {
            if (!text.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var suffix = text[prefix.Length..].Trim(' ', '\t', ':', '\uFF1A', '-', '_');
            return suffix.Length == 0 || suffix.All(char.IsDigit);
        }

        return false;
    }

    private static void ApplyAgriculturalPersonalPaperBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        if (ResolveBankUserPrintTime(context, values) is { } printTime)
        {
            Set(target, "PrintTime", printTime);
            Set(target, "StampTime", printTime);
        }

        var printBranch = NormalizeAgriculturalPaperPrintBranch(ResolveBankUserPrintBranch(context, values));
        if (!string.IsNullOrWhiteSpace(printBranch))
        {
            SetBankUserPrintBranchAliases(target, printBranch, includeOpenBranch: true);
        }
    }

    private static void ApplyPostalBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var printTime = ResolveBankUserPrintTime(context, values) ?? DateTime.Now;
        Set(target, "PrintTime", printTime);
        Set(target, "StampTime", printTime);

        var openBranchName = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(
                context,
                values,
                "开户机构名称",
                "开户行名称",
                "开户网点名称",
                "开户机构",
                "开户行"),
            context.BankUser.OpenBranch,
            GetValue(values, "OpenBranch"),
            ResolveBankUserPrintBranch(context, values)));
        if (!string.IsNullOrWhiteSpace(openBranchName))
        {
            SetBankUserPrintBranchAliases(target, openBranchName, includeOpenBranch: true);

            // Several vendor postal "new" electronic templates label this value
            // as the opening-bank name but bind it to BankUser.OpenBranchNum.
            // Keep the compatibility assignment postal-only so real institution
            // number fields used by other banks retain their original meaning.
            SetVendorStringNotNull(target, "OpenBranchNum", openBranchName);
        }

        var currency = ResolvePostalCurrencyFromRecords(context);
        if (!string.IsNullOrWhiteSpace(currency))
        {
            Set(target, "Currency", currency);
            Set(target, "CurrencyNum", currency);
        }

        var stampSerial = FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u5370\u7AE0\u6D41\u6C34", "\u5370\u7AE0\u6D41\u6C34\u53F7"),
            GetValue(values, "ReceiptNum"));
        if (string.IsNullOrWhiteSpace(stampSerial))
        {
            stampSerial = CreateTimestampRandomNumber(printTime, 14);
        }

        Set(target, "ReceiptNum", stampSerial);
    }

    private static string ResolvePostalCurrencyFromRecords(PrintRenderContext context)
    {
        foreach (var record in context.Records)
        {
            var values = CreateValueMap(record);
            ApplyFlowRecordColumnAliases(context.Bank, record, values);
            var currency = FirstNotBlank(
                record.TradeCurrency,
                GetValue(values, nameof(FlowRecord.TradeCurrency)),
                GetFlowExtraFieldValue(context.Bank, record, values, "\u4EA4\u6613\u5E01\u79CD"),
                record.Currency,
                GetValue(values, nameof(FlowRecord.Currency)));
            if (!string.IsNullOrWhiteSpace(currency))
            {
                return NormalizeCurrency(currency);
            }
        }

        return string.Empty;
    }

    private static void ApplyChinaMerchantsBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var applyTime = ResolveBankUserDateTime(
            context,
            values,
            "\u7533\u8BF7\u65F6\u95F4",
            "\u7533\u8BF7\u65E5\u671F",
            "\u6253\u5370\u65F6\u95F4",
            "\u6253\u5370\u65E5\u671F");
        if (applyTime is { } resolvedApplyTime)
        {
            Set(target, "ApplyTime", resolvedApplyTime);
            Set(target, "PrintTime", resolvedApplyTime);
        }
    }

    private static void ApplyHuaxiaPersonalElectronicBankUserFields(
        PrintRenderContext context,
        object target,
        IReadOnlyDictionary<string, object?> values)
    {
        var accountNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.AccountNo,
            GetBankUserColumnValue(context, values, "\u8D26\u53F7", "\u5E10\u53F7", "\u8D26\u6237\u8D26\u53F7"),
            GetValue(values, nameof(BankUser.AccountNo)),
            GetValue(values, "AccountNum"),
            GetValue(values, "Account"),
            GetValue(values, "AccountNo"),
            GetValue(values, "BankAccountNo")));
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            Set(target, "AccountNum", accountNumber);
            Set(target, "Account", accountNumber);
            Set(target, "AccountNo", accountNumber);
            Set(target, "BankAccount", accountNumber);
            Set(target, "BankAccountNo", accountNumber);
        }

        var cardNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            context.BankUser.CardNo,
            GetBankUserColumnValue(context, values, "\u5361\u53F7", "\u6253\u5370\u5361\u53F7"),
            GetValue(values, nameof(BankUser.CardNo)),
            GetValue(values, "CardNum"),
            GetValue(values, "CardNo"),
            GetValue(values, "Card"),
            GetValue(values, "BankCardNo")));
        if (!string.IsNullOrWhiteSpace(cardNumber))
        {
            Set(target, "CardNum", cardNumber);
            Set(target, "CardNo", cardNumber);
            Set(target, "Card", cardNumber);
            Set(target, "BankCardNo", cardNumber);
        }

        var transactionCode = NormalizeSingleLinePrintText(FirstNotBlank(
            GetBankUserColumnValue(context, values, "\u6D41\u6C34\u7F16\u7801", "\u6D41\u6C34\u53F7"),
            GetValue(values, "\u6D41\u6C34\u7F16\u7801"),
            GetValue(values, "\u6D41\u6C34\u53F7"),
            GetValue(values, "TransactionCode"),
            GetValue(values, "TradeCode"),
            GetValue(values, "SerialNum"),
            GetValue(values, "SequenceNum"),
            GetValue(values, "FlowCode"),
            GetValue(values, "FlowNo"),
            GetValue(values, "UserNum"),
            GetValue(values, "CustomerNo"),
            GetValue(values, "PrintNo"),
            context.BankUser.UserCode));
        if (!string.IsNullOrWhiteSpace(transactionCode))
        {
            Set(target, "TransactionCode", transactionCode);
            Set(target, "TradeCode", transactionCode);
            Set(target, "SerialNum", transactionCode);
            Set(target, "SequenceNum", transactionCode);
            Set(target, "FlowCode", transactionCode);
            Set(target, "FlowNo", transactionCode);
            Set(target, "UserNum", transactionCode);
            Set(target, "Operator", transactionCode);
            Set(target, "CustomerNo", transactionCode);
            Set(target, "PrintNo", transactionCode);
            Set(target, "ReceiptNum", transactionCode);
            Set(target, "VoucherType", transactionCode);
        }

        var printTime = ResolveBankUserDateTime(
            context,
            values,
            "\u67E5\u8BE2\u65F6\u95F4",
            "\u6253\u5370\u65F6\u95F4",
            "\u6253\u5370\u65E5\u671F");
        if (printTime is { } resolvedPrintTime)
        {
            Set(target, "PrintTime", resolvedPrintTime);
            Set(target, "StampTime", resolvedPrintTime);
            Set(target, "BillTime", resolvedPrintTime);
            Set(target, "PrintDate", resolvedPrintTime);
            Set(target, "QueryTime", resolvedPrintTime);
            Set(target, "InquiryTime", resolvedPrintTime);

            var text = resolvedPrintTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            Set(target, "PrintTimeText", text);
            Set(target, "StampTimeText", text);
            Set(target, "BillTimeText", text);
            Set(target, "PrintDateText", text);
            Set(target, "QueryTimeText", text);
            Set(target, "InquiryTimeText", text);
        }
    }

    private static DateTime? ResolveBankUserPrintTime(PrintRenderContext context, IReadOnlyDictionary<string, object?> values)
    {
        return ResolveBankUserDateTime(
            context,
            values,
            "\u6253\u5370\u65F6\u95F4",
            "\u6253\u5370\u65E5\u671F",
            "\u5236\u8868\u65E5\u671F",
            "\u67E5\u8BE2\u65F6\u95F4");
    }

    private static DateTime? ResolveBankUserDateTime(
        PrintRenderContext context,
        IReadOnlyDictionary<string, object?> values,
        params string[] columnNames)
    {
        foreach (var columnName in columnNames)
        {
            var column = context.Bank.Columns.FirstOrDefault(item => string.Equals(item.Name, columnName, StringComparison.Ordinal));
            if (column is null || string.IsNullOrWhiteSpace(column.Field))
            {
                continue;
            }

            var field = NormalizeFieldName(column.Field);
            if (values.TryGetValue(field, out var value) && TryConvertDateTime(value, out var dateTime))
            {
                return dateTime;
            }

            if ((context.BankUser.ExtraFields.TryGetValue(column.Field, out var extraValue)
                    || context.BankUser.ExtraFields.TryGetValue(field, out extraValue))
                && TryConvertDateTime(extraValue, out dateTime))
            {
                return dateTime;
            }
        }

        return null;
    }

    private static bool TryConvertDateTime(object? value, out DateTime dateTime)
    {
        if (value is DateTime typedDateTime)
        {
            dateTime = typedDateTime;
            return true;
        }

        return TryParseDateTime(Convert.ToString(value, CultureInfo.CurrentCulture), out dateTime);
    }

    private static void SetBankUserPrintBranchAliases(object target, string printBranch, bool includeOpenBranch)
    {
        Set(target, "PrintBranch", printBranch);
        Set(target, "PrintAgency", printBranch);
        Set(target, "PrintOrg", printBranch);
        Set(target, "PrintInstitution", printBranch);
        Set(target, "PrintNet", printBranch);
        Set(target, "PrintNetwork", printBranch);

        if (includeOpenBranch)
        {
            Set(target, "OpenBranch", printBranch);
        }
    }

    private static string CreateTimestampRandomNumber(DateTime time, int randomDigits)
    {
        return time.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + CreateRandomDigits(randomDigits);
    }

    private static string CreateRandomDigits(int count)
    {
        if (count <= 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(count);
        for (var index = 0; index < count; index++)
        {
            builder.Append(RandomNumberGenerator.GetInt32(0, 10).ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static void ApplyTemplateSpecificBankUserFieldsFromVendorRecords(
        PrintRenderContext context,
        object target,
        IEnumerable? vendorRecords)
    {
        if (IsIcbcPrintContext(context))
        {
            SetVendorStringNotNull(target, "OperationArea", FlowPrintFieldValues.IcbcOperationArea(context));
        }
    }

    private static string ResolveBankUserPrintBranch(PrintRenderContext context, IReadOnlyDictionary<string, object?> values)
    {
        var configured = GetBankUserColumnValue(
            context,
            values,
            "\u6253\u5370\u673A\u6784",
            "\u6253\u5370\u7F51\u70B9",
            "\u64CD\u4F5C\u7F51\u70B9",
            "\u53D7\u7406\u884C",
            "\u673A\u6784\u53F7",
            "\u7F51\u70B9\u53F7");

        return FirstNotBlank(
            configured,
            GetValue(values, "PrintAgency"),
            GetValue(values, "PrintOrg"),
            GetValue(values, "PrintInstitution"),
            GetValue(values, "PrintBranch"),
            GetValue(values, "PrintNet"),
            GetValue(values, "PrintNetwork"),
            GetValue(values, "OpenBranch"));
    }

    private static string ResolveVendorOpenBranch(PrintRenderContext context, IReadOnlyDictionary<string, object?> values)
    {
        var openBranch = FirstNotBlank(context.BankUser.OpenBranch, GetValue(values, "OpenBranch"));
        return IsAgriculturalBankPersonalPaperTemplate(context)
            ? NormalizeAgriculturalPaperPrintBranch(openBranch)
            : openBranch;
    }

    private static string NormalizeAgriculturalPaperStampCode(string? value)
    {
        var text = NormalizeSingleLinePrintText(value ?? string.Empty);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        return LimitSingleLinePrintText(text, 16);
    }

    private static string NormalizeAgriculturalPaperStampBranch(string? value)
    {
        var text = NormalizeSingleLinePrintText(value ?? string.Empty);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        return LimitSingleLinePrintText(text, 16);
    }

    private static string NormalizeAgriculturalPaperPrintBranch(string? value)
    {
        var text = NormalizeSingleLinePrintText(value ?? string.Empty);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        text = CompactAgriculturalPaperBranchName(text);
        if (text.All(char.IsDigit))
        {
            return text;
        }

        return LimitSingleLinePrintText(text, 4);
    }

    private static string CompactAgriculturalPaperBranchName(string value)
    {
        var text = NormalizeSingleLinePrintText(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        if (text.StartsWith("\u4E2D\u56FD\u519C\u4E1A\u94F6\u884C\u80A1\u4EFD\u6709\u9650\u516C\u53F8", StringComparison.Ordinal))
        {
            text = "\u519C\u884C" + text["\u4E2D\u56FD\u519C\u4E1A\u94F6\u884C\u80A1\u4EFD\u6709\u9650\u516C\u53F8".Length..];
        }
        else if (text.StartsWith("\u4E2D\u56FD\u519C\u4E1A\u94F6\u884C", StringComparison.Ordinal))
        {
            text = "\u519C\u884C" + text["\u4E2D\u56FD\u519C\u4E1A\u94F6\u884C".Length..];
        }
        else if (text.StartsWith("\u519C\u4E1A\u94F6\u884C", StringComparison.Ordinal))
        {
            text = "\u519C\u884C" + text["\u519C\u4E1A\u94F6\u884C".Length..];
        }

        if (text.Length > 4 && text.EndsWith("\u652F\u884C", StringComparison.Ordinal))
        {
            text = text[..^2];
        }
        else if (text.Length > 4 && text.EndsWith("\u8425\u4E1A\u90E8", StringComparison.Ordinal))
        {
            text = text[..^3];
        }

        return text;
    }

    private static void ApplyFlowRecordColumnAliases(Bank bank, FlowRecord source, Dictionary<string, object?> values)
    {
        if (source.ExtraFields.Count == 0 || bank.FlowColumns.Count == 0)
        {
            return;
        }

        var flowColumnIndex = 0;
        foreach (var column in bank.FlowColumns)
        {
            var columnName = column.Name ?? string.Empty;
            if (string.Equals(columnName, "ID", StringComparison.Ordinal)
                || string.Equals(column.Field, nameof(FlowRecord.Index), StringComparison.Ordinal))
            {
                continue;
            }

            var (field, _) = ExcelColumnFieldResolver.ResolveFlowRecordField(bank.Name, columnName);
            if (string.IsNullOrWhiteSpace(field) || IsValuePresent(values, field))
            {
                flowColumnIndex++;
                continue;
            }

            var legacyKey = CreateLegacyFlowRecordExtraFieldPath(bank.Name, columnName, flowColumnIndex);
            if (TryGetExtraFieldValue(source, legacyKey, out var value))
            {
                values[field] = value;
            }

            flowColumnIndex++;
        }
    }

    private static void ApplyPrintFieldFallbacks(Bank bank, FlowRecord source, Dictionary<string, object?> values)
    {
        if (IsBankOfChina(bank))
        {
            // The Bank of China runtime templates bind the branch-name column to
            // NetNum or BranchNum, while PDF imports retain the source column in
            // TradePlace. Keep the aliases in sync without borrowing counterparty data.
            var branchName = FirstNotBlank(
                source.TradePlace,
                GetValue(values, nameof(FlowRecord.TradePlace)),
                GetFlowExtraFieldValue(bank, source, values, "\u7F51\u70B9\u540D\u79F0", "\u4EA4\u6613\u7F51\u70B9", "\u4EA4\u6613\u5730\u70B9", "\u4EA4\u6613\u573A\u6240"));
            SetValueIfBlank(values, nameof(FlowRecord.TradePlace), branchName);
            SetValueIfBlank(values, nameof(FlowRecord.NetNum), branchName);
            SetValueIfBlank(values, nameof(FlowRecord.BranchNum), branchName);
            return;
        }

        if (!bank.Name.Contains("\u5EFA\u884C", StringComparison.Ordinal)
            && !bank.Name.Contains("\u5EFA\u8BBE", StringComparison.Ordinal))
        {
            return;
        }

        if (bank.Type == BankTypes.Personal)
        {
            // CCB personal templates bind their location/comment column to different
            // vendor properties, but its sole source is the local
            // "Merchant outlet number and name" column (TradePlace). An empty source
            // cell must remain empty; never borrow summary or counterparty text.
            var merchantBranch = FirstNotBlank(
                source.TradePlace,
                GetFlowExtraFieldValue(bank, source, values, "\u5546\u6237\u7F51\u70B9\u53F7\u53CA\u540D\u79F0"));
            values[nameof(FlowRecord.TradePlace)] = merchantBranch;
            values[nameof(FlowRecord.NetNum)] = merchantBranch;
            values[nameof(FlowRecord.Remark)] = merchantBranch;
            return;
        }

        var importedTradePlace = FirstNotBlank(
            GetValue(values, nameof(FlowRecord.TradePlace)),
            GetValue(values, nameof(FlowRecord.NetNum)),
            GetFlowExtraFieldValue(bank, source, values, "\u5546\u6237\u7F51\u70B9\u53F7\u53CA\u540D\u79F0", "\u5546\u6237\u7F51\u70B9\u53F7\u53CA\u540D", "\u4EA4\u6613\u5730\u70B9", "\u4EA4\u6613\u573A\u6240", "\u7F51\u70B9\u540D\u79F0", "\u4EA4\u6613\u7F51\u70B9", "\u5730\u70B9"));
        // A CCB PDF has an explicit "交易地点/附言" column. For document imports an
        // empty source cell must remain empty; borrowing the summary made interest rows
        // render "利息存入" in both the summary and location columns.
        var tradePlace = importedTradePlace;
        SetValueIfBlank(values, nameof(FlowRecord.TradePlace), tradePlace);
        SetValueIfBlank(values, nameof(FlowRecord.NetNum), tradePlace);

        var importedRemark = FirstNotBlank(
            GetValue(values, nameof(FlowRecord.Remark)),
            GetFlowExtraFieldValue(bank, source, values, "\u9644\u8A00", "\u8F6C\u8D26\u9644\u8A00", "\u5907\u6CE8", "\u7559\u8A00", "\u56DE\u5355\u4E2A\u6027\u4FE1\u606F", "\u7528\u9014", "\u4EA4\u6613\u7528\u9014"));
        var remark = importedRemark;
        SetValueIfBlank(values, nameof(FlowRecord.Remark), remark);
    }

    private static void ApplyResolvedFlowTextFields(
        object target,
        PrintRenderContext context,
        Bank bank,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values)
    {
        var productName = GetValue(values, nameof(FlowRecord.ProductName)) ?? string.Empty;
        var productBrief = GetValue(values, nameof(FlowRecord.ProductBrief)) ?? string.Empty;
        var productType = GetValue(values, nameof(FlowRecord.ProductType)) ?? string.Empty;
        var tradeExplain = GetValue(values, nameof(FlowRecord.TradeExplain)) ?? string.Empty;
        var tradeChannel = GetValue(values, nameof(FlowRecord.TradeChannel)) ?? string.Empty;
        var tradeChannelEn = GetValue(values, nameof(FlowRecord.TradeChannelEn)) ?? string.Empty;
        var tradeCode = GetValue(values, nameof(FlowRecord.TradeCode)) ?? string.Empty;
        var cashCheck = GetValue(values, nameof(FlowRecord.CashCheck)) ?? string.Empty;
        var usage = GetValue(values, nameof(FlowRecord.Usage)) ?? string.Empty;
        var merchantName = GetValue(values, nameof(FlowRecord.MerchantName)) ?? string.Empty;
        var currency = GetValue(values, nameof(FlowRecord.Currency)) ?? string.Empty;
        var tradeCurrency = FirstNotBlank(
            source.TradeCurrency,
            GetValue(values, nameof(FlowRecord.TradeCurrency)),
            GetFlowExtraFieldValue(bank, source, values, "\u4EA4\u6613\u5E01\u79CD"));
        var branchNum = GetValue(values, nameof(FlowRecord.BranchNum)) ?? string.Empty;
        var netNum = GetValue(values, nameof(FlowRecord.NetNum)) ?? string.Empty;
        var areaNum = GetValue(values, nameof(FlowRecord.AreaNum)) ?? string.Empty;
        var tradePlace = GetValue(values, nameof(FlowRecord.TradePlace)) ?? string.Empty;
        var remark = GetValue(values, nameof(FlowRecord.Remark)) ?? string.Empty;

        if ((bank.Name.Contains("\u5EFA\u884C", StringComparison.Ordinal)
                || bank.Name.Contains("\u5EFA\u8BBE", StringComparison.Ordinal))
            && bank.Type == BankTypes.Personal)
        {
            // Vendor CCB personal layouts variously read TradePlace, NetNum or Remark
            // for the location/comment column. Bridge the same local field to all
            // three properties without any fallback.
            var merchantBranch = FirstNotBlank(
                source.TradePlace,
                GetFlowExtraFieldValue(bank, source, values, "\u5546\u6237\u7F51\u70B9\u53F7\u53CA\u540D\u79F0"));
            tradePlace = merchantBranch;
            netNum = merchantBranch;
            remark = merchantBranch;
        }
        else if (bank.Name.Contains("\u5EFA\u884C", StringComparison.Ordinal)
            || bank.Name.Contains("\u5EFA\u8BBE", StringComparison.Ordinal))
        {
            netNum = FirstNotBlank(netNum, tradePlace);
            if (bank.Type == BankTypes.Corporate && context.Template.Name is
                "建行对公纸质版4" or "建行对公纸质版5" or "建行对公纸质版6" or
                "建行对公纸质版8" or "建行对公纸质版9" or "建行对公纸质版12" or
                "建行纸质版红章" or "建行纸质版红章2" or "建行纸质版红章3" or "建行纸质版红章4")
            {
                // 这些原生模板的“备注”读取 TradeExplain，只映射明细中独立的备注。
                tradeExplain = remark;
            }
        }

        if (IsIcbcBank(bank) && !IsIcbcPersonalPrintContext(context))
        {
            // 对公摘要已绑定 ProductBrief，不能套用个人模板的“注释”映射。
            areaNum = FlowPrintFieldValues.IcbcOperationArea(context);
            if (IsIcbcCorporatePrintContext(context))
            {
                // Native corporate templates label ProductCode as 业务产品种类.
                // Read the actual detail-column binding, including explicit blanks.
                var businessType = FlowPrintFieldValues.ReadColumn(bank, source, "业务产品种类")
                    ?? FlowPrintFieldValues.ReadColumn(bank, source, "产品业务种类")
                    ?? productName;
                Set(target, nameof(FlowRecord.ProductCode), Convert.ToString(businessType, CultureInfo.CurrentCulture) ?? string.Empty);
            }
        }

        if (bank.Type == BankTypes.Personal && bank.Name.Contains("民生", StringComparison.Ordinal))
        {
            // 原生“交易机构”读取 BranchNum，明细列表的同名列绑定 NetNum。
            branchNum = netNum;
        }

        if (IsIndustrialBank(bank))
        {
            if (bank.Type == BankTypes.Personal)
            {
                // 原生“摘要”读取 ProductType，对应本地“交易种类”ProductName。
                productBrief = productName;
                productType = productName;
                if (string.Equals(context.Template.Name, "兴业个人拖拽版3", StringComparison.Ordinal))
                {
                    // 该模板的“交易地点”单元格实际绑定 Usage。只桥接实际
                    // TradePlace（包括空值），禁止借用交易用途兜底显示。
                    usage = tradePlace;
                }
            }
            // 电子版 9/10/14 的“交易地点”按旧版规则打印实际交易渠道，
            // 保留 TradeChannel（包括空值），不能被独立地点字段覆盖。
        }

        if (IsBocomPersonalElectronicPrintContext(context)
            || IsBocomPersonalPaperPrintContext(context))
        {
            // BOCOM personal templates render their transaction-type/method column
            // from ProductType, whereas the local detail grid stores its value in
            // ProductName. Do not substitute a fallback field: an empty local
            // transaction type must remain empty in the printed statement.
            productType = productName;
        }

        if (IsPingAnBank(bank))
        {
            // 原生“交易地点”读取 NetNum，对应明细“交易网点”TradePlace。
            netNum = tradePlace;
            // 原生摘要列读取 ProductName；本地摘要明确绑定 ProductBrief。
            productName = productBrief;
        }

        if (IsPostalBank(bank))
        {
            // The vendor postal QuestPDF template calls Currency.EndsWith(...)
            // without a null check. Generated interest/tax rows may not carry a
            // row-level currency, so fall back to the account currency and keep
            // the normalized print value non-null.
            currency = NormalizeCurrency(FirstNotBlank(
                tradeCurrency,
                currency,
                context.BankUser.Currency,
                "RMB"));
            tradeCurrency = FirstNotBlank(tradeCurrency, currency);
        }

        if (IsChinaMerchantsBank(bank))
        {
            tradeCode = productBrief;
            if (bank.Type == BankTypes.Personal)
            {
                // 原生“交易摘要”明确读取 ProductCode，对应本地“摘要代码”。
                // 只桥接这一字段，不再把摘要批量写入期限、界面等其他属性。
                Set(target, nameof(FlowRecord.ProductCode), FlowPrintFieldValues.ReadColumn(bank, source, "摘要代码") ?? string.Empty);
            }
        }

        if (IsBankOfChina(bank) && bank.Type == BankTypes.Personal)
        {
            // 原生个人模板的“交易名称”读取 TradeExplain，本地列表绑定 ProductName。
            // 只映射实际列表值（包括空值），不能用交易说明、摘要或附言兜底。
            tradeExplain = productName;
        }

        if (bank.Type == BankTypes.Personal && IsAgriculturalBankPersonalPaperTemplate(context))
        {
            // 原生农行纸质模板的“交易网点”读取 AreaNum，本地明细“地点”绑定 TradePlace。
            // 只传递实际地点（包括空值及前导零），不借用地区号、网点号或机构号。
            areaNum = tradePlace;
        }

        if (IsWechatBank(bank))
        {
            productName = FirstNotBlank(
                productName,
                productType,
                tradeExplain,
                productBrief,
                cashCheck,
                usage,
                remark);
            productType = FirstNotBlank(productType, productName);
        }

        if (IsAlipayBank(bank))
        {
            productType = FirstNotBlank(
                productType,
                source.IncomeAttribute,
                GetValue(values, nameof(FlowRecord.IncomeAttribute)),
                usage);
            remark = FirstNotBlank(remark, productBrief, tradeExplain, usage);
            tradeChannel = FirstNotBlank(tradeChannel, cashCheck, tradeExplain);
        }

        Set(target, nameof(FlowRecord.ProductName), productName);
        Set(target, nameof(FlowRecord.ProductBrief), productBrief);
        Set(target, nameof(FlowRecord.ProductType), productType);
        Set(target, nameof(FlowRecord.TradeExplain), tradeExplain);
        Set(target, nameof(FlowRecord.TradeChannel), tradeChannel);
        Set(target, nameof(FlowRecord.TradeCode), tradeCode);
        Set(target, nameof(FlowRecord.CashCheck), cashCheck);
        Set(target, nameof(FlowRecord.Usage), usage);
        Set(target, nameof(FlowRecord.MerchantName), merchantName);
        Set(target, nameof(FlowRecord.BranchNum), branchNum);
        Set(target, nameof(FlowRecord.NetNum), netNum);
        Set(target, nameof(FlowRecord.AreaNum), areaNum);
        Set(target, nameof(FlowRecord.TradePlace), tradePlace);
        if (IsIndustrialBank(bank))
        {
            // Industrial Bank has both nine-column counterparty templates and a
            // seven-column Transaction Place template. Runtime versions use
            // different property names for that last column, so bridge the same
            // source field to each supported alias.
            Set(target, "TransactionPlace", tradePlace);
            Set(target, "TradingPlace", tradePlace);
            Set(target, "TradeAddress", tradePlace);
            Set(target, "TradeLocation", tradePlace);
        }
        Set(target, nameof(FlowRecord.Remark), remark);
        Set(target, nameof(FlowRecord.TradeChannelEn), tradeChannelEn);
        if (IsPostalBank(bank))
        {
            SetVendorStringNotNull(target, nameof(FlowRecord.Currency), currency);
        }
        else
        {
            Set(target, nameof(FlowRecord.Currency), currency);
        }
        Set(target, nameof(FlowRecord.TradeCurrency), tradeCurrency);

        if (IsMinshengBank(bank) && source.IsDocumentImported)
        {
            // The Minsheng runtime template replaces an empty voucher cell with the
            // account number. A non-breaking blank preserves the PDF's genuinely empty
            // cell without changing the persisted import data.
            Set(target, nameof(FlowRecord.VoucherType),
                string.IsNullOrWhiteSpace(source.VoucherType) ? "\u00A0" : source.VoucherType);
            Set(target, nameof(FlowRecord.VoucherNum),
                string.IsNullOrWhiteSpace(source.VoucherNum) ? "\u00A0" : source.VoucherNum);
        }

        if (IsWechatBank(bank))
        {
            ApplyWechatPrintFieldAliases(
                target,
                source,
                values,
                productName,
                IsWechatPersonalStatementPrintContext(context));

            if (IsWechatTransferCertificatePrintContext(context))
            {
                // The Stimulsoft certificate reads direction, description and
                // status from legacy properties with different local meanings.
                Set(target, nameof(FlowRecord.Usage), FirstNotBlank(
                    source.IncomeAttribute,
                    GetValue(values, nameof(FlowRecord.IncomeAttribute)),
                    source.IncomeFlag,
                    GetValue(values, nameof(FlowRecord.IncomeFlag)),
                    source.Usage,
                    GetValue(values, nameof(FlowRecord.Usage))));
                Set(target, nameof(FlowRecord.OppositeAccount), NormalizeSingleLinePrintText(FirstNotBlank(
                    source.OppositeUsername,
                    GetValue(values, nameof(FlowRecord.OppositeUsername)),
                    source.Remark,
                    GetValue(values, nameof(FlowRecord.Remark)),
                    source.TradePlace,
                    GetValue(values, nameof(FlowRecord.TradePlace)),
                    source.OppositeAccount,
                    GetValue(values, nameof(FlowRecord.OppositeAccount)))));
                Set(target, nameof(FlowRecord.OppositeUsername), NormalizeSingleLinePrintText(FirstNotBlank(
                    source.HandleStatus,
                    GetValue(values, nameof(FlowRecord.HandleStatus)),
                    GetValue(values, "交易状态"))));
            }
        }

        if (IsAlipayBank(bank))
        {
            ApplyAlipayPrintFieldAliases(bank, target, source, values, merchantName);
        }

    }

    private static bool IsAlipayBank(Bank bank)
    {
        return bank.Name.Contains("\u652F\u4ED8\u5B9D", StringComparison.Ordinal);
    }

    private static bool IsWechatBank(Bank bank)
    {
        return bank.Name.Contains("\u5FAE\u4FE1", StringComparison.Ordinal);
    }

    private static bool IsWechatPersonalStatementPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return IsWechatBank(context.Bank)
            && templateName.Contains("\u5FAE\u4FE1", StringComparison.Ordinal)
            && templateName.Contains("\u4E2A\u4EBA\u7248", StringComparison.Ordinal);
    }

    private static bool ShouldUseNativeWechatLastPageSignature(PrintRenderContext context)
    {
        return IsWechatBank(context.Bank)
            && string.Equals(context.Template.Name, "\u5FAE\u4FE1\u4E2A\u4EBA\u7248", StringComparison.Ordinal);
    }

    private static bool IsWechatTransferCertificatePrintContext(PrintRenderContext context)
    {
        return IsWechatBank(context.Bank)
            && string.Equals(
                context.Template.Name,
                "\u5FAE\u4FE1\u8F6C\u8D26\u7535\u5B50\u51ED\u8BC1",
                StringComparison.Ordinal);
    }

    private static bool IsIcbcBank(Bank bank)
    {
        return bank.Name.Contains("\u5DE5\u884C", StringComparison.Ordinal)
            || bank.Name.Contains("\u5DE5\u5546", StringComparison.Ordinal);
    }

    private static bool IsConstructionBank(Bank bank)
    {
        return bank.Name.Contains("\u5EFA\u884C", StringComparison.Ordinal)
            || bank.Name.Contains("\u5EFA\u8BBE", StringComparison.Ordinal);
    }

    private static bool IsIcbcPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return IsIcbcBank(context.Bank)
            || context.Bank.Id == 4
            || context.Template.BankId == 4
            || context.Template.VendorBankId == 62
            || templateName.Contains("\u5DE5\u884C", StringComparison.Ordinal)
            || templateName.Contains("\u5DE5\u5546", StringComparison.Ordinal);
    }

    private static bool IsIcbcPersonalPrintContext(PrintRenderContext context)
    {
        return context.Bank.Type == BankTypes.Personal && IsIcbcBank(context.Bank);
    }

    private static bool IsIcbcCorporatePrintContext(PrintRenderContext context)
        => context.Bank.Type == BankTypes.Corporate && IsIcbcBank(context.Bank);

    private static bool IsIcbcPersonalStatementTemplate(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return IsIcbcPrintContext(context)
            && templateName.Contains("\u4E2A\u4EBA", StringComparison.Ordinal)
            && (templateName.Contains("\u7535\u5B50\u7248", StringComparison.Ordinal)
                || templateName.Contains("\u7EB8\u8D28\u7248", StringComparison.Ordinal));
    }

    private static bool IsIcbcPersonalElectronicTemplate(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return IsIcbcPersonalStatementTemplate(context)
            && templateName.Contains("\u7535\u5B50\u7248", StringComparison.Ordinal);
    }

    private static bool IsAgriculturalBank(Bank bank)
    {
        return bank.Name.Contains("\u519C\u884C", StringComparison.Ordinal)
            || bank.Name.Contains("\u519C\u4E1A", StringComparison.Ordinal);
    }

    private static bool IsMinshengBank(Bank bank)
    {
        return bank.Name.Contains("\u6C11\u751F", StringComparison.Ordinal);
    }

    private static bool IsPingAnBank(Bank bank)
    {
        return bank.Name.Contains("\u5E73\u5B89", StringComparison.Ordinal);
    }

    private static bool IsPingAnPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return IsPingAnBank(context.Bank)
            || context.Bank.Id == 19
            || context.Template.BankId == 19
            || context.Template.VendorBankId == 54
            || templateName.Contains("\u5E73\u5B89", StringComparison.Ordinal);
    }

    private static bool IsSpdbBank(Bank bank)
    {
        return bank.Name.Contains("\u6D66\u53D1", StringComparison.Ordinal)
            || bank.Name.Contains("\u6D66\u4E1C\u53D1\u5C55", StringComparison.Ordinal);
    }

    private static bool IsPostalBank(Bank bank)
    {
        return bank.Name.Contains("\u90AE\u653F", StringComparison.Ordinal)
            || bank.Name.Contains("\u90AE\u50A8", StringComparison.Ordinal);
    }

    private static bool IsHuaxiaBank(Bank bank)
    {
        return bank.Name.Contains("\u534E\u590F", StringComparison.Ordinal);
    }

    private static bool IsCiticBank(Bank bank)
    {
        return bank.Name.Contains("\u4E2D\u4FE1", StringComparison.Ordinal);
    }

    private static bool IsPostalCashFlag(string? value)
    {
        var text = NormalizeSingleLinePrintText(value ?? string.Empty);
        return text is "\u949E" or "\u6C47" or "\u949E\u6C47";
    }

    private static bool IsIndustrialBank(Bank bank)
    {
        return bank.Name.Contains("\u5174\u4E1A", StringComparison.Ordinal);
    }

    private static bool IsGuangfaBank(Bank bank)
    {
        return bank.Name.Contains("\u5E7F\u53D1", StringComparison.Ordinal);
    }

    private static bool IsChinaMerchantsBank(Bank bank)
    {
        return bank.Name.Contains("\u62DB\u884C", StringComparison.Ordinal)
            || bank.Name.Contains("\u62DB\u5546", StringComparison.Ordinal);
    }

    private static bool IsBankOfChina(Bank bank)
    {
        return bank.Name.Contains("\u4E2D\u884C", StringComparison.Ordinal)
            || bank.Name.Contains("\u4E2D\u56FD\u94F6\u884C", StringComparison.Ordinal);
    }

    private static void DisableVendorSecondarySort(object? vendorConfig)
    {
        if (vendorConfig is null)
        {
            return;
        }

        // GetVendorPrintRecords is the single source of ordering for all
        // runtime templates. Some vendor renderers interpret Desc as a list
        // reversal rather than a chronological sort, which would invert the
        // prepared order a second time.
        Set(vendorConfig, "Desc", false);
    }

    private static void ApplyAlipayPrintFieldAliases(
        Bank bank,
        object target,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        string merchantName)
    {
        var direction = FirstNotBlank(
            source.IncomeAttribute,
            GetValue(values, nameof(FlowRecord.IncomeAttribute)),
            source.IncomeFlag,
            GetValue(values, nameof(FlowRecord.IncomeFlag)),
            source.Usage,
            GetValue(values, nameof(FlowRecord.Usage)));
        // 支付宝个人版的这两列与明细列表一一对应。这里不能再使用
        // CashCheck、ProductBrief 或 ProductName 兜底，否则会把“转账”
        // 和“收钱码收款”等其他列内容打印到错误位置。
        var paymentMethod = NormalizeSingleLinePrintText(Convert.ToString(
            FlowPrintFieldValues.ReadColumn(bank, source, "资金渠道")
            ?? source.TradeChannel
            ?? GetValue(values, nameof(FlowRecord.TradeChannel)),
            CultureInfo.CurrentCulture) ?? string.Empty);
        var tradeOrder = FirstNotBlank(
            source.SerialNum,
            GetValue(values, nameof(FlowRecord.SerialNum)),
            source.ReceiptNum,
            GetValue(values, nameof(FlowRecord.ReceiptNum)));
        var counterparty = FirstNotBlank(
            source.OppositeUsername,
            GetValue(values, nameof(FlowRecord.OppositeUsername)));
        var product = NormalizeSingleLinePrintText(Convert.ToString(
            FlowPrintFieldValues.ReadColumn(bank, source, "备注")
            ?? source.Remark
            ?? GetValue(values, nameof(FlowRecord.Remark)),
            CultureInfo.CurrentCulture) ?? string.Empty);
        var receiptNum = FirstNotBlank(
            source.ReceiptNum,
            GetValue(values, nameof(FlowRecord.ReceiptNum)),
            merchantName,
            source.MerchantName,
            GetValue(values, nameof(FlowRecord.MerchantName)));

        SetTargetValueIfBlank(target, nameof(FlowRecord.ReceiptNum), receiptNum);
        SetTargetValueIfBlank(target, nameof(FlowRecord.MerchantName), receiptNum);
        Set(target, nameof(FlowRecord.ProductType), direction);
        Set(target, nameof(FlowRecord.OppositeUsername), counterparty);
        Set(target, nameof(FlowRecord.ProductBrief), product);
        Set(target, nameof(FlowRecord.ProductName), product);
        // 支付宝原生个人模板的“商品说明”实际读取 Remark。
        // 必须覆盖前面的通用兜底结果，确保明细备注为空时打印也为空。
        Set(target, nameof(FlowRecord.Remark), product);
        Set(target, nameof(FlowRecord.TradeChannel), paymentMethod);
        Set(target, nameof(FlowRecord.CashCheck), paymentMethod);
        SetPrintFieldAlias(target, "收/支", direction);
        SetExactPrintFieldAlias(target, "收/付款方式", paymentMethod);
        SetPrintFieldAlias(target, "交易订单号", tradeOrder);
        SetPrintFieldAlias(target, "交易对方", counterparty);
        SetExactPrintFieldAlias(target, "商品说明", product);
    }

    private static void ApplyWechatPrintFieldAliases(
        object target,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        string productName,
        bool usePersonalStatementAliases)
    {
        // The WeChat statement has dedicated columns for these two values. Keep
        // them separate from the generic product fields used by other banks.
        var transactionType = usePersonalStatementAliases
            ? FirstNotBlank(
                // 微信个人版的明细“交易类型”存储在 ProductName；ProductBrief
                // 在导入数据中常是“支出/收入/其他”，不能抢占交易类型列。
                source.ProductName,
                GetValue(values, "交易类型"),
                GetValue(values, nameof(FlowRecord.ProductName)),
                productName,
                // Keep legacy statement records printable when their explicit
                // transaction-type field is genuinely empty.
                source.ProductBrief,
                GetValue(values, nameof(FlowRecord.ProductBrief)))
            : FirstNotBlank(
                source.ProductBrief,
                source.ProductName,
                GetValue(values, "交易类型"),
                GetValue(values, nameof(FlowRecord.ProductBrief)),
                GetValue(values, nameof(FlowRecord.ProductName)),
                productName);
        var paymentMethod = FirstNotBlank(
            source.CashCheck,
            source.TradeChannel,
            GetValue(values, "交易方式"),
            GetValue(values, nameof(FlowRecord.CashCheck)),
            GetValue(values, nameof(FlowRecord.TradeChannel)));
        if (usePersonalStatementAliases)
        {
            paymentMethod = AddWechatPaymentMethodBreakOpportunities(paymentMethod);
        }
        var serialNumber = NormalizePrintNumber(FirstNotBlank(
            source.SerialNum,
            GetValue(values, nameof(FlowRecord.SerialNum)),
            GetValue(values, nameof(FlowRecord.SequenceNum)),
            GetValue(values, nameof(FlowRecord.LogNum)),
            GetValue(values, nameof(FlowRecord.TradeCode))));

        SetTargetValueIfBlank(target, nameof(FlowRecord.SerialNum), serialNumber);
        if (!usePersonalStatementAliases)
        {
            SetTargetValueIfBlank(target, nameof(FlowRecord.SequenceNum), serialNumber);
            SetTargetValueIfBlank(target, nameof(FlowRecord.LogNum), serialNumber);
            SetTargetValueIfBlank(target, nameof(FlowRecord.TradeCode), serialNumber);
            SetTargetValueIfBlank(target, nameof(FlowRecord.VoucherNum), serialNumber);
            SetTargetValueIfBlank(target, nameof(FlowRecord.ReceiptNum), serialNumber);
        }
        else
        {
            // The personal statement reads its left transaction-order column from the
            // legacy aliases, but falls back to SerialNum for a blank merchant-order cell.
            // Keep the left column populated while preserving a genuinely empty right one.
            Set(target, nameof(FlowRecord.SequenceNum), serialNumber);
            Set(target, nameof(FlowRecord.LogNum), serialNumber);
            Set(target, nameof(FlowRecord.TradeCode), serialNumber);
            Set(target, nameof(FlowRecord.VoucherNum), serialNumber);
            Set(target, nameof(FlowRecord.ReceiptNum), string.Empty);
            Set(target, nameof(FlowRecord.MerchantName), source.MerchantName);
            if (string.IsNullOrWhiteSpace(source.MerchantName))
            {
                Set(target, nameof(FlowRecord.SerialNum), string.Empty);
            }
        }
        // The vendor WeChat template binds "交易类型" to ProductType and
        // "交易方式" to ProductBrief. ProductName remains the transaction type
        // for the other WeChat layouts that use the generic product column.
        Set(target, nameof(FlowRecord.ProductName), transactionType);
        Set(target, nameof(FlowRecord.ProductBrief), paymentMethod);
        Set(target, nameof(FlowRecord.ProductType), transactionType);
        Set(target, nameof(FlowRecord.TradeChannel), paymentMethod);
        Set(target, nameof(FlowRecord.CashCheck), paymentMethod);
        Set(target, "TradeType", transactionType);
        Set(target, "TransactionType", transactionType);
        Set(target, "TradeMethod", paymentMethod);
        Set(target, "PaymentMethod", paymentMethod);

        var direction = FirstNotBlank(
            source.IncomeAttribute,
            GetValue(values, nameof(FlowRecord.IncomeAttribute)),
            source.IncomeFlag,
            GetValue(values, nameof(FlowRecord.IncomeFlag)),
            GetValue(values, "\u6536/\u652F/\u5176\u4ED6"));
        SetPrintFieldAlias(target, "\u4EA4\u6613\u7C7B\u578B", transactionType);
        SetPrintFieldAlias(target, "\u4EA4\u6613\u65B9\u5F0F", paymentMethod);
        SetPrintFieldAlias(target, "\u6536/\u652F/\u5176\u4ED6", direction);
        SetPrintFieldAlias(target, "\u6536\u652F\u5176\u4ED6", direction);
        SetPrintFieldAlias(target, "\u6536\u652F\u5176\u5B83", direction);
        if (usePersonalStatementAliases && !string.IsNullOrWhiteSpace(direction))
        {
            Set(target, nameof(FlowRecord.Usage), direction);
            Set(target, nameof(FlowRecord.Remark), direction);
        }

        var counterparty = FirstNotBlank(
            source.OppositeUsername,
            GetValue(values, nameof(FlowRecord.OppositeUsername)),
            GetValue(values, "\u4EA4\u6613\u5BF9\u65B9"),
            GetValue(values, "\u5BF9\u65B9\u6237\u540D"));

        var merchantOrder = CleanWechatMerchantOrderText(FirstNotBlank(
            source.MerchantName,
            GetValue(values, nameof(FlowRecord.MerchantName)),
            GetValue(values, "\u5546\u6237\u5355\u53F7"),
            GetValue(values, "MerchantOrderNo"),
            GetValue(values, "MerchantOrderNum")));
        if (usePersonalStatementAliases && !string.IsNullOrWhiteSpace(counterparty))
        {
            Set(target, nameof(FlowRecord.OppositeUsername), NormalizeSingleLinePrintText(counterparty));
            Set(target, nameof(FlowRecord.MerchantName), NormalizeSingleLinePrintText(counterparty));
        }

        if (!string.IsNullOrWhiteSpace(merchantOrder))
        {
            if (usePersonalStatementAliases)
            {
                Set(target, nameof(FlowRecord.SerialNum), merchantOrder);
                Set(target, nameof(FlowRecord.ReceiptNum), merchantOrder);
                Set(target, nameof(FlowRecord.VoucherNum), merchantOrder);
            }
            else
            {
                Set(target, nameof(FlowRecord.MerchantName), merchantOrder);
            }

            Set(target, "MerchantOrderNo", merchantOrder);
            Set(target, "MerchantOrderNum", merchantOrder);
            Set(target, "MerchantNo", merchantOrder);
            Set(target, "\u5546\u6237\u5355\u53F7", merchantOrder);
        }
    }

    private static string CleanWechatMerchantOrderText(string value)
    {
        var text = NormalizeSingleLinePrintText(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        foreach (var cue in new[]
        {
            "\u8BF4\u660E",
            "\u8BF4\u660E\uFF1A",
            "\u8D22\u4ED8\u901A\u652F\u4ED8\u79D1\u6280\u6709\u9650\u516C\u53F8",
            "\u76D6\u7AE0"
        })
        {
            var index = text.IndexOf(cue, StringComparison.Ordinal);
            if (index > 0)
            {
                text = text[..index].Trim();
            }
        }

        var match = Regex.Match(text, @"^(?:/|[A-Za-z0-9][A-Za-z0-9_./-]*)");
        return match.Success ? match.Value : text;
    }

    private static string AddWechatPaymentMethodBreakOpportunities(string value)
    {
        var text = NormalizeSingleLinePrintText(value);
        if (text.Length < 2)
        {
            return text;
        }

        // QuestPDF treats a consecutive ASCII digit run as one word. In the narrow
        // WeChat payment-method column that moves the whole card suffix to the next
        // line even when the current line still has room. Zero-width break points
        // keep the visible value unchanged and let the native template fill each line.
        var builder = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            if (index > 0
                && text[index - 1] is >= '0' and <= '9'
                && text[index] is >= '0' and <= '9')
            {
                builder.Append('\u200B');
            }

            builder.Append(text[index]);
        }

        return builder.ToString();
    }

    private static void ApplyTemplateSpecificFlowTextLimits(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        if (IsIcbcPrintContext(context))
        {
            ApplyIcbcFlowRecordAccountFields(context, target);
            if (IsIcbcPersonalPrintContext(context))
            {
                ApplyIcbcPersonalFlowFields(context, source, target);
            }
        }

        if (IsCcbCorporatePaperDirectionTemplate(context))
        {
            Set(target, nameof(FlowRecord.ProductType), ResolveCcbDebitCreditMarker(source, values));
        }

        if (IsBankOfChina(context.Bank)
            && string.Equals(context.Template.Name, "中行对公纸质版", StringComparison.Ordinal))
        {
            Set(target, nameof(FlowRecord.VoucherType), NormalizeSingleLinePrintText(source.VoucherType));
            Set(target, nameof(FlowRecord.VoucherNum), NormalizeSingleLinePrintText(source.VoucherNum));
            Set(target, nameof(FlowRecord.Remark), string.Empty);
            Set(target, nameof(FlowRecord.OppositeUsername), string.Empty);
            Set(target, nameof(FlowRecord.OppositeBank), string.Empty);
        }

        if (IsGuangfaPersonalElectronicPrintContext(context))
        {
            ApplyGuangfaPersonalElectronicFlowFields(context, source, values, target);
        }

        if (IsSpdbPersonalElectronicPrintContext(context))
        {
            ApplySpdbPersonalElectronicFlowFields(context, source, values, target);
        }

        if (IsSpdbCorporatePrintContext(context))
        {
            ApplySpdbCorporateFlowFields(context, source, values, target);
        }

        if (IsChinaMerchantsCorporatePrintContext(context))
        {
            ApplyChinaMerchantsCorporateFlowFields(context, source, values, target);
        }

        if (IsCiticCorporatePrintContext(context))
        {
            ApplyCiticCorporateFlowFields(context, source, values, target);
        }

        if (IsPostalPrintContext(context))
        {
            ApplyPostalFlowPrintFields(context, source, values, target);
        }

        if (IsCiticPersonalElectronicPrintContext(context))
        {
            ApplyCiticPersonalElectronic2FlowFields(context, source, values, target);
        }

        if (IsHuaxiaPersonalElectronicPrintContext(context))
        {
            ApplyHuaxiaPersonalElectronicFlowFields(context, source, values, target);
        }

        if (IsAgriculturalBankPersonalElectronicTemplate(context))
        {
            NormalizeAgriculturalElectronicFlowFields(context, source, values, target);
            return;
        }

        if (!IsAgriculturalBankPersonalPaperTemplate(context))
        {
            return;
        }

        NormalizeAgriculturalPaperPaperRowFields(context, source, values, target);

        TrimTextProperty(target, nameof(FlowRecord.NetNum), 8);
        TrimTextProperty(target, nameof(FlowRecord.TradePlace), 8);
        TrimTextProperty(target, nameof(FlowRecord.VoucherNum), 10);
        TrimTextProperty(target, nameof(FlowRecord.SerialNum), 10);
        TrimTextProperty(target, nameof(FlowRecord.SequenceNum), 10);
        TrimTextProperty(target, nameof(FlowRecord.LogNum), 10);
        TrimTextProperty(target, nameof(FlowRecord.OppositeBank), 8);
    }

    private static bool IsCcbCorporatePaperDirectionTemplate(PrintRenderContext context)
    {
        return (context.Bank.Name.Contains("建行", StringComparison.Ordinal)
                || context.Bank.Name.Contains("建设", StringComparison.Ordinal))
            && context.Template.Name is "建行对公纸质版3" or "建行对公纸质版7" or "建行对公纸质版10";
    }

    private static string ResolveCcbDebitCreditMarker(
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values)
    {
        var debitAmount = source.DebitAmount ?? ParseNullableDouble(GetValue(values, nameof(FlowRecord.DebitAmount)));
        var creditAmount = source.CreditAmount ?? ParseNullableDouble(GetValue(values, nameof(FlowRecord.CreditAmount)));
        if (debitAmount > 0)
        {
            return "借";
        }

        if (creditAmount > 0)
        {
            return "贷";
        }

        var tradeMoney = source.TradeMoney ?? ParseNullableDouble(GetValue(values, nameof(FlowRecord.TradeMoney)));
        if (tradeMoney < 0)
        {
            return "借";
        }

        if (tradeMoney > 0)
        {
            return "贷";
        }

        var direction = FirstNotBlank(
            source.IncomeAttribute,
            GetValue(values, nameof(FlowRecord.IncomeAttribute)),
            source.IncomeFlag,
            GetValue(values, nameof(FlowRecord.IncomeFlag)));
        return direction.Contains("支", StringComparison.Ordinal)
                || direction.Contains("借", StringComparison.Ordinal)
            ? "借"
            : direction.Contains("收", StringComparison.Ordinal)
                || direction.Contains("入", StringComparison.Ordinal)
                || direction.Contains("贷", StringComparison.Ordinal)
                ? "贷"
                : string.Empty;
    }

    private static bool IsGuangfaPersonalElectronicPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return (IsGuangfaBank(context.Bank)
                || context.Bank.Id == 6
                || context.Template.BankId == 6
                || context.Template.VendorBankId == 60
                || templateName.Contains("\u5E7F\u53D1", StringComparison.Ordinal))
            && templateName.Contains("\u4E2A\u4EBA\u7535\u5B50\u7248", StringComparison.Ordinal);
    }

    private static bool IsSpdbCorporatePrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        var bankType = context.Bank.Type ?? string.Empty;
        return (IsSpdbBank(context.Bank)
                || context.Bank.Id == 110
                || context.Template.BankId == 110
                || context.Template.VendorBankId == 99
                || templateName.Contains("\u6D66\u53D1", StringComparison.Ordinal)
                || templateName.Contains("\u6D66\u4E1C\u53D1\u5C55", StringComparison.Ordinal))
            && (string.Equals(bankType, BankTypes.Corporate, StringComparison.Ordinal)
                || context.Bank.Name.Contains("\u5BF9\u516C", StringComparison.Ordinal)
                || templateName.Contains("\u5BF9\u516C", StringComparison.Ordinal)
                || templateName.Contains("\u516C\u53F8", StringComparison.Ordinal));
    }

    private static bool IsChinaMerchantsCorporatePrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        var bankType = context.Bank.Type ?? string.Empty;
        return (IsChinaMerchantsBank(context.Bank)
                || context.Bank.Id == 116
                || context.Template.BankId == 116
                || templateName.Contains("\u62DB\u884C", StringComparison.Ordinal)
                || templateName.Contains("\u62DB\u5546", StringComparison.Ordinal))
            && (string.Equals(bankType, BankTypes.Corporate, StringComparison.Ordinal)
                || context.Bank.Name.Contains("\u5BF9\u516C", StringComparison.Ordinal)
                || templateName.Contains("\u5BF9\u516C", StringComparison.Ordinal)
                || templateName.Contains("\u516C\u53F8", StringComparison.Ordinal));
    }

    private static bool IsSpdbPersonalElectronicPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return context.Bank.Type == BankTypes.Personal
            && IsSpdbBank(context.Bank)
            && templateName.Contains("\u4E2A\u4EBA\u7535\u5B50\u7248", StringComparison.Ordinal);
    }

    private static bool IsPostalPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return IsPostalBank(context.Bank)
            || context.Bank.Id == 15
            || context.Template.BankId == 15
            || templateName.Contains("\u90AE\u653F", StringComparison.Ordinal)
            || templateName.Contains("\u90AE\u50A8", StringComparison.Ordinal);
    }

    private static bool IsPostalPersonalElectronicPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return IsPostalPrintContext(context)
            && templateName.Contains("\u4E2A\u4EBA", StringComparison.Ordinal)
            && templateName.Contains("\u7535\u5B50\u7248", StringComparison.Ordinal);
    }

    private static bool IsCiticPersonalElectronicPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return (IsCiticBank(context.Bank)
                || context.Bank.Id == 17
                || context.Template.BankId == 17
                || context.Template.VendorBankId == 49
                || templateName.Contains("\u4E2D\u4FE1", StringComparison.Ordinal))
            && templateName.Contains("\u4E2A\u4EBA", StringComparison.Ordinal)
            && templateName.Contains("\u7535\u5B50\u7248", StringComparison.Ordinal);
    }

    private static bool IsCiticPersonalPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return (IsCiticBank(context.Bank)
                || context.Bank.Id == 17
                || context.Template.BankId == 17
                || context.Template.VendorBankId == 49
                || templateName.Contains("\u4E2D\u4FE1", StringComparison.Ordinal))
            && (string.Equals(context.Bank.Type, BankTypes.Personal, StringComparison.Ordinal)
                || templateName.Contains("\u4E2A\u4EBA", StringComparison.Ordinal))
            && !context.Bank.Name.Contains("\u5BF9\u516C", StringComparison.Ordinal)
            && !templateName.Contains("\u5BF9\u516C", StringComparison.Ordinal);
    }

    private static bool IsCiticPersonalElectronic3PrintContext(PrintRenderContext context)
    {
        return IsCiticPersonalElectronicPrintContext(context)
            && context.Template.Name.Contains("\u7535\u5B50\u72483", StringComparison.Ordinal);
    }

    private static bool IsCiticCorporatePrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        var bankType = context.Bank.Type ?? string.Empty;
        return (IsCiticBank(context.Bank)
                || context.Bank.Id == 103
                || context.Template.BankId == 103
                || context.Template.VendorBankId == 95
                || templateName.Contains("\u4E2D\u4FE1", StringComparison.Ordinal))
            && (string.Equals(bankType, BankTypes.Corporate, StringComparison.Ordinal)
                || context.Bank.Name.Contains("\u5BF9\u516C", StringComparison.Ordinal)
                || templateName.Contains("\u5BF9\u516C", StringComparison.Ordinal)
                || templateName.Contains("\u516C\u53F8", StringComparison.Ordinal));
    }

    private static bool IsHuaxiaPersonalElectronicPrintContext(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return (IsHuaxiaBank(context.Bank)
                || context.Bank.Id == 7
                || context.Template.BankId == 7
                || context.Template.VendorBankId == 59
                || templateName.Contains("\u534E\u590F", StringComparison.Ordinal))
            && templateName.Contains("\u4E2A\u4EBA", StringComparison.Ordinal)
            && templateName.Contains("\u7535\u5B50\u7248", StringComparison.Ordinal);
    }

    private static void ApplyGuangfaPersonalElectronicFlowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var oppositeUsername = FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u624B\u6237\u540D", "\u5BF9\u65B9\u6237\u540D", "\u5BF9\u65B9\u59D3\u540D"),
            GetValue(values, "\u5BF9\u624B\u6237\u540D"),
            source.OppositeUsername,
            GetValue(values, nameof(FlowRecord.OppositeUsername)),
            GetValue(values, "OppositeUserName"),
            GetValue(values, "OppositeName"),
            GetValue(values, "CounterpartyName"));
        if (!string.IsNullOrWhiteSpace(oppositeUsername))
        {
            Set(target, nameof(FlowRecord.OppositeUsername), NormalizeSingleLinePrintText(oppositeUsername));
        }

        var oppositeAccount = FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u624B\u8D26\u53F7", "\u5BF9\u65B9\u8D26\u53F7", "\u5BF9\u65B9\u8D26\u6237"),
            GetValue(values, "\u5BF9\u624B\u8D26\u53F7"),
            source.OppositeAccount,
            GetValue(values, nameof(FlowRecord.OppositeAccount)),
            GetValue(values, "OppositeAccountNum"),
            GetValue(values, "CounterpartyAccount"),
            GetValue(values, "OtherAccount"));
        if (!string.IsNullOrWhiteSpace(oppositeAccount))
        {
            var normalizedOppositeAccount = NormalizeSingleLinePrintText(oppositeAccount);
            Set(target, nameof(FlowRecord.OppositeAccount), normalizedOppositeAccount);
            Set(target, "OppositeAccountNum", normalizedOppositeAccount);
            Set(target, "CounterpartyAccount", normalizedOppositeAccount);
            Set(target, "OpponentAccount", normalizedOppositeAccount);
            Set(target, "\u5BF9\u624B\u8D26\u53F7", normalizedOppositeAccount);
            Set(target, "\u5BF9\u65B9\u8D26\u53F7", normalizedOppositeAccount);
        }

        // 商户名称在广发明细中显示为分户序号；明确的空值不能借用旧商户/摘要数据。
        var merchantName = NormalizeSingleLinePrintText(GetValue(values, nameof(FlowRecord.SubAccountNum)) ?? string.Empty);
        Set(target, nameof(FlowRecord.MerchantName), merchantName);
        Set(target, nameof(FlowRecord.AccountNum), merchantName);
        Set(target, "Merchant", merchantName);
        Set(target, "MerchantTitle", merchantName);
        Set(target, "\u5546\u6237\u540D\u79F0", merchantName);
    }

    private static void ApplySpdbPersonalElectronicFlowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var accountNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u4EA4\u6613\u8D26\u53F7", "\u4EA4\u6613\u8D26\u6237", "\u4EA4\u6613\u5E10\u53F7"),
            source.Account,
            GetValue(values, nameof(FlowRecord.Account)),
            ReadStringProperty(target, nameof(FlowRecord.Account), string.Empty),
            ReadStringProperty(target, nameof(FlowRecord.AccountNum), string.Empty)));
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            Set(target, nameof(FlowRecord.Account), accountNumber);
            Set(target, nameof(FlowRecord.AccountNum), accountNumber);
            Set(target, "AccountNo", accountNumber);
            Set(target, "BankAccount", accountNumber);
            Set(target, "BankAccountNo", accountNumber);
            Set(target, "TransactionAccount", accountNumber);
            Set(target, "TradeAccount", accountNumber);
            Set(target, "\u4EA4\u6613\u8D26\u53F7", accountNumber);
            Set(target, "\u4EA4\u6613\u8D26\u6237", accountNumber);
        }

        var oppositeAccount = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u624B\u8D26\u53F7", "\u5BF9\u65B9\u8D26\u53F7", "\u5BF9\u65B9\u8D26\u6237"),
            source.OppositeAccount,
            GetValue(values, nameof(FlowRecord.OppositeAccount)),
            GetValue(values, "OppositeAccountNum"),
            GetValue(values, "CounterpartyAccount"),
            ReadStringProperty(target, nameof(FlowRecord.OppositeAccount), string.Empty)));
        Set(target, nameof(FlowRecord.OppositeAccount), oppositeAccount);
        Set(target, "OppositeAccountNum", oppositeAccount);
        Set(target, "CounterpartyAccount", oppositeAccount);
        Set(target, "OpponentAccount", oppositeAccount);
        Set(target, "\u5BF9\u624B\u8D26\u53F7", oppositeAccount);
        Set(target, "\u5BF9\u65B9\u8D26\u53F7", oppositeAccount);

        var transactionName = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u4EA4\u6613\u540D\u79F0"),
            source.ProductName,
            GetValue(values, nameof(FlowRecord.ProductName)),
            source.ProductBrief,
            GetValue(values, nameof(FlowRecord.ProductBrief))));
        if (!string.IsNullOrWhiteSpace(transactionName))
        {
            Set(target, nameof(FlowRecord.ProductName), transactionName);
            Set(target, nameof(FlowRecord.ProductBrief), transactionName);
            Set(target, "\u4EA4\u6613\u540D\u79F0", transactionName);
        }

        // 原生“交易摘要”读取 Remark；本地明细绑定 ProductBrief，不能借用附言，
        // 更不能把摘要写进流水号、凭证号、期限等独立字段。
        var exactSummary = NormalizeSingleLinePrintText(GetValue(values, nameof(FlowRecord.ProductBrief)) ?? string.Empty);

        foreach (var propertyName in SpdbPersonalElectronicSummaryPropertyNames)
        {
            Set(target, propertyName, exactSummary);
        }
    }

    private static void ApplySpdbCorporateFlowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var serialNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u4EA4\u6613\u6D41\u6C34\u53F7", "\u67DC\u5458\u6D41\u6C34", "\u67DC\u5458\u6D41\u6C34\u53F7"),
            source.SerialNum,
            GetValue(values, nameof(FlowRecord.SerialNum)),
            source.LogNum,
            GetValue(values, nameof(FlowRecord.LogNum))));
        if (!string.IsNullOrWhiteSpace(serialNumber))
        {
            Set(target, nameof(FlowRecord.SerialNum), serialNumber);
            Set(target, nameof(FlowRecord.SequenceNum), serialNumber);
            Set(target, nameof(FlowRecord.LogNum), serialNumber);
            Set(target, "TellerSerial", serialNumber);
            Set(target, "TellerSerialNumber", serialNumber);
            Set(target, "SerialNumber", serialNumber);
            Set(target, "TransactionSerialNumber", serialNumber);
            Set(target, "FlowNo", serialNumber);
            SetPrintFieldAlias(target, "\u4EA4\u6613\u6D41\u6C34\u53F7", serialNumber);
            SetPrintFieldAlias(target, "\u67DC\u5458\u6D41\u6C34", serialNumber);
            SetPrintFieldAlias(target, "\u67DC\u5458\u6D41\u6C34\u53F7", serialNumber);
        }

        var counterpartyInstitution = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u624B\u673A\u6784", "\u5BF9\u65B9\u5F00\u6237\u884C", "\u5BF9\u65B9\u94F6\u884C", "\u5BF9\u65B9\u884C\u540D"),
            source.OppositeBank,
            GetValue(values, nameof(FlowRecord.OppositeBank))));
        if (!string.IsNullOrWhiteSpace(counterpartyInstitution))
        {
            Set(target, nameof(FlowRecord.OppositeBank), counterpartyInstitution);
            Set(target, "CounterpartyInstitution", counterpartyInstitution);
            Set(target, "CounterpartyBank", counterpartyInstitution);
            Set(target, "CounterpartyBankName", counterpartyInstitution);
            Set(target, "OppositeBranch", counterpartyInstitution);
            Set(target, "CounterpartyBranch", counterpartyInstitution);
            Set(target, nameof(FlowRecord.VoucherType), counterpartyInstitution);
            SetPrintFieldAlias(target, "\u5BF9\u624B\u673A\u6784", counterpartyInstitution);
            SetPrintFieldAlias(target, "\u5BF9\u624B\u673A\u8D2D", counterpartyInstitution);
            SetPrintFieldAlias(target, "\u5BF9\u65B9\u5F00\u6237\u884C", counterpartyInstitution);
            SetPrintFieldAlias(target, "\u5BF9\u65B9\u94F6\u884C", counterpartyInstitution);
        }

        var counterpartyName = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u624B\u540D\u79F0", "\u5BF9\u65B9\u6237\u540D", "\u5BF9\u65B9\u540D\u79F0"),
            source.OppositeUsername,
            GetValue(values, nameof(FlowRecord.OppositeUsername))));
        if (!string.IsNullOrWhiteSpace(counterpartyName))
        {
            Set(target, nameof(FlowRecord.OppositeUsername), counterpartyName);
            Set(target, "CounterpartyName", counterpartyName);
            Set(target, "OppositeName", counterpartyName);
            SetPrintFieldAlias(target, "\u5BF9\u624B\u540D\u79F0", counterpartyName);
            SetPrintFieldAlias(target, "\u5BF9\u65B9\u6237\u540D", counterpartyName);
            SetPrintFieldAlias(target, "\u5BF9\u65B9\u540D\u79F0", counterpartyName);
        }
    }

    private static void ApplyChinaMerchantsCorporateFlowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var businessType = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u4E1A\u52A1\u7C7B\u578B", "\u4EA4\u6613\u7C7B\u578B", "\u4EA4\u6613\u79CD\u7C7B"),
            source.ProductName,
            GetValue(values, nameof(FlowRecord.ProductName)),
            source.ProductType,
            GetValue(values, nameof(FlowRecord.ProductType))));
        if (!string.IsNullOrWhiteSpace(businessType))
        {
            Set(target, nameof(FlowRecord.ProductName), businessType);
            Set(target, nameof(FlowRecord.ProductType), businessType);
            Set(target, nameof(FlowRecord.AccountNum), businessType);
            Set(target, nameof(FlowRecord.Account), businessType);
            Set(target, "AccountNo", businessType);
            Set(target, "BankAccount", businessType);
            Set(target, "BankAccountNo", businessType);
            SetPrintFieldAlias(target, "\u4E1A\u52A1\u7C7B\u578B", businessType);
            SetPrintFieldAlias(target, "\u4EA4\u6613\u7C7B\u578B", businessType);
        }

        var billNo = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u7968\u636E\u53F7", "\u7968\u636E\u53F7\u7801", "\u4EA4\u6613\u6D41\u6C34\u53F7", "\u6D41\u6C34\u53F7", "\u51ED\u8BC1\u53F7", "\u51ED\u8BC1\u53F7\u7801"),
            source.VoucherNum,
            GetValue(values, nameof(FlowRecord.VoucherNum)),
            source.SerialNum,
            GetValue(values, nameof(FlowRecord.SerialNum)),
            source.SequenceNum,
            GetValue(values, nameof(FlowRecord.SequenceNum)),
            source.LogNum,
            GetValue(values, nameof(FlowRecord.LogNum))));
        Set(target, nameof(FlowRecord.VoucherNum), billNo);
        Set(target, nameof(FlowRecord.SerialNum), billNo);
        Set(target, nameof(FlowRecord.SequenceNum), billNo);
        Set(target, nameof(FlowRecord.LogNum), billNo);
        SetPrintFieldAlias(target, "\u7968\u636E\u53F7", billNo);
        SetPrintFieldAlias(target, "\u7968\u636E\u53F7\u7801", billNo);

        var summary = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u6458\u8981", "\u6458\u8981\u4EE3\u7801", "\u5907\u6CE8"),
            source.ProductBrief,
            GetValue(values, nameof(FlowRecord.ProductBrief)),
            source.Remark,
            GetValue(values, nameof(FlowRecord.Remark)),
            source.TradeExplain,
            GetValue(values, nameof(FlowRecord.TradeExplain))));
        if (!string.IsNullOrWhiteSpace(summary))
        {
            Set(target, nameof(FlowRecord.ProductBrief), summary);
            Set(target, nameof(FlowRecord.Remark), summary);
            Set(target, nameof(FlowRecord.TradeExplain), summary);
            SetPrintFieldAlias(target, "\u6458\u8981", summary);
            SetPrintFieldAlias(target, "\u6458\u8981\u4EE3\u7801", summary);
        }
    }

    private static void ApplyPostalFlowPrintFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        if (context.Bank.Type == BankTypes.Corporate)
        {
            // 对公“摘要”和“附言”是两列：列表摘要绑定 Remark，附言独立存储。
            // 原生模板分别读取 ProductBrief / Remark，空值也必须原样保留。
            Set(target, nameof(FlowRecord.ProductBrief), FlowPrintFieldValues.ReadColumn(context.Bank, source, "摘要") ?? string.Empty);
            Set(target, nameof(FlowRecord.Remark), FlowPrintFieldValues.ReadColumn(context.Bank, source, "附言") ?? string.Empty);
            return;
        }

        // Postal templates label this column as “摘要”, but its source value is
        // the flow detail's transaction type (for example “快捷支付”), not the
        // remittance remark or merchant description.
        var summary = NormalizeSingleLinePrintText(GetValue(values, nameof(FlowRecord.ProductName)) ?? string.Empty);
        var rawCashCheck = FirstNotBlank(source.CashCheck, GetValue(values, nameof(FlowRecord.CashCheck)));
        var channel = NormalizeSingleLinePrintText(FirstNotBlank(
            source.TradeChannel,
            GetValue(values, nameof(FlowRecord.TradeChannel)),
            GetFlowExtraFieldValue(context.Bank, source, values, "\u4EA4\u6613\u65B9\u5F0F", "\u4EA4\u6613\u6E20\u9053"),
            GetFlowExtraFieldValue(context.Bank, source, values, "交易方式")));
        var cashCheck = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u949E\u6C47"),
            IsPostalCashFlag(rawCashCheck) ? rawCashCheck : string.Empty));

        Set(target, nameof(FlowRecord.Remark), summary);
        Set(target, nameof(FlowRecord.TradeExplain), summary);
        Set(target, nameof(FlowRecord.ProductBrief), summary);
        Set(target, nameof(FlowRecord.ProductType), summary);
        Set(target, "\u9644\u8A00", summary);
        Set(target, "\u6458\u8981", summary);
        Set(target, "\u4EA4\u6613\u6458\u8981", summary);

        Set(target, nameof(FlowRecord.TradeChannel), channel);
        Set(target, nameof(FlowRecord.InterfacePage), channel);
        Set(target, "Channel", channel);
        Set(target, "TradeMode", channel);
        Set(target, "TradeMethod", channel);
        Set(target, "\u4EA4\u6613\u65B9\u5F0F", channel);
        Set(target, "\u4EA4\u6613\u6E20\u9053", channel);

        if (IsPostalPersonalElectronicPrintContext(context))
        {
            // The vendor postal template renders its "external system flow" column
            // from SerialNum. Mirror the source VoucherNum exactly, including an
            // explicit empty value, so the bridge cannot leak its synthetic row
            // sequence into the printed document.
            var externalSystemFlow = NormalizeSingleLinePrintText(source.VoucherNum);
            // Vendor QuestPDF postal templates dereference these string fields.
            // Bypass the generic converter because it turns an empty string into
            // null; the printed value must stay empty without crashing the table.
            SetVendorStringNotNull(target, nameof(FlowRecord.VoucherNum), externalSystemFlow);
            SetVendorStringNotNull(target, nameof(FlowRecord.SerialNum), externalSystemFlow);

            Set(target, nameof(FlowRecord.ProductName), channel);
        }
        else
        {
            Set(target, nameof(FlowRecord.ProductName), summary);
        }

        Set(target, nameof(FlowRecord.CashCheck), cashCheck);
        Set(target, "\u949E\u6C47", cashCheck);
    }

    private static void ApplyCiticPersonalElectronic2FlowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var oppositeAccount = NormalizeSingleLinePrintText(FirstNotBlank(
            source.OppositeAccount,
            GetValue(values, nameof(FlowRecord.OppositeAccount)),
            GetValue(values, "OppositeAccountNum"),
            GetValue(values, "CounterpartyAccount"),
            GetValue(values, "OtherAccount"),
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u65B9\u8D26\u53F7", "\u5BF9\u624B\u8D26\u53F7", "\u5BF9\u65B9\u8D26\u6237"),
            ReadStringProperty(target, nameof(FlowRecord.OppositeAccount), string.Empty)));
        Set(target, nameof(FlowRecord.OppositeAccount), oppositeAccount);
        Set(target, "OppositeAccountNum", oppositeAccount);
        Set(target, "CounterpartyAccount", oppositeAccount);
        Set(target, "OpponentAccount", oppositeAccount);
        Set(target, "RecipientAccount", oppositeAccount);
    }

    private static void ApplyCiticCorporateFlowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var tellerSerial = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u67DC\u5458\u4EA4\u6613\u53F7", "\u6838\u5FC3\u6D41\u6C34\u53F7"),
            source.SerialNum,
            GetValue(values, nameof(FlowRecord.SerialNum)),
            source.LogNum,
            GetValue(values, nameof(FlowRecord.LogNum)),
            source.OperatorNum,
            GetValue(values, nameof(FlowRecord.OperatorNum))));
        if (!string.IsNullOrWhiteSpace(tellerSerial))
        {
            Set(target, nameof(FlowRecord.TradeCode), tellerSerial);
            Set(target, nameof(FlowRecord.Operator), tellerSerial);
            Set(target, nameof(FlowRecord.OperatorNum), tellerSerial);
            Set(target, "TellerSerial", tellerSerial);
            Set(target, "TellerSerialNumber", tellerSerial);
            Set(target, "TellerTransactionNo", tellerSerial);
            SetPrintFieldAlias(target, "\u67DC\u5458\u4EA4\u6613\u53F7", tellerSerial);
            SetPrintFieldAlias(target, "\u6838\u5FC3\u6D41\u6C34\u53F7", tellerSerial);
        }

        var summary = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u6458\u8981\u4FE1\u606F", "\u6458\u8981"),
            source.ProductBrief,
            GetValue(values, nameof(FlowRecord.ProductBrief)),
            source.ProductName,
            GetValue(values, nameof(FlowRecord.ProductName))));
        if (!string.IsNullOrWhiteSpace(summary))
        {
            Set(target, nameof(FlowRecord.ProductBrief), summary);
            Set(target, nameof(FlowRecord.ProductName), summary);
            Set(target, nameof(FlowRecord.Remark), summary);
            Set(target, nameof(FlowRecord.TradeExplain), summary);
            SetPrintFieldAlias(target, "\u6458\u8981\u4FE1\u606F", summary);
            SetPrintFieldAlias(target, "\u6458\u8981", summary);
        }

        var oppositeAccount = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u65B9\u8D26\u53F7", "\u5BF9\u624B\u8D26\u53F7", "\u5BF9\u65B9\u8D26\u6237"),
            source.OppositeAccount,
            GetValue(values, nameof(FlowRecord.OppositeAccount))));
        Set(target, nameof(FlowRecord.OppositeAccount), oppositeAccount);
        Set(target, "OppositeAccountNum", oppositeAccount);
        Set(target, "CounterpartyAccount", oppositeAccount);
        Set(target, "OpponentAccount", oppositeAccount);
        Set(target, "RecipientAccount", oppositeAccount);
        SetPrintFieldAlias(target, "\u5BF9\u65B9\u8D26\u53F7", oppositeAccount);
        SetPrintFieldAlias(target, "\u5BF9\u624B\u8D26\u53F7", oppositeAccount);

        var oppositeName = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u65B9\u8D26\u6237\u540D\u79F0", "\u5BF9\u65B9\u6237\u540D", "\u5BF9\u65B9\u540D\u79F0", "\u5BF9\u65B9\u6237\u540D"),
            source.OppositeUsername,
            GetValue(values, nameof(FlowRecord.OppositeUsername))));
        Set(target, nameof(FlowRecord.OppositeUsername), oppositeName);
        Set(target, "CounterpartyName", oppositeName);
        Set(target, "OppositeName", oppositeName);
        SetPrintFieldAlias(target, "\u5BF9\u65B9\u8D26\u6237\u540D\u79F0", oppositeName);
        SetPrintFieldAlias(target, "\u5BF9\u65B9\u6237\u540D", oppositeName);

        var fundBook = NormalizeSingleLinePrintText(FirstNotBlank(
            GetFlowExtraFieldValue(context.Bank, source, values, "\u52A8\u8D26\u8D44\u91D1\u5206\u7C3F"),
            source.ProductType,
            GetValue(values, nameof(FlowRecord.ProductType))));
        Set(target, nameof(FlowRecord.ProductType), fundBook);
        Set(target, nameof(FlowRecord.AccountNum), fundBook);
        Set(target, nameof(FlowRecord.SerialNum), fundBook);
        Set(target, nameof(FlowRecord.SequenceNum), fundBook);
        Set(target, nameof(FlowRecord.LogNum), fundBook);
        SetPrintFieldAlias(target, "\u52A8\u8D26\u8D44\u91D1\u5206\u7C3F", fundBook);
    }

    private static void ApplyHuaxiaPersonalElectronicFlowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var accountNumber = NormalizeSingleLinePrintText(FirstNotBlank(
            source.Account,
            GetValue(values, nameof(FlowRecord.Account)),
            GetValue(values, nameof(FlowRecord.AccountNum)),
            context.BankUser.AccountNo,
            context.BankUser.CardNo));
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            Set(target, nameof(FlowRecord.Account), accountNumber);
            Set(target, nameof(FlowRecord.AccountNum), accountNumber);
            Set(target, "AccountNo", accountNumber);
            Set(target, "BankAccount", accountNumber);
            Set(target, "BankAccountNo", accountNumber);
        }

        var summary = NormalizeSingleLinePrintText(FirstNotBlank(
            source.ProductBrief,
            GetValue(values, nameof(FlowRecord.ProductBrief)),
            source.ProductName,
            GetValue(values, nameof(FlowRecord.ProductName)),
            GetFlowExtraFieldValue(context.Bank, source, values, "\u6458\u8981", "\u4EA4\u6613\u6458\u8981")));
        Set(target, nameof(FlowRecord.ProductBrief), summary);
        Set(target, nameof(FlowRecord.ProductName), summary);
        Set(target, "\u6458\u8981", summary);
        Set(target, "\u4EA4\u6613\u6458\u8981", summary);

        var tradeUnit = NormalizeSingleLinePrintText(FirstNotBlank(
            source.TradePlace,
            GetValue(values, nameof(FlowRecord.TradePlace)),
            source.NetNum,
            GetValue(values, nameof(FlowRecord.NetNum)),
            GetFlowExtraFieldValue(context.Bank, source, values, "\u4EA4\u6613\u673A\u6784", "\u4EA4\u6613\u7F51\u70B9", "\u5546\u6237\u7F51\u70B9\u53F7\u53CA\u540D\u79F0")));
        Set(target, nameof(FlowRecord.TradePlace), tradeUnit);
        Set(target, nameof(FlowRecord.NetNum), tradeUnit);
        Set(target, nameof(FlowRecord.BranchNum), tradeUnit);
        Set(target, "TransactionUnit", tradeUnit);
        Set(target, "TradeUnit", tradeUnit);

        var oppositeUsername = NormalizeSingleLinePrintText(FirstNotBlank(
            source.OppositeUsername,
            GetValue(values, nameof(FlowRecord.OppositeUsername)),
            GetValue(values, "OppositeUserName"),
            GetValue(values, "OppositeName"),
            GetValue(values, "CounterpartyName"),
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u65B9\u59D3\u540D", "\u5BF9\u65B9\u6237\u540D", "\u5BF9\u624B\u6237\u540D")));
        Set(target, nameof(FlowRecord.OppositeUsername), oppositeUsername);
        Set(target, "OppositeUserName", oppositeUsername);
        Set(target, "OppositeName", oppositeUsername);
        Set(target, "CounterpartyName", oppositeUsername);

        var oppositeAccount = NormalizeSingleLinePrintText(FirstNotBlank(
            source.OppositeAccount,
            GetValue(values, nameof(FlowRecord.OppositeAccount)),
            GetValue(values, "OppositeAccountNum"),
            GetValue(values, "CounterpartyAccount"),
            GetValue(values, "CounterpartyCardAccount"),
            GetValue(values, "RecipientAccount"),
            GetValue(values, "OtherAccount"),
            GetFlowExtraFieldValue(
                context.Bank,
                source,
                values,
                "\u5BF9\u65B9\u5361/\u8D26\u53F7",
                "\u5BF9\u65B9\u5361/\u8D26\u6237",
                "\u5BF9\u65B9\u5361\u53F7\u8D26\u53F7",
                "\u5BF9\u65B9\u8D26\u53F7",
                "\u5BF9\u65B9\u8D26\u6237",
                "\u5BF9\u624B\u8D26\u53F7")));
        Set(target, nameof(FlowRecord.OppositeAccount), oppositeAccount);
        Set(target, "OppositeAccountNum", oppositeAccount);
        Set(target, "CounterpartyAccount", oppositeAccount);
        Set(target, "CounterpartyCardAccount", oppositeAccount);
        Set(target, "OpponentAccount", oppositeAccount);
        Set(target, "RecipientAccount", oppositeAccount);
        Set(target, "OtherAccount", oppositeAccount);

        var oppositeBank = NormalizeSingleLinePrintText(FirstNotBlank(
            source.OppositeBank,
            GetValue(values, nameof(FlowRecord.OppositeBank)),
            GetFlowExtraFieldValue(context.Bank, source, values, "\u5BF9\u65B9\u5F00\u6237\u884C", "\u5BF9\u65B9\u94F6\u884C")));
        Set(target, nameof(FlowRecord.OppositeBank), oppositeBank);
        Set(target, "CounterpartyBank", oppositeBank);

        var remark = NormalizeSingleLinePrintText(FirstNotBlank(
            source.Remark,
            GetValue(values, nameof(FlowRecord.Remark)),
            source.TradeExplain,
            GetValue(values, nameof(FlowRecord.TradeExplain)),
            GetFlowExtraFieldValue(context.Bank, source, values, "\u9644\u8A00", "\u5907\u6CE8")));
        Set(target, nameof(FlowRecord.Remark), remark);
        Set(target, nameof(FlowRecord.TradeExplain), remark);
        Set(target, nameof(FlowRecord.SubAccountNum), remark);
        Set(target, "RemarkText", remark);
        Set(target, "Postscript", remark);
    }

    private static void MoveAgriculturalPaperLongDetailToWideField(
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var rawWideDetail = GetAgriculturalPaperLongDetailCandidates(source, values, target)
            .Select(NormalizeSingleLinePrintText)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .FirstOrDefault(LooksLikeLongPaperDetail);
        if (string.IsNullOrWhiteSpace(rawWideDetail))
        {
            return;
        }

        var safeWideDetail = NormalizeSingleLinePrintText(rawWideDetail);
        SetAgriculturalPaperWideDetail(target, safeWideDetail);
        RestoreAgriculturalPaperMainRowRemark(source, values, target);
        RestoreAgriculturalPaperCounterpartyFields(source, values, target);

        ClearAgriculturalPaperNarrowDetailFields(target);
        ClearAgriculturalPaperUnsafeLongTextFields(target, rawWideDetail, safeWideDetail);
    }

    private static void NormalizeAgriculturalPaperPaperRowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var longDetail = GetAgriculturalPaperLongDetailCandidates(source, values, target)
            .Select(NormalizeSingleLinePrintText)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .FirstOrDefault(LooksLikeLongPaperDetail);
        var oppositeUsername = NormalizeSingleLinePrintText(FirstNotBlank(
            source.OppositeUsername,
            GetValue(values, nameof(FlowRecord.OppositeUsername)),
            GetValue(values, "OppositeUserName"),
            GetValue(values, "OppositeName"),
            GetValue(values, "CounterpartyName"),
            ReadStringProperty(target, nameof(FlowRecord.OppositeUsername), string.Empty)));
        var oppositeAccount = NormalizeSingleLinePrintText(FirstNotBlank(
            source.OppositeAccount,
            GetValue(values, nameof(FlowRecord.OppositeAccount)),
            GetValue(values, "OppositeAccountNum"),
            GetValue(values, "CounterpartyAccount"),
            GetValue(values, "OtherAccount"),
            ReadStringProperty(target, nameof(FlowRecord.OppositeAccount), string.Empty)));
        var subAccountToken = ExtractAgriculturalPaperAccountToken(
            source.SubAccountNum,
            GetValue(values, nameof(FlowRecord.SubAccountNum)),
            ReadStringProperty(target, nameof(FlowRecord.SubAccountNum), string.Empty),
            oppositeAccount);

        var paperSubrowDetail = NormalizeSingleLinePrintText(FirstNotBlank(
            source.Remark,
            GetValue(values, nameof(FlowRecord.Remark)),
            source.TradeExplain,
            GetValue(values, nameof(FlowRecord.TradeExplain)),
            longDetail));
        var routeCounterpartyThroughDetail = ShouldRouteAgriculturalPaperCounterpartyThroughDetail(
            context,
            oppositeUsername);
        if (!string.IsNullOrWhiteSpace(oppositeUsername))
        {
            var printableOppositeUsername = ShouldPreserveFullAgriculturalPaperCounterpartyName(context)
                ? oppositeUsername
                : LimitAgriculturalPaperSubrowText(oppositeUsername);
            Set(
                target,
                nameof(FlowRecord.OppositeUsername),
                PrepareAgriculturalPaperCounterpartyText(printableOppositeUsername));
        }

        if (!string.IsNullOrWhiteSpace(subAccountToken))
        {
            Set(target, nameof(FlowRecord.OppositeAccount), PrepareAgriculturalPaperAccountText(subAccountToken));
        }
        else if (!string.IsNullOrWhiteSpace(oppositeAccount))
        {
            var accountToken = ExtractAgriculturalPaperAccountToken(oppositeAccount);
            Set(
                target,
                nameof(FlowRecord.OppositeAccount),
                PrepareAgriculturalPaperAccountText(
                    string.IsNullOrWhiteSpace(accountToken) ? oppositeAccount : accountToken));
        }

        RestoreAgriculturalPaperMainRowRemark(source, values, target);
        if (IsAgriculturalPersonalBasePaperTemplate(context))
        {
            ClearAgriculturalPaperDuplicateCounterpartyFields(target, oppositeUsername);
        }

        if (routeCounterpartyThroughDetail)
        {
            // The original base paper template gives the counterparty-name component
            // only 48pt and suppresses the entire value when it cannot fit.  Its
            // following detail component spans the remaining secondary row.  The base
            // template can also render short names twice when the same merchant is
            // exposed through its secondary aliases, so use that one component as the
            // single source for every base-template counterparty name.  This keeps the
            // full name and original postscript visible without changing variants 2-10.
            ClearStringProperties(
                target,
                nameof(FlowRecord.OppositeUsername),
                "OppositeUserName",
                "OppositeName",
                "CounterpartyName");
            var printablePaperSubrowDetail = AgriculturalPaperDetailContainsCounterparty(
                    paperSubrowDetail,
                    oppositeUsername)
                ? paperSubrowDetail
                : string.Join(
                    " ",
                    new[] { oppositeUsername, paperSubrowDetail }
                        .Where(text => !string.IsNullOrWhiteSpace(text))
                        .Distinct(StringComparer.Ordinal));
            Set(
                target,
                nameof(FlowRecord.Remark),
                printablePaperSubrowDetail);
        }

        ClearAgriculturalPaperNarrowDetailFields(target);
        ClearAgriculturalPaperUnsafeLongTextFields(target, longDetail ?? string.Empty);
        ClearStringProperties(target, AgriculturalPaperWideDetailPropertyNames.ToArray());
        ClearStringProperties(
            target,
            nameof(FlowRecord.Account),
            nameof(FlowRecord.AccountNum),
            nameof(FlowRecord.SubAccountNum),
            "CardNum",
            "CardNo",
            "BankAccount",
            "BankAccountNo",
            "BankCardNo");

        var tradeChannel = NormalizeAgriculturalPaperTradeChannel(FirstNotBlank(
            source.TradeChannelEn,
            GetValue(values, nameof(FlowRecord.TradeChannelEn))));
        Set(target, nameof(FlowRecord.TradeChannel), tradeChannel);
        Set(target, nameof(FlowRecord.TradeChannelEn), tradeChannel);
    }

    private static void NormalizeAgriculturalPaperMainRowFields(
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var detailParts = new List<string>();
        AddAgriculturalPaperDetailPart(
            detailParts,
            ReadFirstStringProperty(target, AgriculturalPaperWideDetailPropertyNames));

        var oppositeAccount = NormalizeSingleLinePrintText(FirstNotBlank(
            source.OppositeAccount,
            GetValue(values, nameof(FlowRecord.OppositeAccount)),
            GetValue(values, "OppositeAccountNum"),
            GetValue(values, "CounterpartyAccount"),
            GetValue(values, "OtherAccount"),
            ReadStringProperty(target, nameof(FlowRecord.OppositeAccount), string.Empty)));
        var subAccountToken = ExtractAgriculturalPaperAccountToken(
            source.SubAccountNum,
            GetValue(values, nameof(FlowRecord.SubAccountNum)),
            ReadStringProperty(target, nameof(FlowRecord.SubAccountNum), string.Empty),
            oppositeAccount);
        if (!string.IsNullOrWhiteSpace(subAccountToken))
        {
            Set(target, nameof(FlowRecord.SubAccountNum), subAccountToken);
        }

        var longDetail = GetAgriculturalPaperLongDetailCandidates(source, values, target)
            .Select(NormalizeSingleLinePrintText)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .FirstOrDefault(LooksLikeLongPaperDetail);
        AddAgriculturalPaperDetailPart(detailParts, longDetail);

        var hasWideDetail = detailParts.Count > 0;
        if (hasWideDetail)
        {
            SetAgriculturalPaperWideDetail(target, string.Join(" ", detailParts));
        }

        ClearStringProperties(
            target,
            nameof(FlowRecord.Account),
            nameof(FlowRecord.AccountNum),
            "CardNum",
            "CardNo",
            "BankAccount",
            "BankAccountNo",
            "BankCardNo");
    }

    private static string ExtractAgriculturalPaperAccountToken(params string?[] values)
    {
        foreach (var value in values)
        {
            var normalized = NormalizeSingleLinePrintText(value ?? string.Empty);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                continue;
            }

            foreach (var token in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = new string(token
                    .Where(character => char.IsLetterOrDigit(character) || character == '*' || character == '-')
                    .ToArray());
                var significantCount = candidate.Count(character => char.IsLetterOrDigit(character));
                if (candidate.Length is >= 6 and <= 32 && significantCount >= 6)
                {
                    return candidate;
                }
            }
        }

        return string.Empty;
    }

    private static bool HasWritableStringProperty(object target, IEnumerable<string> propertyNames)
    {
        var type = target.GetType();
        foreach (var propertyName in propertyNames)
        {
            var property = type.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property is { CanWrite: true } && property.PropertyType == typeof(string))
            {
                return true;
            }
        }

        return false;
    }

    private static string ReadFirstStringProperty(object target, IEnumerable<string> propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            var value = NormalizeSingleLinePrintText(ReadStringProperty(target, propertyName, string.Empty));
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return string.Empty;
    }

    private static void AddAgriculturalPaperDetailPart(ICollection<string> parts, string? value)
    {
        var normalized = NormalizeSingleLinePrintText(value ?? string.Empty);
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return;
        }

        if (!parts.Contains(normalized, StringComparer.Ordinal))
        {
            parts.Add(normalized);
        }
    }

    private static void ClearStringProperties(object target, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property is null || !property.CanWrite || property.PropertyType != typeof(string))
            {
                continue;
            }

            property.SetValue(target, string.Empty);
        }
    }

    private static IEnumerable<string> GetAgriculturalPaperLongDetailCandidates(
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        yield return source.Remark;
        yield return source.TradeExplain;
        yield return source.Usage;
        yield return source.MerchantName;

        foreach (var fieldName in new[]
                 {
                     nameof(FlowRecord.Remark),
                     nameof(FlowRecord.TradeExplain),
                     nameof(FlowRecord.Usage),
                     nameof(FlowRecord.MerchantName),
                     "TradeMemo",
                     "Description",
                     "Note",
                     "Postscript",
                     "AdditionalInfo",
                     "AttachedInfo",
                     "AppendInfo",
                     "MerchantOrderNo",
                     "MerchantOrderNum",
                     "MerchantNo"
                 })
        {
            yield return GetValue(values, fieldName) ?? string.Empty;
            yield return ReadStringProperty(target, fieldName, string.Empty);
        }

        foreach (var item in source.ExtraFields)
        {
            if (IsAgriculturalPaperLongDetailFieldName(item.Key))
            {
                yield return item.Value;
            }
        }
    }

    private static bool IsAgriculturalPaperLongDetailFieldName(string fieldName)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
        {
            return false;
        }

        return fieldName.Contains("\u5907\u6CE8", StringComparison.Ordinal)
            || fieldName.Contains("\u9644\u8A00", StringComparison.Ordinal)
            || fieldName.Contains("\u7559\u8A00", StringComparison.Ordinal)
            || fieldName.Contains("\u8BF4\u660E", StringComparison.Ordinal)
            || fieldName.Contains("\u7528\u9014", StringComparison.Ordinal)
            || fieldName.Contains("\u5546\u6237", StringComparison.Ordinal)
            || fieldName.Contains("\u5546\u5BB6", StringComparison.Ordinal)
            || fieldName.Contains("\u4EA4\u6613\u5BF9\u65B9", StringComparison.Ordinal)
            || fieldName.Contains("\u5BF9\u65B9\u6237\u540D", StringComparison.Ordinal)
            || fieldName.Contains("\u5BF9\u65B9\u540D\u79F0", StringComparison.Ordinal)
            || fieldName.Contains("\u6237\u540D", StringComparison.Ordinal);
    }

    private static void SetAgriculturalPaperWideDetail(object target, string wideDetail)
    {
        foreach (var propertyName in AgriculturalPaperWideDetailPropertyNames)
        {
            Set(target, propertyName, wideDetail);
        }
    }

    private static string PrepareAgriculturalPaperAccountText(string text)
    {
        // The vendor paper templates position the account in its own field.  Do not
        // manufacture trailing spaces here: they become visible as extra gaps before
        // the following field after the vendor renderer lays out the secondary row.
        return NormalizeAgriculturalPaperInlineDetailText(text);
    }

    private static string PrepareAgriculturalPaperCounterpartyText(string text)
    {
        // Keep the counterparty name independent from the following detail field for
        // the same reason as the account number above.
        return NormalizeAgriculturalPaperInlineDetailText(text);
    }

    private static string PrepareAgriculturalPaperDetailText(string text)
    {
        return NormalizeAgriculturalPaperInlineDetailText(text);
    }

    private static string LimitAgriculturalPaperSubrowText(string text)
    {
        // The paper template reserves 48pt for this sub-row, which holds six Chinese glyphs.
        // Keep the rendered value on one line; the source flow record remains unchanged.
        const int maximumDisplayWidth = 12;
        var value = NormalizeSingleLinePrintText(text);
        var builder = new StringBuilder(value.Length);
        var displayWidth = 0;
        foreach (var character in value)
        {
            var characterWidth = character >= '\u2E80' ? 2 : 1;
            if (displayWidth + characterWidth > maximumDisplayWidth)
            {
                break;
            }

            builder.Append(character);
            displayWidth += characterWidth;
        }

        return builder.ToString();
    }

    private static string NormalizeAgriculturalPaperInlineDetailText(string text)
    {
        return NormalizeSingleLinePrintText(text)
            .Replace("\u200B", string.Empty, StringComparison.Ordinal)
            .Trim();
    }

    private static void RestoreAgriculturalPaperMainRowRemark(
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var remark = NormalizeSingleLinePrintText(FirstNotBlank(
            source.Remark,
            GetValue(values, nameof(FlowRecord.Remark))));
        Set(target, nameof(FlowRecord.Remark), remark);
    }

    private static void RestoreAgriculturalPaperCounterpartyFields(
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var oppositeUsername = FirstNotBlank(
            source.OppositeUsername,
            GetValue(values, nameof(FlowRecord.OppositeUsername)),
            GetValue(values, "OppositeUserName"),
            GetValue(values, "OppositeName"),
            GetValue(values, "CounterpartyName"));
        if (!string.IsNullOrWhiteSpace(oppositeUsername))
        {
            Set(target, nameof(FlowRecord.OppositeUsername), NormalizeSingleLinePrintText(oppositeUsername));
        }

        var oppositeAccount = FirstNotBlank(
            source.OppositeAccount,
            GetValue(values, nameof(FlowRecord.OppositeAccount)),
            GetValue(values, "CounterpartyAccount"),
            GetValue(values, "OtherAccount"));
        if (!string.IsNullOrWhiteSpace(oppositeAccount))
        {
            var accountToken = ExtractAgriculturalPaperAccountToken(oppositeAccount);
            Set(
                target,
                nameof(FlowRecord.OppositeAccount),
                string.IsNullOrWhiteSpace(accountToken)
                    ? NormalizeSingleLinePrintText(oppositeAccount)
                    : accountToken);
        }
    }

    private static void ClearAgriculturalPaperNarrowDetailFields(object target)
    {
        foreach (var propertyName in new[]
                 {
                     nameof(FlowRecord.TradeExplain),
                     nameof(FlowRecord.Usage),
                     nameof(FlowRecord.MerchantName),
                     nameof(FlowRecord.OppositeBank),
                     "MerchantOrderNo",
                     "MerchantOrderNum",
                     "MerchantNo"
                 })
        {
            ClearStringPropertyIfLongPaperDetail(target, propertyName);
        }
    }

    private static void ClearAgriculturalPaperDuplicateCounterpartyFields(
        object target,
        string oppositeUsername)
    {
        var normalizedCounterparty = NormalizeSingleLinePrintText(oppositeUsername);
        if (string.IsNullOrWhiteSpace(normalizedCounterparty))
        {
            return;
        }

        foreach (var propertyName in new[]
                 {
                     nameof(FlowRecord.Remark),
                     nameof(FlowRecord.TradeExplain),
                     nameof(FlowRecord.Usage),
                     nameof(FlowRecord.MerchantName),
                     nameof(FlowRecord.OppositeBank),
                     "RemarkText",
                     "Postscript",
                     "AdditionalInfo",
                     "AttachedInfo",
                     "AppendInfo",
                     "MerchantOrderNo",
                     "MerchantOrderNum",
                     "MerchantNo"
                 })
        {
            var current = NormalizeSingleLinePrintText(
                ReadStringProperty(target, propertyName, string.Empty));
            if (string.Equals(current, normalizedCounterparty, StringComparison.Ordinal))
            {
                Set(target, propertyName, string.Empty);
            }
        }
    }

    private static bool AgriculturalPaperDetailContainsCounterparty(
        string detail,
        string oppositeUsername)
    {
        var normalizedDetail = NormalizeSingleLinePrintText(detail);
        var normalizedCounterparty = NormalizeSingleLinePrintText(oppositeUsername);
        if (string.IsNullOrWhiteSpace(normalizedDetail)
            || string.IsNullOrWhiteSpace(normalizedCounterparty))
        {
            return false;
        }

        if (normalizedDetail.Contains(normalizedCounterparty, StringComparison.Ordinal))
        {
            return true;
        }

        const int minimumSuffixLength = 5;
        for (var length = Math.Min(normalizedCounterparty.Length, 12);
             length >= minimumSuffixLength;
             length--)
        {
            var suffix = normalizedCounterparty[^length..];
            if (suffix.Any(character => character >= '\u2E80')
                && normalizedDetail.Contains(suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void ClearAgriculturalPaperUnsafeLongTextFields(object target, params string[] unsafeTexts)
    {
        var normalizedUnsafeTexts = unsafeTexts
            .Select(NormalizeSingleLinePrintText)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        foreach (var property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.PropertyType != typeof(string))
            {
                continue;
            }

            if (AgriculturalPaperWideDetailPropertyNames.Contains(property.Name))
            {
                continue;
            }

            if (string.Equals(property.Name, nameof(FlowRecord.Remark), StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(property.Name, nameof(FlowRecord.OppositeUsername), StringComparison.Ordinal)
                || string.Equals(property.Name, nameof(FlowRecord.OppositeAccount), StringComparison.Ordinal))
            {
                continue;
            }

            var text = property.GetValue(target) as string;
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var normalizedText = NormalizeSingleLinePrintText(text);
            if (normalizedUnsafeTexts.Any(unsafeText => string.Equals(normalizedText, unsafeText, StringComparison.Ordinal))
                || LooksLikeLongPaperDetail(normalizedText))
            {
                property.SetValue(target, string.Empty);
            }
        }
    }

    private static bool LooksLikeLongPaperDetail(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalizedText = NormalizeSingleLinePrintText(text);
        if (normalizedText.Length < 20)
        {
            return false;
        }

        var consecutiveLettersOrDigits = 0;
        foreach (var character in normalizedText)
        {
            if (char.IsLetterOrDigit(character))
            {
                consecutiveLettersOrDigits++;
                if (consecutiveLettersOrDigits >= 12)
                {
                    return true;
                }
            }
            else
            {
                consecutiveLettersOrDigits = 0;
            }
        }

        return false;
    }

    private static void ClearStringPropertyIfLongPaperDetail(object target, string propertyName)
    {
        var current = NormalizeSingleLinePrintText(ReadStringProperty(target, propertyName, string.Empty));
        if (LooksLikeLongPaperDetail(current))
        {
            Set(target, propertyName, string.Empty);
        }
    }

    private static string ReadStringProperty(object target, string propertyName, string fallback)
    {
        var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        var value = property?.GetValue(target);
        var text = Convert.ToString(value, CultureInfo.CurrentCulture);
        return string.IsNullOrWhiteSpace(text) ? fallback : text;
    }

    private static bool IsAgriculturalBankPersonalPaperTemplate(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        var bankName = context.Bank.Name ?? string.Empty;
        var isAgriculturalBank = context.Bank.Id == 11
            || context.Template.BankId == 11
            || context.Template.VendorBankId == 55
            || bankName.Contains("\u519C\u884C", StringComparison.Ordinal)
            || templateName.Contains("\u519C\u884C", StringComparison.Ordinal);
        var isPersonalPaper = templateName.Contains("\u4E2A\u4EBA", StringComparison.Ordinal)
            && templateName.Contains("\u7EB8\u8D28\u7248", StringComparison.Ordinal);

        return isAgriculturalBank && isPersonalPaper;
    }

    private static bool ShouldPreserveFullAgriculturalPaperCounterpartyName(PrintRenderContext context)
    {
        return IsAgriculturalBankPersonalPaperTemplate(context)
            && context.Template.Name is "农行个人纸质版" or "农行个人纸质版7" or "农行个人纸质版8" or "农行个人纸质版10";
    }

    private static bool ShouldRouteAgriculturalPaperCounterpartyThroughDetail(
        PrintRenderContext context,
        string oppositeUsername)
    {
        return IsAgriculturalPersonalBasePaperTemplate(context)
            && !string.IsNullOrWhiteSpace(oppositeUsername);
    }

    private static bool IsAgriculturalPersonalBasePaperTemplate(PrintRenderContext context)
    {
        return string.Equals(context.Template.Name, "农行个人纸质版", StringComparison.Ordinal)
            && IsAgriculturalBankPersonalPaperTemplate(context);
    }

    private static bool IsAgriculturalBankPersonalElectronicTemplate(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        var bankName = context.Bank.Name ?? string.Empty;
        var isAgriculturalBank = context.Bank.Id == 11
            || context.Template.BankId == 11
            || context.Template.VendorBankId == 55
            || bankName.Contains("农行", StringComparison.Ordinal)
            || bankName.Contains("农业", StringComparison.Ordinal);
        var isPersonalElectronic = templateName.Contains("个人", StringComparison.Ordinal)
            && templateName.Contains("电子版", StringComparison.Ordinal);

        return isAgriculturalBank && isPersonalElectronic;
    }

    private static bool IsAgriculturalPersonalLatestElectronicTemplate(PrintRenderContext context)
    {
        var templateName = context.Template.Name ?? string.Empty;
        return context.Bank.Type == BankTypes.Personal
            && IsAgriculturalBankPersonalElectronicTemplate(context)
            && (string.Equals(templateName, "农行个人电子版（最新）", StringComparison.Ordinal)
                || string.Equals(templateName, "农行个人电子版（最新版）", StringComparison.Ordinal));
    }

    private static void NormalizeAgriculturalElectronicFlowFields(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values,
        object target)
    {
        var counterpartyName = NormalizeSingleLinePrintText(ReadStringProperty(
            target,
            nameof(FlowRecord.OppositeUsername),
            string.Empty));
        var hasNoCounterparty = string.IsNullOrWhiteSpace(counterpartyName)
            || string.Equals(counterpartyName, "--", StringComparison.Ordinal);
        var channel = NormalizeAgriculturalElectronicTradeChannel(FirstNotBlank(
            source.TradeChannel,
            GetValue(values, nameof(FlowRecord.TradeChannel))));
        // Keep a missing counterparty as "--" even in templates that can fall back to the account.
        Set(target, nameof(FlowRecord.OppositeUsername), hasNoCounterparty ? "--" : counterpartyName);
        if (hasNoCounterparty)
        {
            Set(target, nameof(FlowRecord.OppositeAccount), string.Empty);
        }
        Set(target, nameof(FlowRecord.TradeChannel), channel);
        Set(target, nameof(FlowRecord.TradeChannelEn), channel);
        if (IsAgriculturalPersonalLatestElectronicTemplate(context)
            && source.IsDocumentImported
            && source.AccountTime is { TimeOfDay: var timeOfDay }
            && timeOfDay == TimeSpan.Zero)
        {
            // The vendor template derives both date and time from AccountTime.
            // ABC represents an empty source time as midnight. Some records saved
            // by older import versions also retain a raw "000000" value; do not
            // mistake that placeholder for a time that should be printed.
            Set(target, nameof(FlowRecord.CashCheck), AgriculturalPersonalImportedBlankTimeMarker);
        }
    }

    private static void PrepareAgriculturalElectronicVersion2Counterparties(
        PrintRenderContext context,
        string vendorTemplateName,
        IList records)
    {
        if (vendorTemplateName != "农行个人电子版2"
            || !IsAgriculturalBankPersonalElectronicTemplate(context))
        {
            return;
        }

        // This native template truncates the name to 16 characters. Its account fallback
        // prints the whole value in the same cell. Use it only on the transient render rows.
        foreach (var record in records)
        {
            var counterparty = ReadStringProperty(record, nameof(FlowRecord.OppositeUsername), string.Empty);
            if (counterparty.Length > 16)
            {
                Set(record, nameof(FlowRecord.OppositeAccount), counterparty);
                Set(record, nameof(FlowRecord.OppositeUsername), string.Empty);
            }
        }
    }

    private static string NormalizeAgriculturalElectronicTradeChannel(string value)
    {
        var channel = NormalizeSingleLinePrintText(value);
        if (string.Equals(channel, "商户资金结算NormalT0", StringComparison.OrdinalIgnoreCase))
        {
            return "商户资金结算N";
        }

        if (Regex.IsMatch(channel, @"^360贷款ABCA\d+$"))
        {
            return "360贷款ABCA";
        }

        // This hard-coded vendor template places the log number and channel in one 84pt row.
        return LimitAgriculturalElectronicChannel(channel);
    }

    private static string NormalizeAgriculturalPaperTradeChannel(string value)
    {
        var channel = NormalizeSingleLinePrintText(value);
        if (string.Equals(channel, "\u5546\u6237\u8D44\u91D1\u7ED3\u7B97NormalT0", StringComparison.OrdinalIgnoreCase))
        {
            return "\u5546\u6237\u8D44\u91D1\u7ED3\u7B97";
        }

        if (Regex.IsMatch(channel, @"^360\u8D37\u6B3EABCA\d+$"))
        {
            return "360\u8D37\u6B3EABCA";
        }

        return LimitAgriculturalPaperTradeChannel(channel);
    }

    private static string LimitAgriculturalPaperTradeChannel(string value)
    {
        // This paper template's channel column is the same 48pt width as its counterparty sub-row.
        return LimitSingleLinePrintText(value, 6);
    }

    private static string LimitAgriculturalElectronicChannel(string value)
    {
        const int maximumDisplayWidth = 14;
        var text = NormalizeSingleLinePrintText(value);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        var displayWidth = 0;
        foreach (var character in text)
        {
            var characterWidth = character >= '\u2E80' ? 2 : 1;
            if (displayWidth + characterWidth > maximumDisplayWidth)
            {
                break;
            }

            builder.Append(character);
            displayWidth += characterWidth;
        }

        return builder.ToString();
    }

    private static bool IsPaperPrintTemplate(PrintRenderContext context)
    {
        return (context.Template.Name ?? string.Empty).Contains("\u7EB8\u8D28\u7248", StringComparison.Ordinal);
    }

    private static void TrimTextProperty(object target, string propertyName, int maxLength)
    {
        var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (property is null || !property.CanRead || !property.CanWrite || property.PropertyType != typeof(string))
        {
            return;
        }

        var text = property.GetValue(target) as string;
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var limitedText = LimitSingleLinePrintText(text, maxLength);
        if (!string.Equals(text, limitedText, StringComparison.Ordinal))
        {
            property.SetValue(target, limitedText);
        }
    }

    private static void TrimAllStringProperties(object target, int defaultMaxLength, IReadOnlyDictionary<string, int> propertyMaxLengths)
    {
        foreach (var property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || !property.CanWrite || property.PropertyType != typeof(string))
            {
                continue;
            }

            if (property.Name.Contains("Date", StringComparison.OrdinalIgnoreCase)
                || property.Name.Contains("Time", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var text = property.GetValue(target) as string;
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            var maxLength = propertyMaxLengths.TryGetValue(property.Name, out var configuredMaxLength)
                ? configuredMaxLength
                : defaultMaxLength;
            var limitedText = LimitSingleLinePrintText(text, maxLength);
            if (!string.Equals(text, limitedText, StringComparison.Ordinal))
            {
                property.SetValue(target, limitedText);
            }
        }
    }

    private static string InsertSoftLineBreaks(string text, int runLength)
    {
        if (runLength <= 0 || string.IsNullOrEmpty(text))
        {
            return text;
        }

        text = text.Replace("\u200B", string.Empty, StringComparison.Ordinal);
        var builder = new StringBuilder(text.Length + (text.Length / runLength));
        var run = 0;
        foreach (var character in text)
        {
            builder.Append(character);

            if (char.IsWhiteSpace(character)
                || char.IsPunctuation(character)
                || char.IsSymbol(character))
            {
                run = 0;
                continue;
            }

            run++;
            if (run >= runLength)
            {
                builder.Append('\u200B');
                run = 0;
            }
        }

        return builder.ToString();
    }

    private static string InsertHardLineBreaks(string text, int runLength)
    {
        if (runLength <= 0 || string.IsNullOrEmpty(text))
        {
            return text;
        }

        var normalized = text.Replace("\u200B", string.Empty, StringComparison.Ordinal);
        var builder = new StringBuilder(normalized.Length + (normalized.Length / runLength));
        var run = 0;
        foreach (var character in normalized)
        {
            builder.Append(character);

            if (char.IsWhiteSpace(character)
                || char.IsPunctuation(character)
                || char.IsSymbol(character))
            {
                run = 0;
                continue;
            }

            run++;
            if (run >= runLength)
            {
                builder.Append('\n');
                run = 0;
            }
        }

        return builder.ToString().TrimEnd('\n');
    }

    private static string LimitSingleLinePrintText(string text, int maxLength)
    {
        var normalizedText = NormalizeSingleLinePrintText(text);
        if (maxLength <= 0 || normalizedText.Length <= maxLength)
        {
            return normalizedText;
        }

        return normalizedText[..maxLength];
    }

    private static string NormalizeSingleLinePrintText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var normalized = text.Normalize(NormalizationForm.FormKC);
        var builder = new StringBuilder(normalized.Length);
        var previousWasSpace = false;
        foreach (var character in normalized)
        {
            if (char.GetUnicodeCategory(character) == UnicodeCategory.Format)
            {
                continue;
            }

            if (char.IsControl(character) || char.IsWhiteSpace(character))
            {
                if (!previousWasSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                    previousWasSpace = true;
                }

                continue;
            }

            builder.Append(character);
            previousWasSpace = false;
        }

        return builder.ToString().Trim();
    }

    private static string ResolveVendorOppositeAccount(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values)
    {
        var value = GetValue(values, nameof(FlowRecord.OppositeAccount)) ?? string.Empty;
        if (IsIcbcPersonalPrintContext(context))
        {
            return GetValue(CreateIcbcPersonalPrintValues(context.Bank, source), nameof(FlowRecord.OppositeAccount)) ?? string.Empty;
        }

        if (source.IsDocumentImported && IsBankOfChina(context.Bank))
        {
            return PreserveHorizontalPrintSpacing(value);
        }

        return source.IsDocumentImported || IsAgriculturalBankPersonalPaperTemplate(context)
            ? NormalizeSingleLinePrintText(value)
            : NormalizePrintNumber(context, value);
    }

    private static string PreserveHorizontalPrintSpacing(string text)
    {
        return (text ?? string.Empty)
            .Normalize(NormalizationForm.FormKC)
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();
    }

    private static string GetFlowExtraFieldValue(Bank bank, FlowRecord source, IReadOnlyDictionary<string, object?> values, params string[] columnNames)
    {
        foreach (var columnName in columnNames)
        {
            if (values.TryGetValue(columnName, out var directValue))
            {
                var directText = Convert.ToString(directValue, CultureInfo.CurrentCulture);
                if (!string.IsNullOrWhiteSpace(directText))
                {
                    return directText;
                }
            }

            if (TryGetExtraFieldValue(source, columnName, out var extraValue))
            {
                return extraValue;
            }
        }

        if (bank.FlowColumns.Count == 0 || source.ExtraFields.Count == 0)
        {
            return string.Empty;
        }

        var wantedNames = columnNames.ToHashSet(StringComparer.Ordinal);
        var flowColumnIndex = 0;
        foreach (var column in bank.FlowColumns)
        {
            var columnName = column.Name ?? string.Empty;
            if (string.Equals(columnName, "ID", StringComparison.Ordinal)
                || string.Equals(column.Field, nameof(FlowRecord.Index), StringComparison.Ordinal))
            {
                continue;
            }

            if (wantedNames.Contains(columnName))
            {
                var legacyKey = CreateLegacyFlowRecordExtraFieldPath(bank.Name, columnName, flowColumnIndex);
                if (TryGetExtraFieldValue(source, legacyKey, out var value))
                {
                    return value;
                }
            }

            flowColumnIndex++;
        }

        return string.Empty;
    }

    private static void SetValueIfBlank(Dictionary<string, object?> values, string key, object? value)
    {
        if (IsValuePresent(values, key))
        {
            return;
        }

        var text = Convert.ToString(value, CultureInfo.CurrentCulture);
        if (!string.IsNullOrWhiteSpace(text))
        {
            values[key] = value;
        }
    }

    private static bool IsValuePresent(IReadOnlyDictionary<string, object?> values, string key)
    {
        return values.TryGetValue(key, out var value)
            && !string.IsNullOrWhiteSpace(Convert.ToString(value, CultureInfo.CurrentCulture));
    }

    private static string CreateLegacyFlowRecordExtraFieldPath(string bankName, string columnName, int columnIndex)
    {
        var raw = $"{bankName}|FlowRecord|{columnIndex}|{columnName}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return $"FlowField_{Convert.ToHexString(hash)[..12]}";
    }

    private static bool TryGetExtraFieldValue(FlowRecord source, string key, out string value)
    {
        if (source.ExtraFields.TryGetValue(key, out value!) && !string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var bracketedKey = key.StartsWith("[", StringComparison.Ordinal) ? key : $"[{key}]";
        if (!string.Equals(bracketedKey, key, StringComparison.Ordinal)
            && source.ExtraFields.TryGetValue(bracketedKey, out value!)
            && !string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var unbracketedKey = key.Trim('[', ']');
        if (!string.Equals(unbracketedKey, key, StringComparison.Ordinal)
            && source.ExtraFields.TryGetValue(unbracketedKey, out value!)
            && !string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static void Set(object target, string propertyName, object? value)
    {
        var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (property is null || !property.CanWrite)
        {
            return;
        }

        Set(target, property, value);
    }

    private static void SetVendorStringNotNull(object target, string propertyName, string? value)
    {
        try
        {
            var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property?.CanWrite == true && property.PropertyType == typeof(string))
            {
                property.SetValue(target, value ?? string.Empty);
            }
        }
        catch
        {
            // Vendor models differ by release; an absent optional alias is harmless.
        }
    }

    private static void SetPrintFieldAlias(object target, string fieldName, string value)
    {
        if (string.IsNullOrWhiteSpace(fieldName) || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var normalizedFieldName = NormalizeFieldName(fieldName);
        Set(target, normalizedFieldName, value);
        SetExtraFieldValue(target, normalizedFieldName, value);
        SetExtraFieldValue(target, $"[{normalizedFieldName}]", value);
    }

    private static void SetExactPrintFieldAlias(object target, string fieldName, string value)
    {
        if (string.IsNullOrWhiteSpace(fieldName))
        {
            return;
        }

        var normalizedFieldName = NormalizeFieldName(fieldName);
        Set(target, normalizedFieldName, value);
        SetExtraFieldValue(target, normalizedFieldName, value, allowBlank: true);
        SetExtraFieldValue(target, $"[{normalizedFieldName}]", value, allowBlank: true);
    }

    private static void SetExtraFieldValue(object target, string key, string value, bool allowBlank = false)
    {
        if (string.IsNullOrWhiteSpace(key) || (!allowBlank && string.IsNullOrWhiteSpace(value)))
        {
            return;
        }

        var property = target.GetType().GetProperty(nameof(FlowRecord.ExtraFields), BindingFlags.Public | BindingFlags.Instance)
            ?? target.GetType().GetProperty("ExtraFields", BindingFlags.Public | BindingFlags.Instance);
        if (property is null)
        {
            return;
        }

        var extraFields = property.CanRead ? property.GetValue(target) : null;
        if (extraFields is null && property.CanWrite)
        {
            extraFields = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                property.SetValue(target, extraFields);
            }
            catch
            {
                extraFields = null;
            }
        }

        if (extraFields is IDictionary dictionary)
        {
            try
            {
                dictionary[key] = value;
            }
            catch
            {
                // Some vendor types expose read-only or strongly typed dictionaries; ignore unsupported aliases.
            }
        }
    }

    private static void SetTargetValueIfBlank(object target, string propertyName, object? value)
    {
        if (string.IsNullOrWhiteSpace(Convert.ToString(value, CultureInfo.CurrentCulture)))
        {
            return;
        }

        var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (property is null || !property.CanWrite)
        {
            return;
        }

        var current = Convert.ToString(property.GetValue(target), CultureInfo.CurrentCulture);
        if (!string.IsNullOrWhiteSpace(current))
        {
            return;
        }

        Set(target, property, value);
    }

    private static void ApplyLocalPdfConfigToVendorConfig(object? vendorConfig, PrintPdfConfig? localConfig, int pageRows)
    {
        if (vendorConfig is null || localConfig is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(localConfig.Name))
        {
            Set(vendorConfig, "Name", localConfig.Name);
        }

        var rowCount = localConfig.RowCount > 0 ? localConfig.RowCount : pageRows;
        if (rowCount > 0)
        {
            Set(vendorConfig, "RowCount", rowCount);
        }

        var tableHeight = localConfig.TableHeight > 0 ? localConfig.TableHeight : pageRows;
        if (tableHeight > 0)
        {
            Set(vendorConfig, "TableHight", tableHeight);
        }

        Set(vendorConfig, "MarginLeft", localConfig.MarginLeft);
        Set(vendorConfig, "MarginTop", localConfig.MarginTop);
        Set(vendorConfig, "MarginRight", localConfig.MarginRight);
        Set(vendorConfig, "MarginBottom", localConfig.MarginBottom);
        Set(vendorConfig, "FontFamily", localConfig.FontFamily);
        Set(vendorConfig, "TabSize", localConfig.TabSize);
        Set(vendorConfig, "ColumnMinHeight", localConfig.ColumnMinHeight);
        Set(vendorConfig, "FirstPageOffset", localConfig.FirstPageOffset);
        Set(vendorConfig, "Desc", localConfig.Descending);
        Set(vendorConfig, "ZhangLeft", localConfig.SealLeft);
        Set(vendorConfig, "ZhangTop", localConfig.SealTop);
        Set(vendorConfig, "ZhangRight", localConfig.SealRight);
        Set(vendorConfig, "ZhangBottom", localConfig.SealBottom);
        Set(vendorConfig, "ZhangSize", localConfig.SealWidth);
        if (localConfig.Columns.Count > 0)
        {
            ApplyLocalPdfColumns(vendorConfig, localConfig.Columns);
        }
    }

    private static void ApplyLocalPdfColumns(object vendorConfig, IReadOnlyList<PrintPdfColumn> localColumns)
    {
        var property = vendorConfig.GetType().GetProperty("PdfColumns", BindingFlags.Public | BindingFlags.Instance);
        if (property?.GetValue(vendorConfig) is not IList vendorColumns || vendorColumns.Count == 0)
        {
            return;
        }

        var usedIndexes = new HashSet<int>();
        for (var index = 0; index < localColumns.Count; index++)
        {
            var localColumn = localColumns[index];
            var targetIndex = FindVendorPdfColumnIndex(vendorColumns, localColumn.Name, usedIndexes);
            if (targetIndex < 0 && index < vendorColumns.Count && !usedIndexes.Contains(index))
            {
                targetIndex = index;
            }

            if (targetIndex < 0 || vendorColumns[targetIndex] is not { } vendorColumn)
            {
                continue;
            }

            usedIndexes.Add(targetIndex);
            Set(vendorColumn, "Name", NormalizeVendorPdfColumnName(localColumn.Name));
            Set(vendorColumn, "ColumnWidth", localColumn.Width);
            Set(vendorColumn, "FontSize", localColumn.FontSize);
            Set(vendorColumn, "FontFamily", localColumn.FontFamily);
            Set(vendorColumn, "LineHeight", localColumn.LineHeight);
        }
    }

    private static string NormalizeVendorPdfColumnName(string name)
    {
        return string.Equals(name, "\u5BF9\u624B\u673A\u8D2D", StringComparison.Ordinal)
            ? "\u5BF9\u624B\u673A\u6784"
            : name;
    }

    private static int FindVendorPdfColumnIndex(IList vendorColumns, string name, ISet<int> usedIndexes)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return -1;
        }

        for (var index = 0; index < vendorColumns.Count; index++)
        {
            if (usedIndexes.Contains(index) || vendorColumns[index] is not { } item)
            {
                continue;
            }

            var vendorName = Convert.ToString(GetPropertyValue(item, "Name"), CultureInfo.CurrentCulture);
            if (string.Equals(vendorName, name, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static object? GetPropertyValue(object target, string propertyName)
    {
        return target.GetType()
            .GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)
            ?.GetValue(target);
    }

    private static void PrimeVendorDynamicImageCache(Assembly assembly, string vendorDir)
    {
        try
        {
            var runtimeAssemblies = CollectRuntimeAssemblies(assembly);
            var types = GetRuntimeTypes(runtimeAssemblies).ToList();
            var dynamicImageTypes = types.Where(type =>
                type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Any(field => field.FieldType == typeof(byte[]))
                && type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Any(field => field.FieldType == typeof(byte[][]))
                && type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Any(constructor =>
                {
                    var parameters = constructor.GetParameters();
                    return parameters.Length >= 1
                        && IsVendorPdfConfigType(parameters[0].ParameterType);
                }))
                .ToList();
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                Console.WriteLine($"[PrintBridge] dynamic image candidates: {dynamicImageTypes.Count}");
            }

            if (dynamicImageTypes.Count == 0)
            {
                return;
            }

            var resourceName = ResolveVendorString(runtimeAssemblies, -659841973);
            if (string.IsNullOrWhiteSpace(resourceName))
            {
                resourceName = "alipay.png";
            }

            var imagePath = ResolveVendorImagePath(vendorDir, resourceName);
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                Console.WriteLine($"[PrintBridge] dynamic image resource: {resourceName}; path={imagePath}; exists={File.Exists(imagePath)}");
            }

            if (!File.Exists(imagePath))
            {
                return;
            }

            var imageBytes = File.ReadAllBytes(imagePath);
            var slices = CreateVendorImageSlices(imageBytes, 5);
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                Console.WriteLine($"[PrintBridge] dynamic image bytes={imageBytes.Length}; slices={(slices is null ? "<null>" : string.Join(",", slices.Select(slice => slice.Length.ToString(CultureInfo.InvariantCulture))))}");
            }

            if (slices is null)
            {
                return;
            }

            foreach (var dynamicImageType in dynamicImageTypes)
            {
                var sourceField = dynamicImageType
                    .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    .FirstOrDefault(field => field.FieldType == typeof(byte[]));
                var sliceField = dynamicImageType
                    .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    .FirstOrDefault(field => field.FieldType == typeof(byte[][]));
                if (sourceField is null || sliceField is null)
                {
                    continue;
                }

                if (sliceField.GetValue(null) is byte[][] cachedSlices
                    && cachedSlices.Length >= 5
                    && cachedSlices.Take(5).All(slice => slice is { Length: > 0 }))
                {
                    continue;
                }

                sourceField.SetValue(null, imageBytes);
                sliceField.SetValue(null, slices);

                if (IsPrintBridgeDebugEnabledGlobal())
                {
                    var sourceLength = sourceField.GetValue(null) is byte[] sourceBytes ? sourceBytes.Length.ToString(CultureInfo.InvariantCulture) : "<null>";
                    var sliceLengths = sliceField.GetValue(null) is byte[][] sliceBytes
                        ? string.Join(",", sliceBytes.Select(slice => slice?.Length.ToString(CultureInfo.InvariantCulture) ?? "<null>"))
                        : "<null>";
                    Console.WriteLine($"[PrintBridge] primed dynamic image: {dynamicImageType.FullName}; source={sourceLength}; slices={sliceLengths}");
                }
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }

            // This cache only supports a subset of vendor QuestPDF templates.
            // A failed warm-up should not block templates that do not use it.
        }
    }

    private static string? ResolveVendorString(IEnumerable<Assembly> assemblies, int key)
    {
        foreach (var assembly in assemblies.Distinct())
        {
            try
            {
                var method = GetLoadableTypes(assembly)
                    .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                    .FirstOrDefault(method =>
                        method.ReturnType == typeof(string)
                        && method.GetParameters() is [{ ParameterType: var parameterType }]
                        && parameterType == typeof(int));
                if (method?.Invoke(null, [key]) is string text && !string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private static string ResolveVendorImagePath(string vendorDir, string resourceName)
    {
        var normalizedName = resourceName
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);
        var candidates = new[]
        {
            Path.Combine(vendorDir, normalizedName),
            Path.Combine(vendorDir, "static", "bank", normalizedName),
            Path.Combine(vendorDir, "alipay.png"),
            Path.Combine(vendorDir, "static", "bank", "alipay.png")
        };

        return candidates.FirstOrDefault(File.Exists) ?? candidates[^1];
    }

    private static byte[][]? CreateVendorImageSlices(byte[] imageBytes, int count)
    {
        if (count <= 0)
        {
            return null;
        }

        try
        {
            var slices = new byte[count][];
            using var stream = new MemoryStream(imageBytes);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.FirstOrDefault();
            if (frame is null || frame.PixelWidth <= 0 || frame.PixelHeight <= 0)
            {
                return null;
            }

            for (var index = 0; index < count; index++)
            {
                var left = frame.PixelWidth * index / count;
                var right = frame.PixelWidth * (index + 1) / count;
                var width = Math.Max(1, right - left);
                var crop = new CroppedBitmap(frame, new Int32Rect(left, 0, width, frame.PixelHeight));
                crop.Freeze();

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(crop));
                using var output = new MemoryStream();
                encoder.Save(output);
                slices[index] = output.ToArray();
            }

            return slices;
        }
        catch
        {
            return null;
        }
    }

    private static void Set(object target, PropertyInfo property, object? value)
    {
        try
        {
            var converted = ConvertValue(value, property.PropertyType);
            property.SetValue(target, converted);
        }
        catch
        {
            // Vendor models are intentionally populated best-effort because bank
            // templates differ. Missing or incompatible optional fields are ignored.
        }
    }

    private static object? ConvertValue(object? value, Type propertyType)
    {
        var targetType = Nullable.GetUnderlyingType(propertyType) ?? propertyType;
        if (value is null)
        {
            return Nullable.GetUnderlyingType(propertyType) is null && propertyType.IsValueType
                ? Activator.CreateInstance(propertyType)
                : null;
        }

        if (value is string text && string.IsNullOrWhiteSpace(text))
        {
            return Nullable.GetUnderlyingType(propertyType) is null && propertyType.IsValueType
                ? Activator.CreateInstance(propertyType)
                : null;
        }

        if (targetType.IsInstanceOfType(value))
        {
            return value;
        }

        if (targetType == typeof(DateTime))
        {
            if (value is DateTime dateTime)
            {
                return dateTime;
            }

            return TryParseDateTime(Convert.ToString(value, CultureInfo.InvariantCulture), out var parsed)
                ? parsed
                : null;
        }

        if (targetType == typeof(bool))
        {
            if (value is bool boolean)
            {
                return boolean;
            }

            var booleanText = Convert.ToString(value, CultureInfo.InvariantCulture);
            return string.Equals(booleanText, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(booleanText, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(booleanText, "\u662F", StringComparison.OrdinalIgnoreCase);
        }

        if (targetType == typeof(double))
        {
            return ParseNullableDouble(value) ?? 0d;
        }

        if (targetType == typeof(decimal))
        {
            return ParseNullableDecimal(value) ?? 0m;
        }

        if (targetType.IsEnum)
        {
            return Enum.Parse(targetType, Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
        }

        return Convert.ChangeType(value, targetType, CultureInfo.InvariantCulture);
    }

    private static double? ParseNullableDouble(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is double number)
        {
            return number;
        }

        if (value is decimal decimalNumber)
        {
            return (double)decimalNumber;
        }

        var text = Convert.ToString(value, CultureInfo.InvariantCulture)?.Replace(",", string.Empty);
        return double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
            || double.TryParse(text, NumberStyles.Any, CultureInfo.GetCultureInfo("zh-CN"), out parsed)
            ? parsed
            : null;
    }

    private static decimal? ParseNullableDecimal(object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (value is decimal number)
        {
            return number;
        }

        var text = Convert.ToString(value, CultureInfo.InvariantCulture)?.Replace(",", string.Empty);
        return decimal.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
            || decimal.TryParse(text, NumberStyles.Any, CultureInfo.GetCultureInfo("zh-CN"), out parsed)
            ? parsed
            : null;
    }

    private static bool TryParseDateTime(string? value, out DateTime parsed)
    {
        var culture = CultureInfo.GetCultureInfo("zh-CN");
        var formats = new[]
        {
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd H:mm:ss",
            "yyyy-MM-ddHH:mm:ss",
            "yyyy-MM-ddH:mm:ss",
            "yyyy/M/d HH:mm:ss",
            "yyyy/M/d H:mm:ss",
            "yyyy/M/d",
            "yyyy\u5E74MM\u6708dd\u65E5 HH:mm:ss",
            "yyyy\u5E74M\u6708d\u65E5 H:mm:ss"
        };

        return DateTime.TryParseExact(value, formats, culture, DateTimeStyles.None, out parsed)
            || DateTime.TryParse(value, culture, DateTimeStyles.None, out parsed)
            || DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
    }

    private static bool IsPrintBridgeDebugEnabledGlobal()
    {
        return string.Equals(
            Environment.GetEnvironmentVariable("SPEEDEMULATOR_PRINT_BRIDGE_DEBUG"),
            "1",
            StringComparison.Ordinal);
    }

    private static void NormalizeVendorDynamicImageDocument(PrintRenderContext context, object document)
    {
        if (!IsAlipayPrintContext(context))
        {
            return;
        }

        try
        {
            foreach (var field in document.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (field.FieldType != typeof(int) || field.IsInitOnly)
                {
                    continue;
                }

                var value = (int)(field.GetValue(document) ?? 0);
                if (IsPrintBridgeDebugEnabledGlobal())
                {
                    Console.WriteLine($"[PrintBridge] document int field: {document.GetType().FullName}.{field.Name}={value}");
                }

                if (value <= 0 || value % 5 == 0)
                {
                    continue;
                }

                var normalizedValue = ((value + 4) / 5) * 5;
                field.SetValue(document, normalizedValue);
                if (IsPrintBridgeDebugEnabledGlobal())
                {
                    Console.WriteLine($"[PrintBridge] normalized dynamic image page count: {field.Name} {value}->{normalizedValue}");
                }
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }

            // Only used for vendor templates that paint a sliced background.
            // If reflection cannot adjust it, let the normal renderer surface
            // the original template error.
        }
    }

    private static void NormalizeEverbrightPersonalElectronicFooterPdf(PrintRenderContext context, string path)
    {
        if (!IsEverbrightPersonalElectronicPrintContext(context) || !File.Exists(path))
        {
            return;
        }

        try
        {
            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            if (document.PageCount <= 0)
            {
                return;
            }

            var lastPage = document.Pages[document.PageCount - 1];
            var sequence = ContentReader.ReadContent(lastPage);
            if (!TryNormalizeLastFontSizeOperator(sequence, 8, 10))
            {
                return;
            }

            lastPage.Contents.ReplaceContent(sequence);
            var tempPath = path + ".everbright-footer.tmp";
            try
            {
                document.Save(tempPath);
                document.Close();
                File.Copy(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteLocalFile(tempPath);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static void NormalizeMinshengPersonalVoucherColumns(PrintRenderContext context, string path)
    {
        if (!string.Equals(context.Bank.Name, "\u6c11\u751f", StringComparison.Ordinal)
            || !string.Equals(context.Template.Name, "\u6c11\u751f\u4e2a\u4eba\u7535\u5b50\u72483", StringComparison.Ordinal)
            || !context.Records.Any(record => record.IsDocumentImported)
            || !File.Exists(path))
        {
            return;
        }

        try
        {
            const double voucherNumberLeft = 54d;
            var records = GetVendorPrintRecords(context);
            List<List<double>> rowTopsByPage = [];
            using (var textDocument = UglyToad.PdfPig.PdfDocument.Open(path))
            {
                foreach (var page in textDocument.GetPages())
                {
                    rowTopsByPage.Add(page.GetWords()
                        // Every transaction has a date even when the vendor omits its
                        // voucher/account text. Use that stable column as the row anchor
                        // so blank interest rows cannot shift all following vouchers.
                        .Where(word => Regex.IsMatch(word.Text, @"^\d{4}/\d{2}/\d{2}$")
                            && word.BoundingBox.Left >= 96d
                            && word.BoundingBox.Left < 160d
                            && page.Height - word.BoundingBox.Top > 105d)
                        .Select(word => page.Height - word.BoundingBox.Top - 2d)
                        .OrderBy(top => top)
                        .ToList());
                }
            }

            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            var changed = false;
            var firstRecordIndex = 0;
            for (var pageIndex = 0; pageIndex < document.PageCount; pageIndex++)
            {
                if (firstRecordIndex >= records.Count)
                {
                    break;
                }

                var rowTops = pageIndex < rowTopsByPage.Count ? rowTopsByPage[pageIndex] : [];
                var pageRecordCount = Math.Min(rowTops.Count, records.Count - firstRecordIndex);
                if (pageRecordCount == 0)
                {
                    continue;
                }

                using var graphics = XGraphics.FromPdfPage(document.Pages[pageIndex], XGraphicsPdfPageOptions.Append);
                var voucherFont = new XFont("SimSun", 5.5d, XFontStyle.Regular);
                for (var rowIndex = 0; rowIndex < pageRecordCount; rowIndex++)
                {
                    var recordIndex = firstRecordIndex + rowIndex;
                    var record = records[recordIndex];
                    if (!record.IsDocumentImported)
                    {
                        continue;
                    }

                    // The vendor template always prints BankUser.Account in this column.
                    // Replace only the cell interior with the per-row PDF value, preserving
                    // all table boundaries and neighbouring transaction fields.
                    var top = rowTops[rowIndex];
                    graphics.DrawRectangle(XBrushes.White, voucherNumberLeft, top, 40d, 18d);
                    var voucherNumber = NormalizeSingleLinePrintText(record.VoucherNum);
                    if (!string.IsNullOrWhiteSpace(voucherNumber))
                    {
                        var firstLineLength = Math.Min(10, voucherNumber.Length);
                        graphics.DrawString(
                            voucherNumber[..firstLineLength],
                            voucherFont,
                            XBrushes.Black,
                            new XPoint(56d, top + 7d));
                        if (firstLineLength < voucherNumber.Length)
                        {
                            graphics.DrawString(
                                voucherNumber[firstLineLength..],
                                voucherFont,
                                XBrushes.Black,
                                new XPoint(56d, top + 15d));
                        }
                    }
                    changed = true;
                }
                firstRecordIndex += pageRecordCount;
            }

            if (changed)
            {
                document.Save(path);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static void NormalizeCcbPersonalElectronic13TableBorders(
        PrintRenderContext context,
        string path)
    {
        if (!IsCcbPersonalPrintContext(context)
            || !string.Equals(context.Template.Name, "建行个人电子版13", StringComparison.Ordinal)
            || !File.Exists(path))
        {
            return;
        }

        try
        {
            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            var changed = false;
            foreach (var page in document.Pages)
            {
                var graphicStates = page.Resources?.Elements.GetDictionary("/ExtGState");
                if (graphicStates is null)
                {
                    continue;
                }

                var tableGraphicStateNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var key in graphicStates.Elements.KeyNames)
                {
                    var graphicState = graphicStates.Elements.GetDictionary(key.Value);
                    if (graphicState is null)
                    {
                        continue;
                    }

                    var currentLineWidth = graphicState.Elements.GetReal("/LW");
                    var isOriginalTableState = currentLineWidth >= 0.9d && currentLineWidth <= 1.1d;
                    var isSharedNormalizedTableState = currentLineWidth >= 0.49d && currentLineWidth <= 0.51d;
                    if (!isOriginalTableState && !isSharedNormalizedTableState)
                    {
                        continue;
                    }

                    tableGraphicStateNames.Add(key.Value);
                }

                if (tableGraphicStateNames.Count == 0)
                {
                    continue;
                }

                var sequence = ContentReader.ReadContent(page);
                if (!TryRewriteCcbPersonalElectronic13TableBorders(
                        sequence,
                        tableGraphicStateNames))
                {
                    continue;
                }

                foreach (var tableGraphicStateName in tableGraphicStateNames)
                {
                    var graphicState = graphicStates.Elements.GetDictionary(tableGraphicStateName);
                    graphicState?.Elements.SetReal("/LW", 0.5d);
                }

                page.Contents.ReplaceContent(sequence);
                changed = true;
            }

            if (!changed)
            {
                return;
            }

            var tempPath = path + ".ccb13-table-borders.tmp";
            try
            {
                document.Save(tempPath);
                document.Close();
                File.Copy(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteLocalFile(tempPath);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static bool TryRewriteCcbPersonalElectronic13TableBorders(
        CSequence sequence,
        IReadOnlySet<string> tableGraphicStateNames)
    {
        const int expectedColumnCount = 7;
        var currentGraphicState = string.Empty;
        var graphicStateStack = new Stack<string>();
        List<(int Index, double X, double Y, double Width, double Height, double TransformX, double TransformY)> rectangles = [];

        for (var index = 0; index < sequence.Count; index++)
        {
            if (sequence[index] is not COperator operation)
            {
                continue;
            }

            switch (operation.Name)
            {
                case "q":
                    graphicStateStack.Push(currentGraphicState);
                    break;
                case "Q":
                    currentGraphicState = graphicStateStack.Count > 0
                        ? graphicStateStack.Pop()
                        : string.Empty;
                    break;
                case "gs" when operation.Operands.Count > 0 && operation.Operands[0] is CName graphicStateName:
                    currentGraphicState = graphicStateName.ToString();
                    break;
                case "re" when tableGraphicStateNames.Contains(currentGraphicState):
                    if (index + 1 >= sequence.Count
                        || sequence[index + 1] is not COperator { Name: "S" }
                        || !TryReadPdfRectangle(operation, out var rectangle)
                        || !TryReadPreviousPdfTransform(sequence, index, out var transformX, out var transformY))
                    {
                        return false;
                    }

                    rectangles.Add((
                        index,
                        rectangle.X,
                        rectangle.Y,
                        rectangle.Width,
                        rectangle.Height,
                        transformX,
                        transformY));
                    break;
            }
        }

        var columnPositions = rectangles
            .Select(rectangle => Math.Round(rectangle.TransformX, 3))
            .Distinct()
            .OrderBy(position => position)
            .ToList();
        var rowPositions = rectangles
            .Select(rectangle => Math.Round(rectangle.TransformY, 3))
            .Distinct()
            .OrderBy(position => position)
            .ToList();
        if (columnPositions.Count != expectedColumnCount
            || rowPositions.Count == 0
            || rectangles.Count != columnPositions.Count * rowPositions.Count
            || rectangles
                .Select(rectangle => (
                    Math.Round(rectangle.TransformX, 3),
                    Math.Round(rectangle.TransformY, 3)))
                .Distinct()
                .Count() != rectangles.Count)
        {
            return false;
        }

        var firstColumnPosition = columnPositions[0];
        var firstRowPosition = rowPositions[0];
        foreach (var rectangle in rectangles.OrderByDescending(rectangle => rectangle.Index))
        {
            var drawTop = Math.Abs(Math.Round(rectangle.TransformY, 3) - firstRowPosition) < 0.001d;
            var drawLeft = Math.Abs(Math.Round(rectangle.TransformX, 3) - firstColumnPosition) < 0.001d;
            var replacement = CreateReferenceStylePdfCellBorderOperations(
                rectangle.X,
                rectangle.Y,
                rectangle.Width,
                rectangle.Height,
                drawTop,
                drawLeft);

            sequence.RemoveAt(rectangle.Index + 1);
            sequence.RemoveAt(rectangle.Index);
            for (var replacementIndex = 0; replacementIndex < replacement.Count; replacementIndex++)
            {
                sequence.Insert(rectangle.Index + replacementIndex, replacement[replacementIndex]);
            }
        }

        return true;
    }

    private static bool TryReadPdfRectangle(
        COperator operation,
        out (double X, double Y, double Width, double Height) rectangle)
    {
        rectangle = default;
        if (operation.Operands.Count != 4
            || !TryReadPdfNumber(operation.Operands[0], out var x)
            || !TryReadPdfNumber(operation.Operands[1], out var y)
            || !TryReadPdfNumber(operation.Operands[2], out var width)
            || !TryReadPdfNumber(operation.Operands[3], out var height)
            || width <= 0.5d
            || height <= 0.5d)
        {
            return false;
        }

        rectangle = (x, y, width, height);
        return true;
    }

    private static bool TryReadPreviousPdfTransform(
        CSequence sequence,
        int startIndex,
        out double transformX,
        out double transformY)
    {
        transformX = 0d;
        transformY = 0d;
        for (var index = startIndex - 1; index >= 0; index--)
        {
            if (sequence[index] is not COperator operation)
            {
                continue;
            }

            if (operation.Name == "q")
            {
                return false;
            }

            if (operation.Name != "cm"
                || operation.Operands.Count != 6
                || !TryReadPdfNumber(operation.Operands[4], out transformX)
                || !TryReadPdfNumber(operation.Operands[5], out transformY))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static List<COperator> CreateReferenceStylePdfCellBorderOperations(
        double x,
        double y,
        double width,
        double height,
        bool drawTop,
        bool drawLeft)
    {
        const double halfLineWidth = 0.25d;
        List<COperator> operations =
        [
            CreatePdfIntegerContentOperator("J", 0),
            CreatePdfContentOperator("w", halfLineWidth * 2d),
            CreatePdfIntegerContentOperator("j", 0)
        ];

        if (drawTop)
        {
            AddPdfLine(
                operations,
                x,
                y + halfLineWidth,
                x + width,
                y + halfLineWidth);
        }

        AddPdfLine(
            operations,
            x + width,
            y + height - halfLineWidth,
            x,
            y + height - halfLineWidth);
        AddPdfLine(
            operations,
            x + width - halfLineWidth,
            y,
            x + width - halfLineWidth,
            y + height);

        if (drawLeft)
        {
            AddPdfLine(
                operations,
                x + halfLineWidth,
                y,
                x + halfLineWidth,
                y + height);
        }

        return operations;
    }

    private static void AddPdfLine(
        ICollection<COperator> operations,
        double startX,
        double startY,
        double endX,
        double endY)
    {
        operations.Add(CreatePdfContentOperator("m", startX, startY));
        operations.Add(CreatePdfContentOperator("l", endX, endY));
        operations.Add(CreatePdfContentOperator("S"));
    }

    private static COperator CreatePdfContentOperator(string name, params double[] operands)
    {
        var operation = OpCodes.OperatorFromName(name).Clone();
        foreach (var value in operands)
        {
            operation.Operands.Add(new CReal { Value = value });
        }

        return operation;
    }

    private static COperator CreatePdfIntegerContentOperator(string name, params int[] operands)
    {
        var operation = OpCodes.OperatorFromName(name).Clone();
        foreach (var value in operands)
        {
            operation.Operands.Add(new CInteger { Value = value });
        }

        return operation;
    }

    private static bool TryReadPdfNumber(CObject value, out double number)
    {
        switch (value)
        {
            case CInteger integer:
                number = integer.Value;
                return true;
            case CReal real:
                number = real.Value;
                return true;
            default:
                number = 0d;
                return false;
        }
    }

    private static void NormalizeBocomCorporateElectronic2CurrentPageCounts(PrintRenderContext context, string path)
    {
        if (!string.Equals(context.Bank.Name, "交行对公", StringComparison.Ordinal)
            || !string.Equals(context.Template.Name, "交行对公电子版2", StringComparison.Ordinal)
            || !File.Exists(path))
        {
            return;
        }

        try
        {
            var records = GetVendorPrintRecords(context);
            var configuredRows = context.Template.PageRows > 0
                ? context.Template.PageRows
                : context.Template.Config.RowCount;
            var pageRows = configuredRows == 22 ? 21 : Math.Max(1, configuredRows);
            List<(PdfTextBox? Debit, PdfTextBox? Credit)> pageBoxes = [];
            using (var textDocument = UglyToad.PdfPig.PdfDocument.Open(path))
            {
                foreach (var page in textDocument.GetPages())
                {
                    PdfTextBox? debit = null;
                    PdfTextBox? credit = null;
                    foreach (var word in page.GetWords())
                    {
                        if (word.Text.StartsWith("当前账单借方发生数", StringComparison.Ordinal))
                        {
                            debit = new PdfTextBox(word.Text, word.BoundingBox.Left, word.BoundingBox.Right,
                                page.Height - word.BoundingBox.Top, page.Height - word.BoundingBox.Bottom);
                        }
                        else if (word.Text.StartsWith("当前账单贷方发生数", StringComparison.Ordinal))
                        {
                            credit = new PdfTextBox(word.Text, word.BoundingBox.Left, word.BoundingBox.Right,
                                page.Height - word.BoundingBox.Top, page.Height - word.BoundingBox.Bottom);
                        }
                    }

                    pageBoxes.Add((debit, credit));
                }
            }

            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            var changed = false;
            for (var pageIndex = 0; pageIndex < document.PageCount && pageIndex < pageBoxes.Count; pageIndex++)
            {
                var pageRecords = records.Skip(pageIndex * pageRows).Take(pageRows).ToArray();
                if (pageRecords.Length == 0)
                {
                    continue;
                }

                var debitCount = pageRecords.Count(record => record.DebitAmount.HasValue && Math.Abs(record.DebitAmount.Value) > 0.005d);
                var creditCount = pageRecords.Count(record => record.CreditAmount.HasValue && Math.Abs(record.CreditAmount.Value) > 0.005d);
                using var graphics = XGraphics.FromPdfPage(document.Pages[pageIndex], XGraphicsPdfPageOptions.Append);
                changed |= ReplaceBocomCurrentPageCount(graphics, pageBoxes[pageIndex].Debit, debitCount);
                changed |= ReplaceBocomCurrentPageCount(graphics, pageBoxes[pageIndex].Credit, creditCount);
            }

            if (changed)
            {
                document.Save(path);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static bool ReplaceBocomCurrentPageCount(XGraphics graphics, PdfTextBox? box, int count)
    {
        if (box is null)
        {
            return false;
        }

        var separatorIndex = box.Value.Text.LastIndexOfAny(['：', ':']);
        var oldValue = separatorIndex >= 0 ? box.Value.Text[(separatorIndex + 1)..].Trim() : string.Empty;
        var newValue = count.ToString(CultureInfo.InvariantCulture);
        const double digitWidth = 5.4d;
        var digits = Math.Max(Math.Max(1, oldValue.Length), newValue.Length);
        var left = box.Value.Right - (Math.Max(1, oldValue.Length) * digitWidth) - 1d;
        var width = digits * digitWidth + 4d;
        graphics.DrawRectangle(XBrushes.White, left, box.Value.Top - 1d, width, box.Value.Bottom - box.Value.Top + 2d);
        graphics.DrawString(newValue, new XFont("SimSun", 7d, XFontStyle.Regular), XBrushes.Black,
            new XPoint(left + 1d, box.Value.Bottom - 1.2d));
        return true;
    }

    // The vendor template calculates header totals per page, synthesizes the global route
    // number and reads its summary from a different field. Its cell alignment is also fixed.
    // Repaint only this template from the prepared records after the native render completes.
    private static void NormalizePsbcCorporateElectronic2Pdf(PrintRenderContext context, string path)
    {
        if (!string.Equals(context.Bank.Name, "邮政对公", StringComparison.Ordinal)
            || !string.Equals(context.Template.Name, "邮政对公电子版2", StringComparison.Ordinal)
            || !File.Exists(path))
        {
            return;
        }

        try
        {
            var records = GetVendorPrintRecords(context);
            var incomeAmounts = records.Select(GetPsbcCorporateIncomeAmount).ToArray();
            var expenseAmounts = records.Select(GetPsbcCorporateExpenseAmount).ToArray();
            var incomeCount = incomeAmounts.Count(amount => amount > 0.005d);
            var expenseCount = expenseAmounts.Count(amount => amount > 0.005d);
            var incomeTotal = incomeAmounts.Sum().ToString("N2", CultureInfo.InvariantCulture);
            var expenseTotal = expenseAmounts.Sum().ToString("N2", CultureInfo.InvariantCulture);
            var incomeCountText = incomeCount.ToString(CultureInfo.InvariantCulture) + "笔";
            var expenseCountText = expenseCount.ToString(CultureInfo.InvariantCulture) + "笔";

            List<(PdfTextBox? IncomeTotal, PdfTextBox? ExpenseTotal, PdfTextBox? IncomeCount, PdfTextBox? ExpenseCount)> pageBoxes = [];
            using (var textDocument = UglyToad.PdfPig.PdfDocument.Open(path))
            {
                foreach (var page in textDocument.GetPages())
                {
                    var boxes = page.GetWords()
                        .Select(word => new PdfTextBox(
                            word.Text,
                            word.BoundingBox.Left,
                            word.BoundingBox.Right,
                            page.Height - word.BoundingBox.Top,
                            page.Height - word.BoundingBox.Bottom))
                        .ToArray();
                    pageBoxes.Add((
                        FindPsbcCorporateHeaderValue(boxes, 145d, 350d, 108d, 121d, requireDecimal: true),
                        FindPsbcCorporateHeaderValue(boxes, 530d, 780d, 108d, 121d, requireDecimal: true),
                        FindPsbcCorporateHeaderValue(boxes, 145d, 350d, 120d, 133d, requireDecimal: false),
                        FindPsbcCorporateHeaderValue(boxes, 530d, 780d, 120d, 133d, requireDecimal: false)));
                }
            }

            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            var changed = false;
            const int pageRows = 8;
            for (var pageIndex = 0; pageIndex < document.PageCount && pageIndex < pageBoxes.Count; pageIndex++)
            {
                using var graphics = XGraphics.FromPdfPage(document.Pages[pageIndex], XGraphicsPdfPageOptions.Append);
                var boxes = pageBoxes[pageIndex];
                changed |= ReplacePsbcCorporateHeaderValue(graphics, boxes.IncomeTotal, incomeTotal);
                changed |= ReplacePsbcCorporateHeaderValue(graphics, boxes.ExpenseTotal, expenseTotal);
                changed |= ReplacePsbcCorporateHeaderValue(graphics, boxes.IncomeCount, incomeCountText);
                changed |= ReplacePsbcCorporateHeaderValue(graphics, boxes.ExpenseCount, expenseCountText);
                var pageRecords = records.Skip(pageIndex * pageRows).Take(pageRows).ToArray();
                for (var rowIndex = 0; rowIndex < pageRecords.Length; rowIndex++)
                {
                    ReplacePsbcCorporateElectronic2Row(graphics, context.Bank, pageRecords[rowIndex], rowIndex);
                    changed = true;
                }
            }

            if (changed)
            {
                document.Save(path);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static double GetPsbcCorporateIncomeAmount(FlowRecord record)
    {
        var credit = Math.Abs(record.CreditAmount ?? 0d);
        if (credit > 0.005d)
        {
            return credit;
        }

        var amount = record.TradeMoney ?? 0d;
        return amount > 0.005d ? amount : 0d;
    }

    private static double GetPsbcCorporateExpenseAmount(FlowRecord record)
    {
        var debit = Math.Abs(record.DebitAmount ?? 0d);
        if (debit > 0.005d)
        {
            return debit;
        }

        var amount = record.TradeMoney ?? 0d;
        return amount < -0.005d ? Math.Abs(amount) : 0d;
    }

    private static PdfTextBox? FindPsbcCorporateHeaderValue(
        IEnumerable<PdfTextBox> boxes,
        double minLeft,
        double maxLeft,
        double minTop,
        double maxTop,
        bool requireDecimal)
    {
        foreach (var box in boxes)
        {
            if (box.Left >= minLeft
                && box.Left <= maxLeft
                && box.Top >= minTop
                && box.Top <= maxTop
                && (requireDecimal
                    ? Regex.IsMatch(box.Text, @"^\d[\d,]*\.\d{2}$")
                    : Regex.IsMatch(box.Text, @"^\d+$")))
            {
                return box;
            }
        }

        return null;
    }

    private static bool ReplacePsbcCorporateHeaderValue(XGraphics graphics, PdfTextBox? box, string value)
    {
        if (box is null)
        {
            return false;
        }

        var font = new XFont("SimHei", 8d, XFontStyle.Regular);
        var valueWidth = graphics.MeasureString(value, font).Width;
        var left = box.Value.Left - 1d;
        var width = Math.Max(box.Value.Right - box.Value.Left, valueWidth) + 3d;
        graphics.DrawRectangle(
            XBrushes.White,
            left,
            box.Value.Top - 1d,
            width,
            box.Value.Bottom - box.Value.Top + 2d);
        graphics.DrawString(
            value,
            font,
            XBrushes.Black,
            new XPoint(box.Value.Left, box.Value.Bottom - 0.8d));
        return true;
    }

    private static void ReplacePsbcCorporateElectronic2Row(
        XGraphics graphics,
        Bank bank,
        FlowRecord record,
        int rowIndex)
    {
        const double firstRowTop = 165.614d;
        const double rowHeight = 46.176d;
        var top = firstRowTop + (rowIndex * rowHeight);
        var bottom = top + rowHeight;

        DrawPsbcCorporateMoneyCell(graphics, 159d, 219d, top, bottom, Math.Abs(record.DebitAmount ?? 0d));
        DrawPsbcCorporateMoneyCell(graphics, 219d, 281d, top, bottom, Math.Abs(record.CreditAmount ?? 0d));
        DrawPsbcCorporateMoneyCell(graphics, 281d, 343d, top, bottom, record.Balance ?? record.BalanceAmount ?? 0d);
        DrawPsbcCorporateCenteredCell(graphics, 343d, 419d, top, bottom,
            ReadPsbcCorporateColumn(bank, record, "对方账号", record.OppositeAccount));
        DrawPsbcCorporateCenteredCell(graphics, 419d, 497d, top, bottom,
            ReadPsbcCorporateColumn(bank, record, "对方户名", record.OppositeUsername));
        DrawPsbcCorporateCenteredCell(graphics, 497d, 573d, top, bottom,
            ReadPsbcCorporateColumn(bank, record, "对方行名", record.OppositeBank));
        DrawPsbcCorporateCenteredCell(graphics, 573d, 619d, top, bottom,
            ReadPsbcCorporateColumn(bank, record, "用途", record.Usage));
        DrawPsbcCorporateCenteredCell(graphics, 619d, 665d, top, bottom,
            ReadPsbcCorporateColumn(bank, record, "附言", record.Remark));
        DrawPsbcCorporateCenteredCell(graphics, 665d, 711d, top, bottom,
            ReadPsbcCorporateColumn(bank, record, "摘要", record.ProductBrief));
        DrawPsbcCorporateCenteredCell(graphics, 711d, 757d, top, bottom,
            ReadPsbcCorporateColumn(bank, record, "交易流水号", record.SerialNum));
        DrawPsbcCorporateCenteredCell(graphics, 757d, 803d, top, bottom,
            ReadPsbcCorporateColumn(bank, record, "全局路由号", record.ReceiptNum));
    }

    private static string ReadPsbcCorporateColumn(Bank bank, FlowRecord record, string columnName, string? fallback)
    {
        if (record.IsDocumentImported && record.ExtraFields.TryGetValue(columnName, out var importedValue))
        {
            return NormalizeSingleLinePrintText(importedValue ?? string.Empty);
        }

        var value = FlowPrintFieldValues.ReadColumn(bank, record, columnName);
        return NormalizeSingleLinePrintText(value is null
            ? fallback ?? string.Empty
            : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
    }

    private static void DrawPsbcCorporateMoneyCell(
        XGraphics graphics,
        double left,
        double right,
        double top,
        double bottom,
        double amount)
    {
        ClearPsbcCorporateCell(graphics, left, right, top, bottom);
        var text = amount.ToString("N2", CultureInfo.InvariantCulture);
        var fontSize = 7.5d;
        var font = new XFont("SimHei", fontSize, XFontStyle.Regular);
        while (fontSize > 5d && graphics.MeasureString(text, font).Width > right - left - 5d)
        {
            fontSize -= 0.5d;
            font = new XFont("SimHei", fontSize, XFontStyle.Regular);
        }

        var size = graphics.MeasureString(text, font);
        var x = right - size.Width - 2d;
        var lineHeight = fontSize + 1.5d;
        var y = top + ((bottom - top - lineHeight) / 2d) + fontSize;
        graphics.DrawString(text, font, XBrushes.Black, new XPoint(x, y));
    }

    private static void DrawPsbcCorporateCenteredCell(
        XGraphics graphics,
        double left,
        double right,
        double top,
        double bottom,
        string value)
    {
        ClearPsbcCorporateCell(graphics, left, right, top, bottom);
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var fontSize = 7.5d;
        var font = new XFont("SimHei", fontSize, XFontStyle.Regular);
        var lineHeight = fontSize + 3.5d;
        var lines = WrapPsbcCorporateCellText(graphics, font, value, right - left - 5d);
        while (fontSize > 5d && lines.Count * lineHeight > bottom - top - 2d)
        {
            fontSize -= 0.5d;
            font = new XFont("SimHei", fontSize, XFontStyle.Regular);
            lineHeight = fontSize + 3d;
            lines = WrapPsbcCorporateCellText(graphics, font, value, right - left - 5d);
        }

        var firstBaseline = top + ((bottom - top - (lines.Count * lineHeight)) / 2d) + fontSize;
        for (var lineIndex = 0; lineIndex < lines.Count; lineIndex++)
        {
            var line = lines[lineIndex];
            var size = graphics.MeasureString(line, font);
            graphics.DrawString(
                line,
                font,
                XBrushes.Black,
                new XPoint(left + ((right - left - size.Width) / 2d), firstBaseline + (lineIndex * lineHeight)));
        }
    }

    private static IReadOnlyList<string> WrapPsbcCorporateCellText(
        XGraphics graphics,
        XFont font,
        string value,
        double maxWidth)
    {
        var lines = new List<string>();
        var current = new StringBuilder();
        foreach (var character in value)
        {
            current.Append(character);
            if (current.Length <= 1 || graphics.MeasureString(current.ToString(), font).Width <= maxWidth)
            {
                continue;
            }

            current.Length--;
            lines.Add(current.ToString());
            current.Clear();
            current.Append(character);
        }

        if (current.Length > 0)
        {
            lines.Add(current.ToString());
        }

        return lines;
    }

    private static void ClearPsbcCorporateCell(
        XGraphics graphics,
        double left,
        double right,
        double top,
        double bottom)
    {
        const double inset = 0.6d;
        graphics.DrawRectangle(
            XBrushes.White,
            left + inset,
            top + inset,
            right - left - (inset * 2d),
            bottom - top - (inset * 2d));
    }

    private readonly record struct PdfTextBox(string Text, double Left, double Right, double Top, double Bottom);

    private readonly record struct CiticHeaderValueBox(
        string Text,
        double Left,
        double Right,
        double Top,
        double Bottom,
        double ValueLeft);

    private static void NormalizeCiticPersonalHeaderPdf(PrintRenderContext context, string path)
    {
        if (!IsCiticPersonalPrintContext(context)
            || !File.Exists(path))
        {
            return;
        }

        try
        {
            var values = CreateValueMap(context.BankUser);
            var amountRange = NormalizeSingleLinePrintText(FirstNotBlank(
                GetBankUserColumnValue(context, values, "\u5907\u6CE8"),
                context.BankUser.Remark,
                GetValue(values, "Remark")));
            if (string.IsNullOrWhiteSpace(amountRange))
            {
                amountRange = "\u5168\u90E8";
            }

            var incomeExpenseType = NormalizeSingleLinePrintText(
                GetBankUserColumnValue(context, values, "\u6536\u652F\u7C7B\u578B"));
            if (string.IsNullOrWhiteSpace(incomeExpenseType))
            {
                incomeExpenseType = "\u5168\u90E8";
            }

            var currency = NormalizeCurrency(NormalizeSingleLinePrintText(FirstNotBlank(
                context.BankUser.Currency,
                GetValue(values, nameof(BankUser.Currency)),
                GetValue(values, "Currency"),
                GetBankUserColumnValue(context, values, "\u5E01\u79CD"))));
            if (string.IsNullOrWhiteSpace(currency))
            {
                currency = "\u5168\u90E8";
            }

            if (amountRange == "\u5168\u90E8" && incomeExpenseType == "\u5168\u90E8" && currency == "\u5168\u90E8")
            {
                return;
            }

            List<(CiticHeaderValueBox? AmountRange, CiticHeaderValueBox? IncomeType, CiticHeaderValueBox? Currency)> pageBoxes = [];
            using (var textDocument = UglyToad.PdfPig.PdfDocument.Open(path))
            {
                foreach (var page in textDocument.GetPages())
                {
                    CiticHeaderValueBox? amountRangeBox = null;
                    CiticHeaderValueBox? incomeTypeBox = null;
                    CiticHeaderValueBox? currencyBox = null;
                    foreach (var word in page.GetWords())
                    {
                        if (amountRange != "\u5168\u90E8"
                            && word.Text.StartsWith("\u67E5\u8BE2\u91D1\u989D\u533A\u95F4\uFF1A", StringComparison.Ordinal))
                        {
                            amountRangeBox = CreateCiticHeaderValueBox(page.Height, word);
                        }
                        else if (incomeExpenseType != "\u5168\u90E8"
                            && word.Text.StartsWith("\u6536\u652F\u7C7B\u578B\uFF1A", StringComparison.Ordinal))
                        {
                            incomeTypeBox = CreateCiticHeaderValueBox(page.Height, word);
                        }
                        else if (word.Text.StartsWith("\u5E01\u79CD\uFF1A", StringComparison.Ordinal)
                            && !CiticHeaderWordHasValue(word.Text, currency))
                        {
                            currencyBox = CreateCiticHeaderValueBox(page.Height, word);
                        }
                    }

                    pageBoxes.Add((amountRangeBox, incomeTypeBox, currencyBox));
                }
            }

            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            var changed = false;
            for (var pageIndex = 0; pageIndex < document.PageCount && pageIndex < pageBoxes.Count; pageIndex++)
            {
                using var graphics = XGraphics.FromPdfPage(document.Pages[pageIndex], XGraphicsPdfPageOptions.Append);
                changed |= ReplaceCiticPersonalHeaderLine(
                    graphics,
                    pageBoxes[pageIndex].AmountRange,
                    amountRange,
                    208d);
                changed |= ReplaceCiticPersonalHeaderLine(
                    graphics,
                    pageBoxes[pageIndex].IncomeType,
                    incomeExpenseType,
                    168d);
                changed |= ReplaceCiticPersonalHeaderLine(
                    graphics,
                    pageBoxes[pageIndex].Currency,
                    currency,
                    82d);
            }

            if (changed)
            {
                document.Save(path);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static bool CiticHeaderWordHasValue(string text, string expectedValue)
    {
        var separatorIndex = text.IndexOf('\uFF1A');
        if (separatorIndex < 0)
        {
            separatorIndex = text.IndexOf(':');
        }

        return separatorIndex >= 0
            && string.Equals(
                NormalizeSingleLinePrintText(text[(separatorIndex + 1)..]),
                NormalizeSingleLinePrintText(expectedValue),
                StringComparison.Ordinal);
    }

    private static CiticHeaderValueBox CreateCiticHeaderValueBox(
        double pageHeight,
        UglyToad.PdfPig.Content.Word word)
    {
        var separator = word.Letters.LastOrDefault(letter => letter.Value is "\uFF1A" or ":");
        var valueLeft = separator is null
            ? word.BoundingBox.Right + 1.5d
            : separator.BoundingBox.Right + 1.5d;
        return new CiticHeaderValueBox(
            word.Text,
            word.BoundingBox.Left,
            word.BoundingBox.Right,
            pageHeight - word.BoundingBox.Top,
            pageHeight - word.BoundingBox.Bottom,
            valueLeft);
    }

    private static bool ReplaceCiticPersonalHeaderLine(
        XGraphics graphics,
        CiticHeaderValueBox? box,
        string value,
        double availableWidth)
    {
        if (box is null)
        {
            return false;
        }

        var font = new XFont("SimHei", 7.5d, XFontStyle.Regular);
        var valueBrush = new XSolidBrush(XColor.FromArgb(78, 78, 78));
        var eraseLeft = box.Value.ValueLeft - 0.8d;
        var eraseWidth = Math.Max(1d, availableWidth - (eraseLeft - box.Value.Left));
        graphics.DrawRectangle(
            XBrushes.White,
            eraseLeft,
            box.Value.Top - 1d,
            eraseWidth,
            box.Value.Bottom - box.Value.Top + 2d);
        graphics.DrawString(
            value,
            font,
            valueBrush,
            new XPoint(box.Value.ValueLeft, box.Value.Bottom - 0.8d));
        return true;
    }

    private static void NormalizeCgbPersonalElectronicBlankPages(PrintRenderContext context, string path)
    {
        if (!string.Equals(context.Bank.Name, "广发", StringComparison.Ordinal)
            || !string.Equals(context.Template.Name, "广发个人电子版3", StringComparison.Ordinal)
            || !File.Exists(path))
        {
            return;
        }

        try
        {
            List<int> blankPageIndexes = [];
            using (var source = UglyToad.PdfPig.PdfDocument.Open(path))
            {
                foreach (var page in source.GetPages())
                {
                    var text = UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page);
                    var compact = Regex.Replace(text ?? string.Empty, @"\s+", string.Empty);
                    var dateCount = Regex.Matches(compact, @"\d{4}-\d{2}-\d{2}").Count;
                    if (compact.Length < 400 && dateCount <= 2)
                    {
                        blankPageIndexes.Add(page.Number - 1);
                    }
                }
            }

            if (blankPageIndexes.Count == 0)
            {
                return;
            }

            var blankPages = blankPageIndexes.ToHashSet();
            var tempPath = path + ".cgb-pages.tmp";
            try
            {
                using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
                using var output = new PdfDocument();
                for (var pageIndex = 0; pageIndex < input.PageCount; pageIndex++)
                {
                    if (!blankPages.Contains(pageIndex))
                    {
                        var page = input.Pages[pageIndex];
                        output.AddPage(page);
                    }
                }

                if (output.PageCount == 0 || output.PageCount == input.PageCount)
                {
                    return;
                }

                output.Save(tempPath);
                File.Copy(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteLocalFile(tempPath);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static void NormalizeCgbPersonalElectronicFooterPdf(PrintRenderContext context, string path)
    {
        if (!string.Equals(context.Bank.Name, "广发", StringComparison.Ordinal)
            || !string.Equals(context.Template.Name, "广发个人电子版3", StringComparison.Ordinal)
            || !File.Exists(path))
        {
            return;
        }

        try
        {
            List<double> footerTops = [];
            using (var textDocument = UglyToad.PdfPig.PdfDocument.Open(path))
            {
                foreach (var page in textDocument.GetPages())
                {
                    var rowDates = page.GetWords()
                        .Where(word => Regex.IsMatch(word.Text, @"^\d{4}-\d{2}-\d{2}$")
                            && word.BoundingBox.Left < 150d
                            && page.Height - word.BoundingBox.Top > 140d)
                        .Select(word => page.Height - word.BoundingBox.Top)
                        .ToList();

                    // The footer follows the last transaction row in the genuine
                    // electronic-v3 template instead of being fixed at the page edge.
                    footerTops.Add(rowDates.Count > 0 ? rowDates.Max() + 25d : 225d);
                }
            }

            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            if (document.PageCount == 0)
            {
                return;
            }

            var footerDate = context.BankUser.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            for (var pageIndex = 0; pageIndex < document.PageCount; pageIndex++)
            {
                var page = document.Pages[pageIndex];
                var top = Math.Min(footerTops.ElementAtOrDefault(pageIndex), page.Height.Point - 30d);
                using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);

                // Cover the vendor's last-page-only footer before drawing the
                // genuine three-part footer with the post-cleanup page count.
                graphics.DrawRectangle(XBrushes.White, 34d, top - 8d, page.Width.Point - 68d, 28d);
                graphics.DrawLine(new XPen(XColors.Black, 0.7d), 34d, top, page.Width.Point - 34d, top);
                DrawCgbFooterText(graphics, $"日期：{footerDate}", 35d, top + 4d, 170d, TextAlignment.Left);
                DrawCgbFooterText(graphics, $"第{pageIndex + 1}页，共{document.PageCount}页",
                    190d, top + 4d, page.Width.Point - 380d, TextAlignment.Center);
                DrawCgbFooterText(graphics, "广发银行股份有限公司",
                    page.Width.Point - 205d, top + 4d, 170d, TextAlignment.Right);
            }

            document.Save(path);
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static void DrawCgbFooterText(
        XGraphics graphics,
        string text,
        double left,
        double top,
        double width,
        TextAlignment alignment)
    {
        const double height = 12d;
        const double scale = 1d;
        var visual = new System.Windows.Media.DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            var formatted = new System.Windows.Media.FormattedText(
                text,
                CultureInfo.GetCultureInfo("zh-CN"),
                FlowDirection.LeftToRight,
                new System.Windows.Media.Typeface("SimSun"),
                7d * 96d / 72d * scale,
                System.Windows.Media.Brushes.Black,
                1d)
            {
                TextAlignment = TextAlignment.Left,
                MaxTextWidth = width * 96d / 72d * scale
            };
            var canvasWidth = formatted.MaxTextWidth;
            var originX = alignment switch
            {
                TextAlignment.Center => Math.Max(0d, (canvasWidth - formatted.WidthIncludingTrailingWhitespace) / 2d),
                TextAlignment.Right => Math.Max(0d, canvasWidth - formatted.WidthIncludingTrailingWhitespace),
                _ => 0d
            };
            drawing.DrawText(formatted, new System.Windows.Point(originX, 0d));
        }

        var pixelWidth = Math.Max(1, (int)Math.Ceiling(width * 96d / 72d * scale));
        var pixelHeight = Math.Max(1, (int)Math.Ceiling(height * 96d / 72d * scale));
        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96d * scale, 96d * scale, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        var imageBytes = stream.ToArray();
        using var image = XImage.FromStream(() => new MemoryStream(imageBytes, writable: false));
        graphics.DrawImage(image, left, top, width, height);
    }

    private static void NormalizeImportedDocumentSerialNumbersInPdf(PrintRenderContext context, string path)
    {
        // CCB PDF imports use short source row numbers (1, 2, 3...). The
        // generic serial cleanup would mistake the trailing day in yyyyMMdd
        // for one of those row numbers and crop the rendered date to "25".
        if (IsConstructionBank(context.Bank) || !File.Exists(path))
        {
            return;
        }

        var documentSerials = context.Records
            .Where(record => record.IsDocumentImported)
            .Select(record => NormalizeDocumentImportSerialNumber(FirstNotBlank(
                record.SerialNum,
                record.SequenceNum,
                record.LogNum)))
            .Where(serial => !string.IsNullOrWhiteSpace(serial))
            .ToHashSet(StringComparer.Ordinal);
        if (documentSerials.Count == 0)
        {
            return;
        }

        try
        {
            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            var changed = false;
            foreach (var page in document.Pages)
            {
                var fontMaps = ReadPdfFontUnicodeMaps(page);
                if (fontMaps.Count == 0)
                {
                    continue;
                }

                var sequence = ContentReader.ReadContent(page);
                if (!TryNormalizeImportedDocumentSerialNumbers(sequence, fontMaps, documentSerials))
                {
                    continue;
                }

                page.Contents.ReplaceContent(sequence);
                changed = true;
            }

            if (!changed)
            {
                return;
            }

            var tempPath = path + ".document-serials.tmp";
            try
            {
                document.Save(tempPath);
                document.Close();
                File.Copy(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteLocalFile(tempPath);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static void NormalizeAgriculturalPersonalElectronicBlankTimes(
        PrintRenderContext context,
        string path)
    {
        if (!IsAgriculturalBankPersonalElectronicTemplate(context)
            || !context.Records.Any(record =>
                record.AccountTime is { TimeOfDay: var timeOfDay }
                && timeOfDay == TimeSpan.Zero)
            || !File.Exists(path))
        {
            return;
        }

        try
        {
            using var document = PdfReader.Open(path, PdfDocumentOpenMode.Modify);
            var changed = false;
            foreach (var page in document.Pages)
            {
                var fontMaps = ReadPdfFontUnicodeMaps(page);
                if (fontMaps.Count == 0)
                {
                    continue;
                }

                var sequence = ContentReader.ReadContent(page);
                if (!TryRemoveAgriculturalBlankTimeText(sequence, fontMaps))
                {
                    continue;
                }

                page.Contents.ReplaceContent(sequence);
                changed = true;
            }

            if (!changed)
            {
                return;
            }

            var tempPath = path + ".abc-blank-times.tmp";
            try
            {
                document.Save(tempPath);
                document.Close();
                File.Copy(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteLocalFile(tempPath);
            }
        }
        catch
        {
            if (IsPrintBridgeDebugEnabledGlobal())
            {
                throw;
            }
        }
    }

    private static bool TryRemoveAgriculturalBlankTimeText(
        CSequence sequence,
        IReadOnlyDictionary<string, IReadOnlyDictionary<ushort, string>> fontMaps)
    {
        var currentFont = string.Empty;
        var changed = false;
        foreach (var item in sequence)
        {
            if (item is not COperator operation)
            {
                continue;
            }

            if (operation.Name == "Tf"
                && operation.Operands.Count > 0
                && operation.Operands[0] is CName fontName)
            {
                currentFont = fontName.ToString();
                continue;
            }

            if (operation.Name != "Tj"
                || operation.Operands.Count == 0
                || operation.Operands[0] is not CString text
                || !fontMaps.TryGetValue(currentFont, out var fontMap)
                || !string.Equals(DecodePdfCidText(text.Value, fontMap), "000000", StringComparison.Ordinal))
            {
                continue;
            }

            text.Value = string.Empty;
            changed = true;
        }

        return changed;
    }

    private static Dictionary<string, IReadOnlyDictionary<ushort, string>> ReadPdfFontUnicodeMaps(PdfPage page)
    {
        var fonts = page.Resources?.Elements.GetDictionary("/Font");
        if (fonts is null)
        {
            return new Dictionary<string, IReadOnlyDictionary<ushort, string>>(StringComparer.Ordinal);
        }

        return fonts.Elements
            .Where(item => item.Value is PdfReference)
            .Select(item => new
            {
                Name = item.Key,
                Map = ReadPdfFontUnicodeMap(((PdfReference)item.Value!).Value as PdfDictionary)
            })
            .Where(item => item.Map.Count > 0)
            .ToDictionary(item => item.Name, item => (IReadOnlyDictionary<ushort, string>)item.Map, StringComparer.Ordinal);
    }

    private static Dictionary<ushort, string> ReadPdfFontUnicodeMap(PdfDictionary? font)
    {
        var toUnicode = font?.Elements.GetObject("/ToUnicode") as PdfDictionary;
        if (toUnicode?.Stream?.UnfilteredValue is not { Length: > 0 } bytes)
        {
            return [];
        }

        var map = new Dictionary<ushort, string>();
        var cmap = Encoding.ASCII.GetString(bytes);
        foreach (Match match in Regex.Matches(
                     cmap,
                     @"^\s*<(?<source>[0-9A-Fa-f]{4})>[ \t]+<(?<value>[0-9A-Fa-f]{4,})>\s*$",
                     RegexOptions.Multiline))
        {
            map[Convert.ToUInt16(match.Groups["source"].Value, 16)] =
                Encoding.BigEndianUnicode.GetString(Convert.FromHexString(match.Groups["value"].Value));
        }

        foreach (Match match in Regex.Matches(
                     cmap,
                     @"^\s*<(?<start>[0-9A-Fa-f]{4})>[ \t]+<(?<end>[0-9A-Fa-f]{4})>[ \t]+<(?<value>[0-9A-Fa-f]{4,})>\s*$",
                     RegexOptions.Multiline))
        {
            var start = Convert.ToUInt16(match.Groups["start"].Value, 16);
            var end = Convert.ToUInt16(match.Groups["end"].Value, 16);
            var value = Convert.ToUInt32(match.Groups["value"].Value, 16);
            for (var current = start; current <= end; current++, value++)
            {
                map[current] = char.ConvertFromUtf32((int)value);
            }
        }

        return map;
    }

    private static bool TryNormalizeImportedDocumentSerialNumbers(
        CSequence sequence,
        IReadOnlyDictionary<string, IReadOnlyDictionary<ushort, string>> fontMaps,
        IReadOnlySet<string> documentSerials)
    {
        var currentFont = string.Empty;
        var changed = false;
        foreach (var item in sequence)
        {
            if (item is not COperator operation)
            {
                continue;
            }

            if (operation.Name == "Tf"
                && operation.Operands.Count > 0
                && operation.Operands[0] is CName fontName)
            {
                currentFont = fontName.ToString();
                continue;
            }

            if (operation.Name != "Tj"
                || operation.Operands.Count == 0
                || operation.Operands[0] is not CString text
                || !fontMaps.TryGetValue(currentFont, out var fontMap))
            {
                continue;
            }

            var renderedValue = DecodePdfCidText(text.Value, fontMap);
            var documentSerial = documentSerials
                .OrderByDescending(serial => serial.Length)
                .FirstOrDefault(serial => renderedValue.Length > serial.Length
                    && renderedValue.EndsWith(serial, StringComparison.Ordinal)
                    && renderedValue[..^serial.Length].All(char.IsDigit));
            if (documentSerial is null)
            {
                continue;
            }

            var prefixLength = renderedValue.Length - documentSerial.Length;
            if (text.Value.Length < prefixLength * 2)
            {
                continue;
            }

            text.Value = text.Value[(prefixLength * 2)..];
            changed = true;
        }

        return changed;
    }

    private static string DecodePdfCidText(string value, IReadOnlyDictionary<ushort, string> unicodeMap)
    {
        if (value.Length == 0 || value.Length % 2 != 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length / 2);
        for (var index = 0; index < value.Length; index += 2)
        {
            var code = (ushort)((value[index] << 8) | value[index + 1]);
            if (!unicodeMap.TryGetValue(code, out var character))
            {
                return string.Empty;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static void TryDeleteLocalFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static bool TryNormalizeLastFontSizeOperator(CSequence sequence, int fromFontSize, int toFontSize)
    {
        for (var index = sequence.Count - 1; index >= 0; index--)
        {
            if (sequence[index] is not COperator { Name: "Tf" } op || op.Operands.Count < 2)
            {
                continue;
            }

            var fontSizeOperand = op.Operands[1];
            if (fontSizeOperand is CInteger integer && integer.Value == fromFontSize)
            {
                integer.Value = toFontSize;
                return true;
            }

            if (fontSizeOperand is CReal real && Math.Abs(real.Value - fromFontSize) < 0.0001)
            {
                real.Value = toFontSize;
                return true;
            }

            return false;
        }

        return false;
    }

    private static bool IsEverbrightPersonalElectronicPrintContext(PrintRenderContext context)
    {
        return context.Bank.Name.Contains("\u5149\u5927", StringComparison.Ordinal)
            && context.Template.Name.Contains("\u5149\u5927\u4E2A\u4EBA\u7535\u5B50\u7248", StringComparison.Ordinal);
    }

    private static bool IsAlipayPrintContext(PrintRenderContext context)
    {
        return context.Bank.Name.Contains("支付宝", StringComparison.Ordinal)
            || context.Template.Name.Contains("支付宝", StringComparison.Ordinal);
    }

    private static IEnumerable<string> GetCandidateTemplateNames(string name)
    {
        var yielded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in BuildCandidateTemplateNames(name))
        {
            if (!string.IsNullOrWhiteSpace(candidate) && yielded.Add(candidate))
            {
                yield return candidate;
            }
        }
    }

    private static bool HasPreferredTemplateAlias(string name)
    {
        return GetPreferredTemplateAliases(name).Any();
    }

    private static bool ShouldPreferQuestPdfConfigFactory(string name)
    {
        return HasPreferredTemplateAlias(name);
    }

        private static bool CanUseQuestPdfFallback(PrintTemplate template)
        {
            return IsEditableQuestPdfTemplate(template)
                || (!template.IsSystem
                    && (PrintTemplateQuestPdfConversionService.HasQuestPdfLayout(template)
                        || template.Config.Columns.Count > 0));
        }

        private static bool ShouldForceVendorRenderer(PrintRenderContext context)
        {
            return context.Template.IsSystem
                || context.Template.VendorId > 0
                || context.Template.VendorBankId > 0
                || !string.IsNullOrWhiteSpace(context.Template.PdfData)
                || IsAgriculturalBankPersonalPaperTemplate(context);
        }

        private static bool ShouldUseEditableQuestPdfRenderer(PrintTemplate template)
        {
            return IsEditableQuestPdfTemplate(template)
                || (!template.IsSystem
                    && PrintTemplateQuestPdfConversionService.HasQuestPdfLayout(template));
        }

        private static bool IsEditableQuestPdfTemplate(PrintTemplate template)
        {
            return !template.IsSystem
                && template.Id > 0
                && template.VendorId <= 0
                && string.IsNullOrWhiteSpace(template.PdfData)
                && (PrintTemplateQuestPdfConversionService.HasQuestPdfLayout(template)
                    || template.Config.Columns.Count > 0);
        }

    private static IEnumerable<string> BuildCandidateTemplateNames(string name)
    {
        if (IsCcbPersonalBlackStampTemplateName(name)
            || string.Equals(name, "平安个人电子版", StringComparison.Ordinal)
            || string.Equals(name, "平安个人电子版3", StringComparison.Ordinal)
            || string.Equals(name, "招行个人电子版6", StringComparison.Ordinal)
            || string.Equals(name, "中行对公电子版", StringComparison.Ordinal)
            || string.Equals(name, "中行对公电子版2", StringComparison.Ordinal)
            || string.Equals(name, "中行对公电子版3", StringComparison.Ordinal)
            || string.Equals(name, "中行对公纸质版", StringComparison.Ordinal)
            || string.Equals(name, "交行对公电子版", StringComparison.Ordinal)
            || string.Equals(name, "邮政对公电子版", StringComparison.Ordinal)
            || string.Equals(name, "邮政对公电子版2", StringComparison.Ordinal)
            || string.Equals(name, "农行对公电子版", StringComparison.Ordinal)
            || string.Equals(name, "农行对公电子版2", StringComparison.Ordinal)
            || string.Equals(name, "农行对公电子版3", StringComparison.Ordinal)
            || string.Equals(name, "农行对公电子版4", StringComparison.Ordinal)
            || string.Equals(name, "兴业个人电子版", StringComparison.Ordinal)
            || string.Equals(name, "兴业个人电子版8", StringComparison.Ordinal)
            || string.Equals(name, "兴业个人电子版13", StringComparison.Ordinal)
            || string.Equals(name, "兴业个人纸质版2", StringComparison.Ordinal))
        {
            yield return name;
        }

        if (TryRemoveDerivedTemplateSuffix(name, out var derivedSourceName))
        {
            foreach (var candidate in BuildCandidateTemplateNames(derivedSourceName))
            {
                yield return candidate;
            }

            yield return derivedSourceName;
        }

        if (TryRemoveImportedTemplateSuffix(name, out var importedSourceName))
        {
            foreach (var alias in GetPreferredTemplateAliases(importedSourceName))
            {
                yield return alias;
            }

            yield return importedSourceName;
        }

        foreach (var preferredName in GetPreferredTemplateAliases(name))
        {
            yield return preferredName;
        }

        if (name.StartsWith("\u519c\u5546\u94f6\u884c\u5bf9\u516c\u7248_", StringComparison.Ordinal))
        {
            var suffix = name["\u519c\u5546\u94f6\u884c\u5bf9\u516c\u7248_".Length..];
            yield return $"\u519c\u5546\u94f6\u884c\u5bf9\u516c\u7248--{suffix}";
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            yield return name;
        }

        var latestSuffixes = new[] { "\uFF08\u6700\u65B0\u7248\uFF09", "\uFF08\u6700\u65B0\uFF09", "(\u6700\u65B0\u7248)", "(\u6700\u65B0)" };
        foreach (var latestSuffix in latestSuffixes)
        {
            if (name.Contains(latestSuffix, StringComparison.Ordinal))
            {
                var baseName = name.Replace(latestSuffix, string.Empty, StringComparison.Ordinal);
                yield return baseName + "2";
                yield return baseName;
            }
        }

        var electronicSuffix = "\u7535\u5B50\u7248";
        if (name.EndsWith(electronicSuffix, StringComparison.Ordinal))
        {
            yield return name + "2";
        }

        var paperSuffix = "\u7EB8\u8D28\u7248";
        if (name.EndsWith(paperSuffix, StringComparison.Ordinal))
        {
            yield return name + "2";
        }

        var doubleDashIndex = name.IndexOf("--", StringComparison.Ordinal);
        if (doubleDashIndex > 0)
        {
            yield return name[..doubleDashIndex];
            if (name.StartsWith("\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248", StringComparison.Ordinal))
            {
                yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC3";
                yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC2";
                yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC";
            }
        }

        var dashIndex = name.IndexOf('-', StringComparison.Ordinal);
        if (dashIndex > 0)
        {
            yield return name[..dashIndex];
            if (name.StartsWith("\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248", StringComparison.Ordinal))
            {
                yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC3";
                yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC2";
                yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC";
            }
        }

        foreach (var withoutDuplicateSuffix in TrimTrailingNumericDuplicateSuffixes(name))
        {
            yield return withoutDuplicateSuffix;
        }
    }

    private static bool TryRemoveDerivedTemplateSuffix(string name, out string sourceName)
    {
        sourceName = string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var suffixes = new[] { "-复制", "_复制", " 复制", "-改", "_改", " 改" };
        foreach (var suffix in suffixes)
        {
            var suffixIndex = name.LastIndexOf(suffix, StringComparison.Ordinal);
            if (suffixIndex <= 0)
            {
                continue;
            }

            var remainder = name[(suffixIndex + suffix.Length)..];
            if (remainder.Length > 0 && remainder.Any(item => !char.IsDigit(item)))
            {
                continue;
            }

            sourceName = name[..suffixIndex];
            return !string.IsNullOrWhiteSpace(sourceName);
        }

        return false;
    }

    private static bool TryRemoveImportedTemplateSuffix(string name, out string sourceName)
    {
        const string suffix = "-导入";
        sourceName = string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var suffixIndex = name.LastIndexOf(suffix, StringComparison.Ordinal);
        if (suffixIndex <= 0)
        {
            return false;
        }

        var remainder = name[(suffixIndex + suffix.Length)..];
        if (remainder.Length > 0 && remainder.Any(item => !char.IsDigit(item)))
        {
            return false;
        }

        sourceName = name[..suffixIndex];
        return !string.IsNullOrWhiteSpace(sourceName);
    }

    private static IEnumerable<string> TrimTrailingNumericDuplicateSuffixes(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || !char.IsDigit(name[^1]))
        {
            yield break;
        }

        var current = name;
        while (current.Length > 1 && char.IsDigit(current[^1]))
        {
            current = current[..^1];
            if (!string.IsNullOrWhiteSpace(current))
            {
                foreach (var alias in GetPreferredTemplateAliases(current))
                {
                    yield return alias;
                }

                yield return current;
            }
        }
    }

    private static IEnumerable<string> GetPreferredTemplateAliases(string name)
    {
        var exactAliases = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["\u5E73\u5B89\u4E2A\u4EBA\u7535\u5B50\u7248"] = ["\u5E73\u5B89\u4E2A\u4EBA\u7535\u5B50\u72482"],
            ["\u5E73\u5B89\u4E2A\u4EBA\u7535\u5B50\u72483"] = ["\u5E73\u5B89\u4E2A\u4EBA\u7535\u5B50\u72482", "\u5E73\u5B89\u4E2A\u4EBA\u7535\u5B50\u7248"],
            ["\u62DB\u884C\u4E2A\u4EBA\u7535\u5B50\u72486"] = ["\u62DB\u884C\u4E2A\u4EBA\u7535\u5B50\u72487", "\u62DB\u884C\u4E2A\u4EBA\u7535\u5B50\u72485"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u7248"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72482"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u724813_\u6C34\u53702"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u724812_\u6C34\u53702"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u724813_\u6C34\u5370"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u724812_\u6C34\u5370"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u724813"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u724814", "\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u724812"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72488_\u6C34\u53702"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72487_\u6C34\u53702"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72488_\u6C34\u5370"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72487_\u6C34\u5370"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72488"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72489", "\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72487"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72486_\u6C34\u53702"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72487_\u6C34\u53702"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72486_\u6C34\u5370"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72487_\u6C34\u5370"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72486"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72487"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72485_\u6C34\u5370"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72484_\u6C34\u5370"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72485"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7535\u5B50\u72484"],
            ["\u5174\u4E1A\u4E2A\u4EBA\u7EB8\u8D28\u72482"] = ["\u5174\u4E1A\u4E2A\u4EBA\u7EB8\u8D28\u72483", "\u5174\u4E1A\u4E2A\u4EBA\u7EB8\u8D28\u7248"],
            ["\u90AE\u653F\u5BF9\u516C\u7535\u5B50\u72482"] = ["\u90AE\u653F\u5BF9\u516C\u7EB8\u8D28\u7248"],
            ["\u90AE\u653F\u5BF9\u516C\u7535\u5B50\u7248"] = ["\u90AE\u653F\u5BF9\u516C\u7EB8\u8D28\u7248"],
            ["\u519C\u884C\u5BF9\u516C\u7535\u5B50\u72484"] = ["\u519C\u884C\u5BF9\u516C\u7EB8\u8D28\u7248"],
            ["\u519C\u884C\u5BF9\u516C\u7535\u5B50\u72483"] = ["\u519C\u884C\u5BF9\u516C\u7EB8\u8D28\u7248"],
            ["\u519C\u884C\u5BF9\u516C\u7535\u5B50\u72482"] = ["\u519C\u884C\u5BF9\u516C\u7EB8\u8D28\u7248"],
            ["\u519C\u884C\u5BF9\u516C\u7535\u5B50\u7248"] = ["\u519C\u884C\u5BF9\u516C\u7EB8\u8D28\u7248"],
            ["\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\u7248\uFF09"] = ["\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\uFF09", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\u7248\uFF09", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u72482", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248"],
            ["\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\uFF09"] = ["\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\uFF09", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\u7248\uFF09", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u72482", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248"],
            ["\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248(\u6700\u65B0\u7248)"] = ["\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\uFF09", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\u7248\uFF09", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u72482", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248"],
            ["\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248(\u6700\u65B0)"] = ["\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\uFF09", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248\uFF08\u6700\u65B0\u7248\uFF09", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u72482", "\u519C\u884C\u4E2A\u4EBA\u7535\u5B50\u7248"],
            ["\u846B\u82A6\u5C9B"] = ["\u5B89\u5FBD\u519C\u91D1"],
        };

        exactAliases["\u5de5\u884c\u5bf9\u516c\u7eb8\u8d28\u72482"] = ["\u5de5\u884c\u5bf9\u516c\u7eb8\u8d28\u7248"];

        if (exactAliases.TryGetValue(name, out var aliases))
        {
            foreach (var alias in aliases)
            {
                yield return alias;
            }
        }

        if (name.StartsWith("\u5EFA\u884C\u4E2A\u4EBA\u7535\u5B50\u7248", StringComparison.Ordinal)
            && TryReadTrailingNumber(name, "\u5EFA\u884C\u4E2A\u4EBA\u7535\u5B50\u7248", out var ccbVersion)
            && (ccbVersion is >= 23 and <= 27 || ccbVersion is >= 31 and <= 36))
        {
            yield return ccbVersion >= 31
                ? "\u5EFA\u884C\u4E2A\u4EBA\u7535\u5B50\u724830"
                : "\u5EFA\u884C\u4E2A\u4EBA\u7535\u5B50\u724822";
        }

        if (name.StartsWith("\u519C\u884C\u5BF9\u516C\u7535\u5B50\u7248", StringComparison.Ordinal)
            && !name.Contains("\u6700\u65B0", StringComparison.Ordinal)
            && !name.Contains("\u65B0", StringComparison.Ordinal))
        {
            yield return "\u519C\u884C\u5BF9\u516C\u7EB8\u8D28\u7248";
            yield return "\u519C\u884C\u5BF9\u516C\u7535\u5B50\u7248\uFF08\u65B0\uFF09";
            yield return "\u519C\u884C\u5BF9\u516C\u7535\u5B50\u7248\uFF08\u6700\u65B0\uFF09";
        }

        if (name.StartsWith("\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248-", StringComparison.Ordinal)
            || name.StartsWith("\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--", StringComparison.Ordinal))
        {
            yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC3";
            yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC2";
            yield return "\u519C\u5546\u94F6\u884C\u5BF9\u516C\u7248--\u5317\u4EAC";
        }
    }

    private static bool TryReadTrailingNumber(string text, string prefix, out int number)
    {
        number = 0;
        if (!text.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var suffix = text[prefix.Length..];
        return int.TryParse(suffix, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
    }

    private static string NormalizeFieldName(string field)
    {
        var result = field.Trim();
        return result.Length >= 2 && result[0] == '[' && result[^1] == ']'
            ? result[1..^1]
            : result;
    }

    private static string? GetValue(IReadOnlyDictionary<string, object?> values, string key)
    {
        return values.TryGetValue(key, out var value) ? Convert.ToString(value, CultureInfo.CurrentCulture) : null;
    }

    private static string ResolveBankUserNumber(PrintRenderContext context, IReadOnlyDictionary<string, object?> values)
    {
        return FirstNotBlank(
            GetValue(values, "UserNum"),
            GetValue(values, "\u5BA2\u6237\u53F7"),
            GetValue(values, "\u5BA2\u6237\u7F16\u53F7"),
            GetValue(values, "CustomerNo"),
            GetValue(values, "CustomerNumber"),
            context.BankUser.UserCode,
            GetValue(values, "SerialNum"),
            GetValue(values, "PrintNo"));
    }

    private static string ResolveAgriculturalPersonalPaperSequence(PrintRenderContext context, IReadOnlyDictionary<string, object?> values)
    {
        var configuredSequence = GetBankUserColumnValue(
            context,
            values,
            "\u8D26\u6237\u5E8F\u53F7",
            "\u8D26\u53F7\u5E8F\u53F7",
            "\u5E8F\u53F7");

        return NormalizeShortPrintSequence(FirstNotBlank(
            configuredSequence,
            GetValue(values, "PrintNo"),
            GetValue(values, "CustomerNo"),
            GetValue(values, "UserNum")));
    }

    private static string GetBankUserColumnValue(PrintRenderContext context, IReadOnlyDictionary<string, object?> values, params string[] columnNames)
    {
        foreach (var columnName in columnNames)
        {
            var normalizedColumnName = NormalizeFieldName(columnName);
            if (values.TryGetValue(normalizedColumnName, out var directValue))
            {
                var directText = Convert.ToString(directValue, CultureInfo.CurrentCulture);
                if (!string.IsNullOrWhiteSpace(directText))
                {
                    return directText;
                }
            }

            if (context.BankUser.ExtraFields.TryGetValue(columnName, out var directExtraValue)
                || context.BankUser.ExtraFields.TryGetValue(normalizedColumnName, out directExtraValue))
            {
                if (!string.IsNullOrWhiteSpace(directExtraValue))
                {
                    return directExtraValue;
                }
            }

            var column = context.Bank.Columns.FirstOrDefault(item => string.Equals(item.Name, columnName, StringComparison.Ordinal));
            if (column is null || string.IsNullOrWhiteSpace(column.Field))
            {
                continue;
            }

            var field = NormalizeFieldName(column.Field);
            if (values.TryGetValue(field, out var value))
            {
                var text = Convert.ToString(value, CultureInfo.CurrentCulture);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }

            if (context.BankUser.ExtraFields.TryGetValue(column.Field, out var extraValue)
                || context.BankUser.ExtraFields.TryGetValue(field, out extraValue))
            {
                if (!string.IsNullOrWhiteSpace(extraValue))
                {
                    return extraValue;
                }
            }
        }

        return string.Empty;
    }

    private static string NormalizeShortPrintSequence(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "000";
        }

        var digits = new string(value.Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(digits))
        {
            return "000";
        }

        return digits.Length >= 3 ? digits[^3..] : digits.PadLeft(3, '0');
    }

    private static string FirstNotBlank(params string?[] values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? string.Empty;
    }

    private static string NormalizePrintNumber(string value)
    {
        // 打印不是编号生成阶段。空值、短账号、字母及脱敏字符均保留，不补造数字。
        return NormalizeSingleLinePrintText(value);
    }

    private static string NormalizePrintNumber(PrintRenderContext context, string value)
    {
        if (IsAgriculturalBank(context.Bank) && string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return IsAlipayPrintContext(context)
            || IsBankOfChina(context.Bank)
            || IsSpdbCorporatePrintContext(context)
            || IsChinaMerchantsCorporatePrintContext(context)
            || IsCiticCorporatePrintContext(context)
            || IsEverbrightCorporatePrintContext(context)
            || IsPingAnPrintContext(context)
            ? NormalizeSingleLinePrintText(value)
            : NormalizePrintNumber(value);
    }

    private static bool IsEverbrightCorporatePrintContext(PrintRenderContext context)
    {
        return context.Bank.Name.Contains("光大", StringComparison.Ordinal)
            && context.Bank.Name.Contains("对公", StringComparison.Ordinal);
    }

    private static string ResolveVendorPrintSerialNumber(
        PrintRenderContext context,
        FlowRecord source,
        IReadOnlyDictionary<string, object?> values)
    {
        if (IsIcbcPersonalPrintContext(context))
        {
            return GetValue(CreateIcbcPersonalPrintValues(context.Bank, source), nameof(FlowRecord.SequenceNum)) ?? string.Empty;
        }

        var isCcbCorporate = IsCcbCorporatePrintContext(context);
        var serialNumber = isCcbCorporate
            ? FirstNotBlank(
                GetFlowExtraFieldValue(context.Bank, source, values, "交易流水号"),
                GetValue(values, nameof(FlowRecord.SerialNum)))
            : context.Bank.FlowColumns.Any(column => column.Field == nameof(FlowRecord.SerialNum))
            ? GetValue(values, nameof(FlowRecord.SerialNum)) ?? string.Empty
            : FirstNotBlank(
            GetValue(values, "SerialNum"),
            source.SequenceNum,
            GetValue(values, "SequenceNum"),
            source.LogNum,
            GetValue(values, "LogNum"));

        if (IsAgriculturalBank(context.Bank) && string.IsNullOrWhiteSpace(serialNumber))
        {
            return string.Empty;
        }

        if (source.IsDocumentImported)
        {
            serialNumber = string.IsNullOrWhiteSpace(serialNumber)
                ? string.Empty
                : NormalizeDocumentImportSerialNumber(serialNumber);
        }
        else
        {
            serialNumber = NormalizePrintNumber(context, serialNumber);
        }

        return PrepareCcbCorporatePaperSerialNumber(context, serialNumber);
    }

    private static string ResolveVendorPrintSequenceNumber(
        PrintRenderContext context,
        IReadOnlyDictionary<string, object?> values,
        string serialNumber)
    {
        // Native CCB corporate templates do not agree on whether the transaction
        // serial column reads SerialNum or SequenceNum. Both must receive the real
        // transaction serial; never substitute the imported row number.
        return IsCcbCorporatePrintContext(context)
            ? serialNumber
            : FirstNotBlank(GetValue(values, nameof(FlowRecord.SequenceNum)), serialNumber);
    }

    private static bool IsCcbCorporatePrintContext(PrintRenderContext context)
    {
        return IsConstructionBank(context.Bank)
            && context.Bank.Type == BankTypes.Corporate;
    }

    private static string PrepareCcbCorporatePaperSerialNumber(PrintRenderContext context, string serialNumber)
    {
        if (!IsCcbCorporatePaperSerialNumberTemplate(context)
            || serialNumber.Length is < 8 or >= 15)
        {
            return serialNumber;
        }

        // The vendor implementations for paper templates 8 and 9 always slice
        // 6-7 characters after position 8. Invisible padding keeps the displayed
        // serial unchanged while making those fixed slices safe.
        return serialNumber.PadRight(15, '\u200B');
    }

    private static bool IsCcbCorporatePaperSerialNumberTemplate(PrintRenderContext context)
    {
        return IsConstructionBank(context.Bank)
            && context.Bank.Type == BankTypes.Corporate
            && context.Template.Name is "建行对公纸质版8" or "建行对公纸质版9";
    }

    private static string NormalizeDocumentImportSerialNumber(string value)
    {
        var normalized = value.Normalize(NormalizationForm.FormKC);
        var builder = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (char.IsWhiteSpace(character)
                || char.IsControl(character)
                || char.GetUnicodeCategory(character) == UnicodeCategory.Format)
            {
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static string NormalizeCurrency(string value)
    {
        if (string.Equals(value, "RMB", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "CNY", StringComparison.OrdinalIgnoreCase))
        {
            return "\u4EBA\u6C11\u5E01";
        }

        return value;
    }
}
